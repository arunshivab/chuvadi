using System;
using System.IO;

namespace Chuvadi.Slides.Internal;

/// <summary>Reads the caller's stream into memory within <see cref="SlidesReadOptions.MaxInputBytes"/>, cancellably. The
/// presentation then refers only to its own copy, so the caller's stream may be closed at once.</summary>
internal static class InputReader
{
    public static byte[] ReadAll(Stream source, ReadContext ctx)
    {
        long? max = ctx.Options.MaxInputBytes;
        if (source.CanSeek)
        {
            long remaining = source.Length - source.Position;
            if (max is long m && remaining > m) throw ctx.Limit(SlidesLimit.InputBytes, remaining, m);
        }
        using var ms = source.CanSeek ? new MemoryStream((int)Math.Min(source.Length - source.Position, int.MaxValue - 64)) : new MemoryStream();
        byte[] buf = new byte[81920];
        int n;
        while ((n = source.Read(buf, 0, buf.Length)) > 0)
        {
            ctx.ThrowIfCancelled();
            if (max is long m2 && ms.Length + n > m2) throw ctx.Limit(SlidesLimit.InputBytes, ms.Length + n, m2);
            ms.Write(buf, 0, n);
        }
        return ms.Length == ms.Capacity ? ms.GetBuffer() : ms.ToArray();
    }
}
