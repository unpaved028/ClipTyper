using System;
using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    public class SafetyTest
    {
        private const string Fallback = "https://github.com/unpaved028/ClipTyper/releases/latest";

        [Fact]
        public void ReleaseUrl_OfThisRepository_IsKept()
        {
            const string url = "https://github.com/unpaved028/ClipTyper/releases/tag/v1.8.2";
            Assert.Equal(url, UpdateChecker.TrustedReleaseUrl(url));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("calc.exe")]
        [InlineData("file:///C:/Windows/System32/calc.exe")]
        [InlineData("http://github.com/unpaved028/ClipTyper/releases/tag/v1")]
        [InlineData("https://github.com.example.org/unpaved028/ClipTyper/releases/tag/v1")]
        [InlineData("https://github.com@example.org/unpaved028/ClipTyper/releases/tag/v1")]
        [InlineData("https://github.com/other/ClipTyper/releases/tag/v1")]
        [InlineData("https://github.com/unpaved028/ClipTyper/releases/../../../other/repo")]
        public void ReleaseUrl_Elsewhere_FallsBack(string? url)
        {
            Assert.Equal(Fallback, UpdateChecker.TrustedReleaseUrl(url));
        }

        [Fact]
        public void SanitizeText_RemovesBidiControls()
        {
            Assert.Equal("abcd", KeyboardSimulator.SanitizeText("a\u202Eb\u2066c\u2069\u2060d"));
        }

        [Theory]
        [InlineData('\u0080')]
        [InlineData('\u009B')]
        [InlineData('\u009F')]
        public void C1Controls_AreNeverTyped(char c)
        {
            Assert.True(KeyboardSimulator.IsSkippedControlChar(c));
            Assert.False(KeyboardSimulator.IsSkippedControlChar('\u00A0'));
        }

        [Fact]
        public void SendText_WithoutATargetWindow_TypesNothing()
        {
            Assert.Equal(TypeResult.FocusLost, KeyboardSimulator.SendText("x", targetHWnd: IntPtr.Zero));
        }
    }
}
