using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chuvadi.Zip.Compression;

namespace Chuvadi.Zip;

/// <summary>
/// A read-only stream of the decompressed bytes of bzip2 data (a .bz2 file, or zip method 12). A managed decoder written from the
/// public description of the bzip2 format (blocks of Burrows-Wheeler transformed, move-to-front and Huffman coded data, each
/// with a CRC-32, and a combined CRC-32 at the end). It checks every block CRC and the combined CRC, rejects counts and
/// indexes that are out of range, and turns damaged or truncated input into <see cref="ZipFormatException"/> /
/// <see cref="ZipIntegrityException"/>. Concatenated streams are read as one. The same <see cref="ZipExtractionLimits"/> as zip
/// apply. A block marked "randomised" (an obsolete bzip2 0.9.0 feature that no current compressor writes) is refused with
/// <see cref="ZipUnsupportedException"/>. A block's bytes are returned before that block's CRC is verified (as the bzip2 tool does); the
/// error is raised by the read that returns the block's last byte. Since 1.2.0.
/// </summary>
public sealed class BZip2DecoderStream : Stream
{
    private const int MaxGroups = 6, MaxAlpha = 258, MaxCodeLen = 20, GroupSize = 50, MaxSelectors = 18002;
    private const ulong BlockMagic = 0x314159265359UL, EndMagic = 0x177245385090UL;

    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i << 24;
            for (int k = 0; k < 8; k++) c = (c & 0x80000000) != 0 ? (c << 1) ^ 0x04C11DB7u : c << 1;
            t[i] = c;
        }
        return t;
    }

    private Stream? _input;
    private readonly ByteSource _src;
    private readonly BZip2ReaderOptions _options;
    private readonly ZipExtractionLimits _limits;
    private readonly bool _leaveOpen;

    // bit reader (most significant bit first)
    private ulong _bitBuf;
    private int _bitCnt;

    // stream state
    private int _streams;
    private bool _inStream, _finished;
    private int _blockSizeMax;
    private uint _combinedCrc;
    private long _totalOut;

    // block state
    private uint[] _tt = Array.Empty<uint>();
    private int _blockLen, _outPos;
    private uint _tPos, _blockCrcStored, _blockCrc;
    private bool _inBlock;
    private int _last = -1, _runLen, _repeatLeft;
    private byte _repeatByte;

    // tables reused per block
    private readonly byte[] _seqToUnseq = new byte[256];
    private readonly byte[] _selectors = new byte[MaxSelectors];
    private readonly byte[,] _lens = new byte[MaxGroups, MaxAlpha];
    private readonly int[][] _limit = new int[MaxGroups][], _base = new int[MaxGroups][], _perm = new int[MaxGroups][];
    private readonly int[] _minLen = new int[MaxGroups];
    private readonly int[] _unzftab = new int[256];
    private readonly byte[] _mtf = new byte[256];

    /// <summary>Reads bzip2 data from <paramref name="input"/>, which must be readable. It does not need to seek.</summary>
    public BZip2DecoderStream(Stream input, BZip2ReaderOptions? options = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream must be readable.", nameof(input));
        _options = options ?? new BZip2ReaderOptions();
        if (_options.MaxStreams < 1) throw new ArgumentOutOfRangeException(nameof(options), "MaxStreams must be at least 1.");
        _limits = _options.Limits;
        _leaveOpen = _options.LeaveOpen;
        _src = new ByteSource(input);
        for (int i = 0; i < MaxGroups; i++) { _limit[i] = new int[MaxCodeLen + 4]; _base[i] = new int[MaxCodeLen + 4]; _perm[i] = new int[MaxAlpha]; }
    }

    /// <summary>Streams read so far (a normal .bz2 file has one).</summary>
    public int StreamCount => _streams;
    /// <summary>Compressed bytes taken from the input so far.</summary>
    public long CompressedBytesRead => _src.Consumed;
    /// <summary>Decompressed bytes produced so far.</summary>
    public long BytesProduced => _totalOut;

    // ---- Stream -------------------------------------------------------------------------------------------------

    public override bool CanRead => _input is not null;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _totalOut; set => throw new NotSupportedException(); }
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
        if (_input is null) throw new ObjectDisposedException(nameof(BZip2DecoderStream));
        int written = 0;
        while (written < dest.Length)
        {
            if (_repeatLeft > 0)
            {
                int n = Math.Min(_repeatLeft, dest.Length - written);
                byte b = _repeatByte;
                dest.Slice(written, n).Fill(b);
                uint crc = _blockCrc;
                for (int i = 0; i < n; i++) crc = (crc << 8) ^ CrcTable[(crc >> 24) ^ b];
                _blockCrc = crc;
                written += n; _repeatLeft -= n; _totalOut += n;
                CheckLimits();
                continue;
            }
            if (!_inBlock)
            {
                if (_finished || !NextBlock()) break;
                continue;
            }
            if (_outPos == _blockLen) { EndBlock(); continue; }

            // the next byte of the block, undoing the Burrows-Wheeler transform
            _tPos = _tt[_tPos];
            int ch = (int)(_tPos & 0xFF);
            _tPos >>= 8;
            _outPos++;

            if (_runLen == 4)
            {
                // the byte after four equal bytes is a repeat count (0 to 255) for them; the run then starts afresh
                _repeatByte = (byte)_last; _repeatLeft = ch; _last = -1; _runLen = 0;
                continue;
            }
            if (ch == _last) _runLen++; else { _last = ch; _runLen = 1; }
            dest[written++] = (byte)ch;
            _blockCrc = (_blockCrc << 8) ^ CrcTable[(_blockCrc >> 24) ^ (uint)ch];
            _totalOut++;
            CheckLimits();
        }
        // The last byte of a block was just produced: check its CRC (and, if it was the last block, the stream's combined CRC)
        // in this very Read, so a caller that reads exactly the expected size and stops still learns about damage (1.2.0).
        if (_inBlock && _repeatLeft == 0 && _outPos == _blockLen) EndBlock();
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

    // ---- limits -------------------------------------------------------------------------------------------------

    private void CheckLimits()
    {
        var l = _limits;
        if (l.MaxEntryBytes is long me && _totalOut > me)
            throw new ZipLimitExceededException(ZipLimit.EntryBytes, me, $"The bzip2 data produced more than the limit of {me} bytes.");
        if (l.MaxTotalBytes is long mt && _totalOut > mt)
            throw new ZipLimitExceededException(ZipLimit.TotalBytes, mt, $"The bzip2 data produced more than {mt} bytes in total.");
        if (_totalOut > ZipExtractionLimits.RatioFloorBytes)
        {
            long consumed = Math.Max(1, _src.Consumed);
            double r = (double)_totalOut / consumed;
            if (l.MaxCompressionRatio is double mr && r > mr)
                throw new ZipLimitExceededException(ZipLimit.CompressionRatio, (long)mr, $"The bzip2 data has a compression ratio of {r:F0}:1, exceeding the limit of {mr:F0}:1.");
            if (l.MaxTotalCompressionRatio is double tr && r > tr)
                throw new ZipLimitExceededException(ZipLimit.TotalCompressionRatio, (long)tr, $"The bzip2 data has a compression ratio of {r:F0}:1, exceeding the limit of {tr:F0}:1.");
        }
    }

    // ---- bits ---------------------------------------------------------------------------------------------------

    private static ZipIntegrityException Truncated() => new("The bzip2 data is cut short.");

    /// <summary>Reads <paramref name="n"/> bits (0 to 32), most significant first. Never reads a byte it does not need.</summary>
    private uint Bits(int n)
    {
        while (_bitCnt < n)
        {
            int b = _src.ReadByte();
            if (b < 0) throw Truncated();
            _bitBuf = (_bitBuf << 8) | (uint)b;
            _bitCnt += 8;
        }
        _bitCnt -= n;
        return (uint)((_bitBuf >> _bitCnt) & ((1UL << n) - 1));
    }

    // ---- streams and blocks -------------------------------------------------------------------------------------

    /// <summary>Starts the next block. Returns false at the end of the data.</summary>
    private bool NextBlock()
    {
        while (true)
        {
            if (!_inStream && !OpenStream()) { _finished = true; return false; }
            if (!_haveMagic) ReadMagic();
            _haveMagic = false;
            if (_magic == BlockMagic) { ReadBlock(); _inBlock = true; return true; }
            FinishStream();
        }
    }

    private ulong _magic;
    private bool _haveMagic;

    /// <summary>Reads the 48-bit magic that starts a block or ends the stream. Anything else is a format error.</summary>
    private void ReadMagic()
    {
        _magic = ((ulong)Bits(24) << 24) | Bits(24);
        if (_magic != BlockMagic && _magic != EndMagic) throw new ZipFormatException("The bzip2 data has an invalid block header.");
        _haveMagic = true;
    }

    /// <summary>Reads the combined CRC after the end-of-stream magic and ends the stream.</summary>
    private void FinishStream()
    {
        uint stored = Bits(32);
        if (stored != _combinedCrc)
            throw new ZipIntegrityException($"The bzip2 stream fails its combined CRC-32 (stored 0x{stored:X8}, computed 0x{_combinedCrc:X8}).");
        _bitCnt = 0; _bitBuf = 0;           // the stream ends on a byte boundary
        _inStream = false;
        _haveMagic = false;
    }

    /// <summary>Reads the "BZh1".."BZh9" signature of the first or the next stream. Returns false when there is none.</summary>
    private bool OpenStream()
    {
        var sig = new byte[4];
        int got = 0;
        while (got < 4) { int b = _src.ReadByte(); if (b < 0) break; sig[got++] = (byte)b; }
        if (_streams == 0)
        {
            if (got < 4) throw got == 0 ? Truncated() : new ZipFormatException("The data is not bzip2 data (no BZh signature).");
            if (!IsSignature(sig)) throw new ZipFormatException("The data is not bzip2 data (no BZh signature).");
        }
        else
        {
            if (got == 0) return false;
            if (got < 4 || !IsSignature(sig))
            {
                if (_options.AllowTrailingData) { _src.Unread(got); return false; }
                throw new ZipFormatException("The bzip2 data has bytes after its last stream that are not another stream.");
            }
            if (_streams >= _options.MaxStreams)
                throw new ZipLimitExceededException(ZipLimit.MemberCount, _options.MaxStreams, $"The bzip2 data has more than {_options.MaxStreams} streams.");
        }
        _streams++;
        _blockSizeMax = (sig[3] - '0') * 100000;
        if (_tt.Length < _blockSizeMax) _tt = new uint[_blockSizeMax];
        _combinedCrc = 0;
        _inStream = true;
        return true;
    }

    private static bool IsSignature(byte[] s) => s[0] == (byte)'B' && s[1] == (byte)'Z' && s[2] == (byte)'h' && s[3] >= (byte)'1' && s[3] <= (byte)'9';

    private void EndBlock()
    {
        uint crc = ~_blockCrc;
        if (crc != _blockCrcStored)
            throw new ZipIntegrityException($"A bzip2 block fails its CRC-32 (stored 0x{_blockCrcStored:X8}, computed 0x{crc:X8}).");
        _combinedCrc = ((_combinedCrc << 1) | (_combinedCrc >> 31)) ^ crc;
        _inBlock = false;
        // Look at what follows the block now: the end of the stream (check its combined CRC) or the next block.
        ReadMagic();
        if (_magic == EndMagic) { _haveMagic = false; FinishStream(); }
    }

    private void ReadBlock()
    {
        _blockCrcStored = Bits(32);
        if (Bits(1) != 0)
            throw new ZipUnsupportedException("The bzip2 data has a randomised block (an obsolete bzip2 0.9.0 feature), which is not supported.");
        int origPtr = (int)Bits(24);

        // which byte values occur
        uint used16 = Bits(16);
        int nInUse = 0;
        for (int i = 0; i < 16; i++)
        {
            if ((used16 & (0x8000u >> i)) == 0) continue;
            uint bits = Bits(16);
            for (int j = 0; j < 16; j++)
                if ((bits & (0x8000u >> j)) != 0) _seqToUnseq[nInUse++] = (byte)(i * 16 + j);
        }
        if (nInUse == 0) throw new ZipFormatException("A bzip2 block uses no byte values.");
        int alphaSize = nInUse + 2;

        // the Huffman tables and which one codes each group of 50 symbols
        int nGroups = (int)Bits(3);
        if (nGroups < 2 || nGroups > MaxGroups) throw new ZipFormatException("A bzip2 block has an invalid number of Huffman tables.");
        int nSelectors = (int)Bits(15);
        if (nSelectors < 1) throw new ZipFormatException("A bzip2 block has no selectors.");
        Span<byte> pos = stackalloc byte[MaxGroups];
        for (int i = 0; i < nGroups; i++) pos[i] = (byte)i;
        for (int i = 0; i < nSelectors; i++)
        {
            int j = 0;
            while (Bits(1) == 1) { j++; if (j >= nGroups) throw new ZipFormatException("A bzip2 block has an invalid selector."); }
            byte tmp = pos[j];
            for (int k = j; k > 0; k--) pos[k] = pos[k - 1];
            pos[0] = tmp;
            if (i < MaxSelectors) _selectors[i] = tmp;       // selectors past 18002 are read and ignored, as bzip2 does
        }
        if (nSelectors > MaxSelectors) nSelectors = MaxSelectors;

        for (int t = 0; t < nGroups; t++)
        {
            int curr = (int)Bits(5);
            for (int i = 0; i < alphaSize; i++)
            {
                while (true)
                {
                    if (curr < 1 || curr > MaxCodeLen) throw new ZipFormatException("A bzip2 block has an invalid code length.");
                    if (Bits(1) == 0) break;
                    curr += Bits(1) == 0 ? 1 : -1;
                }
                _lens[t, i] = (byte)curr;
            }
            BuildTable(t, alphaSize);
        }

        // the symbols: run lengths of the front of the move-to-front list (RUNA, RUNB), list positions, and end of block
        int eob = nInUse + 1;
        int nblockMax = _blockSizeMax;
        Array.Clear(_unzftab);
        for (int i = 0; i < nInUse; i++) _mtf[i] = (byte)i;
        int nblock = 0, groupNo = -1, groupPos = 0, table = 0;
        long es = -1, run = 1;
        while (true)
        {
            if (groupPos == 0)
            {
                groupNo++;
                if (groupNo >= nSelectors) throw new ZipFormatException("A bzip2 block has more symbols than selectors.");
                groupPos = GroupSize;
                table = _selectors[groupNo];
            }
            groupPos--;
            int sym = DecodeSymbol(table);

            if (sym == 0 || sym == 1)                       // RUNA, RUNB: a bijective base-2 run length
            {
                if (es == -1) { es = 0; run = 1; }
                es += (sym == 0 ? 1 : 2) * run;
                run <<= 1;
                if (run >= 2 * 1024 * 1024) throw new ZipFormatException("A bzip2 block has a run that is too long.");
                continue;
            }
            if (es != -1)
            {
                byte uc = _seqToUnseq[_mtf[0]];
                _unzftab[uc] += (int)es;
                if (es > nblockMax - nblock) throw new ZipFormatException("A bzip2 block has more data than its declared size.");
                for (long k = 0; k < es; k++) _tt[nblock++] = uc;
                es = -1;
            }
            if (sym == eob) break;

            if (nblock >= nblockMax) throw new ZipFormatException("A bzip2 block has more data than its declared size.");
            int nn = sym - 1;
            byte v = _mtf[nn];
            Buffer.BlockCopy(_mtf, 0, _mtf, 1, nn);
            _mtf[0] = v;
            byte u = _seqToUnseq[v];
            _unzftab[u]++;
            _tt[nblock++] = u;
        }

        if (origPtr < 0 || origPtr >= nblock) throw new ZipFormatException("A bzip2 block has an invalid starting position.");

        // the inverse transform: link each position to the next
        Span<int> cftab = stackalloc int[257];
        cftab[0] = 0;
        for (int i = 1; i <= 256; i++) cftab[i] = cftab[i - 1] + _unzftab[i - 1];
        for (int i = 0; i <= 256; i++)
            if (cftab[i] < 0 || cftab[i] > nblock) throw new ZipFormatException("A bzip2 block has inconsistent counts.");
        for (int i = 0; i < nblock; i++)
        {
            int uc = (int)(_tt[i] & 0xFF);
            _tt[cftab[uc]] |= (uint)i << 8;
            cftab[uc]++;
        }

        _tPos = _tt[origPtr] >> 8;
        _blockLen = nblock; _outPos = 0;
        _blockCrc = 0xFFFFFFFF;
        _last = -1; _runLen = 0; _repeatLeft = 0;
    }

    private void BuildTable(int t, int alphaSize)
    {
        int minLen = 32, maxLen = 0;
        for (int i = 0; i < alphaSize; i++)
        {
            if (_lens[t, i] > maxLen) maxLen = _lens[t, i];
            if (_lens[t, i] < minLen) minLen = _lens[t, i];
        }
        var limit = _limit[t]; var bas = _base[t]; var perm = _perm[t];
        int pp = 0;
        for (int i = minLen; i <= maxLen; i++)
            for (int j = 0; j < alphaSize; j++)
                if (_lens[t, j] == i) perm[pp++] = j;
        Array.Clear(bas);
        for (int i = 0; i < alphaSize; i++) bas[_lens[t, i] + 1]++;
        for (int i = 1; i < bas.Length; i++) bas[i] += bas[i - 1];
        Array.Clear(limit);
        int vec = 0;
        for (int i = minLen; i <= maxLen; i++)
        {
            vec += bas[i + 1] - bas[i];
            limit[i] = vec - 1;
            vec <<= 1;
        }
        for (int i = minLen + 1; i <= maxLen; i++) bas[i] = ((limit[i - 1] + 1) << 1) - bas[i];
        _minLen[t] = minLen;
    }

    private int DecodeSymbol(int t)
    {
        int zn = _minLen[t];
        int zvec = (int)Bits(zn);
        var limit = _limit[t];
        while (true)
        {
            if (zn > MaxCodeLen) throw new ZipFormatException("A bzip2 block has an invalid Huffman code.");
            if (zvec <= limit[zn]) break;
            zn++;
            zvec = (zvec << 1) | (int)Bits(1);
        }
        int idx = zvec - _base[t][zn];
        if (idx < 0 || idx >= MaxAlpha) throw new ZipFormatException("A bzip2 block has an invalid Huffman code.");
        return _perm[t][idx];
    }
}
