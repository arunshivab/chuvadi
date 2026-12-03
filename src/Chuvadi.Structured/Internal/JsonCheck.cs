using System;
using System.Text;
using System.Text.Json;
using System.Text.Unicode;
using System.Threading;

namespace Chuvadi.Structured.Internal;

/// <summary>
/// JSON input rules (RFC 8259): UTF-8 only (a UTF-8 byte-order mark is skipped; UTF-16 or UTF-32 is refused, §8.1),
/// every byte valid UTF-8 (D-427 Q19), no comments, no trailing commas, one value. A first pass with
/// <see cref="Utf8JsonReader"/> enforces depth, node and string limits before any tree is built.
/// </summary>
internal static class JsonCheck
{
    /// <summary>Depth handed to the BCL so that our own depth check (with our exception) is the one that applies.</summary>
    internal const int BclDepth = int.MaxValue;

    internal static ReadOnlyMemory<byte> Prepare(byte[] data)
    {
        ReadOnlySpan<byte> b = data;
        if (b.Length >= 4 && ((b[0] == 0xFF && b[1] == 0xFE && b[2] == 0 && b[3] == 0) || (b[0] == 0 && b[1] == 0 && b[2] == 0xFE && b[3] == 0xFF)))
            throw new StructuredFormatException("The JSON is UTF-32; JSON must be UTF-8 (RFC 8259 section 8.1).");
        if (b.Length >= 2 && ((b[0] == 0xFF && b[1] == 0xFE) || (b[0] == 0xFE && b[1] == 0xFF)))
            throw new StructuredFormatException("The JSON is UTF-16; JSON must be UTF-8 (RFC 8259 section 8.1).");
        int skip = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF ? 3 : 0;
        var body = new ReadOnlyMemory<byte>(data, skip, data.Length - skip);
        if (!Utf8.IsValid(body.Span))
        {
            int offset = skip + FirstInvalidUtf8(body.Span);
            throw new StructuredFormatException($"The JSON has a byte sequence that is invalid in UTF-8 at byte offset {offset}.");
        }
        return body;
    }

    private static int FirstInvalidUtf8(ReadOnlySpan<byte> s)
    {
        int i = 0;
        while (i < s.Length)
        {
            var status = System.Text.Rune.DecodeFromUtf8(s[i..], out _, out int consumed);
            if (status != System.Buffers.OperationStatus.Done) return i;
            i += consumed;
        }
        return -1;
    }

    internal static JsonReaderOptions ReaderOptions => new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = BclDepth,
    };

    internal static JsonDocumentOptions DocumentOptions => new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = BclDepth,
        AllowDuplicateProperties = true, // D-427 Q21: kept as written
    };

    internal static void Precheck(ReadOnlySpan<byte> json, StructuredReadLimits limits, CancellationToken ct)
    {
        int? maxDepth = limits.MaxDepth;
        int? maxNodes = limits.MaxNodes;
        int? maxString = limits.MaxStringChars;
        long nodes = 0;
        var reader = new Utf8JsonReader(json, isFinalBlock: true, new JsonReaderState(ReaderOptions));
        try
        {
            while (reader.Read())
            {
                if ((nodes & 0xFFF) == 0) ct.ThrowIfCancellationRequested();
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject:
                    case JsonTokenType.StartArray:
                    {
                        int depth = reader.CurrentDepth + 1;
                        if (maxDepth is int md && depth > md)
                            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxDepth), md, depth);
                        Count(ref nodes, maxNodes);
                        break;
                    }
                    case JsonTokenType.PropertyName:
                    case JsonTokenType.String:
                        Count(ref nodes, maxNodes);
                        if (maxString is int ms)
                        {
                            int raw = reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
                            // UTF-8 (escaped or not) never has fewer bytes than the UTF-16 characters it decodes to,
                            // so only strings longer in bytes than the limit need their exact length.
                            if (raw > ms)
                            {
                                int chars = reader.GetString()!.Length;
                                if (chars > ms)
                                    throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxStringChars), ms, chars);
                            }
                        }
                        break;
                    case JsonTokenType.Number:
                    case JsonTokenType.True:
                    case JsonTokenType.False:
                    case JsonTokenType.Null:
                        Count(ref nodes, maxNodes);
                        break;
                }
            }
        }
        catch (JsonException ex)
        {
            int? line = ex.LineNumber is long l ? (int)Math.Min(int.MaxValue, l + 1) : null;
            int? pos = ex.BytePositionInLine is long p ? (int)Math.Min(int.MaxValue, p + 1) : null;
            throw new StructuredFormatException("The JSON is not well-formed: " + ex.Message, line, pos, ex);
        }
    }

    private static void Count(ref long nodes, int? max)
    {
        nodes++;
        if (max is int m && nodes > m)
            throw new StructuredLimitExceededException(nameof(StructuredReadLimits.MaxNodes), m, nodes);
    }
}
