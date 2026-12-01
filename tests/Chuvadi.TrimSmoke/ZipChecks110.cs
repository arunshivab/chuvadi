using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Chuvadi.Zip;
using Chuvadi.Zip.Rar;
using Chuvadi.Zip.SevenZip;

// Chuvadi.Zip 1.1.0, Chuvadi.Zip.SevenZip 0.1.0 and Chuvadi.Zip.Rar 0.1.0 in the trim and NativeAOT smoke app: the LZMA decoder
// (a zip entry with method 14), gzip, a .tar.gz built in memory and read through TarArchiveReader (Auto detection and the
// non-seekable path), ArchivePathSafety, the all-or-nothing extraction plan, and the 7z and RAR 5 listers. Everything is built
// in memory or from a small embedded archive; nothing leaves the temp folder.
internal static class ZipChecks110
{
    // A zip with one LZMA entry (method 14), made by Python's zipfile: "chuvadi lzma smoke " x 12.
    private const string LzmaZip = "UEsDBD8AAgAOAJO2fl2E2lFnKQAAAOQAAAAJAAAAc21va2UudHh0CQQFAF0AAIAAADGaCxJFQNnzHqC0wi7seVJ/zpJ2KmliOi33//5nIABQSwECPwM/AAIADgCTtn5dhNpRZykAAADkAAAACQAAAAAAAAAAAAAAgAEAAAAAc21va2UudHh0UEsFBgAAAAABAAEANwAAAFAAAAAAAA==";
    // A 7z made by py7zr whose header was re-packed with LZMA (py7zr itself writes LZMA2 headers): s7, s7/a.txt, s7/d, s7/d/b.txt.
    private const string SevenZip = "N3q8ryccAARArhORlgAAAAAAAAAhAAAAAAAAAHQjUdbgACMAE10AMJsKZySO8fXn+TGE6jaIhFiAAAAAAIEzB64Pz7XvEA/Ual595dfdm+avUngQuAjG0vQsrNM5R/LjRJb5WnRlPEer1JzUzPIXAv9Nj5St4NoftqzTiUfTknfCZVa+dEFueUP5NXaAa8bqaifTwkpa+UQL1nLb+eekFJFzstMC72c9+dNg/LRq/aGYH/2tg0AXBhsBCXsABwsBAAEjAwEBBV0AAAEADICtCgEIXbtdAAA=";

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Zip 1.1: " + what);
    }

    private sealed class NoSeek : Stream
    {
        private readonly Stream _s;
        public NoSeek(Stream s) { _s = s; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] b, int o, int c) => _s.Read(b, o, c);
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin so) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    public static string Run()
    {
        Lzma();
        Gzip();
        int tarEntries = TarGz();
        Paths();
        Extraction();
        int sevenEntries = Seven();
        int rarEntries = Rar();
        return "zip 1.1 lzma+gzip+tar.gz, 7z " + sevenEntries + ", rar " + rarEntries + ", tar " + tarEntries;
    }

    private static void Lzma()
    {
        using var r = ZipReader.Open(Convert.FromBase64String(LzmaZip));
        var e = r.FindEntry("smoke.txt");
        Require(e is not null, "LZMA entry listed");
        Require(r.ReadAllText(e!) == string.Concat(System.Linq.Enumerable.Repeat("chuvadi lzma smoke ", 12)), "LZMA entry decodes");
        r.Verify();
    }

    private static byte[] Gz(byte[] data)
    {
        var ms = new MemoryStream();
        using (var g = new GZipStream(ms, CompressionLevel.Optimal, true)) g.Write(data, 0, data.Length);
        return ms.ToArray();
    }

    private static void Gzip()
    {
        var text = Encoding.ASCII.GetBytes(new string('g', 3000));
        var gz = Gz(text);
        Require(GzipReader.ReadAllBytes(gz).AsSpan().SequenceEqual(text), "gzip round trip");
        using (var s = GzipReader.OpenRead(new NoSeek(new MemoryStream(gz)))) { var buf = new byte[4000]; Require(s.ReadAtLeast(buf, 3000, false) == 3000, "gzip stream"); }
        var cut = gz.AsSpan(0, gz.Length - 5).ToArray();
        try { GzipReader.ReadAllBytes(cut); throw new InvalidOperationException("Zip 1.1: truncated gzip accepted"); }
        catch (ZipIntegrityException) { }
        try { GzipReader.ReadAllBytes(gz, new GzipReaderOptions { Limits = new ZipExtractionLimits { MaxEntryBytes = 100 } }); throw new InvalidOperationException("Zip 1.1: gzip limit ignored"); }
        catch (ZipLimitExceededException) { }
    }

    private static byte[] TarHeader(string name, long size)
    {
        var h = new byte[512];
        void Put(int off, string s) { var b = Encoding.ASCII.GetBytes(s); Array.Copy(b, 0, h, off, b.Length); }
        Put(0, name); Put(100, "0000644\0"); Put(108, "0000000\0"); Put(116, "0000000\0");
        Put(124, Convert.ToString(size, 8).PadLeft(11, '0') + "\0"); Put(136, "14633000000\0");
        for (int i = 148; i < 156; i++) h[i] = (byte)' ';
        h[156] = (byte)'0'; Put(257, "ustar\0"); Put(263, "00");
        int sum = 0; foreach (var b in h) sum += b;
        Put(148, Convert.ToString(sum, 8).PadLeft(6, '0') + "\0 ");
        return h;
    }

    private static byte[] Tar(string name, byte[] data)
    {
        var ms = new MemoryStream();
        ms.Write(TarHeader(name, data.Length));
        ms.Write(data);
        ms.Write(new byte[(512 - data.Length % 512) % 512]);
        ms.Write(new byte[1024]);
        return ms.ToArray();
    }

    private static int TarGz()
    {
        var payload = Encoding.ASCII.GetBytes("tar smoke");
        var tgz = Gz(Tar("dir/a.txt", payload));
        int n = 0;
        foreach (bool seekable in new[] { true, false })
        {
            Stream s = new MemoryStream(tgz);
            if (!seekable) s = new NoSeek(s);
            using var t = new TarArchiveReader(s);
            var e = t.GetNextEntry();
            Require(e is not null && e.Name == "dir/a.txt" && e.IsFile, "tar.gz entry");
            Require(t.ReadCurrentBytes().AsSpan().SequenceEqual(payload), "tar.gz data");
            Require(t.GetNextEntry() is null, "tar.gz end");
            n++;
        }
        var bad = (byte[])tgz.Clone();
        bad[bad.Length - 8] ^= 1;
        try { using var t = new TarArchiveReader(new MemoryStream(bad)); while (t.GetNextEntry() is not null) { } throw new InvalidOperationException("Zip 1.1: damaged tar.gz trailer accepted"); }
        catch (ZipIntegrityException) { }
        return n;
    }

    private static void Paths()
    {
        Require(ArchivePathSafety.TryNormalize("a/./b.txt", out var norm, out _) && norm == "a/b.txt", "TryNormalize");
        Require(!ArchivePathSafety.TryNormalize("a/../../b.txt", out _, out var err) && err is not null, "TryNormalize refuses traversal");
        Require(ArchivePathSafety.Check("../escape.txt") is not null, "path traversal named");
        Require(ArchivePathSafety.Check("dir/ok.txt") is null, "safe path");
        Require(ArchivePathSafety.Depth("a/b/c.txt") == 3, "depth");
    }

    private static void Extraction()
    {
        string dir = Path.Combine(Path.GetTempPath(), "chuvadi-trim-zip-" + Guid.NewGuid().ToString("N"));
        try
        {
            var zip = ZipWriter.ToBytes(w => { w.AddText("a.txt", "a"); w.AddText("b.txt", "b"); });
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "b.txt"), "existing");
            using var r = ZipReader.Open(zip);
            try { r.ExtractTo(dir); throw new InvalidOperationException("Zip 1.1: existing file not refused"); }
            catch (ZipTargetExistsException) { }
            Require(!File.Exists(Path.Combine(dir, "a.txt")), "nothing written before the refusal");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    private static int Seven()
    {
        Require(SevenZipReader.TryOpen(Convert.FromBase64String(SevenZip), out var r) == ArchiveListStatus.Ok, "7z listed");
        Require(r!.Count == 4, "7z entry count");
        var b = System.Linq.Enumerable.First(r.Entries, e => e.Name == "s7/d/b.txt");
        Require(b.Size == 19 && !b.IsDirectory, "7z entry fields");
        Require(SevenZipReader.TryOpen(new byte[40], out _) != ArchiveListStatus.Ok, "7z junk refused");
        return r.Count;
    }

    private static byte[] VInt(ulong v)
    {
        var l = new System.Collections.Generic.List<byte>();
        do { byte x = (byte)(v & 0x7F); v >>= 7; if (v != 0) x |= 0x80; l.Add(x); } while (v != 0);
        return l.ToArray();
    }

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in data) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; }
        return ~c;
    }

    private static byte[] Block(ulong type, byte[] fields)
    {
        var head = new MemoryStream();
        head.Write(VInt(type)); head.Write(VInt(0)); head.Write(fields);
        var body = head.ToArray();
        var withSize = new MemoryStream();
        withSize.Write(VInt((ulong)body.Length)); withSize.Write(body);
        var crcInput = withSize.ToArray();
        var ms = new MemoryStream();
        ms.Write(BitConverter.GetBytes(Crc32(crcInput)));
        ms.Write(crcInput);
        return ms.ToArray();
    }

    private static int Rar()
    {
        var name = Encoding.UTF8.GetBytes("docs/readme.txt");
        var file = new MemoryStream();
        file.Write(VInt(0)); file.Write(VInt(42)); file.Write(VInt(0)); file.Write(VInt(0)); file.Write(VInt(1)); file.Write(VInt((ulong)name.Length)); file.Write(name);
        var rar = new MemoryStream();
        rar.Write(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 });
        rar.Write(Block(1, VInt(0)));
        rar.Write(Block(2, file.ToArray()));
        rar.Write(Block(5, VInt(0)));
        Require(RarLister.TryOpen(rar.ToArray(), out var l) == ArchiveListStatus.Ok, "rar listed");
        Require(l!.Count == 1 && l.Entries[0].Name == "docs/readme.txt" && l.Entries[0].Size == 42, "rar entry fields");
        Require(RarLister.TryOpen(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00 }, out _) != ArchiveListStatus.Ok, "rar 4 refused");
        return l.Count;
    }
}
