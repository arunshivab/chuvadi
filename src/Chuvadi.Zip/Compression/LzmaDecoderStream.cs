using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Chuvadi.Zip.Compression;

/// <summary>Options for <see cref="LzmaDecoderStream"/>.</summary>
public sealed class LzmaDecoderOptions
{
    /// <summary>
    /// Largest dictionary window the decoder will allocate, in bytes. The window is never larger than the declared output
    /// size, so a header that claims a huge dictionary costs nothing when the output is small. Default 64 MiB; null = no cap.
    /// Exceeding it throws <see cref="ZipLimitExceededException"/> (<see cref="ZipLimit.DictionaryBytes"/>).
    /// </summary>
    public long? MaxDictionaryBytes { get; init; } = 64L * 1024 * 1024;
    /// <summary>
    /// Largest number of bytes the decoder will produce. Needed when the output size is not known, so that a small stream
    /// cannot expand without bound. Exceeding it throws <see cref="ZipLimitExceededException"/> (<see cref="ZipLimit.EntryBytes"/>).
    /// </summary>
    public long? MaxOutputBytes { get; init; }
    /// <summary>Leave the input stream open when the decoder is disposed. Default false.</summary>
    public bool LeaveOpen { get; init; }
}

/// <summary>
/// Decoder for raw LZMA data (the range-coded stream without the 13-byte ".lzma" header), as used by zip method 14 and
/// by 7z. Written from the public LZMA specification. It never reads or writes outside its own buffers, checks every match
/// distance, and turns damaged or truncated input into <see cref="ZipFormatException"/> / <see cref="ZipIntegrityException"/>.
/// LZMA has no checksum of its own: wrong data of the right size is possible, so check a CRC around it. Since 1.1.0.
/// </summary>
public sealed class LzmaDecoderStream : Stream
{
    /// <summary>The length of the LZMA properties: one byte (lc, lp, pb) and a 4-byte little-endian dictionary size.</summary>
    public const int PropertiesLength = 5;

    private const int NumStates = 12;
    private const int NumPosBitsMax = 4;
    private const int NumLenToPosStates = 4;
    private const int NumAlignBits = 4;
    private const int EndPosModelIndex = 14;
    private const int NumFullDistances = 1 << (EndPosModelIndex >> 1);
    private const int MatchMinLen = 2;
    private const uint Top = 1u << 24;

    private Stream? _input;
    private readonly bool _leaveOpen;
    private int _lc, _lp, _pb;
    private readonly long _declared;          // declared output size, or -1
    private readonly long? _maxOutput;

    // sliding window
    private byte[] _win;
    private int _pos;
    private long _total;                       // bytes produced

    // range decoder
    private uint _range, _code;
    private byte[] _in = new byte[16384];
    private int _inPos, _inLen;
    private long _consumed;
    private bool _started, _ended;

    // model
    private readonly ushort[] _isMatch = new ushort[NumStates << NumPosBitsMax];
    private readonly ushort[] _isRep = new ushort[NumStates];
    private readonly ushort[] _isRepG0 = new ushort[NumStates];
    private readonly ushort[] _isRepG1 = new ushort[NumStates];
    private readonly ushort[] _isRepG2 = new ushort[NumStates];
    private readonly ushort[] _isRep0Long = new ushort[NumStates << NumPosBitsMax];
    private readonly ushort[] _posSlot = new ushort[NumLenToPosStates << 6];
    private readonly ushort[] _posDec = new ushort[1 + NumFullDistances - EndPosModelIndex];
    private readonly ushort[] _align = new ushort[1 << NumAlignBits];
    private readonly LenModel _len = new();
    private readonly LenModel _repLen = new();
    private ushort[] _lit;

    private int _state;
    private uint _rep0, _rep1, _rep2, _rep3;
    private int _matchLeft;                    // bytes of a match still to copy

    // LZMA2 chunk mode (used only by Lzma2DecoderStream)
    private readonly bool _lzma2;
    private long _dictStart;                   // _total at the last dictionary reset: positions and distances count from here
    private long _limit = -1;                  // LZMA1: the declared size. LZMA2: the end of the current chunk

    private sealed class LenModel
    {
        public ushort Choice = 1024, Choice2 = 1024;
        public readonly ushort[] Low = new ushort[16 << 3];
        public readonly ushort[] Mid = new ushort[16 << 3];
        public readonly ushort[] High = new ushort[256];
        public LenModel() => Reset();
        public void Reset()
        {
            Choice = 1024; Choice2 = 1024;
            Array.Fill(Low, (ushort)1024); Array.Fill(Mid, (ushort)1024); Array.Fill(High, (ushort)1024);
        }
    }

    /// <summary>
    /// Creates a decoder. <paramref name="properties"/> are the 5 property bytes. <paramref name="uncompressedSize"/> is the
    /// declared output size, or -1 when unknown (the stream must then end with the LZMA end marker).
    /// </summary>
    public LzmaDecoderStream(Stream input, ReadOnlySpan<byte> properties, long uncompressedSize = -1, LzmaDecoderOptions? options = null)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream must be readable.", nameof(input));
        if (properties.Length != PropertiesLength) throw new ArgumentException("LZMA properties must be exactly 5 bytes.", nameof(properties));
        if (uncompressedSize < -1) throw new ArgumentOutOfRangeException(nameof(uncompressedSize));
        options ??= new LzmaDecoderOptions();

        int d = properties[0];
        if (d >= 9 * 5 * 5) throw new ZipFormatException("The LZMA properties byte is invalid.");
        _lc = d % 9; d /= 9; _lp = d % 5; _pb = d / 5;
        uint dict = (uint)(properties[1] | properties[2] << 8 | properties[3] << 16 | properties[4] << 24);
        if (dict < 4096) dict = 4096;

        _declared = uncompressedSize;
        _limit = uncompressedSize;
        _maxOutput = options.MaxOutputBytes;
        long window = dict;
        if (uncompressedSize >= 0 && uncompressedSize < window) window = Math.Max(uncompressedSize, 1);
        if (options.MaxDictionaryBytes is long cap && window > cap)
            throw new ZipLimitExceededException(ZipLimit.DictionaryBytes, cap,
                $"The LZMA stream needs a {window}-byte dictionary window, over the limit of {cap}.");
        if (window > Array.MaxLength)
            throw new ZipUnsupportedException("The LZMA dictionary is too large for this platform.");
        _win = new byte[window];

        _input = input;
        _leaveOpen = options.LeaveOpen;
        _lit = new ushort[0x300 << (_lc + _lp)];
        Init();
    }

    /// <summary>Engine for <see cref="Lzma2DecoderStream"/>: no input stream of its own; chunks are handed in whole.</summary>
    internal LzmaDecoderStream(long dictionarySize, long declaredTotal, LzmaDecoderOptions options)
    {
        _lzma2 = true;
        _declared = declaredTotal;
        _maxOutput = options.MaxOutputBytes;
        _lit = Array.Empty<ushort>();
        long window = dictionarySize;
        if (declaredTotal >= 0 && declaredTotal < window) window = Math.Max(declaredTotal, 1);
        if (options.MaxDictionaryBytes is long cap && window > cap)
            throw new ZipLimitExceededException(ZipLimit.DictionaryBytes, cap,
                $"The LZMA2 stream needs a {window}-byte dictionary window, over the limit of {cap}.");
        if (window > Array.MaxLength)
            throw new ZipUnsupportedException("The LZMA2 dictionary is too large for this platform.");
        _win = new byte[window];
        _in = Array.Empty<byte>();
    }

    internal long TotalProduced => _total;

    internal void Lzma2SetProperties(int d)
    {
        if (d >= 9 * 5 * 5) throw new ZipFormatException("The LZMA2 properties byte is invalid.");
        int lc = d % 9; d /= 9; int lp = d % 5; int pb = d / 5;
        if (lc + lp > 4) throw new ZipFormatException("The LZMA2 properties byte is invalid (lc + lp is more than 4).");
        _lc = lc; _lp = lp; _pb = pb;
        _lit = new ushort[0x300 << (lc + lp)];
    }

    internal void Lzma2ResetState() => Init();

    internal void Lzma2ResetDictionary() { _dictStart = _total; _matchLeft = 0; }

    /// <summary>Starts an LZMA chunk: its <paramref name="packed"/> bytes (the whole range-coded part) and its unpacked size.</summary>
    internal void Lzma2BeginChunk(byte[] packed, int length, long unpackedSize)
    {
        _in = packed; _inPos = 0; _inLen = length;
        _limit = _total + unpackedSize;
        StartRangeDecoder();
    }

    internal bool Lzma2ChunkDone => _total >= _limit && _matchLeft == 0;

    internal void Lzma2EndChunk()
    {
        if (_code != 0 || _inPos != _inLen)
            throw new ZipFormatException("The LZMA2 chunk does not end where its header says.");
    }

    /// <summary>Appends bytes of an uncompressed chunk to the window.</summary>
    internal void Lzma2AppendRaw(ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            _win[_pos] = b;
            if (++_pos == _win.Length) _pos = 0;
        }
        _total += data.Length;
    }

    private void Init()
    {
        const ushort P = 1024;
        Array.Fill(_isMatch, P); Array.Fill(_isRep, P); Array.Fill(_isRepG0, P); Array.Fill(_isRepG1, P); Array.Fill(_isRepG2, P);
        Array.Fill(_isRep0Long, P); Array.Fill(_posSlot, P); Array.Fill(_posDec, P); Array.Fill(_align, P); Array.Fill(_lit, P);
        _len.Reset(); _repLen.Reset();
        _state = 0; _rep0 = _rep1 = _rep2 = _rep3 = 0;
    }

    /// <summary>Bytes consumed from the input so far (including those read ahead into the range decoder).</summary>
    public long CompressedBytesRead => _consumed;

    // ---- Stream -------------------------------------------------------------------------------------------------

    public override bool CanRead => _input is not null;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _total; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (buffer is null) throw new ArgumentNullException(nameof(buffer));
        return Read(buffer.AsSpan(offset, count));
    }

    /// <summary>Decoding is CPU-bound and reads the input synchronously; this completes synchronously.</summary>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromCanceled<int>(cancellationToken);
        try { return new ValueTask<int>(Read(buffer.Span)); }
        catch (Exception ex) { return ValueTask.FromException<int>(ex); }
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(Span<byte> dest)
    {
        if (_input is null && !_lzma2) throw new ObjectDisposedException(nameof(LzmaDecoderStream));
        int written = 0;
        if (dest.IsEmpty) return 0;
        if (!_started && !_lzma2) { StartRangeDecoder(); _started = true; }

        while (written < dest.Length)
        {
            if (_matchLeft > 0)
            {
                int n = Math.Min(_matchLeft, dest.Length - written);
                uint dist = _rep0 + 1;
                for (int i = 0; i < n; i++)
                {
                    int src = _pos - (int)dist;
                    if (src < 0) src += _win.Length;
                    byte b = _win[src];
                    _win[_pos] = b;
                    if (++_pos == _win.Length) _pos = 0;
                    dest[written++] = b;
                }
                _total += n;
                _matchLeft -= n;
                continue;
            }
            if (_ended) break;
            if (_lzma2) { if (_total >= _limit) break; }
            else if (_declared >= 0 && _total >= _declared) { _ended = true; break; }

            int produced = DecodeSymbol(out byte lit);
            if (produced == 0)                                // end marker
            {
                if (_lzma2) throw new ZipFormatException("An LZMA2 chunk contains an LZMA end marker.");
                _ended = true;
                if (_declared >= 0 && _total < _declared)
                    throw new ZipIntegrityException($"The LZMA data ends after {_total} bytes, but {_declared} were declared.");
                break;
            }
            if (produced == 1) { dest[written++] = lit; }
            // produced > 1: _matchLeft was set; the copy loop above emits it
        }
        return written;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _input is not null)
        {
            if (!_leaveOpen) _input.Dispose();
            _input = null;
        }
        base.Dispose(disposing);
    }

    // ---- range decoder -------------------------------------------------------------------------------------------

    private byte NextByte()
    {
        if (_inPos == _inLen)
        {
            if (_input is null) throw new ZipIntegrityException("The LZMA2 chunk is cut short.");
            int n = _input.Read(_in, 0, _in.Length);
            if (n <= 0) throw new ZipIntegrityException("The LZMA data is cut short.");
            _inPos = 0; _inLen = n;
        }
        _consumed++;
        return _in[_inPos++];
    }

    private void StartRangeDecoder()
    {
        if (NextByte() != 0) throw new ZipFormatException("The LZMA data does not start with a zero byte.");
        _code = 0; _range = 0xFFFFFFFF;
        for (int i = 0; i < 4; i++) _code = (_code << 8) | NextByte();
        if (_code == _range) throw new ZipFormatException("The LZMA data is damaged.");
    }

    private void Normalize()
    {
        if (_range < Top) { _range <<= 8; _code = (_code << 8) | NextByte(); }
    }

    private int Bit(ushort[] probs, int index)
    {
        uint p = probs[index];
        uint bound = (_range >> 11) * p;
        int bit;
        if (_code < bound) { _range = bound; probs[index] = (ushort)(p + ((2048 - p) >> 5)); bit = 0; }
        else { _range -= bound; _code -= bound; probs[index] = (ushort)(p - (p >> 5)); bit = 1; }
        Normalize();
        return bit;
    }

    private uint DirectBits(int count)
    {
        uint res = 0;
        for (int i = 0; i < count; i++)
        {
            _range >>= 1;
            _code -= _range;
            uint t = 0u - (_code >> 31);
            _code += _range & t;
            if (_code == _range) throw new ZipFormatException("The LZMA data is damaged.");
            Normalize();
            res = (res << 1) + t + 1;
        }
        return res;
    }

    private uint BitTree(ushort[] probs, int offset, int bits)
    {
        uint m = 1;
        for (int i = 0; i < bits; i++) m = (m << 1) + (uint)Bit(probs, offset + (int)m);
        return m - (1u << bits);
    }

    private uint BitTreeReverse(ushort[] probs, int offset, int bits)
    {
        uint m = 1, sym = 0;
        for (int i = 0; i < bits; i++)
        {
            int b = Bit(probs, offset + (int)m);
            m = (m << 1) + (uint)b;
            sym |= (uint)b << i;
        }
        return sym;
    }

    private uint DecodeLen(LenModel lm, int posState)
    {
        if (Bit1(ref lm.Choice) == 0) return BitTree(lm.Low, posState << 3, 3);
        if (Bit1(ref lm.Choice2) == 0) return 8 + BitTree(lm.Mid, posState << 3, 3);
        return 16 + BitTree(lm.High, 0, 8);
    }

    private int Bit1(ref ushort prob)
    {
        uint p = prob;
        uint bound = (_range >> 11) * p;
        int bit;
        if (_code < bound) { _range = bound; prob = (ushort)(p + ((2048 - p) >> 5)); bit = 0; }
        else { _range -= bound; _code -= bound; prob = (ushort)(p - (p >> 5)); bit = 1; }
        Normalize();
        return bit;
    }

    // ---- symbol decoding -------------------------------------------------------------------------------------------

    /// <summary>
    /// Decodes one symbol. Returns 0 for the end marker, 1 for a literal (<paramref name="lit"/>, already in the window),
    /// or a value above 1 for a match (the bytes are queued in <c>_matchLeft</c> and the first byte is not yet copied).
    /// </summary>
    private int DecodeSymbol(out byte lit)
    {
        lit = 0;
        int posState = (int)(_total - _dictStart) & ((1 << _pb) - 1);

        if (Bit(_isMatch, (_state << NumPosBitsMax) + posState) == 0)
        {
            if (_maxOutput is long mo && _total + 1 > mo) throw OutputLimit(mo);
            byte prev = _total > _dictStart ? _win[_pos == 0 ? _win.Length - 1 : _pos - 1] : (byte)0;
            int litState = (((int)(_total - _dictStart) & ((1 << _lp) - 1)) << _lc) + (prev >> (8 - _lc));
            int baseIdx = 0x300 * litState;
            uint symbol = 1;
            if (_state >= 7)
            {
                int src = _pos - (int)(_rep0 + 1);
                if (src < 0) src += _win.Length;
                uint matchByte = _win[src];
                do
                {
                    uint matchBit = (matchByte >> 7) & 1;
                    matchByte <<= 1;
                    uint bit = (uint)Bit(_lit, baseIdx + (int)(((1 + matchBit) << 8) + symbol));
                    symbol = (symbol << 1) | bit;
                    if (matchBit != bit) break;
                } while (symbol < 0x100);
            }
            while (symbol < 0x100) symbol = (symbol << 1) | (uint)Bit(_lit, baseIdx + (int)symbol);
            lit = (byte)symbol;
            _state = _state < 4 ? 0 : _state < 10 ? _state - 3 : _state - 6;
            _win[_pos] = lit;
            if (++_pos == _win.Length) _pos = 0;
            _total++;
            return 1;
        }

        uint len;
        if (Bit(_isRep, _state) == 0)
        {
            _rep3 = _rep2; _rep2 = _rep1; _rep1 = _rep0;
            len = DecodeLen(_len, posState);
            _state = _state < 7 ? 7 : 10;
            _rep0 = DecodeDistance(len);
            if (_rep0 == 0xFFFFFFFF)
            {
                if (_code != 0) throw new ZipFormatException("The LZMA end marker is damaged.");
                return 0;
            }
        }
        else
        {
            if (_total == _dictStart) throw new ZipFormatException("The LZMA data is damaged (a repeat match before any output).");
            if (Bit(_isRepG0, _state) == 0)
            {
                if (Bit(_isRep0Long, (_state << NumPosBitsMax) + posState) == 0)
                {
                    // short rep: one byte at distance rep0
                    CheckDistance(_rep0);
                    if (_maxOutput is long mo2 && _total + 1 > mo2) throw OutputLimit(mo2);
                    _state = _state < 7 ? 9 : 11;
                    int src = _pos - (int)(_rep0 + 1);
                    if (src < 0) src += _win.Length;
                    lit = _win[src];
                    _win[_pos] = lit;
                    if (++_pos == _win.Length) _pos = 0;
                    _total++;
                    return 1;
                }
            }
            else
            {
                uint dist;
                if (Bit(_isRepG1, _state) == 0) dist = _rep1;
                else
                {
                    if (Bit(_isRepG2, _state) == 0) dist = _rep2;
                    else { dist = _rep3; _rep3 = _rep2; }
                    _rep2 = _rep1;
                }
                _rep1 = _rep0;
                _rep0 = dist;
            }
            len = DecodeLen(_repLen, posState);
            _state = _state < 7 ? 8 : 11;
        }

        CheckDistance(_rep0);
        long length = len + MatchMinLen;
        if (_limit >= 0 && _total + length > _limit)
        {
            if (_lzma2) throw new ZipFormatException("An LZMA2 match runs past the end of its chunk.");
            length = _limit - _total;       // the declared size is the authority
        }
        if (_maxOutput is long mo3 && _total + length > mo3) throw OutputLimit(mo3);
        _matchLeft = (int)length;
        return 2;
    }

    private uint DecodeDistance(uint len)
    {
        int lenState = (int)Math.Min(len, NumLenToPosStates - 1);
        uint posSlot = BitTree(_posSlot, lenState << 6, 6);
        if (posSlot < 4) return posSlot;
        int numDirect = (int)((posSlot >> 1) - 1);
        uint dist = (2 | (posSlot & 1)) << numDirect;
        if (posSlot < EndPosModelIndex)
            dist += BitTreeReverse(_posDec, (int)(dist - posSlot), numDirect);
        else
        {
            dist += DirectBits(numDirect - NumAlignBits) << NumAlignBits;
            dist += BitTreeReverse(_align, 0, NumAlignBits);
        }
        return dist;
    }

    private void CheckDistance(uint rep0)
    {
        long dist = (long)rep0 + 1;
        if (dist > _total - _dictStart || dist > _win.Length)
            throw new ZipFormatException("The LZMA data is damaged (a match reaches before the start of the data).");
    }

    private static ZipLimitExceededException OutputLimit(long max)
        => new(ZipLimit.EntryBytes, max, $"The LZMA stream would produce more than the limit of {max} bytes.");
}
