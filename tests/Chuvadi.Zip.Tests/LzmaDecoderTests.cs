using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.Internal;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// 1.1.0, tier Z4: the public LZMA decoder and zip method 14. The fixtures were made by liblzma (Python's lzma and
    /// zipfile modules) with several lc/lp/pb settings; each carries the length and SHA-256 of its payload.
    /// </summary>
    public class LzmaDecoderTests
    {
        public sealed record Fixture(string Name, byte[] Props, byte[] Stream, int Length, string Sha256);

        private static readonly Lazy<(List<Fixture> Items, Fixture Bomb)> Loaded = new(() =>
        {
            using var s = typeof(LzmaDecoderTests).Assembly.GetManifestResourceStream("Fixtures.lzma-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            Fixture Make(JsonElement e) => new(e.GetProperty("name").GetString()!, Convert.FromHexString(e.GetProperty("props").GetString()!),
                Convert.FromBase64String(e.GetProperty("stream").GetString()!), e.GetProperty("length").GetInt32(), e.GetProperty("sha").GetString()!);
            var items = doc.RootElement.GetProperty("items").EnumerateArray().Select(Make).ToList();
            return (items, Make(doc.RootElement.GetProperty("bomb")));
        });

        public static IEnumerable<object[]> Names() => Loaded.Value.Items.Select(f => new object[] { f.Name });
        private static Fixture Get(string name) => Loaded.Value.Items.First(f => f.Name == name);
        private static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        private static byte[] DecodeAll(Fixture f, long size, LzmaDecoderOptions? o = null, int chunk = 8192, byte[]? stream = null)
        {
            using var d = new LzmaDecoderStream(new MemoryStream(stream ?? f.Stream), f.Props, size, o);
            var ms = new MemoryStream();
            var buf = new byte[chunk];
            int n;
            while ((n = d.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
            return ms.ToArray();
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void Every_fixture_decodes_with_its_known_size(string name)
        {
            var f = Get(name);
            var data = DecodeAll(f, f.Length);
            Assert.Equal(f.Length, data.Length);
            Assert.Equal(f.Sha256, Hex(data));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void Every_fixture_decodes_by_its_end_marker_when_the_size_is_unknown(string name)
        {
            var f = Get(name);
            var data = DecodeAll(f, -1);
            Assert.Equal(f.Length, data.Length);
            Assert.Equal(f.Sha256, Hex(data));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(273)]
        [InlineData(100_000)]
        public void The_result_does_not_depend_on_the_size_of_the_reads(int chunk)
        {
            foreach (var name in new[] { "default/mixed", "lc0lp2pb0/mixed", "lc4lp0pb4/text", "lc1lp3pb1/random" })
            {
                var f = Get(name);
                Assert.Equal(f.Sha256, Hex(DecodeAll(f, f.Length, chunk: chunk)));
            }
        }

        [Fact]
        public void A_stream_cut_short_is_an_integrity_error_never_a_silent_short_result()
        {
            foreach (var name in new[] { "default/mixed", "default/text", "lc0lp2pb0/mixed" })
            {
                var f = Get(name);
                for (int cut = 0; cut < f.Stream.Length - 8; cut += Math.Max(1, f.Stream.Length / 40))
                {
                    var part = f.Stream.AsSpan(0, cut).ToArray();
                    Assert.Throws<ZipIntegrityException>(() => DecodeAll(f, f.Length, stream: part));
                    Assert.Throws<ZipIntegrityException>(() => DecodeAll(f, -1, stream: part));
                }
            }
        }

        [Fact]
        public void Damaged_data_only_ever_gives_the_documented_exceptions_and_never_more_than_the_declared_size()
        {
            var f = Get("default/mixed");
            var rnd = new Random(2026);
            int refused = 0;
            for (int i = 0; i < 3000; i++)
            {
                var copy = (byte[])f.Stream.Clone();
                int hits = 1 + rnd.Next(3);
                for (int h = 0; h < hits; h++) copy[rnd.Next(copy.Length)] ^= (byte)(1 << rnd.Next(8));
                try
                {
                    var o = DecodeAll(f, f.Length, stream: copy);
                    Assert.Equal(f.Length, o.Length);       // no checksum in raw LZMA: wrong data of the right size is possible
                }
                catch (ZipFormatException) { refused++; }
            }
            Assert.True(refused > 100, "expected most mutations to be refused, got " + refused);
        }

        [Fact]
        public void A_huge_dictionary_in_the_header_costs_nothing_when_the_output_size_is_known_and_small()
        {
            var f = Get("default/text");
            var props = (byte[])f.Props.Clone();
            BitConverter.GetBytes(0xF0000000u).CopyTo(props, 1);
            using var d = new LzmaDecoderStream(new MemoryStream(f.Stream), props, f.Length);
            var ms = new MemoryStream();
            d.CopyTo(ms);
            Assert.Equal(f.Sha256, Hex(ms.ToArray()));
        }

        [Fact]
        public void The_dictionary_cap_applies_to_the_window_that_would_be_allocated()
        {
            var bomb = Loaded.Value.Bomb;
            var ex = Assert.Throws<ZipLimitExceededException>(() =>
                new LzmaDecoderStream(new MemoryStream(bomb.Stream), bomb.Props, bomb.Length, new LzmaDecoderOptions { MaxDictionaryBytes = 1 << 20 }));
            Assert.Equal(ZipLimit.DictionaryBytes, ex.Limit);

            var f = Get("default/text");
            Assert.Throws<ZipLimitExceededException>(() =>
                new LzmaDecoderStream(new MemoryStream(f.Stream), f.Props, -1, new LzmaDecoderOptions { MaxDictionaryBytes = 512 * 1024 }));

            using var ok = new LzmaDecoderStream(new MemoryStream(f.Stream), f.Props, f.Length, new LzmaDecoderOptions { MaxDictionaryBytes = 512 * 1024 });
        }

        [Fact]
        public void MaxOutputBytes_stops_a_stream_of_unknown_size_long_before_it_produces_everything()
        {
            var bomb = Loaded.Value.Bomb;
            Assert.True(bomb.Stream.Length < 20_000);
            using var d = new LzmaDecoderStream(new MemoryStream(bomb.Stream), bomb.Props, -1, new LzmaDecoderOptions { MaxOutputBytes = 1 << 20 });
            var buf = new byte[65536];
            long total = 0;
            var sw = Stopwatch.StartNew();
            var ex = Assert.Throws<ZipLimitExceededException>(() => { int n; while ((n = d.Read(buf, 0, buf.Length)) > 0) total += n; });
            Assert.Equal(ZipLimit.EntryBytes, ex.Limit);
            Assert.True(total <= (1 << 20), "produced " + total);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
        }

        [Fact]
        public void The_64_MiB_bomb_decodes_correctly_with_a_known_size()
        {
            var bomb = Loaded.Value.Bomb;
            using var d = new LzmaDecoderStream(new MemoryStream(bomb.Stream), bomb.Props, bomb.Length);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[1 << 16];
            long total = 0;
            int n;
            while ((n = d.Read(buf, 0, buf.Length)) > 0) { sha.AppendData(buf, 0, n); total += n; }
            Assert.Equal(bomb.Length, total);
            Assert.Equal(bomb.Sha256, Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant());
        }

        [Fact]
        public void A_declared_size_larger_than_the_data_is_an_integrity_error()
        {
            var f = Get("default/text");
            Assert.Throws<ZipIntegrityException>(() => DecodeAll(f, f.Length + 10));
        }

        [Fact]
        public void A_declared_size_smaller_than_the_data_stops_at_that_size()
        {
            var f = Get("default/random");
            Assert.Equal(1000, DecodeAll(f, 1000).Length);
        }

        [Fact]
        public void Bad_properties_and_arguments_are_refused()
        {
            var f = Get("default/text");
            var bad = (byte[])f.Props.Clone();
            bad[0] = 225;
            Assert.Throws<ZipFormatException>(() => new LzmaDecoderStream(new MemoryStream(f.Stream), bad, 10));
            Assert.Throws<ArgumentException>(() => new LzmaDecoderStream(new MemoryStream(f.Stream), new byte[4], 10));
            Assert.Throws<ArgumentNullException>(() => new LzmaDecoderStream(null!, f.Props, 10));

            var firstNonZero = (byte[])f.Stream.Clone();
            firstNonZero[0] = 1;
            Assert.Throws<ZipFormatException>(() => DecodeAll(f, f.Length, stream: firstNonZero));
        }

        [Fact]
        public void Disposing_closes_the_input_unless_LeaveOpen_is_set()
        {
            var f = Get("default/text");
            var a = new MemoryStream(f.Stream);
            new LzmaDecoderStream(a, f.Props, f.Length).Dispose();
            Assert.False(a.CanRead);
            var b = new MemoryStream(f.Stream);
            new LzmaDecoderStream(b, f.Props, f.Length, new LzmaDecoderOptions { LeaveOpen = true }).Dispose();
            Assert.True(b.CanRead);
        }

        // ---- zip method 14 ---------------------------------------------------------------------------------------

        private static readonly Lazy<(byte[] Zip, Dictionary<string, (int Length, string Sha)> Files)> PyZip = new(() =>
        {
            using var s = typeof(LzmaDecoderTests).Assembly.GetManifestResourceStream("Fixtures.lzma-zip.json")!;
            using var doc = JsonDocument.Parse(s);
            var files = doc.RootElement.GetProperty("files").EnumerateObject()
                .ToDictionary(p => p.Name, p => (p.Value.GetProperty("length").GetInt32(), p.Value.GetProperty("sha").GetString()!));
            return (Convert.FromBase64String(doc.RootElement.GetProperty("zip").GetString()!), files);
        });

        [Fact]
        public void Entries_stored_with_method_14_are_listed_as_supported_and_read_correctly()
        {
            var (zip, files) = PyZip.Value;
            using var r = ZipReader.Open(zip);
            Assert.Equal(files.Count, r.Entries.Count);
            foreach (var e in r.Entries)
            {
                Assert.True(e.IsSupported);
                Assert.Equal(14, e.RawMethod);
                var data = r.ReadAllBytes(e);
                Assert.Equal(files[e.Name].Length, data.Length);
                Assert.Equal(files[e.Name].Sha, Hex(data));
            }
        }

        [Fact]
        public void Method_14_entries_extract_to_disk()
        {
            var (zip, files) = PyZip.Value;
            var dir = Path.Combine(Path.GetTempPath(), "chuvadi-zip-lzma-" + Guid.NewGuid().ToString("N"));
            try
            {
                var res = zip.ExtractTo(dir);
                Assert.Equal(files.Count, res.FilesExtracted);
                foreach (var kv in files)
                    Assert.Equal(kv.Value.Sha, Hex(File.ReadAllBytes(Path.Combine(dir, kv.Key.Replace('/', Path.DirectorySeparatorChar)))));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Fact]
        public void A_damaged_method_14_entry_is_refused_not_returned_as_good_data()
        {
            var (zip, _) = PyZip.Value;
            long dataStart, compressed;
            using (var probe = ZipReader.Open(zip))
            {
                var e = probe.Entries.First(x => x.Name == "mixed.bin");
                dataStart = e.HeaderOffset + 30 + e.RawName.Length + BitConverter.ToUInt16(zip, (int)e.HeaderOffset + 28);
                compressed = e.CompressedSize;
            }
            int refused = 0, tried = 0;
            for (long pos = dataStart + 20; pos < dataStart + compressed - 10; pos += 211)
            {
                var copy = (byte[])zip.Clone();
                copy[pos] ^= 0x10;
                tried++;
                try
                {
                    using var r = ZipReader.Open(copy);
                    r.ReadAllBytes(r.Entries.First(x => x.Name == "mixed.bin"));
                    Assert.Fail("a damaged entry returned data (CRC-32 must catch it)");
                }
                catch (ZipFormatException) { refused++; }
            }
            Assert.True(tried > 5);
            Assert.Equal(tried, refused);
        }

        [Fact]
        public void The_default_limits_refuse_an_LZMA_bomb_and_a_dictionary_cap_is_enforced()
        {
            var bomb = Loaded.Value.Bomb;
            var payload = new byte[4 + 5 + bomb.Stream.Length];             // 4-byte header, 5 property bytes, the stream
            payload[2] = 5;
            bomb.Props.CopyTo(payload, 4);
            bomb.Stream.CopyTo(payload, 9);
            uint crc = 0;
            var zeros = new byte[1 << 20];
            for (int i = 0; i < 64; i++) crc = Crc32.Update(crc, zeros);
            var entry = new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("bomb.bin"), Data = payload, Method = 14, Crc = crc, USize = bomb.Length };
            var zip = RawZip.Build(new[] { entry });
            Assert.True(zip.Length < 20_000);

            using (var dflt = ZipReader.Open(zip))
            {
                var ex = Assert.Throws<ZipLimitExceededException>(() => dflt.ReadAllBytes(dflt.Entries[0]));
                Assert.Equal(ZipLimit.CompressionRatio, ex.Limit);
            }

            using (var r = ZipReader.Open(zip, new ZipReaderOptions { Limits = new ZipExtractionLimits { MaxDictionaryBytes = 1 << 20 } }))
            {
                var ex2 = Assert.Throws<ZipLimitExceededException>(() => r.OpenRead(r.Entries[0]));
                Assert.Equal(ZipLimit.DictionaryBytes, ex2.Limit);
            }

            using var all = ZipReader.Open(zip, new ZipReaderOptions { Limits = ZipExtractionLimits.None });
            using var s = all.OpenRead(all.Entries[0]);
            long total = 0; var buf = new byte[1 << 16]; int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) total += n;
            Assert.Equal(bomb.Length, total);
        }

        [Fact]
        public void A_method_14_entry_with_a_property_size_other_than_5_is_unsupported_not_a_crash()
        {
            var payload = new byte[4 + 6 + 20];
            payload[2] = 6;
            var entry = new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("x.bin"), Data = payload, Method = 14, Crc = 0, USize = 10 };
            var zip = RawZip.Build(new[] { entry });
            using var r = ZipReader.Open(zip);
            Assert.Throws<ZipUnsupportedException>(() => r.ReadAllBytes(r.Entries[0]));
        }
    }
}
