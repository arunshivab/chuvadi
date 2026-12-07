using System;
using System.Collections.Generic;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// One contact. <see cref="Properties"/> holds every line of the card in file order (unknown, vendor and X-
/// properties included) and is the source of truth: the typed views below read from it, and the writer writes it.
/// Not thread-safe while being changed.
/// </summary>
public sealed class VCard
{
    public VCard()
    {
        Properties = new List<VCardProperty>();
    }

    /// <summary>The VERSION value exactly as written ("2.1", "3.0", "4.0"), or null when there is none.</summary>
    public string? Version => Find("VERSION")?.Value;

    /// <summary>Every property, in order. BEGIN and END are not properties; VERSION is.</summary>
    public IList<VCardProperty> Properties { get; }

    /// <summary>FN. Setting it changes the first FN property, or adds one.</summary>
    public string? FormattedName
    {
        get => Find("FN")?.Value;
        set
        {
            VCardProperty? p = Find("FN");
            if (value is null) { if (p is not null) Properties.Remove(p); return; }
            if (p is null) Properties.Add(new VCardProperty("FN", value));
            else p.Value = value;
        }
    }

    /// <summary>N, or null.</summary>
    public VCardName? Name => Find("N") is VCardProperty p ? new VCardName(p) : null;

    /// <summary>Sets N (family; given; additional; prefixes; suffixes), changing the first N property or adding one.</summary>
    public void SetName(string family, string given, string additional = "", string prefixes = "", string suffixes = "")
    {
        var components = new[] { new[] { family }, new[] { given }, new[] { additional }, new[] { prefixes }, new[] { suffixes } };
        VCardProperty? p = Find("N");
        if (p is null) Properties.Add(VCardProperty.FromComponents("N", components));
        else p.SetComponents(components);
    }

    public IReadOnlyList<VCardEmail> Emails => Views("EMAIL", p => new VCardEmail(p));
    public IReadOnlyList<VCardPhone> Phones => Views("TEL", p => new VCardPhone(p));
    public IReadOnlyList<VCardAddress> Addresses => Views("ADR", p => new VCardAddress(p));
    public IReadOnlyList<VCardUrl> Urls => Views("URL", p => new VCardUrl(p));
    public IReadOnlyList<VCardImpp> InstantMessaging => Views("IMPP", p => new VCardImpp(p));

    /// <summary>ORG, or null.</summary>
    public VCardOrganization? Organization => Find("ORG") is VCardProperty p ? new VCardOrganization(p) : null;

    /// <summary>TITLE, or null.</summary>
    public string? Title => Find("TITLE")?.Value;
    /// <summary>ROLE, or null.</summary>
    public string? Role => Find("ROLE")?.Value;
    /// <summary>Every NICKNAME value (comma lists split), in order.</summary>
    public IReadOnlyList<string> Nicknames => ListValues("NICKNAME");
    /// <summary>Every CATEGORIES value (comma lists split), in order.</summary>
    public IReadOnlyList<string> Categories => ListValues("CATEGORIES");
    /// <summary>Every NOTE, in order.</summary>
    public IReadOnlyList<string> Notes => Views("NOTE", p => p.Value);

    /// <summary>BDAY, or null.</summary>
    public VCardDate? Birthday => Date("BDAY");
    /// <summary>ANNIVERSARY (4.0), or null.</summary>
    public VCardDate? Anniversary => Date("ANNIVERSARY");

    /// <summary>The first PHOTO, or null.</summary>
    public VCardPhoto? Photo => Find("PHOTO") is VCardProperty p ? new VCardPhoto(p) : null;
    /// <summary>The first LOGO, or null.</summary>
    public VCardPhoto? Logo => Find("LOGO") is VCardProperty p ? new VCardPhoto(p) : null;

    public string? Uid => Find("UID")?.Value;
    /// <summary>KIND (4.0: individual, group, org, location), or null.</summary>
    public string? Kind => Find("KIND")?.Value;
    /// <summary>GENDER (4.0) as written, e.g. "F" or "O;non-binary", or null.</summary>
    public string? Gender => Find("GENDER")?.Value;
    /// <summary>REV as written, or null.</summary>
    public string? Revision => Find("REV")?.Value;

    /// <summary>Adds an EMAIL with optional TYPE values.</summary>
    public VCardEmail AddEmail(string address, params string[] types) => new(Add(new VCardProperty("EMAIL", address), types));

    /// <summary>Adds a TEL with optional TYPE values.</summary>
    public VCardPhone AddPhone(string number, params string[] types) => new(Add(new VCardProperty("TEL", number), types));

    /// <summary>Adds a URL with optional TYPE values.</summary>
    public VCardUrl AddUrl(string url, params string[] types) => new(Add(new VCardProperty("URL", url), types));

    /// <summary>Adds an ADR from its seven parts, with optional TYPE values.</summary>
    public VCardAddress AddAddress(string postOfficeBox, string extended, string street, string locality, string region,
        string postalCode, string country, params string[] types)
    {
        var p = VCardProperty.FromComponents("ADR", new[]
        {
            new[] { postOfficeBox }, new[] { extended }, new[] { street }, new[] { locality }, new[] { region },
            new[] { postalCode }, new[] { country },
        });
        return new VCardAddress(Add(p, types));
    }

    private VCardProperty Add(VCardProperty p, string[] types)
    {
        if (types is { Length: > 0 }) p.Parameters.Add(new VCardParameter("TYPE", types));
        Properties.Add(p);
        return p;
    }

    /// <summary>The first property named <paramref name="name"/> (case-insensitive), or null.</summary>
    public VCardProperty? Find(string name)
    {
        foreach (VCardProperty p in Properties)
            if (!p.IsMalformed && p.NameIs(name)) return p;
        return null;
    }

    /// <summary>Every property named <paramref name="name"/> (case-insensitive), in order.</summary>
    public IReadOnlyList<VCardProperty> FindAll(string name) => Views(name, p => p);

    private IReadOnlyList<T> Views<T>(string name, Func<VCardProperty, T> make)
    {
        var r = new List<T>();
        foreach (VCardProperty p in Properties)
            if (!p.IsMalformed && p.NameIs(name)) r.Add(make(p));
        return r;
    }

    private IReadOnlyList<string> ListValues(string name)
    {
        var r = new List<string>();
        foreach (VCardProperty p in Properties)
            if (!p.IsMalformed && p.NameIs(name))
                foreach (IReadOnlyList<string> c in p.Components)
                    r.AddRange(c);
        return r;
    }

    private VCardDate? Date(string name)
    {
        VCardProperty? p = Find(name);
        if (p is null) return null;
        bool isText = string.Equals(p.GetParameter("VALUE"), "text", StringComparison.OrdinalIgnoreCase);
        return VCardDate.Parse(p.Value, isText);
    }

    internal static Dialect DialectOf(string? version) => version?.Trim() switch
    {
        "2.1" => Dialect.VCard21,
        "4.0" => Dialect.VCard40,
        _ => Dialect.VCard30,
    };
}
