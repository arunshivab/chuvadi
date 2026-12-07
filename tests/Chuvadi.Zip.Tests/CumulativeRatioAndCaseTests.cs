using System;
using System.IO;
using System.Linq;
using Chuvadi.Zip.Internal;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>1.1.0, tier Z1: the cumulative compression-ratio limit and the case-fold collision check.</summary>
    public class CumulativeRatioAndCaseTests
    {
        private static byte[] ManyZeroEntries(int count, int sizeEach)
            => RawZip.Build(Enumerable.Range(0, count).Select(i => RawZip.Deflated("z" + i + ".bin", new byte[sizeEach])).ToList());

        [Fact]
        public void Untrusted_has_a_total_ratio_and_None_has_none()
        {
            Assert.Equal(200, ZipExtractionLimits.Untrusted.MaxTotalCompressionRatio);
            Assert.Null(ZipExtractionLimits.None.MaxTotalCompressionRatio);
        }

        [Fact]
        public void Many_entries_that_are_each_under_the_per_entry_floor_are_refused_together()
        {
            var zip = ManyZeroEntries(8, 700 * 1024);
            using var r = ZipReader.Open(zip);
            r.ReadAllBytes(r.Entries[0]);                                            // 700 KiB: under the floor
            var ex = Assert.Throws<ZipLimitExceededException>(() => r.ReadAllBytes(r.Entries[1]));
            Assert.Equal(ZipLimit.TotalCompressionRatio, ex.Limit);
        }

        [Fact]
        public void Extraction_stops_at_the_total_ratio()
        {
            var zip = ManyZeroEntries(8, 700 * 1024);
            var dir = Path.Combine(Path.GetTempPath(), "chuvadi-zip-tr-" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.Throws<ZipLimitExceededException>(() => zip.ExtractTo(dir));
                Assert.True(Directory.GetFiles(dir).Length < 8);
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Fact]
        public void It_is_allowed_with_None_or_a_higher_custom_limit()
        {
            var zip = ManyZeroEntries(8, 700 * 1024);
            using (var r = ZipReader.Open(zip, new ZipReaderOptions { Limits = ZipExtractionLimits.None }))
                foreach (var e in r.Entries) Assert.Equal(700 * 1024, r.ReadAllBytes(e).Length);
            using (var r = ZipReader.Open(zip, new ZipReaderOptions { Limits = new ZipExtractionLimits { MaxTotalCompressionRatio = 100000 } }))
                foreach (var e in r.Entries) Assert.Equal(700 * 1024, r.ReadAllBytes(e).Length);
        }

        [Fact]
        public void Below_the_1_MiB_floor_nothing_is_checked()
        {
            var zip = ManyZeroEntries(2, 400 * 1024);
            using var r = ZipReader.Open(zip);
            foreach (var e in r.Entries) Assert.Equal(400 * 1024, r.ReadAllBytes(e).Length);
        }

        [Fact]
        public void An_ordinary_archive_is_unaffected()
        {
            var bytes = ZipWriter.ToBytes(w =>
            {
                for (int i = 0; i < 20; i++) w.AddBytes("f" + i + ".txt", System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("some ordinary text " + i + "\n", 3000))));
            });
            using var r = ZipReader.Open(bytes);
            foreach (var e in r.Entries) Assert.True(r.ReadAllBytes(e).Length > 1000);
        }

        [Fact]
        public void Reading_one_compressible_entry_many_times_counts_it_once()
        {
            var zip = RawZip.Build(new[] { RawZip.Deflated("a.bin", new byte[1_000_000]) });     // ~1000:1 but under 1 MiB
            using var r = ZipReader.Open(zip);
            for (int i = 0; i < 5; i++) Assert.Equal(1_000_000, r.ReadAllBytes(r.Entries[0]).Length);
        }

        // ---- case folding ----------------------------------------------------------------------------------------

        private static void WithCaseInsensitive(bool on, Action a)
        {
            bool old = PathSafety.CaseInsensitiveTarget;
            PathSafety.CaseInsensitiveTarget = on;
            try { a(); } finally { PathSafety.CaseInsensitiveTarget = old; }
        }

        private static string Temp() => Path.Combine(Path.GetTempPath(), "chuvadi-zip-case-" + Guid.NewGuid().ToString("N"));

        private static byte[] Zip(params string[] names)
            => RawZip.Build(names.Select(n => n.EndsWith("/") ? RawZip.Stored(n, Array.Empty<byte>()) : RawZip.Stored(n, System.Text.Encoding.UTF8.GetBytes(n))).ToList());

        [Fact]
        public void Names_that_differ_only_in_case_are_refused_on_a_case_insensitive_target()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try { Assert.Throws<ZipUnsafePathException>(() => Zip("A.txt", "a.txt").ExtractTo(dir)); }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void With_UnsafePaths_Skip_the_second_name_is_skipped_and_recorded()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try
                {
                    using var r = ZipReader.Open(Zip("A.txt", "a.txt"));
                    var res = r.ExtractTo(dir, new ZipExtractOptions { UnsafePaths = ZipUnsafePathPolicy.Skip });
                    Assert.Equal(1, res.FilesExtracted);
                    Assert.Single(res.SkippedUnsafe);
                }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void A_difference_in_a_directory_part_counts_too()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try { Assert.Throws<ZipUnsafePathException>(() => Zip("Dir/x.txt", "dir/x.txt").ExtractTo(dir)); }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void Different_files_in_directories_that_differ_in_case_are_a_collision_only_for_the_same_file()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try
                {
                    var res = Zip("Dir/x.txt", "dir/y.txt").ExtractTo(dir);
                    Assert.Equal(2, res.FilesExtracted);
                }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void A_repeated_identical_name_is_not_a_case_collision()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try
                {
                    using var r = ZipReader.Open(Zip("same.txt", "same.txt"));
                    var res = r.ExtractTo(dir, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Overwrite });
                    Assert.Equal(2, res.FilesExtracted);
                }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void Two_directories_that_differ_only_in_case_do_not_collide()
        {
            WithCaseInsensitive(true, () =>
            {
                var dir = Temp();
                try { Zip("Docs/", "docs/").ExtractTo(dir); }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }

        [Fact]
        public void A_case_sensitive_target_gets_two_files()
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()) return;     // the file system itself folds case
            WithCaseInsensitive(false, () =>
            {
                var dir = Temp();
                try
                {
                    var res = Zip("A.txt", "a.txt").ExtractTo(dir);
                    Assert.Equal(2, res.FilesExtracted);
                    Assert.Equal(2, Directory.GetFiles(dir).Length);
                }
                finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            });
        }
    }
}
