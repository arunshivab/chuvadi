using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Chuvadi.Zip.Internal;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>1.1.0, tier Z3: the forward-only tar reader.</summary>
    public class TarArchiveReaderTests
    {
        // ---- a tiny tar builder for hand-made and hostile archives ------------------------------------------------

        private static byte[] Header(string name, long size, char type = '0', string link = "", string magic = "ustar\0", string version = "00",
            bool badChecksum = false, string sizeField = "", string prefix = "")
        {
            var h = new byte[512];
            void Put(int off, string s, int max) { var b = Encoding.UTF8.GetBytes(s); Array.Copy(b, 0, h, off, Math.Min(b.Length, max)); }
            Put(0, name, 100);
            Put(100, "0000644\0", 8); Put(108, "0000000\0", 8); Put(116, "0000000\0", 8);
            Put(124, sizeField != "" ? sizeField : Convert.ToString(size, 8).PadLeft(11, '0') + "\0", 12);
            Put(136, "14633000000\0", 12);
            for (int i = 148; i < 156; i++) h[i] = (byte)' ';
            h[156] = (byte)type;
            Put(157, link, 100);
            Array.Copy(Encoding.ASCII.GetBytes(magic), 0, h, 257, magic.Length);
            Array.Copy(Encoding.ASCII.GetBytes(version), 0, h, 263, 2);
            if (prefix.Length > 0) Put(345, prefix, 155);
            int sum = 0; foreach (var b in h) sum += b;
            var cs = Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 ";
            if (badChecksum) cs = "777777\0 ";
            Array.Copy(Encoding.ASCII.GetBytes(cs), 0, h, 148, 8);
            return h;
        }

        private static byte[] Pad(byte[] data) { var r = new byte[(data.Length + 511) / 512 * 512]; data.CopyTo(r, 0); return r; }
        private static byte[] Cat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
        private static byte[] End() => new byte[1024];
        private static byte[] B(string s) => Encoding.UTF8.GetBytes(s);
        private static byte[] File_(string name, string content) => Cat(Header(name, B(content).Length), Pad(B(content)));
        private static byte[] Pax(string record) => Cat(Header("pax", B(record).Length, 'x'), Pad(B(record)));
        private static string Rec(string kv) { int len = kv.Length + 2; while (len.ToString().Length + 1 + kv.Length + 1 != len) len = len.ToString().Length + 1 + kv.Length + 1; return len + " " + kv + "\n"; }

        private static List<(TarEntryInfo Info, byte[]? Data)> ReadAll(byte[] tar, TarReaderOptions? o = null, bool nonSeekable = false)
        {
            Stream s = new MemoryStream(tar);
            if (nonSeekable) s = new ForwardOnlyStream(s);
            using var r = new TarArchiveReader(s, o);
            var list = new List<(TarEntryInfo, byte[]?)>();
            TarEntryInfo? e;
            while ((e = r.GetNextEntry()) != null) list.Add((e, e.IsFile ? r.ReadCurrentBytes() : null));
            return list;
        }

        private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        // ---- fixtures made by GNU tar ------------------------------------------------------------------------------

        public static IEnumerable<object[]> Formats()
        {
            using var s = typeof(TarArchiveReaderTests).Assembly.GetManifestResourceStream("Fixtures.tar-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            foreach (var p in doc.RootElement.EnumerateObject()) yield return new object[] { p.Name };
        }

        [Theory]
        [MemberData(nameof(Formats))]
        public void Archives_made_by_GNU_tar_list_and_read_correctly(string format)
        {
            using var s = typeof(TarArchiveReaderTests).Assembly.GetManifestResourceStream("Fixtures.tar-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            var f = doc.RootElement.GetProperty(format);
            var tar = Convert.FromBase64String(f.GetProperty("tar").GetString()!);
            var expected = f.GetProperty("entries").EnumerateArray().ToList();

            foreach (bool nonSeekable in new[] { false, true })
            {
                var got = ReadAll(tar, null, nonSeekable);
                Assert.Equal(expected.Count, got.Count);
                for (int i = 0; i < expected.Count; i++)
                {
                    var x = expected[i];
                    var (info, data) = got[i];
                    Assert.Equal(x.GetProperty("name").GetString()!.TrimEnd('/'), info.Name.TrimEnd('/'));
                    switch (x.GetProperty("type").GetString())
                    {
                        case "file": Assert.True(info.IsFile); Assert.Equal(x.GetProperty("size").GetInt64(), info.Size); Assert.Equal(x.GetProperty("sha").GetString(), Sha(data!)); break;
                        case "dir": Assert.True(info.IsDirectory); break;
                        case "sym": Assert.True(info.IsSymlink); Assert.Equal(x.GetProperty("link").GetString(), info.LinkName); break;
                        case "hard": Assert.True(info.IsHardLink); Assert.Equal(x.GetProperty("link").GetString(), info.LinkName); break;
                    }
                    Assert.Equal(x.GetProperty("mtime").GetInt64(), info.LastModified.ToUnixTimeSeconds());
                }
            }
        }

        // ---- format details --------------------------------------------------------------------------------------------

        [Fact]
        public void A_ustar_prefix_is_joined_to_the_name()
        {
            var tar = Cat(Header("file.txt", 0, prefix: "some/long/dir"), End());
            Assert.Equal("some/long/dir/file.txt", ReadAll(tar)[0].Info.Name);
        }

        [Fact]
        public void A_pax_path_and_size_override_the_header()
        {
            string longName = "pax/" + new string('p', 300) + ".txt";
            var tar = Cat(Pax(Rec("path=" + longName)), File_("short", "abc"), End());
            var e = ReadAll(tar)[0];
            Assert.Equal(longName, e.Info.Name);
            Assert.Equal("abc", Encoding.UTF8.GetString(e.Data!));

            var tar2 = Cat(Pax(Rec("size=3")), Header("x", 0), Pad(B("abc")), End());     // pax size wins over the header's 0
            Assert.Equal("abc", Encoding.UTF8.GetString(ReadAll(tar2)[0].Data!));
        }

        [Fact]
        public void A_GNU_long_name_and_long_link_are_applied()
        {
            string name = "g/" + new string('n', 5000);
            var nameBytes = B(name + "\0");
            var tar = Cat(Header("././@LongLink", nameBytes.Length, 'L', magic: "ustar ", version: " \0"), Pad(nameBytes),
                          Header("short", 0, magic: "ustar ", version: " \0"), End());
            Assert.Equal(name, ReadAll(tar, new TarReaderOptions { Limits = ZipExtractionLimits.None })[0].Info.Name);
            Assert.Throws<ZipLimitExceededException>(() => ReadAll(tar));                       // 5000 characters is over the 1024 default
        }

        [Fact]
        public void A_base_256_size_is_read()
        {
            var h = Header("big", 0);
            h[124] = 0x80; for (int i = 125; i < 135; i++) h[i] = 0; h[135] = 0; h[134] = 1; h[135] = 0;     // 256 bytes
            int sum = 0; for (int i = 0; i < 512; i++) sum += (i >= 148 && i < 156) ? ' ' : h[i];
            Array.Copy(Encoding.ASCII.GetBytes(Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 "), 0, h, 148, 8);
            var tar = Cat(h, Pad(new byte[256]), End());
            Assert.Equal(256, ReadAll(tar)[0].Info.Size);
        }

        [Fact]
        public void The_end_may_be_missing_and_the_input_may_be_empty()
        {
            Assert.Empty(ReadAll(Array.Empty<byte>()));
            Assert.Empty(ReadAll(End()));
            Assert.Single(ReadAll(Cat(File_("a", "x"))));           // no end blocks at all
        }

        [Fact]
        public void Data_that_was_not_read_is_skipped_on_both_seekable_and_forward_only_input()
        {
            var tar = Cat(File_("a", new string('a', 1500)), File_("b", "second"), End());
            foreach (bool ns in new[] { false, true })
            {
                Stream s = new MemoryStream(tar); if (ns) s = new ForwardOnlyStream(s);
                using var r = new TarArchiveReader(s);
                Assert.Equal("a", r.GetNextEntry()!.Name);
                var b = r.GetNextEntry()!;
                Assert.Equal("b", b.Name);
                Assert.Equal("second", Encoding.UTF8.GetString(r.ReadCurrentBytes()));
                Assert.Null(r.GetNextEntry());
            }
        }

        [Fact]
        public void A_stream_is_invalid_after_moving_on_and_can_be_opened_once()
        {
            var tar = Cat(File_("a", "aaa"), File_("b", "bbb"), End());
            using var r = new TarArchiveReader(new MemoryStream(tar));
            r.GetNextEntry();
            var s = r.OpenEntryStream();
            Assert.Throws<InvalidOperationException>(() => r.OpenEntryStream());
            r.GetNextEntry();
            Assert.Throws<InvalidOperationException>(() => s.ReadByte());
        }

        [Fact]
        public void Directories_links_and_devices_have_no_data_whatever_the_size_field_says()
        {
            var tar = Cat(Header("d/", 999, '5'), Header("l", 999, '2', "target"), Header("h", 999, '1', "other"), Header("c", 5, '3'), File_("f", "x"), End());
            var all = ReadAll(tar);
            Assert.All(all.Take(4), e => Assert.Equal(0, e.Info.Size));
            Assert.Equal("x", Encoding.UTF8.GetString(all[4].Data!));
        }

        // ---- damage -------------------------------------------------------------------------------------------------------

        [Fact]
        public void Truncation_anywhere_is_an_integrity_error()
        {
            var tar = Cat(File_("a.txt", "hello tar"), File_("b.txt", new string('b', 2000)), End());
            for (int cut = 1; cut < 512 + 512 + 512 + 2048 - 1; cut += 37)
            {
                if (cut % 512 == 0 && cut >= 1024 + 512 && cut < tar.Length - 1024) { }   // a cut on a block boundary between entries is a clean end only after the last entry
                var part = tar.AsSpan(0, cut).ToArray();
                try { ReadAll(part); }
                catch (ZipIntegrityException) { continue; }
                // allowed only when the cut falls exactly after a complete entry
                Assert.True(cut == 1024 || cut == 1024 + 512 + 2048, $"cut at {cut} was not refused");
            }
        }

        [Fact]
        public void A_wrong_checksum_and_garbage_are_refused()
        {
            Assert.Throws<ZipFormatException>(() => ReadAll(Cat(Header("a", 0, badChecksum: true), End())));
            Assert.Throws<ZipFormatException>(() => ReadAll(Enumerable.Repeat((byte)'x', 2048).ToArray()));
            Assert.Throws<ZipFormatException>(() => ReadAll(Cat(Header("a", 0, sizeField: "-0000000001\0"), End())));
        }

        [Fact]
        public void A_size_beyond_the_input_is_an_error_not_an_allocation()
        {
            var tar = Cat(Header("big.bin", 1L << 40), Pad(B("tiny")), End());
            using var r = new TarArchiveReader(new MemoryStream(tar), new TarReaderOptions { Limits = ZipExtractionLimits.None });
            r.GetNextEntry();
            Assert.Throws<ZipIntegrityException>(() => { using var s = r.OpenEntryStream(); var b = new byte[4096]; while (s.Read(b, 0, b.Length) > 0) { } });
        }

        [Fact]
        public void An_extended_header_cannot_make_a_small_input_allocate_gigabytes()
        {
            long before = GC.GetTotalAllocatedBytes(true);
            var tar = Cat(Header("pax", 1L << 30, 'x'), new byte[1000]);
            Assert.Throws<ZipLimitExceededException>(() => ReadAll(tar));                          // over the 1 MiB default
            var o = new TarReaderOptions { MaxExtendedHeaderBytes = 1 << 30 };
            Assert.Throws<ZipIntegrityException>(() => ReadAll(tar, o));                             // under the cap but the input ends: grown as it arrives
            Assert.True(GC.GetTotalAllocatedBytes(true) - before < 16 * 1024 * 1024);
            var gnu = Cat(Header("././@LongLink", 200_000_000, 'L', magic: "ustar ", version: " \0"), new byte[1000]);
            var ex = Assert.Throws<ZipLimitExceededException>(() => ReadAll(gnu));
            Assert.Equal(ZipLimit.ExtendedHeaderBytes, ex.Limit);
        }

        [Fact]
        public void Invalid_pax_records_are_refused()
        {
            foreach (var bad in new[] { "99999999999 path=x\n", "5 abc\n", "7 a=b", "0 =\n", "12 path=x\n", "10 size=zz\n" })
            {
                var tar = Cat(Header("pax", B(bad).Length, 'x'), Pad(B(bad)), File_("a", "x"), End());
                Assert.Throws<ZipFormatException>(() => ReadAll(tar));
            }
        }

        [Fact]
        public void Sparse_files_are_refused()
        {
            Assert.Throws<ZipUnsupportedException>(() => ReadAll(Cat(Header("sp", 100, 'S', magic: "ustar ", version: " \0"), Pad(new byte[100]), End())));
            Assert.Throws<ZipUnsupportedException>(() => ReadAll(Cat(Pax(Rec("GNU.sparse.major=1")), File_("sp", "x"), End())));
        }

        [Fact]
        public void An_extended_header_at_the_very_end_is_damage()
        {
            Assert.Throws<ZipIntegrityException>(() => ReadAll(Cat(Pax(Rec("path=x")), End())));
        }

        [Fact]
        public void Random_damage_gives_only_documented_exceptions()
        {
            var tar = Cat(File_("a.txt", "hello"), Pax(Rec("path=" + new string('q', 200))), File_("b", "world"), Header("d/", 0, '5'), End());
            var rnd = new Random(7);
            int refused = 0;
            for (int i = 0; i < 4000; i++)
            {
                var c = (byte[])tar.Clone();
                for (int h = 0, n = 1 + rnd.Next(4); h < n; h++) c[rnd.Next(c.Length)] = (byte)rnd.Next(256);
                try { ReadAll(c); } catch (ZipFormatException) { refused++; }
            }
            Assert.True(refused > 500);
        }

        // ---- limits -----------------------------------------------------------------------------------------------------

        [Fact]
        public void Entry_count_name_length_depth_and_size_limits_apply()
        {
            var many = Cat(Enumerable.Range(0, 20).Select(i => Header("f" + i, 0)).Append(End()).ToArray());
            Assert.Equal(ZipLimit.EntryCount, Assert.Throws<ZipLimitExceededException>(() => ReadAll(many, new TarReaderOptions { Limits = new ZipExtractionLimits { MaxEntries = 10 } })).Limit);
            Assert.Equal(ZipLimit.NameLength, Assert.Throws<ZipLimitExceededException>(() => ReadAll(Cat(Header(new string('n', 90), 0), End()), new TarReaderOptions { Limits = new ZipExtractionLimits { MaxNameLength = 50 } })).Limit);
            Assert.Equal(ZipLimit.PathDepth, Assert.Throws<ZipLimitExceededException>(() => ReadAll(Cat(Header("a/b/c/d/e/f.txt", 0), End()), new TarReaderOptions { Limits = new ZipExtractionLimits { MaxPathDepth = 3 } })).Limit);
            Assert.Equal(ZipLimit.EntryBytes, Assert.Throws<ZipLimitExceededException>(() => ReadAll(Cat(File_("big", new string('x', 3000)), End()), new TarReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 1000 } })).Limit);
            Assert.Equal(ZipLimit.TotalBytes, Assert.Throws<ZipLimitExceededException>(() => ReadAll(Cat(File_("a", new string('x', 800)), File_("b", new string('x', 800)), End()), new TarReaderOptions { Limits = new ZipExtractionLimits { MaxTotalBytes = 1000 } })).Limit);
        }

        [Fact]
        public void A_hundred_thousand_entries_are_listed_quickly_under_no_limit()
        {
            var parts = new List<byte[]>();
            for (int i = 0; i < 100_000; i++) parts.Add(Header("f" + i, 0));
            parts.Add(End());
            var sw = Stopwatch.StartNew();
            Assert.Equal(100_000, ReadAll(Cat(parts.ToArray()), new TarReaderOptions { Limits = ZipExtractionLimits.None }).Count);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10));
        }

        // ---- names and extraction -----------------------------------------------------------------------------------------

        private static string Temp() => Path.Combine(Path.GetTempPath(), "chuvadi-tar-" + Guid.NewGuid().ToString("N"));
        private static void Clean(string d) { if (Directory.Exists(d)) Directory.Delete(d, true); }

        [Fact]
        public void Unsafe_names_are_flagged_and_refused_or_skipped_on_extraction()
        {
            var tar = Cat(File_("ok.txt", "ok"), File_("../evil.txt", "x"), File_("/abs.txt", "x"), File_("a/../../z.txt", "x"), End());
            var infos = ReadAll(tar).Select(e => e.Info).ToList();
            Assert.Null(infos[0].UnsafeReason);
            Assert.All(infos.Skip(1), i => Assert.NotNull(i.UnsafeReason));

            var d = Temp();
            try
            {
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                    Assert.Throws<ZipUnsafePathException>(() => r.ExtractTo(d));
                Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(d)!, "evil.txt")));
                var d2 = Temp();
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                {
                    var res = r.ExtractTo(d2, new TarExtractOptions { UnsafePaths = ZipUnsafePathPolicy.Skip });
                    Assert.Equal(1, res.FilesExtracted);
                    Assert.Equal(3, res.SkippedUnsafe.Count);
                }
                Clean(d2);
            }
            finally { Clean(d); }
        }

        [Fact]
        public void Extraction_creates_files_and_directories_and_skips_links_and_devices_by_default()
        {
            var tar = Cat(Header("dir/", 0, '5'), File_("dir/a.txt", "alpha"), Header("ln", 0, '2', "dir/a.txt"), Header("hl", 0, '1', "dir/a.txt"),
                          Header("dev", 0, '3'), Header("fifo", 0, '6'), End());
            var d = Temp();
            try
            {
                using var r = new TarArchiveReader(new MemoryStream(tar));
                var res = r.ExtractTo(d);
                Assert.Equal(1, res.FilesExtracted);
                Assert.Equal(1, res.DirectoriesCreated);
                Assert.Equal(2, res.SkippedSymlinks.Count);
                Assert.Equal(2, res.SkippedSpecial.Count);
                Assert.Equal("alpha", File.ReadAllText(Path.Combine(d, "dir", "a.txt")));
                Assert.False(File.Exists(Path.Combine(d, "ln")));
            }
            finally { Clean(d); }
        }

        [Fact]
        public void The_symlink_policy_can_throw_or_write_the_link_text()
        {
            var tar = Cat(Header("ln", 0, '2', "the-target"), End());
            var d = Temp();
            try
            {
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                    Assert.Throws<ZipUnsafePathException>(() => r.ExtractTo(d, new TarExtractOptions { Symlinks = ZipSymlinkPolicy.Throw }));
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                    r.ExtractTo(d, new TarExtractOptions { Symlinks = ZipSymlinkPolicy.ExtractAsFile });
                Assert.Equal("the-target", File.ReadAllText(Path.Combine(d, "ln")));
            }
            finally { Clean(d); }
        }

        [Fact]
        public void Overwrite_and_filter_options_work_and_timestamps_are_restored()
        {
            var tar = Cat(File_("a.txt", "new"), File_("b.txt", "bee"), End());
            var d = Temp();
            try
            {
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "a.txt"), "old");
                using (var r = new TarArchiveReader(new MemoryStream(tar))) Assert.ThrowsAny<IOException>(() => r.ExtractTo(d));
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                {
                    var res = r.ExtractTo(d, new TarExtractOptions { Overwrite = ZipOverwritePolicy.Skip, Filter = e => e.Name != "zzz" });
                    Assert.Single(res.SkippedExisting);
                }
                Assert.Equal("old", File.ReadAllText(Path.Combine(d, "a.txt")));
                using (var r = new TarArchiveReader(new MemoryStream(tar)))
                    r.ExtractTo(d, new TarExtractOptions { Overwrite = ZipOverwritePolicy.Overwrite });
                Assert.Equal("new", File.ReadAllText(Path.Combine(d, "a.txt")));
                Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64("14633000000", 8)).UtcDateTime, File.GetLastWriteTimeUtc(Path.Combine(d, "a.txt")));
            }
            finally { Clean(d); }
        }

        [Fact]
        public async Task Async_listing_and_extraction_match_the_sync_ones()
        {
            var tar = Cat(File_("a.txt", "alpha"), File_("sub/b.txt", "beta"), End());
            var d = Temp();
            try
            {
                await using var r = new TarArchiveReader(new ForwardOnlyStream(new MemoryStream(tar)));
                var res = await r.ExtractToAsync(d);
                Assert.Equal(2, res.FilesExtracted);
                Assert.Equal("beta", File.ReadAllText(Path.Combine(d, "sub", "b.txt")));
            }
            finally { Clean(d); }
        }

        [Fact]
        public void Names_that_differ_only_in_case_are_refused_on_a_case_insensitive_target()
        {
            bool old = PathSafety.CaseInsensitiveTarget;
            PathSafety.CaseInsensitiveTarget = true;
            var d = Temp();
            try
            {
                using var r = new TarArchiveReader(new MemoryStream(Cat(File_("A.txt", "1"), File_("a.txt", "2"), End())));
                Assert.Throws<ZipUnsafePathException>(() => r.ExtractTo(d));
            }
            finally { PathSafety.CaseInsensitiveTarget = old; Clean(d); }
        }

        [Fact]
        public void Argument_and_state_errors()
        {
            Assert.Throws<ArgumentNullException>(() => new TarArchiveReader(null!));
            using var r = new TarArchiveReader(new MemoryStream(End()));
            Assert.Throws<InvalidOperationException>(() => r.OpenEntryStream());
            Assert.Null(r.GetNextEntry());
            r.Dispose();
            Assert.Throws<ObjectDisposedException>(() => r.GetNextEntry());
        }
    }
}
