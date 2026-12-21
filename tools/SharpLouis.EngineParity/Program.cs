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
// Emphasis: the same sample with its second word in italic and its fourth and fifth in bold, translated by
// both engines and, where the table can back-translate, LibLouis's braille back-translated with the
// emphasis it indicates (text and typeforms both have to agree). A table that declares no italic or bold
// class ignores them, on both engines.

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

int tables = 0, forwardSame = 0, backwardSame = 0, backwardTotal = 0, emphasisSame = 0, emphasisBackSame = 0, emphasisIndicated = 0;
var notLoaded = new List<string>();
var forwardDiffer = new List<string>();
var backwardDiffer = new List<string>();
var emphasisDiffer = new List<string>();
var emphasisBackDiffer = new List<string>();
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

    TypeForm[] typeForms = SampleEmphasis(text);
    string emphasized = libLouis.TranslateStringWithTypeForms(text, typeForms);
    string louisRsEmphasized = louisRs.TranslateStringWithTypeForms(text, typeForms);
    if (emphasized != braille) {
        emphasisIndicated++;
    }

    if (emphasized == louisRsEmphasized) {
        emphasisSame++;
    } else {
        emphasisDiffer.Add(table.FileName);
        diffs.Add($"EMPHASIS {table.FileName} [{language}]\n  liblouis: {emphasized}\n  louis-rs: {louisRsEmphasized}");
    }

    if (table.Direction == "forward") {
        continue;
    }

    try {
        var (emphasisBack, emphasisBackForms) = libLouis.BackTranslateStringWithTypeForms(emphasized);
        var (louisRsEmphasisBack, louisRsEmphasisBackForms) = louisRs.BackTranslateStringWithTypeForms(emphasized);
        string forms = Describe(emphasisBackForms), louisRsForms = Describe(louisRsEmphasisBackForms);
        if (emphasisBack == louisRsEmphasisBack && forms == louisRsForms) {
            emphasisBackSame++;
        } else {
            emphasisBackDiffer.Add(table.FileName);
            diffs.Add($"EMPHASIS BACKWARD {table.FileName}\n  liblouis: {emphasisBack}\n            {forms}\n  louis-rs: {louisRsEmphasisBack}\n            {louisRsForms}");
        }
    } catch (LouisException e) {
        emphasisBackDiffer.Add(table.FileName);
        diffs.Add($"EMPHASIS BACKWARD FAILED {table.FileName}: {e.Message}");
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
Console.WriteLine($"Emphasis forward: {emphasisSame} of {loaded} identical; LibLouis indicates the emphasis in {emphasisIndicated}");
Console.WriteLine($"Emphasis backward: {emphasisBackSame} of {backwardTotal} identical");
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
        .AppendLine($"- Emphasis forward: **{emphasisSame} of {loaded}** identical; LibLouis indicates the emphasis in {emphasisIndicated}")
        .AppendLine($"- Emphasis backward: **{emphasisBackSame} of {backwardTotal}** identical")
        .AppendLine($"- louis-rs cannot load {notLoaded.Count}: {Join(notLoaded)}")
        .AppendLine($"- Forward differs: {Join(forwardDiffer)}")
        .AppendLine($"- Backward differs: {Join(backwardDiffer)}")
        .AppendLine($"- Emphasis forward differs: {Join(emphasisDiffer)}")
        .AppendLine($"- Emphasis backward differs: {Join(emphasisBackDiffer)}");
    File.AppendAllText(summaryPath, summary.ToString());
}

return 0;

static string Join(List<string> names) => names.Count == 0 ? "none" : string.Join(", ", names.Select(n => $"`{n}`"));

// The second word in italic, the fourth and fifth (with the space between them) in bold.
static TypeForm[] SampleEmphasis(string text) {
    var typeForms = new TypeForm[text.Length];
    int word = 0;
    for (int i = 0; i < text.Length; i++) {
        if (text[i] == ' ') {
            word++;
            typeForms[i] = word == 4 ? TypeForm.Bold : TypeForm.PlainText;
            continue;
        }

        typeForms[i] = word switch {
            1 => TypeForm.Italic,
            3 or 4 => TypeForm.Bold,
            _ => TypeForm.PlainText,
        };
    }

    return typeForms;
}

// Typeforms as runs, such as "0-3 Bold, 9-12 Italic", so a difference is readable in the diff file.
static string Describe(TypeForm[] typeForms) {
    var runs = new List<string>();
    for (int start = 0; start < typeForms.Length;) {
        int end = start + 1;
        while (end < typeForms.Length && typeForms[end] == typeForms[start]) {
            end++;
        }

        if (typeForms[start] != TypeForm.PlainText) {
            runs.Add($"{start}-{end - 1} {typeForms[start]}");
        }

        start = end;
    }

    return runs.Count == 0 ? "plain" : string.Join(", ", runs);
}
