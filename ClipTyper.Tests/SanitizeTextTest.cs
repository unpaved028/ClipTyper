using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    public class SanitizeTextTest
    {
        [Fact]
        public void SanitizeText_RemovesBOMAndZeroWidthSpaces()
        {
            string raw = "\uFEFFHello\u200BWorld\0";
            string sanitized = KeyboardSimulator.SanitizeText(raw);

            Assert.Equal("HelloWorld", sanitized);
        }

        [Fact]
        public void SanitizeText_PreservesNormalNewlinesAndTabs()
        {
            string raw = "Line 1\r\nLine 2\tEnd";
            string sanitized = KeyboardSimulator.SanitizeText(raw);

            Assert.Equal("Line 1\r\nLine 2\tEnd", sanitized);
        }

        [Fact]
        public void SanitizeText_HandlesEmptyOrNull()
        {
            Assert.Equal(string.Empty, KeyboardSimulator.SanitizeText(""));
            Assert.Equal(string.Empty, KeyboardSimulator.SanitizeText(null!));
        }

        [Fact]
        public void SanitizeText_RemovesDirectionalMarksAndSoftHyphens()
        {
            string raw = "Test\u00ADSoft\u200EHyphen\u200FMark";
            string sanitized = KeyboardSimulator.SanitizeText(raw);

            Assert.Equal("TestSoftHyphenMark", sanitized);
        }

        [Theory]
        [InlineData("\u061C")]        // Arabic letter mark
        [InlineData("\u180E")]        // Mongolian vowel separator
        [InlineData("\u2063")]        // invisible separator
        [InlineData("\u206A")]        // deprecated format character
        [InlineData("\uFFF9")]        // interlinear annotation
        [InlineData("\U000E0041")]    // tag character "A"
        [InlineData("\U000E0041\U000E007F")]
        public void SanitizeText_RemovesEverythingNobodySees(string invisible)
        {
            Assert.Equal("ab", KeyboardSimulator.SanitizeText($"a{invisible}b"));
        }

        [Theory]
        [InlineData("\U0001F468\u200D\U0001F4BB")]   // technologist: man + joiner + laptop
        [InlineData("\u2764\uFE0F")]                 // red heart: heart + variation selector
        [InlineData("\u0645\u06CC\u200C\u062E\u0648\u0627\u0647\u0645")] // Persian word with a non-joiner
        [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F!")] // flag of England
        public void SanitizeText_KeepsWhatEmojiAndScriptsNeed(string text)
        {
            Assert.Equal(text, KeyboardSimulator.SanitizeText(text));
        }

        [Fact]
        public void NormalizeLineBreaks_ReplacesOnlyTheRareOnes()
        {
            Assert.Equal("a\nb\n\nc\nd\ne", KeyboardSimulator.NormalizeLineBreaks("a\vb\f\u0085c\u2028d\u2029e"));
            Assert.Equal("a\r\nb\nc\rd\te", KeyboardSimulator.NormalizeLineBreaks("a\r\nb\nc\rd\te"));
            Assert.Equal("", KeyboardSimulator.NormalizeLineBreaks(""));
        }
    }
}
