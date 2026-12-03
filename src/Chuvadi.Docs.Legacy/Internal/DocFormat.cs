using System;
using System.Buffers.Binary;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>Damage in the .doc structures: reported as <see cref="DocxFormatException"/> at the public boundary.</summary>
internal sealed class DocFormatException : Exception
{
    public DocFormatException(string message) : base(message) { }
}

/// <summary>Bounds-checked little-endian reads: every offset is checked against its stream.</summary>
internal static class Le
{
    public static ushort U16(ReadOnlySpan<byte> b, long at, string what)
    {
        Check(b, at, 2, what);
        return BinaryPrimitives.ReadUInt16LittleEndian(b.Slice((int)at));
    }

    public static short I16(ReadOnlySpan<byte> b, long at, string what) => unchecked((short)U16(b, at, what));

    public static uint U32(ReadOnlySpan<byte> b, long at, string what)
    {
        Check(b, at, 4, what);
        return BinaryPrimitives.ReadUInt32LittleEndian(b.Slice((int)at));
    }

    public static int I32(ReadOnlySpan<byte> b, long at, string what) => unchecked((int)U32(b, at, what));

    public static byte U8(ReadOnlySpan<byte> b, long at, string what)
    {
        Check(b, at, 1, what);
        return b[(int)at];
    }

    public static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> b, long at, long length, string what)
    {
        Check(b, at, length, what);
        return b.Slice((int)at, (int)length);
    }

    public static void Check(ReadOnlySpan<byte> b, long at, long length, string what)
    {
        if (at < 0 || length < 0 || at > b.Length || length > b.Length - at)
            throw new DocFormatException($"{what} lies outside its stream (offset {at}, length {length}, stream {b.Length} bytes).");
    }
}
