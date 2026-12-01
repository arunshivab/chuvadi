using System.Buffers.Binary;
using System.Text.Json;
using Chuvadi.Zip.SevenZip;
using Xunit;

namespace Chuvadi.Zip.SevenZip.Tests
{
    public class SevenZipReaderTests
    {
        private static readonly Lazy<Dictionary<string, JsonElement>> Cases = new(() =>
        {
            using var s = typeof(SevenZipReaderTests).Assembly.GetManifestResourceStream("Fixtures.7z-fixtures.json")!;
            var doc = JsonDocument.Parse(s);
            return doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        });

        private static byte[] Bytes(string key) => Convert.FromBase64String(Cases.Value[key].GetProperty("b64").GetString()!);

        public static IEnumerable<object[]> Readable() => Cases.Value.Where(k => k.Value.GetProperty("status").ValueKind == JsonValueKind.String).Select(k => new object[] { k.Key });

        [Theory]
        [MemberData(nameof(Readable))]
        public void The_listing_matches_what_py7zr_reports(string key)
        {
            var c = Cases.Value[key];
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(Bytes(key), out var r));
            var expected = c.GetProperty("entries").EnumerateArray().ToList();
            Assert.Equal(expected.Count, r!.Count);
            for (int i = 0; i < expected.Count; i++)
            {
                var x = expected[i]; var e = r.Entries[i];
                Assert.Equal(x.GetProperty("name").GetString(), e.Name);
                Assert.Equal(x.GetProperty("dir").GetBoolean(), e.IsDirectory);
                if (!e.IsDirectory)
                {
                    Assert.Equal(x.GetProperty("size").GetInt64(), e.Size);
                    if (x.GetProperty("crc").ValueKind == JsonValueKind.Number) Assert.Equal((uint)x.GetProperty("crc").GetInt64(), e.Crc32);
                }
                Assert.Null(e.UnsafeReason);
            }
        }

        [Fact]
        public void Methods_are_named_by_coder()
        {
            Assert.Equal("LZMA2+BCJ", SevenZipReader.Open(Bytes("basic/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("Copy", SevenZipReader.Open(Bytes("copy/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("BZip2", SevenZipReader.Open(Bytes("bzip2/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("Deflate", SevenZipReader.Open(Bytes("deflate/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("PPMD", SevenZipReader.Open(Bytes("ppmd/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("LZMA", SevenZipReader.Open(Bytes("lzma/lzma")).Entries.First(e => e.Size > 0).Method);
            Assert.Equal("LZMA2+BCJ", SevenZipReader.Open(Bytes("bcj/lzma")).Entries.First(e => e.Size > 0).Method);
        }

        [Fact]
        public void Entries_with_AES_data_are_marked_encrypted_and_the_names_still_list()
        {
            var r = SevenZipReader.Open(Bytes("data-encrypted/lzma"));
            Assert.All(r.Entries.Where(e => e.Size > 0), e => { Assert.True(e.IsEncrypted); Assert.Contains("AES", e.Method!); });
            Assert.Contains(r.Entries, e => e.Name == "dir/b.txt");
        }

        [Fact]
        public void Directories_and_empty_files_are_told_apart_and_unicode_names_survive()
        {
            var r = SevenZipReader.Open(Bytes("basic/lzma"));
            var made = SevenZipReader.Open(Build(dirs: new[] { 0 }, "folder", "folder/file.txt"));
            Assert.True(made.Entries[0].IsDirectory);
            Assert.Equal("folder/", made.Entries[0].NormalizedName);
            Assert.False(made.Entries[1].IsDirectory);
            var empty = r.Entries.First(e => e.Name == "empty.txt");
            Assert.False(empty.IsDirectory);
            Assert.Equal(0, empty.Size);
            Assert.Contains(r.Entries, e => e.Name.StartsWith("unicode-ச"));
            Assert.All(r.Entries, e => Assert.NotNull(e.LastModified));
        }

        [Fact]
        public void An_empty_archive_lists_nothing()
        {
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(Bytes("empty/lzma"), out var r));
            Assert.Equal(0, r!.Count);
        }

        [Fact]
        public void A_header_packed_with_LZMA2_is_reported_not_guessed()
        {
            Assert.Equal(ArchiveListStatus.UnsupportedCoder, SevenZipReader.TryOpen(Bytes("basic/original"), out var r));
            Assert.Null(r);
            Assert.Throws<ZipUnsupportedException>(() => SevenZipReader.Open(Bytes("basic/original")));
        }

        [Fact]
        public void An_encrypted_header_is_reported_not_guessed()
        {
            Assert.Equal(ArchiveListStatus.EncryptedHeaders, SevenZipReader.TryOpen(Bytes("header-encrypted/original"), out _));
            Assert.Throws<ZipPasswordRequiredException>(() => SevenZipReader.Open(Bytes("header-encrypted/original")));
        }

        [Fact]
        public void A_version_other_than_0_is_unsupported()
        {
            var d = Bytes("basic/lzma");
            d[6] = 1;
            FixStartCrc(d);
            Assert.Equal(ArchiveListStatus.UnsupportedVersion, SevenZipReader.TryOpen(d, out _));
        }

        private static void FixStartCrc(byte[] d)
            => BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(8), Crc(d.AsSpan(12, 20)));

        private static uint Crc(ReadOnlySpan<byte> data)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; }
            return ~c;
        }

        [Fact]
        public void Not_7z_truncated_and_bit_flipped_input_is_Damaged_never_a_crash()
        {
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(new byte[100], out _));
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(Array.Empty<byte>(), out _));
            foreach (var key in new[] { "basic/lzma", "basic/plain", "basic/copy" })
            {
                var d = Bytes(key);
                for (int cut = 0; cut < d.Length - 1; cut += 7)
                    Assert.NotEqual(ArchiveListStatus.Ok, SevenZipReader.TryOpen(d.AsSpan(0, cut).ToArray(), out _));
            }
        }

        private static (ulong Off, ulong Size) NextHeader(byte[] d)
            => (BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(12)), BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(20)));

        [Fact]
        public void Each_checksum_is_checked()
        {
            // the next header's CRC: change a byte inside it and leave the CRC alone
            var d = Bytes("basic/plain");
            var (off, size) = NextHeader(d);
            d[32 + (int)off + 40] ^= 0x01;
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(d, out _));

            // the start header's CRC: damage the CRC field itself, so that nothing else can notice
            d = Bytes("basic/plain");
            d[8] ^= 0x01;
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(d, out _));

            // the CRC of the unpacked header (stored in the encoded header's folder): damage the packed bytes, the block around it is untouched
            // (stored with Copy, a flipped attribute byte parses fine and only the CRC can notice it)
            d = Bytes("basic/copy");
            int name = d.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes("a.txt"));
            Assert.True(name > 0);
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(d, out _));
            d[name] = (byte)'b';                                           // a name that parses fine; only the CRC-32 can notice
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(d, out _));
        }

        [Fact]
        public void Sub_stream_sizes_that_add_up_to_more_than_the_folder_are_Damaged()
        {
            var d = Bytes("basic/plain");
            var pattern = new byte[] { 0x09, 0x08, 0xA3, 0x28 };            // kSize, first sub-stream size 9000 (basic's folder holds 14790)
            int at = d.AsSpan().IndexOf(pattern);
            Assert.True(at > 0);
            d[at + 2] = 0xBF; d[at + 3] = 0xFF;                              // 16383 > 14790
            Refix(d);
            Assert.Equal(ArchiveListStatus.Damaged, SevenZipReader.TryOpen(d, out _));
        }

        [Fact]
        public void Random_damage_gives_a_status_or_a_limit_never_another_exception()
        {
            var rnd = new Random(77);
            foreach (var key in new[] { "basic/plain", "basic/lzma", "many/lzma", "data-encrypted/plain" })
            {
                var d = Bytes(key);
                for (int i = 0; i < 1500; i++)
                {
                    var c = (byte[])d.Clone();
                    int hits = 1 + rnd.Next(3);
                    for (int h = 0; h < hits; h++) c[rnd.Next(c.Length)] = (byte)rnd.Next(256);
                    // let the damage through the CRC checks half of the time, so the parser itself is exercised
                    if (rnd.Next(2) == 0) Refix(c);
                    try { SevenZipReader.TryOpen(c, out _); }
                    catch (ZipLimitExceededException) { }
                }
            }
        }

        // recompute the next-header CRC and the start-header CRC after damage, so the parser sees the damaged header
        private static void Refix(byte[] d)
        {
            if (d.Length < 32) return;
            ulong off = BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(12)), size = BinaryPrimitives.ReadUInt64LittleEndian(d.AsSpan(20));
            if (off <= (ulong)d.Length && size <= (ulong)d.Length && 32 + off + size <= (ulong)d.Length)
                BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(28), Crc(d.AsSpan(32 + (int)off, (int)size)));
            FixStartCrc(d);
        }

        [Fact]
        public void Limits_apply_to_entries_names_depth_and_header_size()
        {
            var many = Bytes("many/plain");
            Assert.Equal(ZipLimit.EntryCount, Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(many, out _, new SevenZipReaderOptions { Limits = new ZipExtractionLimits { MaxEntries = 100 } })).Limit);
            Assert.Equal(ZipLimit.NameLength, Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(many, out _, new SevenZipReaderOptions { Limits = new ZipExtractionLimits { MaxNameLength = 5 } })).Limit);
            Assert.Equal(ZipLimit.PathDepth, Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(Bytes("basic/plain"), out _, new SevenZipReaderOptions { Limits = new ZipExtractionLimits { MaxPathDepth = 1 } })).Limit);
            Assert.Equal(ZipLimit.CentralDirectoryBytes, Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(many, out _, new SevenZipReaderOptions { Limits = new ZipExtractionLimits { MaxCentralDirectoryBytes = 50 } })).Limit);
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(many, out _, new SevenZipReaderOptions { Limits = ZipExtractionLimits.None }));
        }

        [Fact]
        public void The_LZMA_dictionary_cap_applies_to_a_packed_header()
        {
            // the fixture's header dictionary is 64 KiB; the header is tiny, so the window is the header size, and a 1-byte cap still refuses
            var ex = Assert.Throws<ZipLimitExceededException>(() => SevenZipReader.TryOpen(Bytes("many/lzma"), out _,
                new SevenZipReaderOptions { Limits = new ZipExtractionLimits { MaxDictionaryBytes = 16 } }));
            Assert.Equal(ZipLimit.DictionaryBytes, ex.Limit);
        }

        [Fact]
        public void Unsafe_names_are_flagged()
        {
            // hand-made: a plain header with names that escape, read through the public API
            var r = SevenZipReader.Open(Build("../evil.txt", "/abs.txt", "ok/fine.txt", "a\\..\\..\\b.txt"));
            Assert.NotNull(r.Entries[0].UnsafeReason);
            Assert.NotNull(r.Entries[1].UnsafeReason);
            Assert.Null(r.Entries[2].UnsafeReason);
            Assert.NotNull(r.Entries[3].UnsafeReason);
            Assert.Equal("ok/fine.txt", r.Entries[2].NormalizedName);
        }

        /// <summary>A plain-header 7z with empty files of the given names (no data streams).</summary>
        private static byte[] Build(params string[] names) => Build(Array.Empty<int>(), names);

        private static byte[] Build(int[] dirs, params string[] names)
        {
            var h = new List<byte> { 0x01, 0x05 };
            h.Add((byte)names.Length);
            // all files are empty streams and empty files
            var ev = new byte[(names.Length + 7) / 8];
            for (int i = 0; i < names.Length; i++) ev[i / 8] |= (byte)(0x80 >> (i % 8));
            h.Add(0x0E); h.Add((byte)ev.Length); h.AddRange(ev);
            var ef = (byte[])ev.Clone();
            foreach (var d0 in dirs) ef[d0 / 8] &= (byte)~(0x80 >> (d0 % 8));
            h.Add(0x0F); h.Add((byte)ef.Length); h.AddRange(ef);
            var nb = new List<byte> { 0 };
            foreach (var n in names) { nb.AddRange(System.Text.Encoding.Unicode.GetBytes(n)); nb.Add(0); nb.Add(0); }
            h.Add(0x11); h.Add((byte)nb.Count); h.AddRange(nb);
            h.Add(0x00); h.Add(0x00);
            var hdr = h.ToArray();
            var d = new byte[32 + hdr.Length];
            d[0] = (byte)'7'; d[1] = (byte)'z'; d[2] = 0xBC; d[3] = 0xAF; d[4] = 0x27; d[5] = 0x1C; d[6] = 0; d[7] = 4;
            BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(12), 0);
            BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(20), (ulong)hdr.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(28), Crc(hdr));
            FixStartCrc(d);
            hdr.CopyTo(d, 32);
            return d;
        }

        private static byte[] Wrap(byte[] hdr)
        {
            var d = new byte[32 + hdr.Length];
            d[0] = (byte)'7'; d[1] = (byte)'z'; d[2] = 0xBC; d[3] = 0xAF; d[4] = 0x27; d[5] = 0x1C; d[6] = 0; d[7] = 4;
            BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(12), 0);
            BinaryPrimitives.WriteUInt64LittleEndian(d.AsSpan(20), (ulong)hdr.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(d.AsSpan(28), Crc(hdr));
            FixStartCrc(d);
            hdr.CopyTo(d, 32);
            return d;
        }

        [Fact]
        public void An_empty_archive_with_an_empty_SubStreamsInfo_is_Ok_with_no_entries()
        {
            // the header some writers emit for an archive with no files (Commons Compress COMPRESS-492)
            var d = Wrap(new byte[] { 0x01, 0x04, 0x08, 0x00, 0x00, 0x00, 0x00 });
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(d, out var r));
            Assert.Equal(0, r!.Count);
        }

        [Fact]
        public void Archive_properties_use_7z_numbers_for_the_id_and_the_size()
        {
            var plain = Build("a.txt");
            var hdr = plain.AsSpan(32).ToArray();
            // property id 0x100 (two bytes: 0x81 0x00), size 3, three data bytes, then the end marker
            var props = new byte[] { 0x02, 0x81, 0x00, 0x03, 0xAA, 0xBB, 0xCC, 0x00 };
            var withProps = new List<byte> { hdr[0] };
            withProps.AddRange(props);
            withProps.AddRange(hdr.AsSpan(1).ToArray());
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(Wrap(withProps.ToArray()), out var r));
            Assert.Equal("a.txt", Assert.Single(r!.Entries).Name);
        }

        [Fact]
        public void An_archive_without_names_lists_unnamed_unsafe_entries()
        {
            // two empty files, no Names property
            var hdr = new byte[] { 0x01, 0x05, 0x02, 0x0E, 0x01, 0xC0, 0x0F, 0x01, 0xC0, 0x00, 0x00 };
            Assert.Equal(ArchiveListStatus.Ok, SevenZipReader.TryOpen(Wrap(hdr), out var r));
            Assert.Equal(2, r!.Count);
            foreach (var e in r.Entries)
            {
                Assert.Equal("", e.Name);
                Assert.Null(e.NormalizedName);
                Assert.False(string.IsNullOrEmpty(e.UnsafeReason));
            }
        }

        [Fact]
        public void Argument_errors()
        {
            Assert.Throws<ArgumentNullException>(() => SevenZipReader.Open((byte[])null!));
            Assert.Throws<ArgumentException>(() => SevenZipReader.TryOpen(new ForwardOnly(new MemoryStream(Bytes("basic/lzma"))), out _));
        }

        private sealed class ForwardOnly : Stream
        {
            private readonly Stream _s; public ForwardOnly(Stream s) { _s = s; }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override int Read(byte[] b, int o, int c) => _s.Read(b, o, c);
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}
