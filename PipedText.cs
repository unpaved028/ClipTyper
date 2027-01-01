using System;
using System.IO;
using System.Text;

namespace ClipTyper
{
    /// <summary>
    /// Text that another program hands over through standard input. It stands in for the clipboard, which
    /// is neither read nor changed.
    /// </summary>
    internal sealed class PipedText : IClipboardReader
    {
        // Far more than anybody types; keeps an endless stream from filling the memory
        internal const int MaxBytes = 4 * 1024 * 1024;

        private readonly string _text;

        public PipedText(string text)
        {
            _text = text;
        }

        public bool TryReadText(out string text)
        {
            text = _text;
            return true;
        }

        public bool TryClear() => true; // nothing was put into the clipboard

        /// <summary>
        /// Reads until the other program closes the stream. Returns the text, or null and the reason. The
        /// reason never contains any of the text.
        /// </summary>
        public static string? Read(Stream input, out string error)
        {
            using var content = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (content.Length + count > MaxBytes)
                {
                    error = "The text is too long.";
                    return null;
                }
                content.Write(buffer, 0, count);
            }
            return Decode(content.GetBuffer().AsSpan(0, (int)content.Length), out error);
        }

        /// <summary>
        /// Strict on purpose: a password with a wrong character looks the same behind the dots and can lock
        /// the account, so text that is not clearly readable is refused.
        /// </summary>
        internal static string? Decode(ReadOnlySpan<byte> bytes, out string error)
        {
            Encoding encoding = new UTF8Encoding(false, throwOnInvalidBytes: true);
            if (bytes.StartsWith(Encoding.UTF8.Preamble))
            {
                bytes = bytes[Encoding.UTF8.Preamble.Length..];
            }
            else if (bytes.StartsWith(Encoding.Unicode.Preamble))
            {
                encoding = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
                bytes = bytes[Encoding.Unicode.Preamble.Length..];
            }

            string text;
            try
            {
                text = encoding.GetString(bytes);
            }
            catch (ArgumentException) // its message quotes the bytes, so it must not get into the log
            {
                text = "\0";
            }

            if (text.Contains('\0'))
            {
                error = "The text is not UTF-8, so some characters would be typed incorrectly.";
                return null;
            }

            // Command line tools end their output with a line break, which would press Enter
            text = text.TrimEnd('\r', '\n');
            error = text.Length == 0
                ? "No text arrived. The program before the | may have failed, or its vault is locked."
                : "";
            return text.Length == 0 ? null : text;
        }
    }
}
