using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using Chuvadi.Zip;

namespace Chuvadi.Structured.Internal;

/// <summary>What the input was before it was unwrapped.</summary>
internal enum PayloadContainer
{
    None,
    Gzip,
    Zip,
}

/// <summary>Reads the input (with <see cref="StructuredReadLimits.MaxInputBytes"/>) and unwraps gzip or zip.</summary>
internal static class Payload
{
    private const int ChunkSize = 81920;

    /// <summary>Most entries a report archive may list before it is refused as "not a single-file archive".</summary>
    internal const int MaxZipEntriesListed = 1024;

    internal static byte[] ReadStream(Stream input, StructuredReadLimits limits, CancellationToken ct)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (!input.CanRead) throw new ArgumentException("The stream cannot be read.", nameof(input));
        long? max = limits.MaxInputBytes;
        if (max is long m && input.CanSeek)
        {
            long remaining = input.Length - input.Position;
            if (remaining > m) throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxInputBytes), m, remaining);
        }
        using var ms = new MemoryStream();
        var buf = new byte[ChunkSize];
        int n;
        while ((n = input.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            if (max is long cap && ms.Length + n > cap)
                throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxInputBytes), cap, ms.Length + n);
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    internal static void CheckInputSize(int length, StructuredReadLimits limits)
    {
        if (limits.MaxInputBytes is long m && length > m)
            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxInputBytes), m, length);
    }

    /// <summary>
    /// Returns the payload: the input itself, or the decompressed content of a gzip stream (RFC 1952, concatenated
    /// members included) or of a zip archive that holds exactly one file. Detected by magic bytes only.
    /// </summary>
    internal static byte[] Unwrap(byte[] input, StructuredReadLimits limits, CancellationToken ct, out PayloadContainer container)
    {
        if (input.Length >= 2 && input[0] == 0x1F && input[1] == 0x8B)
        {
            container = PayloadContainer.Gzip;
            return Gunzip(input, limits, ct);
        }
        if (input.Length >= 4 && input[0] == (byte)'P' && input[1] == (byte)'K'
            && ((input[2] == 3 && input[3] == 4) || (input[2] == 5 && input[3] == 6)))
        {
            container = PayloadContainer.Zip;
            return Unzip(input, limits, ct);
        }
        container = PayloadContainer.None;
        return input;
    }

    private static byte[] Gunzip(byte[] input, StructuredReadLimits limits, CancellationToken ct)
    {
        try
        {
            using var src = new MemoryStream(input, writable: false);
            using var gz = new GZipStream(src, CompressionMode.Decompress);
            using var dst = new MemoryStream();
            CopyLimited(gz, dst, input.Length, limits, ct);
            return dst.ToArray();
        }
        catch (InvalidDataException ex)
        {
            throw new StructuredFormatException("The gzip data is damaged: " + ex.Message, ex);
        }
    }

    /// <summary>Copies decompressed data, enforcing MaxDecompressedBytes and MaxCompressionRatio on the bytes produced.</summary>
    internal static void CopyLimited(Stream from, Stream to, long compressedLength, StructuredReadLimits limits, CancellationToken ct)
    {
        var buf = new byte[ChunkSize];
        long produced = 0;
        int n;
        while ((n = from.Read(buf, 0, buf.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            produced += n;
            if (limits.MaxDecompressedBytes is long max && produced > max)
                throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxDecompressedBytes), max, produced);
            if (limits.MaxCompressionRatio is int ratio && produced >= StructuredReadLimits.CompressionRatioThresholdBytes)
            {
                long baseLength = Math.Max(1, compressedLength);
                if (produced > (long)ratio * baseLength)
                    throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxCompressionRatio), ratio, produced / baseLength);
            }
            to.Write(buf, 0, n);
        }
    }

    private static byte[] Unzip(byte[] input, StructuredReadLimits limits, CancellationToken ct)
    {
        var zipLimits = new ZipExtractionLimits
        {
            MaxEntries = MaxZipEntriesListed,
            MaxEntryBytes = limits.MaxDecompressedBytes,
            MaxTotalBytes = limits.MaxDecompressedBytes,
            MaxCompressionRatio = limits.MaxCompressionRatio,
            MaxPathDepth = 32,
            MaxNameLength = 1024,
            MaxCentralDirectoryBytes = 1L << 20,
        };
        try
        {
            using var zip = ZipReader.Open(input, new ZipReaderOptions { Limits = zipLimits });
            ZipEntryInfo? file = null;
            foreach (var e in zip.Entries)
            {
                if (e.IsDirectory) continue;
                if (file is not null)
                    throw new StructuredFormatException("The zip archive holds more than one file; a report archive must hold exactly one.");
                file = e;
            }
            if (file is null) throw new StructuredFormatException("The zip archive holds no file.");
            if (file.IsEncrypted) throw new StructuredFormatException("The file in the zip archive is encrypted.");
            using var entry = zip.OpenRead(file);
            using var dst = new MemoryStream();
            CopyLimited(entry, dst, file.CompressedSize, limits, ct);
            return dst.ToArray();
        }
        catch (ZipLimitExceededException ex)
        {
            switch (ex.Limit)
            {
                case ZipLimit.EntryBytes:
                case ZipLimit.TotalBytes:
                    throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxDecompressedBytes),
                        limits.MaxDecompressedBytes ?? ex.Maximum, ex.Maximum + 1, ex);
                case ZipLimit.CompressionRatio:
                    throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxCompressionRatio),
                        limits.MaxCompressionRatio ?? ex.Maximum, ex.Maximum + 1, ex);
                case ZipLimit.EntryCount:
                    throw new StructuredFormatException(
                        $"The zip archive lists more than {MaxZipEntriesListed} entries; a report archive must hold exactly one file.", ex);
                default:
                    throw new StructuredFormatException("The zip archive cannot be read: " + ex.Message, ex);
            }
        }
        catch (ZipPasswordRequiredException ex)
        {
            throw new StructuredFormatException("The file in the zip archive is encrypted.", ex);
        }
        catch (ZipFormatException ex)
        {
            throw new StructuredFormatException("The zip archive cannot be read: " + ex.Message, ex);
        }
        catch (InvalidDataException ex)
        {
            throw new StructuredFormatException("The zip archive cannot be read: " + ex.Message, ex);
        }
    }
}
