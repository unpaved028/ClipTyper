using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>
    /// Loads the layouts offered in Settings from Windows itself. Needs real Windows (CI): Wine only has a stub.
    /// </summary>
    public class OfferedLayoutsTest
    {
        public static TheoryData<string> Klids()
        {
            var klids = new TheoryData<string>();
            foreach (var option in KeyboardLayouts.All.Where(o => o.Klid != KeyboardLayouts.SameAsThisPc))
            {
                klids.Add(option.Klid);
            }
            return klids;
        }

        [Theory]
        [MemberData(nameof(Klids))]
        public void Open_LoadsTheLayout(string klid)
        {
            using var layout = WindowsKeyboardLayout.Open(klid, IntPtr.Zero);

            Assert.NotNull(layout);
            Assert.True(new KeyboardLayoutMapper(layout).TryMap(' ', out _));
        }

        [Fact]
        public void Open_TellsUsAndUsInternationalApart()
        {
            using var us = WindowsKeyboardLayout.Open("00000409", IntPtr.Zero);
            using var international = WindowsKeyboardLayout.Open("00020409", IntPtr.Zero);

            Assert.NotNull(us);
            Assert.NotNull(international);
            Assert.False(new KeyboardLayoutMapper(us).TryMap('ä', out _));
            Assert.True(new KeyboardLayoutMapper(international).TryMap('ä', out var mapping)); // AltGr + Q
            Assert.True(mapping.AltGr);
        }
    }
}
