using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>1.1.0 (audit NEW-C): extraction refuses before it writes, so a refusal leaves the folder as it was.</summary>
    public class ExtractAllOrNothingTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "chuvadi-aon-" + Guid.NewGuid().ToString("N"));
        public ExtractAllOrNothingTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private static byte[] Zip3() => ZipWriter.ToBytes(w => { w.AddText("a.txt", "A"); w.AddText("b.txt", "B"); w.AddText("c.txt", "C"); });

        [Fact]
        public void An_existing_file_stops_extraction_before_anything_is_written()
        {
            File.WriteAllText(Path.Combine(_dir, "b.txt"), "mine");
            using var r = ZipReader.Open(Zip3());
            var ex = Assert.Throws<ZipTargetExistsException>(() => r.ExtractTo(_dir));
            Assert.IsAssignableFrom<IOException>(ex);
            Assert.Equal("b.txt", ex.EntryName);
            Assert.False(File.Exists(Path.Combine(_dir, "a.txt")));
            Assert.False(File.Exists(Path.Combine(_dir, "c.txt")));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(_dir, "b.txt")));
        }

        [Fact]
        public async Task The_async_path_does_the_same()
        {
            File.WriteAllText(Path.Combine(_dir, "b.txt"), "mine");
            using var r = ZipReader.Open(Zip3());
            await Assert.ThrowsAsync<ZipTargetExistsException>(() => r.ExtractToAsync(_dir));
            Assert.False(File.Exists(Path.Combine(_dir, "a.txt")));
            Assert.False(File.Exists(Path.Combine(_dir, "c.txt")));
        }

        [Fact]
        public void An_unsafe_name_late_in_the_archive_writes_nothing()
        {
            var bytes = RawZip.Build(new[] { RawZip.Stored("ok1.txt", new byte[] { 1 }), RawZip.Stored("ok2.txt", new byte[] { 2 }), RawZip.Stored("../evil.txt", new byte[] { 3 }) });
            using var r = ZipReader.Open(bytes);
            Assert.Throws<ZipUnsafePathException>(() => r.ExtractTo(_dir));
            Assert.Empty(Directory.GetFileSystemEntries(_dir));
        }

        [Fact]
        public void The_same_name_twice_in_one_archive_follows_the_policy_before_writing()
        {
            var bytes = RawZip.Build(new[] { RawZip.Stored("x.txt", Encoding.ASCII.GetBytes("first")), RawZip.Stored("x.txt", Encoding.ASCII.GetBytes("second")) });
            var opts = new ZipReaderOptions { Limits = ZipExtractionLimits.None };
            using (var r = ZipReader.Open(bytes, opts))
            {
                Assert.Throws<ZipTargetExistsException>(() => r.ExtractTo(_dir));                 // default Fail
                Assert.Empty(Directory.GetFileSystemEntries(_dir));
            }
            using (var r = ZipReader.Open(bytes, opts))
            {
                var res = r.ExtractTo(_dir, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Skip });
                Assert.Equal("first", File.ReadAllText(Path.Combine(_dir, "x.txt")));
                Assert.Single(res.SkippedExisting);
            }
            File.Delete(Path.Combine(_dir, "x.txt"));
            using (var r = ZipReader.Open(bytes, opts))
            {
                r.ExtractTo(_dir, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Overwrite });
                Assert.Equal("second", File.ReadAllText(Path.Combine(_dir, "x.txt")));
            }
        }

        [Fact]
        public void Skip_and_Overwrite_with_an_existing_file_still_work()
        {
            File.WriteAllText(Path.Combine(_dir, "b.txt"), "mine");
            using (var r = ZipReader.Open(Zip3()))
            {
                var res = r.ExtractTo(_dir, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Skip });
                Assert.Equal("mine", File.ReadAllText(Path.Combine(_dir, "b.txt")));
                Assert.True(File.Exists(Path.Combine(_dir, "a.txt")) && File.Exists(Path.Combine(_dir, "c.txt")));
                Assert.Equal(new[] { "b.txt" }, res.SkippedExisting);
            }
            using (var r = ZipReader.Open(Zip3()))
            {
                r.ExtractTo(_dir, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Overwrite });
                Assert.Equal("B", File.ReadAllText(Path.Combine(_dir, "b.txt")));
            }
        }

        [Fact]
        public void A_clean_extraction_into_a_new_folder_is_unchanged()
        {
            using var r = ZipReader.Open(Zip3());
            var res = r.ExtractTo(Path.Combine(_dir, "new"));
            Assert.Equal(3, res.FilesExtracted);
        }

        [Fact]
        public void An_existing_link_is_replaced_not_written_through()
        {
            if (OperatingSystem.IsWindows()) return;                   // creating links needs rights on Windows
            string outside = Path.Combine(_dir, "outside.txt");
            File.WriteAllText(outside, "keep");
            string target = Path.Combine(_dir, "root");
            Directory.CreateDirectory(target);
            File.CreateSymbolicLink(Path.Combine(target, "a.txt"), outside);
            using var r = ZipReader.Open(Zip3());
            r.ExtractTo(target, new ZipExtractOptions { Overwrite = ZipOverwritePolicy.Overwrite });
            Assert.Equal("keep", File.ReadAllText(outside));
            Assert.Equal("A", File.ReadAllText(Path.Combine(target, "a.txt")));
            Assert.Null(new FileInfo(Path.Combine(target, "a.txt")).LinkTarget);
        }
    }
}
