using System;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Internal.Text;
using Chuvadi.Markup.Internal;

namespace Chuvadi.Markup.Text
{
    /// <summary>How <see cref="PlainText.Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/> chose the character encoding.</summary>
    public enum TextEncodingSource
    {
        /// <summary>A byte order mark: UTF-8, UTF-16 (LE or BE) or UTF-32 (LE or BE).</summary>
        ByteOrderMark,
        /// <summary>Supplied by the caller (<see cref="PlainTextReadOptions.Encoding"/>, for example a MIME charset).</summary>
        Caller,
        /// <summary>The bytes are valid UTF-8 (strict check: no overlong forms, surrogates or cut-off sequences), so UTF-8 was used.</summary>
        Utf8Check,
        /// <summary>None of the above; <see cref="PlainTextReadOptions.FallbackEncoding"/> (windows-1252 unless set) was used.</summary>
        Fallback,
    }

    /// <summary>Options for <see cref="PlainText.Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/>.</summary>
    public sealed class PlainTextReadOptions
    {
        /// <summary>
        /// The encoding to use when the bytes have no byte order mark, for example a MIME <c>charset</c> resolved with
        /// <see cref="Html.HtmlEncoding.GetEncoding"/>. Null (the default) detects: valid UTF-8 is read as UTF-8, anything
        /// else with <see cref="FallbackEncoding"/>. A byte order mark always wins.
        /// </summary>
        public Encoding? Encoding { get; set; }

        /// <summary>The encoding for bytes that have no byte order mark, no caller encoding and are not valid UTF-8. Null (the default) is windows-1252.</summary>
        public Encoding? FallbackEncoding { get; set; }

        /// <summary>
        /// Limits: <see cref="MarkupLimits.MaxInputChars"/> (counted in bytes), <see cref="MarkupLimits.MaxLines"/> and
        /// <see cref="MarkupLimits.MaxLineChars"/>. Each throws <see cref="MarkupLimitExceededException"/>; no partial text is
        /// returned. Default <see cref="MarkupLimits.Strict"/>.
        /// </summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();
    }

    /// <summary>
    /// Plain text decoded by <see cref="PlainText.Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/>.
    /// <see cref="Text"/> is exactly the decoded characters: nothing is trimmed, normalised or changed, line ends and
    /// control characters included. It differs from the bytes only where <see cref="BomLength"/> and
    /// <see cref="ReplacementCount"/> say so.
    /// </summary>
    public sealed class PlainTextDocument
    {
        internal PlainTextDocument(string text, Encoding encoding, TextEncodingSource source, int bomLength, int replacementCount, int lineCount, int longestLineChars)
        {
            Text = text;
            Encoding = encoding;
            EncodingSource = source;
            BomLength = bomLength;
            ReplacementCount = replacementCount;
            LineCount = lineCount;
            LongestLineChars = longestLineChars;
        }

        /// <summary>The decoded text, without the byte order mark. Pass it to <see cref="PlainText.ToHtml"/> for safe HTML.</summary>
        public string Text { get; }

        /// <summary>The encoding the bytes were decoded with.</summary>
        public Encoding Encoding { get; }

        /// <summary>How the encoding was chosen.</summary>
        public TextEncodingSource EncodingSource { get; }

        /// <summary>The number of byte order mark bytes skipped (0, 2, 3 or 4). They are not part of <see cref="Text"/>.</summary>
        public int BomLength { get; }

        /// <summary>
        /// The number of invalid byte sequences decoded as U+FFFD. U+FFFD characters that were in the input as valid
        /// characters are not counted. 0 means the text is exactly what the bytes encode.
        /// </summary>
        public int ReplacementCount { get; }

        /// <summary>The number of lines: lines end at LF, CR or CRLF; a final line without a line end counts, and an empty text has 0 lines.</summary>
        public int LineCount { get; }

        /// <summary>The length of the longest line in UTF-16 chars, without its line end.</summary>
        public int LongestLineChars { get; }
    }

    public static partial class PlainText
    {
        /// <summary>
        /// Decodes plain-text bytes to the exact text. The encoding is chosen in this order: a byte order mark (UTF-8,
        /// UTF-16, UTF-32), <see cref="PlainTextReadOptions.Encoding"/>, UTF-8 when the bytes are valid UTF-8, then
        /// <see cref="PlainTextReadOptions.FallbackEncoding"/> (windows-1252). Invalid bytes become U+FFFD and are counted;
        /// decoding never throws on bad bytes.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="options"/> has null <see cref="PlainTextReadOptions.Limits"/>.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
        /// <exception cref="MarkupLimitExceededException">The input is longer than <see cref="MarkupLimits.MaxInputChars"/> bytes, or has more than
        /// <see cref="MarkupLimits.MaxLines"/> lines or a line longer than <see cref="MarkupLimits.MaxLineChars"/>.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static PlainTextDocument Read(ReadOnlySpan<byte> bytes, PlainTextReadOptions? options = null, CancellationToken cancellationToken = default)
        {
            options ??= new PlainTextReadOptions();
            MarkupLimits limits = options.Limits ?? throw new ArgumentException("Options.Limits must not be null.", nameof(options));
            limits.Validate();
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes.Length > limits.MaxInputChars)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), limits.MaxInputChars, bytes.Length);

            EncodingDetection d = TextEncodingDetector.Detect(bytes, options.Encoding, options.FallbackEncoding ?? TextEncodingDetector.Windows1252);
            string text = TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int replacements);
            cancellationToken.ThrowIfCancellationRequested();
            CountLines(text, limits, cancellationToken, out int lines, out int longest);
            return new PlainTextDocument(text, d.Encoding, Map(d.Source), d.BomLength, replacements, lines, longest);
        }

        /// <summary>
        /// Reads at most <see cref="MarkupLimits.MaxInputChars"/> + 1 bytes from <paramref name="stream"/> (so an endless
        /// stream cannot grow memory), then decodes them as
        /// <see cref="Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/> does. The stream is read from its
        /// current position and left open.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
        /// <exception cref="ArgumentException">The stream cannot be read, or <paramref name="options"/> has null limits.</exception>
        /// <exception cref="MarkupLimitExceededException">As for the byte overload; the input limit is detected while reading.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static PlainTextDocument Read(Stream stream, PlainTextReadOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(stream);
            if (!stream.CanRead) throw new ArgumentException("The stream must be readable.", nameof(stream));
            options ??= new PlainTextReadOptions();
            MarkupLimits limits = options.Limits ?? throw new ArgumentException("Options.Limits must not be null.", nameof(options));
            limits.Validate();
            cancellationToken.ThrowIfCancellationRequested();
            int max = limits.MaxInputChars;
            if (stream.CanSeek)
            {
                long remaining = stream.Length - stream.Position;
                if (remaining > max)
                    throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, remaining);
            }
            byte[] buffer = new byte[Math.Min(max + 1L, 64 * 1024)];
            int length = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (length == buffer.Length)
                {
                    if (length > max)
                        throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, length);
                    Array.Resize(ref buffer, (int)Math.Min(max + 1L, (long)buffer.Length * 2));
                }
                int n = stream.Read(buffer, length, buffer.Length - length);
                if (n <= 0) break;
                length += n;
            }
            if (length > max)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, length);
            return Read(buffer.AsSpan(0, length), options, cancellationToken);
        }

        private static void CountLines(string text, MarkupLimits limits, CancellationToken cancellationToken, out int lines, out int longest)
        {
            var poll = new CancellationPoll(cancellationToken);
            int maxLines = limits.MaxLines;
            int maxLine = limits.MaxLineChars;
            lines = 0;
            longest = 0;
            int start = 0;
            int i = 0;
            while (i < text.Length)
            {
                poll.Tick();
                char c = text[i];
                if (c == '\n' || c == '\r')
                {
                    EndLine(i - start, ref lines, ref longest, maxLines);
                    i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                    start = i;
                    continue;
                }
                if (i - start + 1 > maxLine)
                    throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxLineChars), maxLine, (long)maxLine + 1);
                i++;
            }
            if (start < text.Length) EndLine(text.Length - start, ref lines, ref longest, maxLines);
        }

        private static void EndLine(int length, ref int lines, ref int longest, int maxLines)
        {
            if (++lines > maxLines)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxLines), maxLines, lines);
            if (length > longest) longest = length;
        }

        private static TextEncodingSource Map(EncodingSource s) => s switch
        {
            EncodingSource.Bom => TextEncodingSource.ByteOrderMark,
            EncodingSource.Caller => TextEncodingSource.Caller,
            EncodingSource.Utf8Check => TextEncodingSource.Utf8Check,
            _ => TextEncodingSource.Fallback,
        };
    }
}
