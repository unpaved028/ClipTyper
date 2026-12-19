using ClipTyper;
using Xunit;

namespace ClipTyper.Tests
{
    /// <summary>
    /// How a line break and ordinary characters are typed, per newline setting, with and without
    /// a VK layout (GitHub issue #4: "Line breaks: Space" sent a Unicode space in VK mode).
    /// </summary>
    public class NewlinePlanTest
    {
        private static KeyboardLayoutMapper VkLayout() => new(FakeKeyboardLayout.Basic());

        [Fact]
        public void Space_InVkMode_IsTheSpaceKeyOfTheTargetLayout()
        {
            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.Space, VkLayout());

            Assert.Equal(PlannedKeyKind.Mapped, plan.Kind);
            Assert.Equal(' ', plan.Char);
            Assert.Equal((ushort)0x20, plan.Mapping.Vk);
            Assert.Equal((ushort)0x39, plan.Mapping.Scan);
        }

        [Fact]
        public void Space_InVkMode_IsTypedLikeALiteralSpace()
        {
            var layout = VkLayout();

            Assert.Equal(KeyboardSimulator.PlanKey(' ', NewlineMode.Enter, layout),
                         KeyboardSimulator.PlanKey('\n', NewlineMode.Space, layout));
        }

        [Fact]
        public void Space_InVkMode_FallsBackToUnicodeWithoutASpaceKey()
        {
            var fake = FakeKeyboardLayout.Basic();
            fake.Keys.Remove(' ');

            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.Space, new KeyboardLayoutMapper(fake));

            Assert.Equal(PlannedKeyKind.Unicode, plan.Kind);
            Assert.Equal(' ', plan.Char);
        }

        [Fact]
        public void Space_InUnicodeMode_IsAUnicodeSpace()
        {
            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.Space, null);

            Assert.Equal(PlannedKey.Unicode(' '), plan);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Enter_IsVirtualKeyReturn(bool vkMode)
        {
            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.Enter, vkMode ? VkLayout() : null);

            Assert.Equal(PlannedKey.VirtualKey(0x0D, shift: false), plan);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ShiftEnter_IsShiftPlusReturn(bool vkMode)
        {
            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.ShiftEnter, vkMode ? VkLayout() : null);

            Assert.Equal(PlannedKey.VirtualKey(0x0D, shift: true), plan);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Ignore_SendsNothing(bool vkMode)
        {
            var plan = KeyboardSimulator.PlanKey('\n', NewlineMode.Ignore, vkMode ? VkLayout() : null);

            Assert.Equal(PlannedKeyKind.None, plan.Kind);
        }

        [Theory]
        [InlineData(NewlineMode.Enter)]
        [InlineData(NewlineMode.ShiftEnter)]
        [InlineData(NewlineMode.Space)]
        [InlineData(NewlineMode.Ignore)]
        public void InVkMode_OnlyUnmappableCharactersAreUnicode(NewlineMode mode)
        {
            var layout = VkLayout();
            const string text = "Ab 9\tz\nx";

            foreach (char c in text)
            {
                var plan = KeyboardSimulator.PlanKey(c, mode, layout);
                Assert.NotEqual(PlannedKeyKind.Unicode, plan.Kind);
            }

            Assert.Equal(PlannedKeyKind.Unicode, KeyboardSimulator.PlanKey('€', mode, layout).Kind);
        }

        [Fact]
        public void InUnicodeMode_TextIsUnicode()
        {
            Assert.Equal(PlannedKey.Unicode('a'), KeyboardSimulator.PlanKey('a', NewlineMode.Enter, null));
        }
    }
}
