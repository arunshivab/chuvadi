using System.Text;
using Chuvadi.Internal.Text;

namespace Chuvadi.Internal.Tests.Text;

/// <summary>The shared encoding detector (D-424, D-429; Pim Q4).</summary>
public class TextEncodingDetectorTests
{
    private static readonly Encoding Fallback = TextEncodingDetector.Windows1252;

    private static byte[] B(params int[] b) => b.Select(x => (byte)x).ToArray();

    // ---- Detect: byte order marks ----

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x41 }, 65001, 3)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x41, 0x00 }, 1200, 2)]
    [InlineData(new byte[] { 0xFE, 0xFF, 0x00, 0x41 }, 1201, 2)]
    [InlineData(new byte[] { 0xFF, 0xFE, 0x00, 0x00, 0x41, 0x00, 0x00, 0x00 }, 12000, 4)]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE, 0xFF, 0x00, 0x00, 0x00, 0x41 }, 12001, 4)]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF }, 65001, 3)]
    [InlineData(new byte[] { 0xFF, 0xFE }, 1200, 2)]
    public void Detect_Bom(byte[] bytes, int codePage, int bomLength)
    {
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.Equal(EncodingSource.Bom, d.Source);
        Assert.Equal(codePage, d.Encoding.CodePage);
        Assert.Equal(bomLength, d.BomLength);
        string text = TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int bad);
        Assert.Equal(bytes.Length > bomLength ? "A" : string.Empty, text);
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Detect_BomWinsOverCallerAndSpecification()
    {
        EncodingDetection d = TextEncodingDetector.Detect(B(0xEF, 0xBB, 0xBF, 0x41), Encoding.Unicode, Fallback, Encoding.Latin1);
        Assert.Equal(EncodingSource.Bom, d.Source);
        Assert.Equal(65001, d.Encoding.CodePage);
    }

    [Theory]
    [InlineData(new byte[] { 0xEF, 0xBB })]
    [InlineData(new byte[] { 0xEF })]
    [InlineData(new byte[] { 0xFE })]
    [InlineData(new byte[] { 0x00, 0x00, 0xFE })]
    public void Detect_PartialBom_IsNotABom(byte[] bytes)
    {
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.NotEqual(EncodingSource.Bom, d.Source);
        Assert.Equal(0, d.BomLength);
    }

    [Fact]
    public void TryGetBom_WithoutUtf32_ReadsFFFE0000AsUtf16()
    {
        Assert.True(TextEncodingDetector.TryGetBom(B(0xFF, 0xFE, 0x00, 0x00), includeUtf32: false, out Encoding? e, out int n));
        Assert.Equal(1200, e!.CodePage);
        Assert.Equal(2, n);
        Assert.False(TextEncodingDetector.TryGetBom(B(0x00, 0x00, 0xFE, 0xFF), includeUtf32: false, out _, out _));
        Assert.True(TextEncodingDetector.TryGetBom(B(0xFF, 0xFE, 0x00, 0x00), includeUtf32: true, out e, out n));
        Assert.Equal(12000, e!.CodePage);
        Assert.Equal(4, n);
    }

    [Fact]
    public void TryGetBom_None()
    {
        Assert.False(TextEncodingDetector.TryGetBom(B(0x41, 0x42), includeUtf32: true, out Encoding? e, out int n));
        Assert.Null(e);
        Assert.Equal(0, n);
        Assert.False(TextEncodingDetector.TryGetBom(ReadOnlySpan<byte>.Empty, includeUtf32: true, out _, out _));
    }

    // ---- Detect: the order after the BOM ----

    [Fact]
    public void Detect_Caller_WinsOverSpecificationAndUtf8()
    {
        Encoding caller = Encoding.GetEncoding(28591);
        EncodingDetection d = TextEncodingDetector.Detect(B(0x41), caller, Fallback, Encoding.UTF8);
        Assert.Equal(EncodingSource.Caller, d.Source);
        Assert.Same(caller, d.Encoding);
        Assert.Equal(0, d.BomLength);
    }

    [Fact]
    public void Detect_Specification_WinsOverUtf8CheckAndFallback()
    {
        Encoding spec = new UTF8Encoding(false, false);
        EncodingDetection d = TextEncodingDetector.Detect(B(0xE9, 0x80), null, Fallback, spec);
        Assert.Equal(EncodingSource.Specification, d.Source);
        Assert.Same(spec, d.Encoding);
    }

    [Fact]
    public void Detect_ValidUtf8_IsUtf8Check()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("தமிழ் é €");
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.Equal(EncodingSource.Utf8Check, d.Source);
        Assert.Equal(65001, d.Encoding.CodePage);
        Assert.Equal("தமிழ் é €", TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int bad));
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Detect_AsciiAndEmpty_AreUtf8Check()
    {
        Assert.Equal(EncodingSource.Utf8Check, TextEncodingDetector.Detect(B(0x41, 0x0A), null, Fallback).Source);
        Assert.Equal(EncodingSource.Utf8Check, TextEncodingDetector.Detect(ReadOnlySpan<byte>.Empty, null, Fallback).Source);
    }

    [Fact]
    public void Detect_InvalidUtf8_IsFallback()
    {
        byte[] bytes = B(0x63, 0x61, 0x66, 0xE9, 0x20, 0x80);
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.Equal(EncodingSource.Fallback, d.Source);
        Assert.Same(Fallback, d.Encoding);
        Assert.Equal("café €", TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int bad));
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Detect_NullFallback_Throws() =>
        Assert.Throws<ArgumentNullException>(() => TextEncodingDetector.Detect(B(0x41), null, null!));

    // ---- IsValidUtf8 ----

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x41 })]
    [InlineData(new byte[] { 0xC3, 0xA9 })]
    [InlineData(new byte[] { 0xE2, 0x82, 0xAC })]
    [InlineData(new byte[] { 0xF0, 0x9F, 0x98, 0x80 })]
    [InlineData(new byte[] { 0xF4, 0x8F, 0xBF, 0xBF })]
    [InlineData(new byte[] { 0xED, 0x9F, 0xBF })]
    [InlineData(new byte[] { 0xEF, 0xBF, 0xBD })]
    public void IsValidUtf8_True(byte[] bytes) => Assert.True(TextEncodingDetector.IsValidUtf8(bytes));

    [Theory]
    [InlineData(new byte[] { 0xC0, 0xAF })]             // overlong '/'
    [InlineData(new byte[] { 0xC1, 0xBF })]             // overlong
    [InlineData(new byte[] { 0xE0, 0x80, 0xAF })]       // overlong
    [InlineData(new byte[] { 0xF0, 0x80, 0x80, 0xAF })] // overlong
    [InlineData(new byte[] { 0xED, 0xA0, 0x80 })]       // encoded high surrogate
    [InlineData(new byte[] { 0xED, 0xBF, 0xBF })]       // encoded low surrogate
    [InlineData(new byte[] { 0xF4, 0x90, 0x80, 0x80 })] // above U+10FFFF
    [InlineData(new byte[] { 0xF5, 0x80, 0x80, 0x80 })]
    [InlineData(new byte[] { 0xF8, 0x88, 0x80, 0x80, 0x80 })] // old 5-byte form
    [InlineData(new byte[] { 0xFE })]
    [InlineData(new byte[] { 0xFF })]
    [InlineData(new byte[] { 0x80 })]                   // stray continuation
    [InlineData(new byte[] { 0x41, 0xBF })]
    [InlineData(new byte[] { 0xE2, 0x82 })]             // cut off at the end
    [InlineData(new byte[] { 0xF0, 0x9F, 0x98 })]
    [InlineData(new byte[] { 0xC3 })]
    [InlineData(new byte[] { 0xC3, 0x41 })]
    public void IsValidUtf8_False(byte[] bytes) => Assert.False(TextEncodingDetector.IsValidUtf8(bytes));

    // ---- Decode and the replacement count ----

    [Theory]
    [InlineData(new byte[] { 0xC3, 0x28, 0xFF }, "�(�", 2)]
    [InlineData(new byte[] { 0x41, 0xE2, 0x82 }, "A�", 1)]               // one maximal subpart
    [InlineData(new byte[] { 0xF0, 0x80, 0x80 }, "���", 3)]    // F0 then two stray continuations
    [InlineData(new byte[] { 0xED, 0xA0, 0x80 }, "���", 3)]
    [InlineData(new byte[] { 0xEF, 0xBF, 0xBD }, "�", 0)]                // a real U+FFFD is not counted
    [InlineData(new byte[] { 0xEF, 0xBF, 0xBD, 0x80 }, "��", 1)]
    public void Decode_Utf8_CountsBadSequences(byte[] bytes, string expected, int count)
    {
        string text = TextEncodingDetector.Decode(bytes, new UTF8Encoding(false, false), 0, out int bad);
        Assert.Equal(expected, text);
        Assert.Equal(count, bad);
    }

    [Fact]
    public void Decode_Utf16_OddTrailingByteAndLoneSurrogate()
    {
        // 'A', then a lone high surrogate D800 followed by 'B', then one trailing byte.
        byte[] bytes = B(0x41, 0x00, 0x00, 0xD8, 0x42, 0x00, 0x43);
        string text = TextEncodingDetector.Decode(bytes, new UnicodeEncoding(false, false, false), 0, out int bad);
        Assert.Equal("A�B�", text);
        Assert.Equal(2, bad);
    }

    [Fact]
    public void Decode_Utf32_OutOfRangeValue()
    {
        byte[] bytes = B(0xFF, 0xFE, 0x00, 0x00, 0x41, 0x00, 0x00, 0x00, 0x00, 0x00, 0x11, 0x00);
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        string text = TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int bad);
        Assert.Equal("A�", text);
        Assert.Equal(1, bad);
    }

    [Fact]
    public void Decode_ThrowingCallerEncoding_DoesNotThrowAndIsNotChanged()
    {
        var strict = new UTF8Encoding(false, true);
        string text = TextEncodingDetector.Decode(B(0x41, 0xFF), strict, 0, out int bad);
        Assert.Equal("A�", text);
        Assert.Equal(1, bad);
        Assert.IsType<DecoderExceptionFallback>(strict.DecoderFallback);
        Assert.Throws<DecoderFallbackException>(() => strict.GetString(new byte[] { 0xFF }));
    }

    [Fact]
    public void Decode_ReadOnlyBclEncoding_IsClonedNotChanged()
    {
        Encoding utf8 = Encoding.UTF8;
        DecoderFallback before = utf8.DecoderFallback;
        _ = TextEncodingDetector.Decode(B(0xFF), utf8, 0, out int bad);
        Assert.Equal(1, bad);
        Assert.Same(before, utf8.DecoderFallback);
    }

    [Fact]
    public void Decode_ReplacementEncoding()
    {
        Encoding e = TextEncodingDetector.GetEncoding("replacement")!;
        Assert.Equal("�", TextEncodingDetector.Decode(B(0x41, 0x42), e, 0, out int bad));
        Assert.Equal(1, bad);
        Assert.Equal(string.Empty, TextEncodingDetector.Decode(ReadOnlySpan<byte>.Empty, e, 0, out bad));
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Decode_ShiftJis_BadTrailByte()
    {
        Encoding sjis = TextEncodingDetector.GetEncoding("shift_jis")!;
        // 0x82 0xA0 is "あ"; 0x82 followed by 0x20 is a bad pair.
        string text = TextEncodingDetector.Decode(B(0x82, 0xA0, 0x82), sjis, 0, out int bad);
        Assert.StartsWith("あ", text);
        Assert.Equal(1, bad);
    }

    [Fact]
    public void Decode_SkipsTheBomOnly()
    {
        byte[] bytes = B(0xEF, 0xBB, 0xBF, 0xEF, 0xBB, 0xBF, 0x41);
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.Equal("﻿A", TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out _));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Decode_BadBomLength_Throws(int bomLength) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TextEncodingDetector.Decode(B(0x41, 0x42), Encoding.UTF8, bomLength, out _));

    [Fact]
    public void Decode_NullEncoding_Throws() =>
        Assert.Throws<ArgumentNullException>(() => TextEncodingDetector.Decode(B(0x41), null!, 0, out _));

    [Fact]
    public void Decode_ControlCharactersAndLineEndings_AreKeptExactly()
    {
        byte[] bytes = B(0x00, 0x09, 0x0D, 0x0A, 0x0D, 0x0B, 0x0C, 0x7F, 0x41, 0x20, 0x20);
        EncodingDetection d = TextEncodingDetector.Detect(bytes, null, Fallback);
        Assert.Equal("\0\t\r\n\r\v\f\u007FA  ", TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int bad));
        Assert.Equal(0, bad);
    }

    [Fact]
    public void Decode_Large_CountIsExact()
    {
        // 4 MiB of "ab" with a bad byte every 1,000 bytes.
        byte[] bytes = new byte[4 * 1024 * 1024];
        int expected = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (i % 1000 == 999) { bytes[i] = 0xFF; expected++; }
            else bytes[i] = (byte)(i % 2 == 0 ? 'a' : 'b');
        }
        string text = TextEncodingDetector.Decode(bytes, new UTF8Encoding(false, false), 0, out int bad);
        Assert.Equal(expected, bad);
        Assert.Equal(bytes.Length, text.Length);
        Assert.Equal(expected, text.Count(c => c == '�'));
    }

    [Fact]
    public void Decode_InParallel_EachCallCountsItsOwn()
    {
        var results = new int[64];
        Parallel.For(0, 64, i =>
        {
            byte[] bytes = Enumerable.Range(0, 2000).Select(j => j % 64 < i ? (byte)0xFF : (byte)'x').ToArray();
            _ = TextEncodingDetector.Decode(bytes, Encoding.UTF8, 0, out int bad);
            results[i] = bad;
        });
        for (int i = 0; i < 64; i++)
        {
            int expected = Enumerable.Range(0, 2000).Count(j => j % 64 < i);
            Assert.Equal(expected, results[i]);
        }
    }

    // ---- No global registration ----

    [Fact]
    public void NothingIsRegisteredGlobally()
    {
        _ = TextEncodingDetector.GetEncoding("shift_jis");
        _ = TextEncodingDetector.GetEncoding("windows-1252");
        _ = TextEncodingDetector.Windows1252;
        _ = WhatwgEncodings.FromCodePage(437);
        _ = TextEncodingDetector.Detect(B(0xE9), null, TextEncodingDetector.Windows1252);
        // Code page 1252 is not built into .NET; it is only reachable through a registered provider.
        Assert.ThrowsAny<Exception>(() => Encoding.GetEncoding(1252));
        Assert.ThrowsAny<Exception>(() => Encoding.GetEncoding("shift_jis"));
    }
}
