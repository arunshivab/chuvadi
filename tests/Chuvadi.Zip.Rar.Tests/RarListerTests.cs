using System.Buffers.Binary;
using System.Text;
using Chuvadi.Zip.Rar;
using Xunit;

namespace Chuvadi.Zip.Rar.Tests
{
    /// <summary>
    /// The archives here are built from the RAR 5.0 technote's own description of the headers, so they prove the parser follows
    /// the note, not that the note was understood the way WinRAR writes it: that is what the real WinRAR fixtures (rar-fixtures.zip)
    /// are for. See docs/Chuvadi.Zip.Rar/CLEAN-ROOM.md.
    /// </summary>
    public class RarListerTests
    {
        // ---- a builder that follows the technote -----------------------------------------------------------------------

        private static byte[] VInt(ulong v)
        {
            var l = new List<byte>();
            do { byte b = (byte)(v & 0x7F); v >>= 7; if (v != 0) b |= 0x80; l.Add(b); } while (v != 0);
            return l.ToArray();
        }

        private static uint Crc(ReadOnlySpan<byte> data)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; }
            return ~c;
        }

        private static byte[] Cat(params byte[][] p) => p.SelectMany(x => x).ToArray();

        /// <summary>One block: CRC32, header size, then type, flags, [extra size], [data size], fields, extra area; then the data area.</summary>
        private static byte[] Block(ulong type, ulong flags, byte[] fields, byte[]? extra = null, byte[]? data = null, ulong? dataSizeOverride = null)
        {
            extra ??= Array.Empty<byte>();
            if (extra.Length > 0) flags |= 0x0001;
            ulong dsz = dataSizeOverride ?? (ulong)(data?.Length ?? 0);
            if (data is not null || dataSizeOverride is not null) flags |= 0x0002;
            var head = new List<byte>();
            head.AddRange(VInt(type)); head.AddRange(VInt(flags));
            if ((flags & 1) != 0) head.AddRange(VInt((ulong)extra.Length));
            if ((flags & 2) != 0) head.AddRange(VInt(dsz));
            head.AddRange(fields); head.AddRange(extra);
            var size = VInt((ulong)head.Count);
            var crcInput = Cat(size, head.ToArray());
            var crc = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc(crcInput));
            return Cat(crc, crcInput, data ?? Array.Empty<byte>());
        }

        private static readonly byte[] Sig5 = { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 };
        private static byte[] MainBlock(ulong archiveFlags = 0, ulong? volume = null)
            => Block(1, 0, Cat(VInt(archiveFlags), volume is ulong v ? VInt(v) : Array.Empty<byte>()));
        private static byte[] End() => Block(5, 0, VInt(0));

        private static byte[] Record(ulong type, byte[] data) { var inner = Cat(VInt(type), data); return Cat(VInt((ulong)inner.Length), inner); }

        private static byte[] FileHeader(string name, ulong size = 0, bool dir = false, uint? crc32 = null, uint? mtime = null, ulong comp = 0, ulong host = 1,
            ulong attrs = 0, byte[]? extra = null, byte[]? data = null, ulong headerFlags = 0, ulong extraFileFlags = 0, ulong type = 2)
        {
            ulong ff = (dir ? 1UL : 0) | (mtime.HasValue ? 2UL : 0) | (crc32.HasValue ? 4UL : 0) | extraFileFlags;
            var nm = Encoding.UTF8.GetBytes(name);
            var fields = Cat(VInt(ff), VInt(size), VInt(attrs),
                mtime.HasValue ? BitConverter.GetBytes(mtime.Value) : Array.Empty<byte>(),
                crc32.HasValue ? BitConverter.GetBytes(crc32.Value) : Array.Empty<byte>(),
                VInt(comp), VInt(host), VInt((ulong)nm.Length), nm);
            return Block(type, headerFlags, fields, extra, data);
        }

        private static byte[] Archive(params byte[][] blocks) => Cat(new[] { Sig5 }.Concat(blocks).ToArray());

        // ---- tests ---------------------------------------------------------------------------------------------------------

        [Fact]
        public void Files_and_directories_are_listed_with_their_declared_fields()
        {
            var data = new byte[] { 1, 2, 3, 4, 5 };
            var rar = Archive(MainBlock(),
                FileHeader("dir/", 0, dir: true),
                FileHeader("dir/a.txt", 5, crc32: 0xDEADBEEF, mtime: 1700000000, comp: 0x0000 | (3UL << 7) | (4UL << 10) | 0x40, host: 1, attrs: 0x81A4, data: data),
                FileHeader("é-ñ.bin", 12345678901, host: 0),
                End());
            Assert.Equal(ArchiveListStatus.Ok, RarLister.TryOpen(rar, out var l));
            Assert.Equal(3, l!.Count);
            Assert.True(l.Entries[0].IsDirectory);
            var a = l.Entries[1];
            Assert.Equal("dir/a.txt", a.Name);
            Assert.Equal(5, a.Size); Assert.Equal(5, a.PackedSize);
            Assert.Equal(0xDEADBEEFu, a.Crc32);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), a.LastModified);
            Assert.Equal(3, a.Method); Assert.Equal(4, a.DictionaryPower); Assert.True(a.IsSolid);
            Assert.Equal(128L * 1024 * 16, a.MinimumDictionaryBytes);
            Assert.Equal(RarHostOs.Unix, a.HostOs); Assert.Equal(0x81A4UL, a.Attributes);
            Assert.Equal("é-ñ.bin", l.Entries[2].Name);
            Assert.Equal(12345678901, l.Entries[2].Size);
            Assert.Equal(RarHostOs.Windows, l.Entries[2].HostOs);
            Assert.Null(l.Entries[2].Crc32);
        }

        [Fact]
        public void Archive_flags_and_volume_number_are_read()
        {
            var rar = Archive(MainBlock(0x01 | 0x02 | 0x04 | 0x08 | 0x10, 7), End());
            var l = RarLister.Open(rar);
            Assert.True(l.IsMultiVolume); Assert.True(l.IsSolid); Assert.True(l.HasRecoveryRecord); Assert.True(l.IsLocked);
            Assert.Equal(7, l.VolumeNumber);
            Assert.Null(RarLister.Open(Archive(MainBlock(), End())).VolumeNumber);
        }

        [Fact]
        public void Extra_records_hash_time_redirection_and_encryption_are_read()
        {
            var hash = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
            var time = Cat(VInt(0x0001 | 0x0002 | 0x0004), BitConverter.GetBytes(1600000000u), BitConverter.GetBytes(1500000000u));
            long ft = DateTimeOffset.FromUnixTimeSeconds(1234567890).UtcDateTime.ToFileTimeUtc();
            var timeWin = Cat(VInt(0x0002), BitConverter.GetBytes(ft));
            var redir = Cat(VInt(1), VInt(0), VInt(6), Encoding.UTF8.GetBytes("target"));
            var enc = Cat(VInt(0), VInt(0x0001), new byte[] { 15 }, new byte[16], new byte[16], new byte[12]);
            var rar = Archive(MainBlock(),
                FileHeader("hashed.bin", 1, extra: Record(2, Cat(VInt(0), hash))),
                FileHeader("timed.bin", 1, extra: Record(3, time)),
                FileHeader("timedwin.bin", 1, extra: Record(3, timeWin)),
                FileHeader("link", 0, extra: Record(5, redir)),
                FileHeader("secret.bin", 1, extra: Record(1, enc)),
                FileHeader("unknown-extra.bin", 1, extra: Record(0x55, new byte[] { 1, 2, 3 })),
                End());
            var l = RarLister.Open(rar);
            Assert.Equal(hash, l.Entries[0].Blake2spHash);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1600000000), l.Entries[1].LastModified);
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1234567890), l.Entries[2].LastModified);
            Assert.True(l.Entries[3].IsSymlink); Assert.Equal("target", l.Entries[3].RedirectionTarget); Assert.Equal(RarRedirectionType.UnixSymlink, l.Entries[3].Redirection);
            Assert.True(l.Entries[4].IsEncrypted); Assert.False(l.Entries[0].IsEncrypted);
            Assert.Equal("unknown-extra.bin", l.Entries[5].Name);
        }

        [Fact]
        public void Service_headers_and_data_areas_are_skipped_and_not_listed()
        {
            var cmt = FileHeader("CMT", 5, type: 3, data: Encoding.UTF8.GetBytes("hello"));
            var rar = Archive(MainBlock(), cmt, FileHeader("a.txt", 3, data: new byte[3]), FileHeader("b.txt", 2, data: new byte[2]), End());
            var l = RarLister.Open(rar);
            Assert.Equal(new[] { "a.txt", "b.txt" }, l.Entries.Select(e => e.Name));
        }

        [Fact]
        public void The_unknown_size_flag_and_volume_continuation_flags_are_reported()
        {
            var rar = Archive(MainBlock(), FileHeader("big", 0, extraFileFlags: 0x0008, headerFlags: 0x0008 | 0x0010), End());
            var e = RarLister.Open(rar).Entries[0];
            Assert.True(e.UnpackedSizeUnknown); Assert.True(e.ContinuedFromPreviousVolume); Assert.True(e.ContinuesInNextVolume);
        }

        [Fact]
        public void An_unknown_block_type_is_skipped()
        {
            var rar = Archive(MainBlock(), Block(99, 0, new byte[] { 1, 2, 3 }, data: new byte[10]), FileHeader("a", 0), End());
            Assert.Single(RarLister.Open(rar).Entries);
        }

        [Fact]
        public void RAR4_is_unsupported_and_encrypted_headers_are_reported()
        {
            var rar4 = new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00, 0xCF, 0x90, 0x73, 0x00, 0x00, 0x0D, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            Assert.Equal(ArchiveListStatus.UnsupportedVersion, RarLister.TryOpen(rar4, out _));
            Assert.Throws<ZipUnsupportedException>(() => RarLister.Open(rar4));

            var encHeader = Block(4, 0, Cat(VInt(0), VInt(0), new byte[] { 15 }, new byte[16]));
            var enc = Archive(encHeader, new byte[64]);
            Assert.Equal(ArchiveListStatus.EncryptedHeaders, RarLister.TryOpen(enc, out _));
            Assert.Throws<ZipPasswordRequiredException>(() => RarLister.Open(enc));
        }

        [Fact]
        public void Garbage_truncation_and_bad_checksums_are_Damaged()
        {
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(new byte[50], out _));
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(Array.Empty<byte>(), out _));
            var rar = Archive(MainBlock(), FileHeader("a.txt", 3, data: new byte[3]), End());
            // a cut exactly between two blocks leaves a shorter but well-formed archive (the end header is not required); every other cut is damage
            var boundaries = new HashSet<int> { 8 + MainBlock().Length, 8 + MainBlock().Length + FileHeader("a.txt", 3, data: new byte[3]).Length };
            for (int cut = 9; cut < rar.Length - 1; cut++)
            {
                var st = RarLister.TryOpen(rar.AsSpan(0, cut).ToArray(), out _);
                if (boundaries.Contains(cut)) Assert.True(st == ArchiveListStatus.Ok || st == ArchiveListStatus.Damaged, $"cut {cut}: {st}");
                else Assert.Equal(ArchiveListStatus.Damaged, st);
            }
            var bad = (byte[])rar.Clone();
            bad[8 + 6] ^= 0x01;                                         // inside the main header body
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(bad, out _));
        }

        [Fact]
        public void Every_header_checksum_is_checked()
        {
            var rar = Archive(MainBlock(), FileHeader("a.txt", 3, data: new byte[3]), End());
            int mainLen = MainBlock().Length;
            var d = (byte[])rar.Clone();
            d[8 + mainLen + 12] ^= 0x01;                                // a byte of the file header
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(d, out _));
            d = (byte[])rar.Clone();
            d[8 + mainLen] ^= 0x01;                                     // the file header's own CRC field
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(d, out _));
        }

        [Fact]
        public void A_data_size_beyond_the_file_is_Damaged_not_an_allocation()
        {
            var rar = Archive(MainBlock(), FileHeader("a.txt", 3, data: null, extra: null), End());
            var huge = Archive(MainBlock(), Block(2, 0, Cat(VInt(0), VInt(1), VInt(0), VInt(0), VInt(1), VInt(5), Encoding.UTF8.GetBytes("a.txt")), dataSizeOverride: 1UL << 40), End());
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(huge, out _));
            Assert.Equal(ArchiveListStatus.Ok, RarLister.TryOpen(rar, out _));
        }

        [Fact]
        public void Unsafe_names_are_flagged_and_directories_get_a_trailing_slash()
        {
            var rar = Archive(MainBlock(), FileHeader("../evil", 0), FileHeader("/abs", 0), FileHeader("ok/file.txt", 0), FileHeader("a\\..\\..\\b", 0), FileHeader("folder", 0, dir: true), End());
            var l = RarLister.Open(rar);
            Assert.NotNull(l.Entries[0].UnsafeReason); Assert.NotNull(l.Entries[1].UnsafeReason);
            Assert.Null(l.Entries[2].UnsafeReason); Assert.Equal("ok/file.txt", l.Entries[2].NormalizedName);
            Assert.NotNull(l.Entries[3].UnsafeReason);
            Assert.Equal("folder/", l.Entries[4].NormalizedName);
        }

        [Fact]
        public void Limits_apply_to_entries_names_depth_and_header_size()
        {
            var many = Archive(new[] { MainBlock() }.Concat(Enumerable.Range(0, 50).Select(i => FileHeader("f" + i, 0))).Append(End()).ToArray());
            Assert.Equal(ZipLimit.EntryCount, Assert.Throws<ZipLimitExceededException>(() => RarLister.TryOpen(many, out _, new RarListerOptions { Limits = new ZipExtractionLimits { MaxEntries = 10 } })).Limit);
            Assert.Equal(ZipLimit.NameLength, Assert.Throws<ZipLimitExceededException>(() => RarLister.TryOpen(many, out _, new RarListerOptions { Limits = new ZipExtractionLimits { MaxNameLength = 1 } })).Limit);
            Assert.Equal(ZipLimit.PathDepth, Assert.Throws<ZipLimitExceededException>(() => RarLister.TryOpen(Archive(MainBlock(), FileHeader("a/b/c/d", 0), End()), out _, new RarListerOptions { Limits = new ZipExtractionLimits { MaxPathDepth = 2 } })).Limit);
            Assert.Equal(ZipLimit.CentralDirectoryBytes, Assert.Throws<ZipLimitExceededException>(() => RarLister.TryOpen(many, out _, new RarListerOptions { Limits = new ZipExtractionLimits { MaxCentralDirectoryBytes = 300 } })).Limit);
            Assert.Equal(ArchiveListStatus.Ok, RarLister.TryOpen(many, out _, new RarListerOptions { Limits = ZipExtractionLimits.None }));
        }

        [Fact]
        public void Oversized_or_empty_extra_records_and_extra_areas_are_Damaged()
        {
            // a record whose size runs past the extra area
            var tooBig = Cat(VInt(50), VInt(0x55), new byte[] { 1, 2 });
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(Archive(MainBlock(), FileHeader("a", 0, extra: tooBig), End()), out _));
            // a record of size 0
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(Archive(MainBlock(), FileHeader("a", 0, extra: new byte[] { 0 }), End()), out _));
            // an extra-area size larger than the whole header: hand-built, with a correct CRC
            var head = Cat(VInt(2), VInt(1), VInt(200), VInt(0), VInt(0), VInt(0), VInt(1), VInt(1), new byte[] { 65 });
            var sized = Cat(VInt((ulong)head.Length), head);
            var crc = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc(sized));
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(Archive(MainBlock(), Cat(crc, sized), End()), out _));
        }

        [Fact]
        public void A_vint_that_overflows_64_bits_in_its_tenth_byte_is_Damaged()
        {
            var overflow = Cat(Enumerable.Repeat((byte)0xFF, 9).ToArray(), new byte[] { 0x02 });   // tenth byte carries 2: bit 64
            var ok = Cat(Enumerable.Repeat((byte)0xFF, 9).ToArray(), new byte[] { 0x01 });         // exactly 64 bits
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(Archive(MainBlock(), Block(2, 0, Cat(VInt(0), overflow, VInt(0), VInt(0), VInt(1), VInt(1), new byte[] { 65 })), End()), out _));
            Assert.Equal(ArchiveListStatus.Ok, RarLister.TryOpen(Archive(MainBlock(), Block(2, 0, Cat(VInt(0), ok, VInt(0), VInt(0), VInt(1), VInt(1), new byte[] { 65 })), End()), out var l));
            Assert.Equal(long.MaxValue, l!.Entries[0].Size);
        }

        [Fact]
        public void A_vint_that_is_too_long_is_Damaged()
        {
            var badFields = Cat(Enumerable.Repeat((byte)0x80, 11).ToArray(), new byte[] { 0x01 });
            var rar = Archive(MainBlock(), Block(2, 0, badFields), End());
            Assert.Equal(ArchiveListStatus.Damaged, RarLister.TryOpen(rar, out _));
        }

        [Fact]
        public void Random_damage_gives_a_status_or_a_limit_never_another_exception()
        {
            var rar = Archive(MainBlock(), FileHeader("dir/a.txt", 5, crc32: 1, mtime: 5, extra: Cat(Record(2, Cat(VInt(0), new byte[32])), Record(3, Cat(VInt(3), BitConverter.GetBytes(1u))), Record(5, Cat(VInt(1), VInt(0), VInt(1), new byte[] { 65 }))), data: new byte[5]),
                FileHeader("b", 0, dir: true), End());
            var rnd = new Random(11);
            for (int i = 0; i < 6000; i++)
            {
                var c = (byte[])rar.Clone();
                for (int h = 0, k = 1 + rnd.Next(3); h < k; h++) c[8 + rnd.Next(c.Length - 8)] = (byte)rnd.Next(256);
                if (rnd.Next(2) == 0) Refix(c);
                try { RarLister.TryOpen(c, out _); } catch (ZipLimitExceededException) { }
            }
        }

        // recompute each block's CRC after damage, so the parser itself sees the damaged fields
        private static void Refix(byte[] d)
        {
            int pos = 8;
            while (pos + 6 < d.Length)
            {
                if (pos + 6 >= d.Length) return;
                int p = pos + 4; ulong size = 0; int len = 0;
                while (p < d.Length && len < 3) { byte b = d[p++]; size |= (ulong)(b & 0x7F) << (7 * len); len++; if ((b & 0x80) == 0) break; }
                if (size == 0 || size > (ulong)(d.Length - p)) return;
                BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(pos), Crc(d.AsSpan(pos + 4, len + (int)size)));
                // find the data size to hop to the next block: parse flags
                var cur = p; ulong type = 0, flags = 0;
                int shift = 0; byte bb;
                if (cur >= d.Length - 4) return;
                do { bb = d[cur++]; type |= (ulong)(bb & 0x7F) << shift; shift += 7; } while ((bb & 0x80) != 0 && shift < 70 && cur < d.Length - 1);
                shift = 0;
                do { bb = d[cur++]; flags |= (ulong)(bb & 0x7F) << shift; shift += 7; } while ((bb & 0x80) != 0 && shift < 70 && cur < d.Length - 1);
                ulong extra = 0, data = 0;
                if ((flags & 1) != 0) { shift = 0; do { bb = d[cur++]; extra |= (ulong)(bb & 0x7F) << shift; shift += 7; } while ((bb & 0x80) != 0 && shift < 70 && cur < d.Length - 1); }
                if ((flags & 2) != 0) { shift = 0; do { bb = d[cur++]; data |= (ulong)(bb & 0x7F) << shift; shift += 7; } while ((bb & 0x80) != 0 && shift < 70 && cur < d.Length - 1); }
                if (data > (ulong)d.Length) return;
                pos = p + (int)size + (int)data;
            }
        }

        [Fact]
        public void Argument_errors()
        {
            Assert.Throws<ArgumentNullException>(() => RarLister.Open((byte[])null!));
            Assert.Throws<ArgumentException>(() => RarLister.TryOpen(new NoSeek(), out _));
        }

        private sealed class NoSeek : Stream
        {
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] b, int o, int c) => 0;
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}
