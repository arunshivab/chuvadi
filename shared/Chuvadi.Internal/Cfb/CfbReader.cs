using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Chuvadi.Internal.Cfb;

/// <summary>
/// Hardened, read-only reader for Compound File Binary files (MS-CFB): .doc, .xls, .ppt, .msg, and the
/// encrypted-OOXML container. Version 3 (512-byte sectors) and version 4 (4,096-byte sectors), the mini stream,
/// the mini FAT and DIFAT.
///
/// <para><b>Checked at open, before any stream is read:</b> the header; every FAT, DIFAT, mini-FAT and directory
/// chain and every stream's chain, against cycles, out-of-range and special values; a sector-ownership map, so that
/// no sector belongs to two chains (aliasing is refused); each stream's size against its chain and the file's end;
/// the directory tree against loops and bad entries; and the caller's <see cref="CfbLimits"/>. Stream data is read
/// only when asked for, through <see cref="OpenStream"/> or <see cref="ReadAll"/>, in place from the input.</para>
///
/// <para><b>Errors:</b> <see cref="CfbFormatException"/> (with a <see cref="CfbError"/> reason and the storage path),
/// <see cref="CfbLimitExceededException"/>, <see cref="OperationCanceledException"/>, and the input stream's own
/// <see cref="IOException"/>. Nothing else escapes for any input.</para>
///
/// <para><b>Threads:</b> one reader can be shared. Reads of a stream input are serialised under a lock; each
/// <see cref="Stream"/> from <see cref="OpenStream"/> has its own position and belongs to one thread at a time.</para>
/// </summary>
internal sealed class CfbReader : IDisposable
{
    private const uint MaxRegSect = 0xFFFFFFFA;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FreeSect = 0xFFFFFFFF;
    private const uint NoStream = 0xFFFFFFFF;
    private const int MiniSectorSize = 64;
    private const int MiniStreamCutoffValue = 4096;
    private const int DirEntrySize = 128;
    private const int HeaderDifatCount = 109;
    private const int CancelEvery = 4096;

    private static ReadOnlySpan<byte> Signature => new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    private readonly CfbSource _source;
    private readonly CfbLimits _limits;
    private readonly long _maxTotalRead;
    private long _totalRead;
    private bool _disposed;

    private int _shift;
    private int _ss;
    private uint _sectorCount;       // sectors in the file, a partial last one included
    private uint[] _fat = Array.Empty<uint>();
    private uint[] _miniFat = Array.Empty<uint>();
    private uint[] _miniStreamChain = Array.Empty<uint>();
    private long _miniStreamSize;
    private ulong[] _owned = Array.Empty<ulong>();
    private ulong[] _miniOwned = Array.Empty<ulong>();
    private readonly List<CfbEntry> _entries = new();

    private CfbReader(CfbSource source, CfbLimits limits)
    {
        _source = source;
        _limits = limits;
        long max = long.MaxValue;
        if (limits.MaxTotalBytesRead is long a) max = Math.Min(max, a);
        if (limits.MaxTotalBytesReadPerInputByte is int f)
            max = Math.Min(max, source.Length > long.MaxValue / f ? long.MaxValue : source.Length * f);
        _maxTotalRead = max;
    }

    // ---- Public surface -------------------------------------------------------------------

    /// <summary>The major version: 3 or 4.</summary>
    public int MajorVersion { get; private set; }

    /// <summary>The minor version as stored (0x003E in files that follow the spec).</summary>
    public int MinorVersion { get; private set; }

    /// <summary>512 (version 3) or 4,096 (version 4).</summary>
    public int SectorSize => _ss;

    /// <summary>Always 4,096 (the header value is checked).</summary>
    public int MiniStreamCutoff => MiniStreamCutoffValue;

    /// <summary>The input's length in bytes.</summary>
    public long Length => _source.Length;

    /// <summary>The root storage.</summary>
    public CfbEntry Root { get; private set; } = null!;

    /// <summary>Every reachable entry, the root first, in depth-first directory-tree order.</summary>
    public IReadOnlyList<CfbEntry> Entries => _entries;

    /// <summary>True when some storage holds two children whose names compare equal; <see cref="CfbEntry.GetChild"/> then returns the first.</summary>
    public bool HasDuplicateNames { get; private set; }

    /// <summary>Bytes read from the input so far, structure and streams together.</summary>
    public long TotalBytesRead => Interlocked.Read(ref _totalRead);

    public CfbLimits Limits => _limits;

    /// <summary>True when <paramref name="header"/> starts with the compound-file signature. A sniff only.</summary>
    public static bool IsCompoundFile(ReadOnlySpan<byte> header) =>
        header.Length >= Signature.Length && header.Slice(0, Signature.Length).SequenceEqual(Signature);

    /// <summary>Reads the input's first 8 bytes and puts its position back. A sniff only.</summary>
    public static bool IsCompoundFile(Stream input)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanSeek || !input.CanRead) throw new ArgumentException("The stream must be readable and seekable.", nameof(input));
        long pos = input.Position;
        try
        {
            Span<byte> b = stackalloc byte[8];
            int n = input.ReadAtLeast(b, 8, throwOnEndOfStream: false);
            return n == 8 && IsCompoundFile(b);
        }
        finally
        {
            input.Position = pos;
        }
    }

    /// <summary>Opens a compound file held in memory; the memory is read in place and must not change while the reader is used.</summary>
    public static CfbReader Open(ReadOnlyMemory<byte> data, CfbLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new CfbLimits();
        limits.Validate();
        var r = new CfbReader(new CfbSource.Memory(data), limits);
        r.Load(cancellationToken);
        return r;
    }

    /// <summary>
    /// Opens a compound file from a readable, seekable stream, read in place under a lock. With
    /// <paramref name="leaveOpen"/> false the reader disposes the stream (also when opening fails).
    /// A non-seekable stream is the caller's to buffer, within its own input cap.
    /// </summary>
    public static CfbReader Open(Stream input, CfbLimits? limits = null, bool leaveOpen = false, CancellationToken cancellationToken = default)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead || !input.CanSeek) throw new ArgumentException("The stream must be readable and seekable.", nameof(input));
        limits ??= new CfbLimits();
        limits.Validate();
        var source = new CfbSource.StreamInput(input, leaveOpen);
        var r = new CfbReader(source, limits);
        try
        {
            r.Load(cancellationToken);
        }
        catch
        {
            source.Dispose();
            throw;
        }
        return r;
    }

    /// <summary>The entry at <paramref name="path"/> ('/'-separated, case-insensitive, from the root), or null. The empty path is the root.</summary>
    public CfbEntry? Find(string path)
    {
        if (path is null) throw new ArgumentNullException(nameof(path));
        ThrowIfDisposed();
        if (path.Length == 0) return Root;
        return Find(path.Split('/'));
    }

    /// <summary>The entry reached by these names from the root, or null. Use this when a name may contain '/'.</summary>
    public CfbEntry? Find(IEnumerable<string> names)
    {
        if (names is null) throw new ArgumentNullException(nameof(names));
        ThrowIfDisposed();
        CfbEntry? cur = Root;
        foreach (var n in names)
        {
            if (cur is null) return null;
            cur = cur.GetChild(n);
        }
        return cur;
    }

    /// <summary>
    /// A read-only, seekable stream over a stream entry's data, read lazily in place. Throws
    /// <see cref="CfbLimitExceededException"/> when the size is above <see cref="CfbLimits.MaxStreamBytes"/>.
    /// The token is checked about every 80 KB read.
    /// </summary>
    public Stream OpenStream(CfbEntry entry, CancellationToken cancellationToken = default)
    {
        CheckStreamEntry(entry);
        cancellationToken.ThrowIfCancellationRequested();
        if (_limits.MaxStreamBytes is long max && entry.Size > max)
            throw new CfbLimitExceededException(CfbLimit.StreamBytes, max, entry.Size, entry.Path);
        return new CfbStream(this, entry, cancellationToken);
    }

    /// <summary>
    /// A stream entry's whole data. Refused above <see cref="CfbLimits.MaxStreamBytes"/>, above
    /// <paramref name="maxBytes"/> when given, and above the largest array .NET allows.
    /// </summary>
    public byte[] ReadAll(CfbEntry entry, long? maxBytes = null, CancellationToken cancellationToken = default)
    {
        CheckStreamEntry(entry);
        if (maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        cancellationToken.ThrowIfCancellationRequested();
        if (_limits.MaxStreamBytes is long max && entry.Size > max)
            throw new CfbLimitExceededException(CfbLimit.StreamBytes, max, entry.Size, entry.Path);
        if (maxBytes is long cap && entry.Size > cap)
            throw new CfbLimitExceededException(CfbLimit.StreamBytes, cap, entry.Size, entry.Path);
        if (entry.Size > Array.MaxLength)
            throw new CfbLimitExceededException(CfbLimit.StreamBytes, Array.MaxLength, entry.Size, entry.Path);
        var result = new byte[entry.Size];
        long pos = 0;
        while (pos < result.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int want = (int)Math.Min(result.Length - pos, 81_920);
            int got = ReadData(entry, pos, result.AsSpan((int)pos, want));
            pos += got;
        }
        return result;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _source.Dispose();
    }

    // ---- Reading stream data ----------------------------------------------------------------

    internal void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(CfbReader));
    }

    private void CheckStreamEntry(CfbEntry entry)
    {
        if (entry is null) throw new ArgumentNullException(nameof(entry));
        ThrowIfDisposed();
        if (!ReferenceEquals(entry.Owner, this)) throw new ArgumentException("The entry belongs to another reader.", nameof(entry));
        if (!entry.IsStream) throw new ArgumentException("The entry is not a stream: '" + entry.Path + "'.", nameof(entry));
    }

    /// <summary>Reads up to destination.Length bytes of the entry from offset (which is below its size); returns the count (at least 1).</summary>
    internal int ReadData(CfbEntry entry, long offset, Span<byte> destination)
    {
        ThrowIfDisposed();
        long left = entry.Size - offset;
        int want = (int)Math.Min(destination.Length, left);
        if (want <= 0) return 0;
        if (entry.IsInMiniStream)
        {
            int mi = (int)(offset >> 6);
            int within = (int)(offset & (MiniSectorSize - 1));
            long msOffset = (long)entry.Chain[mi] * MiniSectorSize + within;
            int n = Math.Min(want, MiniSectorSize - within);
            int ri = (int)(msOffset >> _shift);
            int rWithin = (int)(msOffset & (_ss - 1));
            Account(n);
            _source.ReadAt(SectorOffset(_miniStreamChain[ri]) + rWithin, destination.Slice(0, n));
            return n;
        }
        else
        {
            int si = (int)(offset >> _shift);
            int within = (int)(offset & (_ss - 1));
            uint first = entry.Chain[si];
            int n = Math.Min(want, _ss - within);
            // Extend across sectors that follow on in the file.
            int k = si;
            while (n < want && k + 1 < entry.Chain.Length && entry.Chain[k + 1] == entry.Chain[k] + 1)
            {
                k++;
                n = Math.Min(want, n + _ss);
            }
            Account(n);
            _source.ReadAt(SectorOffset(first) + within, destination.Slice(0, n));
            return n;
        }
    }

    private void Account(long n)
    {
        long total = Interlocked.Add(ref _totalRead, n);
        if (total > _maxTotalRead)
            throw new CfbLimitExceededException(CfbLimit.TotalBytesRead, _maxTotalRead, total);
    }

    private long SectorOffset(uint sector) => ((long)sector + 1) << _shift;

    // ---- Loading and checking the structure ------------------------------------------------

    private void Load(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        long length = _source.Length;
        if (_limits.MaxInputBytes is long maxIn && length > maxIn)
            throw new CfbLimitExceededException(CfbLimit.InputBytes, maxIn, length);
        if (length < 512)
        {
            if (length >= 8 && IsHeaderSignature(8)) throw new CfbFormatException(CfbError.Truncated, "The compound file is shorter than its 512-byte header.");
            throw new CfbFormatException(CfbError.NotCompoundFile, "Not a compound file (too short).");
        }

        var h = new byte[512];
        ReadRaw(0, h);
        if (!IsCompoundFile(h)) throw new CfbFormatException(CfbError.NotCompoundFile, "Not a compound file (signature mismatch).");

        MinorVersion = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(24));
        MajorVersion = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(26));
        if (MajorVersion != 3 && MajorVersion != 4)
            throw new CfbFormatException(CfbError.UnsupportedVersion, "Compound file major version " + MajorVersion + " is not supported (only 3 and 4).");
        if (BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(28)) != 0xFFFE)
            throw new CfbFormatException(CfbError.InvalidHeader, "The compound file's byte-order mark is not 0xFFFE.");
        int shift = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(30));
        if (shift != (MajorVersion == 3 ? 9 : 12))
            throw new CfbFormatException(CfbError.InvalidHeader, "The sector shift " + shift + " does not match version " + MajorVersion + ".");
        if (BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(32)) != 6)
            throw new CfbFormatException(CfbError.InvalidHeader, "The mini sector shift is not 6.");
        if (BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(56)) != MiniStreamCutoffValue)
            throw new CfbFormatException(CfbError.InvalidHeader, "The mini stream cutoff is not 4096.");
        _shift = shift;
        _ss = 1 << shift;

        if (length < _ss) throw new CfbFormatException(CfbError.Truncated, "The compound file is shorter than its header sector.");
        long sectors = (length - _ss + _ss - 1) >> _shift;
        _sectorCount = (uint)Math.Min(sectors, (long)MaxRegSect + 1);
        _owned = new ulong[((long)_sectorCount + 63) / 64];

        uint numFat = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(44));
        uint firstDir = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(48));
        uint firstMiniFat = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(60));
        uint firstDifat = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(68));

        LoadFat(h, numFat, firstDifat, ct);
        byte[] dir = LoadDirectory(firstDir, ct);
        BuildTree(dir, ct);
        LoadMiniStream(firstMiniFat, ct);
        AssignStreamChains(ct);
    }

    private bool IsHeaderSignature(int n)
    {
        Span<byte> b = stackalloc byte[8];
        _source.ReadAt(0, b.Slice(0, n));
        return IsCompoundFile(b);
    }

    private void ReadRaw(long offset, Span<byte> destination)
    {
        Account(destination.Length);
        _source.ReadAt(offset, destination);
    }

    /// <summary>Reads one whole sector of structure (FAT, DIFAT, directory, mini FAT).</summary>
    private void ReadSector(uint sector, Span<byte> destination, string what)
    {
        long off = SectorOffset(sector);
        if (off + _ss > _source.Length)
            throw new CfbFormatException(CfbError.Truncated, "The file ends inside a " + what + " sector (" + sector + ").");
        ReadRaw(off, destination);
    }

    private void CheckInFile(uint sector, string what, string? path = null)
    {
        if (sector >= _sectorCount)
        {
            if (sector > MaxRegSect)
                throw new CfbFormatException(CfbError.InvalidChain, "The " + what + " holds the special value 0x" + sector.ToString("X8") + " where a sector number belongs.", path);
            throw new CfbFormatException(CfbError.SectorOutOfRange, "The " + what + " points to sector " + sector + ", past the end of the file (" + _sectorCount + " sectors).", path);
        }
    }

    private void Own(uint sector, List<uint> chain, string what, string? path)
    {
        ref ulong word = ref _owned[sector >> 6];
        ulong bit = 1UL << (int)(sector & 63);
        if ((word & bit) != 0)
        {
            if (chain.Contains(sector))
                throw new CfbFormatException(CfbError.ChainCycle, "The " + what + " chain comes back to sector " + sector + ".", path);
            throw new CfbFormatException(CfbError.SectorAliased, "Sector " + sector + " of the " + what + " also belongs to another chain.", path);
        }
        word |= bit;
        chain.Add(sector);
    }

    private void LoadFat(byte[] h, uint numFat, uint firstDifat, CancellationToken ct)
    {
        if (numFat > _sectorCount)
            throw new CfbFormatException(CfbError.InvalidHeader, "The header claims " + numFat + " FAT sectors in a file of " + _sectorCount + " sectors.");
        int perSector = _ss / 4;
        var fatSectors = new List<uint>((int)Math.Min(numFat, 1u << 16));
        var difatChain = new List<uint>();

        for (int i = 0; i < HeaderDifatCount && fatSectors.Count < numFat; i++)
            fatSectors.Add(BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(76 + i * 4)));

        if (fatSectors.Count < numFat)
        {
            var buf = new byte[_ss];
            uint cur = firstDifat;
            while (fatSectors.Count < numFat)
            {
                if (cur == EndOfChain || cur == FreeSect)
                    throw new CfbFormatException(CfbError.InvalidChain, "The DIFAT ends before it lists all " + numFat + " FAT sectors.");
                CheckInFile(cur, "DIFAT");
                Own(cur, difatChain, "DIFAT", null);
                if (difatChain.Count % CancelEvery == 0) ct.ThrowIfCancellationRequested();
                ReadSector(cur, buf, "DIFAT");
                for (int j = 0; j < perSector - 1 && fatSectors.Count < numFat; j++)
                    fatSectors.Add(BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(j * 4)));
                cur = BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(_ss - 4));
            }
        }

        long entries = Math.Min((long)numFat * perSector, _sectorCount);
        _fat = new uint[entries];
        var fatChain = new List<uint>(fatSectors.Count);
        var sec = new byte[_ss];
        for (int i = 0; i < fatSectors.Count; i++)
        {
            uint s = fatSectors[i];
            CheckInFile(s, "DIFAT");
            Own(s, fatChain, "FAT", null);
            if (i % CancelEvery == 0) ct.ThrowIfCancellationRequested();
            long baseIndex = (long)i * perSector;
            if (baseIndex >= entries) continue; // the sector lies past the file's sectors: owned, nothing to load
            ReadSector(s, sec, "FAT");
            int take = (int)Math.Min(perSector, entries - baseIndex);
            for (int j = 0; j < take; j++)
                _fat[baseIndex + j] = BinaryPrimitives.ReadUInt32LittleEndian(sec.AsSpan(j * 4));
        }
    }

    /// <summary>Walks a FAT chain, owning each sector. Stops at end of chain, or after <paramref name="maxSectors"/>.</summary>
    private List<uint> WalkChain(uint start, string what, string? path, CancellationToken ct, long maxSectors = long.MaxValue, CfbLimit? limit = null, long limitMax = 0, int unitsPerSector = 1)
    {
        var chain = new List<uint>();
        uint cur = start;
        while (cur != EndOfChain)
        {
            CheckInFile(cur, what + " chain", path);
            if (chain.Count >= maxSectors && limit is CfbLimit l)
                throw new CfbLimitExceededException(l, limitMax, (long)(chain.Count + 1) * unitsPerSector, path);
            Own(cur, chain, what, path);
            if (chain.Count % CancelEvery == 0) ct.ThrowIfCancellationRequested();
            if (cur >= _fat.Length)
                throw new CfbFormatException(CfbError.InvalidChain, "Sector " + cur + " of the " + what + " is not covered by the FAT.", path);
            cur = _fat[cur];
        }
        return chain;
    }

    private byte[] LoadDirectory(uint firstDir, CancellationToken ct)
    {
        if (firstDir == EndOfChain)
            throw new CfbFormatException(CfbError.InvalidHeader, "The compound file has no directory.");
        // A directory sector holds 4 (v3) or 32 (v4) slots, so the cap rounds down to whole sectors, with at least one.
        int perSector = _ss / DirEntrySize;
        List<uint> chain = _limits.MaxDirectoryEntries is int maxEntries
            ? WalkChain(firstDir, "directory", null, ct, Math.Max(1, maxEntries / perSector), CfbLimit.DirectoryEntries, maxEntries, perSector)
            : WalkChain(firstDir, "directory", null, ct);
        var dir = new byte[(long)chain.Count * _ss];
        for (int i = 0; i < chain.Count; i++)
        {
            if (i % CancelEvery == 0) ct.ThrowIfCancellationRequested();
            ReadSector(chain[i], dir.AsSpan(i * _ss, _ss), "directory");
        }
        return dir;
    }

    private void BuildTree(byte[] dir, CancellationToken ct)
    {
        int count = dir.Length / DirEntrySize;
        var seen = new ulong[(count + 63) / 64];

        Root = ParseEntry(dir, 0, null, isRoot: true);
        Mark(seen, 0, null);
        _entries.Add(Root);

        // Depth-first over storages; each storage's children come from an in-order walk of its sibling tree.
        var storages = new Stack<CfbEntry>();
        storages.Push(Root);
        int steps = 0;
        while (storages.Count > 0)
        {
            var storage = storages.Pop();
            uint child = ReadU32(dir, storage.Index, 76);
            var children = new List<CfbEntry>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var walk = new Stack<uint>();
            uint cur = child;
            while (cur != NoStream || walk.Count > 0)
            {
                if (++steps % CancelEvery == 0) ct.ThrowIfCancellationRequested();
                while (cur != NoStream)
                {
                    CheckIndex(cur, count, storage.Path);
                    Mark(seen, (int)cur, storage.Path);
                    walk.Push(cur);
                    cur = ReadU32(dir, (int)cur, 68); // left
                }
                uint node = walk.Pop();
                var e = ParseEntry(dir, (int)node, storage, isRoot: false);
                children.Add(e);
                if (!names.Add(e.Name)) HasDuplicateNames = true;
                cur = ReadU32(dir, (int)node, 72); // right
            }
            storage.Children = children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                var c = children[i];
                if (c.IsStorage)
                {
                    if (_limits.MaxStorageDepth is int md && c.Depth > md)
                        throw new CfbLimitExceededException(CfbLimit.StorageDepth, md, c.Depth, c.Path);
                    storages.Push(c);
                }
            }
        }

        // Entries in depth-first tree order (root first).
        _entries.Clear();
        var stack = new Stack<CfbEntry>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            _entries.Add(e);
            for (int i = e.Children.Count - 1; i >= 0; i--) stack.Push(e.Children[i]);
        }
    }

    private static void CheckIndex(uint index, int count, string? path)
    {
        if (index >= count)
            throw new CfbFormatException(CfbError.InvalidDirectoryEntry, "A directory link points to entry " + index + " of " + count + ".", path);
    }

    private static void Mark(ulong[] seen, int index, string? path)
    {
        ref ulong w = ref seen[index >> 6];
        ulong bit = 1UL << (index & 63);
        if ((w & bit) != 0)
            throw new CfbFormatException(CfbError.DirectoryLoop, "The directory tree reaches entry " + index + " twice.", path);
        w |= bit;
    }

    private static uint ReadU32(byte[] dir, int entry, int field) =>
        BinaryPrimitives.ReadUInt32LittleEndian(dir.AsSpan(entry * DirEntrySize + field));

    private CfbEntry ParseEntry(byte[] dir, int index, CfbEntry? parent, bool isRoot)
    {
        var span = dir.AsSpan(index * DirEntrySize, DirEntrySize);
        string where = parent is null ? "" : parent.Path;
        byte type = span[66];
        if (isRoot)
        {
            if (type != (byte)CfbEntryType.Root)
                throw new CfbFormatException(CfbError.InvalidDirectoryEntry, "Directory entry 0 is not the root (type " + type + ").");
        }
        else if (type != (byte)CfbEntryType.Storage && type != (byte)CfbEntryType.Stream)
        {
            throw new CfbFormatException(CfbError.InvalidDirectoryEntry, "Directory entry " + index + " has type " + type + " inside the tree.", where);
        }

        int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(64));
        if (nameLen < 2 || nameLen > 64 || (nameLen & 1) != 0)
            throw new CfbFormatException(CfbError.InvalidDirectoryEntry, "Directory entry " + index + " has name length " + nameLen + ".", where);
        int chars = nameLen / 2 - 1;
        string name = Encoding.Unicode.GetString(span.Slice(0, chars * 2));
        int nul = name.IndexOf('\0');
        if (nul >= 0) name = name.Substring(0, nul);

        var clsid = new Guid(span.Slice(80, 16));
        uint state = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(96));
        long created = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(100));
        long modified = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(108));
        uint start = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(116));
        ulong rawSize = BinaryPrimitives.ReadUInt64LittleEndian(span.Slice(120));
        if (MajorVersion == 3) rawSize &= 0xFFFFFFFF;
        if (type == (byte)CfbEntryType.Storage) rawSize = 0;
        if (rawSize > long.MaxValue)
            throw new CfbFormatException(CfbError.InvalidDirectoryEntry, "Directory entry " + index + " has size " + rawSize + ".", where);

        return new CfbEntry(this, index, name, (CfbEntryType)type, parent, clsid, state, created, modified, start, (long)rawSize);
    }

    private void LoadMiniStream(uint firstMiniFat, CancellationToken ct)
    {
        _miniStreamSize = Root.Size;
        long needed = (_miniStreamSize + _ss - 1) >> _shift;
        if (_miniStreamSize > 0)
        {
            var chain = WalkChain(Root.StartSector, "mini stream", "", ct);
            if (chain.Count < needed)
                throw new CfbFormatException(CfbError.StreamExceedsChain, "The mini stream's size (" + _miniStreamSize + ") is larger than its chain (" + chain.Count + " sectors).", "");
            _miniStreamChain = chain.GetRange(0, (int)needed).ToArray();
            CheckDataInFile(_miniStreamChain, _miniStreamSize, "");
        }
        long miniSectors = (_miniStreamSize + MiniSectorSize - 1) / MiniSectorSize;
        _miniOwned = new ulong[(miniSectors + 63) / 64];

        if (firstMiniFat != EndOfChain && firstMiniFat != FreeSect)
        {
            var chain = WalkChain(firstMiniFat, "mini FAT", null, ct);
            int perSector = _ss / 4;
            long entries = Math.Min((long)chain.Count * perSector, miniSectors);
            _miniFat = new uint[entries];
            var sec = new byte[_ss];
            for (int i = 0; i < chain.Count; i++)
            {
                long baseIndex = (long)i * perSector;
                if (baseIndex >= entries) break;
                if (i % CancelEvery == 0) ct.ThrowIfCancellationRequested();
                ReadSector(chain[i], sec, "mini FAT");
                int take = (int)Math.Min(perSector, entries - baseIndex);
                for (int j = 0; j < take; j++)
                    _miniFat[baseIndex + j] = BinaryPrimitives.ReadUInt32LittleEndian(sec.AsSpan(j * 4));
            }
        }
    }

    /// <summary>Every sector before the last must be whole in the file, and the last must hold the size's remaining bytes.</summary>
    private void CheckDataInFile(uint[] chain, long size, string path)
    {
        if (chain.Length == 0) return;
        long fullSectors = (_source.Length - _ss) >> _shift;
        for (int i = 0; i < chain.Length - 1; i++)
            if (chain[i] >= fullSectors)
                throw new CfbFormatException(CfbError.Truncated, "The file ends inside the data of '" + path + "'.", path);
        long lastBytes = size - ((long)(chain.Length - 1) << _shift);
        if (SectorOffset(chain[^1]) + lastBytes > _source.Length)
            throw new CfbFormatException(CfbError.Truncated, "The file ends inside the data of '" + path + "'.", path);
    }

    private void AssignStreamChains(CancellationToken ct)
    {
        long miniSectors = (_miniStreamSize + MiniSectorSize - 1) / MiniSectorSize;
        long fullMiniSectors = _miniStreamSize / MiniSectorSize;
        var miniChain = new List<uint>();
        foreach (var e in _entries)
        {
            if (!e.IsStream || e.Size == 0) continue;
            ct.ThrowIfCancellationRequested();
            if (e.Size < MiniStreamCutoffValue)
            {
                e.IsInMiniStream = true;
                long need = (e.Size + MiniSectorSize - 1) / MiniSectorSize;
                miniChain.Clear();
                uint cur = e.StartSector;
                while (miniChain.Count < need)
                {
                    if (cur == EndOfChain)
                        throw new CfbFormatException(CfbError.StreamExceedsChain, "The stream's size (" + e.Size + ") is larger than its mini chain (" + miniChain.Count + " mini sectors).", e.Path);
                    if (cur >= miniSectors)
                    {
                        if (cur > MaxRegSect)
                            throw new CfbFormatException(CfbError.InvalidChain, "The mini chain holds the special value 0x" + cur.ToString("X8") + ".", e.Path);
                        throw new CfbFormatException(CfbError.SectorOutOfRange, "The mini chain points to mini sector " + cur + ", past the mini stream (" + miniSectors + ").", e.Path);
                    }
                    ref ulong w = ref _miniOwned[cur >> 6];
                    ulong bit = 1UL << (int)(cur & 63);
                    if ((w & bit) != 0)
                    {
                        if (miniChain.Contains(cur))
                            throw new CfbFormatException(CfbError.ChainCycle, "The mini chain comes back to mini sector " + cur + ".", e.Path);
                        throw new CfbFormatException(CfbError.SectorAliased, "Mini sector " + cur + " also belongs to another stream.", e.Path);
                    }
                    w |= bit;
                    miniChain.Add(cur);
                    if (miniChain.Count == need) break;
                    if (cur >= fullMiniSectors) // a partial mini sector can only be a stream's last
                        throw new CfbFormatException(CfbError.StreamExceedsChain, "Mini sector " + cur + " runs past the mini stream's size.", e.Path);
                    if (cur >= _miniFat.Length)
                        throw new CfbFormatException(CfbError.InvalidChain, "Mini sector " + cur + " is not covered by the mini FAT.", e.Path);
                    cur = _miniFat[cur];
                }
                long lastEnd = (long)miniChain[^1] * MiniSectorSize + (e.Size - (need - 1) * MiniSectorSize);
                if (lastEnd > _miniStreamSize)
                    throw new CfbFormatException(CfbError.StreamExceedsChain, "The stream's last mini sector runs past the mini stream's size.", e.Path);
                e.Chain = miniChain.ToArray();
            }
            else
            {
                long need = (e.Size + _ss - 1) >> _shift;
                var chain = WalkChain(e.StartSector, "stream", e.Path, ct);
                if (chain.Count < need)
                    throw new CfbFormatException(CfbError.StreamExceedsChain, "The stream's size (" + e.Size + ") is larger than its chain (" + chain.Count + " sectors).", e.Path);
                e.Chain = chain.Count == need ? chain.ToArray() : chain.GetRange(0, (int)need).ToArray();
                CheckDataInFile(e.Chain, e.Size, e.Path);
            }
        }
    }
}
