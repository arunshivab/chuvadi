using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// 1.2.0: bzip2 (zip method 12 and .bz2 files). Fixtures were made by Python's bz2 module (libbzip2) and zipfile; the
    /// damaged-input cases are made from them here.
    /// </summary>
    public class BZip2DecoderTests
    {
        private static readonly Lazy<JsonElement> Root = new(() =>
        {
            using var s = typeof(BZip2DecoderTests).Assembly.GetManifestResourceStream("Fixtures.bzip2-fixtures.json")!;
            return JsonDocument.Parse(s).RootElement.Clone();
        });

        private static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        private static JsonElement Item(string n) => Root.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == n);
        private static byte[] Bz(string n) => Convert.FromBase64String(Item(n).GetProperty("bz").GetString()!);
        public static IEnumerable<object[]> Names() => Root.Value.GetProperty("items").EnumerateArray().Select(e => new object[] { e.GetProperty("name").GetString()! });

        private static readonly BZip2ReaderOptions NoLimits = new() { Limits = ZipExtractionLimits.None };

        private static byte[] Run(byte[] bz, int readSize = 8192, BZip2ReaderOptions? o = null)
        {
            using var s = new BZip2DecoderStream(new MemoryStream(bz), o ?? NoLimits);
            var ms = new MemoryStream();
            var buf = new byte[readSize];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
            return ms.ToArray();
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void Decodes_what_libbzip2_wrote(string name)
        {
            var it = Item(name);
            var got = Run(Bz(name));
            Assert.Equal(it.GetProperty("size").GetInt32(), got.Length);
            Assert.Equal(it.GetProperty("sha").GetString(), Hex(got));
        }

        [Theory]
        [InlineData("text9", 1)]
        [InlineData("runs", 1)]
        [InlineData("runs", 7)]
        [InlineData("run-over-block", 3)]
        [InlineData("prose-multiblock-l1", 1000)]
        public void Gives_the_same_bytes_whatever_the_read_size(string name, int size)
        {
            Assert.Equal(Item(name).GetProperty("sha").GetString(), Hex(Run(Bz(name), size)));
        }

        [Fact]
        public void The_multi_block_fixture_really_has_several_blocks()
        {
            // level 1 blocks hold at most 100,000 bytes before the transform; the prose fixture is far larger
            Assert.True(Item("prose-multiblock-l1").GetProperty("size").GetInt32() > 300000);
        }

        [Fact]
        public void Concatenated_streams_read_as_one()
        {
            var m = Root.Value.GetProperty("multi");
            var bz = Convert.FromBase64String(m.GetProperty("bz").GetString()!);
            using var s = new BZip2DecoderStream(new MemoryStream(bz), NoLimits);
            var ms = new MemoryStream(); s.CopyTo(ms);
            Assert.Equal(m.GetProperty("sha").GetString(), Hex(ms.ToArray()));
            Assert.Equal(m.GetProperty("streams").GetInt32(), s.StreamCount);
        }

        [Fact]
        public void More_streams_than_MaxStreams_is_a_limit_error()
        {
            var bz = Convert.FromBase64String(Root.Value.GetProperty("multi").GetProperty("bz").GetString()!);
            var ex = Assert.Throws<ZipLimitExceededException>(() => Run(bz, 8192, new BZip2ReaderOptions { Limits = ZipExtractionLimits.None, MaxStreams = 2 }));
            Assert.Equal(ZipLimit.MemberCount, ex.Limit);
        }

        [Fact]
        public void Bytes_after_the_last_stream_are_an_error_unless_allowed()
        {
            var bz = Bz("text9").Concat(new byte[] { 1, 2, 3, 4, 5 }).ToArray();
            Assert.ThrowsAny<ZipFormatException>(() => Run(bz));
            var got = Run(bz, 8192, new BZip2ReaderOptions { Limits = ZipExtractionLimits.None, AllowTrailingData = true });
            Assert.Equal(Item("text9").GetProperty("sha").GetString(), Hex(got));
        }

        [Fact]
        public void A_short_tail_of_one_to_three_bytes_after_the_last_stream_is_treated_like_other_trailing_data()
        {
            var bz = Bz("text9").Concat(new byte[] { (byte)'B', (byte)'Z' }).ToArray();
            Assert.ThrowsAny<ZipFormatException>(() => Run(bz));
            Assert.Equal(Item("text9").GetProperty("sha").GetString(), Hex(Run(bz, 8192, new BZip2ReaderOptions { Limits = ZipExtractionLimits.None, AllowTrailingData = true })));
        }

        [Fact]
        public void Data_that_is_not_bzip2_is_a_format_error()
        {
            Assert.ThrowsAny<ZipFormatException>(() => Run(new byte[] { 1, 2, 3, 4, 5, 6 }));
            Assert.ThrowsAny<ZipFormatException>(() => Run("BZh0".Select(c => (byte)c).ToArray()));
            Assert.ThrowsAny<ZipIntegrityException>(() => Run(Array.Empty<byte>()));
        }

        [Fact]
        public void Every_truncation_of_a_stream_is_an_integrity_error()
        {
            var bz = Bz("text9");
            for (int len = 0; len < bz.Length; len++)
            {
                var cut = bz.AsSpan(0, len).ToArray();
                var ex = Record.Exception(() => Run(cut));
                Assert.True(ex is ZipFormatException, $"length {len}: {ex?.GetType().Name ?? "no exception"}");
            }
        }

        [Fact]
        public void A_wrong_block_CRC_is_an_integrity_error()
        {
            var bz = Bz("text9"); bz[10] ^= 0x01;           // BZh9 + 48-bit block magic, then the 32-bit block CRC
            Assert.ThrowsAny<ZipIntegrityException>(() => Run(bz));
        }

        [Fact]
        public void A_wrong_combined_CRC_is_an_integrity_error()
        {
            var bz = Bz("text9"); bz[bz.Length - 3] ^= 0x10;   // inside the 32-bit combined CRC after the end-of-stream magic
            var ex = Assert.ThrowsAny<ZipIntegrityException>(() => Run(bz));
            Assert.Contains("combined", ex.Message);
        }

        [Fact]
        public void A_randomised_block_is_refused_as_unsupported()
        {
            var bz = Bz("text9"); bz[14] |= 0x80;             // the bit after the block CRC
            Assert.Throws<ZipUnsupportedException>(() => Run(bz));
        }

        [Fact]
        public void The_output_limit_stops_a_decompression_bomb()
        {
            var bz = Bz("zeros-10mb");
            Assert.True(bz.Length < 100);
            var ex = Assert.Throws<ZipLimitExceededException>(() => Run(bz, 8192, new BZip2ReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 1000, MaxTotalBytes = null } }));
            Assert.Equal(ZipLimit.EntryBytes, ex.Limit);
        }

        [Fact]
        public void The_default_limits_stop_a_ratio_bomb()
        {
            var bz = Bz("zeros-10mb");
            Assert.Throws<ZipLimitExceededException>(() => Run(bz, 8192, new BZip2ReaderOptions()));
        }

        [Fact]
        public void ReadAllBytes_and_OpenRead_work_and_LeaveOpen_is_honoured()
        {
            var bz = Bz("text9");
            Assert.Equal(Item("text9").GetProperty("sha").GetString(), Hex(BZip2Reader.ReadAllBytes(bz, NoLimits)));
            var ms = new MemoryStream(bz);
            using (var s = BZip2Reader.OpenRead(ms, new BZip2ReaderOptions { LeaveOpen = true })) { s.CopyTo(Stream.Null); }
            Assert.True(ms.CanRead);
            var ms2 = new MemoryStream(bz);
            using (var s = BZip2Reader.OpenRead(ms2)) { s.CopyTo(Stream.Null); }
            Assert.False(ms2.CanRead);
        }

        [Fact]
        public void Reading_after_dispose_throws_and_the_stream_is_not_seekable()
        {
            var s = new BZip2DecoderStream(new MemoryStream(Bz("text9")), NoLimits);
            Assert.False(s.CanSeek);
            Assert.Throws<NotSupportedException>(() => s.Seek(0, SeekOrigin.Begin));
            s.Dispose();
            Assert.Throws<ObjectDisposedException>(() => s.Read(new byte[1], 0, 1));
        }

        [Fact]
        public void An_invalid_MaxStreams_is_rejected()
            => Assert.Throws<ArgumentOutOfRangeException>(() => new BZip2DecoderStream(new MemoryStream(Bz("text9")), new BZip2ReaderOptions { MaxStreams = 0 }));

        [Fact]
        public async System.Threading.Tasks.Task ReadAsync_matches_Read()
        {
            using var s = new BZip2DecoderStream(new MemoryStream(Bz("text9")), NoLimits);
            var ms = new MemoryStream();
            await s.CopyToAsync(ms);
            Assert.Equal(Item("text9").GetProperty("sha").GetString(), Hex(ms.ToArray()));
        }

        // ---- zip method 12 ----

        private static byte[] ZipBytes() => Convert.FromBase64String(Root.Value.GetProperty("zip").GetProperty("data").GetString()!);
        public static IEnumerable<object[]> ZipEntries() => Root.Value.GetProperty("zip").GetProperty("entries").EnumerateArray().Select(e => new object[] { e.GetProperty("name").GetString()! });

        [Theory]
        [MemberData(nameof(ZipEntries))]
        public void A_zip_method_12_entry_lists_as_supported_and_reads_correctly(string name)
        {
            var exp = Root.Value.GetProperty("zip").GetProperty("entries").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);
            using var z = ZipReader.Open(new MemoryStream(ZipBytes()));
            var e = z.Entries.First(x => x.Name == name);
            Assert.Equal(12, e.RawMethod);
            Assert.True(e.IsSupported);
            using var s = z.OpenRead(e);
            var ms = new MemoryStream(); s.CopyTo(ms);
            Assert.Equal(exp.GetProperty("size").GetInt64(), ms.Length);
            Assert.Equal(exp.GetProperty("sha").GetString(), Hex(ms.ToArray()));
        }

        [Fact]
        public void A_method_12_entry_with_damaged_data_fails_with_a_zip_error()
        {
            var raw = ZipBytes();
            using var z0 = ZipReader.Open(new MemoryStream(raw));
            var e0 = z0.Entries.First(x => x.Name == "a.txt");
            // flip a byte in the compressed data (just past the 30-byte local header and the name)
            int at = raw.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes("a.txt")) + 5 + 20;   // first local header: name, then data
            raw[at] ^= 0x55;
            using var z = ZipReader.Open(new MemoryStream(raw));
            var e = z.Entries.First(x => x.Name == "a.txt");
            var ex = Record.Exception(() => { using var s = z.OpenRead(e); s.CopyTo(Stream.Null); });
            Assert.True(ex is ZipFormatException, ex?.GetType().Name ?? "no exception");
        }

        [Fact]
        public void A_method_12_entry_cannot_expand_past_its_declared_size()
        {
            var bz = Bz("zeros-10mb");
            var zip = RawZip.Build(new[]
            {
                new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("b.bin"), Data = bz, Method = 12, Crc = 0, USize = 100 },
            });
            using var z = ZipReader.Open(new MemoryStream(zip));
            var ex = Record.Exception(() => { using var s = z.OpenRead(z.Entries[0]); s.CopyTo(Stream.Null); });
            Assert.True(ex is ZipFormatException, ex?.GetType().Name ?? "no exception");
        }
    }
}
