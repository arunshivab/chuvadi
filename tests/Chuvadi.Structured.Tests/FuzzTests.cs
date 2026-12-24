using System.Diagnostics;
using Chuvadi.Structured.Reports;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

/// <summary>
/// Seeded mutation fuzzing: every input must give a result or a documented exception
/// (<see cref="StructuredFormatException"/> and its subclass), and no input may take long.
/// </summary>
public class FuzzTests
{
    private static readonly byte[][] Seeds =
    {
        Utf8(DmarcRfc7489), Utf8(DmarcV2), Utf8(TlsRpt), Gzip(Utf8(DmarcV2)), ZipOf(("r.xml", Utf8(DmarcRfc7489))),
        Utf8("<?xml version=\"1.0\"?><a b='c'><![CDATA[x]]><!--y--><?z w?></a>"),
        Utf8("{\"a\":[1,2.5e3,true,false,null,\"s\\u00e9\"],\"b\":{}}"),
    };

    [Theory]
    [InlineData(1, 3000)]
    [InlineData(2, 3000)]
    public void Mutated_inputs_only_throw_documented_exceptions(int seed, int count)
    {
        var rnd = new Random(seed);
        var limits = new StructuredReadLimits { MaxInputBytes = 1 << 20, MaxDecompressedBytes = 4 << 20 };
        var slowest = TimeSpan.Zero;
        for (int i = 0; i < count; i++)
        {
            byte[] input = Mutate(Seeds[rnd.Next(Seeds.Length)], rnd);
            foreach (int kind in new[] { 0, 1, 2, 3 })
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    switch (kind)
                    {
                        case 0: StructuredReader.ReadXml(input, limits); break;
                        case 1: StructuredReader.ReadJson(input, limits).Dispose(); break;
                        case 2: foreach (StructuredWarning w in MailReports.ReadDmarcAggregate(input, limits).Warnings) _ = w.ToString(); break; // D-507
                        case 3:
                        {
                            TlsReport t = MailReports.ReadTlsReport(input, limits);
                            foreach (StructuredWarning w in t.Warnings) _ = w.ToString(); // D-507
                            _ = t.Json.GetRawText();
                            break;
                        }
                    }
                }
                catch (StructuredFormatException) { }
                catch (Exception ex)
                {
                    Assert.Fail($"Input {i} (seed {seed}, reader {kind}) threw {ex.GetType()}: {ex.Message}\n{Convert.ToBase64String(input)}");
                }
                // wall-clock: reports the slowest input, no pass or fail
                if (sw.Elapsed > slowest) slowest = sw.Elapsed;
            }
        }
        Assert.True(slowest < TimeSpan.FromSeconds(5), $"slowest input took {slowest}");
    }

    /// <summary>Long run on demand (CHUVADI_FUZZ_LONG=1): 8 seeds × 25,000 inputs. Not part of the normal run.</summary>
    [Fact]
    public void Long_run_on_demand()
    {
        if (Environment.GetEnvironmentVariable("CHUVADI_FUZZ_LONG") != "1") return;
        for (int seed = 100; seed < 108; seed++) Mutated_inputs_only_throw_documented_exceptions(seed, 25_000);
    }

    internal static byte[] Mutate(byte[] seed, Random rnd)
    {
        var b = new List<byte>(seed);
        int edits = 1 + rnd.Next(8);
        for (int e = 0; e < edits && b.Count > 0; e++)
        {
            int at = rnd.Next(b.Count);
            switch (rnd.Next(6))
            {
                case 0: b[at] = (byte)rnd.Next(256); break;
                case 1: b.RemoveAt(at); break;
                case 2: b.Insert(at, (byte)rnd.Next(256)); break;
                case 3: b.InsertRange(at, Enumerable.Repeat(b[at], rnd.Next(1, 64))); break;
                case 4: { int len = Math.Min(b.Count - at, rnd.Next(1, 32)); b.InsertRange(rnd.Next(b.Count), b.GetRange(at, len)); break; }
                case 5: b.RemoveRange(at, Math.Min(b.Count - at, rnd.Next(1, 32))); break;
            }
        }
        return b.ToArray();
    }
}
