using System.Text;
using Chuvadi.Markup.Text;

namespace Chuvadi.Markup.Tests.Text
{
    /// <summary>T3 (D-424, D-429): the safe plain-text reader.</summary>
    public class PlainTextReadTests
    {
        private static byte[] B(params int[] b) => b.Select(x => (byte)x).ToArray();

        [Fact]
        public void Utf8_WithoutBom_IsUtf8Check()
        {
            var d = PlainText.Read(Encoding.UTF8.GetBytes("தமிழ்\r\nline 2\n"));
            Assert.Equal("தமிழ்\r\nline 2\n", d.Text);
            Assert.Equal(TextEncodingSource.Utf8Check, d.EncodingSource);
            Assert.Equal(65001, d.Encoding.CodePage);
            Assert.Equal(0, d.BomLength);
            Assert.Equal(0, d.ReplacementCount);
            Assert.Equal(2, d.LineCount);
            Assert.Equal(6, d.LongestLineChars);
        }

        [Theory]
        [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x61 }, 3, 65001)]
        [InlineData(new byte[] { 0xFF, 0xFE, 0x61, 0x00 }, 2, 1200)]
        [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x61 }, 2, 1201)]
        [InlineData(new byte[] { 0xFF, 0xFE, 0x00, 0x00, 0x61, 0x00, 0x00, 0x00 }, 4, 12000)]
        [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, 0x61 }, 4, 12001)]
        public void Bom_IsSkippedAndReported(byte[] bytes, int bomLength, int codePage)
        {
            var d = PlainText.Read(bytes);
            Assert.Equal("a", d.Text);
            Assert.Equal(TextEncodingSource.ByteOrderMark, d.EncodingSource);
            Assert.Equal(bomLength, d.BomLength);
            Assert.Equal(codePage, d.Encoding.CodePage);
        }

        [Fact]
        public void Bom_WinsOverCallerEncoding()
        {
            var d = PlainText.Read(B(0xEF, 0xBB, 0xBF, 0xC3, 0xA9), new PlainTextReadOptions { Encoding = Encoding.Latin1 });
            Assert.Equal("é", d.Text);
            Assert.Equal(TextEncodingSource.ByteOrderMark, d.EncodingSource);
        }

        [Fact]
        public void CallerEncoding_IsUsed()
        {
            var koi8 = Chuvadi.Markup.Html.HtmlEncoding.GetEncoding("koi8-r")!;
            var d = PlainText.Read(B(0xF0, 0xD2, 0xC9), new PlainTextReadOptions { Encoding = koi8 });
            Assert.Equal("При", d.Text);
            Assert.Equal(TextEncodingSource.Caller, d.EncodingSource);
        }

        [Fact]
        public void InvalidUtf8_FallsBackToWindows1252()
        {
            var d = PlainText.Read(B(0x63, 0x61, 0x66, 0xE9, 0x20, 0x80, 0x93, 0x94));
            Assert.Equal("café €“”", d.Text);
            Assert.Equal(TextEncodingSource.Fallback, d.EncodingSource);
            Assert.Equal(1252, d.Encoding.CodePage);
            Assert.Equal(0, d.ReplacementCount);
        }

        [Fact]
        public void FallbackEncoding_CanBeChosen()
        {
            var d = PlainText.Read(B(0xE9, 0x80), new PlainTextReadOptions { FallbackEncoding = Encoding.Latin1 });
            Assert.Equal("é\u0080", d.Text);
            Assert.Equal(TextEncodingSource.Fallback, d.EncodingSource);
        }

        [Fact]
        public void BadBytes_AreCountedNotThrown()
        {
            var d = PlainText.Read(B(0xEF, 0xBB, 0xBF, 0x41, 0xC3, 0x28, 0xFF));
            Assert.Equal("A�(�", d.Text);
            Assert.Equal(2, d.ReplacementCount);
        }

        [Fact]
        public void ExistingReplacementCharacter_IsNotCounted()
        {
            var d = PlainText.Read(B(0xEF, 0xBF, 0xBD));
            Assert.Equal("�", d.Text);
            Assert.Equal(0, d.ReplacementCount);
        }

        [Fact]
        public void Text_IsExact_ControlsSpacesAndLineEndsKept()
        {
            string s = "  lead\ttab\0nul\u000B\u000C\r\rcr\n\n  trail  \u0085\u2028";
            var d = PlainText.Read(Encoding.UTF8.GetBytes(s));
            Assert.Equal(s, d.Text);
        }

        [Fact]
        public void ASecondBom_IsText()
        {
            var d = PlainText.Read(B(0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, 0x61));
            Assert.Equal("\uFEFFa", d.Text);
            Assert.Equal(3, d.BomLength);
        }

        [Theory]
        [InlineData("", 0, 0)]
        [InlineData("a", 1, 1)]
        [InlineData("a\n", 1, 1)]
        [InlineData("a\nb", 2, 1)]
        [InlineData("\n", 1, 0)]
        [InlineData("\n\n", 2, 0)]
        [InlineData("ab\r\ncde\rf\n", 3, 3)]
        [InlineData("a\r\n\r\n", 2, 1)]
        [InlineData("x\u2028y\u0085z", 1, 5)]
        public void LineCount_LfCrCrlfOnly(string text, int lines, int longest)
        {
            var d = PlainText.Read(Encoding.UTF8.GetBytes(text));
            Assert.Equal(lines, d.LineCount);
            Assert.Equal(longest, d.LongestLineChars);
        }

        [Fact]
        public void Empty()
        {
            var d = PlainText.Read(ReadOnlySpan<byte>.Empty);
            Assert.Equal(string.Empty, d.Text);
            Assert.Equal(0, d.LineCount);
            Assert.Equal(TextEncodingSource.Utf8Check, d.EncodingSource);
        }

        [Fact]
        public void Default_LimitsAreStrict()
        {
            var o = new PlainTextReadOptions();
            Assert.Equal(MarkupLimits.Strict().MaxInputChars, o.Limits.MaxInputChars);
            Assert.Equal(1_000_000, o.Limits.MaxLines);
            Assert.Equal(1024 * 1024, o.Limits.MaxLineChars);
            Assert.Equal(4 * 1024 * 1024, new MarkupLimits().MaxLines);
            Assert.Equal(32 * 1024 * 1024, new MarkupLimits().MaxLineChars);
        }

        [Fact]
        public void InputLimit_CountsBytes()
        {
            var o = new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 4 } };
            Assert.Equal("abcd", PlainText.Read("abcd"u8, o).Text);
            var ex = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read("abcde"u8, o));
            Assert.Equal(nameof(MarkupLimits.MaxInputChars), ex.LimitName);
            Assert.Equal(4, ex.Limit);
            Assert.Equal(5, ex.Actual);
            // The byte order mark counts towards the limit: 3 + 2 bytes is over 4.
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(B(0xEF, 0xBB, 0xBF, 0x61, 0x62), o));
        }

        [Fact]
        public void LineLimits()
        {
            var o = new PlainTextReadOptions { Limits = new MarkupLimits { MaxLines = 2, MaxLineChars = 3 } };
            var d = PlainText.Read("abc\r\ndef\n"u8, o);
            Assert.Equal(2, d.LineCount);
            var lines = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read("a\nb\nc"u8, o));
            Assert.Equal(nameof(MarkupLimits.MaxLines), lines.LimitName);
            Assert.Equal(3, lines.Actual);
            var len = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read("abcd"u8, o));
            Assert.Equal(nameof(MarkupLimits.MaxLineChars), len.LimitName);
            Assert.Equal(4, len.Actual);
            // An empty line after the last line end is not a line.
            Assert.Equal(2, PlainText.Read("a\nb\n"u8, o).LineCount);
        }

        [Fact]
        public void LongLine_InStrictDefaults_Throws()
        {
            byte[] big = Enumerable.Repeat((byte)'x', 1024 * 1024 + 1).ToArray();
            var ex = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(big));
            Assert.Equal(nameof(MarkupLimits.MaxLineChars), ex.LimitName);
            big[^1] = (byte)'\n';
            Assert.Equal(1, PlainText.Read(big).LineCount);
        }

        [Fact]
        public void InvalidLimits_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PlainText.Read("a"u8, new PlainTextReadOptions { Limits = new MarkupLimits { MaxLines = 0 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => PlainText.Read("a"u8, new PlainTextReadOptions { Limits = new MarkupLimits { MaxLineChars = -1 } }));
            Assert.Throws<ArgumentException>(() => PlainText.Read("a"u8, new PlainTextReadOptions { Limits = null! }));
        }

        [Fact]
        public void Cancelled_Throws()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            Assert.Throws<OperationCanceledException>(() => PlainText.Read("a"u8, null, cts.Token));
            Assert.Throws<OperationCanceledException>(() => PlainText.Read(new MemoryStream(new byte[10]), null, cts.Token));
        }

        [Fact]
        public void Stream_ReadsFromPositionAndLeavesOpen()
        {
            var ms = new MemoryStream(Encoding.UTF8.GetBytes("skip|café"));
            ms.Position = 5;
            var d = PlainText.Read(ms);
            Assert.Equal("café", d.Text);
            Assert.True(ms.CanRead);
        }

        [Fact]
        public void Stream_Seekable_TooLong_RefusedBeforeReading()
        {
            var ms = new MemoryStream(new byte[100]);
            var ex = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(ms, new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 99 } }));
            Assert.Equal(100, ex.Actual);
            Assert.Equal(0, ms.Position);
        }

        [Fact]
        public void Stream_NonSeekable_ReadsAtMostLimitPlusOne()
        {
            var endless = new EndlessStream();
            var ex = Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(endless, new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 200_000 } }));
            Assert.Equal(nameof(MarkupLimits.MaxInputChars), ex.LimitName);
            Assert.True(endless.BytesRead <= 200_001 + 64 * 1024, "read " + endless.BytesRead);
        }

        [Fact]
        public void Stream_NonSeekable_ExactlyAtLimit()
        {
            var s = new NonSeekable(Enumerable.Repeat((byte)'a', 70_000).ToArray());
            var d = PlainText.Read(s, new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 70_000 } });
            Assert.Equal(70_000, d.Text.Length);
            var s2 = new NonSeekable(Enumerable.Repeat((byte)'a', 70_001).ToArray());
            Assert.Throws<MarkupLimitExceededException>(() => PlainText.Read(s2, new PlainTextReadOptions { Limits = new MarkupLimits { MaxInputChars = 70_000 } }));
        }

        [Fact]
        public void Stream_Null_AndUnreadable_Throw()
        {
            Assert.Throws<ArgumentNullException>(() => PlainText.Read((Stream)null!));
            var closed = new MemoryStream();
            closed.Dispose();
            Assert.Throws<ArgumentException>(() => PlainText.Read(closed));
        }

        [Fact]
        public void ReadThenToHtml_IsSafe()
        {
            var d = PlainText.Read("<script>alert(1)</script> https://x.example"u8);
            string html = PlainText.ToHtml(d.Text);
            Assert.DoesNotContain("<script", html);
            Assert.Contains("data-chuvadi-href=\"https://x.example\"", html);
        }

        private sealed class EndlessStream : Stream
        {
            public long BytesRead;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                buffer.AsSpan(offset, count).Fill((byte)'a');
                BytesRead += count;
                return count;
            }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }

        private sealed class NonSeekable : Stream
        {
            private readonly MemoryStream _inner;
            public NonSeekable(byte[] data) => _inner = new MemoryStream(data);
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, Math.Min(count, 1000));
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
