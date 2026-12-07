using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>1.1.0, tier Z2: the managed inflater and the gzip reader. Fixtures were made by zlib and Python's gzip module.</summary>
    public class GzipReaderTests
    {
        public sealed record Fixture(string Id, byte[] Gz, string Sha, int Length, string? Name, string? Comment, byte[]? Extra, int? Members, long? MTime, int[]? Lens);

        private static readonly Lazy<List<Fixture>> Loaded = new(() =>
        {
            using var s = typeof(GzipReaderTests).Assembly.GetManifestResourceStream("Fixtures.gzip-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            return doc.RootElement.EnumerateArray().Select(e => new Fixture(
                e.GetProperty("id").GetString()!, Convert.FromBase64String(e.GetProperty("gz").GetString()!), e.GetProperty("plain_sha").GetString()!,
                e.GetProperty("len").GetInt32(),
                e.TryGetProperty("name", out var n) ? n.GetString() : null,
                e.TryGetProperty("comment", out var c) ? c.GetString() : null,
                e.TryGetProperty("extra", out var x) ? Convert.FromBase64String(x.GetString()!) : null,
                e.TryGetProperty("members", out var m) ? m.GetInt32() : null,
                e.TryGetProperty("mtime", out var t) ? t.GetInt64() : null,
                e.TryGetProperty("lens", out var ln) ? ln.EnumerateArray().Select(v => v.GetInt32()).ToArray() : null)).ToList();
        });

        public static IEnumerable<object[]> Ids() => Loaded.Value.Select(f => new object[] { f.Id });
        private static Fixture Get(string id) => Loaded.Value.First(f => f.Id == id);
        private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        private static readonly GzipReaderOptions Open = new() { Limits = ZipExtractionLimits.None };

        private static byte[] ReadAll(Stream s, int chunk)
        {
            var ms = new MemoryStream();
            var buf = new byte[chunk];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
            return ms.ToArray();
        }

        /// <summary>A stream that returns one byte per Read and cannot seek: the worst case for read-ahead bookkeeping.</summary>
        private sealed class OneByteStream : Stream
        {
            private readonly byte[] _d; private int _p;
            public OneByteStream(byte[] d) { _d = d; }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] b, int o, int c) { if (_p >= _d.Length || c == 0) return 0; b[o] = _d[_p++]; return 1; }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }

        [Theory]
        [MemberData(nameof(Ids))]
        public void Every_fixture_decodes_to_the_original_at_any_read_size(string id)
        {
            var f = Get(id);
            foreach (int chunk in new[] { 1, 7, 4096, 65536 })
            {
                using var s = GzipReader.OpenRead(new MemoryStream(f.Gz), Open);
                var data = ReadAll(s, chunk);
                Assert.Equal(f.Length, data.Length);
                Assert.Equal(f.Sha, Sha(data));
                if (f.Members is int m) Assert.Equal(m, s.MemberCount);
            }
        }

        [Theory]
        [InlineData("text/L6"), InlineData("mixed/L1"), InlineData("random/L9"), InlineData("multi/3"), InlineData("run/L6")]
        public void Input_that_arrives_one_byte_at_a_time_decodes_the_same(string id)
        {
            var f = Get(id);
            using var s = GzipReader.OpenRead(new OneByteStream(f.Gz), Open);
            Assert.Equal(f.Sha, Sha(ReadAll(s, 1000)));
        }

        [Fact]
        public void Header_fields_are_read()
        {
            var f = Get("hdr/all");
            using var s = GzipReader.OpenRead(new MemoryStream(f.Gz), Open);
            ReadAll(s, 100);
            Assert.Equal("file.txt", s.Name);
            Assert.Equal("a comment", s.Comment);
            Assert.Equal(f.Extra, s.ExtraField);
            Assert.Equal(3, s.OperatingSystem);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), s.LastModified);

            var l = Get("hdr/latin1name");
            using var s2 = GzipReader.OpenRead(new MemoryStream(l.Gz), Open);
            ReadAll(s2, 100);
            Assert.Equal("café.txt", s2.Name);

            var p = Get("pygzip/L9");
            using var s3 = GzipReader.OpenRead(new MemoryStream(p.Gz), Open);
            ReadAll(s3, 100);
            Assert.Equal("data.txt", s3.Name);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1234567890), s3.LastModified);
        }

        [Fact]
        public void Agrees_with_the_BCL_on_random_data_at_every_compression_level()
        {
            var rnd = new Random(42);
            for (int iter = 0; iter < 120; iter++)
            {
                int len = rnd.Next(0, 3) == 0 ? rnd.Next(0, 200) : rnd.Next(0, 300000);
                var data = new byte[len];
                int alphabet = rnd.Next(1, 256), mode = rnd.Next(4);
                for (int i = 0; i < len; i++)
                {
                    if (mode == 0) data[i] = (byte)rnd.Next(alphabet);
                    else if (mode == 1) data[i] = i > 40 && rnd.Next(10) != 0 ? data[i - rnd.Next(1, 40)] : (byte)rnd.Next(alphabet);
                    else if (mode == 2) data[i] = (byte)(i / (1 + rnd.Next(1, 5)));
                    else data[i] = (byte)(rnd.Next(100) == 0 ? rnd.Next(256) : 7);
                }
                foreach (var level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize })
                {
                    var ms = new MemoryStream();
                    using (var g = new GZipStream(ms, level, true)) g.Write(data, 0, data.Length);
                    var back = GzipReader.ReadAllBytes(ms.ToArray(), Open);
                    Assert.True(data.AsSpan().SequenceEqual(back), $"iter {iter} len {len} mode {mode} level {level}");
                }
            }
        }

        // ---- truncation and checksums ------------------------------------------------------------------------------------

        [Fact]
        public void Truncation_at_every_offset_is_an_error_not_a_short_result()
        {
            var f = Get("multi/3");
            var small = Get("small/L6");
            foreach (var (gz, lens) in new[] { (small.Gz, new[] { small.Gz.Length }), (f.Gz, f.Lens!) })
            {
                // offsets where the data is a whole number of members: a valid shorter stream
                var boundaries = new HashSet<int>();
                int pos = 0;
                foreach (int len in lens) { pos += len; boundaries.Add(pos); }
                for (int cut = 0; cut < gz.Length; cut++)
                {
                    var part = gz.AsSpan(0, cut).ToArray();
                    if (boundaries.Contains(cut)) { GzipReader.ReadAllBytes(part, Open); continue; }
                    var ex = Assert.ThrowsAny<ZipFormatException>(() => GzipReader.ReadAllBytes(part, Open));
                    if (cut >= 2) Assert.IsType<ZipIntegrityException>(ex);
                }
            }
        }

        [Theory]
        [InlineData(8)] [InlineData(7)] [InlineData(1)] [InlineData(0)]
        public void A_damaged_trailer_is_detected(int fromEnd)
        {
            var gz = (byte[])Get("text/L6").Gz.Clone();
            gz[gz.Length - 1 - fromEnd] ^= 0x01;       // 8..5 flip the CRC-32, 4..1 flip the size... index counted from the end
            if (fromEnd == 8) return;                  // outside the trailer: covered elsewhere
            Assert.Throws<ZipIntegrityException>(() => GzipReader.ReadAllBytes(gz, Open));
        }

        [Fact]
        public void A_flipped_data_bit_is_detected_by_the_checksum_or_the_structure()
        {
            var gz = Get("text/L6").Gz;
            for (int i = 12; i < gz.Length - 8; i += 997)
            {
                var d = (byte[])gz.Clone();
                d[i] ^= 0x10;
                try { GzipReader.ReadAllBytes(d, Open); Assert.Fail("accepted damaged data at " + i); }
                catch (ZipFormatException) { }
            }
        }

        // ---- members, padding and trailing bytes -----------------------------------------------------------------------

        [Fact]
        public void Zero_padding_after_the_last_member_is_accepted_but_other_trailing_bytes_are_not()
        {
            var gz = Get("small/L6").Gz;
            var plain = GzipReader.ReadAllBytes(gz, Open);
            Assert.Equal(plain, GzipReader.ReadAllBytes(gz.Concat(new byte[1000]).ToArray(), Open));
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(gz.Concat(new byte[] { 0, 0, 0, 1 }).ToArray(), Open));
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(gz.Concat(new byte[] { 0x41 }).ToArray(), Open));
            Assert.Throws<ZipIntegrityException>(() => GzipReader.ReadAllBytes(gz.Concat(new byte[] { 0x1F }).ToArray(), Open));
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(gz.Concat(new byte[] { 0x1F, 0x00 }).ToArray(), Open));
            var tooMuch = new GzipReaderOptions { Limits = ZipExtractionLimits.None, MaxPaddingBytes = 100 };
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(gz.Concat(new byte[101]).ToArray(), tooMuch));
            Assert.Equal(plain, GzipReader.ReadAllBytes(gz.Concat(new byte[100]).ToArray(), tooMuch));
        }

        [Fact]
        public void Trailing_data_is_ignored_only_when_the_caller_opts_in()
        {
            var gz = Get("small/L6").Gz;
            var plain = GzipReader.ReadAllBytes(gz, Open);
            var opt = new GzipReaderOptions { Limits = ZipExtractionLimits.None, AllowTrailingData = true };
            Assert.Equal(plain, GzipReader.ReadAllBytes(gz.Concat(Encoding.ASCII.GetBytes("trailing text")).ToArray(), opt));
            Assert.Equal(plain, GzipReader.ReadAllBytes(gz.Concat(new byte[] { 0x1F, 0x00, 5 }).ToArray(), opt));
        }

        [Fact]
        public void The_member_count_is_limited()
        {
            var gz = Get("multi/3").Gz;
            var ex = Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(gz, new GzipReaderOptions { Limits = ZipExtractionLimits.None, MaxMembers = 2 }));
            Assert.Equal(ZipLimit.MemberCount, ex.Limit);
            Assert.Equal(Get("multi/3").Sha, Sha(GzipReader.ReadAllBytes(gz, new GzipReaderOptions { Limits = ZipExtractionLimits.None, MaxMembers = 3 })));
            // a thousand tiny members: still fine; the 1,001st is refused under the default
            var one = Get("empty/L6").Gz;
            var many = Enumerable.Repeat(one, 1001).SelectMany(x => x).ToArray();
            Assert.Equal(ZipLimit.MemberCount, Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(many)).Limit);
            Assert.Empty(GzipReader.ReadAllBytes(Enumerable.Repeat(one, 1000).SelectMany(x => x).ToArray()));
        }

        // ---- limits ------------------------------------------------------------------------------------------------------

        private static byte[] ZerosGz(long size)
        {
            var ms = new MemoryStream();
            using (var g = new GZipStream(ms, CompressionLevel.SmallestSize, true))
            {
                var z = new byte[1 << 20];
                for (long done = 0; done < size; done += z.Length) g.Write(z, 0, (int)Math.Min(z.Length, size - done));
            }
            return ms.ToArray();
        }

        [Fact]
        public void A_zero_bomb_is_stopped_by_the_default_limits_before_it_produces_much()
        {
            var bomb = ZerosGz(256L << 20);                     // 256 MiB of zeros in about 250 KB
            Assert.True(bomb.Length < 400_000);
            using var s = GzipReader.OpenRead(new MemoryStream(bomb));
            var ex = Assert.Throws<ZipLimitExceededException>(() => ReadAll(s, 65536));
            Assert.Equal(ZipLimit.CompressionRatio, ex.Limit);
            Assert.True(s.BytesProduced < 8 << 20, "stopped early: " + s.BytesProduced);
        }

        [Fact]
        public void Size_limits_apply_with_the_ratio_limit_off()
        {
            var bomb = ZerosGz(64L << 20);
            var e = Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(bomb, new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 1 << 20 } }));
            Assert.Equal(ZipLimit.EntryBytes, e.Limit);
            var t = Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(bomb, new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxTotalBytes = 1 << 20 } }));
            Assert.Equal(ZipLimit.TotalBytes, t.Limit);
            var tr = Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(bomb, new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxTotalCompressionRatio = 50 } }));
            Assert.Equal(ZipLimit.TotalCompressionRatio, tr.Limit);
            Assert.Equal(64 << 20, GzipReader.ReadAllBytes(bomb, Open).Length);
        }

        [Fact]
        public void An_honest_file_is_not_refused_by_the_defaults()
        {
            var f = Get("text/L9");
            Assert.Equal(f.Sha, Sha(GzipReader.ReadAllBytes(f.Gz)));
        }

        [Fact]
        public void Header_fields_are_capped()
        {
            static byte[] WithExtra(int n)
            {
                var body = Get("small/L6").Gz.AsSpan(10).ToArray();
                var h = new byte[] { 0x1F, 0x8B, 8, 4, 0, 0, 0, 0, 0, 3, (byte)(n & 255), (byte)(n >> 8) };
                return h.Concat(new byte[n]).Concat(body).ToArray();
            }
            var o = new GzipReaderOptions { Limits = ZipExtractionLimits.None, MaxHeaderFieldBytes = 1000 };
            Assert.Equal(ZipLimit.HeaderFieldBytes, Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(WithExtra(1001), o)).Limit);
            Assert.NotEmpty(GzipReader.ReadAllBytes(WithExtra(1000), o));

            // a name that never ends
            var longName = new byte[] { 0x1F, 0x8B, 8, 8, 0, 0, 0, 0, 0, 3 }.Concat(Enumerable.Repeat((byte)'a', 5000)).ToArray();
            Assert.Equal(ZipLimit.HeaderFieldBytes, Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(longName, o)).Limit);
            // a name over MaxNameLength
            var namedBody = Get("small/L6").Gz.AsSpan(10).ToArray();
            var named = new byte[] { 0x1F, 0x8B, 8, 8, 0, 0, 0, 0, 0, 3 }.Concat(Enumerable.Repeat((byte)'a', 50)).Concat(new byte[] { 0 }).Concat(namedBody).ToArray();
            Assert.Equal(ZipLimit.NameLength, Assert.Throws<ZipLimitExceededException>(() => GzipReader.ReadAllBytes(named, new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxNameLength = 10 } })).Limit);
        }

        // ---- malformed input --------------------------------------------------------------------------------------------

        private static byte[] Wrap(byte[] deflate, byte flg = 0) => new byte[] { 0x1F, 0x8B, 8, flg, 0, 0, 0, 0, 0, 3 }.Concat(deflate).Concat(new byte[8]).ToArray();

        [Fact]
        public void Bad_headers_are_refused()
        {
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Array.Empty<byte>(), Open));
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(new byte[] { 1, 2, 3, 4 }, Open));
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(new byte[] { 0x1F }, Open));
            var gz = (byte[])Get("small/L6").Gz.Clone();
            var cm = (byte[])gz.Clone(); cm[2] = 7;
            Assert.Throws<ZipUnsupportedException>(() => GzipReader.ReadAllBytes(cm, Open));
            var rsv = (byte[])gz.Clone(); rsv[3] = 0x20;
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(rsv, Open));
            var hc = (byte[])Get("hdr/all").Gz.Clone(); hc[4] ^= 1;        // MTIME byte: the header CRC-16 no longer matches
            Assert.Throws<ZipIntegrityException>(() => GzipReader.ReadAllBytes(hc, Open));
        }

        [Fact]
        public void Invalid_deflate_structure_is_a_format_error()
        {
            // block type 3
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(new byte[] { 0x07 }), Open));
            // stored block whose length does not match its complement
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(new byte[] { 0x01, 5, 0, 5, 0 }), Open));
            // fixed block: a distance (code 0 = distance 1) before any output
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(new byte[] { 0x03, 0x02, 0x00 }), Open));
            // dynamic block with HLIT 31 (more than 286 codes)
            Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(new byte[] { 0xFD, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }), Open));
        }

        /// <summary>Builds a final dynamic block whose 258 code lengths (257 literal/length, 1 distance) are given, each 0, 1 or 2.</summary>
        private static byte[] DynamicBlock(int[] lens)
        {
            var bits = new List<int>();
            void Put(int value, int count) { for (int i = 0; i < count; i++) bits.Add((value >> i) & 1); }          // LSB first
            void PutCode(int code, int len) { for (int i = len - 1; i >= 0; i--) bits.Add((code >> i) & 1); }        // Huffman codes: MSB first
            Put(1, 1); Put(2, 2); Put(0, 5); Put(0, 5); Put(14, 4);                                                    // final, dynamic, HLIT 257, HDIST 1, HCLEN 18
            var cl = new int[18]; cl[3] = 1; cl[15] = 2; cl[17] = 2;                                                    // code lengths for symbols 0, 2, 1
            foreach (int c in cl) Put(c, 3);
            foreach (int v in lens) { if (v == 0) PutCode(0, 1); else if (v == 1) PutCode(2, 2); else PutCode(3, 2); }
            var bytes = new byte[(bits.Count + 7) / 8];
            for (int i = 0; i < bits.Count; i++) if (bits[i] == 1) bytes[i / 8] |= (byte)(1 << (i % 8));
            return bytes;
        }

        [Fact]
        public void Dynamic_blocks_with_bad_code_sets_are_refused_for_the_right_reason()
        {
            int[] Lens(params (int sym, int len)[] set) { var l = new int[258]; foreach (var (sym, len) in set) l[sym] = len; return l; }
            var noEob = Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(DynamicBlock(Lens((0, 1), (1, 1)))), Open));
            Assert.Contains("end-of-block", noEob.Message);
            var over = Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(DynamicBlock(Lens((0, 1), (1, 1), (2, 1), (256, 1)))), Open));
            Assert.Contains("over-subscribed", over.Message);
            var incomplete = Assert.Throws<ZipFormatException>(() => GzipReader.ReadAllBytes(Wrap(DynamicBlock(Lens((0, 1), (256, 2)))), Open));
            Assert.Contains("incomplete", incomplete.Message);
            // a complete set that ends the block at once decodes to nothing and then wants the trailer
            var ok = Assert.Throws<ZipIntegrityException>(() => GzipReader.ReadAllBytes(Wrap(DynamicBlock(Lens((0, 1), (256, 1)))).AsSpan(0, 40).ToArray(), Open));
            Assert.NotNull(ok);
        }

        [Fact]
        public void Random_bytes_after_a_valid_header_never_throw_anything_but_zip_exceptions()
        {
            var rnd = new Random(5);
            for (int i = 0; i < 20000; i++)
            {
                var body = new byte[rnd.Next(1, 60)];
                rnd.NextBytes(body);
                try { GzipReader.ReadAllBytes(Wrap(body), new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 1 << 20 } }); }
                catch (ZipFormatException) { }
            }
        }

        [Fact]
        public void Mutated_real_archives_give_only_zip_exceptions()
        {
            var rnd = new Random(9);
            var seeds = new[] { Get("mixed/L6").Gz, Get("text/L1").Gz, Get("multi/3").Gz, Get("hdr/all").Gz, Get("small/huffonly").Gz };
            var o = new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 4 << 20 } };
            for (int i = 0; i < 6000; i++)
            {
                var d = (byte[])seeds[i % seeds.Length].Clone();
                for (int k = 0, n = 1 + rnd.Next(4); k < n; k++) d[rnd.Next(d.Length)] = (byte)rnd.Next(256);
                if (rnd.Next(5) == 0) d = d.AsSpan(0, rnd.Next(d.Length)).ToArray();
                try { GzipReader.ReadAllBytes(d, o); }
                catch (ZipFormatException) { }
            }
        }

        // ---- API ---------------------------------------------------------------------------------------------------------

        [Fact]
        public async Task Copy_helpers_open_files_and_leave_open_work()
        {
            var f = Get("text/L6");
            var path = Path.Combine(Path.GetTempPath(), "chuvadi-gz-" + Guid.NewGuid().ToString("N") + ".gz");
            File.WriteAllBytes(path, f.Gz);
            try
            {
                Assert.Equal(f.Sha, Sha(GzipReader.ReadAllBytes(path, Open)));
                using (var s = GzipReader.OpenRead(path, Open)) Assert.Equal(f.Sha, Sha(ReadAll(s, 8192)));
                var ms = new MemoryStream();
                Assert.Equal(f.Length, await GzipReader.CopyToAsync(new MemoryStream(f.Gz), ms, Open));
                Assert.Equal(f.Sha, Sha(ms.ToArray()));
                var ms2 = new MemoryStream();
                Assert.Equal(f.Length, GzipReader.CopyTo(new MemoryStream(f.Gz), ms2, Open));
            }
            finally { File.Delete(path); }

            var input = new MemoryStream(f.Gz);
            using (var s = new GzipDecoderStream(input, new GzipReaderOptions { Limits = ZipExtractionLimits.None, LeaveOpen = true })) ReadAll(s, 4096);
            Assert.True(input.CanRead);
            using (var s = new GzipDecoderStream(input = new MemoryStream(f.Gz), Open)) ReadAll(s, 4096);
            Assert.False(input.CanRead);
        }

        [Fact]
        public async Task ReadAsync_matches_Read_and_honours_cancellation()
        {
            var f = Get("mixed/L6");
            using var s = new GzipDecoderStream(new MemoryStream(f.Gz), Open);
            var ms = new MemoryStream();
            var buf = new byte[5000];
            int n;
            while ((n = await s.ReadAsync(buf.AsMemory())) > 0) ms.Write(buf, 0, n);
            Assert.Equal(f.Sha, Sha(ms.ToArray()));
            using var cts = new System.Threading.CancellationTokenSource(); cts.Cancel();
            using var s2 = new GzipDecoderStream(new MemoryStream(f.Gz), Open);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await s2.ReadExactlyAsync(buf.AsMemory(), cts.Token));
        }

        [Fact]
        public void Argument_and_state_errors()
        {
            Assert.Throws<ArgumentNullException>(() => new GzipDecoderStream(null!));
            Assert.Throws<ArgumentNullException>(() => new GzipReaderOptions { Limits = null! });
            Assert.Throws<ArgumentOutOfRangeException>(() => new GzipDecoderStream(new MemoryStream(), new GzipReaderOptions { MaxMembers = 0 }));
            var s = new GzipDecoderStream(new MemoryStream(Get("small/L6").Gz), Open);
            Assert.False(s.CanSeek);
            Assert.Throws<NotSupportedException>(() => s.Seek(0, SeekOrigin.Begin));
            Assert.Throws<NotSupportedException>(() => _ = s.Length);
            s.Dispose();
            Assert.Throws<ObjectDisposedException>(() => s.Read(new byte[4], 0, 4));
            Assert.True(GzipDecoderStream.HasGzipMagic(new byte[] { 0x1F, 0x8B, 8 }));
            Assert.False(GzipDecoderStream.HasGzipMagic(new byte[] { 0x1F }));
        }

        [Fact]
        public void Throughput_is_sane_on_a_large_stream()
        {
            var big = new MemoryStream();
            var rnd = new Random(1);
            var chunk = new byte[1 << 20];
            using (var g = new GZipStream(big, CompressionLevel.Optimal, true))
                for (int i = 0; i < 32; i++) { for (int k = 0; k < chunk.Length; k++) chunk[k] = (byte)(rnd.Next(16) + 'a'); g.Write(chunk, 0, chunk.Length); }
            var gz = big.ToArray();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long total = GzipReader.CopyTo(new MemoryStream(gz), Stream.Null, Open);
            sw.Stop();
            Assert.Equal(32L << 20, total);
            Assert.True(sw.Elapsed.TotalSeconds < 20, "32 MiB took " + sw.Elapsed.TotalSeconds + " s");
        }
    }
}
