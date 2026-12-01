using System;

namespace Chuvadi.Internal.OfficeArt;

/// <summary>Why the OfficeArt BLIP reader refused data. Each library maps these to its own public exceptions.</summary>
internal enum OfficeArtError
{
    /// <summary>A record runs past the end of its data, or its header is cut off.</summary>
    Truncated = 1,
    /// <summary>A record breaks MS-ODRAW: wrong recVer, recType or recInstance, or a length that does not fit its fields.</summary>
    InvalidRecord,
    /// <summary>A compressed metafile that does not inflate, or inflates to a size other than its header says.</summary>
    InvalidCompression,
    /// <summary>An <see cref="OfficeArtLimits"/> value was exceeded (see <see cref="OfficeArtLimitExceededException"/>).</summary>
    LimitExceeded,
}

internal enum OfficeArtLimit
{
    Entries = 1,
    BlipBytes,
    DecompressedBytes,
}

internal class OfficeArtFormatException : Exception
{
    public OfficeArtFormatException(OfficeArtError error, string message, long offset, Exception? inner = null)
        : base(message + " (at byte " + offset + ")", inner)
    {
        Error = error;
        Offset = offset;
    }

    public OfficeArtError Error { get; }

    /// <summary>The byte offset, in the data given to the reader, of the record involved.</summary>
    public long Offset { get; }
}

internal sealed class OfficeArtLimitExceededException : OfficeArtFormatException
{
    public OfficeArtLimitExceededException(OfficeArtLimit limit, long maximum, long actual, long offset)
        : base(OfficeArtError.LimitExceeded, "The picture data exceeds the " + limit + " limit: " + actual + " against a maximum of " + maximum + ".", offset)
    {
        Limit = limit;
        Maximum = maximum;
        Actual = actual;
    }

    public OfficeArtLimit Limit { get; }
    public long Maximum { get; }
    public long Actual { get; }
}

/// <summary>
/// Limits for the OfficeArt BLIP reader, passed in by the calling library. <c>new OfficeArtLimits()</c> is safe for
/// untrusted input; <see cref="ForTrustedInput"/> is the opt-out. Null turns a check off.
/// </summary>
internal sealed class OfficeArtLimits
{
    /// <summary>FBSE entries in one BStore container, or blocks in a delay stream. Default 65,536.</summary>
    public int? MaxEntries { get; init; } = 65_536;

    /// <summary>One BLIP record's stored size. Default 64 MiB.</summary>
    public long? MaxBlipBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>One metafile's inflated size (compressed EMF, WMF and PICT). Default 64 MiB.</summary>
    public long? MaxDecompressedBytes { get; init; } = 64L * 1024 * 1024;

    public static OfficeArtLimits ForTrustedInput() => new()
    {
        MaxEntries = null,
        MaxBlipBytes = null,
        MaxDecompressedBytes = 1L * 1024 * 1024 * 1024,
    };

    internal void Validate()
    {
        if (MaxEntries < 0) throw new ArgumentOutOfRangeException(nameof(MaxEntries));
        if (MaxBlipBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxBlipBytes));
        if (MaxDecompressedBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxDecompressedBytes));
    }
}
