using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// Phase 2 rev 6 (D-536): the leftovers from both rev 5 checks. W-1/L-2 (Unix type beats the DOS directory bit), L-1 (invalid directory
    /// names listed), L-3 (GetRawNameBytes is the decoded bytes), G-3 (block devices and sockets are not directories; the raw bytes are a copy).
    /// The day-0 test (G-2) is in Rev5AuditTests next to the other date cases.
    /// </summary>
    public class Rev6AuditTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "chuvadi-rev6-" + Guid.NewGuid().ToString("N"));
        public Rev6AuditTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private static uint Attr(int unixMode, byte dos = 0) => ((uint)unixMode << 16) | dos;

        // ---- W-1 / L-2: for a Unix or macOS entry with a Unix file type, the type decides ----
        [Theory]
        [InlineData(ZipHostSystem.Unix)]
        [InlineData(ZipHostSystem.MacOs)]
        public void W1_a_regular_file_with_the_dos_directory_bit_is_a_file_and_is_reported(ZipHostSystem host)
        {
            var zip = ZipWriter.ToBytes(w => w.AddText("f.txt", "data", null, new ZipEntryOptions { ExternalAttributes = Attr(0x8000 | 0x1A4, 0x10) }),
                new ZipWriterOptions { HostSystem = host });
            using var r = ZipReader.Open(zip);
            var e = r.Entries.Single();
            Assert.False(e.IsDirectory);                       // rev 5: true, and the whole archive was refused
            Assert.True(e.AttributesDisagree);
            var res = r.ExtractTo(_dir);
            Assert.Equal("data", File.ReadAllText(Path.Combine(_dir, "f.txt")));
            Assert.Equal(new[] { "f.txt" }, res.AttributeConflicts);
        }

        [Fact]
        public void W1_an_empty_regular_file_with_the_dos_directory_bit_is_an_empty_file_not_a_folder()
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("e", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = Attr(0x8000 | 0x1A4, 0x10) }));
            using var r = ZipReader.Open(zip);
            r.ExtractTo(_dir);
            Assert.True(File.Exists(Path.Combine(_dir, "e")));
        }

        [Fact]
        public void W1_the_dos_bit_still_decides_for_a_dos_host_and_for_a_zero_unix_mode()
        {
            var dos = ZipWriter.ToBytes(w => w.AddBytes("d", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = 0x10 }), new ZipWriterOptions { HostSystem = ZipHostSystem.Dos });
            using (var r = ZipReader.Open(dos)) { Assert.True(r.Entries[0].IsDirectory); Assert.False(r.Entries[0].AttributesDisagree); }
            var zero = ZipWriter.ToBytes(w => w.AddBytes("d", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = Attr(0, 0x10) }));
            using (var r = ZipReader.Open(zero)) { Assert.True(r.Entries[0].IsDirectory); Assert.False(r.Entries[0].AttributesDisagree); }
        }

        [Fact]
        public void W1_a_unix_directory_type_without_the_dos_bit_is_a_directory_and_is_NOT_reported()
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("d", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = Attr(0x4000 | 0x1ED, 0) }));
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries[0].IsDirectory);
            Assert.False(r.Entries[0].AttributesDisagree);     // rev 6 listed it (noise on real packages); rev 7 does not
            Assert.Empty(r.ExtractTo(_dir).AttributeConflicts);
        }

        [Fact]
        public void W1_agreeing_entries_are_not_reported()
        {
            var zip = ZipWriter.ToBytes(w => { w.AddText("a.txt", "x"); w.AddDirectory("d/"); });
            using var r = ZipReader.Open(zip);
            Assert.All(r.Entries, e => Assert.False(e.AttributesDisagree));
            Assert.Empty(r.ExtractTo(_dir).AttributeConflicts);
        }

        [Fact]
        public void W1_the_writer_warns_but_does_not_refuse_the_directory_attribute_on_a_file_and_it_round_trips()
        {
            var ms = new MemoryStream();
            using (var w = ZipWriter.Create(ms, new ZipWriterOptions { LeaveOpen = true }))
            {
                w.AddText("ok.txt", "fine");
                Assert.Empty(w.Warnings);
                w.AddText("odd.txt", "data", null, new ZipEntryOptions { DosAttributes = 0x10 });
                Assert.Single(w.Warnings);
                Assert.Contains("odd.txt", w.Warnings[0]);
                w.AddDirectory("d/");
                Assert.Single(w.Warnings);                     // a real directory with the bit is not a warning
            }
            using var r = ZipReader.Open(ms.ToArray());
            r.ExtractTo(_dir);                                 // rev 5 refused this archive
            Assert.Equal("data", File.ReadAllText(Path.Combine(_dir, "odd.txt")));
        }

        // ---- L-1: a directory with an invalid name is listed too ----
        [Fact]
        public void L1_a_directory_entry_with_an_invalid_name_is_listed_in_InvalidNames()
        {
            var zip = ZipWriter.ToBytes(w => { w.AddDirectory("d\u00E9/"); w.AddText("d\u00E9/f.txt", "x"); });
            // replace the two bytes of U+00E9 (C3 A9) by FF FE everywhere (local and central headers): invalid UTF-8
            for (int i = 0; i + 1 < zip.Length; i++)
                if (zip[i] == 0xC3 && zip[i + 1] == 0xA9) { zip[i] = 0xFF; zip[i + 1] = 0xFE; }
            using var r = ZipReader.Open(zip);
            Assert.All(r.Entries, e => Assert.True(e.HasInvalidName));
            var res = r.ExtractTo(_dir);
            Assert.Equal(2, res.InvalidNames.Count);           // rev 5: only the file
            Assert.Contains(r.Entries.Single(e => e.IsDirectory).Name, res.InvalidNames);
        }

        // ---- G-3 ----
        [Theory]
        [InlineData(0x6000)]
        [InlineData(0xC000)]
        [InlineData(0x1000)]
        [InlineData(0x2000)]
        public void G3_special_entries_are_not_directories(int type)
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("s", new byte[] { 1 }, new ZipEntryOptions { ExternalAttributes = Attr(type | 0x1A4) }));
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries[0].IsSpecial);
            Assert.False(r.Entries[0].IsDirectory);
        }

        [Fact]
        public void G3_GetRawNameBytes_returns_a_copy_each_time()
        {
            using var r = ZipReader.Open(ZipWriter.ToBytes(w => w.AddText("abc.txt", "x")));
            var e = r.Entries[0];
            var first = e.GetRawNameBytes();
            first[0] = 0x5A;
            Assert.Equal(Encoding.ASCII.GetBytes("abc.txt"), e.GetRawNameBytes());
        }

        // ---- rev 7 (D-568): N-1 narrower list, N-2 trailing slash with a file type ----
        [Fact]
        public void N2_a_slash_name_with_a_regular_file_type_is_a_directory_and_is_reported()
        {
            var zip = ZipWriter.ToBytes(w => w.AddDirectory("d/", new ZipEntryOptions { ExternalAttributes = Attr(0x8000 | 0x1A4, 0) }));
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries[0].IsDirectory);
            Assert.True(r.Entries[0].AttributesDisagree);      // rev 6: not flagged
            var res = r.ExtractTo(_dir);
            Assert.True(Directory.Exists(Path.Combine(_dir, "d")));
            Assert.Equal(new[] { "d/" }, res.AttributeConflicts);
        }

        [Fact]
        public void N2_a_slash_name_with_a_directory_type_and_a_file_with_both_markers_agree()
        {
            var zip = ZipWriter.ToBytes(w => { w.AddDirectory("d/"); w.AddDirectory("e/", new ZipEntryOptions { ExternalAttributes = Attr(0x4000 | 0x1ED, 0) }); });
            using var r = ZipReader.Open(zip);
            Assert.All(r.Entries, e => Assert.False(e.AttributesDisagree));
        }

        [Fact]
        public void N1_the_conflict_list_holds_only_file_typed_entries_marked_as_directories()
        {
            var zip = ZipWriter.ToBytes(w =>
            {
                w.AddBytes("realdir", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = Attr(0x4000 | 0x1ED, 0) });   // dir type, no DOS bit: ordinary
                w.AddBytes("file", new byte[] { 1 }, new ZipEntryOptions { ExternalAttributes = Attr(0x8000 | 0x1A4, 0x10) });            // the risky one
                w.AddText("plain.txt", "x");
            });
            using var r = ZipReader.Open(zip);
            Assert.Equal(new[] { "file" }, r.ExtractTo(_dir).AttributeConflicts);
        }

        [Fact]
        public void N1_a_link_with_the_dos_directory_bit_is_still_a_file_type_and_is_flagged()
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("ln", System.Text.Encoding.ASCII.GetBytes("target"), new ZipEntryOptions { ExternalAttributes = Attr(0xA000 | 0x1FF, 0x10) }));
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries[0].IsSymlink);
            Assert.False(r.Entries[0].IsDirectory);
            Assert.True(r.Entries[0].AttributesDisagree);
        }
    }
}
