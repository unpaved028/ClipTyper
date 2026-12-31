using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ClipTyper
{
    /// <summary>
    /// What the typing loop needs from Windows: sending input, pausing, and reading the keyboard
    /// and focus state. Tests replace it, so the loop is checked without sending keystrokes.
    /// </summary>
    internal interface IInputBackend
    {
        /// <summary>Sends the events in one call. Returns false when Windows did not accept all of them.</summary>
        bool Send(KeyboardSimulator.INPUT[] inputs);

        void Sleep(int milliseconds);

        /// <summary>Milliseconds of a clock that only runs forward.</summary>
        long TickCount { get; }

        bool IsKeyDown(int vk);

        /// <summary>True when Escape is down or was pressed since the last call.</summary>
        bool IsAbortKeyPressed();

        IntPtr GetForegroundWindow();

        bool IsCapsLockOn(IntPtr targetHWnd);
    }

    /// <summary>
    /// Default <see cref="IInputBackend"/>: SendInput and the real keyboard state.
    /// </summary>
    internal sealed class WindowsInputBackend : IInputBackend
    {
        private const int VK_ESCAPE = 0x1B;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, KeyboardSimulator.INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        public static WindowsInputBackend Instance { get; } = new();

        private WindowsInputBackend() { }

        public bool Send(KeyboardSimulator.INPUT[] inputs) =>
            SendInput((uint)inputs.Length, inputs, KeyboardSimulator.INPUT.Size) == inputs.Length;

        public void Sleep(int milliseconds) => Thread.Sleep(milliseconds);

        public long TickCount => Environment.TickCount64;

        public bool IsKeyDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

        public bool IsAbortKeyPressed() => (GetAsyncKeyState(VK_ESCAPE) & 0x8001) != 0;

        public IntPtr GetForegroundWindow() => NativeMethods.GetForegroundWindow();

        public bool IsCapsLockOn(IntPtr targetHWnd) => NativeMethods.IsCapsLockOn(targetHWnd);
    }
}
