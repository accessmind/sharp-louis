// The louis-rs engine is experimental (SHARPLOUIS001); these tests are its consumer.
#pragma warning disable SHARPLOUIS001

using AwesomeAssertions;
using Xunit;

namespace AccessMind.SharpLouis.Tests;

/// <summary>
/// End-to-end tests of the louis-rs engine against the real louis_capi.dll and the bundled tables, most
/// of them by comparing it with the LibLouis engine on the same table.
/// </summary>
[Collection(NativeCollection.Name)]
public class LouisRsEngineTests {
    private const string EnglishUncontracted = "en-ueb-g1.ctb";

    private static BrailleTranslator LouisRs(string table) => BrailleTranslator.Create(table, BrailleEngine.LouisRs);

    [Fact]
    public void GetVersion_ReportsTheBundledLouisRs() {
        // Bump alongside louis_capi.dll and the version stated in README.md.
        var version = BrailleTranslator.GetVersion(BrailleEngine.LouisRs);
        Version.TryParse(version, out _).Should().BeTrue("louis-rs reports a dotted version, got '{0}'", version);
        version.Should().Be("0.4.2");
    }

    [Fact]
    public void GetVersion_OfLibLouis_IsTheParameterlessVersion() {
        BrailleTranslator.GetVersion(BrailleEngine.LibLouis).Should().Be(BrailleTranslator.GetVersion());
    }

    [Fact]
    public void Engine_IsTheOneTheTranslatorWasCreatedWith() {
        BrailleTranslator.Create(EnglishUncontracted).Engine.Should().Be(BrailleEngine.LibLouis);
        LouisRs(EnglishUncontracted).Engine.Should().Be(BrailleEngine.LouisRs);
    }

    [Fact]
    public void Create_WithAnUndefinedEngine_ThrowsArgumentOutOfRange() {
        var act = () => BrailleTranslator.Create(EnglishUncontracted, (BrailleEngine)42);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TranslateString_HelloWorld_ProducesUnifiedEnglishBraille() {
        LouisRs(EnglishUncontracted).TranslateString("Hello World").Should().Be("⠠⠓⠑⠇⠇⠕⠀⠠⠺⠕⠗⠇⠙");
    }

    [Theory]
    [InlineData("en-ueb-g2.ctb", "The quick brown fox jumped over the lazy dog 23 times.")]
    [InlineData("en-us-g2.ctb", "The quick brown fox jumped over the lazy dog 23 times.")]
    [InlineData("de-g2.ctb", "Der schnelle braune Fuchs springt 23 Mal über den faulen Hund.")]
    [InlineData("es-g1.ctb", "El veloz zorro marrón salta 23 veces sobre el perro perezoso.")]
    [InlineData("ru-litbrl.ctb", "Быстрая коричневая лиса прыгает 23 раза через ленивую собаку.")]
    [InlineData("uk.utb", "Швидка руда лисиця стрибає 23 рази через лінивого пса.")]
    [InlineData("he-IL.utb", "השועל החום המהיר קופץ 23 פעמים מעל הכלב העצלן.")]
    public void TranslateString_AgreesWithLibLouis(string table, string text) {
        var expected = BrailleTranslator.Create(table).TranslateString(text);
        LouisRs(table).TranslateString(text).Should().Be(expected);
    }

    [Theory]
    [InlineData("Hello World")]
    [InlineData("Braille translation round trip")]
    public void TranslateString_ThenBackTranslate_RecoversOriginal(string text) {
        var translator = LouisRs(EnglishUncontracted);
        translator.BackTranslateString(translator.TranslateString(text)).Should().Be(text);
    }

    [Fact]
    public void TranslateString_WithACharacterOutsideTheBmp_AgreesWithLibLouis() {
        // louis-rs takes UTF-8, so this exercises the conversion rather than any widechar arithmetic.
        var expected = BrailleTranslator.Create(EnglishUncontracted).TranslateString("a😀b");
        LouisRs(EnglishUncontracted).TranslateString("a😀b").Should().Be(expected);
    }

    [Fact]
    public void TranslateAndBackTranslate_EmptyInput_ReturnEmpty() {
        var translator = LouisRs(EnglishUncontracted);
        translator.TranslateString(string.Empty).Should().BeEmpty();
        translator.BackTranslateString(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void TranslateString_LongInput_IsNotTruncated() {
        var translator = LouisRs(EnglishUncontracted);
        var text = string.Join(" ", Enumerable.Repeat("the quick brown fox jumps over the lazy dog", 400));
        translator.BackTranslateString(translator.TranslateString(text)).Should().Be(text);
    }

    [Fact]
    public void CharsToDotsAndDotsToChars_AreNotSupported() {
        var translator = LouisRs(EnglishUncontracted);
        translator.Invoking(t => t.CharsToDots("abc")).Should().Throw<NotSupportedException>().WithMessage("*louis-rs*");
        translator.Invoking(t => t.DotsToChars("⠁⠃⠉")).Should().Throw<NotSupportedException>().WithMessage("*louis-rs*");
    }

    [Fact]
    public void TranslateStringWithTypeForms_ABoldWord_TakesTheBoldWordIndicator() {
        LouisRs(EnglishUncontracted).TranslateStringWithTypeForms("world", Repeat(TypeForm.Bold, 5)).Should().Be("⠘⠂⠺⠕⠗⠇⠙");
    }

    [Theory]
    [InlineData("en-ueb-g1.ctb", "The quick brown fox jumped over the lazy dog.")]
    [InlineData("en-ueb-g2.ctb", "The quick brown fox jumped over the lazy dog.")]
    [InlineData("en-us-g2.ctb", "The quick brown fox jumped over the lazy dog.")]
    [InlineData("de-g2.ctb", "Der schnelle braune Fuchs springt über den faulen Hund.")]
    [InlineData("da-dk-g16.ctb", "Den hurtige brune ræv springer over den dovne hund.")]
    [InlineData("ru-litbrl.ctb", "Быстрая коричневая лиса прыгает через ленивую собаку.")]
    public void TranslateStringWithTypeForms_AgreesWithLibLouis(string table, string text) {
        // The second word in italic, the fourth and fifth in bold, and the last letter of the sixth underlined:
        // a word, a phrase and a letter, the three kinds of indicator.
        string[] words = text.Split(' ');
        var typeForms = new List<TypeForm>();
        for (int w = 0; w < words.Length; w++) {
            if (w > 0) {
                typeForms.Add(w == 4 ? TypeForm.Bold : TypeForm.PlainText);
            }

            for (int c = 0; c < words[w].Length; c++) {
                typeForms.Add(w switch {
                    1 => TypeForm.Italic,
                    3 or 4 => TypeForm.Bold,
                    5 when c == words[w].Length - 1 => TypeForm.Underline,
                    _ => TypeForm.PlainText,
                });
            }
        }

        var expected = BrailleTranslator.Create(table).TranslateStringWithTypeForms(text, [.. typeForms]);
        LouisRs(table).TranslateStringWithTypeForms(text, [.. typeForms]).Should().Be(expected);
        expected.Should().NotBe(BrailleTranslator.Create(table).TranslateString(text), "the table indicates the emphasis");
    }

    [Fact]
    public void TranslateStringWithTypeForms_UsesTheTablesDeclaredClassesByPosition() {
        // LibLouis gives typeform bit 1 << i to the i-th emphclass a table declares, whatever its name. UEB
        // declares italic, underline, bold and then script, so Emphasis4 is script there.
        const string Table = "en-ueb-g2.ctb";
        TypeForm[] script = Repeat(TypeForm.Emphasis4, 5);
        var expected = BrailleTranslator.Create(Table).TranslateStringWithTypeForms("world", script);
        LouisRs(Table).TranslateStringWithTypeForms("world", script).Should().Be(expected);
        expected.Should().NotBe(BrailleTranslator.Create(Table).TranslateString("world"));
    }

    [Fact]
    public void TranslateStringWithTypeForms_AClassTheTableDoesNotDeclare_IsIgnored() {
        // German declares four classes (italic, underline, bold, downgrade), so there is no tenth.
        var translator = LouisRs("de-g2.ctb");
        translator.TranslateStringWithTypeForms("Welt", Repeat(TypeForm.Emphasis10, 4)).Should().Be(translator.TranslateString("Welt"));
    }

    [Fact]
    public void TranslateStringWithTypeForms_ComputerBraille_AgreesWithLibLouis() {
        const string Table = "en-ueb-g2.ctb";
        const string Text = "see www.example.com today";
        TypeForm[] typeForms = [.. Text.Select((_, i) => i is >= 4 and < 19 ? TypeForm.ComputerBraille : TypeForm.PlainText)];
        var expected = BrailleTranslator.Create(Table).TranslateStringWithTypeForms(Text, typeForms);
        LouisRs(Table).TranslateStringWithTypeForms(Text, typeForms).Should().Be(expected);
    }

    [Fact]
    public void TranslateStringWithTypeForms_AShortArray_LeavesTheRestPlain() {
        var translator = LouisRs(EnglishUncontracted);
        translator.TranslateStringWithTypeForms("world peace", Repeat(TypeForm.Bold, 5))
            .Should().Be(translator.TranslateStringWithTypeForms("world peace", [.. Repeat(TypeForm.Bold, 5), .. Repeat(TypeForm.PlainText, 6)]));
    }

    [Fact]
    public void TranslateStringWithTypeForms_AfterACharacterOutsideTheBmp_KeepsTheEmphasisAligned() {
        // The emoji is two UTF-16 chars but one character to louis-capi, so "world" starts at string index 3
        // and at character 2.
        var translator = LouisRs(EnglishUncontracted);
        TypeForm[] typeForms = [.. Repeat(TypeForm.PlainText, 3), .. Repeat(TypeForm.Bold, 5)];
        translator.TranslateStringWithTypeForms("😀 world", typeForms).Should().EndWith("⠀⠘⠂⠺⠕⠗⠇⠙");
    }

    [Theory]
    [InlineData(TypeForm.NoContract)]
    [InlineData(TypeForm.NoTranslate)]
    public void TranslateStringWithTypeForms_NoContractOrNoTranslate_IsNotSupported(TypeForm typeForm) {
        LouisRs(EnglishUncontracted).Invoking(t => t.TranslateStringWithTypeForms("world", [TypeForm.PlainText, typeForm]))
            .Should().Throw<NotSupportedException>().WithMessage($"*{typeForm}*louis-rs*");
    }

    [Fact]
    public void BackTranslateStringWithTypeForms_RecoversTheEmphasisOfEveryCharacter() {
        var translator = LouisRs(EnglishUncontracted);
        var (text, typeForms) = translator.BackTranslateStringWithTypeForms("⠘⠂⠺⠕⠗⠇⠙");
        text.Should().Be("world");
        typeForms.Should().Equal(Repeat(TypeForm.Bold, 5));
    }

    [Fact]
    public void BackTranslateStringWithTypeForms_ReportsEachClassWhereTheBrailleIndicatesIt() {
        var translator = LouisRs(EnglishUncontracted);
        const string Text = "a quick fox";
        TypeForm[] typeForms = [TypeForm.PlainText, TypeForm.PlainText, .. Repeat(TypeForm.Italic, 5), TypeForm.PlainText, .. Repeat(TypeForm.Bold, 3)];
        var (text, back) = translator.BackTranslateStringWithTypeForms(translator.TranslateStringWithTypeForms(Text, typeForms));
        text.Should().Be(Text);
        back.Should().Equal(typeForms);
    }

    [Fact]
    public void BackTranslateStringWithTypeForms_AfterACharacterOutsideTheBmp_IndexesLikeTheText() {
        // No bundled table with emphasis defines the emoji, so a temporary one gives it a cell of its own.
        using var table = TemporaryTable.Write($"include {EnglishUncontracted}\nalways 😀 12345678\n");
        var translator = LouisRs(table.Name);
        TypeForm[] typeForms = [.. Repeat(TypeForm.PlainText, 3), .. Repeat(TypeForm.Bold, 5)];
        var (text, back) = translator.BackTranslateStringWithTypeForms(translator.TranslateStringWithTypeForms("😀 world", typeForms));
        text.Should().Be("😀 world");
        back.Should().Equal(typeForms, "both chars of the emoji are plain and every letter of the word bold");
    }

    [Fact]
    public void TypeFormMethods_EmptyInput_ReturnEmpty() {
        var translator = LouisRs(EnglishUncontracted);
        translator.TranslateStringWithTypeForms(string.Empty, []).Should().BeEmpty();
        var (text, typeForms) = translator.BackTranslateStringWithTypeForms(string.Empty);
        text.Should().BeEmpty();
        typeForms.Should().BeEmpty();
    }

    private static TypeForm[] Repeat(TypeForm typeForm, int count) => Enumerable.Repeat(typeForm, count).ToArray();

    [Fact]
    public void Create_WithMissingTableFile_ThrowsFileNotFound() {
        var act = () => LouisRs("this-table-does-not-exist.ctb");
        act.Should().Throw<FileNotFoundException>().WithMessage("*this-table-does-not-exist.ctb*");
    }

    [Fact]
    public void Create_WithATableLouisRsCannotRead_ThrowsLouisExceptionWithItsReason() {
        using var table = TemporaryTable.Write("include sharplouis-no-such-table.uti\n");
        var act = () => LouisRs(table.Name);
        act.Should().Throw<LouisException>().WithMessage($"*{table.Name}*sharplouis-no-such-table.uti*");
        BrailleTranslator.TryCreate(table.Name, BrailleEngine.LouisRs, out var translator).Should().BeFalse();
        translator.Should().BeNull();
    }

    [Fact]
    public void TryCreate_ValidTable_ReturnsTrueAndTranslator() {
        BrailleTranslator.TryCreate(EnglishUncontracted, BrailleEngine.LouisRs, out var translator).Should().BeTrue();
        translator!.Engine.Should().Be(BrailleEngine.LouisRs);
    }

    [Fact]
    public void TranslateString_IsSafeUnderConcurrentUse() {
        var translator = LouisRs(EnglishUncontracted);
        var expected = translator.TranslateString("Hello World");
        Parallel.For(0, 200, _ => {
            translator.TranslateString("Hello World").Should().Be(expected);
            translator.BackTranslateString(expected).Should().Be("Hello World");
        });
    }

    [Fact]
    public void ClearTableCache_KeepsExistingTranslatorsWorkingAndNewOnesCompile() {
        var before = LouisRs(EnglishUncontracted);
        var expected = before.TranslateString("Hello World");
        BrailleTranslator.ClearTableCache();
        before.TranslateString("Hello World").Should().Be(expected);
        LouisRs(EnglishUncontracted).TranslateString("Hello World").Should().Be(expected);
    }

    /// <summary>
    /// A table written into the bundled tables folder (the only place Create looks),
    /// removed again on dispose. Its name is unique, so parallel tests never share it.
    /// </summary>
    private sealed class TemporaryTable: IDisposable {
        private readonly string path;

        private TemporaryTable(string name, string path) {
            Name = name;
            this.path = path;
        }

        public string Name { get; }

        public static TemporaryTable Write(string content) {
            string name = $"sharplouis-test-{Guid.NewGuid():N}.utb";
            string path = Path.Combine(AppContext.BaseDirectory, "LibLouis", "tables", name);
            File.WriteAllText(path, content);
            return new TemporaryTable(name, path);
        }

        public void Dispose() => File.Delete(path);
    }
}
