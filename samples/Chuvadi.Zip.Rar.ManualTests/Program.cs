using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;

namespace Chuvadi.Zip.Rar.ManualTests
{
    /// <summary>
    /// With no arguments: a self-check on a tiny archive built in memory. With a file or folder: lists every .rar found and
    /// prints what Chuvadi.Zip.Rar reads from it (use this on real WinRAR archives and compare with WinRAR's own listing).
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length == 0) return SelfCheck();
            var files = args.SelectMany(a => Directory.Exists(a) ? Directory.GetFiles(a, "*.rar", SearchOption.AllDirectories) : new[] { a }).OrderBy(f => f).ToList();
            foreach (var f in files)
            {
                Console.WriteLine("== " + f);
                try
                {
                    var st = RarLister.TryOpen(f, out var l);
                    Console.WriteLine("status: " + st);
                    if (l is null) continue;
                    Console.WriteLine($"volume={l.IsMultiVolume} solid={l.IsSolid} recovery={l.HasRecoveryRecord} locked={l.IsLocked} entries={l.Count}");
                    foreach (var e in l.Entries)
                        Console.WriteLine($"  {(e.IsDirectory ? "D" : e.IsSymlink ? "L" : "F")} {e.Name}  size={e.Size}{(e.UnpackedSizeUnknown ? "?" : "")} packed={e.PackedSize} crc={(e.Crc32 is uint c ? c.ToString("X8") : "-")} method={e.Method} dict={e.MinimumDictionaryBytes / 1024}K solid={e.IsSolid} host={e.HostOs} enc={e.IsEncrypted} time={e.LastModified:u}{(e.UnsafeReason is null ? "" : "  UNSAFE: " + e.UnsafeReason)}");
                }
                catch (Exception ex) { Console.WriteLine("exception: " + ex.GetType().Name + ": " + ex.Message); }
            }
            return 0;
        }

        private static byte[] V(ulong v) { var l = new System.Collections.Generic.List<byte>(); do { byte b = (byte)(v & 0x7F); v >>= 7; if (v != 0) b |= 0x80; l.Add(b); } while (v != 0); return l.ToArray(); }

        private static uint Crc(byte[] d) { uint c = 0xFFFFFFFF; foreach (var b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; } return ~c; }

        private static byte[] Block(params byte[][] parts)
        {
            var body = parts.SelectMany(p => p).ToArray();
            var size = V((ulong)body.Length);
            var crcInput = size.Concat(body).ToArray();
            var crc = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc(crcInput));
            return crc.Concat(crcInput).ToArray();
        }

        private static int SelfCheck()
        {
            var name = System.Text.Encoding.UTF8.GetBytes("hello.txt");
            var rar = new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 }
                .Concat(Block(V(1), V(0), V(0)))                                                              // main header
                .Concat(Block(V(2), V(0), V(0), V(5), V(0), V(0), V(1), V((ulong)name.Length), name))        // file header: size 5
                .Concat(Block(V(5), V(0), V(0)))                                                              // end header
                .ToArray();
            var l = RarLister.Open(rar);
            bool ok = l.Count == 1 && l.Entries[0].Name == "hello.txt" && l.Entries[0].Size == 5;
            Console.WriteLine(ok ? "PASS  self-check" : "FAIL  self-check");
            return ok ? 0 : 1;
        }
    }
}
