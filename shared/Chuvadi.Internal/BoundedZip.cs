using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace Chuvadi.Internal;

/// <summary>
/// A zip container opened for reading from an untrusted source, with <see cref="PackageReadLimits"/> applied:
/// <list type="bullet">
/// <item>the entry count is read from the end-of-central-directory record (and the Zip64 one) BEFORE the runtime's zip
/// reader builds its entry list, so an entry flood is refused before it costs memory;</item>
/// <item>the declared size of every entry, their total and each entry's compression ratio are checked before anything
/// is decompressed;</item>
/// <item>entry names are matched case-insensitively with '\' accepted as a separator (OPC Part 2 §6.2.2.3; ODF packages
/// use the same names), and two names that differ only in case are refused or first-wins as the limits say;</item>
/// <item>each entry is read through a stream that cannot yield more than the caller's cap and observes cancellation
/// (the runtime's reader never inflates past an entry's declared length; the cap is checked against that length first
/// and enforced again while reading).</item>
/// </list>
/// Names are normalised with no leading '/' ("a/b.xml"). Breaches throw <see cref="PackageReadLimitException"/>; damage
/// throws <see cref="InvalidDataException"/>. Used by <see cref="OoxmlPackage"/>'s hardened open and directly by readers
/// of other zip-based formats (OpenDocument).
/// </summary>
internal sealed class BoundedZip : IDisposable
{
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, ZipArchiveEntry> _entries;
    private readonly List<string> _names;
    private readonly CancellationToken _ct;

    private BoundedZip(ZipArchive zip, Dictionary<string, ZipArchiveEntry> entries, List<string> names, CancellationToken ct)
    {
        _zip = zip;
        _entries = entries;
        _names = names;
        _ct = ct;
    }

    /// <summary>The normalised entry names (no leading '/'), in central-directory order, folders left out.</summary>
    public IReadOnlyList<string> Names => _names;

    /// <summary>The runtime archive underneath (for the package layer; read through <see cref="OpenEntry(string, long?)"/>).</summary>
    internal ZipArchive Archive => _zip;

    /// <summary>The entries by normalised name (for the package layer).</summary>
    internal IReadOnlyDictionary<string, ZipArchiveEntry> Entries => _entries;

    /// <summary>
    /// Opens <paramref name="seekable"/> as a zip with <paramref name="limits"/> applied. The stream must be seekable;
    /// it is left open on dispose when <paramref name="leaveOpen"/> is true.
    /// </summary>
    public static BoundedZip Open(Stream seekable, PackageReadLimits limits, CancellationToken ct, bool leaveOpen = true)
    {
        if (seekable is null) throw new ArgumentNullException(nameof(seekable));
        if (limits is null) throw new ArgumentNullException(nameof(limits));
        if (!seekable.CanSeek) throw new ArgumentException("The stream must be seekable.", nameof(seekable));
        ct.ThrowIfCancellationRequested();

        long declared = ReadDeclaredEntryCount(seekable);
        if (limits.MaxEntries is long maxEntries && declared > maxEntries)
            throw new PackageReadLimitException(PackageReadLimit.Entries, declared, maxEntries);

        ZipArchive zip;
        try
        {
            zip = new ZipArchive(seekable, ZipArchiveMode.Read, leaveOpen);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("The file is not a valid zip package: " + ex.Message, ex);
        }

        try
        {
            if (limits.MaxEntries is long max2 && zip.Entries.Count > max2)
                throw new PackageReadLimitException(PackageReadLimit.Entries, zip.Entries.Count, max2);

            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            var names = new List<string>();
            long total = 0;
            foreach (ZipArchiveEntry e in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string name = Normalize(e.FullName);
                long len = e.Length;
                if (len < 0) throw new InvalidDataException($"The zip entry '{name}' declares a negative size.");
                total += len;
                if (limits.MaxTotalUncompressedBytes is long maxTotal && total > maxTotal)
                    throw new PackageReadLimitException(PackageReadLimit.TotalUncompressedBytes, total, maxTotal);
                if (limits.MaxCompressionRatio is long maxRatio && len >= limits.CompressionRatioThresholdBytes)
                {
                    long compressed = e.CompressedLength;
                    long ratio = compressed <= 0 ? long.MaxValue : len / compressed;
                    if (ratio > maxRatio) throw new PackageReadLimitException(PackageReadLimit.CompressionRatio, ratio, maxRatio, name);
                }
                if (name.Length == 0 || name.EndsWith('/')) continue;   // a folder entry
                if (entries.TryGetValue(name, out ZipArchiveEntry? first))
                {
                    if (limits.RefuseCaseDuplicates)
                        throw new InvalidDataException("The package has two entries whose names differ only in letter case: '"
                            + first.FullName + "' and '" + e.FullName + "'.");
                    continue;   // first wins
                }
                entries.Add(name, e);
                names.Add(name);
            }
            return new BoundedZip(zip, entries, names, ct);
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    /// <summary>"\a\b.xml" or "/a/b.xml" → "a/b.xml".</summary>
    public static string Normalize(string name)
    {
        if (name.IndexOf('\\') >= 0) name = name.Replace('\\', '/');
        return name.TrimStart('/');
    }

    public bool Contains(string name) => _entries.ContainsKey(Normalize(name));

    /// <summary>The declared uncompressed size of an entry, or -1 when it is missing.</summary>
    public long LengthOf(string name) => _entries.TryGetValue(Normalize(name), out var e) ? e.Length : -1;

    /// <summary>
    /// Opens an entry for reading, refusing more than <paramref name="maxBytes"/> (null: no cap) with
    /// <see cref="PackageReadLimit.EntryBytes"/>. Returns null when the entry is missing.
    /// </summary>
    public Stream? OpenEntry(string name, long? maxBytes)
    {
        string key = Normalize(name);
        if (!_entries.TryGetValue(key, out ZipArchiveEntry? e)) return null;
        return OpenEntry(e, key, maxBytes, _ct);
    }

    /// <summary>Opens a runtime entry with the same checks (for the package layer).</summary>
    internal static Stream OpenEntry(ZipArchiveEntry e, string key, long? maxBytes, CancellationToken ct)
    {
        if (maxBytes is long max && e.Length > max) throw new PackageReadLimitException(PackageReadLimit.EntryBytes, e.Length, max, key);
        Stream s;
        try
        {
            s = e.Open();
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"The zip entry '{key}' cannot be opened: " + ex.Message, ex);
        }
        return new BoundedEntryStream(s, maxBytes, key, ct);
    }

    /// <summary>Reads a whole entry into memory under <paramref name="maxBytes"/>; null when the entry is missing.</summary>
    public byte[]? ReadAll(string name, long? maxBytes)
    {
        using Stream? s = OpenEntry(name, maxBytes);
        if (s is null) return null;
        using var ms = new MemoryStream();
        s.CopyTo(ms, 81920);
        return ms.ToArray();
    }

    public void Dispose() => _zip.Dispose();

    /// <summary>
    /// The total entry count declared by the end-of-central-directory record (and the Zip64 one when present), read
    /// without the runtime's zip reader. Returns 0 when no record is found; the zip reader then reports the damage.
    /// </summary>
    internal static long ReadDeclaredEntryCount(Stream s)
    {
        long len = s.Length;
        long start = s.Position;
        try
        {
            int tail = (int)Math.Min(len, 22 + 65535 + 20);
            if (tail < 22) return 0;
            byte[] buf = new byte[tail];
            s.Position = len - tail;
            s.ReadExactly(buf);
            for (int i = tail - 22; i >= 0; i--)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i)) != 0x06054b50) continue;
                long count = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(i + 10));
                if (count == 0xFFFF && i >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(i - 20)) == 0x07064b50)
                {
                    long z64 = (long)BinaryPrimitives.ReadUInt64LittleEndian(buf.AsSpan(i - 20 + 8));
                    // Written as a subtraction: z64 + 56 overflows for an offset near long.MaxValue (len is at least 22).
                    if (z64 >= 0 && z64 <= len - 56)
                    {
                        byte[] rec = new byte[56];
                        s.Position = z64;
                        s.ReadExactly(rec);
                        if (BinaryPrimitives.ReadUInt32LittleEndian(rec) == 0x06064b50)
                        {
                            ulong c = BinaryPrimitives.ReadUInt64LittleEndian(rec.AsSpan(32));
                            return c > long.MaxValue ? long.MaxValue : (long)c;
                        }
                    }
                }
                return count;
            }
            return 0;
        }
        finally
        {
            s.Position = start;
        }
    }
}

/// <summary>A read-only entry stream that refuses to yield more than a cap and observes cancellation. A breach is a
/// <see cref="PackageReadLimitException"/>; damage in the compressed data is an <see cref="InvalidDataException"/>
/// naming the entry.</summary>
internal sealed class BoundedEntryStream : Stream
{
    private readonly Stream _inner;
    private readonly long? _max;
    private readonly string _name;
    private readonly CancellationToken _ct;
    private long _read;

    public BoundedEntryStream(Stream inner, long? max, string name, CancellationToken ct)
    {
        _inner = inner;
        _max = max;
        _name = name;
        _ct = ct;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        _ct.ThrowIfCancellationRequested();
        int n;
        try
        {
            n = _inner.Read(buffer);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"The zip entry '{_name}' is damaged: " + ex.Message, ex);
        }
        _read += n;
        if (_max is long max && _read > max) throw new PackageReadLimitException(PackageReadLimit.EntryBytes, _read, max, _name);
        return n;
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => _read; set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
