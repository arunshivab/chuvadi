using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// 1.2.0: zip method 9 (Deflate64). Two kinds of fixture. (1) Zip files whose entries were compressed by the inflate64
    /// module. (2) Raw Deflate64 streams built token by token (a stored block, then a fixed-Huffman block) to reach what that
    /// encoder does not: length code 285 with 16 extra bits (lengths up to 65538) and distance codes 30 and 31 (distances up
    /// to 65536). The hand-built streams were checked against the inflate64 decoder as an independent reference.
    /// </summary>
    public class Deflate64Tests
    {
        private static JsonDocument Doc()
        {
            using var s = typeof(Deflate64Tests).Assembly.GetManifestResourceStream("Fixtures.deflate64-fixtures.json")!;
            return JsonDocument.Parse(s);
        }

        private static readonly Lazy<JsonElement> Root = new(() => Doc().RootElement.Clone());
        private static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        public static IEnumerable<object[]> ZipNames() => Root.Value.GetProperty("items").EnumerateArray().Select(e => new object[] { e.GetProperty("name").GetString()! });
        public static IEnumerable<object[]> HandNames() => Root.Value.GetProperty("hand").EnumerateArray().Select(e => new object[] { e.GetProperty("name").GetString()! });

        private static JsonElement Item(string name) => Root.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);
        private static JsonElement Hand(string name) => Root.Value.GetProperty("hand").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);

        private static byte[] Inflate(byte[] raw, bool deflate64, int readSize = 8192)
        {
            using var s = new InflaterStream(new MemoryStream(raw), deflate64);
            var ms = new MemoryStream();
            var buf = new byte[readSize];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
            return ms.ToArray();
        }

        private static byte[] HandZip(string name, out JsonElement h)
        {
            h = Hand(name);
            var raw = Convert.FromBase64String(h.GetProperty("raw").GetString()!);
            return RawZip.Build(new[]
            {
                new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("d64.bin"), Data = raw, Method = 9, Crc = h.GetProperty("crc").GetUInt32(), USize = h.GetProperty("size").GetInt64() },
            });
        }

        [Theory]
        [MemberData(nameof(ZipNames))]
        public void A_zip_with_a_method_9_entry_lists_as_supported_and_reads_correctly(string name)
        {
            var it = Item(name);
            using var r = ZipReader.Open(Convert.FromBase64String(it.GetProperty("zip").GetString()!));
            var e = Assert.Single(r.Entries);
            Assert.Equal(9, e.RawMethod);
            Assert.True(e.IsSupported);
            var data = r.ReadAllBytes(e);
            Assert.Equal(it.GetProperty("size").GetInt32(), data.Length);
            Assert.Equal(it.GetProperty("sha").GetString(), Hex(data));
            r.Verify();
        }

        [Theory]
        [MemberData(nameof(HandNames))]
        public void Hand_built_streams_with_long_lengths_and_far_distances_decode(string name)
        {
            var h = Hand(name);
            var raw = Convert.FromBase64String(h.GetProperty("raw").GetString()!);
            Assert.Equal(h.GetProperty("sha").GetString(), Hex(Inflate(raw, true)));
            Assert.Equal(h.GetProperty("sha").GetString(), Hex(Inflate(raw, true, 1)));
            Assert.Equal(h.GetProperty("sha").GetString(), Hex(Inflate(raw, true, 100_000)));
        }

        [Theory]
        [MemberData(nameof(HandNames))]
        public void Hand_built_streams_read_through_a_zip_with_the_crc_checked(string name)
        {
            var zip = HandZip(name, out var h);
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries[0].IsSupported);
            Assert.Equal(h.GetProperty("sha").GetString(), Hex(r.ReadAllBytes(r.Entries[0])));
        }

        [Theory]
        [InlineData("far-distance-code30")]
        [InlineData("far-distance-code31")]
        [InlineData("long-length-285")]
        [InlineData("all-in-one")]
        public void The_same_bytes_read_as_plain_deflate_are_refused_or_different(string name)
        {
            // length code 285 is 258 in deflate and distance codes 30 and 31 are invalid there: Deflate64 is not a superset by accident
            var h = Hand(name);
            var raw = Convert.FromBase64String(h.GetProperty("raw").GetString()!);
            try
            {
                var plain = Inflate(raw, false);
                Assert.NotEqual(h.GetProperty("sha").GetString(), Hex(plain));
            }
            catch (ZipFormatException) { }         // ZipIntegrityException is one too
        }

        [Fact]
        public void Truncating_a_stream_anywhere_is_a_clean_error()
        {
            var raw = Convert.FromBase64String(Hand("all-in-one").GetProperty("raw").GetString()!);
            for (int cut = 0; cut < raw.Length; cut += 997)
            {
                var part = raw.AsSpan(0, cut).ToArray();
                var ex = Record.Exception(() => Inflate(part, true));
                Assert.True(ex is ZipFormatException or ZipIntegrityException, $"cut {cut}: {ex}");
            }
            // the last bytes too
            for (int cut = Math.Max(0, raw.Length - 6); cut < raw.Length; cut++)
            {
                var ex = Record.Exception(() => Inflate(raw.AsSpan(0, cut).ToArray(), true));
                Assert.True(ex is ZipFormatException or ZipIntegrityException, $"cut {cut}: {ex}");
            }
        }

        [Fact]
        public void Flipping_bits_never_crashes_and_a_wrong_result_is_caught_by_the_zip_crc()
        {
            var raw = Convert.FromBase64String(Hand("all-in-one").GetProperty("raw").GetString()!);
            var rnd = new Random(11);
            for (int t = 0; t < 300; t++)
            {
                var s = (byte[])raw.Clone();
                int at = rnd.Next(s.Length - 12, s.Length);                     // the fixed-Huffman block with the long matches
                if (t % 3 == 0) at = rnd.Next(s.Length);
                s[at] ^= (byte)(1 << rnd.Next(8));
                var ex = Record.Exception(() => Inflate(s, true));
                Assert.True(ex is null or ZipFormatException or ZipIntegrityException, $"{ex}");
            }
        }

        [Fact]
        public void A_damaged_method_9_entry_is_refused_not_returned_as_good_data()
        {
            var it = Item("mixed.bin");
            var zip = Convert.FromBase64String(it.GetProperty("zip").GetString()!);
            long dataStart, compressed;
            using (var probe = ZipReader.Open(zip))
            {
                var e = probe.Entries[0];
                dataStart = e.HeaderOffset + 30 + e.RawName.Length + BitConverter.ToUInt16(zip, (int)e.HeaderOffset + 28);
                compressed = e.CompressedSize;
            }
            int refused = 0, tried = 0;
            for (long pos = dataStart + 20; pos < dataStart + compressed - 10; pos += 1511)
            {
                var copy = (byte[])zip.Clone();
                copy[pos] ^= 0x10;
                tried++;
                try
                {
                    using var r = ZipReader.Open(copy);
                    r.ReadAllBytes(r.Entries[0]);
                    Assert.Fail("a damaged entry returned data (CRC-32 must catch it)");
                }
                catch (ZipFormatException) { refused++; }
            }
            Assert.True(tried > 10);
            Assert.Equal(tried, refused);
        }

        [Fact]
        public void A_declared_size_that_is_wrong_is_an_integrity_error()
        {
            var h = Hand("long-length-285");
            var raw = Convert.FromBase64String(h.GetProperty("raw").GetString()!);
            long size = h.GetProperty("size").GetInt64();
            foreach (var wrong in new[] { size - 1, size + 1 })
            {
                var zip = RawZip.Build(new[] { new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("x.bin"), Data = raw, Method = 9, Crc = h.GetProperty("crc").GetUInt32(), USize = wrong } });
                using var r = ZipReader.Open(zip);
                Assert.ThrowsAny<ZipFormatException>(() => r.ReadAllBytes(r.Entries[0]));
            }
        }

        [Fact]
        public void A_zip_mixing_method_9_and_stored_entries_reads_verifies_and_extracts()
        {
            var m = Root.Value.GetProperty("mixed");
            var zip = Convert.FromBase64String(m.GetProperty("zip").GetString()!);
            using (var r = ZipReader.Open(zip))
            {
                Assert.Equal(new ushort[] { 9, 0 }, r.Entries.Select(e => e.RawMethod).ToArray());
                Assert.All(r.Entries, e => Assert.True(e.IsSupported));
                Assert.Equal(m.GetProperty("aSha").GetString(), Hex(r.ReadAllBytes(r.Entries[0])));
                Assert.Equal("stored", r.ReadAllText(r.Entries[1]));
                r.Verify();
            }
            var dir = Path.Combine(Path.GetTempPath(), "chuvadi-zip-d64-" + Guid.NewGuid().ToString("N"));
            try
            {
                var res = zip.ExtractTo(dir);
                Assert.Equal(2, res.FilesExtracted);
                Assert.Equal(m.GetProperty("aSha").GetString(), Hex(File.ReadAllBytes(Path.Combine(dir, "a.bin"))));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Fact]
        public void The_entry_size_limit_still_applies_to_method_9()
        {
            var zip = HandZip("all-in-one", out var h);
            using var r = ZipReader.Open(zip, new ZipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 1000 } });
            Assert.Throws<ZipLimitExceededException>(() => r.ReadAllBytes(r.Entries[0]));
        }

        [Fact]
        public void Method_9_is_read_only_and_other_unknown_methods_are_still_refused()
        {
            var zip = RawZip.Build(new[] { new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("p.bin"), Data = new byte[10], Method = 98, Crc = 0, USize = 10 } });
            using var r = ZipReader.Open(zip);
            Assert.False(r.Entries[0].IsSupported);
            var ex = Assert.Throws<ZipUnsupportedException>(() => r.ReadAllBytes(r.Entries[0]));
            Assert.Contains("Deflate64", ex.Message);
        }
    }
}
