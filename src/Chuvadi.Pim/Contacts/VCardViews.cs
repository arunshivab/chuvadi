using System;
using System.Collections.Generic;

namespace Chuvadi.Pim.Contacts;

/// <summary>Preference of a property: vCard 4.0 PREF=1..100, or TYPE=pref (2.1, 3.0).</summary>
internal static class Pref
{
    internal static int? Value(VCardProperty p)
        => int.TryParse(p.GetParameter("PREF"), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : null;

    internal static bool IsPreferred(VCardProperty p)
    {
        if (p.GetParameter("PREF") is not null) return true;
        foreach (string t in p.Types)
            if (t.Equals("pref", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

/// <summary>N: the structured name. Each part may hold several values (4.0, and 3.0 additional names).</summary>
public sealed class VCardName
{
    internal VCardName(VCardProperty property)
    {
        Property = property;
        IReadOnlyList<IReadOnlyList<string>> c = property.Components;
        Family = Part(c, 0); Given = Part(c, 1); Additional = Part(c, 2); Prefixes = Part(c, 3); Suffixes = Part(c, 4);
    }

    internal static IReadOnlyList<string> Part(IReadOnlyList<IReadOnlyList<string>> c, int i)
        => i < c.Count ? c[i] : Array.Empty<string>();

    public IReadOnlyList<string> Family { get; }
    public IReadOnlyList<string> Given { get; }
    public IReadOnlyList<string> Additional { get; }
    public IReadOnlyList<string> Prefixes { get; }
    public IReadOnlyList<string> Suffixes { get; }
    /// <summary>The property this view reads.</summary>
    public VCardProperty Property { get; }
}

/// <summary>EMAIL.</summary>
public sealed class VCardEmail
{
    internal VCardEmail(VCardProperty p) { Property = p; }
    /// <summary>The address as written.</summary>
    public string Address => Property.Value;
    public IReadOnlyList<string> Types => Property.Types;
    /// <summary>PREF (4.0), or null.</summary>
    public int? Preference => Pref.Value(Property);
    /// <summary>PREF is present, or TYPE includes "pref".</summary>
    public bool IsPreferred => Pref.IsPreferred(Property);
    public VCardProperty Property { get; }
}

/// <summary>TEL.</summary>
public sealed class VCardPhone
{
    internal VCardPhone(VCardProperty p) { Property = p; }
    /// <summary>The number as written (a 4.0 "tel:" URI is given as written too).</summary>
    public string Number => Property.Value;
    public IReadOnlyList<string> Types => Property.Types;
    public int? Preference => Pref.Value(Property);
    public bool IsPreferred => Pref.IsPreferred(Property);
    public VCardProperty Property { get; }
}

/// <summary>ADR: post office box; extended address; street; locality; region; postal code; country.</summary>
public sealed class VCardAddress
{
    internal VCardAddress(VCardProperty p)
    {
        Property = p;
        IReadOnlyList<IReadOnlyList<string>> c = p.Components;
        PostOfficeBox = VCardName.Part(c, 0); Extended = VCardName.Part(c, 1); Street = VCardName.Part(c, 2);
        Locality = VCardName.Part(c, 3); Region = VCardName.Part(c, 4); PostalCode = VCardName.Part(c, 5); Country = VCardName.Part(c, 6);
    }

    public IReadOnlyList<string> PostOfficeBox { get; }
    public IReadOnlyList<string> Extended { get; }
    public IReadOnlyList<string> Street { get; }
    public IReadOnlyList<string> Locality { get; }
    public IReadOnlyList<string> Region { get; }
    public IReadOnlyList<string> PostalCode { get; }
    public IReadOnlyList<string> Country { get; }
    /// <summary>The 4.0 LABEL parameter (the formatted address), or null. A 2.1/3.0 LABEL property is a separate property.</summary>
    public string? Label => Property.GetParameter("LABEL");
    public IReadOnlyList<string> Types => Property.Types;
    public int? Preference => Pref.Value(Property);
    public bool IsPreferred => Pref.IsPreferred(Property);
    public VCardProperty Property { get; }
}

/// <summary>ORG: the organisation name, then units.</summary>
public sealed class VCardOrganization
{
    internal VCardOrganization(VCardProperty p)
    {
        Property = p;
        IReadOnlyList<IReadOnlyList<string>> c = p.Components;
        Name = c.Count > 0 ? string.Join(",", c[0]) : string.Empty;
        var units = new List<string>();
        for (int i = 1; i < c.Count; i++) units.Add(string.Join(",", c[i]));
        Units = units;
    }

    /// <summary>The first component (an unescaped ',' inside it is kept as ',').</summary>
    public string Name { get; }
    public IReadOnlyList<string> Units { get; }
    public VCardProperty Property { get; }
}

/// <summary>URL.</summary>
public sealed class VCardUrl
{
    internal VCardUrl(VCardProperty p) { Property = p; }
    public string Url => Property.Value;
    public IReadOnlyList<string> Types => Property.Types;
    public VCardProperty Property { get; }
}

/// <summary>IMPP (and the older X-AIM, X-SKYPE … properties are left as they are).</summary>
public sealed class VCardImpp
{
    internal VCardImpp(VCardProperty p) { Property = p; }
    /// <summary>The URI as written, e.g. "xmpp:alice@example.com".</summary>
    public string Uri => Property.Value;
    public IReadOnlyList<string> Types => Property.Types;
    public VCardProperty Property { get; }
}

/// <summary>PHOTO or LOGO: inline data, or a URI (never fetched).</summary>
public sealed class VCardPhoto
{
    internal VCardPhoto(VCardProperty p)
    {
        Property = p;
        if (!p.IsInlineBinary) Uri = p.Value;
    }

    /// <summary>The media type as written ("JPEG", "image/jpeg"), or null.</summary>
    public string? MediaType => Property.MediaType ?? (Property.IsInlineBinary ? Property.GetParameter("TYPE") : null);
    /// <summary>The image bytes, or null (a URI, or <see cref="DataOmitted"/>).</summary>
    public ReadOnlyMemory<byte>? Data => Property.Binary;
    /// <summary>The URI when the photo is a link, or null. The library never fetches it.</summary>
    public string? Uri { get; }
    /// <summary>The data was larger than MaxBinaryBytes and was not decoded.</summary>
    public bool DataOmitted => Property.DataOmitted;
    public VCardProperty Property { get; }
}
