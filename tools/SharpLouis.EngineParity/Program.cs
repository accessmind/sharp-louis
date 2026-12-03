using System.Text;
using AccessMind.SharpLouis;

// Engine parity: runs every table in tables.json through LibLouis and louis-rs with the same sample text
// and counts where they agree. The README's "The louis-rs engine" section quotes these numbers, so rerun
// this after upgrading either engine (see "Upgrading the native engines" in CLAUDE.md).
//
// Usage:
//   SharpLouis.EngineParity [--diffs <file>] [--summary <markdown file>]
//
//   --diffs    Where to write every difference, table by table (default: parity-diffs.txt).
//   --summary  Also append a Markdown summary to this file (CI passes $GITHUB_STEP_SUMMARY).
//
// Forward: each table translates a sample in one of its languages (English if none is listed below).
// Backward: each table that can back-translate gets LibLouis's braille and back-translates it with both
// engines. "Same" means identical strings, so where they differ either engine may be the one that is right.

Console.OutputEncoding = Encoding.UTF8;

string diffsPath = "parity-diffs.txt";
string? summaryPath = null;
for (int i = 0; i < args.Length; i++) {
    switch (args[i]) {
        case "--diffs" when i + 1 < args.Length:
            diffsPath = args[++i];
            break;
        case "--summary" when i + 1 < args.Length:
            summaryPath = args[++i];
            break;
        default:
            Console.Error.WriteLine($"Unknown argument '{args[i]}'. Usage: SharpLouis.EngineParity [--diffs <file>] [--summary <file>]");
            return 2;
    }
}

var samples = new Dictionary<string, string> {
    ["en"] = "The Quick brown fox, said Mr. Smith, jumped 23 times over the LAZY dog (and then went home).",
    ["de"] = "Der schnelle braune Fuchs springt 23 Mal über den faulen Hund.",
    ["fr"] = "Le renard brun rapide saute 23 fois par-dessus le chien paresseux.",
    ["es"] = "El veloz zorro marrón salta 23 veces sobre el perro perezoso.",
    ["ru"] = "Быстрая коричневая лиса прыгает 23 раза через ленивую собаку.",
    ["uk"] = "Швидка руда лисиця стрибає 23 рази через лінивого пса.",
    ["he"] = "השועל החום המהיר קופץ 23 פעמים מעל הכלב העצלן.",
    ["ar"] = "الثعلب البني السريع يقفز 23 مرة فوق الكلب الكسول.",
};

int tables = 0, forwardSame = 0, backwardSame = 0, backwardTotal = 0;
var notLoaded = new List<string>();
var forwardDiffer = new List<string>();
var backwardDiffer = new List<string>();
var diffs = new List<string>();

foreach (TranslationTable table in new TableCollection().PopulateFromJson().OrderBy(t => t.FileName, StringComparer.Ordinal)) {
    tables++;
    string language = table.Languages.Select(l => l.Split('-')[0]).FirstOrDefault(samples.ContainsKey) ?? "en";
    string text = samples[language];

    if (!BrailleTranslator.TryCreate(table.FileName, out BrailleTranslator? libLouis)) {
        diffs.Add($"LIBLOUIS CANNOT LOAD {table.FileName}");
        continue;
    }

    BrailleTranslator louisRs;
    try {
        louisRs = BrailleTranslator.Create(table.FileName, BrailleEngine.LouisRs);
    } catch (LouisException e) {
        notLoaded.Add(table.FileName);
        diffs.Add($"LOUIS-RS CANNOT LOAD {table.FileName}: {e.Message}");
        continue;
    }

    string braille = libLouis.TranslateString(text);
    string louisRsBraille = louisRs.TranslateString(text);
    if (braille == louisRsBraille) {
        forwardSame++;
    } else {
        forwardDiffer.Add(table.FileName);
        diffs.Add($"FORWARD {table.FileName} [{language}]\n  liblouis: {braille}\n  louis-rs: {louisRsBraille}");
    }

    if (table.Direction == "forward") {
        continue;
    }

    backwardTotal++;
    try {
        string back = libLouis.BackTranslateString(braille);
        string louisRsBack = louisRs.BackTranslateString(braille);
        if (back == louisRsBack) {
            backwardSame++;
        } else {
            backwardDiffer.Add(table.FileName);
            diffs.Add($"BACKWARD {table.FileName}\n  liblouis: {back}\n  louis-rs: {louisRsBack}");
        }
    } catch (LouisException e) {
        backwardDiffer.Add(table.FileName);
        diffs.Add($"BACKWARD FAILED {table.FileName}: {e.Message}");
    }
}

int loaded = tables - notLoaded.Count;
string versions = $"LibLouis {BrailleTranslator.GetVersion()}, louis-rs {BrailleTranslator.GetVersion(BrailleEngine.LouisRs)}";
Console.WriteLine(versions);
Console.WriteLine($"Tables: {tables}; louis-rs cannot load {notLoaded.Count}: {string.Join(", ", notLoaded)}");
Console.WriteLine($"Forward: {forwardSame} of {loaded} identical");
Console.WriteLine($"Backward: {backwardSame} of {backwardTotal} identical");
File.WriteAllLines(diffsPath, diffs);
Console.WriteLine($"Differences written to {Path.GetFullPath(diffsPath)}");

if (summaryPath is not null) {
    var summary = new StringBuilder()
        .AppendLine("## Engine parity")
        .AppendLine()
        .AppendLine($"{versions}, {tables} tables.")
        .AppendLine()
        .AppendLine($"- Forward: **{forwardSame} of {loaded}** identical")
        .AppendLine($"- Backward: **{backwardSame} of {backwardTotal}** identical")
        .AppendLine($"- louis-rs cannot load {notLoaded.Count}: {Join(notLoaded)}")
        .AppendLine($"- Forward differs: {Join(forwardDiffer)}")
        .AppendLine($"- Backward differs: {Join(backwardDiffer)}");
    File.AppendAllText(summaryPath, summary.ToString());
}

return 0;

static string Join(List<string> names) => names.Count == 0 ? "none" : string.Join(", ", names.Select(n => $"`{n}`"));
