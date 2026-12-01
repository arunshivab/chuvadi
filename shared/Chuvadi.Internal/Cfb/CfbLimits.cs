using System;

namespace Chuvadi.Internal.Cfb;

/// <summary>
/// Limits for <see cref="CfbReader"/>, passed in by the calling library (which maps them from its own public options).
/// <c>new CfbLimits()</c> gives values safe for untrusted input; <see cref="ForTrustedInput"/> is the explicit opt-out.
/// Every property is nullable: null turns that one check off. Every check is against what is actually read, never only
/// against what the file claims.
/// </summary>
internal sealed class CfbLimits
{
    /// <summary>The input's length in bytes. Default 256 MiB.</summary>
    public long? MaxInputBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Directory entries (128-byte slots in the directory chain, used or not). Default 65,536.</summary>
    public int? MaxDirectoryEntries { get; init; } = 65_536;

    /// <summary>Storage nesting: the root is depth 0 and its child storages depth 1. Default 32.</summary>
    public int? MaxStorageDepth { get; init; } = 32;

    /// <summary>One stream's size, checked when the stream is opened or read whole. Default 256 MiB.</summary>
    public long? MaxStreamBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>All bytes read from the input (structure and streams together). Default none; see <see cref="MaxTotalBytesReadPerInputByte"/>.</summary>
    public long? MaxTotalBytesRead { get; init; }

    /// <summary>
    /// All bytes read, as a multiple of the input's length. Default 4: aliasing is refused outright, so honest use
    /// reads each byte once, and this leaves room for a caller that reads a stream more than once.
    /// </summary>
    public int? MaxTotalBytesReadPerInputByte { get; init; } = 4;

    /// <summary>Limits for input the caller trusts: no input, stream or total-read caps; larger directory and depth caps.</summary>
    public static CfbLimits ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxDirectoryEntries = 1_048_576,
        MaxStorageDepth = 128,
        MaxStreamBytes = null,
        MaxTotalBytesRead = null,
        MaxTotalBytesReadPerInputByte = null,
    };

    internal void Validate()
    {
        if (MaxInputBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxInputBytes));
        if (MaxDirectoryEntries < 1) throw new ArgumentOutOfRangeException(nameof(MaxDirectoryEntries));
        if (MaxStorageDepth < 0) throw new ArgumentOutOfRangeException(nameof(MaxStorageDepth));
        if (MaxStreamBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxStreamBytes));
        if (MaxTotalBytesRead < 0) throw new ArgumentOutOfRangeException(nameof(MaxTotalBytesRead));
        if (MaxTotalBytesReadPerInputByte < 1) throw new ArgumentOutOfRangeException(nameof(MaxTotalBytesReadPerInputByte));
    }
}
