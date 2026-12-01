using System;

namespace Chuvadi.Internal.Rtf;

/// <summary>
/// Limits for <see cref="RtfTokenizer"/>, passed in by the calling library (mapped from its own public options).
/// <c>new RtfLimits()</c> is safe for untrusted input; <see cref="ForTrustedInput"/> is the explicit opt-out.
/// Every property is nullable: null turns that check off.
/// </summary>
internal sealed class RtfLimits
{
    /// <summary>The input's length. Default 64 MiB.</summary>
    public long? MaxInputBytes { get; init; } = 64L * 1024 * 1024;

    /// <summary>Open groups at any point. Default 256. The tokenizer itself never recurses; this bounds what consumers keep per group.</summary>
    public int? MaxGroupDepth { get; init; } = 256;

    /// <summary>Tokens returned (text runs, control words, symbols, groups, hex bytes, binary). Default 16 Mi.</summary>
    public long? MaxTokens { get; init; } = 16L * 1024 * 1024;

    /// <summary>One <c>\binN</c> block. Default 16 MiB.</summary>
    public long? MaxBinaryBytes { get; init; } = 16L * 1024 * 1024;

    public static RtfLimits ForTrustedInput() => new()
    {
        MaxInputBytes = null,
        MaxGroupDepth = 1024,
        MaxTokens = null,
        MaxBinaryBytes = null,
    };

    internal void Validate()
    {
        if (MaxInputBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxInputBytes));
        if (MaxGroupDepth < 1) throw new ArgumentOutOfRangeException(nameof(MaxGroupDepth));
        if (MaxTokens < 1) throw new ArgumentOutOfRangeException(nameof(MaxTokens));
        if (MaxBinaryBytes < 0) throw new ArgumentOutOfRangeException(nameof(MaxBinaryBytes));
    }
}
