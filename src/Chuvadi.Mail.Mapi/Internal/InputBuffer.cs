using System;
using System.IO;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>Reads the input into memory within <see cref="MapiReaderOptions.MaxInputBytes"/>. Never touches the disk.</summary>
internal static class InputBuffer
{
    private const int ChunkSize = 81920;

    public static void CheckSize(long length, MapiReaderOptions options)
    {
        if (options.MaxInputBytes is long max && length > max)
            throw new MapiLimitExceededException(MapiLimit.InputBytes, max, length,
                $"The input is {length} bytes, over the limit of {max}.");
    }

    public static byte[] ReadAll(Stream stream, MapiReaderOptions options, CancellationToken ct)
    {
        if (!stream.CanRead)
            throw new ArgumentException("The stream cannot be read.", nameof(stream));
        long max = options.MaxInputBytes ?? Array.MaxLength;
        max = Math.Min(max, Array.MaxLength);

        if (stream.CanSeek)
        {
            long remaining = stream.Length - stream.Position;
            CheckSize(remaining, options);
            if (remaining > Array.MaxLength)
                throw new MapiLimitExceededException(MapiLimit.InputBytes, Array.MaxLength, remaining,
                    $"The input is {remaining} bytes, more than one array can hold.");
            var data = new byte[remaining];
            int read = 0;
            while (read < data.Length)
            {
                ct.ThrowIfCancellationRequested();
                int n = stream.Read(data, read, Math.Min(ChunkSize, data.Length - read));
                if (n == 0)
                    return data[..read]; // the stream ended early: what was there is the input
                read += n;
            }
            return data;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[ChunkSize];
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int n = stream.Read(chunk, 0, chunk.Length);
            if (n == 0)
                break;
            if (buffer.Length + n > max)
                throw new MapiLimitExceededException(MapiLimit.InputBytes, max, buffer.Length + n,
                    $"The input is more than {max} bytes, over the limit.");
            buffer.Write(chunk, 0, n);
        }
        return buffer.ToArray();
    }
}
