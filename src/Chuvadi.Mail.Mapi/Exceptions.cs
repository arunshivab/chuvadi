using System;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// The input is not a stored message, or it is malformed or inconsistent. Base of every content-related exception
/// this package throws.
/// </summary>
public class MapiFormatException : Exception
{
    /// <summary>The storage path inside the file where the problem was found (for example
    /// <c>/__attach_version1.0_#00000002</c>), or null when it does not apply.</summary>
    public string? StoragePath { get; }

    public MapiFormatException(string message) : base(message) { }
    public MapiFormatException(string message, Exception? inner) : base(message, inner) { }
    public MapiFormatException(string message, string? storagePath, Exception? inner = null) : base(message, inner)
    {
        StoragePath = storagePath;
    }
}

/// <summary>A configured resource limit in <see cref="MapiReaderOptions"/> was exceeded.</summary>
public sealed class MapiLimitExceededException : MapiFormatException
{
    /// <summary>Which limit tripped.</summary>
    public MapiLimit Limit { get; }
    /// <summary>The configured maximum.</summary>
    public long Maximum { get; }
    /// <summary>The value seen when the limit tripped (at least <see cref="Maximum"/> + 1, or the declared value
    /// when a declared size is what broke the limit).</summary>
    public long Actual { get; }

    public MapiLimitExceededException(MapiLimit limit, long maximum, long actual, string message, string? storagePath = null)
        : base(message, storagePath)
    {
        Limit = limit;
        Maximum = maximum;
        Actual = actual;
    }
}

/// <summary>Data failed a check the format defines: a compressed-RTF CRC, a declared size that disagrees with the
/// data, or a TNEF attribute checksum.</summary>
public sealed class MapiIntegrityException : MapiFormatException
{
    public MapiIntegrityException(string message, string? storagePath = null) : base(message, storagePath) { }
}

/// <summary>A valid feature of the format that this version does not read (for example an unknown compressed-RTF
/// type or a compound-file major version other than 3 or 4).</summary>
public sealed class MapiUnsupportedException : MapiFormatException
{
    public MapiUnsupportedException(string message, string? storagePath = null) : base(message, storagePath) { }
}
