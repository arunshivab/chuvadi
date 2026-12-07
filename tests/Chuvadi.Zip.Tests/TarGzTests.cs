using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>1.1.0, tier Z3 (.tar.gz): a gzip layer under the tar reader, with the zip limits and the gzip checks.</summary>
    public class TarGzTests
    {
        private static byte[] Header(string name, long size, char type = '0')
        {
            var h = new byte[512];
            void Put(int off, string s) { var b = Encoding.UTF8.GetBytes(s); Array.Copy(b, 0, h, off, Math.Min(b.Length, 100)); }
            Put(0, name); Put(100, "0000644\0"); Put(108, "0000000\0"); Put(116, "0000000\0");
            Put(124, Convert.ToString(size, 8).PadLeft(11, '0') + "\0"); Put(136, "14633000000\0");
            for (int i = 148; i < 156; i++) h[i] = (byte)' ';
            h[156] = (byte)type; Put(257, "ustar\0"); Put(263, "00");
            int sum = 0; foreach (var b in h) sum += b;
            Put(148, Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 ");
            return h;
        }

        private static byte[] Pad(byte[] d) { var r = new byte[(d.Length + 511) / 512 * 512]; d.CopyTo(r, 0); return r; }
        private static byte[] Tar(params (string name, byte[] data)[] files)
            => files.SelectMany(f => Header(f.name, f.data.Length).Concat(Pad(f.data))).Concat(new byte[1024]).ToArray();
        private static byte[] Gz(byte[] data, CompressionLevel level = CompressionLevel.Optimal)
        {
            var ms = new MemoryStream();
            using (var g = new GZipStream(ms, level, true)) g.Write(data, 0, data.Length);
            return ms.ToArray();
        }
        private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        private static List<(string Name, byte[] Data)> ReadAll(Stream s, TarReaderOptions? o = null)
        {
            using var r = new TarArchiveReader(s, o);
            var list = new List<(string, byte[])>();
            TarEntryInfo? e;
            while ((e = r.GetNextEntry()) != null) list.Add((e.Name, e.IsFile ? r.ReadCurrentBytes() : Array.Empty<byte>()));
            return list;
        }

        private static readonly Lazy<JsonDocument> Real = new(() =>
        {
            using var s = typeof(TarGzTests).Assembly.GetManifestResourceStream("Fixtures.targz-fixtures.json")!;
            return JsonDocument.Parse(s);
        });

        [Theory]
        [InlineData("tgz")] [InlineData("pax")]
        public void Archives_made_by_GNU_tar_and_gzip_read_the_same_whether_or_not_the_input_can_seek(string which)
        {
            var bytes = Convert.FromBase64String(Real.Value.RootElement.GetProperty(which).GetString()!);
            var expected = Real.Value.RootElement.GetProperty("files");
            foreach (bool seekable in new[] { true, false })
            {
                Stream s = new MemoryStream(bytes);
                if (!seekable) s = new ForwardOnlyStream(s);
                var all = ReadAll(s);
                foreach (var p in expected.EnumerateObject())
                {
                    var hit = all.Single(x => x.Name == p.Name || x.Name == p.Name.TrimStart('.', '/'));
                    Assert.Equal(p.Value.GetString(), Sha(hit.Data));
                }
                Assert.Contains(all, x => x.Name.TrimEnd('/').EndsWith("link"));
            }
        }

        [Fact]
        public void Plain_tar_and_gzip_tar_give_the_same_entries()
        {
            var tar = Tar(("a.txt", Encoding.ASCII.GetBytes("one")), ("d/b.txt", Encoding.ASCII.GetBytes("two two")));
            var plain = ReadAll(new MemoryStream(tar));
            var viaGz = ReadAll(new MemoryStream(Gz(tar)));
            Assert.Equal(plain.Select(x => (x.Name, Sha(x.Data))), viaGz.Select(x => (x.Name, Sha(x.Data))));
            Assert.Equal(2, plain.Count);
            // the same through a stream that cannot seek, one byte at a time
            Assert.Equal(plain.Count, ReadAll(new ForwardOnlyStream(new MemoryStream(Gz(tar)))).Count);
        }

        [Fact]
        public void The_compression_option_decides()
        {
            var tar = Tar(("a.txt", Encoding.ASCII.GetBytes("one")));
            var gz = Gz(tar);
            Assert.Single(ReadAll(new MemoryStream(gz), new TarReaderOptions { Compression = TarCompression.Gzip }));
            Assert.Single(ReadAll(new MemoryStream(tar), new TarReaderOptions { Compression = TarCompression.None }));
            Assert.Throws<ZipFormatException>(() => new TarArchiveReader(new MemoryStream(tar), new TarReaderOptions { Compression = TarCompression.Gzip }));
            Assert.Throws<ZipFormatException>(() => new TarArchiveReader(new ForwardOnlyStream(new MemoryStream(tar)), new TarReaderOptions { Compression = TarCompression.Gzip }));
            // None on gzip bytes: not a tar header
            Assert.ThrowsAny<ZipFormatException>(() => ReadAll(new MemoryStream(gz), new TarReaderOptions { Compression = TarCompression.None }));
            // an empty input is not a gzip file, but it is an empty tar
            Assert.Empty(ReadAll(new MemoryStream(Array.Empty<byte>())));
        }

        [Fact]
        public void A_damaged_gzip_trailer_is_noticed_even_though_the_tar_ended_cleanly()
        {
            var gz = (byte[])Gz(Tar(("a.txt", Encoding.ASCII.GetBytes("one")))).Clone();
            foreach (int back in new[] { 8, 7, 6, 5, 4, 3, 2, 1 })
            {
                var d = (byte[])gz.Clone();
                d[d.Length - back] ^= 0x01;
                using var r = new TarArchiveReader(new MemoryStream(d));
                Assert.NotNull(r.GetNextEntry());
                r.ReadCurrentBytes();
                Assert.Throws<ZipIntegrityException>(() => r.GetNextEntry());          // the end of the tar verifies the gzip trailer
            }
        }

        [Fact]
        public void Truncated_gzip_is_an_integrity_error_wherever_it_is_cut()
        {
            var gz = Gz(Tar(("a.txt", Encoding.ASCII.GetBytes(new string('x', 3000))), ("b.txt", Encoding.ASCII.GetBytes("two"))));
            for (int cut = 2; cut < gz.Length; cut += Math.Max(1, gz.Length / 150))
            {
                var part = gz.AsSpan(0, cut).ToArray();
                var ex = Assert.ThrowsAny<ZipFormatException>(() => ReadAll(new MemoryStream(part)));
                Assert.IsType<ZipIntegrityException>(ex);
            }
        }

        [Fact]
        public void The_limits_apply_to_the_whole_decompressed_archive()
        {
            var big = new byte[256 << 20];                               // 256 MiB of zeros in one file: a bomb inside a tar.gz
            var tarGz = new MemoryStream();
            using (var g = new GZipStream(tarGz, CompressionLevel.SmallestSize, true))
            {
                g.Write(Header("zeros.bin", big.Length));
                var z = new byte[1 << 20];
                for (int i = 0; i < 256; i++) g.Write(z);
                g.Write(new byte[1024]);
            }
            Assert.True(tarGz.Length < 400_000);
            using (var r = new TarArchiveReader(new MemoryStream(tarGz.ToArray())))
            {
                r.GetNextEntry();
                var ex = Assert.Throws<ZipLimitExceededException>(() => r.ReadCurrentBytes());
                Assert.Equal(ZipLimit.CompressionRatio, ex.Limit);
            }
            var cap = new TarReaderOptions { Limits = new ZipExtractionLimits { MaxTotalBytes = 10 << 20 } };
            using (var r = new TarArchiveReader(new MemoryStream(tarGz.ToArray()), cap))
            {
                r.GetNextEntry();
                var ex = Assert.Throws<ZipLimitExceededException>(() => { using var s = r.OpenEntryStream(); s.CopyTo(Stream.Null); });
                Assert.Equal(ZipLimit.TotalBytes, ex.Limit);
            }
            // skipping the entry instead of reading it is bounded in the same way
            using (var r = new TarArchiveReader(new MemoryStream(tarGz.ToArray()), cap))
            {
                r.GetNextEntry();
                Assert.Throws<ZipLimitExceededException>(() => r.GetNextEntry());
            }
        }

        [Fact]
        public async Task Extraction_works_from_a_tar_gz_and_the_stream_is_closed_or_left_open_as_asked()
        {
            var tar = Tar(("a.txt", Encoding.ASCII.GetBytes("one")), ("d/b.txt", Encoding.ASCII.GetBytes("two")));
            var gz = Gz(tar);
            string dir = Path.Combine(Path.GetTempPath(), "chuvadi-targz-" + Guid.NewGuid().ToString("N"));
            try
            {
                using (var r = new TarArchiveReader(new MemoryStream(gz))) Assert.Equal(2, r.ExtractTo(dir).FilesExtracted);
                Assert.Equal("two", File.ReadAllText(Path.Combine(dir, "d", "b.txt")));
                using (var r = new TarArchiveReader(new ForwardOnlyStream(new MemoryStream(gz)))) Assert.Equal(2, (await r.ExtractToAsync(dir + "2")).FilesExtracted);
                var path = dir + ".tgz";
                File.WriteAllBytes(path, gz);
                using (var r = TarArchiveReader.Open(path)) Assert.Equal(2, r.ExtractTo(dir + "3").FilesExtracted);
                File.Delete(path);
            }
            finally { foreach (var d in new[] { dir, dir + "2", dir + "3" }) { try { Directory.Delete(d, true); } catch { } } }

            var input = new MemoryStream(gz);
            using (var r = new TarArchiveReader(input, new TarReaderOptions { LeaveOpen = true })) while (r.GetNextEntry() != null) { }
            Assert.True(input.CanRead);
            var input2 = new MemoryStream(gz);
            using (var r = new TarArchiveReader(input2)) while (r.GetNextEntry() != null) { }
            Assert.False(input2.CanRead);
            var fwd = new ForwardOnlyStream(new MemoryStream(gz));
            using (var r = new TarArchiveReader(fwd, new TarReaderOptions { LeaveOpen = true })) while (r.GetNextEntry() != null) { }
            Assert.True(fwd.CanRead);
        }

        [Fact]
        public void A_tar_split_across_gzip_members_reads_as_one_archive()
        {
            var tar = Tar(("a.txt", Encoding.ASCII.GetBytes("one")), ("b.txt", Encoding.ASCII.GetBytes("two")));
            var cut = 700;
            var gz = Gz(tar.AsSpan(0, cut).ToArray()).Concat(Gz(tar.AsSpan(cut).ToArray())).ToArray();
            Assert.Equal(2, ReadAll(new MemoryStream(gz)).Count);
        }

        [Fact]
        public void Random_damage_gives_only_zip_exceptions()
        {
            var gz = Gz(Tar(("a.txt", Encoding.ASCII.GetBytes(new string('q', 2000))), ("d/b.txt", Encoding.ASCII.GetBytes("two"))));
            var rnd = new Random(3);
            var o = new TarReaderOptions { Limits = new ZipExtractionLimits { MaxTotalBytes = 4 << 20 } };
            for (int i = 0; i < 4000; i++)
            {
                var d = (byte[])gz.Clone();
                for (int k = 0, n = 1 + rnd.Next(3); k < n; k++) d[rnd.Next(d.Length)] = (byte)rnd.Next(256);
                try { ReadAll(new MemoryStream(d), o); } catch (ZipFormatException) { }
            }
        }
    }
}
