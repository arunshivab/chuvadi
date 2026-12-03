using System;
using System.Buffers.Binary;

namespace Chuvadi.Print.Pdf.Vector
{
    /// <summary>
    /// Whether an embedded font program can go into the XPS package as a font (V-10, D-419 2(ii)): a complete sfnt with
    /// TrueType outlines, every table OpenType requires (cmap, head, hhea, hmtx, maxp, name, OS/2, post) plus glyf and
    /// loca, and an OS/2 fsType that allows embedding. PDF subsets may leave tables out, which PDF allows but an XPS
    /// consumer does not; those fonts are drawn as outlines instead. OpenType specification 1.9, "Font file" and
    /// "Required tables"; OS/2 fsType.
    /// </summary>
    internal static class SfntCheck
    {
        private static readonly uint[] Required =
        {
            Tag("cmap"), Tag("head"), Tag("hhea"), Tag("hmtx"), Tag("maxp"), Tag("name"), Tag("OS/2"), Tag("post"),
            Tag("glyf"), Tag("loca"),
        };

        /// <summary>True when <paramref name="program"/> can be embedded; <paramref name="glyphCount"/> is maxp's numGlyphs.</summary>
        public static bool IsComplete(byte[] program, out int glyphCount)
        {
            glyphCount = 0;
            if (program.Length < 12) return false;
            uint version = BinaryPrimitives.ReadUInt32BigEndian(program);
            if (version != 0x00010000 && version != 0x74727565) return false; // TrueType outlines only ('true' on Apple)
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(program.AsSpan(4));
            if (12L + (numTables * 16L) > program.Length) return false;

            int found = 0;
            int fsType = -1;
            for (int i = 0; i < numTables; i++)
            {
                int rec = 12 + (i * 16);
                uint tag = BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(rec));
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(rec + 8));
                uint length = BinaryPrimitives.ReadUInt32BigEndian(program.AsSpan(rec + 12));
                if (offset + (ulong)length > (ulong)program.Length) return false;
                int index = Array.IndexOf(Required, tag);
                if (index >= 0) found |= 1 << index;
                if (tag == Tag("maxp") && length >= 6) glyphCount = BinaryPrimitives.ReadUInt16BigEndian(program.AsSpan((int)offset + 4));
                if (tag == Tag("OS/2") && length >= 10) fsType = BinaryPrimitives.ReadUInt16BigEndian(program.AsSpan((int)offset + 8));
            }

            if (found != (1 << Required.Length) - 1 || glyphCount <= 0 || fsType < 0) return false;
            if ((fsType & 0x000F) == 0x0002) return false; // Restricted License embedding (C-5: outlines)
            if ((fsType & 0x0200) != 0) return false;      // Bitmap embedding only (C-5: outlines)
            return true;
        }

        private static uint Tag(string s) => ((uint)s[0] << 24) | ((uint)s[1] << 16) | ((uint)s[2] << 8) | s[3];
    }
}
