using System;
using System.Buffers.Binary;
using System.Text;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>
/// Decodes property values ([MS-OXCDATA] 2.11.1) from their stored bytes, the same way for .msg and TNEF. Values are
/// read exactly: strings keep every character the bytes hold (lone surrogates and embedded NULs included); nothing is
/// trimmed or normalised. Anything the decoder had to decide is reported in <see cref="MapiValueWarnings"/>.
/// </summary>
internal static class PropertyDecoder
{
    /// <summary>Largest FILETIME .NET can represent (9999-12-31 23:59:59.9999999 UTC).</summary>
    private static readonly long MaxFileTime = DateTime.MaxValue.ToFileTimeUtc();

    /// <summary>Size in bytes of one value of a fixed-size type, or 0 if the type is not fixed-size.</summary>
    public static int FixedSize(MapiPropertyType type) => (MapiPropertyType)((ushort)type & 0x0FFF) switch
    {
        MapiPropertyType.Integer16 => 2,
        MapiPropertyType.Integer32 => 4,
        MapiPropertyType.Floating32 => 4,
        MapiPropertyType.Floating64 => 8,
        MapiPropertyType.Currency => 8,
        MapiPropertyType.FloatingTime => 8,
        MapiPropertyType.ErrorCode => 4,
        MapiPropertyType.Boolean => 1,
        MapiPropertyType.Integer64 => 8,
        MapiPropertyType.Time => 8,
        MapiPropertyType.Guid => 16,
        _ => 0,
    };

    public static bool IsMultiValued(MapiPropertyType type) => ((ushort)type & 0x1000) != 0;

    public static MapiPropertyType ElementType(MapiPropertyType type) => (MapiPropertyType)((ushort)type & 0x0FFF);

    /// <summary>
    /// Decodes a UTF-16LE string exactly. When <paramref name="terminatorExpected"/> is true (the format stores a
    /// terminator, as TNEF does), one trailing U+0000 is removed. Otherwise a trailing U+0000 is kept and flagged.
    /// An odd last byte is not part of the string and is flagged.
    /// </summary>
    public static string DecodeUnicode(ReadOnlySpan<byte> bytes, bool terminatorExpected, ref MapiValueWarnings warnings)
    {
        if ((bytes.Length & 1) != 0)
        {
            warnings |= MapiValueWarnings.OddByteCount;
            bytes = bytes[..^1];
        }
        int chars = bytes.Length / 2;
        if (chars > 0 && bytes[^1] == 0 && bytes[^2] == 0)
        {
            if (terminatorExpected)
                chars--;
            else
                warnings |= MapiValueWarnings.TrailingNull;
        }
        if (chars == 0)
            return string.Empty;
        return string.Create(chars, bytes.ToArray(), static (span, b) =>
        {
            // Read code units directly so lone surrogates survive exactly (Encoding.Unicode would replace them).
            for (int i = 0; i < span.Length; i++)
                span[i] = (char)BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(2 * i));
        });
    }

    /// <summary>
    /// Decodes an 8-bit string in <paramref name="encoding"/>. When <paramref name="terminatorExpected"/> is true one
    /// trailing 0x00 is removed; otherwise a trailing 0x00 is kept and flagged. Bytes that do not decode become U+FFFD
    /// and are flagged; the exact bytes stay with the caller.
    /// </summary>
    public static string DecodeString8(ReadOnlySpan<byte> bytes, Encoding encoding, bool terminatorExpected, ref MapiValueWarnings warnings)
    {
        if (bytes.Length > 0 && bytes[^1] == 0)
        {
            if (terminatorExpected)
                bytes = bytes[..^1];
            else
                warnings |= MapiValueWarnings.TrailingNull;
        }
        if (bytes.Length == 0)
            return string.Empty;
        var strict = (Encoding)encoding.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        try
        {
            return strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            warnings |= MapiValueWarnings.InvalidBytesReplaced;
            var lenient = (Encoding)encoding.Clone();
            lenient.DecoderFallback = new DecoderReplacementFallback("\uFFFD");
            return lenient.GetString(bytes);
        }
    }

    /// <summary>
    /// Decodes one value of a fixed-size type from the start of <paramref name="value"/> (which must hold at least
    /// <see cref="FixedSize"/> bytes). Returns null for a type that is not fixed-size, or for a time out of range
    /// (flagged).
    /// </summary>
    public static object? DecodeFixed(MapiPropertyType elementType, ReadOnlySpan<byte> value, ref MapiValueWarnings warnings)
    {
        switch (elementType)
        {
            case MapiPropertyType.Integer16: return BinaryPrimitives.ReadInt16LittleEndian(value);
            case MapiPropertyType.Integer32: return BinaryPrimitives.ReadInt32LittleEndian(value);
            case MapiPropertyType.Floating32: return BinaryPrimitives.ReadSingleLittleEndian(value);
            case MapiPropertyType.Floating64: return BinaryPrimitives.ReadDoubleLittleEndian(value);
            // PtypCurrency: a signed 64-bit integer, the amount times 10,000 ([MS-OXCDATA] 2.11.1). Exact in decimal.
            case MapiPropertyType.Currency: return BinaryPrimitives.ReadInt64LittleEndian(value) / 10_000m;
            // PtypFloatingTime: an OLE Automation date; kept as the stored double so no rounding is introduced.
            case MapiPropertyType.FloatingTime: return BinaryPrimitives.ReadDoubleLittleEndian(value);
            case MapiPropertyType.ErrorCode: return BinaryPrimitives.ReadUInt32LittleEndian(value);
            // PtypBoolean: one byte in .msg ([MS-OXCDATA]), 16 bits in TNEF ([MS-OXTNEF] 2.1.3.4: non-zero is TRUE).
            // The container passes exactly the stored value bytes; any non-zero value reads as true, the raw bytes keep it.
            case MapiPropertyType.Boolean: return value.Length >= 2 ? (value[0] | value[1]) != 0 : value[0] != 0;
            case MapiPropertyType.Integer64: return BinaryPrimitives.ReadInt64LittleEndian(value);
            case MapiPropertyType.Time: return DecodeTime(BinaryPrimitives.ReadInt64LittleEndian(value), ref warnings);
            case MapiPropertyType.Guid: return new Guid(value[..16]);
            default: return null;
        }
    }

    /// <summary>A FILETIME (100-ns ticks since 1601-01-01 UTC) as a UTC <see cref="DateTimeOffset"/>, exactly;
    /// null (flagged) if .NET cannot represent it.</summary>
    public static DateTimeOffset? DecodeTime(long fileTime, ref MapiValueWarnings warnings)
    {
        if (fileTime < 0 || fileTime > MaxFileTime)
        {
            warnings |= MapiValueWarnings.TimeOutOfRange;
            return null;
        }
        return new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime), TimeSpan.Zero);
    }

    /// <summary>Decodes a run of fixed-size values (a multi-valued fixed property) into a typed array.</summary>
    public static Array DecodeFixedArray(MapiPropertyType elementType, ReadOnlySpan<byte> bytes, ref MapiValueWarnings warnings)
    {
        int size = FixedSize(elementType);
        int count = size == 0 ? 0 : bytes.Length / size;
        switch (elementType)
        {
            case MapiPropertyType.Integer16: { var a = new short[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes[(i * size)..]); return a; }
            case MapiPropertyType.Integer32: { var a = new int[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadInt32LittleEndian(bytes[(i * size)..]); return a; }
            case MapiPropertyType.Floating32: { var a = new float[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes[(i * size)..]); return a; }
            case MapiPropertyType.Floating64:
            case MapiPropertyType.FloatingTime: { var a = new double[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadDoubleLittleEndian(bytes[(i * size)..]); return a; }
            case MapiPropertyType.Currency: { var a = new decimal[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadInt64LittleEndian(bytes[(i * size)..]) / 10_000m; return a; }
            case MapiPropertyType.Integer64: { var a = new long[count]; for (int i = 0; i < count; i++) a[i] = BinaryPrimitives.ReadInt64LittleEndian(bytes[(i * size)..]); return a; }
            case MapiPropertyType.Time: { var a = new DateTimeOffset?[count]; for (int i = 0; i < count; i++) a[i] = DecodeTime(BinaryPrimitives.ReadInt64LittleEndian(bytes[(i * size)..]), ref warnings); return a; }
            case MapiPropertyType.Guid: { var a = new Guid[count]; for (int i = 0; i < count; i++) a[i] = new Guid(bytes.Slice(i * size, 16)); return a; }
            default: return Array.Empty<object>();
        }
    }
}
