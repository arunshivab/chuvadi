using System;
using System.Collections.Generic;
using System.IO;
using Chuvadi.Internal;

namespace Chuvadi.Slides.Internal.Pptx;

/// <summary>A relationship as stored, with its target resolved to a part name (null when external or outside the package).</summary>
internal sealed record Rel(string Id, string Type, string Target, bool External, string? Part)
{
    /// <summary>The last segment of the type URI ("slide", "image", "hyperlink"...), the same in Transitional and Strict.</summary>
    public string Kind => Type[(Type.LastIndexOf('/') + 1)..];
}

/// <summary>
/// The Open Packaging Conventions layer (ECMA-376 Part 2) for this reader, on the shared hardened
/// <see cref="OoxmlPackage"/> (D-431): content types, and relationships read lazily (only for the parts the reader
/// visits) through the shared bounded XML reader, so they count towards the element limit like every other part. A
/// relationships part that is damaged is skipped with a warning. Targets are resolved by
/// <see cref="OoxmlPackage.ResolveTarget"/>: a target that climbs above the package root, or is external, resolves to
/// no part. Part names here have no leading '/'.
/// </summary>
internal sealed class Opc
{
    private readonly OpcFiles _files;
    private readonly ReadContext _ctx;
    private readonly Dictionary<string, List<Rel>> _rels = new(StringComparer.OrdinalIgnoreCase);

    public Opc(OpcFiles files, ReadContext ctx)
    {
        _files = files;
        _ctx = ctx;
    }

    /// <summary>The package's files, for reading parts.</summary>
    public PackageFiles Zip => _files;

    /// <summary>The content type of a part, or null.</summary>
    public string? ContentType(string part) => _files.Package.GetPart("/" + PackageFiles.Normalize(part))?.ContentType;

    /// <summary>The relationships of a part ("" for the package root).</summary>
    public IReadOnlyList<Rel> RelsOf(string source)
    {
        source = PackageFiles.Normalize(source);
        if (_rels.TryGetValue(source, out List<Rel>? list)) return list;
        list = new List<Rel>();
        _rels[source] = list;
        string sourceUri = "/" + source;
        IEnumerable<PackageRelationship> rels;
        try
        {
            rels = _files.Package.GetRelationships(sourceUri);
        }
        catch (InvalidDataException ex)
        {
            _ctx.Warn(SlidesWarningCode.DamagedContent, "A relationships part is malformed and was skipped: " + ex.Message, null, source);
            return list;
        }
        catch (PackageReadLimitException ex)
        {
            throw SharedPackage.Translate(ex, _ctx, SlidesLimit.PartBytes)!;
        }
        foreach (PackageRelationship r in rels)
        {
            string? part = r.IsExternal ? null : OoxmlPackage.ResolveTarget(sourceUri, r.Target)?[1..];
            list.Add(new Rel(r.Id, r.Type, r.Target, r.IsExternal, part));
        }
        return list;
    }

    /// <summary>A relationship of <paramref name="source"/> by id, or null.</summary>
    public Rel? Rel(string source, string? id)
    {
        if (id is null) return null;
        foreach (Rel r in RelsOf(source)) if (r.Id == id) return r;
        return null;
    }

    /// <summary>The first relationship of the given kind (last type segment), or null.</summary>
    public Rel? RelOfKind(string source, string kind)
    {
        foreach (Rel r in RelsOf(source)) if (string.Equals(r.Kind, kind, StringComparison.OrdinalIgnoreCase)) return r;
        return null;
    }

    /// <summary>Resolves a relative target against its source part (no leading '/'); null when it leaves the package.</summary>
    public static string? Resolve(string source, string target)
        => OoxmlPackage.ResolveTarget("/" + PackageFiles.Normalize(source), target)?[1..];

    /// <summary>Percent-decoding of a part name (OPC Part 2 §6.2.2.2). Malformed escapes are left as they are.</summary>
    public static string Unescape(string s) => OoxmlPackage.UnescapePartName(s);

    /// <summary>Every .rels part's source in the package, for the active-content report.</summary>
    public IEnumerable<string> AllRelsSources()
    {
        foreach (string name in _files.Names)
        {
            if (!name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            int r = name.LastIndexOf("_rels/", StringComparison.OrdinalIgnoreCase);
            if (r < 0) continue;
            string file = name[(r + 6)..^5];
            yield return name[..r] + file;
        }
    }
}
