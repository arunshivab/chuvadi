using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// Phase 2 rev 5 (second independent check D-528): four older gaps in the zip reader and extractor, each a place where a value was
    /// altered or an entry dropped without saying so. Every test here fails on rev 4.
    /// </summary>
    public class Rev5AuditTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "chuvadi-rev5-" + Guid.NewGuid().ToString("N"));
        public Rev5AuditTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private static uint Attr(int unixMode, byte dos = 0) => ((uint)unixMode << 16) | dos;
        private static readonly ZipWriterOptions NoUt = new() { WriteExtendedTimestamps = false };

        /// <summary>Offset of the central-directory header of the entry stored under <paramref name="name"/> (ASCII).</summary>
        private static int Central(byte[] zip, string name)
        {
            var n = Encoding.ASCII.GetBytes(name);
            for (int i = 0; i + 46 + n.Length <= zip.Length; i++)
                if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 1 && zip[i + 3] == 2 && zip.AsSpan(i + 46, n.Length).SequenceEqual(n)) return i;
            throw new InvalidOperationException("central header not found");
        }

        // ---- E-1: special files are skipped and listed, never written as ordinary files ----
        [Theory]
        [InlineData(0x1000, "fifo")]     // FIFO
        [InlineData(0x2000, "chr")]      // character device
        [InlineData(0x6000, "blk")]      // block device
        [InlineData(0xC000, "sock")]     // socket
        public void E1_a_special_file_entry_is_skipped_and_listed(int type, string name)
        {
            var zip = ZipWriter.ToBytes(w =>
            {
                w.AddBytes(name, new byte[] { 1, 2, 3, 4 }, new ZipEntryOptions { ExternalAttributes = Attr(type | 0x1A4) });
                w.AddText("plain.txt", "hello");
            });
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries.Single(e => e.Name == name).IsSpecial);
            Assert.False(r.Entries.Single(e => e.Name == "plain.txt").IsSpecial);
            var res = r.ExtractTo(_dir);
            Assert.False(File.Exists(Path.Combine(_dir, name)));
            Assert.Equal(new[] { name }, res.SkippedSpecial.ToArray());
            Assert.Equal(1, res.FilesExtracted);
            Assert.Equal("hello", File.ReadAllText(Path.Combine(_dir, "plain.txt")));
        }

        [Fact]
        public void E1_the_special_file_check_does_not_touch_regular_files_symlinks_or_dos_entries()
        {
            var zip = ZipWriter.ToBytes(w =>
            {
                w.AddText("reg", "x", null, new ZipEntryOptions { ExternalAttributes = Attr(0x8000 | 0x1A4) });
                w.AddText("dos", "y", null, new ZipEntryOptions { ExternalAttributes = 0x20 });
            }, new ZipWriterOptions { HostSystem = ZipHostSystem.Dos });
            using var r = ZipReader.Open(zip);
            Assert.All(r.Entries, e => Assert.False(e.IsSpecial));
            Assert.Equal(2, r.ExtractTo(_dir).FilesExtracted);
        }

        // ---- E-2: a directory marked only by its attributes is a directory ----
        [Theory]
        [InlineData(0x4000 | 0x1ED, 0)]        // Unix directory type, no DOS bit, no slash
        [InlineData(0, 0x10)]                  // DOS directory bit only
        public void E2_a_directory_without_a_trailing_slash_is_a_directory(int unixMode, int dos)
        {
            uint attr = unixMode == 0 ? (uint)dos : Attr(unixMode, (byte)dos);
            var zip = ZipWriter.ToBytes(w =>
            {
                w.AddBytes("d", ReadOnlySpan<byte>.Empty, new ZipEntryOptions { ExternalAttributes = attr });
                w.AddText("d/child.txt", "kid");
            });
            using var r = ZipReader.Open(zip);
            Assert.True(r.Entries.Single(e => e.Name == "d").IsDirectory);
            var res = r.ExtractTo(_dir);                                           // rev 4: IOException "already exists"
            Assert.True(Directory.Exists(Path.Combine(_dir, "d")));
            Assert.Equal("kid", File.ReadAllText(Path.Combine(_dir, "d", "child.txt")));
            Assert.Equal(1, res.DirectoriesCreated);
        }

        [Fact]
        public void E2_a_directory_entry_that_carries_data_is_refused_not_silently_emptied()
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("d", new byte[] { 9, 9, 9 }, new ZipEntryOptions { ExternalAttributes = Attr(0x4000 | 0x1ED, 0x10) }));
            using var r = ZipReader.Open(zip);
            var ex = Assert.Throws<ZipFormatException>(() => r.ExtractTo(_dir));
            Assert.Contains("directory", ex.Message);
            Assert.Contains("3", ex.Message);
            Assert.Empty(Directory.GetFileSystemEntries(_dir));                    // refused before anything was written
        }

        // ---- N-1: a name that was not valid UTF-8 says so, and the raw bytes stay reachable ----
        private static byte[] ZipWithBadName(byte[] raw)
        {
            // an entry with the UTF-8 flag whose name is patched, in both headers, to bytes that are not UTF-8
            var zip = ZipWriter.ToBytes(w => w.AddText("éé", "data"), NoUt);   // "éé" = 4 bytes in UTF-8
            for (int i = 0; i + 4 <= zip.Length; i++)
                if (zip[i] == 0xC3 && zip[i + 1] == 0xA9 && zip[i + 2] == 0xC3 && zip[i + 3] == 0xA9) raw.CopyTo(zip, i);
            return zip;
        }

        [Fact]
        public void N1_invalid_utf8_in_a_flagged_name_is_marked_and_the_raw_bytes_are_exposed()
        {
            using var r = ZipReader.Open(ZipWithBadName(new byte[] { 0xFF, 0xFE, 0x41, 0x42 }));
            var e = r.Entries.Single();
            Assert.True(e.HasInvalidName);
            Assert.Contains('�', e.Name);
            Assert.Equal(new byte[] { 0xFF, 0xFE, 0x41, 0x42 }, e.GetRawNameBytes());
        }

        [Fact]
        public void N1_two_different_invalid_names_stay_distinguishable_and_extraction_reports_them()
        {
            var a = ZipWithBadName(new byte[] { 0xFF, 0xFE, 0x41, 0x42 });
            var b = ZipWithBadName(new byte[] { 0xC0, 0xAF, 0x41, 0x42 });
            using var ra = ZipReader.Open(a); using var rb = ZipReader.Open(b);
            Assert.Equal(ra.Entries[0].Name, rb.Entries[0].Name);                  // the lossy names are equal ...
            Assert.NotEqual(ra.Entries[0].GetRawNameBytes(), rb.Entries[0].GetRawNameBytes());   // ... the raw bytes are not
            var res = ra.ExtractTo(_dir);
            Assert.Equal(new[] { ra.Entries[0].Name }, res.InvalidNames.ToArray());
            Assert.Equal(1, res.FilesExtracted);
        }

        [Fact]
        public void N1_valid_names_are_not_marked()
        {
            var zip = ZipWriter.ToBytes(w => { w.AddText("plain.txt", "a"); w.AddText("தமிழ்.txt", "b"); w.AddText("\U0001F600.txt", "c"); });
            using var r = ZipReader.Open(zip);
            Assert.All(r.Entries, e => Assert.False(e.HasInvalidName));
            Assert.Equal(Encoding.UTF8.GetBytes("\U0001F600.txt"), r.Entries.Single(e => e.Name == "\U0001F600.txt").GetRawNameBytes());
        }

        // ---- T-1: an invalid DOS date is marked, and extraction does not stamp an invented time on the file ----
        private static byte[] ZipWithDosTime(ushort date, ushort time, ZipWriterOptions? o = null)
        {
            var zip = ZipWriter.ToBytes(w => w.AddText("t.txt", "x", null, new ZipEntryOptions { LastModified = new DateTimeOffset(2020, 5, 17, 10, 30, 0, TimeSpan.Zero) }), o ?? NoUt);
            int c = Central(zip, "t.txt");
            BitConverter.GetBytes(time).CopyTo(zip, c + 12);
            BitConverter.GetBytes(date).CopyTo(zip, c + 14);
            return zip;
        }

        [Theory]
        [InlineData((ushort)0, (ushort)0)]                     // zero date: "no date"
        [InlineData((ushort)(0x0021 | (40 << 9)), (ushort)0)]  // 2020-01-01 00:00: valid, the control
        public void T1_only_genuinely_invalid_dates_are_marked(ushort date, ushort time)
        {
            using var r = ZipReader.Open(ZipWithDosTime(date, time));
            Assert.Equal(date == 0, r.Entries[0].HasInvalidTimestamp);
        }

        [Theory]
        [InlineData((ushort)((40 << 9) | (0 << 5) | 1), (ushort)0)]          // month 0
        [InlineData((ushort)((40 << 9) | (2 << 5) | 31), (ushort)0)]         // 31 February
        [InlineData((ushort)((40 << 9) | (1 << 5) | 1), (ushort)(31 << 11))] // hour 31
        [InlineData((ushort)((40 << 9) | (1 << 5) | 1), (ushort)(61 << 5))]  // minute 61
        [InlineData((ushort)((40 << 9) | (1 << 5) | 1), (ushort)31)]         // second field 31 (62 s)
        [InlineData((ushort)((40 << 9) | (13 << 5) | 1), (ushort)0)]         // month 13
        [InlineData((ushort)((40 << 9) | (6 << 5) | 0), (ushort)0)]          // day 0 with a valid month (2020-06-00): rev 5 test gap G-2
        public void T1_each_out_of_range_field_marks_the_timestamp(ushort date, ushort time)
        {
            using var r = ZipReader.Open(ZipWithDosTime(date, time));
            Assert.True(r.Entries[0].HasInvalidTimestamp);
        }

        [Fact]
        public void T1_extraction_does_not_stamp_an_invented_time()
        {
            using var r = ZipReader.Open(ZipWithDosTime(0, 0));
            var before = DateTime.UtcNow.AddSeconds(-5);
            var res = r.ExtractTo(_dir, new ZipExtractOptions { RestoreTimestamps = true });
            var t = File.GetLastWriteTimeUtc(Path.Combine(_dir, "t.txt"));
            Assert.True(t >= before, "the file keeps the time it was written, not 1980-01-01");   // rev 4 stamped 1980-01-01
            Assert.Equal(new[] { "t.txt" }, res.InvalidTimestamps.ToArray());
        }

        [Fact]
        public void T1_a_valid_time_is_still_restored_and_an_extended_timestamp_overrides_an_invalid_dos_date()
        {
            using var good = ZipReader.Open(ZipWithDosTime((ushort)((40 << 9) | (5 << 5) | 17), (ushort)(10 << 11)));
            Assert.False(good.Entries[0].HasInvalidTimestamp);
            good.ExtractTo(_dir, new ZipExtractOptions { RestoreTimestamps = true });
            Assert.Equal(2020, File.GetLastWriteTime(Path.Combine(_dir, "t.txt")).Year);
            // with the extended timestamp present the DOS fields are not what the time comes from, so they cannot invalidate it
            using var ut = ZipReader.Open(ZipWithDosTime(0, 0, new ZipWriterOptions { WriteExtendedTimestamps = true }));
            Assert.False(ut.Entries[0].HasInvalidTimestamp);
            Assert.Equal(2020, ut.Entries[0].LastModified.Year);
        }

        // boundaries of every DOS field: the last valid value passes, the first invalid one is marked
        [Theory]
        [InlineData((ushort)(23 << 11), false)] [InlineData((ushort)(24 << 11), true)]              // hour 23 / 24
        [InlineData((ushort)(59 << 5), false)] [InlineData((ushort)(60 << 5), true)]               // minute 59 / 60
        [InlineData((ushort)29, false)] [InlineData((ushort)30, true)]                             // second field 29 (58 s) / 30 (60 s)
        public void T1_time_field_boundaries(ushort time, bool invalid)
        {
            using var r = ZipReader.Open(ZipWithDosTime((ushort)((40 << 9) | (1 << 5) | 1), time));
            Assert.Equal(invalid, r.Entries[0].HasInvalidTimestamp);
        }

        [Fact]
        public void E2_a_one_byte_directory_entry_is_refused_too()
        {
            var zip = ZipWriter.ToBytes(w => w.AddBytes("d", new byte[] { 7 }, new ZipEntryOptions { ExternalAttributes = Attr(0x4000 | 0x1ED, 0x10) }));
            using var r = ZipReader.Open(zip);
            Assert.Throws<ZipFormatException>(() => r.ExtractTo(_dir));
        }

        // ---- N-1 through the Info-ZIP Unicode path field (0x7075), which has its own decode ----
        private static uint Crc(byte[] d) { uint c = 0xFFFFFFFF; foreach (var b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1; } return ~c; }
        private static byte[] OneEntryZip(byte[] name, byte[] extra)
        {
            var data = Encoding.ASCII.GetBytes("hi"); uint crc = Crc(data);
            using var ms = new MemoryStream(); using var w = new BinaryWriter(ms);
            w.Write(0x04034b50); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0x21);
            w.Write(crc); w.Write(2); w.Write(2); w.Write((ushort)name.Length); w.Write((ushort)0); w.Write(name); w.Write(data);
            long cd = ms.Position;
            w.Write(0x02014b50); w.Write((ushort)(3 << 8 | 20)); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0x21);
            w.Write(crc); w.Write(2); w.Write(2); w.Write((ushort)name.Length); w.Write((ushort)extra.Length); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
            w.Write(0x81A40000u); w.Write(0); w.Write(name); w.Write(extra);
            long end = ms.Position - cd;
            w.Write(0x06054b50); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)1); w.Write((int)end); w.Write((int)cd); w.Write((ushort)0);
            return ms.ToArray();
        }
        private static byte[] UnicodePathExtra(byte[] rawName, byte[] unicode)
        {
            var body = new byte[1 + 4 + unicode.Length]; body[0] = 1; BitConverter.GetBytes(Crc(rawName)).CopyTo(body, 1); unicode.CopyTo(body, 5);
            var ex = new byte[4 + body.Length]; BitConverter.GetBytes((ushort)0x7075).CopyTo(ex, 0); BitConverter.GetBytes((ushort)body.Length).CopyTo(ex, 2); body.CopyTo(ex, 4);
            return ex;
        }

        [Fact]
        public void N1_an_invalid_unicode_path_field_marks_the_name_and_a_valid_one_does_not()
        {
            var raw = Encoding.ASCII.GetBytes("old.txt");
            using (var bad = ZipReader.Open(OneEntryZip(raw, UnicodePathExtra(raw, new byte[] { 0x6E, 0xFF, 0xFE, 0x2E, 0x74 }))))
            { Assert.True(bad.Entries[0].IsUtf8Name); Assert.True(bad.Entries[0].HasInvalidName); Assert.Equal(new byte[] { 0x6E, 0xFF, 0xFE, 0x2E, 0x74 }, bad.Entries[0].GetRawNameBytes());/* rev 6 (L-3): the bytes that were decoded, not the header name */ }
            using (var good = ZipReader.Open(OneEntryZip(raw, UnicodePathExtra(raw, Encoding.UTF8.GetBytes("n\u00E9w.txt")))))
            { Assert.True(good.Entries[0].IsUtf8Name); Assert.False(good.Entries[0].HasInvalidName); Assert.Equal("n\u00E9w.txt", good.Entries[0].Name); }
        }
    }
}
