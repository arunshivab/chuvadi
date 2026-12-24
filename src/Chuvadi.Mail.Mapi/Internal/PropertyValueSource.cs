using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>How 8-bit strings of one object are decoded, and whether the format stores string terminators.</summary>
internal sealed class StringContext
{
    public Encoding String8Encoding { get; }
    public bool CodePageIsFallback { get; }
    public bool TerminatorExpected { get; }

    public StringContext(Encoding string8Encoding, bool codePageIsFallback, bool terminatorExpected)
    {
        String8Encoding = string8Encoding;
        CodePageIsFallback = codePageIsFallback;
        TerminatorExpected = terminatorExpected;
    }

    /// <summary>
    /// The context for an object: PidTagMessageCodepage, then PidTagInternetCodepage, then the fallback
    /// (approved Q9). A code page this platform cannot decode also falls back.
    /// </summary>
    public static StringContext Resolve(int? messageCodePage, int? internetCodePage, int fallbackCodePage, bool terminatorExpected)
    {
        foreach (int? cp in new[] { messageCodePage, internetCodePage })
        {
            if (cp is int c && CodePages.TryGet(c) is Encoding e)
                return new StringContext(e, codePageIsFallback: false, terminatorExpected);
        }
        return new StringContext(CodePages.TryGet(fallbackCodePage)!, codePageIsFallback: true, terminatorExpected);
    }
}

/// <summary>
/// Where a property's bytes come from. Containers (.msg, TNEF) supply the bytes; decoding is shared. Every read is
/// bounded by the container's limits before memory is allocated.
/// </summary>
internal abstract class PropertyValueSource
{
    /// <summary>Values up to this size are cached after the first decode.</summary>
    private const int CacheLimitBytes = 64 * 1024;

    protected StringContext Strings { get; }

    protected PropertyValueSource(StringContext strings) => Strings = strings;

    /// <summary>The exact stored bytes (for multi-valued properties: the elements one after another).</summary>
    public abstract byte[] ReadRaw(CancellationToken cancellationToken);

    /// <summary>The exact stored bytes of each element of a multi-valued property.</summary>
    public abstract IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken cancellationToken);

    /// <summary>The declared size in bytes, if the container knows it without reading (used for cache decisions).</summary>
    public abstract long DeclaredLength { get; }

    /// <summary>For a PtypObject property stored as a compound-file storage (.msg), that storage's entries; otherwise
    /// null (D-505, M3).</summary>
    public virtual IReadOnlyList<MapiStorageEntry>? ObjectStorageEntries(CancellationToken cancellationToken) => null;

    public object? Decode(MapiPropertyType type, out MapiValueWarnings warnings, out bool cacheable, CancellationToken cancellationToken)
    {
        warnings = MapiValueWarnings.None;
        cacheable = DeclaredLength <= CacheLimitBytes;
        MapiPropertyType element = PropertyDecoder.ElementType(type);

        if (!PropertyDecoder.IsMultiValued(type))
        {
            byte[] raw = ReadRaw(cancellationToken);
            return DecodeSingle(element, raw, ref warnings);
        }

        int fixedSize = PropertyDecoder.FixedSize(element);
        if (fixedSize > 0)
            return PropertyDecoder.DecodeFixedArray(element, ReadRaw(cancellationToken), ref warnings);

        IReadOnlyList<ReadOnlyMemory<byte>> elements = ReadRawElements(cancellationToken);
        switch (element)
        {
            case MapiPropertyType.String:
            case MapiPropertyType.String8:
            {
                var a = new string[elements.Count];
                for (int i = 0; i < a.Length; i++)
                    a[i] = (string)DecodeSingle(element, elements[i].Span, ref warnings)!;
                return a;
            }
            default:
            {
                var a = new byte[elements.Count][];
                for (int i = 0; i < a.Length; i++)
                    a[i] = elements[i].ToArray();
                return a;
            }
        }
    }

    private object? DecodeSingle(MapiPropertyType element, ReadOnlySpan<byte> raw, ref MapiValueWarnings warnings)
    {
        switch (element)
        {
            case MapiPropertyType.String:
                return PropertyDecoder.DecodeUnicode(raw, Strings.TerminatorExpected, ref warnings);
            case MapiPropertyType.String8:
                if (Strings.CodePageIsFallback)
                    warnings |= MapiValueWarnings.CodePageFallback;
                return PropertyDecoder.DecodeString8(raw, Strings.String8Encoding, Strings.TerminatorExpected, ref warnings);
            case MapiPropertyType.Null:
            case MapiPropertyType.Unspecified:
                return null;
        }
        int size = PropertyDecoder.FixedSize(element);
        if (size > 0)
        {
            if (raw.Length < size)
                return raw.ToArray(); // too short to be the type: the bytes, exactly
            return PropertyDecoder.DecodeFixed(element, raw, ref warnings);
        }
        return raw.ToArray(); // binary, object, server id, restriction, rule action and unknown types
    }
}

/// <summary>A value already in memory (fixed-size values in a property stream, TNEF values, tests).</summary>
internal sealed class InlineValueSource : PropertyValueSource
{
    private readonly byte[] _raw;
    private readonly ReadOnlyMemory<byte>[]? _elements;

    public InlineValueSource(byte[] raw, StringContext strings, ReadOnlyMemory<byte>[]? elements = null) : base(strings)
    {
        _raw = raw;
        _elements = elements;
    }

    public override long DeclaredLength => _raw.Length;
    public override byte[] ReadRaw(CancellationToken cancellationToken) => (byte[])_raw.Clone();

    public override IReadOnlyList<ReadOnlyMemory<byte>> ReadRawElements(CancellationToken cancellationToken)
    {
        if (_elements is not null)
            return _elements;
        return new ReadOnlyMemory<byte>[] { _raw };
    }
}
