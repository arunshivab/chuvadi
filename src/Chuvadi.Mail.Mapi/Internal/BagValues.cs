using System;
using System.Threading;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>Typed reads of well-known properties from a bag. A property of an unexpected type reads as absent;
/// it is still in the bag, exactly as stored.</summary>
internal static class BagValues
{
    public static MapiProperty? FindString(MapiPropertyBag bag, ushort id) =>
        bag.Find(id, MapiPropertyType.String) ?? bag.Find(id, MapiPropertyType.String8);

    public static string? String(MapiPropertyBag bag, ushort id, CancellationToken ct) =>
        FindString(bag, id)?.GetValue(ct) as string;

    public static int? Int32(MapiPropertyBag bag, ushort id, CancellationToken ct) =>
        bag.Find(id, MapiPropertyType.Integer32)?.GetValue(ct) is int v ? v : null;

    public static bool? Boolean(MapiPropertyBag bag, ushort id, CancellationToken ct) =>
        bag.Find(id, MapiPropertyType.Boolean)?.GetValue(ct) is bool v ? v : null;

    public static DateTimeOffset? Time(MapiPropertyBag bag, ushort id, CancellationToken ct) =>
        bag.Find(id, MapiPropertyType.Time)?.GetValue(ct) as DateTimeOffset?;

    public static bool Has(MapiPropertyBag bag, ushort id) => bag.Find(id) is not null;
}
