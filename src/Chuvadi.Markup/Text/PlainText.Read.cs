using System;
using System.Collections.Generic;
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
        /// <summary>
        /// <see cref="PlainTextReadOptions.DetectUtf16WithoutBom"/> was on and the bytes have the UTF-16 pattern (see there),
        /// so UTF-16 (LE or BE, as the pattern says) was used.
        /// </summary>
        Utf16Pattern,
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
        /// Decode bytes with no byte order mark and no caller encoding as UTF-16 when they have the UTF-16 pattern: in the
        /// first 4,096 bytes (at least 8), the byte in one position of each pair (the second for little-endian, the first
        /// for big-endian) takes one of its two most common values in at least 90% of the pairs, with a zero among them, the
        /// byte in the other position does not, and the bytes read as UTF-16 have no control character other than tab, LF,
        /// FF or CR and no unpaired surrogate. That is typical of UTF-16 text in scripts whose letters share one 256-character
        /// block (Latin, Greek, Cyrillic, Hebrew, Arabic, Thai and the Indic scripts, such as Tamil, Malayalam and Devanagari),
        /// as in Windows "Unicode" exports without a byte order mark. Text that mixes many blocks (such as Chinese) does not
        /// show the pattern. Default false:
        /// no guess changes the decoding, and the pattern is only reported, as
        /// <see cref="MarkupWarningCode.LikelyUtf16"/> in <see cref="PlainTextDocument.Warnings"/> (D-509, MK-10).
        /// </summary>
        public bool DetectUtf16WithoutBom { get; set; }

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
        internal PlainTextDocument(string text, Encoding encoding, TextEncodingSource source, int bomLength, int replacementCount, int lineCount, int longestLineChars, IReadOnlyList<MarkupWarning>? warnings = null)
        {
            Warnings = warnings ?? Array.Empty<MarkupWarning>();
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

        /// <summary>
        /// What the decoding may not have got right. Today one code: <see cref="MarkupWarningCode.LikelyUtf16"/>, when the bytes
        /// have the UTF-16 pattern (<see cref="PlainTextReadOptions.DetectUtf16WithoutBom"/>) but were decoded another way.
        /// </summary>
        public IReadOnlyList<MarkupWarning> Warnings { get; }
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
            Encoding encoding = d.Encoding;
            TextEncodingSource source = Map(d.Source);
            MarkupWarningCollector? warnings = null;
            if (source is TextEncodingSource.Utf8Check or TextEncodingSource.Fallback && Utf16Pattern(bytes) is Encoding utf16)
            {
                if (options.DetectUtf16WithoutBom) { encoding = utf16; source = TextEncodingSource.Utf16Pattern; }
                else (warnings = new MarkupWarningCollector()).Report(MarkupWarningCode.LikelyUtf16);
            }
            string text = TextEncodingDetector.Decode(bytes, encoding, d.BomLength, out int replacements);
            cancellationToken.ThrowIfCancellationRequested();
            CountLines(text, limits, cancellationToken, out int lines, out int longest);
            return new PlainTextDocument(text, encoding, source, d.BomLength, replacements, lines, longest, warnings?.ToList());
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

        /// <summary>The UTF-16 pattern described on <see cref="PlainTextReadOptions.DetectUtf16WithoutBom"/>: little- or big-endian, or null.</summary>
        private static Encoding? Utf16Pattern(ReadOnlySpan<byte> bytes)
        {
            int pairs = Math.Min(bytes.Length, 4096) / 2;
            if (pairs < 4) return null;
            ReadOnlySpan<byte> sample = bytes.Slice(0, pairs * 2);
            bool le = HighBytesLookLikeText(sample, 1) && !HighBytesLookLikeText(sample, 0) && DecodesAsText(sample, bigEndian: false);
            bool be = HighBytesLookLikeText(sample, 0) && !HighBytesLookLikeText(sample, 1) && DecodesAsText(sample, bigEndian: true);
            if (le == be) return null;
            return new UnicodeEncoding(bigEndian: be, byteOrderMark: false);
        }

        /// <summary>
        /// The byte at <paramref name="position"/> (0 or 1) of each pair takes, in at least 90% of the pairs, one of its two
        /// most common values, and at least one pair has a zero there: the high byte of UTF-16 text in one script block
        /// (Latin: 00; Tamil: 0B and 00 for the space; Cyrillic: 04 and 00).
        /// </summary>
        private static bool HighBytesLookLikeText(ReadOnlySpan<byte> sample, int position)
        {
            Span<int> counts = stackalloc int[256];
            int pairs = sample.Length / 2;
            for (int k = 0; k < pairs; k++) counts[sample[2 * k + position]]++;
            if (counts[0] == 0) return false;
            int first = 0, second = 0;
            foreach (int c in counts)
            {
                if (c > first) { second = first; first = c; }
                else if (c > second) second = c;
            }
            return (first + second) * 10 >= pairs * 9;
        }

        /// <summary>The sample, read as UTF-16, has no control character other than tab, LF, FF or CR and no unpaired surrogate.</summary>
        private static bool DecodesAsText(ReadOnlySpan<byte> sample, bool bigEndian)
        {
            int pairs = sample.Length / 2;
            for (int k = 0; k < pairs; k++)
            {
                char c = (char)(bigEndian ? sample[2 * k] << 8 | sample[2 * k + 1] : sample[2 * k + 1] << 8 | sample[2 * k]);
                if (c < 0x20 && c != '\t' && c != '\n' && c != '\f' && c != '\r') return false;
                if (char.IsHighSurrogate(c))
                {
                    if (k + 1 >= pairs) return true; // cut off by the sample: no evidence either way
                    char d = (char)(bigEndian ? sample[2 * k + 2] << 8 | sample[2 * k + 3] : sample[2 * k + 3] << 8 | sample[2 * k + 2]);
                    if (!char.IsLowSurrogate(d)) return false;
                    k++;
                }
                else if (char.IsLowSurrogate(c)) return false;
            }
            return true;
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
