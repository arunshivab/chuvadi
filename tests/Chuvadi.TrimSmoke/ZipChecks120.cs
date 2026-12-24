using System;
using System.IO;
using System.Text;
using Chuvadi.Zip;
using Chuvadi.Zip.Compression;
using Chuvadi.Zip.SevenZip;

// Chuvadi.Zip 1.2.0 and Chuvadi.Zip.SevenZip 0.2.0 in the trim and NativeAOT smoke app: the bzip2 decoder (a .bz2 stream and a zip
// entry with method 12), Deflate64 (a zip entry with method 9), the LZMA2 decoder (raw chunk stream), and a 7z whose header is
// packed with LZMA2 behind a small SFX stub. Everything is embedded and small (made with Python's bz2, lzma, inflate64 and py7zr);
// nothing is written to disk.
internal static class ZipChecks120
{
    private const string Bz2 = "QlpoOTFBWSZTWVGDCy8AACmZgEAAEAAuassAIABAUqoxNkjyhTAAHRdlwXstlgui+FktFovC+louS0WCwXoslsv4u5IpwoSCjBhZeA==";
    private const string Lzma2Raw = "4AD7ABxdADGaCxJFQNnzHqhu/PUD0cQou93I25fBoU2YIAAA";
    private const string ZipBz2 = "UEsDBBQAAAAMAAAAIQD9joKCTAAAAPwAAAAFAAAAYi50eHRCWmg5MUFZJlNZUYMLLwAAKZmAQAAQAC5qywAgAEBSqjE2SPKFMAAdF2XBey2WC6L4WS0Wi8L6Wi5LRYLBeiyWy/i7kinChIKMGFl4UEsBAhQAFAAAAAwAAAAhAP2OgoJMAAAA/AAAAAUAAAAAAAAAAAAAAAAAAAAAAGIudHh0UEsFBgAAAAABAAEAMwAAAG8AAAAAAA==";
    private const string ZipDeflate64 = "UEsDBBQAAAAJAAAAIQD9joKCkQAAAPwAAAAFAAAAZC50eHQFwYEJAEAEBdBV/gw2EsolUWL+e098j/WhnccIkxUG8T3Wh3YeI0xWGMT3WB/aeYwwWWEQ32N9aOcxwmSFQXyP9aGdxwiTFQbxPdaHdh4jTFYYxPdYH9p5jDBZYRDfY31o5zHCZIVBfI/1oZ3HCJMVBvE91od2HiNMVhjE91gf2nmMMFlhEN9jfWjnMcJkheEDUEsBAhQAFAAAAAkAAAAhAP2OgoKRAAAA/AAAAAUAAAAAAAAAAAAAAAAAAAAAAGQudHh0UEsFBgAAAAABAAEAMwAAALQAAAAAAA==";
    private const string SevenZipLzma2Header = "N3q8ryccAASxk2OIdQAAAAAAAAAUAAAAAAAAAMjgceoBABRoZWxsbyA3eiBsem1hMiBzbW9rZQoA4ABWAFRdAACBMweuD8+SbmAP1GpefeXX3jQ80nbLYhenguGS9S7WIqMQAN3P+w1+jx6UWwC2cBo/eOFPmZGTEkFAVwWMY0w1R8/xpm8mtEYXlS/ERtsIoAAAAAAXBhkBCVwABwsBAAEhIQEYDFcAAA==";

    private static readonly string Text = string.Concat(System.Linq.Enumerable.Repeat("chuvadi phase2 smoke ", 12));

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Zip 1.2: " + what);
    }

    public static string Run()
    {
        Bzip2();
        Lzma2();
        ZipEntry(ZipBz2, "b.txt", 12);
        ZipEntry(ZipDeflate64, "d.txt", 9);
        int sevenEntries = SevenLzma2Sfx();
        return "zip 1.2 bzip2+lzma2+deflate64, 7z lzma2+sfx " + sevenEntries;
    }

    private static void Bzip2()
    {
        byte[] bz = Convert.FromBase64String(Bz2);
        Require(Encoding.ASCII.GetString(BZip2Reader.ReadAllBytes(bz)) == Text, "bzip2 decodes");
        bz[bz.Length - 3] ^= 0x10;
        bool refused = false;
        try { BZip2Reader.ReadAllBytes(bz); } catch (ZipFormatException) { refused = true; }
        Require(refused, "bzip2 damage refused");
    }

    private static void Lzma2()
    {
        using var s = new Lzma2DecoderStream(new MemoryStream(Convert.FromBase64String(Lzma2Raw)), new byte[] { 0x16 }, Text.Length);
        var ms = new MemoryStream();
        s.CopyTo(ms);
        Require(Encoding.ASCII.GetString(ms.ToArray()) == Text, "LZMA2 decodes");
    }

    private static void ZipEntry(string base64, string name, int method)
    {
        using var r = ZipReader.Open(Convert.FromBase64String(base64));
        var e = r.FindEntry(name);
        Require(e is not null && e.RawMethod == method && e.IsSupported, "method " + method + " entry listed as supported");
        Require(r.ReadAllText(e!) == Text, "method " + method + " entry decodes");
        r.Verify();
    }

    private static int SevenLzma2Sfx()
    {
        byte[] plain = Convert.FromBase64String(SevenZipLzma2Header);
        Require(SevenZipReader.TryOpen(plain, out var r0) == ArchiveListStatus.Ok && r0!.Entries.Count > 0, "7z with an LZMA2 header listed");
        var stub = new byte[3000];
        for (int i = 0; i < stub.Length; i++) stub[i] = (byte)(i * 31 + 7);
        var sfx = new byte[stub.Length + plain.Length];
        stub.CopyTo(sfx, 0); plain.CopyTo(sfx, stub.Length);
        Require(SevenZipReader.TryOpen(sfx, out _) != ArchiveListStatus.Ok, "SFX not scanned by default");
        Require(SevenZipReader.TryOpen(sfx, out var r, new SevenZipReaderOptions { SfxScanBytes = 8192 }) == ArchiveListStatus.Ok, "7z behind an SFX stub listed");
        Require(r!.ArchiveOffset == stub.Length && r.Count == r0!.Count, "SFX offset and entry count");
        return r.Count;
    }
}
