using System.Buffers.Binary;
using System.Diagnostics;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// Seeded mutation fuzzing of <see cref="CfbReader"/>. Property: for any input only <see cref="CfbFormatException"/>
/// (or its limit subtype) escapes, and memory and time stay under fixed ceilings, while reading every stream whole.
/// The time box is 20 s per run; set CHUVADI_FUZZ_SECONDS for longer runs on Arun's PC. A failing seed is printed,
/// to be saved as a regression case.
/// </summary>
public class CfbFuzzTests
{
    private static readonly uint[] Interesting =
    {
        0, 1, 2, 3, 7, 8, 63, 64, 100, 127, 128, 511, 512, 4095, 4096, 0x7FFFFFFF, 0x80000000,
        0xFFFFFFFA, 0xFFFFFFFB, 0xFFFFFFFC, 0xFFFFFFFD, 0xFFFFFFFE, 0xFFFFFFFF,
    };

    private static List<byte[]> Corpus()
    {
        var list = new List<byte[]>();
        foreach (var v in new[] { 3, 4 })
        {
            var b = new CfbTestBuilder { Version = v, ReverseStreamSectors = v == 4 };
            b.Stream("WordDocument", CfbTestBuilder.Pattern(6000, 1));
            b.Stream("1Table", CfbTestBuilder.Pattern(1500, 2));
            b.Stream("\u0005SummaryInformation", CfbTestBuilder.Pattern(200, 3));
            b.Stream("ObjectPool/_1234/\u0001Ole", CfbTestBuilder.Pattern(20, 4));
            b.Stream("ObjectPool/_1234/CONTENTS", CfbTestBuilder.Pattern(5000, 5));
            b.Storage("empty");
            list.Add(b.Build().Bytes);
        }
        var d = new CfbTestBuilder { Version = 4, MinFatSectors = 111 };
        d.Stream("x", CfbTestBuilder.Pattern(9000, 6));
        list.Add(d.Build().Bytes);
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(300, 7) },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = CfbTestBuilder.Pattern(9000, 8) },
        });
        list.Add(ms.ToArray());
        return list;
    }

    private static byte[] Mutate(byte[] src, Random rnd, List<byte[]> corpus)
    {
        var b = (byte[])src.Clone();
        int ops = rnd.Next(1, 6);
        for (int o = 0; o < ops; o++)
        {
            switch (rnd.Next(7))
            {
                case 0: // bit flips
                    for (int i = rnd.Next(1, 8); i > 0; i--) b[rnd.Next(b.Length)] ^= (byte)(1 << rnd.Next(8));
                    break;
                case 1: // an interesting 32-bit value at an aligned offset (FAT entries, directory links, sizes)
                {
                    int off = rnd.Next(b.Length / 4) * 4;
                    BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(off), Interesting[rnd.Next(Interesting.Length)]);
                    break;
                }
                case 2: // a small sector number
                {
                    int off = rnd.Next(b.Length / 4) * 4;
                    BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(off), (uint)rnd.Next(64));
                    break;
                }
                case 3: // truncate
                    b = b.AsSpan(0, rnd.Next(Math.Min(b.Length, 520), b.Length + 1)).ToArray();
                    break;
                case 4: // a byte run
                {
                    int off = rnd.Next(b.Length);
                    int len = Math.Min(rnd.Next(1, 64), b.Length - off);
                    b.AsSpan(off, len).Fill((byte)rnd.Next(256));
                    break;
                }
                case 5: // splice a sector from another corpus file
                {
                    var other = corpus[rnd.Next(corpus.Count)];
                    int len = Math.Min(512, Math.Min(other.Length, b.Length));
                    other.AsSpan(rnd.Next(other.Length - len + 1), len).CopyTo(b.AsSpan(rnd.Next(b.Length - len + 1)));
                    break;
                }
                default: // a directory field: size or link in some 128-byte slot
                {
                    int slot = rnd.Next(b.Length / 128);
                    int field = new[] { 64, 66, 68, 72, 76, 116, 120, 124 }[rnd.Next(8)];
                    int off = slot * 128 + field;
                    if (off + 4 <= b.Length)
                        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(off), Interesting[rnd.Next(Interesting.Length)]);
                    break;
                }
            }
        }
        return b;
    }

    private static void Exercise(byte[] input)
    {
        try
        {
            using var r = CfbReader.Open(input);
            foreach (var e in r.Entries)
            {
                if (!e.IsStream) continue;
                var all = r.ReadAll(e);
                Assert.Equal(e.Size, all.Length);
                using var s = r.OpenStream(e);
                s.Seek(e.Size / 2, SeekOrigin.Begin);
                s.CopyTo(Stream.Null);
            }
            Assert.True(r.TotalBytesRead <= 4L * input.Length);
        }
        catch (CfbFormatException)
        {
        }
    }

    [Fact]
    public void MutatedFilesOnlyRaiseFormatErrors_WithinMemoryAndTime()
    {
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? s : 20;
        var corpus = Corpus();
        foreach (var c in corpus) Exercise(c);
        var sw = Stopwatch.StartNew();
        int seed = Environment.TickCount;
        long cases = 0;
        long worstAlloc = 0;
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            int caseSeed = seed + (int)cases;
            var rnd = new Random(caseSeed);
            var input = Mutate(corpus[rnd.Next(corpus.Count)], rnd, corpus);
            long before = GC.GetAllocatedBytesForCurrentThread();
            var t = CpuWatch.StartNew();
            try
            {
                Exercise(input);
            }
            catch (Exception ex)
            {
                Assert.Fail("Seed " + caseSeed + ": " + ex);
            }
            long alloc = GC.GetAllocatedBytesForCurrentThread() - before;
            worstAlloc = Math.Max(worstAlloc, alloc);
            // Structure is bounded by the file and stream data is not aliased, so allocation stays a small multiple of the input.
            Assert.True(alloc < 16L * input.Length + (1 << 20), "Seed " + caseSeed + ": allocated " + alloc + " for " + input.Length + " bytes");
            Assert.True(t.ElapsedMilliseconds < 2000, "Seed " + caseSeed + ": took " + t.ElapsedMilliseconds + " ms");
            cases++;
        }
        Assert.True(cases > 100, "only " + cases + " cases ran");
    }

    [Fact]
    public void RandomBytesAfterAValidHeader()
    {
        var header = Corpus()[0].AsSpan(0, 512).ToArray();
        var rnd = new Random(12345);
        for (int i = 0; i < 2000; i++)
        {
            var b = new byte[512 + rnd.Next(0, 8192)];
            rnd.NextBytes(b);
            header.CopyTo(b, 0);
            Exercise(b);
        }
    }
}
