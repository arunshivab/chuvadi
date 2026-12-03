using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Sheets.Legacy.Internal;

/// <summary>The BIFF8 record types the reader uses ([MS-XLS] 2.3).</summary>
internal static class Rt
{
    public const ushort Formula = 0x0006, Eof = 0x000A, DateMode = 0x0022, FilePass = 0x002F, Continue = 0x003C,
        ColInfo = 0x007D, BoundSheet = 0x0085, MulRk = 0x00BD, MulBlank = 0x00BE, RString = 0x00D6, Xf = 0x00E0,
        MergeCells = 0x00E5, Sst = 0x00FC, LabelSst = 0x00FD, Blank = 0x0201, Number = 0x0203, Label = 0x0204,
        BoolErr = 0x0205, String = 0x0207, Row = 0x0208, Rk = 0x027E, Format = 0x041E, Bof = 0x0809,
        InterfaceHdr = 0x00E1, RrdHead = 0x0138, UsrExcl = 0x0194, FileLock = 0x0195, RrdInfo = 0x0196, FileSharing = 0x005B;
}

/// <summary>
/// Walks the records of a BIFF8 stream held in memory. Every record is bounds-checked: a record runs past the end, or
/// is longer than BIFF8's 8,224 bytes, and the stream is damaged.
/// </summary>
internal sealed class BiffStream
{
    public const int MaxRecordLength = 8224;
    private readonly byte[] _data;

    public BiffStream(byte[] data) { _data = data; }

    public int Length => _data.Length;
    public byte[] Data => _data;

    /// <summary>Reads the record at <paramref name="pos"/>; false at the end of the data.</summary>
    public bool TryRead(int pos, out ushort type, out int bodyStart, out int bodyLength)
    {
        type = 0; bodyStart = 0; bodyLength = 0;
        if (pos >= _data.Length) return false;
        if (pos + 4 > _data.Length) throw new XlsFormatException($"The workbook stream is truncated: a record header at byte {pos} is cut off.");
        type = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(pos));
        bodyLength = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(pos + 2));
        bodyStart = pos + 4;
        if (bodyLength > MaxRecordLength)
            throw new XlsFormatException($"A record at byte {pos} is {bodyLength} bytes long, more than BIFF8 allows ({MaxRecordLength}).");
        if ((long)bodyStart + bodyLength > _data.Length)
            throw new XlsFormatException($"The workbook stream is truncated: a record at byte {pos} runs past its end.");
        return true;
    }

    /// <summary>The record body at <paramref name="bodyStart"/> with the CONTINUE records that follow it, as one reader.
    /// <paramref name="next"/> is the position after the last CONTINUE.</summary>
    public RecordReader ReadContinued(int bodyStart, int bodyLength, out int next)
    {
        var segments = new List<(int Start, int Length)> { (bodyStart, bodyLength) };
        int p = bodyStart + bodyLength;
        while (TryRead(p, out var t, out var bs, out var bl) && t == Rt.Continue)
        {
            segments.Add((bs, bl));
            p = bs + bl;
        }
        next = p;
        return new RecordReader(_data, segments);
    }
}

/// <summary>
/// Reads a record body that may continue in CONTINUE records. Reading past the last byte is a damaged file. Strings
/// follow [MS-XLS] 2.5.293–2.5.296: a string's characters split by a CONTINUE boundary resume after a new one-byte
/// flags field that says whether they are 8- or 16-bit.
/// </summary>
internal sealed class RecordReader
{
    private readonly byte[] _data;
    private readonly List<(int Start, int Length)> _segments;
    private int _seg, _pos;   // segment index and offset inside it

    public RecordReader(byte[] data, List<(int Start, int Length)> segments)
    {
        _data = data;
        _segments = segments;
    }

    public bool AtEnd
    {
        get
        {
            SkipEmptySegments();
            return _seg >= _segments.Count;
        }
    }

    public long Remaining
    {
        get
        {
            long n = 0;
            for (int i = _seg; i < _segments.Count; i++) n += _segments[i].Length - (i == _seg ? _pos : 0);
            return n;
        }
    }

    private void SkipEmptySegments()
    {
        while (_seg < _segments.Count && _pos >= _segments[_seg].Length) { _seg++; _pos = 0; }
    }

    private bool AtSegmentStart => _pos == 0;

    public byte ReadByte()
    {
        SkipEmptySegments();
        if (_seg >= _segments.Count) throw Truncated();
        return _data[_segments[_seg].Start + _pos++];
    }

    public ushort ReadUInt16() => (ushort)(ReadByte() | ReadByte() << 8);
    public uint ReadUInt32() => (uint)(ReadUInt16() | (uint)ReadUInt16() << 16);

    public void Skip(long n)
    {
        while (n > 0)
        {
            SkipEmptySegments();
            if (_seg >= _segments.Count) throw Truncated();
            int take = (int)Math.Min(n, _segments[_seg].Length - _pos);
            _pos += take;
            n -= take;
        }
    }

    /// <summary>XLUnicodeRichExtendedString (SST entries): cch, flags, optional run count and ext size, the characters
    /// (resuming with a new flags byte after a CONTINUE boundary), then the runs and the ext data, skipped.</summary>
    public string ReadRichExtendedString()
    {
        int cch = ReadUInt16();
        byte flags = ReadByte();
        int runs = (flags & 0x08) != 0 ? ReadUInt16() : 0;
        long ext = (flags & 0x04) != 0 ? ReadUInt32() : 0;
        var s = ReadChars(cch, (flags & 0x01) != 0);
        Skip(4L * runs);
        Skip(ext);
        return s;
    }

    /// <summary>XLUnicodeString: a 16-bit count, flags, characters.</summary>
    public string ReadUnicodeString()
    {
        int cch = ReadUInt16();
        byte flags = ReadByte();
        return ReadChars(cch, (flags & 0x01) != 0);
    }

    /// <summary>ShortXLUnicodeString: an 8-bit count, flags, characters (sheet names).</summary>
    public string ReadShortUnicodeString()
    {
        int cch = ReadByte();
        byte flags = ReadByte();
        return ReadChars(cch, (flags & 0x01) != 0);
    }

    private string ReadChars(int cch, bool highByte)
    {
        var sb = new StringBuilder(Math.Min(cch, 4096));
        while (sb.Length < cch)
        {
            SkipEmptySegments();
            if (_seg >= _segments.Count) throw Truncated();
            if (AtSegmentStart && _seg > 0)
            {
                // A CONTINUE boundary before or inside the characters: a new flags byte says how the rest is stored
                // (also when the string's header ended exactly at the boundary, as Excel and Apache POI do).
                highByte = (_data[_segments[_seg].Start] & 0x01) != 0;
                _pos++;
                SkipEmptySegments();
                if (_seg >= _segments.Count) throw Truncated();
            }
            var (start, length) = _segments[_seg];
            int avail = length - _pos;
            int want = cch - sb.Length;
            if (highByte)
            {
                int n = Math.Min(want, avail / 2);
                if (n == 0) throw new XlsFormatException("A 16-bit string character is split across records.");
                for (int i = 0; i < n; i++)
                {
                    int at = start + _pos + 2 * i;
                    sb.Append((char)(_data[at] | _data[at + 1] << 8));
                }
                _pos += 2 * n;
            }
            else
            {
                int n = Math.Min(want, avail);
                for (int i = 0; i < n; i++) sb.Append((char)_data[start + _pos + i]);   // 8-bit: Latin-1, the low byte of UTF-16
                _pos += n;
            }
        }
        return sb.ToString();
    }

    private static XlsFormatException Truncated() => new("A record ends before its content does (the file is damaged).");
}
