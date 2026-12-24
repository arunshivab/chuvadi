using System;
using System.IO;

namespace Chuvadi.Zip;

/// <summary>
/// Reads bzip2 files under the same safety model as <see cref="ZipReader"/> (limits on by default, truncation and checksum
/// failures reported as <see cref="ZipIntegrityException"/>). See <see cref="BZip2DecoderStream"/>. Since 1.2.0.
/// </summary>
public static class BZip2Reader
{
    /// <summary>Opens a stream of the decompressed bytes of the bzip2 data in <paramref name="compressed"/>.</summary>
    public static BZip2DecoderStream OpenRead(Stream compressed, BZip2ReaderOptions? options = null)
        => new(compressed, options);

    /// <summary>Opens a bzip2 file. The file is closed when the returned stream is disposed.</summary>
    public static BZip2DecoderStream OpenRead(string path, BZip2ReaderOptions? options = null)
    {
        var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.SequentialScan);
        try { return new BZip2DecoderStream(fs, (options ?? new BZip2ReaderOptions()).WithLeaveOpen(false)); }
        catch { fs.Dispose(); throw; }
    }

    /// <summary>Decompresses bzip2 data held in memory into a byte array. The size is capped by the limits.</summary>
    public static byte[] ReadAllBytes(byte[] compressed, BZip2ReaderOptions? options = null)
    {
        if (compressed is null) throw new ArgumentNullException(nameof(compressed));
        return ReadAllBytes(new MemoryStream(compressed, false), options);
    }

    /// <summary>Decompresses bzip2 data from a stream into a byte array. The size is capped by the limits.</summary>
    public static byte[] ReadAllBytes(Stream compressed, BZip2ReaderOptions? options = null)
    {
        var o = options ?? new BZip2ReaderOptions();
        using var s = new BZip2DecoderStream(compressed, o.WithLeaveOpen(true));
        var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
        return ms.ToArray();
    }
}
