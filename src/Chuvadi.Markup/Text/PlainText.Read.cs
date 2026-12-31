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
        /// <see cref="MarkupLimits.MaxLineChars"/>. What happens when one is passed is <see cref="OnLimit"/>'s choice.
        /// Default <see cref="MarkupLimits.Strict"/>.
        /// </summary>
        public MarkupLimits Limits { get; set; } = MarkupLimits.Strict();

        /// <summary>
        /// What a limit does (2.3.0, D-943). <see cref="PlainTextLimitAction.Throw"/> (the default, as in 2.0 to 2.2) throws
        /// <see cref="MarkupLimitExceededException"/> and returns no text. <see cref="PlainTextLimitAction.Truncate"/> returns
        /// the first part, an exact prefix of the text, with <see cref="PlainTextDocument.Truncation"/> and a
        /// <see cref="MarkupWarningCode.TextTruncated"/> warning saying so: for a viewer that shows "the first part".
        /// </summary>
        public PlainTextLimitAction OnLimit { get; set; } = PlainTextLimitAction.Throw;
    }

    /// <summary>What <see cref="PlainText.Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/> does when a limit is passed (2.3.0).</summary>
    public enum PlainTextLimitAction
    {
        /// <summary>Throw <see cref="MarkupLimitExceededException"/>; no text is returned. The default, as in 2.0 to 2.2.</summary>
        Throw,

        /// <summary>
        /// Return the first part: an exact prefix of the whole text, ending on a whole character, reported in
        /// <see cref="PlainTextDocument.Truncation"/> and by a <see cref="MarkupWarningCode.TextTruncated"/> warning.
        /// </summary>
        Truncate,
    }

    /// <summary>The limit that ended the text of a truncated read (2.3.0).</summary>
    public enum PlainTextLimit
    {
        /// <summary><see cref="MarkupLimits.MaxInputChars"/>, counted in bytes: only the first bytes were read.</summary>
        InputBytes,

        /// <summary><see cref="MarkupLimits.MaxLines"/>: the text is the first lines, each with its line end.</summary>
        Lines,

        /// <summary><see cref="MarkupLimits.MaxLineChars"/>: the text ends inside the first line that is too long, at exactly that many characters.</summary>
        LineChars,
    }

    /// <summary>How much of the input a truncated read kept, and which limit ended it (2.3.0).</summary>
    public sealed class PlainTextTruncation
    {
        internal PlainTextTruncation(PlainTextLimit limit, long limitValue, long bytesRead, long? totalBytes)
        {
            Limit = limit;
            LimitValue = limitValue;
            BytesRead = bytesRead;
            TotalBytes = totalBytes;
        }

        /// <summary>The limit that ended the text. When more than one was passed, the one that cut the text first.</summary>
        public PlainTextLimit Limit { get; }

        /// <summary>That limit's value (bytes, lines or characters per line).</summary>
        public long LimitValue { get; }

        /// <summary>
        /// The number of input bytes read and decoded. For <see cref="PlainTextLimit.InputBytes"/> it is the limit; a
        /// character cut off at that point isn't part of <see cref="PlainTextDocument.Text"/>. For the line limits the
        /// text was cut after decoding, so it is every byte of the input.
        /// </summary>
        public long BytesRead { get; }

        /// <summary>The input's whole length in bytes, when known (byte input, or a stream that can seek); otherwise null.</summary>
        public long? TotalBytes { get; }
    }

    /// <summary>The line ends of a text, which are reported and never changed (2.3.0).</summary>
    public enum PlainTextLineEndingStyle
    {
        /// <summary>No line end.</summary>
        None,
        /// <summary>Only LF (U+000A).</summary>
        Lf,
        /// <summary>Only CR LF.</summary>
        CrLf,
        /// <summary>Only CR (U+000D).</summary>
        Cr,
        /// <summary>More than one kind.</summary>
        Mixed,
    }

    /// <summary>The counts of each kind of line end in <see cref="PlainTextDocument.Text"/> (2.3.0). The text keeps them as they are.</summary>
    public readonly struct PlainTextLineEndings : IEquatable<PlainTextLineEndings>
    {
        internal PlainTextLineEndings(int lf, int crLf, int cr)
        {
            Lf = lf;
            CrLf = crLf;
            Cr = cr;
        }

        /// <summary>LF not preceded by CR.</summary>
        public int Lf { get; }

        /// <summary>CR followed by LF (counted once).</summary>
        public int CrLf { get; }

        /// <summary>CR not followed by LF.</summary>
        public int Cr { get; }

        /// <summary>Which kinds there are.</summary>
        public PlainTextLineEndingStyle Style
        {
            get
            {
                int kinds = (Lf > 0 ? 1 : 0) + (CrLf > 0 ? 1 : 0) + (Cr > 0 ? 1 : 0);
                if (kinds == 0) return PlainTextLineEndingStyle.None;
                if (kinds > 1) return PlainTextLineEndingStyle.Mixed;
                return Lf > 0 ? PlainTextLineEndingStyle.Lf : CrLf > 0 ? PlainTextLineEndingStyle.CrLf : PlainTextLineEndingStyle.Cr;
            }
        }

        /// <inheritdoc />
        public bool Equals(PlainTextLineEndings other) => Lf == other.Lf && CrLf == other.CrLf && Cr == other.Cr;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is PlainTextLineEndings o && Equals(o);

        /// <inheritdoc />
        public override int GetHashCode() => HashCode.Combine(Lf, CrLf, Cr);
    }

    /// <summary>
    /// Plain text decoded by <see cref="PlainText.Read(ReadOnlySpan{byte}, PlainTextReadOptions?, CancellationToken)"/>.
    /// <see cref="Text"/> is exactly the decoded characters: nothing is trimmed, normalised or changed, line ends and
    /// control characters included. It differs from the bytes only where <see cref="BomLength"/> and
    /// <see cref="ReplacementCount"/> say so.
    /// </summary>
    public sealed class PlainTextDocument
    {
        internal PlainTextDocument(string text, Encoding encoding, TextEncodingSource source, int bomLength, int replacementCount, int lineCount, int longestLineChars, IReadOnlyList<MarkupWarning>? warnings = null,
            PlainTextTruncation? truncation = null, long? firstInvalidUtf8Offset = null, byte? firstInvalidUtf8Byte = null, int nulCount = 0, PlainTextLineEndings lineEndings = default)
        {
            Truncation = truncation;
            FirstInvalidUtf8Offset = firstInvalidUtf8Offset;
            FirstInvalidUtf8Byte = firstInvalidUtf8Byte;
            NulCount = nulCount;
            LineEndings = lineEndings;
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
        /// The number of invalid byte sequences decoded as U+FFFD in <see cref="Text"/>. U+FFFD characters that were in the
        /// input as valid characters are not counted. 0 means the text is exactly what the bytes encode. When the text is
        /// truncated, only the replacements in the kept text count, not those in the part cut away (2.3.0).
        /// </summary>
        public int ReplacementCount { get; }

        /// <summary>The number of lines: lines end at LF, CR or CRLF; a final line without a line end counts, and an empty text has 0 lines.</summary>
        public int LineCount { get; }

        /// <summary>The length of the longest line in UTF-16 chars, without its line end.</summary>
        public int LongestLineChars { get; }

        /// <summary>
        /// What the decoding may not have got right, or didn't keep:
        /// <list type="bullet">
        /// <item><see cref="MarkupWarningCode.LikelyUtf16"/>: the bytes have the UTF-16 pattern
        /// (<see cref="PlainTextReadOptions.DetectUtf16WithoutBom"/>) but were decoded another way;</item>
        /// <item><see cref="MarkupWarningCode.InvalidBytesReplaced"/> (2.3.0): bad byte sequences became U+FFFD; its count is
        /// <see cref="ReplacementCount"/>;</item>
        /// <item><see cref="MarkupWarningCode.TextTruncated"/> (2.3.0): the text is only the first part; see <see cref="Truncation"/>.</item>
        /// </list>
        /// </summary>
        public IReadOnlyList<MarkupWarning> Warnings { get; }

        /// <summary>
        /// Null when the whole input was read. Otherwise (only with <see cref="PlainTextLimitAction.Truncate"/>) the text is the
        /// first part, an exact prefix of the whole text that ends on a whole character, and this says which limit ended it
        /// and how much was read (2.3.0).
        /// </summary>
        public PlainTextTruncation? Truncation { get; }

        /// <summary>
        /// Why the bytes are not UTF-8: the offset, from the start of the input, of the first byte of the first sequence
        /// that isn't well-formed UTF-8 (2.3.0). It is set whenever the UTF-8 check ran and failed, which is why
        /// <see cref="TextEncodingSource.Fallback"/> (or <see cref="TextEncodingSource.Utf16Pattern"/>) was chosen. It is null
        /// when the check passed, and when it didn't run (a byte order mark or the caller's encoding decided). On a truncated
        /// read the check covers the bytes read, and a character cut off by the byte limit doesn't count as invalid.
        /// </summary>
        public long? FirstInvalidUtf8Offset { get; }

        /// <summary>The value of the byte at <see cref="FirstInvalidUtf8Offset"/>, or null when that is null (2.3.0).</summary>
        public byte? FirstInvalidUtf8Byte { get; }

        /// <summary>The number of U+0000 characters in <see cref="Text"/>, which keeps them as they are (2.3.0).</summary>
        public int NulCount { get; }

        /// <summary>The counts of LF, CR LF and CR line ends in <see cref="Text"/>, which keeps them as they are (2.3.0).</summary>
        public PlainTextLineEndings LineEndings { get; }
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
            => ReadCore(bytes, bytes.Length, options, cancellationToken);

        /// <summary>
        /// <paramref name="bytes"/> may be one byte longer than the input limit (the stream overload reads limit + 1 bytes
        /// to know there is more); <paramref name="totalBytes"/> is the input's whole length when known.
        /// </summary>
        private static PlainTextDocument ReadCore(ReadOnlySpan<byte> bytes, long? totalBytes, PlainTextReadOptions? options, CancellationToken cancellationToken)
        {
            options ??= new PlainTextReadOptions();
            MarkupLimits limits = options.Limits ?? throw new ArgumentException("Options.Limits must not be null.", nameof(options));
            limits.Validate();
            cancellationToken.ThrowIfCancellationRequested();
            if (options.OnLimit == PlainTextLimitAction.Truncate)
                return ReadTruncating(bytes, totalBytes, options, limits, cancellationToken);
            if (bytes.Length > limits.MaxInputChars)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), limits.MaxInputChars, totalBytes ?? bytes.Length);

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
            var (invalidOffset, invalidByte) = d.Source is EncodingSource.Utf8Check or EncodingSource.Fallback
                ? FirstInvalidUtf8(bytes, cutByLimit: false)
                : (null, null);
            if (replacements > 0) (warnings ??= new MarkupWarningCollector()).Report(MarkupWarningCode.InvalidBytesReplaced, null, replacements);
            CountExtras(text, cancellationToken, out int nuls, out var endings);
            return new PlainTextDocument(text, encoding, source, d.BomLength, replacements, lines, longest, warnings?.ToList(),
                null, invalidOffset, invalidByte, nuls, endings);
        }

        // ------------------------------------------------------------------ 2.3.0 (D-943): the truncating read

        private static PlainTextDocument ReadTruncating(ReadOnlySpan<byte> bytes, long? totalBytes, PlainTextReadOptions options, MarkupLimits limits, CancellationToken cancellationToken)
        {
            int max = limits.MaxInputChars;
            bool cutByBytes = bytes.Length > max;
            ReadOnlySpan<byte> input = cutByBytes ? bytes.Slice(0, max) : bytes;

            // the same order as TextEncodingDetector.Detect: a byte order mark, the caller's encoding, the UTF-8 check (on the
            // bytes read; a character cut off by the byte limit doesn't count as invalid), then the fallback
            Encoding encoding;
            TextEncodingSource source;
            int bomLength = 0;
            long? invalidOffset = null;
            byte? invalidByte = null;
            // the byte order mark is read from the start of the input, even when the byte limit cuts inside it
            if (TextEncodingDetector.TryGetBom(bytes, includeUtf32: true, out Encoding? bomEncoding, out int bl))
            {
                encoding = bomEncoding;
                source = TextEncodingSource.ByteOrderMark;
                bomLength = bl;
            }
            else if (options.Encoding is not null)
            {
                encoding = options.Encoding;
                source = TextEncodingSource.Caller;
            }
            else
            {
                (invalidOffset, invalidByte) = FirstInvalidUtf8(input, cutByBytes);
                if (invalidOffset is null)
                {
                    encoding = new UTF8Encoding(false, false);
                    source = TextEncodingSource.Utf8Check;
                }
                else
                {
                    encoding = options.FallbackEncoding ?? TextEncodingDetector.Windows1252;
                    source = TextEncodingSource.Fallback;
                }
            }
            MarkupWarningCollector? warnings = null;
            if (source is TextEncodingSource.Utf8Check or TextEncodingSource.Fallback && Utf16Pattern(input) is Encoding utf16)
            {
                if (options.DetectUtf16WithoutBom) { encoding = utf16; source = TextEncodingSource.Utf16Pattern; }
                else (warnings = new MarkupWarningCollector()).Report(MarkupWarningCode.LikelyUtf16);
            }

            int replacements;
            ReadOnlySpan<byte> body = bomLength >= input.Length ? ReadOnlySpan<byte>.Empty : input.Slice(bomLength);
            string text = cutByBytes
                ? DecodePrefix(body, encoding, out replacements)
                : TextEncodingDetector.Decode(input, encoding, bomLength, out replacements);
            cancellationToken.ThrowIfCancellationRequested();

            PlainTextTruncation? truncation = cutByBytes
                ? new PlainTextTruncation(PlainTextLimit.InputBytes, max, max, totalBytes)
                : null;
            int cut = CutForLines(text, limits, cancellationToken, out PlainTextLimit? lineLimit);
            if (lineLimit is PlainTextLimit which)
            {
                text = text.Substring(0, cut);
                // the count, and so the warning, describe the kept text only (F-1): bad bytes in the part cut away don't count
                if (replacements > 0) replacements = ReplacementsBefore(body, encoding, cut, flush: !cutByBytes, cancellationToken);
                long value = which == PlainTextLimit.Lines ? limits.MaxLines : limits.MaxLineChars;
                truncation = new PlainTextTruncation(which, value, input.Length, totalBytes);
            }
            CountLines(text, Unbounded, cancellationToken, out int lines, out int longest);
            if (replacements > 0) (warnings ??= new MarkupWarningCollector()).Report(MarkupWarningCode.InvalidBytesReplaced, null, replacements);
            if (truncation is not null) (warnings ??= new MarkupWarningCollector()).Report(MarkupWarningCode.TextTruncated);
            CountExtras(text, cancellationToken, out int nuls, out var endings);
            return new PlainTextDocument(text, encoding, source, bomLength, replacements, lines, longest, warnings?.ToList(),
                truncation, invalidOffset, invalidByte, nuls, endings);
        }

        /// <summary>Limits large enough that counting the kept text never throws.</summary>
        private static readonly MarkupLimits Unbounded = new MarkupLimits { MaxLines = int.MaxValue, MaxLineChars = int.MaxValue };

        /// <summary>
        /// Decodes bytes that stop at the byte limit: a character cut off there is not emitted (no U+FFFD), for any
        /// encoding, because the decoder is not flushed. Bad sequences before it become U+FFFD and are counted.
        /// </summary>
        private static string DecodePrefix(ReadOnlySpan<byte> body, Encoding encoding, out int replacements)
        {
            replacements = 0;
            if (body.IsEmpty) return string.Empty;
            if (encoding is WhatwgEncodings.ReplacementEncoding)
            {
                replacements = 1;
                return "\uFFFD";
            }
            var counter = new CountingFallback();
            var e = (Encoding)encoding.Clone();
            e.DecoderFallback = counter;
            var decoder = e.GetDecoder();
            char[] chars = new char[e.GetMaxCharCount(body.Length)];
            decoder.Convert(body, chars, flush: false, out _, out int charsUsed, out _);
            replacements = counter.Count;
            return new string(chars, 0, charsUsed);
        }

        /// <summary>
        /// How many of the U+FFFD written for bad byte sequences fall in the first <paramref name="cut"/> characters of the
        /// text decoded from <paramref name="body"/> (a U+FFFD that is really in the bytes is not one). The bytes are decoded
        /// again, unflushed, in blocks up to the block where the text passes <paramref name="cut"/>, then one byte at a time
        /// from that block's start (a second decoder fed the same blocks is in the same state), so each replacement is placed
        /// before or after the cut. Within one byte's output, replacements for bytes held from before come first. With
        /// <paramref name="flush"/> (the text was decoded to the real end of the input), the decoder is flushed at the end as
        /// well, so a sequence left open there (a lone high surrogate, say) counts as the decode counted it.
        /// </summary>
        private static int ReplacementsBefore(ReadOnlySpan<byte> body, Encoding encoding, int cut, bool flush, CancellationToken cancellationToken)
        {
            if (encoding is WhatwgEncodings.ReplacementEncoding) return cut > 0 ? 1 : 0;
            const int Block = 4096;
            var poll = new CancellationPoll(cancellationToken);
            char[] chars = new char[encoding.GetMaxCharCount(Block) + 64]; // room for replacements of bytes held from the block before

            // pass 1: whole blocks, while the text stays within the cut
            var counter = new CountingFallback();
            var decoder = WithFallback(encoding, counter).GetDecoder();
            int produced = 0;
            int start = 0;
            while (start < body.Length)
            {
                poll.Tick();
                int length = Math.Min(Block, body.Length - start);
                int before = counter.Count;
                int n = Feed(decoder, body.Slice(start, length), chars);
                if (produced + n > cut) { counter.Count = before; break; }
                produced += n;
                start += length;
            }
            if (start >= body.Length)
            {
                if (!flush) return counter.Count;
                int held = counter.Count;
                decoder.Convert(ReadOnlySpan<byte>.Empty, chars, flush: true, out _, out int last, out _);
                return held + Placed(counter.Count - held, chars, last, cut - produced);
            }
            int count = counter.Count;

            // pass 2: a fresh decoder brought to the same state, then the crossing block one byte at a time
            var counter2 = new CountingFallback();
            var decoder2 = WithFallback(encoding, counter2).GetDecoder();
            for (int at = 0; at < start; at += Block)
            {
                poll.Tick();
                Feed(decoder2, body.Slice(at, Math.Min(Block, start - at)), chars);
            }
            int end = Math.Min(start + Block, body.Length);
            for (int i = start; i < end && produced < cut; i++)
            {
                poll.Tick();
                int before = counter2.Count;
                int n = Feed(decoder2, body.Slice(i, 1), chars);
                count += Placed(counter2.Count - before, chars, n, cut - produced);
                produced += n;
            }
            return count;
        }

        /// <summary>
        /// Of <paramref name="replaced"/> replacements written among the <paramref name="written"/> characters of one decoder
        /// call, how many fall in its first <paramref name="room"/> characters: all of them when the whole output fits,
        /// otherwise no more than the U+FFFD in that part (they come before the character of the byte just fed).
        /// </summary>
        private static int Placed(int replaced, char[] chars, int written, int room)
        {
            if (replaced == 0 || room <= 0) return 0;
            if (written <= room) return replaced;
            int marks = 0;
            for (int k = 0; k < room; k++) if (chars[k] == '\uFFFD') marks++;
            return Math.Min(replaced, marks);
        }

        private static Encoding WithFallback(Encoding encoding, DecoderFallback fallback)
        {
            var e = (Encoding)encoding.Clone();
            e.DecoderFallback = fallback;
            return e;
        }

        /// <summary>Decodes all of <paramref name="bytes"/>, unflushed, into <paramref name="chars"/>; the number of characters.</summary>
        private static int Feed(Decoder decoder, ReadOnlySpan<byte> bytes, char[] chars)
        {
            int total = 0;
            while (!bytes.IsEmpty)
            {
                decoder.Convert(bytes, chars.AsSpan(total), flush: false, out int used, out int written, out _);
                bytes = bytes.Slice(used);
                total += written;
                if (used == 0 && written == 0) throw new InvalidOperationException("the decoder made no progress");
            }
            return total;
        }

        /// <summary>
        /// Where the text must end for the line limits (its length when it fits): after the line end of line
        /// <see cref="MarkupLimits.MaxLines"/>, or inside the first line longer than <see cref="MarkupLimits.MaxLineChars"/>
        /// at exactly that many characters (one fewer when that would split a surrogate pair). Whichever comes first.
        /// </summary>
        private static int CutForLines(string text, MarkupLimits limits, CancellationToken cancellationToken, out PlainTextLimit? limit)
        {
            var poll = new CancellationPoll(cancellationToken);
            int maxLines = limits.MaxLines;
            int maxLine = limits.MaxLineChars;
            int lines = 0;
            int start = 0;
            int i = 0;
            limit = null;
            while (i < text.Length)
            {
                poll.Tick();
                char c = text[i];
                if (c == '\n' || c == '\r')
                {
                    i += c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                    start = i;
                    if (++lines == maxLines && i < text.Length)
                    {
                        limit = PlainTextLimit.Lines;
                        return i;
                    }
                    continue;
                }
                if (i - start + 1 > maxLine)
                {
                    limit = PlainTextLimit.LineChars;
                    int at = start + maxLine;
                    if (at > start && char.IsHighSurrogate(text[at - 1]) && at < text.Length && char.IsLowSurrogate(text[at])) at--;
                    return at;
                }
                i++;
            }
            return text.Length;
        }

        /// <summary>
        /// The offset and value of the first byte of the first sequence that isn't well-formed UTF-8, or (null, null). With
        /// <paramref name="cutByLimit"/>, a sequence cut off at the end of <paramref name="bytes"/> doesn't count.
        /// </summary>
        private static (long?, byte?) FirstInvalidUtf8(ReadOnlySpan<byte> bytes, bool cutByLimit)
        {
            Span<char> buffer = stackalloc char[1024];
            int pos = 0;
            while (pos < bytes.Length)
            {
                var status = System.Text.Unicode.Utf8.ToUtf16(bytes.Slice(pos), buffer, out int read, out _, replaceInvalidSequences: false, isFinalBlock: !cutByLimit);
                pos += read;
                switch (status)
                {
                    case System.Buffers.OperationStatus.Done:
                        return (null, null);
                    case System.Buffers.OperationStatus.DestinationTooSmall:
                        continue;
                    case System.Buffers.OperationStatus.InvalidData:
                        return (pos, bytes[pos]);
                    default: // NeedMoreData: a sequence cut off by the byte limit
                        return (null, null);
                }
            }
            return (null, null);
        }

        /// <summary>NUL and line-end counts of the text, which is not changed.</summary>
        private static void CountExtras(string text, CancellationToken cancellationToken, out int nuls, out PlainTextLineEndings endings)
        {
            var poll = new CancellationPoll(cancellationToken);
            int nul = 0, lf = 0, crlf = 0, cr = 0;
            for (int i = 0; i < text.Length; i++)
            {
                poll.Tick();
                char c = text[i];
                if (c == '\0') nul++;
                else if (c == '\n') lf++;
                else if (c == '\r')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\n') { crlf++; i++; }
                    else cr++;
                }
            }
            nuls = nul;
            endings = new PlainTextLineEndings(lf, crlf, cr);
        }

        /// <summary>A per-call decoder fallback that writes U+FFFD for each bad sequence and counts them.</summary>
        private sealed class CountingFallback : DecoderFallback
        {
            internal int Count;

            public override int MaxCharCount => 1;

            public override DecoderFallbackBuffer CreateFallbackBuffer() => new Buffer(this);

            private sealed class Buffer : DecoderFallbackBuffer
            {
                private readonly CountingFallback _owner;
                private bool _pending;

                internal Buffer(CountingFallback owner) => _owner = owner;

                public override int Remaining => _pending ? 1 : 0;

                public override bool Fallback(byte[] bytesUnknown, int index)
                {
                    _owner.Count++;
                    _pending = true;
                    return true;
                }

                public override char GetNextChar()
                {
                    if (!_pending) return '\0';
                    _pending = false;
                    return '\uFFFD';
                }

                public override bool MovePrevious() => false;

                public override void Reset() => _pending = false;
            }
        }

        /// <summary>
        /// Reads at most <see cref="MarkupLimits.MaxInputChars"/> + 1 bytes from <paramref name="stream"/> (so an endless
        /// stream cannot grow memory; with <see cref="PlainTextLimitAction.Truncate"/> the rest is never read, and
        /// <see cref="PlainTextTruncation.TotalBytes"/> is known only for a stream that can seek), then decodes them as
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
            bool truncate = options.OnLimit == PlainTextLimitAction.Truncate;
            long? total = null;
            if (stream.CanSeek)
            {
                long remaining = stream.Length - stream.Position;
                total = remaining;
                if (remaining > max && !truncate)
                    throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, remaining);
            }
            // at least 4 bytes, so a byte order mark is seen whole even under a tiny limit (Truncate reads no more than it needs)
            byte[] buffer = new byte[Math.Max(Math.Min(max + 1L, 64 * 1024), 4)];
            int length = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (length == buffer.Length)
                {
                    if (length > max)
                    {
                        // Truncate: limit + 1 bytes are enough to know there is more; the rest is never read
                        if (truncate) break;
                        throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, length);
                    }
                    Array.Resize(ref buffer, (int)Math.Min(max + 1L, (long)buffer.Length * 2));
                }
                int n = stream.Read(buffer, length, buffer.Length - length);
                if (n <= 0) break;
                length += n;
            }
            if (length > max && !truncate)
                throw new MarkupLimitExceededException(nameof(MarkupLimits.MaxInputChars), max, length);
            // a stream that can't seek: its length is known only when it ended within the limit
            if (total is null && length <= max) total = length;
            return ReadCore(buffer.AsSpan(0, length), total, options, cancellationToken);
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
