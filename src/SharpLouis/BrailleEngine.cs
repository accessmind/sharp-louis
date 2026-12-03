using System.Diagnostics.CodeAnalysis;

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
/// The native Braille translator behind a <see cref="BrailleTranslator"/>. Both read the same bundled
/// translation tables.
/// </summary>
public enum BrailleEngine {
    /// <summary>LibLouis, the C library SharpLouis has always wrapped. The default.</summary>
    LibLouis = 0,

    /// <summary>
    /// louis-rs, the Rust reimplementation of LibLouis that is to replace it from late 2027, through its C
    /// API (louis-capi). Experimental: it cannot translate with emphasis or convert single characters yet,
    /// and some tables translate differently. See "The louis-rs engine" in the README.
    /// </summary>
    [Experimental(DiagnosticIds.LouisRsEngine, UrlFormat = DiagnosticIds.UrlFormat)]
    LouisRs = 1,
}

/// <summary>The diagnostic IDs SharpLouis reports through <see cref="ExperimentalAttribute"/>.</summary>
internal static class DiagnosticIds {
    public const string LouisRsEngine = "SHARPLOUIS001";
    public const string UrlFormat = "https://github.com/accessmind/sharp-louis#the-louis-rs-engine";
}
