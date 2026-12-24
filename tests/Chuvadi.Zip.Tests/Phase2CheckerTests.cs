using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.ManualTests;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// 1.2.0, after the independent check D-508. Each test here answers one finding of that report: F-1 (LZMA2 with a declared
    /// size), F-2 (a reader that stops at the exact size must still see a CRC failure) and the rows of the F-3 table (guards
    /// that survived the first set of tests). Inputs marked "checker" come from the checker's kit.
    /// </summary>
    public class Phase2CheckerTests
    {
        // ---- helpers ----

        private static JsonElement Json(string resource)
        {
            using var s = typeof(Phase2CheckerTests).Assembly.GetManifestResourceStream(resource)!;
            return JsonDocument.Parse(s).RootElement.Clone();
        }

        private static readonly Lazy<JsonElement> Bz = new(() => Json("Fixtures.bzip2-fixtures.json"));
        private static readonly Lazy<JsonElement> L2 = new(() => Json("Fixtures.lzma2-fixtures.json"));
        private static readonly Lazy<JsonElement> D64 = new(() => Json("Fixtures.deflate64-fixtures.json"));

        private static JsonElement BzItem(string name) => Bz.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);
        private static byte[] BzData(string name) => Convert.FromBase64String(BzItem(name).GetProperty("bz").GetString()!);
        private static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        private static readonly BZip2ReaderOptions NoLimits = new() { Limits = ZipExtractionLimits.None };

        private static uint Crc32(byte[] data)
        {
            uint c = 0xFFFFFFFF;
            foreach (byte b in data)
            {
                c ^= b;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
            return ~c;
        }

        private static byte[] BzAll(byte[] bz, BZip2ReaderOptions? o = null)
        {
            using var s = new BZip2DecoderStream(new MemoryStream(bz), o ?? NoLimits);
            var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
        }

        private static byte[] BzPlain(string name) => BzAll(BzData(name));

        // ---- F-2: reading exactly the expected size must still report damage ----

        [Fact]
        public void Bzip2_a_wrong_block_CRC_is_seen_by_the_read_that_returns_the_last_byte()
        {
            var plain = BzPlain("text9");
            var bz = BzData("text9"); bz[10] ^= 0x01;
            using var s = new BZip2DecoderStream(new MemoryStream(bz), NoLimits);
            Assert.Throws<ZipIntegrityException>(() => s.ReadExactly(new byte[plain.Length], 0, plain.Length));
        }

        [Fact]
        public void Bzip2_a_wrong_combined_CRC_is_seen_by_the_read_that_returns_the_last_byte()
        {
            var plain = BzPlain("text9");
            var bz = BzData("text9"); bz[bz.Length - 3] ^= 0x10;
            using var s = new BZip2DecoderStream(new MemoryStream(bz), NoLimits);
            Assert.Throws<ZipIntegrityException>(() => s.ReadExactly(new byte[plain.Length], 0, plain.Length));
        }

        [Fact]
        public void Bzip2_one_byte_reads_see_the_damage_on_the_last_byte()
        {
            var plain = BzPlain("text9");
            var bz = BzData("text9"); bz[10] ^= 0x01;
            using var s = new BZip2DecoderStream(new MemoryStream(bz), NoLimits);
            var one = new byte[1];
            int got = 0;
            var ex = Record.Exception(() => { while (s.Read(one, 0, 1) == 1) got++; });
            Assert.IsAssignableFrom<ZipIntegrityException>(ex);
            Assert.Equal(plain.Length - 1, got);       // the exception comes from the Read for the final byte
        }

        [Fact]
        public void Bzip2_a_good_stream_read_exactly_is_fine_and_then_ends()
        {
            var plain = BzPlain("text9");
            using var s = new BZip2DecoderStream(new MemoryStream(BzData("text9")), NoLimits);
            var buf = new byte[plain.Length];
            s.ReadExactly(buf, 0, buf.Length);
            Assert.Equal(Sha(plain), Sha(buf));
            Assert.Equal(0, s.Read(new byte[10], 0, 10));
        }

        [Fact]
        public void Bzip2_several_blocks_each_checked_as_its_last_byte_is_produced()
        {
            // the level-1 prose fixture has several blocks; damage the CRC of the SECOND block's end and read to the end of block 1
            var bz = BzData("prose-multiblock-l1");
            Assert.True(BzItem("prose-multiblock-l1").GetProperty("size").GetInt32() > 300000);
            using (var ok = new BZip2DecoderStream(new MemoryStream(bz), NoLimits)) { ok.CopyTo(Stream.Null); }
            bz[10] ^= 0x01;                            // the first block's stored CRC
            using var s = new BZip2DecoderStream(new MemoryStream(bz), NoLimits);
            Assert.Throws<ZipIntegrityException>(() => s.ReadExactly(new byte[100000], 0, 100000));
        }

        public static IEnumerable<object[]> ZipMethods() => new[] { new object[] { 0 }, new object[] { 8 }, new object[] { 9 }, new object[] { 12 } };

        private static (byte[] zip, byte[] plain) OneEntryZip(int method, bool goodCrc)
        {
            byte[] plain, data;
            switch (method)
            {
                case 0: plain = Enumerable.Range(0, 60000).Select(i => (byte)(i * 7 + i / 251)).ToArray(); data = plain; break;
                case 8:
                    plain = Enumerable.Range(0, 60000).Select(i => (byte)(i % 97)).ToArray();
                    var ms = new MemoryStream();
                    using (var d = new DeflateStream(ms, CompressionLevel.Optimal, true)) d.Write(plain, 0, plain.Length);
                    data = ms.ToArray(); break;
                case 9:
                    var h = D64.Value.GetProperty("hand").EnumerateArray().First(e => e.GetProperty("name").GetString() == "all-in-one");
                    data = Convert.FromBase64String(h.GetProperty("raw").GetString()!);
                    using (var inf = new Chuvadi.Zip.Compression.InflaterStream(new MemoryStream(data), true)) { var m2 = new MemoryStream(); inf.CopyTo(m2); plain = m2.ToArray(); }
                    break;
                default: plain = BzPlain("text9"); data = BzData("text9"); break;
            }
            uint crc = Crc32(plain);
            var zip = RawZip.Build(new[]
            {
                new RawEntry { Name = System.Text.Encoding.ASCII.GetBytes("e.bin"), Data = data, Method = (ushort)method, Crc = goodCrc ? crc : crc ^ 0x1u, USize = plain.Length },
            });
            return (zip, plain);
        }

        [Theory]
        [MemberData(nameof(ZipMethods))]
        public void Zip_a_wrong_CRC_is_seen_by_a_caller_that_reads_exactly_the_declared_size(int method)
        {
            var (zip, plain) = OneEntryZip(method, goodCrc: false);
            using var z = ZipReader.Open(new MemoryStream(zip));
            using var s = z.OpenRead(z.Entries[0]);
            Assert.Throws<ZipIntegrityException>(() => s.ReadExactly(new byte[plain.Length], 0, plain.Length));
        }

        [Theory]
        [MemberData(nameof(ZipMethods))]
        public void Zip_a_good_entry_read_exactly_is_fine_and_then_ends(int method)
        {
            var (zip, plain) = OneEntryZip(method, goodCrc: true);
            using var z = ZipReader.Open(new MemoryStream(zip));
            using var s = z.OpenRead(z.Entries[0]);
            var buf = new byte[plain.Length];
            s.ReadExactly(buf, 0, buf.Length);
            Assert.Equal(Sha(plain), Sha(buf));
            Assert.Equal(0, s.Read(new byte[10], 0, 10));
        }

        // ---- F-3 table ----

        [Fact]
        public void F3_row1_liblzma_writes_a_state_reset_chunk_after_a_stored_chunk_and_it_decodes()
        {
            // checker's ms_p1 (prop 0x10): controls e3, 02, a2, 81. 0xA2 is "state reset, no new props, no dictionary reset".
            var it = L2.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == "mixed/liblzma-state-reset-after-stored");
            var st = Convert.FromBase64String(it.GetProperty("stream").GetString()!);
            var controls = new List<int>();
            for (int i = 0; st[i] != 0;)
            {
                int c = st[i]; controls.Add(c);
                i += c < 0x80 ? 3 + ((st[i + 1] << 8 | st[i + 2]) + 1) : 5 + (c >= 0xC0 ? 1 : 0) + ((st[i + 3] << 8 | st[i + 4]) + 1);
            }
            Assert.Contains(controls, c => c >= 0xA0 && c < 0xC0);
            using var d = new Lzma2DecoderStream(new MemoryStream(st), Convert.FromHexString(it.GetProperty("props").GetString()!), it.GetProperty("length").GetInt32(), new LzmaDecoderOptions { MaxDictionaryBytes = null });
            var ms = new MemoryStream(); d.CopyTo(ms);
            Assert.Equal(it.GetProperty("sha").GetString(), Sha(ms.ToArray()));
        }

        [Fact]
        public void F3_row2_a_run_that_starts_in_one_stream_and_ends_in_the_next_is_not_one_run()
        {
            // bz2("abcXXX") + bz2("Xhello world, XXXX and more"): the run state must start afresh in every stream and block
            var it = BzItem("concat/run-split-across-streams");
            using var s = new BZip2DecoderStream(new MemoryStream(BzData("concat/run-split-across-streams")), NoLimits);
            var ms = new MemoryStream(); s.CopyTo(ms);
            Assert.Equal(2, s.StreamCount);
            Assert.Equal("abcXXXXhello world, XXXX and more", System.Text.Encoding.ASCII.GetString(ms.ToArray()));
            Assert.Equal(it.GetProperty("sha").GetString(), Sha(ms.ToArray()));
        }

        [Fact]
        public void F3_row3_a_stream_cut_short_is_an_error_even_when_the_missing_bytes_were_zero()
        {
            var bz = BzData("zero-tail-crc");
            Assert.Equal(0, bz[bz.Length - 1]); Assert.Equal(0, bz[bz.Length - 2]);
            Assert.Equal(Sha(BzAll(bz)), BzItem("zero-tail-crc").GetProperty("sha").GetString());
            Assert.ThrowsAny<ZipFormatException>(() => BzAll(bz.Take(bz.Length - 1).ToArray()));
            Assert.ThrowsAny<ZipFormatException>(() => BzAll(bz.Take(bz.Length - 2).ToArray()));
        }

        [Fact]
        public void F3_row4_an_LZMA2_chunk_that_does_not_end_where_its_header_says_is_refused()
        {
            var it = L2.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == "text/default");
            var props = Convert.FromHexString(it.GetProperty("props").GetString()!);
            var st = Convert.FromBase64String(it.GetProperty("stream").GetString()!);
            int len = it.GetProperty("length").GetInt32();
            Assert.True(st[0] >= 0xE0);
            int packed = ((st[3] << 8) | st[4]) + 1;
            Assert.Equal(0, st[6 + packed]);                          // one chunk, then the end byte
            // header says one byte more, with one junk byte inserted at the end of the chunk data
            var longer = st.Take(6 + packed).Concat(new byte[] { 0x55 }).Concat(st.Skip(6 + packed)).ToArray();
            longer[3] = (byte)((packed >> 8) & 0xFF); longer[4] = (byte)(packed & 0xFF);
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, longer, len));
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, longer, -1));
            // header says one byte less (the last data byte is then read as the next control byte)
            var shorter = (byte[])st.Clone(); packed -= 1; shorter[3] = (byte)(((packed - 1) >> 8) & 0xFF); shorter[4] = (byte)((packed - 1) & 0xFF);
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, shorter, len));
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, shorter, -1));
        }

        private static byte[] Drain(byte[] props, byte[] stream, long size)
        {
            using var d = new Lzma2DecoderStream(new MemoryStream(stream), props, size, new LzmaDecoderOptions { MaxDictionaryBytes = null });
            var ms = new MemoryStream(); d.CopyTo(ms); return ms.ToArray();
        }

        [Fact]
        public void F3_row5_the_bzip2_end_of_stream_magic_is_checked()
        {
            var bz = BzData("text9");
            int len = bz.Length, checkedBits = 0;
            // bytes len-10 .. len-6 lie wholly inside the 48-bit end magic whatever the padding is
            for (int i = len - 10; i <= len - 6; i++)
                for (int bit = 0; bit < 8; bit++)
                {
                    var c = (byte[])bz.Clone(); c[i] ^= (byte)(1 << bit);
                    Assert.ThrowsAny<ZipFormatException>(() => BzAll(c));
                    checkedBits++;
                }
            Assert.Equal(40, checkedBits);
        }

        [Fact]
        public void F3_row6_an_LZMA2_chunk_cut_short_in_its_data_is_an_error_at_every_length()
        {
            var it = L2.Value.GetProperty("items").EnumerateArray().First(e => e.GetProperty("name").GetString() == "text/default");
            var props = Convert.FromHexString(it.GetProperty("props").GetString()!);
            var st = Convert.FromBase64String(it.GetProperty("stream").GetString()!);
            int len = it.GetProperty("length").GetInt32();
            for (int cut = 1; cut < st.Length - 1; cut++)
            {
                var part = st.Take(cut).ToArray();
                Assert.ThrowsAny<ZipFormatException>(() => Drain(props, part, len));
                Assert.ThrowsAny<ZipFormatException>(() => Drain(props, part, -1));
            }
        }

        [Fact]
        public void F3_row8_a_stored_chunk_cut_short_in_its_data_is_an_error()
        {
            // A stored chunk (control 1) that promises 100 bytes but the input holds only 50, with and without a declared size.
            var props = new byte[] { 0x10 };
            var st = new byte[3 + 50];
            st[0] = 1; st[1] = 0; st[2] = 99;
            for (int i = 0; i < 50; i++) st[3 + i] = (byte)i;
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, st, -1));
            Assert.ThrowsAny<ZipFormatException>(() => Drain(props, st, 100));
            var full = st.Concat(Enumerable.Range(50, 50).Select(i => (byte)i)).Concat(new byte[] { 0 }).ToArray();
            Assert.Equal(100, Drain(props, full, 100).Length);
        }

        [Fact]
        public void F3_row7_more_symbols_than_the_block_size_is_a_format_error_not_an_index_error()
        {
            // The level digit is changed from 9 to 1, so the block may hold only 100,000 entries. A run of zeros that expands to
            // far more (the run branch) and four-symbol data that is 150,000 long (the literal branch) must both be refused.
            foreach (var name in new[] { "zeros-10mb", "four-symbols-150k" })
            {
                var bz = BzData(name);
                Assert.Equal((byte)'9', bz[3]);
                bz[3] = (byte)'1';
                var ex = Record.Exception(() => BzAll(bz));
                Assert.True(ex is ZipFormatException, name + ": " + (ex?.GetType().Name ?? "no exception"));
            }
        }

        [Fact]
        public void A_bit_flip_in_any_of_the_eight_positions_never_gives_wrong_data_or_a_foreign_exception()
        {
            var bz = BzData("text9");
            var good = BzItem("text9").GetProperty("sha").GetString();
            int accepted = 0;
            for (int i = 0; i < bz.Length; i++)
                for (int bit = 0; bit < 8; bit++)
                {
                    var c = (byte[])bz.Clone(); c[i] ^= (byte)(1 << bit);
                    byte[]? got = null;
                    var ex = Record.Exception(() => got = BzAll(c));
                    if (ex is null) { Assert.Equal(good, Sha(got!)); accepted++; }
                    else Assert.True(ex is ZipFormatException, $"byte {i} bit {bit}: {ex.GetType().Name}: {ex.Message}");
                }
            // a few flips change nothing that matters (the unused padding bits, a smaller level digit, an unused table length);
            // every one accepted was checked above to give exactly the right bytes
            Assert.True(accepted < 100, "too many flips accepted: " + accepted);
        }
    }
}
