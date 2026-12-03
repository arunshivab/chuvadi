using System.Text;

namespace Chuvadi.Pim.Internal;

/// <summary>Writes a content line with CRLF, folded at 75 UTF-8 octets (RFC 5545 §3.1, RFC 6350 §3.2).</summary>
internal static class LineFolder
{
    /// <summary>
    /// Continuation lines start with one space. A UTF-8 sequence (or a surrogate pair) is never split, so unfolding
    /// gives back exactly <paramref name="line"/>.
    /// </summary>
    internal static void AppendLine(StringBuilder sb, bool fold, string line)
    {
        if (!fold) { sb.Append(line).Append("\r\n"); return; }
        int octets = 0;
        const int limit = 75;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            int len = c < 0x80 ? 1 : c < 0x800 ? 2 : char.IsHighSurrogate(c) && i + 1 < line.Length ? 4 : 3;
            if (octets + len > limit)
            {
                sb.Append("\r\n ");
                octets = 1;
            }
            sb.Append(c);
            if (len == 4) sb.Append(line[++i]);
            octets += len;
        }
        sb.Append("\r\n");
    }
}
