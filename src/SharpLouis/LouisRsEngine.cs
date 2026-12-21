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

    // TypeForm.ComputerBraille is bit 10, louis-rs's computer_braille class; the bits below it are the
    // classes the tables declare. louis-rs has nothing for the bits above it.
    private const int ComputerBrailleBit = 10;
    private const string ComputerBrailleClass = "computer_braille";
    private const int Unsupported = (int)(TypeForm.NoTranslate | TypeForm.NoContract);

    private static readonly ConcurrentDictionary<(string Tables, uint Direction), Lazy<TranslatorHandle>> Cache = new();

    private readonly string[] tableNames;
    private readonly string tablesFolder;
    private readonly string displayName;
    private readonly TranslatorHandle forward;
    private string[]? emphasisClasses;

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

    // Emphasis of ClassName over the characters [Start, End), counted in Unicode scalar values.
    [StructLayout(LayoutKind.Sequential)]
    private struct LouisEmphasisSpan {
        public IntPtr ClassName;
        public nuint Start;
        public nuint End;
    }

    // The classes the tables declare with emphclass, in declaration order: an array of len UTF-8 C strings
    // owned by the translator.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_translator_emphasis_classes(TranslatorHandle translator, out nuint len);

    // louis_translate with no spans, which is what louis-capi's own louis_translate calls.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern LouisStatus louis_translate_with_emphasis(
        TranslatorHandle translator, byte[] input, nuint len, uint modes, IntPtr cursor,
        LouisEmphasisSpan[]? emphasis, nuint nEmphasis, out IntPtr result);

    // The output is owned by the result and valid until louis_result_free.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_result_output(IntPtr result, out nuint len);

    // Backward, the emphasis the braille indicates in the output, owned by the result like the output.
    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr louis_result_emphasis(IntPtr result, out nuint len);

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

    /// <summary>The version of louis-rs, such as <c>0.4.2</c>.</summary>
    internal static string GetVersion() => Marshal.PtrToStringUTF8(louis_version()) ?? string.Empty;

    /// <summary>Drops every cached translator. Engines that hold one keep it until they are collected.</summary>
    internal static void ClearCache() => Cache.Clear();

    internal string Translate(string text) => Run(forward, text, ForwardModes, [], out _);

    /// <summary>
    /// Translates with emphasis. LibLouis gives typeform bit <c>1 &lt;&lt; i</c> to the i-th class a table
    /// declares with <c>emphclass</c>, so <see cref="TypeForm.Italic"/> to <see cref="TypeForm.Emphasis10"/>
    /// become spans of the first to tenth declared class, whatever their names, and a bit for a class the
    /// table doesn't declare is ignored, as in LibLouis. <see cref="TypeForm.ComputerBraille"/> becomes
    /// louis-rs's <c>computer_braille</c> class, which needs no declaration.
    /// </summary>
    /// <exception cref="NotSupportedException">A typeform has <see cref="TypeForm.NoTranslate"/> or <see cref="TypeForm.NoContract"/>.</exception>
    internal string Translate(string text, TypeForm[] typeForms) {
        int[] scalarForms = ToScalarIndexed(text, typeForms);
        if (Array.Exists(scalarForms, f => (f & Unsupported) != 0)) {
            throw new NotSupportedException(
                "TypeForm.NoTranslate and TypeForm.NoContract are not available on the louis-rs engine: louis-rs has no counterpart of them.");
        }

        var spans = new List<(string Class, int Start, int End)>();
        for (int bit = 0; bit <= ComputerBrailleBit; bit++) {
            string? className = bit == ComputerBrailleBit ? ComputerBrailleClass : bit < EmphasisClasses.Length ? EmphasisClasses[bit] : null;
            if (className is null) {
                continue;
            }

            int mask = 1 << bit;
            for (int start = 0; start < scalarForms.Length; start++) {
                if ((scalarForms[start] & mask) == 0) {
                    continue;
                }

                int end = start + 1;
                while (end < scalarForms.Length && (scalarForms[end] & mask) != 0) {
                    end++;
                }

                spans.Add((className, start, end));
                start = end;
            }
        }

        return Run(forward, text, ForwardModes, spans, out _);
    }

    internal string BackTranslate(string braille) => BackTranslate(braille, out _);

    /// <summary>Back-translates, and reports the emphasis the braille indicates, one typeform per char of the text.</summary>
    internal string BackTranslate(string braille, out TypeForm[] typeForms) {
        typeForms = [];
        if (braille.Length == 0) {
            return string.Empty;
        }

        TranslatorHandle backward = GetTranslator(tableNames, tablesFolder, displayName, Backward);
        string text = Run(backward, braille, BackwardModes, [], out var spans);

        // Spans count Unicode scalar values; the typeforms are indexed like the .NET string, so both chars
        // of a surrogate pair take the typeform of their character.
        var utf16Start = new List<int>(text.Length);
        for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1) {
            utf16Start.Add(i);
        }

        utf16Start.Add(text.Length);
        typeForms = new TypeForm[text.Length];
        foreach (var (className, start, end) in spans) {
            TypeForm form = ToTypeForm(className);
            int last = Math.Min(end, utf16Start.Count - 1);
            for (int i = utf16Start[Math.Min(start, last)]; i < utf16Start[last]; i++) {
                typeForms[i] |= form;
            }
        }

        return text;
    }

    /// <summary>
    /// The emphasis classes the tables declare, in declaration order, as LibLouis numbers typeform bits. Read
    /// on first use; a race only reads the same list twice.
    /// </summary>
    private string[] EmphasisClasses => emphasisClasses ??= ReadEmphasisClasses(forward);

    private static string[] ReadEmphasisClasses(TranslatorHandle translator) {
        IntPtr array = louis_translator_emphasis_classes(translator, out nuint length);
        var classes = new string[checked((int)length)];
        for (int i = 0; i < classes.Length; i++) {
            classes[i] = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(array, i * IntPtr.Size)) ?? string.Empty;
        }

        return classes;
    }

    private TypeForm ToTypeForm(string className) {
        if (className == ComputerBrailleClass) {
            return TypeForm.ComputerBraille;
        }

        int index = Array.IndexOf(EmphasisClasses, className);
        return index is >= 0 and < ComputerBrailleBit ? (TypeForm)(1 << index) : TypeForm.PlainText;
    }

    /// <summary>
    /// Converts typeforms indexed like the .NET string, as the public API takes them, to one per Unicode
    /// scalar value, as louis-capi counts positions. A surrogate pair takes the typeform given for its first
    /// char, as with LibLouis's UTF-32 widechars; characters past the end of the array are plain.
    /// </summary>
    private static int[] ToScalarIndexed(string text, TypeForm[] typeForms) {
        var result = new List<int>(Math.Min(text.Length, typeForms.Length));
        for (int i = 0; i < text.Length && i < typeForms.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1) {
            result.Add((int)typeForms[i]);
        }

        return [.. result];
    }

    private string Run(TranslatorHandle translator, string input, uint modes,
        List<(string Class, int Start, int End)> emphasis, out List<(string Class, int Start, int End)> resultEmphasis) {
        resultEmphasis = [];
        if (input.Length == 0) {
            return string.Empty;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(input);
        var spans = new LouisEmphasisSpan[emphasis.Count];
        try {
            for (int i = 0; i < spans.Length; i++) {
                spans[i] = new LouisEmphasisSpan {
                    ClassName = Marshal.StringToCoTaskMemUTF8(emphasis[i].Class),
                    Start = (nuint)emphasis[i].Start,
                    End = (nuint)emphasis[i].End,
                };
            }

            LouisStatus status = louis_translate_with_emphasis(
                translator, utf8, (nuint)utf8.Length, modes, IntPtr.Zero, spans, (nuint)spans.Length, out IntPtr result);
            if (status != LouisStatus.Ok) {
                throw new LouisException($"louis-rs could not translate with the table list '{displayName}': {LastError()}");
            }

            try {
                IntPtr output = louis_result_output(result, out nuint length);
                string text = Marshal.PtrToStringUTF8(output, checked((int)length));

                IntPtr found = louis_result_emphasis(result, out nuint count);
                int size = Marshal.SizeOf<LouisEmphasisSpan>();
                for (int i = 0; i < checked((int)count); i++) {
                    var span = Marshal.PtrToStructure<LouisEmphasisSpan>(found + (i * size));
                    resultEmphasis.Add((Marshal.PtrToStringUTF8(span.ClassName) ?? string.Empty, checked((int)span.Start), checked((int)span.End)));
                }

                return text;
            } finally {
                louis_result_free(result);
            }
        } finally {
            foreach (LouisEmphasisSpan span in spans) {
                Marshal.FreeCoTaskMem(span.ClassName);
            }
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
