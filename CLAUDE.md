# CLAUDE.md

This file provides guidance for Claude Code when working with the SharpLouis project.

## Project Overview

SharpLouis is a .NET wrapper for LibLouis, the open-source Braille translator library. It provides P/Invoke bindings to the native LibLouis DLL and includes all translation tables.

## Build Commands

```bash
# Build the solution
dotnet build SharpLouis.sln

# Build in Release mode
dotnet build SharpLouis.sln -c Release

# Create NuGet package
dotnet pack src/SharpLouis/SharpLouis.csproj -c Release

# Run the test suite
dotnet test SharpLouis.sln

# Verify formatting the way CI does (the .NET workflow fails on any diff)
dotnet format --verify-no-changes
```

## Project Structure

- `SharpLouis.sln` - Solution file at repository root
- `README.md` - The public face of the project: badges, a Features section, the full API reference
  and the "Language or region?" guidance. Treat it as user-facing documentation, not notes — when
  the API or the bundled LibLouis version changes, it changes too
- `CHANGELOG.md` - [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) history, one section per
  released version. Packed into the NuGet package alongside the README (see the csproj `docs`
  `PackagePath`), so it must be updated *before* the release tag is pushed, not after
- `CONTRIBUTING.md` - Contribution guidance, linked from the README
- `GitVersion.yml` - Tag-driven versioning config (`ManualDeployment` mode; see the memory note on
  why `branches: main:` stays as it is)
- `src/SharpLouis/` - Main project directory
  - `SharpLouis.csproj` - Project file with all build configuration
  - `BrailleTranslator.cs` - Main translator class with the LibLouis P/Invoke declarations and translation methods
  - `BrailleEngine.cs` - Engine enum: `LibLouis` (default) or `LouisRs`, which is `[Experimental]`
    (`SHARPLOUIS001`, linked to the README's "The louis-rs engine" section)
  - `LouisRsEngine.cs` - The louis-rs engine through louis-capi: UTF-8 P/Invoke, a process-wide cache of
    compiled translators per table list and direction, `SafeHandle`-owned native translators
  - `TableCollection.cs` - Fluent API for filtering translation tables (filters are non-destructive: `FindByLanguage`/`FindLiterary` return a new collection and leave the receiver unchanged, so one populated collection can be reused for several independent queries)
  - `TablesJsonContext.cs` - `System.Text.Json` source-generation context for `tables.json`. The library is
    `IsAotCompatible`, so JSON must go through it, never through reflection-based `JsonSerializer` calls
  - `TranslationTable.cs` - Translation table metadata (a `sealed record` with hand-written value
    equality, because `Languages` and `TableTypes` are lists and record-synthesized equality would
    compare those by reference)
  - `LanguageRange.cs` - RFC 4647 extended-filtering match for the `language` and `region` metadata,
    which LibLouis declares as extended language ranges (`*-IL`, `akk-Latn`, `*-fonipa`)
  - `TranslationModes.cs` - Translation mode flags enum
  - `TypeForm.cs` - Typeform enum for emphasis styles
  - `NativeFunctions.cs` - Enum for native function selection
  - `LouisException.cs` - Thrown when LibLouis itself fails (a table it cannot compile, a
    translation it rejects). Missing prerequisites deliberately do *not* use it — they surface as
    `DllNotFoundException`, `DirectoryNotFoundException` or `FileNotFoundException`
  - `BrailleTranslationTable/` - Metadata structures
    - `BrailleContraction.cs` - Contraction type constants
    - `BrailleMode.cs` - Dots mode constants (6-dot, 8-dot)
    - `BrailleType.cs` - Braille type constants
    - `TranslationDirection.cs` - Translation direction constants
  - `build/AccessMind.SharpLouis.targets` - MSBuild targets for NuGet package consumers
  - `LibLouis/` - Native assets
    - `liblouis.dll` - Windows x64 native library
    - `louis_capi.dll` - louis-capi (the C API of louis-rs), Windows x64, built from `native/louis-capi`
      with a static C runtime so it needs no Visual C++ runtime. Committed from the "Native" workflow's
      artifact. Currently louis-capi 0.1.1 / louis-rs 0.4.2
    - `tables.json` - Metadata for all translation tables
    - `tables/` - 400+ Braille translation table files (currently 486, from LibLouis 3.40.0)
- `tests/SharpLouis.Tests/` - xUnit test project (`net10.0-windows`)
  - `BrailleTranslatorTests.cs` - End-to-end translation tests against the real native `liblouis.dll`
  - `TableCollectionTests.cs` - `tables.json` parsing and fluent filtering
  - `TranslationTableTests.cs` - Pure metadata-predicate logic
  - `EnumTests.cs` - Guards `TranslationModes`/`TypeForm` values against `liblouis.h`
  - `LanguageRangeTests.cs` - RFC 4647 §3.3.2 matching, including the wildcard and singleton cases
  - `LouisRsEngineTests.cs` - The louis-rs engine end to end, mostly by comparison with LibLouis
  - `NativeCollection.cs` - The xUnit collection that serializes every native-touching test class
  - The `.csproj` turns reflection-based JSON off, as in a Native AOT app, so a regression in reading
    `tables.json` fails the tests
  - The `.csproj` copies `liblouis.dll` and `louis_capi.dll` (to output root) and `LibLouis/` tables into the test
    output so the translator resolves them exactly as a real consumer would
- `samples/SharpLouis.Sample/` - Runnable console demo (pick a table, direction, engine and input
  string), linked from the README's Quick Start. It is part of the solution, so a breaking API change
  breaks the build here too — keep it compiling
- `tools/SharpLouis.EngineParity/` - Maintenance tool comparing LibLouis and louis-rs over every bundled
  table; its figures are quoted in the README. Part of the solution, not shipped
- `native/louis-capi/` - The recipe for `louis_capi.dll`: a Cargo crate re-exporting louis-capi from
  crates.io, which Dependabot watches. `Get-LouisRsVersion.ps1` prints the louis-rs version a DLL
  reports, or the one `Cargo.lock` resolves

## Key Architecture Points

### Native Interop
- P/Invoke declarations are in the `#region DllImport` in `BrailleTranslator.cs`
- The native library is referenced by bare name (`liblouis`) and located by the standard .NET native-library resolver (shipped as a `runtimes/win-x64/native` NuGet asset); it is not a hard-coded path, so it works next to the exe and under single-file publish
- Uses `CallingConvention.StdCall` with `CharSet.Unicode`
- LibLouis's `formtype` is 16-bit while `TypeForm` is an `int` enum: typeforms cross the boundary as a
  `ushort[]`, never as `TypeForm[]`. Lengths are widechar counts (UTF-32), not `string.Length`
- louis-capi (`louis_capi`) is called the same way, by bare name, but takes UTF-8 and returns owned
  results; `BrailleEngine.LouisRs` routes the translation and typeform methods there and makes
  `CharsToDots` and `DotsToChars` throw `NotSupportedException`
- louis-capi takes emphasis as class-name spans, not typeforms. LibLouis gives typeform bit `1 << i` to
  the i-th `emphclass` a table declares, whatever its name, so `LouisRsEngine` maps bits 0–9 to
  `louis_translator_emphasis_classes()[i]` by position (never by the names italic/underline/bold) and
  `ComputerBraille` to louis-rs's `computer_braille` class. `NoTranslate` and `NoContract` have no
  louis-rs counterpart and throw `NotSupportedException`. Spans and positions count Unicode scalar
  values, so surrogate pairs are converted both ways
- Requires `AllowUnsafeBlocks` for pointer operations

### NuGet Packaging
- The package version is derived from git tags by GitVersion (`GitVersion.yml`), not set in the csproj
- Native DLL goes to `runtimes/win-x64/native/` in the package
- Tables go to `content/LibLouis/` in the package
- `build/AccessMind.SharpLouis.targets` copies files to consumer's output directory
- Targets are included in both `build/` and `buildTransitive/` for transitive dependency support

### Build Configuration (CI-scoped)
Several build settings are deliberately **scoped to CI** via `Condition="'$(GITHUB_ACTIONS)' == 'true'"`,
because CI (full git history, `github.com` remote) is the warning-clean source of truth while local
developer builds stay lenient. Do **not** remove this scoping to make local builds behave like CI.
- `TreatWarningsAsErrors` — on only in CI, so environment-specific warnings don't hard-fail local builds.
- `ContinuousIntegrationBuild` — on only in CI (deterministic/normalized build paths).
- **Symbols & SourceLink** — the package ships `snupkg` symbols (`IncludeSymbols` +
  `SymbolPackageFormat`) with `Microsoft.SourceLink.GitHub` so consumers can step into library source
  from GitHub. `EnableSourceLink` is turned **off** off CI: a developer's git remote may be an SSH host
  alias (e.g. `github:`) that SourceLink's GitHub provider can't resolve, which otherwise emits a benign
  "source control information is not available" warning. SourceLink only matters for the CI-published
  package, so local builds skip it.

### Continuous Integration
`.github/workflows/dotnet.yml` runs on pushes to `master` and on pull requests: restore,
`dotnet format --verify-no-changes`, build, test. The formatting check is a hard gate, so run it
locally before pushing. The README's build-status badge is wired to this file **by name**
(`actions/workflows/dotnet.yml/badge.svg?branch=master`) — renaming the workflow file or the default
branch silently breaks the badge, so update the README in the same commit if you ever do.

Two more workflows serve the native engines (see Upgrading the native engines):
- `.github/workflows/native.yml` ("Native") runs on pull requests touching `native/**` or the
  committed `louis_capi.dll`, and on demand: builds the DLL, uploads it as the `louis_capi-dll`
  artifact, runs the parity check (figures in the run summary) and the tests with it, and fails while
  the committed DLL is not the louis-rs version `Cargo.lock` resolves.
- `.github/workflows/liblouis-watch.yml` ("LibLouis watch") runs weekly and on demand, and opens an
  `Upgrade to LibLouis X.Y.Z` issue for a LibLouis release the README does not name yet.

### Release Process
Cutting a release is deliberate but fully automatic once started: push a `v*` git tag (GitVersion
resolves the version from it) and the `.github/workflows/release.yml` workflow does everything else,
publishing without further confirmation. **Pushing the tag is the point of no return** — nuget.org
versions are immutable. Two config files are involved — they share the name `release.yml` but are
unrelated:

- `.github/workflows/release.yml` — the GitHub Actions **workflow** (only files under
  `workflows/` run). Two jobs:
  1. `build-test` — runs automatically on the tag: restore, build, test, pack. Its **Show packed
     package** step writes the real `.nupkg` filename (with its GitVersion-resolved version) to the
     run summary, and uploads the package as a build artifact so `publish` reuses the identical bytes.
  2. `publish` — `needs: build-test` and declares `environment: nuget`. It runs straight after
     `build-test` with no approval pause; the `environment:` key stays because the nuget.org
     trusted-publishing policy pins it (removing it breaks the OIDC exchange). It publishes to
     NuGet via **Trusted Publishing** (see below) and creates the GitHub release. It has no
     checkout; `gh` locates the repo via `GH_REPO` and generates notes server-side. A tag with a
     `-` suffix (e.g. `v1.2.3-beta.1`) is marked `--prerelease`.
- `.github/release.yml` — **not** a workflow. GitHub reads this exact path to group the
  auto-generated release notes by PR label (`--generate-notes` consumes it). Categories: Breaking
  Changes, New Features (`feature`), Enhancements (`enhancement`), Bug Fixes, Documentation,
  Dependencies, Other. Dependabot PRs are excluded by author, so the Dependencies category only
  collects manual dependency bumps (e.g. a LibLouis native DLL refresh) labeled `dependencies`.

**Trusted Publishing (no stored API key):** the `publish` job uses `NuGet/login@v1` with
`permissions: id-token: write` to exchange a GitHub OIDC token for a short-lived (1 hour,
single-use) nuget.org API key at push time. There is deliberately **no `NUGET_API_KEY` secret** —
nothing long-lived to leak or rotate. The security comes from a trusted-publishing policy on
nuget.org bound to the repo owner ID, and it must be configured before the first tag or the push
step fails.

Required setup (one-time):
- A `nuget` environment (Settings → Environments). It must exist because the trusted-publishing
  policy pins it by name, but it deliberately has **no required reviewers** — releases publish
  unattended. Configure:
  - **Deployment branches and tags** set to *Selected branches and tags* with a **Tag** rule
    `v*` — defense-in-depth so the environment can only ever be entered from a version tag, even if
    a future workflow or trigger change tried to reach `environment: nuget` from a branch. `*` is a
    glob (matches any run of characters except `/`), not regex.
- A trusted-publishing policy on nuget.org (username → Trusted Publishing): Repository Owner,
  Repository `sharp-louis`, Workflow File `release.yml` (filename only, no path), Environment
  `nuget`.
- A `NUGET_USER` **environment secret** on `nuget` holding the nuget.org profile name (not the
  email). It is not a credential — the policy binding is what authorizes publishing — but a secret
  keeps it masked in the public repo's logs rather than a plaintext variable.

NuGet versions are immutable once pushed and nothing stands between the tag and the push, so verify
the version GitVersion will resolve **before** creating the tag. The **Show packed package** summary
is a record of what shipped, not a chance to stop it.

### Translation Tables
- Tables are loaded from `LibLouis\tables\` relative to the DLL
- `tables.json` contains metadata parsed by `TableCollection.PopulateFromJson()`. It is generated by
  the **lljt** tool in the sibling `liblouis-jsonify-tables` repo, so a schema change there and the
  matching change to `TranslationTable` must land together
- LibLouis metadata keys **may repeat within one table** (the manual says so explicitly): 22 bundled
  tables declare several `language:` values (`he-IL.utb` declares he/ar/en; `ancient-languages-us.utb`
  declares 36) and 8 declare two `type:` values. Never model a metadata key as single-valued without
  checking the corpus first
- Table files have extensions: `.ctb`, `.utb`, `.cti`, `.uti`, `.dis`, `.dic`, `.tbl`
- The bundled LibLouis version and the table count are written out in **three** places that must move
  together on an upgrade: this file (Project Structure), the README's **Features** section, and the
  README's **Limitations and Particularities** section. Currently 3.40.0 / 486 tables
- Likewise the bundled louis-rs version (with its louis-capi version) appears in this file (Project
  Structure), the README's **Features**, **Limitations and Particularities** and **The louis-rs engine**
  sections, and the `GetVersion_ReportsTheBundledLouisRs` test. The louis-rs section also quotes parity
  figures (identical tables forward and backward) that must be remeasured on any upgrade of either engine.
  Currently louis-rs 0.4.2 / louis-capi 0.1.1

## Upgrading the native engines

Step-by-step instructions for Claude, written to be followed in a later session. The user is blind
and uses JAWS: report in plain prose, put any command they must run on the clipboard (see the global
CLAUDE.md), and never present results as tables. Work on a branch from an up-to-date master, open a
pull request, and release only when asked (see Release Process). Neither upgrade alone is a major
version: a table LibLouis removes is a **Removed** changelog entry (precedent: `es.tbl` in 3.1.0).

How an upgrade arrives:
- **LibLouis**: the "LibLouis watch" workflow opens an issue titled `Upgrade to LibLouis X.Y.Z`.
- **louis-rs / louis-capi**: Dependabot opens a pull request bumping `native/louis-capi` (group
  `louis-rs`), and the "Native" workflow fails on it until the rebuilt DLL is committed.

### LibLouis

1. Read the release notes (`gh release view vX.Y.Z -R liblouis/liblouis`) and, in the user's clone
   `../liblouis` (remote `main` is upstream liblouis/liblouis, `origin` is the accessmind fork; run
   `git -C ../liblouis fetch main --tags`), the public API diff:
   `git -C ../liblouis diff vOLD vNEW -- liblouis/liblouis.h.in`. SharpLouis calls `lou_charSize`,
   `lou_version`, `lou_getTable`, `lou_charToDots`, `lou_dotsToChar`, `lou_free`, `lou_translateString`
   and `lou_backTranslateString`; check their signatures, the typeform buffer rules and the modes.
   Then the table changes: `git -C ../liblouis diff --name-status vOLD vNEW -- tables/`.
2. Build `liblouis.dll` from a worktree so the user's checkout stays untouched:
   `git -C ../liblouis worktree add --detach <scratchpad>/ll vNEW`. Check that
   `windows/include/config.h` sets a bare `PACKAGE_VERSION "X.Y.Z"`. In `windows/`, from an x64 Visual
   Studio developer environment (`call "C:\Program Files\Microsoft Visual Studio\18\Community\VC\Auxiliary\Build\vcvars64.bat"`,
   then `set "PATH=C:\Program Files\LLVM\bin;%PATH%"`, since the makefile's compiler is `clang-cl`),
   run `nmake /f Makefile.nmake ARCH=x64 UCS=4`. Put those lines in a `.cmd` file in the scratchpad
   and run it with `cmd //c` from Bash. Confirm `liblouis/liblouis.h` says
   `typedef unsigned int widechar;`, copy `windows/liblouis.dll` to `src/SharpLouis/LibLouis/`, and
   remove the worktree afterwards.
3. Tables: clean-replace `src/SharpLouis/LibLouis/tables/` with every file of the release's `tables/`
   with one of the seven table extensions (`.ctb .utb .cti .uti .dis .dic .tbl`), deleting with
   `find <dir> -maxdepth 1 -type f -exec rm -f {} +` (a PowerShell wildcard delete is blocked). Save
   `nl-chardefs.uti` and `nl-NL-g0.utb` first and put them back: they are generated by `m4` and absent
   from a checkout. That is only valid while `git -C ../liblouis log vOLD..vNEW -- tables/nl-*.in` is
   empty; otherwise they must be regenerated with `m4 -G` from the `.in` files.
4. `tables.json`: `dotnet build ../liblouis-jsonify-tables/src/lljt.sln -c Release`, then
   `../liblouis-jsonify-tables/src/Bin/Release/lljt.exe src/SharpLouis/LibLouis/tables src/SharpLouis/LibLouis/tables.json`.
   Compare the serialized `FileName` lists before and after.
5. Bump the pins and the documentation: `GetVersion_MatchesTheBundledLibLouis`, the new tables in
   `Create_CompilesTheTablesAddedOrAtRiskInThisRelease`, the `GetVersion` example in
   `BrailleTranslator.cs`, the README's **Features** and **Limitations and Particularities**, and this
   file (Project Structure and Translation Tables). The watch workflow reads the bundled version from
   the README's "The native LibLouis X.Y.Z library" phrase, so keep that wording.
6. `dotnet test`. If `ListLanguages_NamesEveryBundledLanguage` fails, a new language code needs an
   entry in `TableCollection.KnownLanguageNames`.
7. Run the engine parity check (below) and update the figures in the README's **The louis-rs engine**
   section, including the list of tables louis-rs cannot load.
8. Add a changelog section, and mention any table removed upstream under **Removed**.

### louis-rs and louis-capi

`native/louis-capi` is the recipe for `louis_capi.dll`: a crate whose only code is
`pub use louis_capi::*;`, built as a cdylib with a static C runtime. Its `Cargo.toml` pins louis-capi
exactly and lists louis-rs only so Dependabot reports louis-rs releases.

1. Check out the Dependabot pull request (`gh pr checkout <number>`) and read what changed: the
   louis-capi and louis-rs release notes, and the C header between the two louis-capi tags. The user
   keeps clones at `C:/repos/louis-capi` and `C:/repos/louis-rs`; do not modify them, use worktrees or
   `git show`. SharpLouis calls `louis_translator_new`, `louis_translator_free`,
   `louis_translator_emphasis_classes`, `louis_translate_with_emphasis`, `louis_result_output`,
   `louis_result_emphasis`, `louis_result_free`, `louis_last_error` and `louis_version` (in
   `LouisRsEngine.cs`); a change to any of them, to `LouisEmphasisSpan`, or to the modes and status
   codes, means updating it.
2. If `Cargo.lock` now holds two louis-rs versions (`cargo tree -d` in `native/louis-capi`), louis-rs
   released a version louis-capi does not accept yet: do not merge, tell the user, and wait for a
   louis-capi release.
3. Commit the DLL the "Native" workflow built on that pull request:
   `gh run download <run id> -n louis_capi-dll -D src/SharpLouis/LibLouis` (the run is the latest
   "Native" run of the branch). Check it with
   `pwsh -NoProfile -File native/louis-capi/Get-LouisRsVersion.ps1 -Dll src/SharpLouis/LibLouis/louis_capi.dll`,
   which must print the version `-Lock native/louis-capi/Cargo.lock` prints. Building locally works
   too (`RUSTFLAGS="-C target-feature=+crt-static" cargo build --release --locked` in
   `native/louis-capi`), but prefer the CI build: it is the one the workflow verified.
4. Bump `GetVersion_ReportsTheBundledLouisRs`, the louis-rs and louis-capi versions in the README's
   **Features**, **Limitations and Particularities** and **The louis-rs engine** sections and in this
   file (Project Structure and Translation Tables), and the parity figures, which the "Native"
   workflow writes to its run summary.
5. If the release adds something SharpLouis turns down on louis-rs (`lou_charToDots`/`lou_dotsToChar`,
   or per-character `no_contract`), implement it in `LouisRsEngine.cs`, drop the
   `NotSupportedException` and its README bullet, and test it against LibLouis like the existing
   `LouisRsEngineTests`.
6. Add a changelog section and push to the pull request's branch; the "Native" check turns green once
   the committed DLL matches `Cargo.lock`.

### Engine parity check

`dotnet run --project tools/SharpLouis.EngineParity -c Release` runs every table in `tables.json`
through both engines with the same sample text and prints how many agree, forward and backward, plain
and with emphasis, and which tables louis-rs cannot load; every difference goes to `parity-diffs.txt`
(`--diffs <file>`). The emphasis backward figure is low mostly because LibLouis ends a back-translated
span one character late, on the following space, where louis-rs gives the span exactly.
Run it from the scratchpad so the diff file lands there. "Identical" is agreement, not correctness:
louis-rs is sometimes the engine that is right.

### Upstream threads that change what to do

- liblouis/louis-capi#1 (Windows DLLs in releases): if it ships, the DLL could be downloaded instead
  of built, but keep the static C runtime requirement in mind.
- liblouis/liblouis#2246 (table paths outside the ANSI code page): once released, the 8.3 short-path
  workaround in `BrailleTranslator.ResolveTableSearchPath` can go.
- liblouis/liblouis PRs #2190, #2196 and #2197: once released, `ht-g1.utb`, `it-it-comp6.utb` and
  `th-g2.ctb` should load in louis-rs.
- The last LibLouis release is planned for November 2027. Making louis-rs the default engine and
  dropping `[Experimental]` is the 4.0.0 decision; raise it with the user rather than doing it in an
  upgrade.

## Current Limitations

- Windows x64 only (`liblouis.dll` and `louis_capi.dll`)
- The louis-rs engine is experimental: no single-character conversion through louis-capi yet, and no
  `NoTranslate`/`NoContract` typeforms
- Fixed translation mode: `NoUndefined | UnicodeBraille | DotsInputOutput`
- UTF-32 LibLouis build
- Platform is restricted to x64 in project file

## Code Style

- File-scoped namespaces
- C# latest language version
- Nullable reference types enabled
- Implicit usings enabled
- .NET 10.0 target framework (plain `net10.0`, so any net10.0 consumer can reference it). The
  Windows-only native dependency is expressed via the `runtimes/win-x64/native` NuGet asset and an
  assembly-level `[SupportedOSPlatform("windows")]` (declared as an `AssemblyAttribute` item in
  `SharpLouis.csproj`, not in a separate `AssemblyInfo.cs`), which gives cross-platform
  callers a CA1416 hint rather than a hard reference block. The test project stays `net10.0-windows`
  because it exercises the native library and only runs on Windows.
