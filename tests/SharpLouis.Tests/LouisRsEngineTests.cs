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
        version.Should().Be("0.4.1");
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
    public void TypeFormMethods_AreNotSupported() {
        var translator = LouisRs(EnglishUncontracted);
        translator.Invoking(t => t.TranslateStringWithTypeForms("world", [TypeForm.Bold]))
            .Should().Throw<NotSupportedException>().WithMessage("*emphasis*");
        translator.Invoking(t => t.BackTranslateStringWithTypeForms("⠺⠕⠗⠇⠙"))
            .Should().Throw<NotSupportedException>().WithMessage("*emphasis*");
    }

    [Fact]
    public void Create_WithMissingTableFile_ThrowsFileNotFound() {
        var act = () => LouisRs("this-table-does-not-exist.ctb");
        act.Should().Throw<FileNotFoundException>().WithMessage("*this-table-does-not-exist.ctb*");
    }

    [Fact]
    public void Create_WithATableLouisRsCannotRead_ThrowsLouisExceptionWithItsReason() {
        using var table = BrokenTable.Write("include sharplouis-no-such-table.uti\n");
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
    /// A deliberately broken table written into the bundled tables folder (the only place Create looks),
    /// removed again on dispose. Its name is unique, so parallel tests never share it.
    /// </summary>
    private sealed class BrokenTable: IDisposable {
        private readonly string path;

        private BrokenTable(string name, string path) {
            Name = name;
            this.path = path;
        }

        public string Name { get; }

        public static BrokenTable Write(string content) {
            string name = $"sharplouis-test-{Guid.NewGuid():N}.utb";
            string path = Path.Combine(AppContext.BaseDirectory, "LibLouis", "tables", name);
            File.WriteAllText(path, content);
            return new BrokenTable(name, path);
        }

        public void Dispose() => File.Delete(path);
    }
}
