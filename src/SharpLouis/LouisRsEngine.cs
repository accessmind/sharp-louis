using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AccessMind.SharpLouis;

/// <summary>
/// SharpLouis, .NET wrapper for the LibLouis Braille Translator library
/// Copyright © 2024–2026 AccessMind LLC.
/// Licensed under the Apache License, Version 2.0 (the "License");
/// you may not use this file except in compliance with the License.
/// You may obtain a copy of the License at
/// http://www.apache.org/licenses/LICENSE-2.0
/// Unless required by applicable law or agreed to in writing,
/// software distributed under the License is distributed on an "AS IS" BASIS,
/// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
/// See the License for the specific language governing permissions and limitations under the License.
///
/// The louis-rs engine, through louis-capi (https://github.com/liblouis/louis-capi), the C API of
/// louis-rs. Text goes in and out as UTF-8 and braille is always Unicode braille, so there are no
/// widechar sizes or buffers to manage.
///
/// A louis-rs translator holds the compiled tables for one direction and is immutable, so it is used from
/// any number of threads without a lock. Compiling takes tens of milliseconds, so compiled translators
/// are cached process-wide by table list and direction, as LibLouis caches its compiled tables, and
/// <see cref="ClearCache"/> empties that cache. A translator is freed once no engine uses it any more.
/// </summary>
internal sealed class LouisRsEngine {
    /// <summary>The native library, referenced by bare name like liblouis.</summary>
    internal const string LibraryName = "louis_capi";

    private const uint Forward = 0;
    private const uint Backward = 1;

    // LOUIS_NO_UNDEFINED, as the LibLouis engine translates with noUndefined. Back-translation leaves it
    // out there, so it does here too.
    private const uint ForwardModes = 1 << 3;
    private const uint BackwardModes = 0;

    private static readonly ConcurrentDictionary<(string Tables, uint Direction), Lazy<TranslatorHandle>> Cache = new();

    private readonly string[] tableNames;
    private readonly string tablesFolder;
    private readonly string displayName;
    private readonly TranslatorHandle forward;

    private LouisRsEngine(string[] tableNames, string tablesFolder, string displayName, TranslatorHandle forward) {
        this.tableNames = tableNames;
        this.tablesFolder = tablesFolder;
        this.displayName = displayName;
        this.forward = forward;
    }

    #region DllImport
    private enum LouisStatus {
        Ok = 0,
        InvalidArgument = 1,
        TableError = 2,
        CompileError = 3,
        InternalError = 4,
    }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern LouisStatus louis_translator_new(
        IntPtr[] tables, nuint nTables, IntPtr[] searchPath, nuint nPaths, uint direction, out TranslatorHandle translator);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void louis_translator_free(IntPtr translator);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern LouisStatus louis_translate(
        TranslatorHandle translator, byte[] input, nuint len, uint modes, IntPtr cursor, out IntPtr result);

    // The output is owned by the result and valid until louis_result_free.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_result_output(IntPtr result, out nuint len);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern void louis_result_free(IntPtr result);

    // Per thread, valid until the next louis_* call on the same thread: read it straight after the failure.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_last_error();

    // A static string owned by louis-capi, so it is marshalled as IntPtr and never freed.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_version();
    #endregion

    /// <summary>
    /// Creates an engine for the given bundled table file names, compiling the forward translator now so a
    /// broken table fails here. The backward translator is compiled on the first back-translation.
    /// </summary>
    /// <exception cref="LouisException">louis-rs could not read or compile the tables.</exception>
    internal static LouisRsEngine Create(IReadOnlyList<string> tableNames, string tablesFolder, string displayName) {
        string[] names = [.. tableNames];
        TranslatorHandle forward = GetTranslator(names, tablesFolder, displayName, Forward);
        return new LouisRsEngine(names, tablesFolder, displayName, forward);
    }

    /// <summary>The version of louis-rs, such as <c>0.4.1</c>.</summary>
    internal static string GetVersion() => Marshal.PtrToStringUTF8(louis_version()) ?? string.Empty;

    /// <summary>Drops every cached translator. Engines that hold one keep it until they are collected.</summary>
    internal static void ClearCache() => Cache.Clear();

    internal string Translate(string text) => Run(forward, text, ForwardModes);

    internal string BackTranslate(string braille) {
        if (braille.Length == 0) {
            return string.Empty;
        }

        return Run(GetTranslator(tableNames, tablesFolder, displayName, Backward), braille, BackwardModes);
    }

    private string Run(TranslatorHandle translator, string input, uint modes) {
        if (input.Length == 0) {
            return string.Empty;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(input);
        LouisStatus status = louis_translate(translator, utf8, (nuint)utf8.Length, modes, IntPtr.Zero, out IntPtr result);
        if (status != LouisStatus.Ok) {
            throw new LouisException($"louis-rs could not translate with the table list '{displayName}': {LastError()}");
        }

        try {
            IntPtr output = louis_result_output(result, out nuint length);
            return Marshal.PtrToStringUTF8(output, checked((int)length));
        } finally {
            louis_result_free(result);
        }
    }

    private static TranslatorHandle GetTranslator(string[] tableNames, string tablesFolder, string displayName, uint direction) {
        var key = (string.Join(",", tableNames), direction);
        Lazy<TranslatorHandle> entry = Cache.GetOrAdd(key, _ => new Lazy<TranslatorHandle>(
            () => Compile(tableNames, tablesFolder, displayName, direction), LazyThreadSafetyMode.ExecutionAndPublication));
        try {
            return entry.Value;
        } catch (LouisException) {
            // Don't keep the failure: a table fixed on disk compiles on the next attempt, as with LibLouis.
            Cache.TryRemove(new KeyValuePair<(string, uint), Lazy<TranslatorHandle>>(key, entry));
            throw;
        }
    }

    private static TranslatorHandle Compile(string[] tableNames, string tablesFolder, string displayName, uint direction) {
        var names = new IntPtr[tableNames.Length];
        IntPtr folder = IntPtr.Zero;
        try {
            for (int i = 0; i < tableNames.Length; i++) {
                names[i] = Marshal.StringToCoTaskMemUTF8(tableNames[i]);
            }

            // UTF-8, as louis-rs opens files through Rust's standard library: no ANSI code page, so unlike
            // LibLouis the tables folder needs no 8.3 short form.
            folder = Marshal.StringToCoTaskMemUTF8(tablesFolder);
            LouisStatus status = louis_translator_new(names, (nuint)names.Length, [folder], 1, direction, out TranslatorHandle translator);
            if (status != LouisStatus.Ok) {
                string error = LastError();
                translator.Dispose();
                string purpose = direction == Forward ? "translation" : "back-translation";
                throw new LouisException($"louis-rs could not compile the table list '{displayName}' for {purpose}: {error}");
            }

            return translator;
        } finally {
            foreach (IntPtr name in names) {
                Marshal.FreeCoTaskMem(name);
            }

            Marshal.FreeCoTaskMem(folder);
        }
    }

    private static string LastError() => Marshal.PtrToStringUTF8(louis_last_error()) ?? "no error message";

    /// <summary>A compiled louis-rs translator, freed with <c>louis_translator_free</c>.</summary>
    private sealed class TranslatorHandle: SafeHandleZeroOrMinusOneIsInvalid {
        public TranslatorHandle() : base(ownsHandle: true) {
        }

        protected override bool ReleaseHandle() {
            louis_translator_free(handle);
            return true;
        }
    }
}
