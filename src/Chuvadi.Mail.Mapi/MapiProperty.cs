using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Mail.Mapi.Internal;

namespace Chuvadi.Mail.Mapi;

/// <summary>The name of a named property (ids 0x8000 and up): a property set GUID plus a number or a string.</summary>
public sealed class MapiNamedProperty
{
    /// <summary>The property set the name belongs to (for example PS_PUBLIC_STRINGS).</summary>
    public Guid PropertySet { get; }
    /// <summary>The numeric name (LID) for a numeric named property; null for a string name.</summary>
    public uint? Lid { get; }
    /// <summary>The string name for a string named property, exactly as stored; null for a numeric name.</summary>
    public string? Name { get; }

    internal MapiNamedProperty(Guid propertySet, uint? lid, string? name)
    {
        PropertySet = propertySet;
        Lid = lid;
        Name = name;
    }

    public override string ToString() => Name is not null ? $"{PropertySet:B}/\"{Name}\"" : $"{PropertySet:B}/0x{Lid:X4}";
}

/// <summary>
/// One stored property of a message, recipient or attachment, exactly as the file holds it. Every property is
/// kept, including types and ids this library does not name. Values are read when asked for.
/// </summary>
public sealed class MapiProperty
{
    private readonly PropertyValueSource _source;
    private object? _cachedValue;
    private MapiValueWarnings _cachedWarnings;
    private bool _cached;

    /// <summary>The property tag: the id in the high 16 bits, the type in the low 16 bits.</summary>
    public uint Tag => ((uint)Id << 16) | (ushort)Type;
    /// <summary>The property id (0x0037 is the subject; 0x8000 and up are named properties).</summary>
    public ushort Id { get; }
    /// <summary>The stored type. A type this library does not name holds its raw number.</summary>
    public MapiPropertyType Type { get; }
    /// <summary>For a named property (id 0x8000 and up), its name; otherwise null.</summary>
    public MapiNamedProperty? Name { get; }
    /// <summary>The flags stored with the property in a .msg file (1 mandatory, 2 readable, 4 writable); 0 for TNEF.</summary>
    public uint Flags { get; }
    /// <summary>True for a multi-valued type (0x1000 bit set).</summary>
    public bool IsMultiValued => PropertyDecoder.IsMultiValued(Type);

    internal MapiProperty(ushort id, MapiPropertyType type, MapiNamedProperty? name, uint flags, PropertyValueSource source)
    {
        Id = id;
        Type = type;
        Name = name;
        Flags = flags;
        _source = source;
    }

    /// <summary>
    /// The exact stored bytes of the value: for a fixed-size type the value bytes, for a string or binary type the
    /// stored bytes (terminator included if the file stores one), for a multi-valued type the elements one after
    /// another. Nothing is decoded or changed.
    /// </summary>
    public ReadOnlyMemory<byte> GetRawBytes(CancellationToken cancellationToken = default) => _source.ReadRaw(cancellationToken);

    /// <summary>
    /// For a PtypObject property in a .msg file, the entries of the storage that holds it (every stream and storage in
    /// it, read-only, with bounded reads); null for any other property, or when the storage is missing. A TNEF object
    /// has no storage of its own: its bytes are <see cref="GetRawBytes"/>.
    /// </summary>
    public IReadOnlyList<MapiStorageEntry>? GetObjectStorageEntries(CancellationToken cancellationToken = default) =>
        Type == MapiPropertyType.Object ? _source.ObjectStorageEntries(cancellationToken) : null;

    /// <summary>For a multi-valued type, the exact stored bytes of each element; for a single-valued type, one
    /// element (the same bytes as <see cref="GetRawBytes"/>).</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> GetRawElements(CancellationToken cancellationToken = default) =>
        IsMultiValued ? _source.ReadRawElements(cancellationToken) : new ReadOnlyMemory<byte>[] { _source.ReadRaw(cancellationToken) };

    /// <summary>
    /// The value as a .NET type: <see cref="short"/>, <see cref="int"/>, <see cref="float"/>, <see cref="double"/>
    /// (also for PtypFloatingTime, the stored OLE date), <see cref="decimal"/> (PtypCurrency), <see cref="uint"/>
    /// (PtypErrorCode), <see cref="bool"/>, <see cref="long"/>, <see cref="DateTimeOffset"/> (PtypTime, UTC; null if
    /// out of range), <see cref="Guid"/>, <see cref="string"/>, a <see cref="byte"/> array (binary, object and
    /// unknown types), or an array of these for a multi-valued type.
    /// </summary>
    public object? GetValue(CancellationToken cancellationToken = default) => GetValue(out _, cancellationToken);

    /// <summary>As <see cref="GetValue(CancellationToken)"/>, also reporting how the value was read
    /// (<see cref="MapiValueWarnings"/>).</summary>
    public object? GetValue(out MapiValueWarnings warnings, CancellationToken cancellationToken = default)
    {
        if (_cached)
        {
            warnings = _cachedWarnings;
            return _cachedValue;
        }
        object? value = _source.Decode(Type, out warnings, out bool cacheable, cancellationToken);
        if (cacheable)
        {
            _cachedValue = value;
            _cachedWarnings = warnings;
            _cached = true;
        }
        return value;
    }

    public override string ToString() => $"0x{Tag:X8}" + (Name is null ? "" : " " + Name);
}

/// <summary>Every property of one message, recipient or attachment, in the order the file stores them.</summary>
public sealed class MapiPropertyBag : IReadOnlyList<MapiProperty>
{
    private readonly MapiProperty[] _properties;

    internal MapiPropertyBag(MapiProperty[] properties) => _properties = properties;

    internal static MapiPropertyBag Empty { get; } = new(Array.Empty<MapiProperty>());

    public int Count => _properties.Length;
    public MapiProperty this[int index] => _properties[index];

    /// <summary>The first property with this id, and with this type when <paramref name="type"/> is given.</summary>
    public MapiProperty? Find(ushort id, MapiPropertyType? type = null)
    {
        foreach (var p in _properties)
            if (p.Id == id && (type is null || p.Type == type))
                return p;
        return null;
    }

    /// <summary>The named property with this property set and numeric name.</summary>
    public MapiProperty? FindNamed(Guid propertySet, uint lid)
    {
        foreach (var p in _properties)
            if (p.Name is { Lid: uint l } n && l == lid && n.PropertySet == propertySet)
                return p;
        return null;
    }

    /// <summary>The named property with this property set and string name (compared exactly, ordinal).</summary>
    public MapiProperty? FindNamed(Guid propertySet, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var p in _properties)
            if (p.Name is { Name: string s } n && string.Equals(s, name, StringComparison.Ordinal) && n.PropertySet == propertySet)
                return p;
        return null;
    }

    public IEnumerator<MapiProperty> GetEnumerator() => ((IEnumerable<MapiProperty>)_properties).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _properties.GetEnumerator();
}
