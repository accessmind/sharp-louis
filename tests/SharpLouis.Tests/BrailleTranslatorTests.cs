using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AccessMind.SharpLouis;
using AwesomeAssertions;
using Xunit;

namespace AccessMind.SharpLouis.Tests;

// End-to-end tests that load the real native liblouis.dll and translate against bundled tables.
// Native-touching tests run serially, through the shared "Native" collection: ClearTableCache
// calls lou_free(), which resets liblouis's process-global table cache.
[Collection(NativeCollection.Name)]
public class BrailleTranslatorTests {
    private const string EnglishUncontracted = "en-ueb-g1.ctb";
    private const string GermanPartial = "de-g1.ctb";

    // Every character liblouis emits under the translator's fixed UnicodeBraille mode must live in the
    // Unicode Braille Patterns block (U+2800–U+28FF); U+2800 is the blank/space cell.
    private static bool IsAllBraille(string text) => text.All(c => c is >= '⠀' and <= '⣿');

    [Fact]
    public void GetVersion_ReturnsVersionString() {
        var version = BrailleTranslator.GetVersion();
        version.Should().NotBeNullOrWhiteSpace();
        Version.TryParse(version, out _).Should().BeTrue("liblouis reports a dotted version like 3.40.0, got '{0}'", version);
    }

    [Fact]
    public void GetVersion_MatchesTheBundledLibLouis() {
        // Guards against shipping a refreshed set of tables next to a stale native DLL. Bump this
        // alongside the DLL, the tables, and the version stated in README.md.
        BrailleTranslator.GetVersion().Should().StartWith("3.40.");
    }

    [Theory]
    [InlineData("ky-g1.utb")]      // new in liblouis 3.40: Kyrgyz
    [InlineData("uk-eu.utb")]      // new in liblouis 3.40: Ukrainian with European letters
    [InlineData("es-g1.ctb")]      // absorbed es.tbl in liblouis 3.40
    [InlineData("es-math-8dots.utb")] // new in liblouis 3.40, needs the 32-bit Unicode build
    [InlineData("he-IL.utb")]      // the multi-language table the 3.0 metadata rework was built for
    [InlineData("nl-NL-g0.utb")]   // generated from an m4 template, so easy to lose on an upgrade
    public void Create_CompilesTheTablesAddedOrAtRiskInThisRelease(string tableName) {
        var translator = BrailleTranslator.Create(tableName);
        var braille = translator.TranslateString("test");
        IsAllBraille(braille).Should().BeTrue("'{0}' must translate to Unicode Braille, got '{1}'", tableName, braille);
    }

    [Fact]
    public void Create_WithValidTable_ReturnsTranslator() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        translator.Should().NotBeNull();
    }

    [Fact]
    public void Create_WithMissingTableFile_ThrowsFileNotFound() {
        var act = () => BrailleTranslator.Create("this-table-does-not-exist.ctb");
        act.Should().Throw<FileNotFoundException>().WithMessage("*this-table-does-not-exist.ctb*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_ThrowsArgumentException(string name) {
        var act = () => BrailleTranslator.Create(name);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void TryCreate_ValidTable_ReturnsTrueAndTranslator() {
        BrailleTranslator.TryCreate(EnglishUncontracted, out var translator).Should().BeTrue();
        translator.Should().NotBeNull();
    }

    [Fact]
    public void TryCreate_MissingTable_ReturnsFalseAndNull() {
        BrailleTranslator.TryCreate("nope.ctb", out var translator).Should().BeFalse();
        translator.Should().BeNull();
    }

    [Fact]
    public void TranslateString_HelloWorld_ProducesUnifiedEnglishBraille() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        // Capital indicators (U+2820) precede H and W in Unified English Braille.
        translator.TranslateString("Hello World").Should().Be("⠠⠓⠑⠇⠇⠕⠀⠠⠺⠕⠗⠇⠙");
    }

    [Theory]
    [InlineData("Hello World")]
    [InlineData("The quick brown fox")]
    [InlineData("Numbers 123 and symbols!")]
    public void TranslateString_OutputIsAllBrailleCells(string text) {
        var braille = BrailleTranslator.Create(EnglishUncontracted).TranslateString(text);
        braille.Should().NotBeEmpty();
        IsAllBraille(braille).Should().BeTrue("translate output must be Unicode Braille, got '{0}'", braille);
    }

    [Theory]
    [InlineData("Hello World")]
    [InlineData("Braille translation round trip")]
    public void TranslateString_ThenBackTranslate_RecoversOriginal(string text) {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var braille = translator.TranslateString(text);
        translator.BackTranslateString(braille).Should().Be(text);
    }

    [Theory]
    [InlineData("en-us-comp6.ctb")]   // computer braille: no Unicode braille display rules of its own
    [InlineData("en-nabcc.utb")]
    [InlineData("ru-comp6.utb")]
    [InlineData("cy-cy-g1.utb")]
    public void BackTranslateString_ReadsUnicodeBrailleWhateverTheTableDisplays(string tableName) {
        // Back-translation must read its Unicode braille input as dots (dotsIO | ucBrl), as translation
        // writes it. Without those modes LibLouis decodes the input through the table's display table,
        // and tables that don't display Unicode braille back-translate every cell to a blank.
        var translator = BrailleTranslator.Create(tableName);
        var braille = translator.TranslateString("hello");
        translator.BackTranslateString(braille).Should().Be("hello");
    }

    [Fact]
    public void TranslateString_EmptyInput_ReturnsEmpty() {
        BrailleTranslator.Create(EnglishUncontracted).TranslateString(string.Empty).Should().BeEmpty();
    }

    [Fact]
    public void TranslateString_LongInput_IsNotTruncated() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var text = string.Join(" ", Enumerable.Repeat("the quick brown fox jumps over the lazy dog", 400));
        var braille = translator.TranslateString(text);
        IsAllBraille(braille).Should().BeTrue();
        // A faithful (non-truncated) translation must back-translate to the original in uncontracted braille.
        translator.BackTranslateString(braille).Should().Be(text);
    }

    [Fact]
    public void CharsToDots_ThenDotsToChars_RoundTrips() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var dots = translator.CharsToDots("abc");
        dots.Should().Be("⠁⠃⠉"); // a=dot1, b=dots12, c=dots14
        translator.DotsToChars(dots).Should().Be("abc");
    }

    [Fact]
    public void TranslateStringWithTypeForms_EmphasisedText_ProducesBraille() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var forms = new[] { TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold };
        var braille = translator.TranslateStringWithTypeForms("world", forms);
        braille.Should().NotBeEmpty();
        IsAllBraille(braille).Should().BeTrue();
    }

    [Fact]
    public void TranslateStringWithTypeForms_ThenBackTranslate_RecoversTheEmphasisOfEveryCharacter() {
        // LibLouis's formtype is 16-bit and TypeForm is a 32-bit enum. Passed as is, LibLouis reads every
        // other character as plain, and the typeforms it writes back come out paired up.
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var braille = translator.TranslateStringWithTypeForms("world", [TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold]);
        braille.Should().Be("⠘⠂⠺⠕⠗⠇⠙", "a whole bold word takes the UEB bold word indicator once");

        var (text, typeForms) = translator.BackTranslateStringWithTypeForms(braille);
        text.Should().Be("world");
        typeForms.Should().Equal(TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold, TypeForm.Bold);
    }

    [Fact]
    public void TranslateStringWithTypeForms_AfterACharacterOutsideTheBmp_KeepsTheEmphasisAligned() {
        // The emoji is two UTF-16 chars but one UTF-32 widechar, so "world" starts at string index 3 and
        // at widechar index 2. Typeforms are indexed like the .NET string; a wrapper that hands them to
        // LibLouis unconverted shifts the emphasis by one character.
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var bold = TypeForm.Bold;
        var plain = TypeForm.PlainText;
        var withEmoji = translator.TranslateStringWithTypeForms("😀 world", [plain, plain, plain, bold, bold, bold, bold, bold]);
        var alone = translator.TranslateStringWithTypeForms("world", [bold, bold, bold, bold, bold]);
        withEmoji.Should().EndWith(alone);
    }

    [Fact]
    public void CharsToDots_WithACharacterOutsideTheBmp_GivesOneCellPerCharacter() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var dots = translator.CharsToDots("a😀b");
        dots.EnumerateRunes().Count().Should().Be(3, "one cell per input character, got '{0}'", dots);
    }

    [Fact]
    public void BackTranslateStringWithTypeForms_ReturnsTextAndTypeForms() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var braille = translator.TranslateString("hello");
        var (text, typeForms) = translator.BackTranslateStringWithTypeForms(braille);
        text.Should().Be("hello");
        typeForms.Should().HaveCount(text.Length, "typeforms are indexed like the returned text");
    }

    [Fact]
    public void MultipleTranslators_WithDifferentTables_CoexistIndependently() {
        // Regression guard: translators own no per-instance native state, so using several at once (or
        // letting one go out of scope) must not disturb the others.
        var english = BrailleTranslator.Create(EnglishUncontracted);
        var german = BrailleTranslator.Create(GermanPartial);

        IsAllBraille(english.TranslateString("Hello")).Should().BeTrue();
        IsAllBraille(german.TranslateString("Hallo")).Should().BeTrue();

        english.TranslateString("World").Should().NotBeEmpty();
    }

    [Fact]
    public void TranslateString_IsSafeUnderConcurrentUse() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        var expected = translator.TranslateString("Hello World");

        Parallel.For(0, 500, _ => {
            translator.TranslateString("Hello World").Should().Be(expected);
        });
    }

    [Fact]
    public void ClearTableCache_ThenTranslate_RepopulatesAndStillWorks() {
        var translator = BrailleTranslator.Create(EnglishUncontracted);
        translator.TranslateString("first").Should().NotBeEmpty();

        // Clearing the process-global cache is optional and non-destructive: the next translation
        // simply recompiles the table from disk.
        BrailleTranslator.ClearTableCache();

        IsAllBraille(translator.TranslateString("second")).Should().BeTrue();
    }
}
