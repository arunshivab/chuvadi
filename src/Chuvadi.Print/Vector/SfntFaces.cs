using System;
using System.Buffers.Binary;

namespace Chuvadi.Print
{
    /// <summary>
    /// Takes one face out of a font file (1.0.0, G3): a single sfnt font as it is, or one face of a TrueType/OpenType
    /// collection (<c>ttcf</c>, OpenType specification "Font Collections") copied into a standalone font. Used by
    /// <see cref="VectorFont.GetFaceData"/>.
    /// </summary>
    internal static class SfntFaces
    {
        private const uint CollectionTag = 0x74746366; // 'ttcf'
        private const uint HeadTag = 0x68656164;       // 'head'
        private const int MaxTables = 4096;

        public static bool IsCollection(byte[] data) => data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(data) == CollectionTag;

        /// <summary>The standalone font for <paramref name="faceIndex"/>, or false with the reason.</summary>
        public static bool TryExtract(byte[] data, int faceIndex, out byte[]? face, out string? reason)
        {
            face = null;
            if (!IsCollection(data))
            {
                if (faceIndex == 0)
                {
                    face = data;
                    reason = null;
                    return true;
                }
                reason = "is a single font, so it has no face " + faceIndex;
                return false;
            }
            if (data.Length < 12)
            {
                reason = "is a damaged font collection";
                return false;
            }
            uint count = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(8));
            if ((ulong)faceIndex >= count)
            {
                reason = "is a font collection of " + count + " faces, so it has no face " + faceIndex;
                return false;
            }
            long dirAt = 12L + faceIndex * 4L;
            if (dirAt + 4 > data.Length)
            {
                reason = "is a damaged font collection";
                return false;
            }
            long faceAt = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)dirAt));
            if (faceAt + 12 > data.Length)
            {
                reason = "is a font collection whose face " + faceIndex + " lies outside the file";
                return false;
            }
            int numTables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan((int)faceAt + 4));
            if (numTables == 0 || numTables > MaxTables || faceAt + 12 + numTables * 16L > data.Length)
            {
                reason = "is a font collection whose face " + faceIndex + " has a damaged table directory";
                return false;
            }

            // Lay the tables out one after another, each on a 4-byte boundary, after the new directory.
            var tags = new uint[numTables];
            var offsets = new long[numTables];
            var lengths = new uint[numTables];
            long size = 12 + numTables * 16L;
            int headIndex = -1;
            for (int i = 0; i < numTables; i++)
            {
                int rec = (int)faceAt + 12 + i * 16;
                tags[i] = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec));
                offsets[i] = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 8));
                lengths[i] = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(rec + 12));
                if (offsets[i] + (long)lengths[i] > data.Length)
                {
                    reason = "is a font collection whose face " + faceIndex + " has a table outside the file";
                    return false;
                }
                if (tags[i] == HeadTag) headIndex = i;
                size += (lengths[i] + 3L) & ~3L;
            }
            if (size > int.MaxValue)
            {
                reason = "is a font collection whose face " + faceIndex + " is too large";
                return false;
            }

            byte[] font = new byte[size];
            Array.Copy(data, faceAt, font, 0, 12); // sfnt version, numTables, searchRange, entrySelector, rangeShift
            long at = 12 + numTables * 16L;
            long headAt = -1;
            for (int i = 0; i < numTables; i++)
            {
                Array.Copy(data, offsets[i], font, at, lengths[i]);
                if (i == headIndex && lengths[i] >= 12)
                {
                    headAt = at;
                    BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan((int)at + 8), 0); // checkSumAdjustment, recomputed below
                }
                int rec = 12 + i * 16;
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(rec), tags[i]);
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(rec + 4), Checksum(font, at, lengths[i]));
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(rec + 8), (uint)at);
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(rec + 12), lengths[i]);
                at += (lengths[i] + 3L) & ~3L;
            }
            if (headAt >= 0)
                BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan((int)headAt + 8), unchecked(0xB1B0AFBAu - Checksum(font, 0, (uint)font.Length)));
            face = font;
            reason = null;
            return true;
        }

        /// <summary>The OpenType table checksum: the sum of the big-endian 32-bit words, the last one padded with zeros.</summary>
        internal static uint Checksum(byte[] data, long start, uint length)
        {
            uint sum = 0;
            long end = start + length;
            long i = start;
            for (; i + 4 <= end; i += 4) sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan((int)i)));
            if (i < end)
            {
                uint last = 0;
                for (int k = 0; k < 4; k++) last = (last << 8) | (i + k < end ? data[i + k] : 0u);
                sum = unchecked(sum + last);
            }
            return sum;
        }
    }
}
