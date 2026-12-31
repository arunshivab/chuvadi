using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Text;

namespace Chuvadi.Markup.Tests.Text
{
    /// <summary>
    /// Markup 2.3.0 (D-943, Arun's four decisions): (1) truncation with a report, opt-in; (2) why the bytes aren't
    /// UTF-8: offset and byte value; (3) a warning when bad bytes become U+FFFD; (4) NUL and line-end counts, the text
    /// unchanged.
    /// </summary>
    public class PlainTextReadTruncationTests
    {
        private static byte[] B(params int[] b) => b.Select(x => (byte)x).ToArray();

        private static PlainTextReadOptions Truncate(int maxBytes = 1 << 20, int maxLines = 1 << 20, int maxLineChars = 1 << 20)
            => new PlainTextReadOptions
            {
                OnLimit = PlainTextLimitAction.Truncate,
                Limits = new MarkupLimits { MaxInputChars = maxBytes, MaxLines = maxLines, MaxLineChars = maxLineChars },
            };

        private static bool HasWarning(PlainTextDocument d, MarkupWarningCode code) => d.Warnings.Any(w => w.Code == code);

        // ------------------------------------------------------------------ (1) the default still throws

        [Fact]
        public void The_default_still_throws_for_every_limit()
        {
            Assert.Equal(PlainTextLimitAction.Throw, new PlainTextReadOptions().OnLimit);
            var tight = new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 4, MaxLines = 2, MaxLineChars = 3 } };
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(Encoding.ASCII.GetBytes("abcde"), tight));
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(Encoding.ASCII.GetBytes("a\nb\nc"), tight));
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(Encoding.ASCII.GetBytes("abcd"), tight));
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(new MemoryStream(Encoding.ASCII.GetBytes("abcde")), tight));
        }

        // ------------------------------------------------------------------ (1) truncation by bytes, at every cut point

        public static IEnumerable<object[]> Encoded()
        {
            const string s = "aé€😀b\r\nதமிழ்";
            yield return new object[] { "utf8", Encoding.UTF8.GetBytes(s), s };
            yield return new object[] { "utf8 bom", new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(s)).ToArray(), s };
            yield return new object[] { "utf16le bom", new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(s)).ToArray(), s };
            yield return new object[] { "utf16be bom", new byte[] { 0xFE, 0xFF }.Concat(Encoding.BigEndianUnicode.GetBytes(s)).ToArray(), s };
            yield return new object[] { "utf32le bom", new byte[] { 0xFF, 0xFE, 0, 0 }.Concat(Encoding.UTF32.GetBytes(s)).ToArray(), s };
        }

        [Theory]
        [MemberData(nameof(Encoded))]
        public void Truncating_by_bytes_keeps_an_exact_prefix_at_every_cut_point(string what, byte[] bytes, string whole)
        {
            for (int max = 1; max < bytes.Length; max++)
            {
                var d = PlainText.Read(bytes, Truncate(maxBytes: max));
                Assert.True(whole.StartsWith(d.Text, StringComparison.Ordinal), what + " cut at " + max + ": " + d.Text);
                Assert.DoesNotContain('\uFFFD', d.Text);
                Assert.Equal(0, d.ReplacementCount);
                Assert.NotNull(d.Truncation);
                Assert.Equal(PlainTextLimit.InputBytes, d.Truncation!.Limit);
                Assert.Equal(max, d.Truncation.BytesRead);
                Assert.Equal(bytes.Length, d.Truncation.TotalBytes);
                Assert.Equal(max, d.Truncation.LimitValue);
                Assert.Contains(d.Warnings, w => w.Code == MarkupWarningCode.TextTruncated && w.Severity == MarkupWarningSeverity.ContentLoss);
                // a cut UTF-8 sequence is not evidence against UTF-8
                if (what == "utf8") Assert.Equal(TextEncodingSource.Utf8Check, d.EncodingSource);
            }
            var all = PlainText.Read(bytes, Truncate(maxBytes: bytes.Length));
            Assert.Equal(whole, all.Text);
            Assert.Null(all.Truncation);
            Assert.False(HasWarning(all, MarkupWarningCode.TextTruncated));
        }

        [Fact]
        public void Truncating_a_callers_multibyte_encoding_drops_only_the_cut_character()
        {
            var sjis = HtmlEncoding.GetEncoding("shift_jis")!;
            byte[] bytes = sjis.GetBytes("日本語");
            var d = PlainText.Read(bytes, new PlainTextReadOptions
            {
                Encoding = sjis,
                OnLimit = PlainTextLimitAction.Truncate,
                Limits = new MarkupLimits { MaxInputChars = 3 },
            });
            Assert.Equal("日", d.Text);
            Assert.Equal(0, d.ReplacementCount);
            Assert.Equal(PlainTextLimit.InputBytes, d.Truncation!.Limit);
        }

        // ------------------------------------------------------------------ (1) truncation by lines and line length

        [Theory]
        [InlineData("a\nb\r\nc\rd", 2, "a\nb\r\n")]
        [InlineData("a\r\nb", 1, "a\r\n")]
        [InlineData("a\rb", 1, "a\r")]
        [InlineData("\n\n\n", 2, "\n\n")]
        public void Truncating_by_lines_keeps_whole_lines_with_their_ends(string text, int maxLines, string expected)
        {
            var d = PlainText.Read(Encoding.UTF8.GetBytes(text), Truncate(maxLines: maxLines));
            Assert.Equal(expected, d.Text);
            Assert.Equal(PlainTextLimit.Lines, d.Truncation!.Limit);
            Assert.Equal(maxLines, d.Truncation.LimitValue);
            Assert.Equal(Encoding.UTF8.GetByteCount(text), d.Truncation.BytesRead);
            Assert.Equal(maxLines, d.LineCount);
            Assert.True(HasWarning(d, MarkupWarningCode.TextTruncated));
        }

        [Theory]
        [InlineData("a\nb\n", 2)]
        [InlineData("a\nb", 2)]
        [InlineData("abc", 1)]
        public void Text_that_just_fits_is_not_truncated(string text, int maxLines)
        {
            var d = PlainText.Read(Encoding.UTF8.GetBytes(text), Truncate(maxLines: maxLines, maxLineChars: 3));
            Assert.Equal(text, d.Text);
            Assert.Null(d.Truncation);
            Assert.Empty(d.Warnings);
        }

        [Theory]
        [InlineData("abcdef\nxy", 3, "abc")]
        [InlineData("ab\ncdefg", 3, "ab\ncde")]
        [InlineData("a😀b", 2, "a")]
        [InlineData("a😀b", 3, "a😀")]
        public void Truncating_by_line_length_stops_inside_the_long_line(string text, int maxLineChars, string expected)
        {
            var d = PlainText.Read(Encoding.UTF8.GetBytes(text), Truncate(maxLineChars: maxLineChars));
            Assert.Equal(expected, d.Text);
            Assert.Equal(PlainTextLimit.LineChars, d.Truncation!.Limit);
            Assert.Equal(maxLineChars, d.Truncation.LimitValue);
        }

        [Fact]
        public void When_two_limits_are_passed_the_one_that_cut_first_is_reported()
        {
            // the byte limit leaves "a\nb\nc\nd", the line limit then cuts after "a\nb\n"
            var d = PlainText.Read(Encoding.ASCII.GetBytes("a\nb\nc\nd\ne\nf"), Truncate(maxBytes: 7, maxLines: 2));
            Assert.Equal("a\nb\n", d.Text);
            Assert.Equal(PlainTextLimit.Lines, d.Truncation!.Limit);
            Assert.Equal(7, d.Truncation.BytesRead);
            Assert.Equal(11, d.Truncation.TotalBytes);
        }

        // ------------------------------------------------------------------ (1) streams

        private sealed class EndlessStream : Stream
        {
            public long Served;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                for (int i = 0; i < count; i++) buffer[offset + i] = (byte)('a' + (Served + i) % 26);
                Served += count;
                return count;
            }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        [Fact]
        public void An_endless_stream_gives_its_first_part_and_is_never_read_further()
        {
            var s = new EndlessStream();
            var d = PlainText.Read(s, Truncate(maxBytes: 100_000));
            Assert.Equal(100_000, d.Text.Length);
            Assert.Equal(PlainTextLimit.InputBytes, d.Truncation!.Limit);
            Assert.Equal(100_000, d.Truncation.BytesRead);
            Assert.Null(d.Truncation.TotalBytes);
            Assert.True(s.Served <= 2 * 100_001, "read " + s.Served);
        }

        [Fact]
        public void A_seekable_stream_reports_its_total_length()
        {
            var ms = new MemoryStream(Encoding.ASCII.GetBytes("0123456789"));
            ms.Position = 2;
            var d = PlainText.Read(ms, Truncate(maxBytes: 4));
            Assert.Equal("2345", d.Text);
            Assert.Equal(8, d.Truncation!.TotalBytes);
            var whole = PlainText.Read(new MemoryStream(Encoding.ASCII.GetBytes("abc")), Truncate(maxBytes: 4));
            Assert.Null(whole.Truncation);
        }

        // ------------------------------------------------------------------ (2) why the bytes aren't UTF-8

        [Theory]
        [InlineData(new byte[] { 0x61, 0x62, 0xC3, 0x28 }, 2, 0xC3)]           // a lead byte without its continuation
        [InlineData(new byte[] { 0x61, 0xC0, 0x80 }, 1, 0xC0)]                 // overlong
        [InlineData(new byte[] { 0xED, 0xA0, 0x80 }, 0, 0xED)]                 // an encoded surrogate
        [InlineData(new byte[] { 0x61, 0x80 }, 1, 0x80)]                       // a stray continuation byte
        [InlineData(new byte[] { 0x61, 0x62, 0x63, 0xE2, 0x82 }, 3, 0xE2)]     // cut off at the real end
        [InlineData(new byte[] { 0xF4, 0x90, 0x80, 0x80 }, 0, 0xF4)]           // above U+10FFFF
        [InlineData(new byte[] { 0x93, 0x48, 0x94 }, 0, 0x93)]                 // windows-1252 curly quotes
        public void The_reason_for_the_fallback_is_the_first_bad_byte(byte[] bytes, int offset, int value)
        {
            foreach (var options in new[] { new PlainTextReadOptions(), Truncate() })
            {
                var d = PlainText.Read(bytes, options);
                Assert.Equal(TextEncodingSource.Fallback, d.EncodingSource);
                Assert.Equal(offset, d.FirstInvalidUtf8Offset);
                Assert.Equal((byte)value, d.FirstInvalidUtf8Byte);
            }
        }

        [Fact]
        public void There_is_no_reason_when_utf8_passed_or_was_not_checked()
        {
            Assert.Null(PlainText.Read(Encoding.UTF8.GetBytes("தமிழ்")).FirstInvalidUtf8Offset);
            // a byte order mark decides: the check doesn't run
            Assert.Null(PlainText.Read(B(0xEF, 0xBB, 0xBF, 0xFF)).FirstInvalidUtf8Offset);
            // the caller's encoding decides
            var caller = PlainText.Read(B(0xFF), new PlainTextReadOptions { Encoding = HtmlEncoding.GetEncoding("windows-1252") });
            Assert.Null(caller.FirstInvalidUtf8Offset);
            Assert.Null(caller.FirstInvalidUtf8Byte);
        }

        [Fact]
        public void A_sequence_cut_by_the_byte_limit_is_not_a_reason_but_a_real_bad_byte_before_it_is()
        {
            byte[] bytes = B(0x61, 0xE2, 0x82, 0xAC, 0x62);
            var cut = PlainText.Read(bytes, Truncate(maxBytes: 3));
            Assert.Equal(TextEncodingSource.Utf8Check, cut.EncodingSource);
            Assert.Null(cut.FirstInvalidUtf8Offset);
            Assert.Equal("a", cut.Text);

            var bad = PlainText.Read(B(0x61, 0xFF, 0xE2, 0x82, 0xAC), Truncate(maxBytes: 4));
            Assert.Equal(TextEncodingSource.Fallback, bad.EncodingSource);
            Assert.Equal(1, bad.FirstInvalidUtf8Offset);
            Assert.Equal((byte)0xFF, bad.FirstInvalidUtf8Byte);
        }

        // ------------------------------------------------------------------ (3) a warning for U+FFFD

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Bad_bytes_that_become_replacement_characters_are_warned(bool truncate)
        {
            var options = truncate ? Truncate() : new PlainTextReadOptions();
            var d = PlainText.Read(B(0xEF, 0xBB, 0xBF, 0x61, 0xFF, 0x62, 0xC3), options);
            Assert.Equal("a\uFFFDb\uFFFD", d.Text);
            Assert.Equal(2, d.ReplacementCount);
            var w = Assert.Single(d.Warnings, x => x.Code == MarkupWarningCode.InvalidBytesReplaced);
            Assert.Equal(MarkupWarningSeverity.ContentLoss, w.Severity);
            Assert.Equal(2, w.Count);
        }

        // F-1 (Checker, D-945/D-956): after a line cut, the replacement count and its warning describe only the kept text
        [Theory]
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0x0A, 0xFF, 0x62 }, 1, 100, "a\n", 0)]                    // the Checker's smallest case
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xFF, 0x0A, 0xFF, 0x0A, 0xFF }, 2, 100, "\uFFFD\n\uFFFD\n", 2)]  // kept ones still count
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61, 0xFF, 0x62, 0xFF, 0xFF }, 100, 3, "a\uFFFDb", 1)]         // a line-length cut
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xE2, 0x82, 0x41, 0xFF }, 100, 1, "\uFFFD", 1)]                 // cut between a U+FFFD and the next character
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x41, 0xE2, 0x82, 0x41 }, 100, 1, "A", 0)]                      // cut just before a bad sequence
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0xEF, 0xBF, 0xBD, 0x0A, 0xFF }, 1, 100, "\uFFFD\n", 0)]         // a real U+FFFD kept, a bad byte cut away
        [InlineData(new byte[] { 0xFF, 0xFE, 0x61, 0x00, 0x0A, 0x00, 0x00, 0xD8, 0x62, 0x00 }, 1, 100, "a\n", 0)]  // UTF-16: a lone surrogate cut away
        [InlineData(new byte[] { 0xFF, 0xFE, 0x41, 0x00, 0x00, 0xD8, 0x0A }, 100, 2, "A\uFFFD", 1)]              // UTF-16: a lone surrogate at the real end is kept, an odd byte isn't
        public void After_a_line_cut_only_replacements_in_the_kept_text_are_counted(byte[] bytes, int maxLines, int maxLineChars, string expected, int count)
        {
            var options = Truncate(maxLines: maxLines, maxLineChars: maxLineChars);
            foreach (var d in new[] { PlainText.Read(bytes, options), PlainText.Read(new MemoryStream(bytes), options), PlainText.Read(new OneWayStream(bytes), options) })
            {
                Assert.Equal(expected, d.Text);
                Assert.NotNull(d.Truncation);
                Assert.Equal(count, d.ReplacementCount);
                var w = d.Warnings.Where(x => x.Code == MarkupWarningCode.InvalidBytesReplaced).ToList();
                if (count == 0) Assert.Empty(w);
                else Assert.Equal(count, Assert.Single(w).Count);
            }
        }

        [Fact]
        public void After_a_line_cut_inside_a_byte_cut_only_the_kept_replacements_are_counted()
        {
            // the byte limit stops inside the third line; the line limit then keeps one line
            var d = PlainText.Read(B(0xEF, 0xBB, 0xBF, 0xFF, 0x0A, 0xFF, 0x0A, 0xFF, 0xFF), Truncate(maxBytes: 8, maxLines: 1));
            Assert.Equal("\uFFFD\n", d.Text);
            Assert.Equal(1, d.ReplacementCount);
            Assert.Equal(1, Assert.Single(d.Warnings, x => x.Code == MarkupWarningCode.InvalidBytesReplaced).Count);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(1000)]
        [InlineData(1365)]
        [InlineData(1366)]
        [InlineData(2731)]
        [InlineData(4999)]
        public void A_line_cut_deep_in_a_long_input_counts_exactly_the_kept_replacements(int maxLines)
        {
            // 5,000 lines "x", a bad byte, "y", LF: 4 bytes each, so the cut crosses many 4 KB blocks at different offsets
            var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
            for (int i = 0; i < 5000; i++) bytes.AddRange(B(0x78, 0xFF, 0x79, 0x0A));
            var d = PlainText.Read(bytes.ToArray(), Truncate(maxLines: maxLines));
            Assert.Equal(maxLines * 4, d.Text.Length);
            Assert.Equal(maxLines, d.ReplacementCount);
            Assert.Equal(maxLines, Assert.Single(d.Warnings, x => x.Code == MarkupWarningCode.InvalidBytesReplaced).Count);

            // and a line-length cut inside one long line, at every offset around a block edge
            var line = new List<byte> { 0xEF, 0xBB, 0xBF };
            for (int i = 0; i < 3000; i++) line.AddRange(B(0x78, 0xC3));   // "x" then a lead byte without its continuation
            foreach (int keep in new[] { 4093, 4094, 4095, 4096, 4097, 4098, 5999 })
            {
                var cut = PlainText.Read(line.ToArray(), Truncate(maxLineChars: keep));
                Assert.Equal(keep, cut.Text.Length);
                Assert.Equal(cut.Text.Count(c => c == '\uFFFD'), cut.ReplacementCount);
                Assert.Equal(keep / 2, cut.ReplacementCount);
            }
        }

        [Theory]
        [InlineData("shift_jis")]
        [InlineData("euc-kr")]
        [InlineData("big5")]
        [InlineData("utf-16le")]
        public void After_a_line_cut_in_a_callers_encoding_only_the_kept_replacements_are_counted(string label)
        {
            // none of these byte patterns can make a real U+FFFD in these encodings, so every U+FFFD is a replacement
            var encoding = HtmlEncoding.GetEncoding(label)!;
            byte[][] bits = { B(0x61), B(0x0A), B(0x0D, 0x0A), B(0x81), B(0xFF), B(0x82, 0xA0), B(0xB0, 0xA1), B(0x00, 0xD8), B(0x41, 0x00), B(0x0A, 0x00) };
            var failures = new List<string>();
            for (int i = 0; i < 3000 && failures.Count < 5; i++)
            {
                var r = new Random(9430 + i);
                var bytes = new List<byte>();
                int n = r.Next(40);
                for (int k = 0; k < n; k++) bytes.AddRange(bits[r.Next(bits.Length)]);
                var options = Truncate(maxLines: 1 + r.Next(5), maxLineChars: 1 + r.Next(10));
                options.Encoding = encoding;
                var d = PlainText.Read(bytes.ToArray(), options);
                int marks = d.Text.Count(c => c == '\uFFFD');
                if (d.ReplacementCount != marks) failures.Add(label + " " + (9430 + i) + ": " + d.ReplacementCount + " counted, " + marks + " in the text: [" + string.Join(" ", bytes.Select(x => x.ToString("X2"))) + "] " + options.Limits.MaxLines + "/" + options.Limits.MaxLineChars + " text [" + string.Join(" ", d.Text.Select(c => ((int)c).ToString("X4"))) + "]");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        /// <summary>A stream that can't seek.</summary>
        private sealed class OneWayStream : Stream
        {
            private readonly MemoryStream _inner;
            internal OneWayStream(byte[] bytes) => _inner = new MemoryStream(bytes);
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        [Fact]
        public void Detection_never_replaces_so_it_never_warns()
        {
            var d = PlainText.Read(B(0x61, 0xFF, 0x62));
            Assert.Equal(TextEncodingSource.Fallback, d.EncodingSource);
            Assert.Equal("aÿb", d.Text);
            Assert.Empty(d.Warnings);
            // a U+FFFD that is really in the text is not a replacement
            var real = PlainText.Read(Encoding.UTF8.GetBytes("a\uFFFDb"));
            Assert.Equal(0, real.ReplacementCount);
            Assert.Empty(real.Warnings);
        }

        // ------------------------------------------------------------------ (4) NUL and line-end counts, text unchanged

        [Theory]
        [InlineData("a\0b\r\nc\nd\re\0", 2, 1, 1, 1, PlainTextLineEndingStyle.Mixed)]
        [InlineData("one line", 0, 0, 0, 0, PlainTextLineEndingStyle.None)]
        [InlineData("a\nb\n", 0, 2, 0, 0, PlainTextLineEndingStyle.Lf)]
        [InlineData("a\r\nb\r\n", 0, 0, 2, 0, PlainTextLineEndingStyle.CrLf)]
        [InlineData("a\rb\r", 0, 0, 0, 2, PlainTextLineEndingStyle.Cr)]
        [InlineData("\r\r\n\n", 0, 1, 1, 1, PlainTextLineEndingStyle.Mixed)]
        [InlineData("\0\0\0", 3, 0, 0, 0, PlainTextLineEndingStyle.None)]
        public void Nul_and_line_ends_are_counted_and_left_as_they_are(string text, int nuls, int lf, int crlf, int cr, PlainTextLineEndingStyle style)
        {
            foreach (var options in new[] { new PlainTextReadOptions(), Truncate() })
            {
                var d = PlainText.Read(Encoding.UTF8.GetBytes(text), options);
                Assert.Equal(text, d.Text);
                Assert.Equal(nuls, d.NulCount);
                Assert.Equal(lf, d.LineEndings.Lf);
                Assert.Equal(crlf, d.LineEndings.CrLf);
                Assert.Equal(cr, d.LineEndings.Cr);
                Assert.Equal(style, d.LineEndings.Style);
                Assert.Empty(d.Warnings);
            }
        }

        [Fact]
        public void The_counts_describe_the_kept_text_when_truncated()
        {
            var d = PlainText.Read(Encoding.ASCII.GetBytes("a\0\r\nb\0\nc\0\r"), Truncate(maxLines: 1));
            Assert.Equal("a\0\r\n", d.Text);
            Assert.Equal(1, d.NulCount);
            Assert.Equal(PlainTextLineEndingStyle.CrLf, d.LineEndings.Style);
        }

        // ------------------------------------------------------------------ a property: truncation only ever cuts

        [Fact]
        public void A_truncated_read_is_always_a_prefix_of_the_whole_text_in_the_same_encoding()
        {
            byte[][] bits =
            {
                B(0x61), B(0x62), B(0x0A), B(0x0D), B(0x0D, 0x0A), B(0x00), B(0xC3, 0xA9), B(0xE2, 0x82, 0xAC),
                B(0xF0, 0x9F, 0x98, 0x80), B(0xE0, 0xAE, 0xA4), B(0xFF), B(0x80), B(0xC3), B(0x93),
            };
            byte[][] starts = { Array.Empty<byte>(), B(0xEF, 0xBB, 0xBF), B(0xFF, 0xFE), B(0xFE, 0xFF) };
            int seed = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_GUARD_SEED"), out int sd) ? sd : 943;
            var failures = new List<string>();
            for (int i = 0; i < 20000 && failures.Count < 10; i++)
            {
                var r = new Random(seed + i);
                var bytes = new List<byte>(starts[r.Next(starts.Length)]);
                int n = r.Next(30);
                for (int k = 0; k < n; k++) bytes.AddRange(bits[r.Next(bits.Length)]);
                byte[] input = bytes.ToArray();
                var opts = Truncate(maxBytes: 1 + r.Next(input.Length + 2), maxLines: 1 + r.Next(6), maxLineChars: 1 + r.Next(12));
                var d = PlainText.Read(input, opts);
                // the whole input in the encoding the read chose, read the same way (no byte limit)
                var whole = PlainText.Read(input, new PlainTextReadOptions
                {
                    Encoding = d.EncodingSource == TextEncodingSource.ByteOrderMark ? null : d.Encoding,
                    Limits = new MarkupLimits { MaxLines = int.MaxValue, MaxLineChars = int.MaxValue },
                }).Text;
                string id = "seed " + (seed + i);
                if (!whole.StartsWith(d.Text, StringComparison.Ordinal)) failures.Add(id + ": not a prefix: [" + string.Join(" ", input.Select(x => x.ToString("X2"))) + "] " + opts.Limits.MaxInputChars + "/" + opts.Limits.MaxLines + "/" + opts.Limits.MaxLineChars + " " + d.EncodingSource);
                // not truncated means the whole text (a truncated read can still be all of it: a cut inside a BOM)
                else if (d.Truncation is null && d.Text.Length != whole.Length) failures.Add(id + ": not truncated but " + d.Text.Length + " of " + whole.Length);
                else if ((d.Truncation is null) == d.Warnings.Any(w => w.Code == MarkupWarningCode.TextTruncated)) failures.Add(id + ": the warning and Truncation disagree");
                else if (d.LineCount > opts.Limits.MaxLines) failures.Add(id + ": " + d.LineCount + " lines");
                else if (d.LongestLineChars > opts.Limits.MaxLineChars) failures.Add(id + ": a line of " + d.LongestLineChars);
                // F-1: no input here holds a real U+FFFD (EF BF BD), so every U+FFFD in the text is a replacement, and only those count
                else if (d.ReplacementCount != d.Text.Count(c => c == '\uFFFD')) failures.Add(id + ": ReplacementCount " + d.ReplacementCount + " but " + d.Text.Count(c => c == '\uFFFD') + " in the text: [" + string.Join(" ", input.Select(x => x.ToString("X2"))) + "] " + opts.Limits.MaxInputChars + "/" + opts.Limits.MaxLines + "/" + opts.Limits.MaxLineChars);
                else if (d.Warnings.Where(w => w.Code == MarkupWarningCode.InvalidBytesReplaced).Sum(w => w.Count) != d.ReplacementCount) failures.Add(id + ": the warning count and ReplacementCount disagree");
            }
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }
    }
}
