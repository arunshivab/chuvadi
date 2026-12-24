using System.Text;
using Chuvadi.Mail.Mapi.Internal;
using Chuvadi.Mail.Mapi.Tests.TestSupport;

namespace Chuvadi.Mail.Mapi.Tests;

public class CompressedRtfTests
{
    // [MS-OXRTFCP] 3.1.1, example 1: "{\rtf1\ansi\ansicpg1252\pard hello world}" + CRLF.
    private static readonly byte[] SpecExample = Convert.FromHexString(
        "2D0000002B0000004C5A4675F1C5C7A703000A007263706731323542320AF32068656C090020627705B06C647D0A800FA0");

    private static byte[] Decompress(byte[] input, MapiReaderOptions? options = null, CancellationToken ct = default) =>
        CompressedRtf.Decompress(input, options ?? new MapiReaderOptions(), "/__substg1.0_10090102", ct);

    [Fact]
    public void Initial_dictionary_is_207_bytes()
    {
        Assert.Equal(207, CompressedRtf.InitialDictionaryLength);
    }

    [Fact]
    public void Spec_example_decompresses_exactly()
    {
        byte[] rtf = Decompress(SpecExample);
        Assert.Equal("{\\rtf1\\ansi\\ansicpg1252\\pard hello world}\r\n", Encoding.ASCII.GetString(rtf));
    }

    [Fact]
    public void Spec_example_crc_matches_the_stored_crc()
    {
        Assert.Equal(0xA7C7C5F1u, CompressedRtf.Crc(SpecExample.AsSpan(16)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(43)]
    [InlineData(5000)]
    [InlineData(70_000)]
    public void Round_trip_through_the_test_encoder_is_byte_identical(int size)
    {
        var rng = new Random(size);
        // RTF-like text with repetition, plus a few random bytes, so both literals and references occur.
        var sb = new StringBuilder("{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0 Arial;}}");
        while (sb.Length < size)
            sb.Append(rng.Next(4) == 0 ? ((char)rng.Next(32, 127)).ToString() : "\\par hello world ");
        byte[] raw = Encoding.ASCII.GetBytes(sb.ToString()[..size]);
        byte[] compressed = LzfuEncoder.Compress(raw);
        Assert.Equal(raw, Decompress(compressed));
    }

    [Fact]
    public void Literal_only_stream_decompresses()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 abc}");
        Assert.Equal(raw, Decompress(LzfuEncoder.Compress(raw, useReferences: false)));
    }

    [Fact]
    public void Stream_without_end_marker_is_accepted_when_the_size_matches()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 no end marker}");
        Assert.Equal(raw, Decompress(LzfuEncoder.Compress(raw, writeEndMarker: false)));
    }

    [Fact]
    public void Mela_returns_the_raw_bytes()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 uncompressed}");
        Assert.Equal(raw, Decompress(LzfuEncoder.Compress(raw, compType: CompressedRtf.TypeUncompressed)));
    }

    [Fact]
    public void Mela_with_declared_size_past_the_data_is_an_integrity_error()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 x}");
        byte[] bad = LzfuEncoder.Compress(raw, compType: CompressedRtf.TypeUncompressed, rawSizeOverride: 100);
        Assert.Throws<MapiIntegrityException>(() => Decompress(bad));
    }

    [Fact]
    public void Bad_crc_throws_integrity_exception_by_default()
    {
        byte[] bad = (byte[])SpecExample.Clone();
        bad[12] ^= 0xFF;
        var ex = Assert.Throws<MapiIntegrityException>(() => Decompress(bad));
        Assert.Contains("CRC", ex.Message);
        Assert.Equal("/__substg1.0_10090102", ex.StoragePath);
    }

    [Fact]
    public void Bad_crc_with_verification_off_still_decompresses()
    {
        byte[] bad = (byte[])SpecExample.Clone();
        bad[12] ^= 0xFF;
        byte[] rtf = Decompress(bad, new MapiReaderOptions { VerifyRtfCrc = false });
        Assert.Equal(43, rtf.Length);
    }

    [Fact]
    public void Declared_size_larger_than_output_is_an_integrity_error()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 short}");
        Assert.Throws<MapiIntegrityException>(() => Decompress(LzfuEncoder.Compress(raw, rawSizeOverride: (uint)raw.Length + 1)));
    }

    [Fact]
    public void Output_past_the_declared_size_stops_at_once()
    {
        byte[] raw = Encoding.ASCII.GetBytes(new string('a', 10_000));
        var ex = Assert.Throws<MapiIntegrityException>(() => Decompress(LzfuEncoder.Compress(raw, rawSizeOverride: 100)));
        Assert.Contains("more than the 100 bytes", ex.Message);
    }

    [Fact]
    public void Declared_size_over_the_limit_throws_before_decompressing()
    {
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 x}");
        byte[] input = LzfuEncoder.Compress(raw, rawSizeOverride: 64u * 1024 * 1024 + 1);
        var ex = Assert.Throws<MapiLimitExceededException>(() => Decompress(input));
        Assert.Equal(MapiLimit.RtfDecompressedBytes, ex.Limit);
        Assert.Equal(64L * 1024 * 1024, ex.Maximum);
        Assert.Equal(64L * 1024 * 1024 + 1, ex.Actual);
    }

    [Fact]
    public void Declared_size_beyond_maximum_expansion_is_refused_without_allocating()
    {
        // Fuzzing found that a 49-byte value declaring 64 MiB made the reader allocate 64 MiB before failing.
        byte[] raw = Encoding.ASCII.GetBytes("{\\rtf1 x}");
        byte[] input = LzfuEncoder.Compress(raw, rawSizeOverride: 60u * 1024 * 1024);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Throws<MapiIntegrityException>(() => Decompress(input));
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1024 * 1024);
    }

    [Fact]
    public void Limit_null_turns_the_size_check_off()
    {
        byte[] raw = Encoding.ASCII.GetBytes(new string('z', 2000));
        Assert.Equal(raw, Decompress(LzfuEncoder.Compress(raw), new MapiReaderOptions { MaxRtfDecompressedBytes = null }));
        Assert.Throws<MapiLimitExceededException>(() =>
            Decompress(LzfuEncoder.Compress(raw), new MapiReaderOptions { MaxRtfDecompressedBytes = 1999 }));
    }

    [Fact]
    public void Short_header_is_a_format_error()
    {
        Assert.Throws<MapiFormatException>(() => Decompress(new byte[15]));
    }

    [Fact]
    public void Compsize_past_the_input_is_a_format_error()
    {
        byte[] bad = (byte[])SpecExample.Clone();
        bad[0] = 0xFF;
        Assert.Throws<MapiFormatException>(() => Decompress(bad));
    }

    [Fact]
    public void Compsize_smaller_than_the_header_is_a_format_error()
    {
        byte[] bad = (byte[])SpecExample.Clone();
        bad[0] = 4; bad[1] = 0; bad[2] = 0; bad[3] = 0;
        Assert.Throws<MapiFormatException>(() => Decompress(bad));
    }

    [Fact]
    public void Bytes_after_compsize_are_not_part_of_the_rtf_and_are_warned()
    {
        byte[] padded = SpecExample.Concat(new byte[] { 1, 2, 3, 4 }).ToArray();
        var w = new List<MapiWarning>();
        Assert.Equal(43, CompressedRtf.Decompress(padded, new MapiReaderOptions(), null, default, w).Length);
        var one = Assert.Single(w);
        Assert.Equal(MapiWarningCode.CompressedRtfTrailingBytes, one.Code);
        Assert.Equal(SpecExample.Length, one.Offset);
        var none = new List<MapiWarning>();
        CompressedRtf.Decompress(SpecExample, new MapiReaderOptions(), null, default, none);
        Assert.Empty(none);
    }

    [Fact]
    public void Unknown_comptype_is_unsupported()
    {
        byte[] bad = LzfuEncoder.WithHeader(new byte[] { 0 }, 1, 0x12345678, 0);
        Assert.Throws<MapiUnsupportedException>(() => Decompress(bad));
    }

    [Fact]
    public void Reference_cut_in_half_is_a_format_error()
    {
        // Control byte says "reference" but only one byte follows.
        byte[] body = { 0x01, 0x00 };
        byte[] bad = LzfuEncoder.WithHeader(body, 10, CompressedRtf.TypeCompressed, CompressedRtf.Crc(body));
        Assert.Throws<MapiFormatException>(() => Decompress(bad));
    }

    [Fact]
    public void Cancellation_is_honoured_on_large_output()
    {
        byte[] raw = Encoding.ASCII.GetBytes(new string('q', 300_000));
        byte[] input = LzfuEncoder.Compress(raw);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Decompress(input, ct: cts.Token));
    }

    [Fact]
    public void Maximum_expansion_is_bounded_by_the_declared_size()
    {
        // All references of length 17: the strongest expansion LZFu allows. The declared size caps the allocation.
        byte[] raw = Encoding.ASCII.GetBytes(new string('{', 100_000));
        byte[] input = LzfuEncoder.Compress(raw);
        Assert.True(input.Length * 6 < raw.Length, "expected strong compression");
        Assert.Equal(raw, Decompress(input));
    }
}
