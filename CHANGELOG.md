# SharpLouis Change Log

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added ✨

- Native AOT and trimming support. The assembly is now marked AOT-compatible and trimmable, and an
  application published with `PublishAot` can use the whole API with no trim or AOT warnings from
  SharpLouis.
- Emphasis on the louis-rs engine: `TranslateStringWithTypeForms` and
  `BackTranslateStringWithTypeForms` no longer throw `NotSupportedException` there, and take and give
  the same typeforms as on LibLouis, through the emphasis API louis-capi 0.1.1 adds. `TypeForm.NoTranslate`
  and `TypeForm.NoContract` still throw on louis-rs, which has no counterpart of them. With an italic
  word and a bold phrase, louis-rs gives the same braille as LibLouis for 251 of the 253 tables it
  loads. Back-translated, louis-rs reports exactly the emphasized characters, where LibLouis carries
  each stretch on to the following space.
- The engine parity tool also compares the two engines with emphasis.

### Changed

- Upgraded the experimental louis-rs engine to louis-rs **0.4.2**, through louis-capi **0.1.1** (from
  louis-rs 0.4.1 and louis-capi 0.1.0). Compared with LibLouis over every bundled table, louis-rs now
  gives the same braille for 251 of the 253 tables it loads (up from 248) and the same text back for
  167 of 198 (up from 153). See the
  [louis-rs 0.4.2 changelog](https://github.com/liblouis/louis-rs/blob/main/CHANGELOG.md) and the
  [louis-capi 0.1.1 release notes](https://github.com/liblouis/louis-capi/releases/tag/v0.1.1).

### Fixed 🐛

- `TableCollection.PopulateFromJson` threw `InvalidOperationException` in a Native AOT application,
  because it read `tables.json` through reflection-based serialization. It now uses `System.Text.Json`
  source generation. Translation itself already worked there.

## [3.2.0] — 2026-12-03

Adds louis-rs, the Rust reimplementation that is to replace LibLouis from late 2027, as a second,
experimental engine. LibLouis stays the default, and nothing changes for code that doesn't ask for
louis-rs.

### Added ✨

- An experimental louis-rs engine: louis-rs 0.4.1, through its C API louis-capi 0.1.0, shipped as
  `louis_capi.dll` next to `liblouis.dll` and reading the same bundled tables. Choose it with
  `BrailleTranslator.Create(tableNames, BrailleEngine.LouisRs)` or the matching `TryCreate` overload.
  `BrailleEngine.LouisRs` is marked `[Experimental]`, so using it reports `SHARPLOUIS001` until you
  suppress that diagnostic. `TranslateString` and `BackTranslateString` work; the typeform methods,
  `CharsToDots` and `DotsToChars` throw `NotSupportedException` on this engine for now. See "The
  louis-rs engine" in the README.
- `BrailleEngine`, `BrailleTranslator.Engine` and `BrailleTranslator.GetVersion(BrailleEngine)`.
- The sample takes `--engine liblouis|louis-rs`.

### Changed

- `ClearTableCache` also clears the louis-rs engine's cache of compiled tables.

## [3.1.0] — 2026-12-03

Upgrades the bundled LibLouis to 3.40.0 and fixes three long-standing bugs in how SharpLouis calls it:
emphasis, back-translation with many tables, and characters outside the Basic Multilingual Plane. The
public API is unchanged.

### Added ✨

- Upgraded the bundled native LibLouis to **3.40.0** (from 3.39.0), still built for Windows x64 with
  UTF-32 (UCS-4) support, and refreshed all bundled translation tables to match: 486 files, up from
  478. New in this LibLouis release: Kyrgyz (`ky-g1.utb`), Ukrainian with European letters
  (`uk-eu.utb`), Spanish tables updated to the current Comisión Braille Española standards, with new
  ones for chess (`es-chess.utb`), 8-dot mathematics (`es-math-8dots.utb`) and 8-dot chemistry
  (`es-chem-8dots.utb`), entry tables for Galician (`gl.tbl`) and Basque (`eu.tbl`), better
  back-translation of UEB capitals, several memory-safety fixes, and more. See the
  [LibLouis 3.40.0 release notes](https://github.com/liblouis/liblouis/releases/tag/v3.40.0).

### Removed 🗑️

- `es.tbl` is gone, because LibLouis 3.40.0 merged it into `es-g1.ctb`. Creating a translator for
  `es.tbl` now throws `FileNotFoundException`; use `es-g1.ctb`, which now carries the Spanish
  uncontracted metadata that `es.tbl` used to.

### Fixed 🐛

- `TranslateStringWithTypeForms` and `BackTranslateStringWithTypeForms` handed LibLouis a typeform
  buffer of the wrong element size: `TypeForm` is a 32-bit enum, LibLouis's `formtype` a 16-bit
  value. LibLouis therefore read every other character as plain text, so emphasis came out as
  scattered symbol indicators instead of one word or passage indicator, and the typeforms reported by
  back-translation were paired up. Both methods now give LibLouis 16-bit typeforms. `TypeForm` itself
  is unchanged.
- `BackTranslateString` and `BackTranslateStringWithTypeForms` returned only blanks for 28 bundled
  tables, among them every comp6 and comp8 computer braille table, NABCC, Welsh grade 1, Macedonian,
  Bulgarian, Georgian, IPA and the cuneiform tables. Back-translation passed LibLouis no mode, so
  LibLouis decoded the Unicode braille input through the table's display table, which only some
  tables define for Unicode braille. It now reads the input as Unicode braille dots, as translation
  writes them.
- Text containing a character outside the Basic Multilingual Plane, such as an emoji, made LibLouis
  read past the end of the input: the input length was counted in UTF-16 chars, but the UTF-32 build
  of LibLouis counts one widechar for each such character. `CharsToDots`, for example, returned an
  extra cell made from whatever followed the input in memory. The length is now counted in widechars,
  and typeforms are converted between LibLouis's indices and the string's, so they stay indexed like
  the .NET string in both directions.

## [3.0.0] — 2026-09-02

Upgrades the bundled LibLouis to 3.39.0 and reworks translation table metadata to carry what LibLouis
actually declares. The metadata rework contains breaking API changes (see **Changed** below), so this
is a major version bump from 2.0.2.

### Added ✨

- Upgraded the bundled native LibLouis to **3.39.0** (from 3.38.0), still built for Windows x64 with
  UTF-32 (UCS-4) support, and refreshed all bundled translation tables to match — 478 files, up from
  472. New in this LibLouis release: braille for Haitian Creole (`ht-g1.utb`) and English as used in
  New Zealand following Braille Authority of New Zealand Aotearoa Trust policy (`en-nz-g1.utb`,
  `en-nz-g2.ctb`), Russian mathematical braille, an overhauled Portuguese grade 1 table, better
  back-translation for the Bulgarian, Italian and Biblical Hebrew tables, and more. See the
  [LibLouis 3.39.0 release notes](https://github.com/liblouis/liblouis/blob/master/NEWS).
- `TranslationTable` now carries the metadata LibLouis declares but SharpLouis previously discarded:
  `IndexName` (the sort-friendly "Language, qualifiers" form), `Region`, `Grade`, `System`, `Variant`,
  `Version`, `Locale` and `UnicodeRange`.
- `TranslationTable.MatchesLanguage()` and `MatchesRegion()`, plus the static `LanguageRange` class
  they are built on, match a language tag against a table's declared ranges per
  [RFC 4647 extended filtering](https://datatracker.ietf.org/doc/html/rfc4647#section-3.3.2) — the
  same rule LibLouis applies in `lou_findTable`.
- `TranslationTable.IsOfType()` and `IsGrade()`.
- `TableCollection.FindByRegion()`, `FindComputer()` and `FindByGrade()`.

### Fixed 🐛

- Two translation tables were **missing from `tables.json` entirely**: `ancient-languages-us.utb` and
  `ancient-languages-borger.utb`. The jsonifier picked metadata lines by substring, so the word
  "language" inside those tables' display names shadowed their real language fields and the tables
  were filtered out as having no language. Both are now present, with all thirty-six of their
  languages.
- Tables that declare a metadata key more than once are no longer truncated to its first value. The
  LibLouis manual is explicit that "the same key may appear multiple times in a table", and 22 bundled
  tables declare several languages — Israeli braille (`he-IL.utb`) declares Hebrew, Arabic and English,
  and it was previously discoverable only as Hebrew. Likewise the Swedish and Elfdalian 8-dot tables
  declare both a `computer` and a `literary` type, of which only the first survived.
- `TableCollection.ListLanguages()` now returns real names for the remaining language codes no
  .NET/ICU culture names — including `jpa` (Jewish Palestinian Aramaic), `oar` (Old Aramaic), `obm`
  (Moabite) and `xdm` (Edomite). Codes ICU does resolve today are curated as well, so the names no
  longer depend on the ICU version of the host.

### Changed ⚠️

- `TranslationTable` is now a `sealed record` (a reference type) rather than a `readonly record
  struct` (breaking change). Value equality is preserved, and comparing two instances compares
  `Languages` and `TableTypes` element by element. `FindByFileName` still returns
  `TranslationTable?`, but that is now a nullable reference, so `table.Value.DisplayName` becomes
  `table.DisplayName`.
- `TranslationTable` is constructed with an object initializer rather than positionally, and
  `FileName`/`DisplayName` are `required` (breaking change). Replace
  `new TranslationTable("x.ctb", "Display", "en", "literary", "no", "both", 6)` with
  `new TranslationTable { FileName = "x.ctb", DisplayName = "Display", Languages = ["en"], TableTypes = ["literary"], ContractionType = "no", Direction = "both", DotsMode = 6 }`.
- `TranslationTable.Language` (a `string`) is replaced by `Languages` (an `IReadOnlyList<string>`), and
  `TableType` (a `string?`) by `TableTypes` (breaking change). Use `MatchesLanguage()` and
  `IsOfType()`/`IsLiteraryBraille()` rather than comparing the old scalars.
- `TableCollection.FindByLanguage()` now matches RFC 4647 extended language ranges instead of
  comparing strings (breaking change in behavior). `FindByLanguage("en-GB")` now finds the tables
  that declare plain `en`, and `FindByLanguage("ar")` now finds Israeli braille. Matching is
  asymmetric, so a bare `akk` does not find a table declaring only `akk-Latn`.
  Note that `FindByLanguage("en-GB")` deliberately returns *every* English table: no LibLouis table
  narrows its language to `en-GB`, because the country is declared in the separate `region` field. To
  select the specifically British tables, filter by region —
  `FindByLanguage("en").FindByRegion("en-GB")`. See "Language or region?" in the README, which also
  covers why Unified English Braille declares no region.
- `tables.json` gains the new fields and renames `Language`/`TableType` to the array-valued
  `Languages`/`TableTypes`. It is regenerated by
  [LLJT](https://github.com/accessmind/liblouis-jsonify-tables), which was updated in step; if you
  read the file directly rather than through `TableCollection`, update your reader.

## [2.0.2] — 2026-07-07

### Fixed 🐛

- `TableCollection.ListLanguages()` now returns real names for several ISO 639-2/3 codes that LibLouis
  ships tables for but no .NET/ICU culture can name — `dra` (Dravidian), `hbo` (Classical Hebrew),
  `mun` (Munda), `ovd` (Elfdalian), and `smi` (Sami). They previously surfaced as the bare code (for
  example a language picker showing "ovd" instead of "Elfdalian").

## [2.0.1] — 2026-07-06

### Fixed 🐛

- `TableCollection.FindByLanguage()` and `FindLiterary()` are now non-destructive: each returns a new
  collection and leaves the receiver unchanged, matching the documented fluent interface. They
  previously mutated the collection in place, so reusing a populated instance for a second query gave
  wrong results — for example `ListLanguages()` after `FindLiterary()` listed only the languages that
  have a literary table, silently dropping the rest.

## [2.0.0] — 2026-07-04

This release contains several breaking API changes (see **Changed** below), so it is a major version
bump from 1.1.0.

### Fixed 🐛

- Fixed native buffer handling in `TranslateString`/`BackTranslateString` that could corrupt memory or crash with an `AccessViolationException` on longer inputs: the output length is now passed to LibLouis as a count of `widechar` elements rather than bytes, and the unused `typeform`/`spacing` arguments are now passed as `NULL` instead of empty buffers.
- `BrailleTranslator.GetVersion()` now returns the native LibLouis version instead of throwing `NotImplementedException` (and no longer frees LibLouis-owned memory).
- `BrailleTranslator.Create()` now validates each requested table by its bundled file name only and hands LibLouis exactly the names it validated, so a rooted or relative path can no longer bypass the bundled-table check, and stray whitespace in a comma-separated list no longer passes validation only to fail inside LibLouis.
- The native `liblouis` load probe in `BrailleTranslator.Create()` now releases its load reference, so repeated translator creation no longer leaks a module reference.
- `TableCollection` now resolves `tables.json` against the application base directory, so it works regardless of the current working directory.
- `TableCollection.ListLanguages()` no longer throws when a table uses a language code that is not a recognized .NET culture (for example `awa` or `cop`).
- `TableCollection.FindByFileName()` now returns `TranslationTable?` and yields `null` on a miss instead of a default-initialized struct.
- Translation tables are now found even when the application runs from a directory with a non-ASCII path (for example a non-Latin Windows user name). LibLouis takes table paths as an ANSI `char*`, which would corrupt such a path; the translator now hands it the ASCII 8.3 short-path form instead.

### Changed ⚠️

- Renamed the main `Wrapper` class to `BrailleTranslator` (breaking change). Update `Wrapper.Create`/`Wrapper.TryCreate` call sites to `BrailleTranslator.Create`/`BrailleTranslator.TryCreate`; the instance methods are unchanged.

- Upgraded the target framework to .NET 10. The library targets plain `net10.0` (so any `net10.0`
  consumer can reference it) and declares its Windows-only native dependency via
  `[assembly: SupportedOSPlatform("windows")]` plus the `runtimes/win-x64/native` asset, which gives
  cross-platform callers a compile-time hint rather than a hard reference block.
- `BrailleTranslator` no longer implements `IDisposable` (breaking change). A translator owns no per-instance
  unmanaged resource, so there was nothing to dispose; the previous `Dispose()` called the
  process-global `lou_free`, which could wipe the shared table cache used by other live translators.
  Remove `using` from translator creation.
- Renamed the static `Free()` to `BrailleTranslator.ClearTableCache()` (breaking change) and documented
  it as the optional, process-global table-cache reset it actually is.
- The translation methods now return the result `string` and throw `LouisException` on a genuine
  native failure, instead of returning `bool` with an `out` parameter and silently swallowing the
  reason (breaking change). `CharsToDots`, `DotsToChars`, `TranslateString`, `BackTranslateString`,
  `TranslateStringWithTypeForms(string, TypeForm[])`, and
  `BackTranslateStringWithTypeForms(string) -> (string Text, TypeForm[] TypeForms)` are affected.
- `BrailleTranslator.Create()` now throws a descriptive exception (`ArgumentException`, `DllNotFoundException`,
  `DirectoryNotFoundException`, `FileNotFoundException`, or `LouisException`) instead of returning a
  bare `null`, and validates/compiles the requested table up front so failures surface at creation
  rather than on the first translation (breaking change). A new `BrailleTranslator.TryCreate(string, out BrailleTranslator?)`
  provides the non-throwing probe.
- All native calls are now serialized internally, so a `BrailleTranslator` is safe to share across threads.
- Output buffers now grow and retry automatically, so long inputs can no longer be silently truncated.
- `TranslationTable.ContractionType`, `TableType`, and `Direction` are now nullable to reflect tables that declare no such metadata; a table with no declared direction is treated as bidirectional.
- Renamed `TranslationTable.isEightDot()` to `IsEightDot()` and `TranslationDirection.both` to `TranslationDirection.Both` for naming consistency (breaking change).
- Removed debug-only scaffolding from the public surface and internals (the `TypeForm.Hex5c5c` member, buffer-pinning checks, and diagnostic helpers).
- The package now ships XML documentation and a symbol package, and enables SourceLink and deterministic builds.
- Updated the bundled LibLouis native library and translation tables to LibLouis 3.38.

### Added ✨

- Added an xUnit test suite (`tests/SharpLouis.Tests`) covering end-to-end native translation,
  table-collection filtering, metadata predicates, and the enum ABI values.

## [1.1.0] — 2025-12-27

### Fixed 🐛

- Corrected how the native library and translation tables are delivered to consumers, via
  [Fix LibLouis bundling](https://github.com/accessmind/sharp-louis/pull/1) and
  [Fix LibLouis NuGet package DLL placement](https://github.com/accessmind/sharp-louis/pull/4).

## [1.0.0] — 2024-06-04

- Initial release.

[2.0.0]: https://github.com/accessmind/sharp-louis/compare/v1.1.0...v2.0.0
[1.1.0]: https://github.com/accessmind/sharp-louis/compare/v1.0.0...v1.1.0
[1.0.0]: https://github.com/accessmind/sharp-louis/releases/tag/v1.0.0
