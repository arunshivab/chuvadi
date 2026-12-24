using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Chuvadi.Zip.Compression;
using Xunit;

namespace Chuvadi.Zip.Tests
{
    /// <summary>
    /// 1.2.0: the public LZMA2 decoder. The fixtures were made by liblzma (Python's lzma module, raw LZMA2) with several
    /// lc/lp/pb settings, dictionary sizes, an incompressible sample (stored chunk), a two-part stream (a dictionary reset in
    /// the middle) and a multi-chunk stream (a first chunk, then a continuing chunk). Each carries the length and SHA-256 of its payload.
    /// </summary>
    public class Lzma2DecoderTests
    {
        public sealed record Fixture(string Name, byte[] Props, byte[] Stream, int Length, string Sha256);

        private static readonly Lazy<List<Fixture>> Loaded = new(() =>
        {
            using var s = typeof(Lzma2DecoderTests).Assembly.GetManifestResourceStream("Fixtures.lzma2-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            return doc.RootElement.GetProperty("items").EnumerateArray().Select(e => new Fixture(e.GetProperty("name").GetString()!,
                Convert.FromHexString(e.GetProperty("props").GetString()!), Convert.FromBase64String(e.GetProperty("stream").GetString()!),
                e.GetProperty("length").GetInt32(), e.GetProperty("sha").GetString()!)).ToList();
        });

        public static IEnumerable<object[]> Names() => Loaded.Value.Select(f => new object[] { f.Name });
        private static Fixture Get(string name) => Loaded.Value.First(f => f.Name == name);
        private static string Hex(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

        private static byte[] Decode(byte[] props, byte[] stream, long size, LzmaDecoderOptions? o = null, int chunk = 8192)
        {
            using var d = new Lzma2DecoderStream(new MemoryStream(stream), props, size, o);
            var ms = new MemoryStream();
            var buf = new byte[chunk];
            int n;
            while ((n = d.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
            return ms.ToArray();
        }

        private static byte[] Raw(byte control, string text)
        {
            var t = Encoding.ASCII.GetBytes(text);
            var l = new List<byte> { control, (byte)((t.Length - 1) >> 8), (byte)((t.Length - 1) & 0xFF) };
            l.AddRange(t);
            return l.ToArray();
        }

        private static byte[] Cat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

        [Theory]
        [MemberData(nameof(Names))]
        public void Every_fixture_decodes_with_its_known_size(string name)
        {
            var f = Get(name);
            var data = Decode(f.Props, f.Stream, f.Length);
            Assert.Equal(f.Length, data.Length);
            Assert.Equal(f.Sha256, Hex(data));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void Every_fixture_decodes_by_its_end_byte_when_the_size_is_unknown(string name)
        {
            var f = Get(name);
            Assert.Equal(f.Sha256, Hex(Decode(f.Props, f.Stream, -1, new LzmaDecoderOptions { MaxDictionaryBytes = null })));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(65536)]
        public void Read_sizes_do_not_change_the_output(int chunk)
        {
            foreach (var name in new[] { "words/default", "multi-chunk", "concat/dict-reset" })
            {
                var f = Get(name);
                if (chunk == 1 && f.Length > 20000) continue;     // keep the one-byte run short
                Assert.Equal(f.Sha256, Hex(Decode(f.Props, f.Stream, f.Length, null, chunk)));
            }
        }

        public static IEnumerable<object[]> BadNames()
        {
            using var s = typeof(Lzma2DecoderTests).Assembly.GetManifestResourceStream("Fixtures.lzma2-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            return doc.RootElement.GetProperty("bad").EnumerateArray().Select(e => new object[] { e.GetProperty("name").GetString()! }).ToList();
        }

        [Theory]
        [MemberData(nameof(BadNames))]
        public void Streams_that_break_the_dictionary_or_properties_rules_are_refused(string name)
        {
            using var s = typeof(Lzma2DecoderTests).Assembly.GetManifestResourceStream("Fixtures.lzma2-fixtures.json")!;
            using var doc = JsonDocument.Parse(s);
            var b = doc.RootElement.GetProperty("bad").EnumerateArray().First(e => e.GetProperty("name").GetString() == name);
            var props = Convert.FromHexString(b.GetProperty("props").GetString()!);
            var stream = Convert.FromBase64String(b.GetProperty("stream").GetString()!);
            long produced = 0;
            var ex = Assert.ThrowsAny<ZipFormatException>(() =>
            {
                using var d = new Lzma2DecoderStream(new MemoryStream(stream), props, b.GetProperty("length").GetInt32(), new LzmaDecoderOptions { MaxDictionaryBytes = null });
                var buf = new byte[1];
                int n;
                while ((n = d.Read(buf, 0, 1)) > 0) produced += n;
            });
            if (b.TryGetProperty("produced", out var pr)) Assert.Equal(pr.GetInt64(), produced);
            if (b.TryGetProperty("expect", out var e) && e.GetString() is { Length: > 0 } text) Assert.Contains(text, ex.Message);
        }

        [Fact]
        public void Control_byte_3_is_invalid()
        {
            var props = new byte[] { 0x16 };
            var stream = Cat(Raw(1, "abc"), new byte[] { 3, 0, 0 }, Raw(2, "def"), new byte[] { 0 });
            Assert.ThrowsAny<ZipFormatException>(() => Decode(props, stream, -1));
        }

        [Fact]
        public async Task ReadAsync_gives_the_same_bytes()
        {
            var f = Get("multi-chunk");
            using var d = new Lzma2DecoderStream(new MemoryStream(f.Stream), f.Props, f.Length);
            var ms = new MemoryStream();
            await d.CopyToAsync(ms);
            Assert.Equal(f.Sha256, Hex(ms.ToArray()));
        }

        [Fact]
        public void The_multi_chunk_fixture_really_has_a_continuing_chunk_and_the_concat_one_a_dictionary_reset()
        {
            // 0xE0+ = dictionary reset, 0x80 = continue with no reset (control byte of the first and second chunks)
            var m = Get("multi-chunk").Stream;
            Assert.True(m[0] >= 0xE0);
            int second = 5 + 1 + (((m[3] << 8) | m[4]) + 1);
            Assert.Equal(0x80, m[second]);
            int resets = 0;
            var c = Get("concat/dict-reset").Stream;
            for (int i = 0; i < c.Length;)
            {
                if (c[i] >= 0xE0) resets++;
                if (c[i] == 0) break;
                i += 6 + (((c[i + 3] << 8) | c[i + 4]) + 1);
            }
            Assert.Equal(2, resets);
        }

        [Fact]
        public void Stored_chunks_with_and_without_a_dictionary_reset_are_copied()
        {
            var s = Cat(Raw(1, "hello"), Raw(2, " world"), Raw(2, "!"), new byte[] { 0 });
            Assert.Equal("hello world!", Encoding.ASCII.GetString(Decode(new byte[] { 0x16 }, s, -1)));
            Assert.Equal("hello world!", Encoding.ASCII.GetString(Decode(new byte[] { 0x16 }, s, 12)));
        }

        [Fact]
        public void A_stored_chunk_can_follow_and_precede_an_LZMA_chunk()
        {
            // a stored dictionary-reset chunk, then the LZMA chunks of a fixture would need a state reset, so test the reverse:
            // an LZMA chunk (dictionary reset) followed by a stored chunk that continues
            var f = Get("text/default");
            var lz = f.Stream.Take(f.Stream.Length - 1).ToArray();       // drop the end byte
            var s = Cat(lz, Raw(2, "TAIL"), new byte[] { 0 });
            var data = Decode(f.Props, s, -1);
            Assert.Equal(f.Length + 4, data.Length);
            Assert.EndsWith("TAIL", Encoding.ASCII.GetString(data));
        }

        [Fact]
        public void A_declared_size_smaller_than_the_data_is_an_integrity_error()
        {
            // 1.2.0 (D-508 F-1): this used to return the first bytes silently; the data is longer than declared, so it is damaged
            // or the caller's size is wrong, and either way must not look like success.
            var f = Get("words/default");
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, 1000));
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, 1));
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, f.Length - 1));
        }

        [Fact]
        public void A_declared_size_that_is_exact_needs_the_end_byte_to_follow()
        {
            var f = Get("words/default");
            Assert.Equal(f.Length, Decode(f.Props, f.Stream, f.Length).Length);
            var noEnd = f.Stream.Take(f.Stream.Length - 1).ToArray();
            Assert.Equal(0, f.Stream[f.Stream.Length - 1]);
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, noEnd, f.Length));
            var badEnd = (byte[])f.Stream.Clone(); badEnd[badEnd.Length - 1] = 0x01;
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, badEnd, f.Length));
        }

        [Fact]
        public void A_declared_size_of_zero_on_a_stream_that_holds_data_is_an_integrity_error()
        {
            // D-515 G-1: the check at the top of the read loop must also fire when the declared size is 0 and nothing was read yet.
            var f = Get("words/default");
            Assert.True(f.Length > 0);
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, 0));
            // a truly empty stream (just the end byte) with declared size 0 is fine; with no end byte it is cut short
            Assert.Empty(Decode(f.Props, new byte[] { 0 }, 0));
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, Array.Empty<byte>(), 0));
        }

        [Fact]
        public void Reading_exactly_the_declared_size_still_sees_a_bad_end()
        {
            // the check happens in the Read that produces the last byte, not in a later one (D-508 F-1/F-2)
            var f = Get("words/default");
            var badEnd = (byte[])f.Stream.Clone(); badEnd[badEnd.Length - 1] = 0x01;
            using var s = new Lzma2DecoderStream(new MemoryStream(badEnd), f.Props, f.Length);
            var buf = new byte[f.Length];
            Assert.Throws<ZipIntegrityException>(() => s.ReadExactly(buf, 0, buf.Length));
        }

        [Fact]
        public void A_chunk_that_runs_on_past_the_declared_size_is_an_integrity_error()
        {
            // a declared size that stops in the middle of an LZMA chunk, and in the middle of a stored chunk
            var f = Get("text/default");
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, f.Length / 2));
            Assert.Throws<ZipIntegrityException>(() => Decode(new byte[] { 0x16 }, Cat(Raw(1, "abcdef"), new byte[] { 0 }), 3));
        }

        [Fact]
        public void A_declared_size_larger_than_the_data_is_an_integrity_error()
        {
            var f = Get("text/default");
            Assert.Throws<ZipIntegrityException>(() => Decode(f.Props, f.Stream, f.Length + 5));
            Assert.Throws<ZipIntegrityException>(() => Decode(new byte[] { 0x16 }, Cat(Raw(1, "abc"), new byte[] { 0 }), 10));
        }

        [Fact]
        public void The_first_chunk_must_reset_the_dictionary()
        {
            Assert.Throws<ZipFormatException>(() => Decode(new byte[] { 0x16 }, Cat(Raw(2, "abc"), new byte[] { 0 }), -1));
            var f = Get("multi-chunk");
            var second = f.Stream.Skip(5 + 1 + (((f.Stream[3] << 8) | f.Stream[4]) + 1)).ToArray();    // starts at the 0x80 chunk
            Assert.Throws<ZipFormatException>(() => Decode(f.Props, second, -1));
        }

        [Fact]
        public void An_LZMA_chunk_right_after_a_stored_dictionary_reset_needs_properties()
        {
            var f = Get("multi-chunk");
            int second = 5 + 1 + (((f.Stream[3] << 8) | f.Stream[4]) + 1);
            var s = Cat(Raw(1, "abc"), f.Stream.Skip(second).ToArray());      // 0x80: continue, but no properties were ever set
            Assert.Throws<ZipFormatException>(() => Decode(f.Props, s, -1));
        }

        [Fact]
        public void An_invalid_control_byte_is_rejected()
        {
            Assert.Throws<ZipFormatException>(() => Decode(new byte[] { 0x16 }, new byte[] { 3, 0, 0, 0 }, -1));
        }

        [Fact]
        public void Bad_properties_are_rejected()
        {
            Assert.Throws<ZipFormatException>(() => new Lzma2DecoderStream(new MemoryStream(new byte[] { 0 }), new byte[] { 41 }));
            Assert.Throws<ArgumentException>(() => new Lzma2DecoderStream(new MemoryStream(new byte[] { 0 }), new byte[] { 1, 2 }));
            Assert.Throws<ArgumentNullException>(() => new Lzma2DecoderStream(null!, new byte[] { 1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Lzma2DecoderStream(new MemoryStream(new byte[] { 0 }), new byte[] { 1 }, -2));
        }

        [Fact]
        public void An_lc_plus_lp_above_4_is_rejected()
        {
            // an LZMA chunk with new properties byte 0x5D (lc=3 lp=0 pb=2 is fine); use lc=4 lp=1: 4 + 1*9 = 13
            var s = new byte[] { 0xE0, 0, 0, 0, 5, 13, 0, 0, 0, 0, 0, 0 };
            Assert.Throws<ZipFormatException>(() => Decode(new byte[] { 0x16 }, s, -1));
        }

        [Fact]
        public void Truncating_the_data_anywhere_is_a_clean_error()
        {
            var f = Get("text/default");
            for (int cut = 0; cut < f.Stream.Length; cut++)
            {
                var part = f.Stream.Take(cut).ToArray();
                var ex = Record.Exception(() => Decode(f.Props, part, -1));
                Assert.True(ex is ZipFormatException or ZipIntegrityException, $"cut {cut}: {ex}");
            }
        }

        [Fact]
        public void Flipping_any_byte_never_crashes()
        {
            var f = Get("words/lc2-lp2-pb2");
            var rnd = new Random(3);
            for (int t = 0; t < 400; t++)
            {
                var s = (byte[])f.Stream.Clone();
                s[rnd.Next(s.Length)] ^= (byte)(1 << rnd.Next(8));
                var ex = Record.Exception(() => Decode(f.Props, s, f.Length));
                Assert.True(ex is null or ZipFormatException or ZipIntegrityException or ZipLimitExceededException, $"{ex}");
            }
        }

        [Fact]
        public void A_wrong_chunk_size_in_the_header_is_caught()
        {
            var f = Get("text/default");
            var s = (byte[])f.Stream.Clone();
            s[2] += 1;                                // unpacked size one larger
            Assert.ThrowsAny<Exception>(() => Decode(f.Props, s, -1));
            s = (byte[])f.Stream.Clone();
            s[4] += 1;                                // packed size one larger (swallows the end byte)
            Assert.ThrowsAny<Exception>(() => Decode(f.Props, s, -1));
        }

        [Fact]
        public void The_output_and_dictionary_limits_apply()
        {
            var f = Get("words/default");
            Assert.Throws<ZipLimitExceededException>(() => Decode(f.Props, f.Stream, -1, new LzmaDecoderOptions { MaxOutputBytes = 100 }));
            Assert.Throws<ZipLimitExceededException>(() => Decode(new byte[] { 0x16 }, Cat(Raw(1, "abcd"), new byte[] { 0 }), -1, new LzmaDecoderOptions { MaxOutputBytes = 3 }));
            var e = Assert.Throws<ZipLimitExceededException>(() => new Lzma2DecoderStream(new MemoryStream(new byte[] { 0 }), new byte[] { 0x1E }, -1, new LzmaDecoderOptions { MaxDictionaryBytes = 1 << 20 }));
            Assert.Equal(ZipLimit.DictionaryBytes, e.Limit);
        }

        [Fact]
        public void A_huge_dictionary_costs_nothing_when_the_output_is_small()
        {
            var f = Get("text/default");
            var data = Decode(new byte[] { 0x28 }, f.Stream, f.Length, new LzmaDecoderOptions { MaxDictionaryBytes = 1 << 20 });   // property 40 = 4 GiB - 1
            Assert.Equal(f.Sha256, Hex(data));
        }

        [Fact]
        public void Dispose_closes_the_input_unless_told_not_to()
        {
            var f = Get("text/default");
            var ms = new MemoryStream(f.Stream);
            new Lzma2DecoderStream(ms, f.Props, f.Length).Dispose();
            Assert.False(ms.CanRead);
            var ms2 = new MemoryStream(f.Stream);
            var d = new Lzma2DecoderStream(ms2, f.Props, f.Length, new LzmaDecoderOptions { LeaveOpen = true });
            d.Dispose();
            Assert.True(ms2.CanRead);
            Assert.Throws<ObjectDisposedException>(() => d.Read(new byte[1], 0, 1));
        }

        [Fact]
        public void The_stream_is_forward_only()
        {
            var f = Get("text/default");
            using var d = new Lzma2DecoderStream(new MemoryStream(f.Stream), f.Props, f.Length);
            Assert.True(d.CanRead); Assert.False(d.CanSeek); Assert.False(d.CanWrite);
            Assert.Throws<NotSupportedException>(() => d.Length);
            Assert.Throws<NotSupportedException>(() => d.Seek(0, SeekOrigin.Begin));
            Assert.Throws<NotSupportedException>(() => d.Write(new byte[1], 0, 1));
        }
    }
}
