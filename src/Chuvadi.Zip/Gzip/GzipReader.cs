using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Chuvadi.Zip;

/// <summary>
/// Reads gzip files under the same safety model as <see cref="ZipReader"/> (limits on by default, truncation and checksum
/// failures reported as <see cref="ZipIntegrityException"/>). See <see cref="GzipDecoderStream"/> for what is checked. Since 1.1.0.
/// </summary>
public static class GzipReader
{
    /// <summary>Opens a stream of the decompressed bytes of the gzip data in <paramref name="compressed"/>.</summary>
    public static GzipDecoderStream OpenRead(Stream compressed, GzipReaderOptions? options = null)
        => new(compressed, options);

    /// <summary>Opens a gzip file. The file is closed when the returned stream is disposed.</summary>
    public static GzipDecoderStream OpenRead(string path, GzipReaderOptions? options = null)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
        try { return new GzipDecoderStream(fs, (options ?? new GzipReaderOptions()).WithLeaveOpen(false)); }
        catch { fs.Dispose(); throw; }
    }

    /// <summary>Decompresses gzip data held in memory into a byte array. The size is capped by the limits (MaxEntryBytes and the rest).</summary>
    public static byte[] ReadAllBytes(byte[] compressed, GzipReaderOptions? options = null)
    {
        if (compressed is null) throw new ArgumentNullException(nameof(compressed));
        return ReadAllBytes(new MemoryStream(compressed, false), options);
    }

    public static byte[] ReadAllBytes(Stream compressed, GzipReaderOptions? options = null)
    {
        var o = options ?? new GzipReaderOptions();
        using var s = new GzipDecoderStream(compressed, o.WithLeaveOpen(true));
        var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            if (ms.Length + n > Array.MaxLength) throw new ZipLimitExceededException(ZipLimit.EntryBytes, Array.MaxLength, "The decompressed data is too large for one array.");
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    public static byte[] ReadAllBytes(string path, GzipReaderOptions? options = null)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
        return ReadAllBytes(fs, options);
    }

    /// <summary>Decompresses <paramref name="compressed"/> into <paramref name="destination"/>. Returns the number of bytes written.</summary>
    public static long CopyTo(Stream compressed, Stream destination, GzipReaderOptions? options = null)
    {
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        var o = options ?? new GzipReaderOptions();
        using var s = new GzipDecoderStream(compressed, o.WithLeaveOpen(true));
        var buf = new byte[81920];
        long total = 0;
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) { destination.Write(buf, 0, n); total += n; }
        return total;
    }

    /// <summary>Async version of <see cref="CopyTo"/>. The decoder itself reads synchronously; the writes are asynchronous.</summary>
    public static async Task<long> CopyToAsync(Stream compressed, Stream destination, GzipReaderOptions? options = null, CancellationToken ct = default)
    {
        if (destination is null) throw new ArgumentNullException(nameof(destination));
        var o = options ?? new GzipReaderOptions();
        using var s = new GzipDecoderStream(compressed, o.WithLeaveOpen(true));
        var buf = new byte[81920];
        long total = 0;
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            await destination.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            total += n;
        }
        return total;
    }
}
