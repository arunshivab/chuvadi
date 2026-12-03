using System.Buffers.Binary;
using Chuvadi.Mail.Mapi.Internal;

namespace Chuvadi.Mail.Mapi.Tests.TestSupport;

/// <summary>
/// Test-only LZFu compressor written from [MS-OXRTFCP] (never shipped). It simulates the decoder's dictionary exactly,
/// so its output is valid by construction, and it can also emit the hostile variants the tests need.
/// </summary>
internal static class LzfuEncoder
{
    private const int DictionarySize = 4096;

    /// <summary>A complete PidTagRtfCompressed value (header + data) for <paramref name="raw"/>.</summary>
    public static byte[] Compress(ReadOnlySpan<byte> raw, bool useReferences = true, bool writeEndMarker = true,
        uint? rawSizeOverride = null, uint? crcOverride = null, uint compType = CompressedRtf.TypeCompressed)
    {
        byte[] dict = new byte[DictionarySize];
        Initial().CopyTo(dict, 0);
        int write = Initial().Length;
        var data = new List<byte>();
        int pos = 0;
        bool ended = false;

        while (!ended)
        {
            int controlIndex = data.Count;
            data.Add(0);
            byte control = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                if (pos >= raw.Length)
                {
                    if (writeEndMarker)
                    {
                        control |= (byte)(1 << bit);
                        int token = write << 4; // offset == write position, length bits 0: the end marker
                        data.Add((byte)(token >> 8));
                        data.Add((byte)token);
                    }
                    ended = true;
                    break;
                }

                (int offset, int length) = useReferences ? FindMatch(dict, write, raw, pos) : (0, 0);
                if (length >= 2)
                {
                    control |= (byte)(1 << bit);
                    int token = (offset << 4) | (length - 2);
                    data.Add((byte)(token >> 8));
                    data.Add((byte)token);
                    for (int i = 0; i < length; i++)
                    {
                        dict[write] = dict[(offset + i) & (DictionarySize - 1)];
                        write = (write + 1) & (DictionarySize - 1);
                    }
                    pos += length;
                }
                else
                {
                    byte b = raw[pos++];
                    data.Add(b);
                    dict[write] = b;
                    write = (write + 1) & (DictionarySize - 1);
                }
            }
            data[controlIndex] = control;
        }

        byte[] body = compType == CompressedRtf.TypeUncompressed ? raw.ToArray() : data.ToArray();
        uint crc = crcOverride ?? (compType == CompressedRtf.TypeUncompressed ? 0u : CompressedRtf.Crc(body));
        return WithHeader(body, rawSizeOverride ?? (uint)raw.Length, compType, crc);
    }

    public static byte[] WithHeader(byte[] body, uint rawSize, uint compType, uint crc, uint? compSizeOverride = null)
    {
        var result = new byte[16 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(result, compSizeOverride ?? (uint)(body.Length + 12));
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4), rawSize);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(8), compType);
        BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(12), crc);
        body.CopyTo(result, 16);
        return result;
    }

    public static byte[] Initial() => System.Text.Encoding.ASCII.GetBytes(
        "{\\rtf1\\ansi\\mac\\deff0\\deftab720{\\fonttbl;}{\\f0\\fnil \\froman \\fswiss \\fmodern \\fscript \\fdecor MS Sans SerifSymbolArialTimes New RomanCourier{\\colortbl\\red0\\green0\\blue0\r\n\\par \\pard\\plain\\f0\\fs20\\b\\i\\u\\tab\\tx");

    // Longest match (2 to 17 bytes) whose decoder-side copy reproduces raw[pos..]. Searches every offset, so it is
    // slow: fine for test sizes.
    private static (int Offset, int Length) FindMatch(byte[] dict, int write, ReadOnlySpan<byte> raw, int pos)
    {
        int best = 0, bestOffset = 0;
        int maxLen = Math.Min(17, raw.Length - pos);
        if (maxLen < 2) return (0, 0);
        for (int o = 0; o < DictionarySize; o++)
        {
            if (o == write) continue;
            int len = 0;
            while (len < maxLen)
            {
                int src = (o + len) & (DictionarySize - 1);
                int ahead = (src - write) & (DictionarySize - 1);
                byte b = ahead < len ? raw[pos + ahead] : dict[src];
                if (b != raw[pos + len]) break;
                len++;
            }
            if (len > best) { best = len; bestOffset = o; if (best == 17) break; }
        }
        return (bestOffset, best);
    }
}
