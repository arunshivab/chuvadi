using System;
using System.Buffers.Binary;
using System.Text;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>
/// Compressed RTF (PidTagRtfCompressed) as defined in [MS-OXRTFCP]: a 16-byte header (COMPSIZE, RAWSIZE, COMPTYPE,
/// CRC), then either LZFu-compressed data or ("MELA") the raw RTF. Output is bounded by the declared RAWSIZE and by
/// <see cref="MapiReaderOptions.MaxRtfDecompressedBytes"/> before a byte is produced; the output must be exactly
/// RAWSIZE bytes.
/// </summary>
internal static class CompressedRtf
{
    public const int HeaderSize = 16;
    public const uint TypeCompressed = 0x75465A4C;   // "LZFu"
    public const uint TypeUncompressed = 0x414C454D; // "MELA"

    private const int DictionarySize = 4096;
    private const int CancelCheckInterval = 64 * 1024;

    // [MS-OXRTFCP] 2.1.2.1: the dictionary is pre-loaded with these 207 bytes.
    private static readonly byte[] InitialDictionary = Encoding.ASCII.GetBytes(
        "{\\rtf1\\ansi\\mac\\deff0\\deftab720{\\fonttbl;}{\\f0\\fnil \\froman \\fswiss \\fmodern \\fscript \\fdecor MS Sans SerifSymbolArialTimes New RomanCourier{\\colortbl\\red0\\green0\\blue0\r\n\\par \\pard\\plain\\f0\\fs20\\b\\i\\u\\tab\\tx");

    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>Decompresses <paramref name="input"/> (the whole PidTagRtfCompressed value) and returns the RTF bytes.</summary>
    public static byte[] Decompress(ReadOnlySpan<byte> input, MapiReaderOptions options, string? storagePath, CancellationToken cancellationToken, System.Collections.Generic.List<MapiWarning>? warnings = null)
    {
        if (input.Length < HeaderSize)
            throw new MapiFormatException($"The compressed RTF is {input.Length} bytes, shorter than its 16-byte header.", storagePath);

        uint compSize = BinaryPrimitives.ReadUInt32LittleEndian(input);
        uint rawSize = BinaryPrimitives.ReadUInt32LittleEndian(input[4..]);
        uint compType = BinaryPrimitives.ReadUInt32LittleEndian(input[8..]);
        uint crc = BinaryPrimitives.ReadUInt32LittleEndian(input[12..]);

        // COMPSIZE counts every byte after the COMPSIZE field itself.
        if (compSize < HeaderSize - 4)
            throw new MapiFormatException($"The compressed RTF declares COMPSIZE {compSize}, smaller than the rest of its header.", storagePath);
        if ((ulong)compSize + 4 > (ulong)input.Length)
            throw new MapiFormatException($"The compressed RTF declares {compSize + 4L} bytes but only {input.Length} are present.", storagePath);

        if (options.MaxRtfDecompressedBytes is long max && rawSize > max)
            throw new MapiLimitExceededException(MapiLimit.RtfDecompressedBytes, max, rawSize,
                $"The compressed RTF declares {rawSize} bytes of RTF, over the limit of {max}.", storagePath);
        if (rawSize > (uint)Array.MaxLength)
            throw new MapiLimitExceededException(MapiLimit.RtfDecompressedBytes, Array.MaxLength, rawSize,
                $"The compressed RTF declares {rawSize} bytes of RTF, more than one array can hold.", storagePath);

        // Bytes after COMPSIZE + 4 are not part of the value (the stream may be longer than the value); not read, and
        // reported (D-505, R1).
        if ((long)compSize + 4 < input.Length)
            warnings?.Add(new MapiWarning(MapiWarningCode.CompressedRtfTrailingBytes, storagePath, (long)compSize + 4,
                $"{input.Length - (compSize + 4L)} byte(s) follow the {compSize + 4L} bytes COMPSIZE declares; they are not part of the RTF."));
        ReadOnlySpan<byte> data = input.Slice(HeaderSize, (int)compSize - (HeaderSize - 4));

        if (compType == TypeUncompressed)
        {
            if (rawSize > (uint)data.Length)
                throw new MapiIntegrityException($"The uncompressed RTF declares {rawSize} bytes but only {data.Length} are present.", storagePath);
            return data[..(int)rawSize].ToArray();
        }
        if (compType != TypeCompressed)
            throw new MapiUnsupportedException($"The compressed RTF has an unknown COMPTYPE 0x{compType:X8}.", storagePath);

        // LZFu expands at most 8 to 1: a control byte and eight 2-byte references give 8 x 17 = 136 bytes from 17. A
        // declared size beyond that cannot be honest, and is refused before the output is allocated, so a small value
        // cannot make the reader allocate up to the limit (found by fuzzing).
        if (rawSize > 8L * data.Length)
            throw new MapiIntegrityException(
                $"The compressed RTF declares {rawSize} bytes of RTF, more than its {data.Length} bytes of data can produce.", storagePath);

        if (options.VerifyRtfCrc)
        {
            uint actual = Crc(data);
            if (actual != crc)
                throw new MapiIntegrityException($"The compressed RTF fails its CRC check (stored 0x{crc:X8}, computed 0x{actual:X8}).", storagePath);
        }

        return Lzfu(data, (int)rawSize, storagePath, cancellationToken);
    }

    private static byte[] Lzfu(ReadOnlySpan<byte> data, int rawSize, string? storagePath, CancellationToken cancellationToken)
    {
        byte[] output = new byte[rawSize];
        int outPos = 0;
        Span<byte> dict = stackalloc byte[DictionarySize];
        InitialDictionary.CopyTo(dict);
        dict[InitialDictionary.Length..].Clear();
        int write = InitialDictionary.Length;
        int nextCancelCheck = CancelCheckInterval;
        int pos = 0;

        while (pos < data.Length)
        {
            byte control = data[pos++];
            for (int bit = 0; bit < 8; bit++)
            {
                if (pos >= data.Length)
                    goto Finished; // the input ended without an end marker: what was decoded is the output.

                if ((control & (1 << bit)) == 0)
                {
                    if (outPos == rawSize)
                        throw TooLong(rawSize, storagePath);
                    byte b = data[pos++];
                    output[outPos++] = b;
                    dict[write] = b;
                    write = (write + 1) & (DictionarySize - 1);
                }
                else
                {
                    if (pos + 2 > data.Length)
                        throw new MapiFormatException("The compressed RTF ends inside a dictionary reference.", storagePath);
                    int token = (data[pos] << 8) | data[pos + 1];
                    pos += 2;
                    int offset = token >> 4;
                    int length = (token & 0xF) + 2;
                    if (offset == write)
                        goto Finished; // the end marker
                    if (outPos + length > rawSize)
                        throw TooLong(rawSize, storagePath);
                    for (int i = 0; i < length; i++)
                    {
                        byte b = dict[(offset + i) & (DictionarySize - 1)];
                        output[outPos++] = b;
                        dict[write] = b;
                        write = (write + 1) & (DictionarySize - 1);
                    }
                }

                if (outPos >= nextCancelCheck)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    nextCancelCheck = outPos + CancelCheckInterval;
                }
            }
        }

    Finished:
        if (outPos != rawSize)
            throw new MapiIntegrityException($"The compressed RTF declares {rawSize} bytes of RTF but decompresses to {outPos}.", storagePath);
        return output;
    }

    private static MapiIntegrityException TooLong(int rawSize, string? storagePath) =>
        new($"The compressed RTF decompresses to more than the {rawSize} bytes it declares.", storagePath);

    /// <summary>[MS-OXRTFCP] 2.1.3.2: CRC-32 (polynomial 0xEDB88320), initial value 0, no final inversion, over the
    /// bytes after the header.</summary>
    internal static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = 0;
        foreach (byte b in data)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    internal static int InitialDictionaryLength => InitialDictionary.Length;
}
