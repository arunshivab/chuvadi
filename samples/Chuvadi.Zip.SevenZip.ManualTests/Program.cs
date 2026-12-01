using System;
using System.IO;
using System.Linq;

namespace Chuvadi.Zip.SevenZip.ManualTests
{
    /// <summary>
    /// With no arguments: a self-check on the smallest valid archive (an empty 7z). With a file or folder: lists every .7z found
    /// and prints what Chuvadi.Zip.SevenZip reads from it (use this on real 7-Zip archives and compare with 7-Zip's own listing).
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length == 0) return SelfCheck();
            var files = args.SelectMany(a => Directory.Exists(a) ? Directory.GetFiles(a, "*.7z", SearchOption.AllDirectories) : new[] { a }).OrderBy(f => f).ToList();
            foreach (var f in files)
            {
                Console.WriteLine("== " + f);
                try
                {
                    var st = SevenZipReader.TryOpen(f, out var r);
                    Console.WriteLine("status: " + st);
                    if (r is null) continue;
                    Console.WriteLine("entries=" + r.Count);
                    foreach (var e in r.Entries)
                        Console.WriteLine($"  {(e.IsDirectory ? "D" : e.IsSymlink ? "L" : "F")} {e.Name}  size={e.Size} crc={(e.Crc32 is uint c ? c.ToString("X8") : "-")} method={e.Method} enc={e.IsEncrypted} time={e.LastModified:u}{(e.UnsafeReason is null ? "" : "  UNSAFE: " + e.UnsafeReason)}");
                }
                catch (Exception ex) { Console.WriteLine("exception: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return 0;
        }

        private static int SelfCheck()
        {
            // 7z signature, version 0.4, start-header CRC over 20 zero bytes, next header offset/size/crc all zero = an empty archive
            var h = new byte[32];
            new byte[] { (byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C, 0, 4 }.CopyTo(h, 0);
            uint crc = 0xFFFFFFFF;
            for (int i = 12; i < 32; i++) { crc ^= h[i]; for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1; }
            BitConverter.GetBytes(~crc).CopyTo(h, 8);
            var r = SevenZipReader.Open(h);
            bool ok = r.Count == 0;
            Console.WriteLine(ok ? "PASS  self-check" : "FAIL  self-check");
            return ok ? 0 : 1;
        }
    }
}
