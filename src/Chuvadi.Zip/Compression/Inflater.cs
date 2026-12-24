using System;
using System.IO;

namespace Chuvadi.Zip.Compression;

/// <summary>
/// A buffered byte reader over a stream that can give back a few bytes, so a decoder that read ahead can hand the rest of
/// the input to whoever reads next (the gzip trailer, the next gzip member).
/// </summary>
internal sealed class ByteSource
{
    private const int Tail = 8;
    private readonly Stream _s;
    private readonly byte[] _buf = new byte[64 * 1024 + Tail];
    private int _pos, _len;
    private long _fromStream;
    private bool _eof;

    public ByteSource(Stream s) { _s = s; }

    /// <summary>Bytes taken from the stream and not given back, whether or not the decoder has used them yet.</summary>
    public long Consumed => _fromStream - (_len - _pos);
    public int Available => _len - _pos;

    private bool Refill()
    {
        if (_eof) return false;
        int keep = Math.Min(Tail, _len);
        Buffer.BlockCopy(_buf, _len - keep, _buf, 0, keep);
        int n = _s.Read(_buf, keep, _buf.Length - keep);
        if (n <= 0) { _eof = true; _len = keep; _pos = keep; return false; }
        _len = keep + n; _pos = keep; _fromStream += n;
        return true;
    }

    public int ReadByte()
    {
        if (_pos >= _len && !Refill()) return -1;
        return _buf[_pos++];
    }

    public bool TryTakeBuffered(out byte b)
    {
        if (_pos < _len) { b = _buf[_pos++]; return true; }
        b = 0;
        return false;
    }

    public bool Ensure() => _pos < _len || Refill();

    public ReadOnlySpan<byte> Buffered => new(_buf, _pos, _len - _pos);
    public void Advance(int n) { _pos += n; }

    /// <summary>Gives back the last <paramref name="count"/> bytes (at most 8) that were taken.</summary>
    public void Unread(int count) { _pos -= count; }

    public int Read(Span<byte> dst)
    {
        int got = 0;
        while (got < dst.Length)
        {
            if (!Ensure()) break;
            int n = Math.Min(dst.Length - got, _len - _pos);
            new ReadOnlySpan<byte>(_buf, _pos, n).CopyTo(dst.Slice(got));
            _pos += n; got += n;
        }
        return got;
    }
}

/// <summary>A canonical Huffman code for decoding: a 10-bit lookup table for short codes and a bit-by-bit walk for the rest.</summary>
internal sealed class Huffman
{
    public const int FastBits = 10;
    public readonly short[] Count = new short[16];
    public readonly short[] Symbol;
    public readonly ushort[] Fast = new ushort[1 << FastBits];

    public Huffman(int maxSymbols) { Symbol = new short[maxSymbols]; }

    /// <summary>
    /// Builds the code from the code lengths. An over-subscribed set is an error; an incomplete set is an error except a single
    /// code of length 1 (as zlib allows) when <paramref name="codeLengthCode"/> is false.
    /// </summary>
    public void Build(ReadOnlySpan<byte> lengths, bool codeLengthCode)
    {
        Array.Clear(Count);
        Array.Clear(Fast);
        for (int i = 0; i < lengths.Length; i++) Count[lengths[i]]++;
        if (Count[0] == lengths.Length) return;                       // no codes at all: any use is an error

        int left = 1, max = 0;
        for (int len = 1; len <= 15; len++)
        {
            left <<= 1;
            left -= Count[len];
            if (left < 0) throw new ZipFormatException("The deflate data has an over-subscribed Huffman code.");
            if (Count[len] != 0) max = len;
        }
        if (left > 0 && (codeLengthCode || max != 1))
            throw new ZipFormatException("The deflate data has an incomplete Huffman code.");

        Span<int> offs = stackalloc int[16];
        Span<int> next = stackalloc int[16];
        offs[1] = 0;
        int code = 0;
        for (int len = 1; len < 15; len++) offs[len + 1] = offs[len] + Count[len];
        for (int len = 1; len <= 15; len++)
        {
            code = (code + (len == 1 ? 0 : Count[len - 1])) << 1;
            next[len] = code;
        }
        for (int sym = 0; sym < lengths.Length; sym++)
        {
            int len = lengths[sym];
            if (len == 0) continue;
            Symbol[offs[len]++] = (short)sym;
            int c = next[len]++;
            if (len <= FastBits)
            {
                int rev = 0;
                for (int b = 0; b < len; b++) rev |= ((c >> b) & 1) << (len - 1 - b);
                for (int i = rev; i < Fast.Length; i += 1 << len) Fast[i] = (ushort)((sym << 4) | len);
            }
        }
    }
}

/// <summary>
/// A managed, resumable decoder for raw deflate data (RFC 1951) or, when asked, Deflate64 (zip method 9), written for untrusted input. It reads only as many bytes as the
/// deflate data needs and gives the rest back to the <see cref="ByteSource"/>, which is what lets a gzip reader find the trailer
/// and the next member exactly. Invalid structure is a <see cref="ZipFormatException"/>; input that ends early is a
/// <see cref="ZipIntegrityException"/>.
/// </summary>
internal sealed class Inflater
{
    private const int WinSize = 32768, Win64Size = 65536;
    private static readonly short[] LenBase = { 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258 };
    private static readonly byte[] LenExtra = { 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0 };
    private static readonly int[] DistBase = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577 };
    private static readonly byte[] DistExtra = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13 };
    // Deflate64 differs in three places only: a 64 KiB window, length code 285 meaning 3 + 16 extra bits (not 258), and
    // distance codes 30 and 31 (base 32769 and 49153, 14 extra bits each).
    private static readonly int[] DistBase64 = { 1, 2, 3, 4, 5, 7, 9, 13, 17, 25, 33, 49, 65, 97, 129, 193, 257, 385, 513, 769, 1025, 1537, 2049, 3073, 4097, 6145, 8193, 12289, 16385, 24577, 32769, 49153 };
    private static readonly byte[] DistExtra64 = { 0, 0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10, 11, 11, 12, 12, 13, 13, 14, 14 };
    private static readonly byte[] ClOrder = { 16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15 };

    private static readonly Huffman FixedLit = BuildFixedLit(), FixedDist = BuildFixedDist();

    private static Huffman BuildFixedLit()
    {
        var l = new byte[288];
        for (int i = 0; i < 144; i++) l[i] = 8;
        for (int i = 144; i < 256; i++) l[i] = 9;
        for (int i = 256; i < 280; i++) l[i] = 7;
        for (int i = 280; i < 288; i++) l[i] = 8;
        var h = new Huffman(288);
        h.Build(l, false);
        return h;
    }

    private static Huffman BuildFixedDist()
    {
        var l = new byte[32];                           // 32 codes of 5 bits; the last two are never valid in data
        Array.Fill(l, (byte)5);
        var h = new Huffman(32);
        h.Build(l, false);
        return h;
    }

    private enum State { Header, Stored, Codes, Done }

    private readonly ByteSource _src;
    private ulong _bits;
    private int _nbits;
    private readonly bool _d64;
    private readonly byte[] _win;
    private readonly int _winMask;
    private readonly int[] _distBase;
    private readonly byte[] _distExtra;
    private readonly int _maxDistSym;
    private int _wpos;
    private long _total;
    private State _state;
    private bool _final;
    private int _storedLeft;
    private readonly Huffman _dynLit = new(288), _dynDist = new(32), _clen = new(19);
    private Huffman _lit = FixedLit, _dist = FixedDist;
    private int _matchLen, _matchDist;
    private readonly byte[] _lens = new byte[320];

    public Inflater(ByteSource src, bool deflate64 = false)
    {
        _src = src;
        _d64 = deflate64;
        _win = new byte[deflate64 ? Win64Size : WinSize];
        _winMask = _win.Length - 1;
        _distBase = deflate64 ? DistBase64 : DistBase;
        _distExtra = deflate64 ? DistExtra64 : DistExtra;
        _maxDistSym = deflate64 ? 32 : 30;
    }

    public bool Finished => _state == State.Done;
    /// <summary>Bytes produced since the last <see cref="Reset"/>.</summary>
    public long TotalOut => _total;

    public void Reset()
    {
        _bits = 0; _nbits = 0; _wpos = 0; _total = 0; _state = State.Header; _final = false; _matchLen = 0; _storedLeft = 0;
    }

    private static ZipIntegrityException Truncated() => new("The deflate data is cut short.");

    // ---- bits ---------------------------------------------------------------------------------------------------------

    private void Refill(int need)
    {
        while (_nbits <= 56 && _src.TryTakeBuffered(out byte b)) { _bits |= (ulong)b << _nbits; _nbits += 8; }
        while (_nbits < need)
        {
            int b = _src.ReadByte();
            if (b < 0) throw Truncated();
            _bits |= (ulong)b << _nbits; _nbits += 8;
        }
    }

    private int GetBits(int n)
    {
        if (n == 0) return 0;
        if (_nbits < n) Refill(n);
        int v = (int)(_bits & ((1UL << n) - 1));
        _bits >>= n; _nbits -= n;
        return v;
    }

    private int Decode(Huffman h)
    {
        if (_nbits < 15) Refill(0);
        int e = h.Fast[(int)(_bits & ((1 << Huffman.FastBits) - 1))];
        if (e != 0)
        {
            int l = e & 15;
            if (l <= _nbits) { _bits >>= l; _nbits -= l; return e >> 4; }
        }
        int code = 0, first = 0, index = 0;
        for (int len = 1; len <= 15; len++)
        {
            if (_nbits == 0) Refill(1);
            code |= (int)(_bits & 1);
            _bits >>= 1; _nbits--;
            int count = h.Count[len];
            if (code - count < first) return h.Symbol[index + (code - first)];
            index += count; first += count; first <<= 1; code <<= 1;
        }
        throw new ZipFormatException("The deflate data has an invalid Huffman code.");
    }

    // ---- decoding -------------------------------------------------------------------------------------------------------

    /// <summary>Decodes into <paramref name="dst"/>. Returns fewer bytes than asked only when the deflate data is finished.</summary>
    public int Read(Span<byte> dst)
    {
        int w = 0;
        while (w < dst.Length)
        {
            switch (_state)
            {
                case State.Done: return w;
                case State.Header: ReadBlockHeader(); break;
                case State.Stored: w += CopyStored(dst.Slice(w)); break;
                default: w += DecodeCodes(dst.Slice(w)); break;
            }
        }
        return w;
    }

    private void EndBlock()
    {
        if (!_final) { _state = State.Header; return; }
        // give back whole bytes read ahead; the partial byte belongs to the deflate data
        _nbits -= _nbits & 7;
        int k = _nbits >> 3;
        if (k > 0) _src.Unread(k);
        _bits = 0; _nbits = 0;
        _state = State.Done;
    }

    private void ReadBlockHeader()
    {
        _final = GetBits(1) == 1;
        int type = GetBits(2);
        switch (type)
        {
            case 0:
            {
                int drop = _nbits & 7;
                _bits >>= drop; _nbits -= drop;
                int len = GetBits(16), nlen = GetBits(16);
                if ((len ^ 0xFFFF) != nlen) throw new ZipFormatException("A stored deflate block has a bad length check.");
                _storedLeft = len;
                _state = State.Stored;
                if (len == 0) EndBlock();
                break;
            }
            case 1: _lit = FixedLit; _dist = FixedDist; _state = State.Codes; break;
            case 2: ReadDynamic(); _state = State.Codes; break;
            default: throw new ZipFormatException("The deflate data has an invalid block type.");
        }
    }

    private void ReadDynamic()
    {
        int nlen = GetBits(5) + 257, ndist = GetBits(5) + 1, ncode = GetBits(4) + 4;
        if (nlen > 286 || ndist > _maxDistSym) throw new ZipFormatException("A dynamic deflate block declares too many codes.");
        Span<byte> cl = stackalloc byte[19];
        cl.Clear();
        for (int i = 0; i < ncode; i++) cl[ClOrder[i]] = (byte)GetBits(3);
        _clen.Build(cl, true);

        int idx = 0, total = nlen + ndist;
        Array.Clear(_lens);
        while (idx < total)
        {
            int sym = Decode(_clen);
            if (sym < 16) { _lens[idx++] = (byte)sym; continue; }
            int rep, val = 0;
            if (sym == 16)
            {
                if (idx == 0) throw new ZipFormatException("A dynamic deflate block repeats a length that is not there.");
                val = _lens[idx - 1];
                rep = 3 + GetBits(2);
            }
            else if (sym == 17) rep = 3 + GetBits(3);
            else rep = 11 + GetBits(7);
            if (idx + rep > total) throw new ZipFormatException("A dynamic deflate block has too many code lengths.");
            while (rep-- > 0) _lens[idx++] = (byte)val;
        }
        if (_lens[256] == 0) throw new ZipFormatException("A dynamic deflate block has no end-of-block code.");
        _dynLit.Build(new ReadOnlySpan<byte>(_lens, 0, nlen), false);
        _dynDist.Build(new ReadOnlySpan<byte>(_lens, nlen, ndist), false);
        _lit = _dynLit; _dist = _dynDist;
    }

    private int CopyStored(Span<byte> dst)
    {
        int n = Math.Min(_storedLeft, dst.Length), done = 0;
        while (done < n && _nbits >= 8)
        {
            byte b = (byte)_bits;
            _bits >>= 8; _nbits -= 8;
            Emit(dst, done++, b);
        }
        while (done < n)
        {
            if (!_src.Ensure()) throw Truncated();
            var buf = _src.Buffered;
            int take = Math.Min(n - done, buf.Length);
            for (int i = 0; i < take; i++) Emit(dst, done + i, buf[i]);
            _src.Advance(take);
            done += take;
        }
        _storedLeft -= n;
        if (_storedLeft == 0) EndBlock();
        return n;
    }

    private void Emit(Span<byte> dst, int at, byte b)
    {
        dst[at] = b;
        _win[_wpos] = b;
        _wpos = (_wpos + 1) & _winMask;
        _total++;
    }

    private int DecodeCodes(Span<byte> dst)
    {
        int w = 0;
        while (w < dst.Length)
        {
            if (_matchLen > 0)
            {
                int n = Math.Min(_matchLen, dst.Length - w);
                for (int i = 0; i < n; i++) Emit(dst, w + i, _win[(_wpos - _matchDist) & _winMask]);
                w += n; _matchLen -= n;
                continue;
            }
            int sym = Decode(_lit);
            if (sym < 256) { Emit(dst, w++, (byte)sym); continue; }
            if (sym == 256) { EndBlock(); return w; }
            sym -= 257;
            if (sym >= 29) throw new ZipFormatException("The deflate data has an invalid length code.");
            int len = _d64 && sym == 28 ? 3 + GetBits(16) : LenBase[sym] + GetBits(LenExtra[sym]);
            int dsym = Decode(_dist);
            if (dsym >= _maxDistSym) throw new ZipFormatException("The deflate data has an invalid distance code.");
            int dist = _distBase[dsym] + GetBits(_distExtra[dsym]);
            if (dist > _total) throw new ZipFormatException("The deflate data has a distance that reaches before its start.");
            _matchLen = len; _matchDist = dist;
        }
        return w;
    }
}
