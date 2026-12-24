using System.Diagnostics;
using System.Text;
using Chuvadi.Mail.Mapi.Internal;
using Chuvadi.Mail.Mapi.Tests.TestSupport;
using static Chuvadi.Mail.Mapi.Tests.TestSupport.TnefBuilder;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// Seeded mutation fuzzing (no third-party fuzzer). Each case mutates a valid file and reads everything the public
/// API offers. The properties checked: only <see cref="MapiFormatException"/> (and its subclasses) escapes, and the
/// memory allocated per case stays under a fixed ceiling. CI runs a fixed number of cases; set
/// CHUVADI_FUZZ_SECONDS for longer runs on a developer machine. A failing case prints its seed so it can be replayed.
/// </summary>
public class FuzzTests
{
    private const long AllocationCeiling = 64L * 1024 * 1024;

    private static readonly Guid IidMessage = new("00020307-0000-0000-C000-000000000046");

    private static IEnumerable<byte[]> TnefSeeds()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "TestData");
        foreach (var f in Directory.GetFiles(dir, "*.tnef"))
            yield return File.ReadAllBytes(f);
        byte[] inner = new TnefBuilder().MessageProps(Prop.Unicode(0x0037, "inner"), Prop.Binary(0x1013, Encoding.ASCII.GetBytes("<p>hi</p>"))).ToArray();
        yield return new TnefBuilder()
            .MessageString(TnefBuilder.Subject, "fuzz seed")
            .Message(TnefBuilder.From, Trp("Name Example", "SMTP:name@example.org"))
            .Message(TnefBuilder.DateSent, Dtr(new DateTime(2026, 1, 2, 3, 4, 5)))
            .MessageProps(Prop.Unicode(0x0037, "subject"), Prop.MultiUnicode(0x6800, "a", "bb"), Prop.MultiInt32(0x6801, 1, 2),
                Prop.NamedString(new Guid("00020329-0000-0000-C000-000000000046"), "Keywords", Prop.Int32(0, 5)),
                Prop.Binary(0x1009, LzfuEncoder.Compress(Encoding.ASCII.GetBytes("{\\rtf1\\ansi hello hello hello}"))))
            .Recipients(new[] { Prop.Unicode(0x3001, "R"), Prop.Int32(0x0C15, 1) })
            .BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 1), Prop.Unicode(0x3707, "a.txt"), Prop.Binary(0x3701, new byte[300]))
            .BeginAttachment()
            .AttachmentProps(Prop.Int32(0x3705, 5), Prop.Object(0x3701, IidMessage, inner))
            .ToArray();
        // D-505: non-zero padding, an unreadable old-style date, a mapped old-style class, duplicates, trailing bytes.
        var dirty = Prop.Binary(0x3FFE, new byte[] { 1, 2, 3 });
        dirty.PadFill = 0xAB;
        byte[] badDate = Dtr(new DateTime(2026, 1, 2, 3, 4, 5));
        badDate[2] = 13;
        yield return new TnefBuilder().MessageString(TnefBuilder.MessageClass, "IPM.Microsoft Mail.Note").Message(TnefBuilder.DateSent, badDate)
            .MessageProps(dirty, Prop.Int32(0x0017, 1), Prop.Int32(0x0017, 2)).Raw(new byte[] { 1, 2, 3 }).ToArray();
    }

    [Fact]
    public void Tnef_mutations_only_throw_format_exceptions_and_stay_bounded()
    {
        var seeds = TnefSeeds().ToArray();
        Run("tnef", seeds, defaultCases: 6_000, data => ExerciseMessage(data));
    }

    private static IEnumerable<byte[]> MsgSeeds()
    {
        var b = new MsgBuilder()
            .Unicode(0x001A, "IPM.Note").Unicode(0x0037, "fuzz seed").Int32(0x3FDE, 65001)
            .Binary(0x1013, Encoding.UTF8.GetBytes("<p>hello</p>"))
            .Binary(0x1009, LzfuEncoder.Compress(Encoding.ASCII.GetBytes("{\\rtf1\\ansi hello hello}")))
            .MultiUnicode(0x6800, "a", "bb").MultiBinary(0x6801, new byte[] { 1 }).MultiInt32(0x6802, 1, 2);
        ushort named = b.Name(MsgBuilder.PsPublicStrings, name: "Keywords");
        b.Unicode(named, "k");
        b.Recipients.Add(new MsgBuilder().Unicode(0x3001, "R").Int32(0x0C15, 1));
        var a1 = new MsgBuilder.Attachment();
        a1.Props.Int32(0x3705, 1).Unicode(0x3707, "a.bin").Binary(0x3701, new byte[5000]);
        b.Attachments.Add(a1);
        var a2 = new MsgBuilder.Attachment { Embedded = new MsgBuilder().Unicode(0x0037, "inner") };
        a2.Props.Int32(0x3705, 5);
        b.Attachments.Add(a2);
        var a3 = new MsgBuilder.Attachment { CustomStorage = new() { MsgBuilder.Node("\u0001Ole", new byte[] { 1, 2 }) } };
        a3.Props.Int32(0x3705, 6);
        b.Attachments.Add(a3);
        yield return b.ToArray();
        yield return new MsgBuilder().Int32(0x3FFD, 932).String8(0x0037, "件名", 932).ToArray();
        // D-437, R1: 8-bit strings stored with their own NUL, the entry giving the stream's size.
        yield return new MsgBuilder().Stream(0x001A, 0x001E, Encoding.Latin1.GetBytes("IPM.Note\0"), declaredSize: 9)
                                     .Stream(0x0E04, 0x001E, Encoding.Latin1.GetBytes("To\0"), declaredSize: 3).ToArray();
        // D-505: an unreferenced stream, an object storage property, dirty reserved bytes, a duplicate, a wrong count.
        var d = new MsgBuilder().Unicode(0x0037, "s").Int32(0x0017, 1).Int32(0x0017, 2)
            .Fixed(0x0E07, 0x0003, new byte[] { 1, 0, 0, 0, 9, 9, 9, 9 }).Fixed(0x6789, 0x000D, BitConverter.GetBytes(0xFFFFFFFFu));
        d.ExtraNodes.Add(MsgBuilder.Node("Olk10SideProps_0001", new byte[] { 1, 2, 3, 4 }));
        d.ExtraNodes.Add(MsgBuilder.Storage("__substg1.0_6789000D",
            new List<Chuvadi.Internal.Crypto.CfbContainer.Node> { MsgBuilder.Node("Contents", new byte[] { 5, 6 }) }));
        d.PatchHeader = h => { h[0] = 1; h[16] = 4; };
        yield return d.ToArray();
    }

    [Fact]
    public void Msg_mutations_only_throw_format_exceptions_and_stay_bounded()
    {
        var seeds = MsgSeeds().ToArray();
        Run("msg", seeds, defaultCases: 4_000, data => ExerciseMessage(data));
    }

    [Fact]
    public void Compressed_rtf_mutations_only_throw_format_exceptions_and_stay_bounded()
    {
        var rng = new Random(7);
        var seeds = new List<byte[]>
        {
            Convert.FromHexString("2D0000002B0000004C5A4675F1C5C7A703000A007263706731323542320AF32068656C090020627705B06C647D0A800FA0"),
        };
        for (int i = 0; i < 4; i++)
        {
            var sb = new StringBuilder("{\\rtf1\\ansi ");
            for (int j = 0; j < 200 * (i + 1); j++) sb.Append(rng.Next(3) == 0 ? "\\par " : ((char)rng.Next(32, 127)).ToString());
            seeds.Add(LzfuEncoder.Compress(Encoding.ASCII.GetBytes(sb.ToString())));
        }
        // Verification off for half the cases, so the decompressor itself sees mutated data (not just the CRC check).
        int n = 0;
        Run("lzfu", seeds.ToArray(), defaultCases: 20_000, data =>
            CompressedRtf.Decompress(data, new MapiReaderOptions { VerifyRtfCrc = (n++ & 1) == 0 }, null, default));
    }

    [Fact]
    public void Rtf_deencapsulation_mutations_only_throw_format_exceptions_and_stay_bounded()
    {
        var seeds = new List<byte[]>
        {
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "spec-oxrtfex-3.1.rtf")),
            Encoding.Latin1.GetBytes("{\\rtf1\\ansi\\ansicpg1251\\fromhtml1\\deff0{\\fonttbl{\\f0 A;}{\\f1\\fcharset128 B;}{\\f2\\cpg950 C;}}"
                + "{\\*\\htmltag64 <p>}\\htmlrtf {\\f1 \\'82\\'a0}\\htmlrtf0 \\uc2\\u8364\\'80\\'80{\\*\\mhtmltag x}\\bin3 abc\\par\\tab\\~\\_\\-\\{\\}\\\\\\plain\\f2 \\'a4\\'40{\\*\\htmltag72 </p>}}"),
            Encoding.Latin1.GetBytes("{\\rtf1\\ansi\\fromtext \\deff0{\\fonttbl{\\f0\\fcharset204 A;}}\\pard\\plain Line\\'e0\\par\\line x\\tab y\\u-3?{\\pict 0102}\\lquote\\emdash}"),
            // D-505: fields, text destinations, joiners, breaks, a charset without a code page, a truncated end.
            Encoding.Latin1.GetBytes("{\\rtf1\\fromtext {\\fonttbl{\\f1\\fcharset2 S;}}{\\field{\\*\\fldinst {HYPERLINK \"x\\\\y\" \\u8364?}}{\\fldrslt r}}"
                + "{\\header h}{\\*\\annotation a}{\\*\\shppict{\\pict 00}}{\\object{\\*\\objdata 01}}a\\zwj b\\zwnj\\rtlmark\\page\\cell\\f1 \\'61\\bin2 zz{\\u-10179?"),
        };
        // Both readings for every input, so the HTML path also sees "\fromtext" files and the reverse.
        int n = 0;
        Run("rtf-deencapsulation", seeds.ToArray(), defaultCases: 20_000, data =>
        {
            var o = new MapiReaderOptions();
            RtfDeencapsulator.Detect(data, o, null, default);
            RtfDeencapsulator.Extract(data, (n++ & 1) == 0, o, null, default, new List<MapiWarning>());
        });
    }

    private static void ExerciseMessage(byte[] data)
    {
        using var m = MapiMessage.Open(data, new MapiReaderOptions { VerifyTnefChecksums = false, VerifyRtfCrc = false });
        Touch(m, 0);
    }

    private static void Touch(MapiMessage m, int depth)
    {
        _ = m.Subject; _ = m.From?.ToString(); _ = m.Recipients.Count;
        foreach (var p in m.Properties) { p.GetValue(); p.GetRawElements(); }
        m.GetTextBody(); m.GetHtmlBody(); m.GetRtfBody(); m.GetHtmlFromRtf(); m.GetTextFromRtf();
        // D-505: the warnings paths and the listings of what the model has no slot for.
        foreach (var w in m.Warnings) _ = w.ToString();
        m.GetRtfBody(out _); m.GetHtmlFromRtf(out _); m.GetTextFromRtf(out _);
        _ = m.TrailingDataOffset; _ = m.StoredRecipientCount; _ = m.NonZeroReservedCount;
        if (m.GetStorageEntries() is { } entries)
            foreach (var e in entries) if (!e.IsStorage) e.ReadAllBytes();
        foreach (var p in m.Properties)
            if (p.GetObjectStorageEntries() is { } objects)
                foreach (var e in objects) if (!e.IsStorage) e.ReadAllBytes();
        foreach (var r in m.Recipients) foreach (var p in r.Properties) p.GetValue();
        foreach (var a in m.Attachments)
        {
            foreach (var p in a.Properties) p.GetValue();
            if (a.Kind == MapiAttachmentKind.EmbeddedMessage)
            {
                try { if (depth < 4) Touch(a.OpenEmbeddedMessage(), depth + 1); }
                catch (InvalidOperationException) { }
            }
            else if (a.Kind == MapiAttachmentKind.OleStorage)
            {
                try { foreach (var e in a.GetOleStorageEntries()) if (!e.IsStorage) e.ReadAllBytes(); }
                catch (InvalidOperationException) { }
            }
            else if (a.DataLength is not null)
                a.ReadAllBytes();
        }
    }

    private static void Run(string name, byte[][] seeds, int defaultCases, Action<byte[]> target)
    {
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out int s) ? s : 0;
        var clock = Stopwatch.StartNew();
        int cases = 0;
        int baseSeed = 20261127;
        // CHUVADI_FUZZ_REPLAY=<seed> runs that one case (the seed printed by a failure).
        if (int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_REPLAY"), out int replay))
        {
            seconds = 0;
            defaultCases = 1;
            baseSeed = replay;
        }
        // wall-clock: fuzz time budget
        while (seconds > 0 ? clock.Elapsed.TotalSeconds < seconds : cases < defaultCases)
        {
            int seed = baseSeed + cases++;
            var rng = new Random(seed);
            byte[] input = Mutate(seeds[rng.Next(seeds.Length)], seeds, rng);
            long before = GC.GetAllocatedBytesForCurrentThread();
            try
            {
                target(input);
            }
            catch (MapiFormatException)
            {
                // expected for most mutations
            }
            catch (Exception ex)
            {
                Assert.Fail($"{name} seed {seed}: {ex}\ninput: {Convert.ToHexString(input)}");
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(allocated < AllocationCeiling + 16L * input.Length,
                $"{name} seed {seed}: allocated {allocated} bytes for a {input.Length}-byte input");
        }
    }

    private static byte[] Mutate(byte[] seed, byte[][] all, Random rng)
    {
        var b = seed.ToList();
        int ops = 1 + rng.Next(4);
        for (int i = 0; i < ops && b.Count > 0; i++)
        {
            int at = rng.Next(b.Count);
            switch (rng.Next(8))
            {
                case 0: b[at] ^= (byte)(1 << rng.Next(8)); break;                          // bit flip
                case 1: b[at] = (byte)rng.Next(256); break;                                  // random byte
                case 2: b[at] = new byte[] { 0x00, 0xFF, 0x7F, 0x80 }[rng.Next(4)]; break;   // interesting byte
                case 3:                                                                        // interesting 32-bit value
                {
                    uint v = new uint[] { 0, 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 0xFFFF, 0x10000 }[rng.Next(7)];
                    for (int k = 0; k < 4 && at + k < b.Count; k++) b[at + k] = (byte)(v >> (8 * k));
                    break;
                }
                case 4: b.RemoveRange(at, Math.Min(b.Count - at, 1 + rng.Next(16))); break;  // delete a run
                case 5: b.InsertRange(at, Enumerable.Repeat((byte)rng.Next(256), 1 + rng.Next(16))); break; // insert a run
                case 6: b.RemoveRange(at, b.Count - at); break;                                // truncate
                case 7:                                                                        // splice from another seed
                {
                    byte[] other = all[rng.Next(all.Length)];
                    int from = rng.Next(other.Length);
                    int len = Math.Min(other.Length - from, 1 + rng.Next(64));
                    b.InsertRange(at, other.Skip(from).Take(len));
                    break;
                }
            }
        }
        return b.ToArray();
    }
}
