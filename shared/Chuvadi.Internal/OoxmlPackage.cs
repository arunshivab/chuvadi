using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Xml;

namespace Chuvadi.Internal;

/// <summary>
/// Represents an OOXML (Open Office XML) package. An OOXML package is a ZIP archive
/// containing a tree of XML parts plus a manifest ([Content_Types].xml) and relationship
/// files (.rels) describing how the parts connect.
///
/// This class is the foundation that xlsx (and future docx) writers and readers sit on.
/// It does NOT know anything about Excel, sheets, or styles — it only knows about parts,
/// content types, and relationships.
///
/// Usage (write):
///   using var pkg = OoxmlPackage.Create(stream);
///   using (var s = pkg.CreatePart("/xl/workbook.xml", "application/...+xml")) { ... }
///   pkg.AddRelationship("/", "/xl/workbook.xml", "...officeDocument", "rId1");
///   pkg.Close();
///
/// Usage (read):
///   using var pkg = OoxmlPackage.Open(stream);
///   foreach (var part in pkg.Parts) { ... }
///   using (var s = pkg.OpenPart("/xl/workbook.xml")) { ... }
/// </summary>
internal sealed class OoxmlPackage : IDisposable
{
    // ---- Constants -----------------------------------------------------------------

    /// <summary>Path of the content types manifest within the package.</summary>
    private const string ContentTypesPath = "[Content_Types].xml";

    /// <summary>Namespace for the content types manifest.</summary>
    private const string ContentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";

    /// <summary>Namespace for relationship files.</summary>
    private const string RelationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";

    // ---- State ---------------------------------------------------------------------

    private readonly ZipArchive _zip;
    private readonly bool _writeMode;
    private bool _closed;
    private bool _disposed;

    /// <summary>
    /// Parts written to the package (write mode) or discovered in it (read mode). Part names
    /// are case-sensitive when writing; when reading they are matched case-insensitively, as
    /// OPC requires (Part 2, 6.2.2.3) and as Excel, Word and POI do.
    /// </summary>
    private readonly Dictionary<string, PackagePart> _parts;

    /// <summary>Relationships keyed by their source part URI. The package root uses "/" as its source.</summary>
    private readonly Dictionary<string, List<PackageRelationship>> _relationships;

    /// <summary>
    /// Write mode: the relationship ids already used per source, so adding a relationship checks
    /// for a duplicate in constant time instead of scanning the list (saving 50,000 hyperlinks
    /// was quadratic). The lists above keep the order relationships are written in.
    /// </summary>
    private readonly Dictionary<string, HashSet<string>> _relationshipIds;

    /// <summary>
    /// Read mode: every zip entry keyed by its normalised part name ("/" + the entry name with
    /// '\' turned into '/'), matched case-insensitively. Some third-party writers store
    /// "[content_types].xml" in lower case and use '\' as the separator ("xl\styles.xml").
    /// When two entries differ only in case, the first one in the zip wins.
    /// </summary>
    private readonly Dictionary<string, ZipArchiveEntry>? _entries;

    /// <summary>Hardened read mode only (see <see cref="Open(Stream, PackageReadLimits, CancellationToken, bool)"/>):
    /// the limits, the cancellation token of the load, and the sources whose relationships have been read.</summary>
    private readonly PackageReadLimits? _limits;
    private readonly CancellationToken _ct;
    private readonly HashSet<string>? _relsLoaded;

    // ---- Construction --------------------------------------------------------------

    private OoxmlPackage(ZipArchive zip, bool writeMode)
    {
        _zip = zip;
        _writeMode = writeMode;
        var comparer = writeMode ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        _parts = new Dictionary<string, PackagePart>(comparer);
        _relationships = new Dictionary<string, List<PackageRelationship>>(comparer);
        _relationshipIds = new Dictionary<string, HashSet<string>>(comparer);
        if (!writeMode)
        {
            _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in zip.Entries)
            {
                var key = NormalizePartName(e.FullName);
                if (key.Length > 1 && !_entries.ContainsKey(key)) _entries[key] = e;
            }
        }
    }

    /// <summary>Hardened read mode: the entries come from a <see cref="BoundedZip"/> that has already applied the limits.</summary>
    private OoxmlPackage(BoundedZip zip, PackageReadLimits limits, CancellationToken ct)
    {
        _zip = zip.Archive;
        _writeMode = false;
        _limits = limits;
        _ct = ct;
        _parts = new Dictionary<string, PackagePart>(StringComparer.OrdinalIgnoreCase);
        _relationships = new Dictionary<string, List<PackageRelationship>>(StringComparer.OrdinalIgnoreCase);
        _relationshipIds = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        _relsLoaded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in zip.Names) _entries["/" + name] = zip.Entries[name];
    }

    /// <summary>
    /// Normalises a part name read from a package: '\' becomes '/', and the result starts
    /// with exactly one '/'. "xl\styles.xml" → "/xl/styles.xml"; "/xl/a.xml" is unchanged.
    /// </summary>
    internal static string NormalizePartName(string name)
    {
        if (name.IndexOf('\\') >= 0) name = name.Replace('\\', '/');
        return "/" + name.TrimStart('/');
    }

    /// <summary>
    /// Creates a new, empty OOXML package writing to the given stream. The stream must be
    /// writable and seekable; the caller is responsible for disposing it after the package
    /// is disposed (or for using a FileStream that the package's ZipArchive will close).
    /// </summary>
    public static OoxmlPackage Create(Stream output)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: false);
        return new OoxmlPackage(zip, writeMode: true);
    }

    /// <summary>
    /// Opens an existing OOXML package from the given stream. Reads [Content_Types].xml
    /// and all .rels files immediately to populate the parts and relationships dictionaries.
    /// </summary>
    public static OoxmlPackage Open(Stream input)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        var pkg = new OoxmlPackage(zip, writeMode: false);
        pkg.LoadContentTypes();
        pkg.LoadAllRelationships();
        return pkg;
    }

    /// <summary>
    /// Opens a package from an untrusted source with <paramref name="limits"/> applied, and
    /// <paramref name="ct"/> observed by every later read:
    /// <list type="bullet">
    /// <item>the zip container through <see cref="BoundedZip"/> (entry count from the end record before the entry list
    /// is built, declared sizes, total and ratio before anything is inflated, letter-case duplicates refused or
    /// first-wins as <see cref="PackageReadLimits.RefuseCaseDuplicates"/> says);</item>
    /// <item>[Content_Types].xml and each .rels part through <see cref="BoundedXml"/>, capped at
    /// <see cref="PackageReadLimits.MaxManifestBytes"/>, counted against the shared element budget;</item>
    /// <item>relationships read when first asked for unless <see cref="PackageReadLimits.LoadRelationshipsOnDemand"/>
    /// is false;</item>
    /// <item>override part names percent-decoded (OPC Part 2 §6.2.2.2); a relationship repeating an earlier Id of the
    /// same source, or with an empty Id, Type or Target, is skipped (the first one wins).</item>
    /// </list>
    /// The stream must be seekable; it is closed with the package unless <paramref name="leaveOpen"/> is true.
    /// Breaches throw <see cref="PackageReadLimitException"/>; damage throws <see cref="InvalidDataException"/>.
    /// <see cref="Open(Stream)"/> is unchanged by this method.
    /// </summary>
    public static OoxmlPackage Open(Stream input, PackageReadLimits limits, CancellationToken ct, bool leaveOpen = false)
    {
        if (input is null) throw new ArgumentNullException(nameof(input));
        if (limits is null) throw new ArgumentNullException(nameof(limits));
        BoundedZip zip = BoundedZip.Open(input, limits, ct, leaveOpen);
        try
        {
            var pkg = new OoxmlPackage(zip, limits, ct);
            pkg.LoadContentTypesBounded();
            if (!limits.LoadRelationshipsOnDemand)
                foreach (string name in zip.Names)
                    if (name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) pkg.LoadRelationshipsBounded(RelsPathToSourceUri(name));
            return pkg;
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    // ---- Write API -----------------------------------------------------------------

    /// <summary>
    /// Creates a new part in the package and returns a writable stream for its content.
    /// Caller MUST dispose the returned stream before creating another part. The part's
    /// content type is recorded for the [Content_Types].xml manifest written at Finalize.
    /// </summary>
    /// <param name="uri">Part URI, must begin with '/'. Example: "/xl/workbook.xml".</param>
    /// <param name="contentType">MIME type for [Content_Types].xml.</param>
    public Stream CreatePart(string uri, string contentType)
    {
        EnsureWriteMode();
        EnsureNotClosed();
        if (_parts.ContainsKey(uri))
            throw new InvalidOperationException($"Part '{uri}' already exists in this package.");

        var part = new PackagePart(uri, contentType);
        _parts[uri] = part;

        var entry = _zip.CreateEntry(part.ToZipEntryName(), CompressionLevel.Optimal);
        return entry.Open();
    }

    /// <summary>
    /// Adds a relationship from a source part (or the package root, indicated by sourceUri "/")
    /// to a target part. The target URI is converted to the appropriate relative form before
    /// writing the .rels file. Relationship IDs must be unique within a source's relationship set.
    /// </summary>
    /// <param name="sourceUri">Source part URI, or "/" for package-root relationships.</param>
    /// <param name="targetUri">Target part URI (always begins with '/').</param>
    /// <param name="relationshipType">OOXML relationship type URI.</param>
    /// <param name="id">Relationship ID, e.g. "rId1". Must be unique within the source's relationships.</param>
    public void AddRelationship(string sourceUri, string targetUri, string relationshipType, string id)
    {
        EnsureWriteMode();
        EnsureNotClosed();
        if (string.IsNullOrEmpty(sourceUri)) throw new ArgumentException("Source URI required.", nameof(sourceUri));
        if (string.IsNullOrEmpty(targetUri)) throw new ArgumentException("Target URI required.", nameof(targetUri));

        var target = MakeRelativeTarget(sourceUri, targetUri);
        AddRelationshipRecord(sourceUri, new PackageRelationship(id, relationshipType, target, isExternal: false));
    }

    /// <summary>
    /// Adds an EXTERNAL relationship — the target is an absolute URL (http, https, mailto, file)
    /// rather than a part path inside the package. The target string is preserved verbatim and
    /// the resulting Relationship element gets <c>TargetMode="External"</c>.
    /// </summary>
    public void AddExternalRelationship(string sourceUri, string targetUrl, string relationshipType, string id)
    {
        EnsureWriteMode();
        EnsureNotClosed();
        if (string.IsNullOrEmpty(sourceUri)) throw new ArgumentException("Source URI required.", nameof(sourceUri));
        if (string.IsNullOrEmpty(targetUrl)) throw new ArgumentException("Target URL required.", nameof(targetUrl));

        AddRelationshipRecord(sourceUri, new PackageRelationship(id, relationshipType, targetUrl, isExternal: true));
    }

    private void AddRelationshipRecord(string sourceUri, PackageRelationship rel)
    {
        if (!_relationships.TryGetValue(sourceUri, out var list))
        {
            list = new List<PackageRelationship>();
            _relationships[sourceUri] = list;
        }
        if (!_relationshipIds.TryGetValue(sourceUri, out var ids))
        {
            ids = new HashSet<string>(StringComparer.Ordinal);   // same test as the former `==` scan
            _relationshipIds[sourceUri] = ids;
        }
        if (!ids.Add(rel.Id))
            throw new InvalidOperationException(
                $"Relationship ID '{rel.Id}' is already used for source '{sourceUri}'.");
        list.Add(rel);
    }

    /// <summary>
    /// Writes [Content_Types].xml and all .rels files, then closes the underlying zip.
    /// After Close, no further writes are permitted. Calling Dispose without Close
    /// is tolerated — Dispose will auto-close — but explicit Close is preferred so
    /// any I/O errors surface to the caller cleanly.
    /// </summary>
    public void Close()
    {
        EnsureWriteMode();
        if (_closed) return;

        WriteContentTypes();
        WriteAllRelationships();

        _closed = true;
    }

    // ---- Read API ------------------------------------------------------------------

    /// <summary>
    /// All parts discovered in the package, in the order they appeared in [Content_Types].xml.
    /// </summary>
    public IEnumerable<PackagePart> Parts => _parts.Values;

    /// <summary>
    /// Opens a part for reading. Returns a stream; the caller must dispose it.
    /// </summary>
    public Stream OpenPart(string uri)
    {
        EnsureReadMode();
        var key = NormalizePartName(uri);
        if (!_parts.ContainsKey(key))
            throw new FileNotFoundException($"Part '{uri}' not found in package.");

        if (!_entries!.TryGetValue(key, out var entry))
            throw new InvalidDataException($"Part '{uri}' is declared in [Content_Types].xml but missing from the zip.");
        return _limits is null ? entry.Open() : BoundedZip.OpenEntry(entry, key[1..], null, _ct);
    }

    /// <summary>
    /// Hardened read mode: opens the zip entry for a part name (matched as in <see cref="HasEntry"/>, whether or not
    /// [Content_Types].xml declares it), capped at <paramref name="maxBytes"/> (null: no cap) and observing the load's
    /// cancellation. Returns null when there is no such entry.
    /// </summary>
    public Stream? OpenEntry(string uri, long? maxBytes)
    {
        EnsureHardened();
        string key = NormalizePartName(uri);
        return _entries!.TryGetValue(key, out var entry) ? BoundedZip.OpenEntry(entry, key[1..], maxBytes, _ct) : null;
    }

    /// <summary>The declared uncompressed size of a part's zip entry, or -1 when there is none (read mode).</summary>
    public long EntryLength(string uri)
    {
        EnsureReadMode();
        return _entries!.TryGetValue(NormalizePartName(uri), out var entry) ? entry.Length : -1;
    }

    /// <summary>The normalised names ("/a/b.xml") of every zip entry, folders left out, in central-directory order (read mode).</summary>
    public IEnumerable<string> EntryNames
    {
        get
        {
            EnsureReadMode();
            return _entries!.Keys;
        }
    }

    /// <summary>
    /// Resolves a relationship target against its source part (OPC Part 2 §9.3): the fragment is dropped, '\' becomes
    /// '/', percent-escapes are decoded, "." and ".." segments are applied. Returns the part name ("/a/b.xml"), or null
    /// for an empty target, an absolute URI, or a target that climbs above the package root. Use "/" as the source
    /// for package relationships.
    /// </summary>
    public static string? ResolveTarget(string sourceUri, string target)
    {
        if (target is null) return null;
        int hash = target.IndexOf('#');
        if (hash >= 0) target = target[..hash];
        if (target.Length == 0) return null;
        target = UnescapePartName(target.Replace('\\', '/'));
        if (target.Contains("://", StringComparison.Ordinal)) return null;
        var segments = new List<string>();
        if (!target.StartsWith('/'))
        {
            string source = (sourceUri ?? "/").Replace('\\', '/').TrimStart('/');
            int slash = source.LastIndexOf('/');
            if (slash > 0) segments.AddRange(source[..slash].Split('/', StringSplitOptions.RemoveEmptyEntries));
        }
        foreach (string seg in target.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (seg == ".") continue;
            if (seg == "..")
            {
                if (segments.Count == 0) return null;
                segments.RemoveAt(segments.Count - 1);
                continue;
            }
            segments.Add(seg);
        }
        return segments.Count == 0 ? null : "/" + string.Join('/', segments);
    }

    /// <summary>Percent-decoding of a part name (OPC Part 2 §6.2.2.2). A malformed escape is left as it is.</summary>
    public static string UnescapePartName(string s)
    {
        if (s.IndexOf('%') < 0) return s;
        try
        {
            return Uri.UnescapeDataString(s);
        }
        catch (UriFormatException)
        {
            return s;
        }
    }

    /// <summary>
    /// True if the package has the part. Part names are matched case-insensitively and '\'
    /// is accepted as a separator, as in <see cref="OpenPart"/>.
    /// </summary>
    public bool HasPart(string uri)
    {
        EnsureReadMode();
        return _parts.ContainsKey(NormalizePartName(uri));
    }

    /// <summary>
    /// True if the zip holds an entry for the part name (matched as in <see cref="HasPart"/>).
    /// A part can be declared in [Content_Types].xml (<see cref="HasPart"/> is true) and still have
    /// no entry; <see cref="OpenPart"/> then throws. Lets a reader tell a missing part from one it
    /// cannot open without matching exception text.
    /// </summary>
    public bool HasEntry(string uri)
    {
        EnsureReadMode();
        return _entries!.ContainsKey(NormalizePartName(uri));
    }

    /// <summary>
    /// The part with the given name (matched as in <see cref="HasPart"/>), or null. Its
    /// <see cref="PackagePart.Uri"/> is the name as the package declares it, which may differ
    /// in case from <paramref name="uri"/>.
    /// </summary>
    public PackagePart? GetPart(string uri)
    {
        EnsureReadMode();
        return _parts.TryGetValue(NormalizePartName(uri), out var p) ? p : null;
    }

    /// <summary>
    /// Returns the relationships originating at the given source URI. Use "/" for the
    /// package root. Returns an empty enumerable if the source has no relationships.
    /// </summary>
    public IEnumerable<PackageRelationship> GetRelationships(string sourceUri)
    {
        EnsureReadMode();
        if (sourceUri.Length > 1) sourceUri = NormalizePartName(sourceUri);
        if (_relsLoaded is not null && sourceUri.Length > 0 && !_relsLoaded.Contains(sourceUri)) LoadRelationshipsBounded(sourceUri);
        return _relationships.TryGetValue(sourceUri, out var list)
            ? (IEnumerable<PackageRelationship>)list
            : Array.Empty<PackageRelationship>();
    }

    // ---- Internal: write helpers ---------------------------------------------------

    /// <summary>
    /// Writes [Content_Types].xml at the root of the package. The standard requires this
    /// to declare every content type used. We emit one &lt;Override&gt; per part for simplicity
    /// (rather than &lt;Default&gt; entries keyed on extension), which is what Excel itself does
    /// for most parts. Default entries are added only for the universal "rels" and "xml" types.
    /// </summary>
    private void WriteContentTypes()
    {
        var entry = _zip.CreateEntry(ContentTypesPath, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = XmlWriter.Create(stream, new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = false,
            CloseOutput = false,
        });

        writer.WriteStartDocument(standalone: true);
        writer.WriteStartElement("Types", ContentTypesNs);

        // Default content types every OOXML package needs.
        writer.WriteStartElement("Default", ContentTypesNs);
        writer.WriteAttributeString("Extension", "rels");
        writer.WriteAttributeString("ContentType",
            "application/vnd.openxmlformats-package.relationships+xml");
        writer.WriteEndElement();

        writer.WriteStartElement("Default", ContentTypesNs);
        writer.WriteAttributeString("Extension", "xml");
        writer.WriteAttributeString("ContentType", "application/xml");
        writer.WriteEndElement();

        // Per-part overrides.
        foreach (var part in _parts.Values)
        {
            writer.WriteStartElement("Override", ContentTypesNs);
            writer.WriteAttributeString("PartName", part.Uri);
            writer.WriteAttributeString("ContentType", part.ContentType);
            writer.WriteEndElement();
        }

        writer.WriteEndElement(); // </Types>
        writer.WriteEndDocument();
        writer.Flush();
    }

    /// <summary>
    /// Writes one .rels file per source part that has relationships. The package root's
    /// relationships go to "/_rels/.rels"; a part at "/xl/workbook.xml" gets its relationships
    /// written to "/xl/_rels/workbook.xml.rels".
    /// </summary>
    private void WriteAllRelationships()
    {
        foreach (var kv in _relationships)
        {
            var sourceUri = kv.Key;
            var rels = kv.Value;
            if (rels.Count == 0) continue;

            var relsPath = GetRelsPathFor(sourceUri);
            var entry = _zip.CreateEntry(relsPath, CompressionLevel.Optimal);
            using var stream = entry.Open();
            using var writer = XmlWriter.Create(stream, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                Indent = false,
                CloseOutput = false,
            });

            writer.WriteStartDocument(standalone: true);
            writer.WriteStartElement("Relationships", RelationshipsNs);

            foreach (var rel in rels)
            {
                writer.WriteStartElement("Relationship", RelationshipsNs);
                writer.WriteAttributeString("Id", rel.Id);
                writer.WriteAttributeString("Type", rel.Type);
                writer.WriteAttributeString("Target", rel.Target);
                if (rel.IsExternal)
                    writer.WriteAttributeString("TargetMode", "External");
                writer.WriteEndElement();
            }

            writer.WriteEndElement(); // </Relationships>
            writer.WriteEndDocument();
            writer.Flush();
        }
    }

    /// <summary>
    /// Returns the zip-entry name where a given source's .rels file is stored.
    /// Package root ("/") → "_rels/.rels". Otherwise the rels file lives in a "_rels"
    /// folder beside the part, with ".rels" appended to the part's filename.
    /// </summary>
    private static string GetRelsPathFor(string sourceUri)
    {
        if (sourceUri == "/" || sourceUri == "")
            return "_rels/.rels";

        // Split the source URI into directory and filename.
        // "/xl/workbook.xml"  →  directory: "xl",  filename: "workbook.xml"
        // ".rels" path:        →  "xl/_rels/workbook.xml.rels"
        var trimmed = sourceUri.TrimStart('/');
        var lastSlash = trimmed.LastIndexOf('/');
        if (lastSlash < 0)
            return $"_rels/{trimmed}.rels";

        var dir = trimmed.Substring(0, lastSlash);
        var file = trimmed.Substring(lastSlash + 1);
        return $"{dir}/_rels/{file}.rels";
    }

    /// <summary>
    /// Computes the relationship Target attribute, given absolute source and target URIs.
    /// The Target is stored as a path relative to the source part's directory.
    /// For the package root, the target is stored without a leading slash but otherwise as-is.
    /// </summary>
    private static string MakeRelativeTarget(string sourceUri, string targetUri)
    {
        if (sourceUri == "/" || sourceUri == "")
        {
            // Root relationships use relative paths without leading slash.
            // E.g. target "/xl/workbook.xml" → "xl/workbook.xml".
            return targetUri.TrimStart('/');
        }

        // For non-root sources, compute a path relative to the source's directory.
        var sourceDir = GetDirectory(sourceUri);
        var targetTrimmed = targetUri.TrimStart('/');

        if (string.IsNullOrEmpty(sourceDir))
            return targetTrimmed;

        if (targetTrimmed.StartsWith(sourceDir + "/", StringComparison.Ordinal))
            return targetTrimmed.Substring(sourceDir.Length + 1);

        // Target is outside source's directory tree. Build a relative path with "../" segments.
        var sourceDirSegments = sourceDir.Split('/');
        return string.Concat(string.Join("/", new string[sourceDirSegments.Length].Fill("..")),
                             "/", targetTrimmed);
    }

    /// <summary>
    /// Returns the directory portion of a part URI, without leading slash.
    /// "/xl/workbook.xml" → "xl". "/sheet.xml" → "". "/xl/worksheets/sheet1.xml" → "xl/worksheets".
    /// </summary>
    private static string GetDirectory(string uri)
    {
        var trimmed = uri.TrimStart('/');
        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash < 0 ? "" : trimmed.Substring(0, lastSlash);
    }

    // ---- Internal: read helpers ----------------------------------------------------

    /// <summary>
    /// Parses [Content_Types].xml from the zip and populates _parts. Throws if the manifest
    /// is missing or malformed — without it, the package is not a valid OOXML file.
    /// </summary>
    private void LoadContentTypes()
    {
        // Matched case-insensitively: some writers store "[content_types].xml".
        if (!_entries!.TryGetValue("/" + ContentTypesPath, out var entry))
            throw new InvalidDataException("Package is missing [Content_Types].xml; not a valid OOXML package.");

        // A part's content type comes from an <Override PartName=.../> when present, otherwise
        // from the <Default Extension=.../> for its extension. Word writes media (images, fonts)
        // using Default entries, so honoring Defaults is required to open those parts — not just
        // the Overrides we ourselves emit. We collect both, then materialize a part for every
        // non-metadata zip entry, preferring its Override and falling back to its Default.
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        using (var stream = entry.Open())
        using (var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreWhitespace = true,
            IgnoreComments = true,
            CloseInput = false,
        }))
        {
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName == "Default")
                {
                    var ext = reader.GetAttribute("Extension");
                    var ct = reader.GetAttribute("ContentType");
                    if (ext is not null && ct is not null) defaults[ext.TrimStart('.')] = ct;
                }
                else if (reader.LocalName == "Override")
                {
                    var partName = reader.GetAttribute("PartName");
                    var contentType = reader.GetAttribute("ContentType");
                    if (!string.IsNullOrEmpty(partName) && contentType is not null)
                    {
                        partName = NormalizePartName(partName);
                        if (!overrides.ContainsKey(partName)) overrides[partName] = contentType;
                    }
                }
            }
        }

        // Register every Override part (these may not even correspond to a single extension rule).
        foreach (var (partName, contentType) in overrides)
        {
            if (contentType.Length == 0) continue;
            _parts[partName] = new PackagePart(partName, contentType);
        }

        // Register parts covered only by a Default extension mapping (e.g. /word/media/image1.png).
        // The .rels and [Content_Types].xml metadata files are not parts.
        foreach (var zipEntry in _zip.Entries)
        {
            var partName = NormalizePartName(zipEntry.FullName);
            if (_parts.ContainsKey(partName)) continue;
            if (partName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(partName, "/" + ContentTypesPath, StringComparison.OrdinalIgnoreCase)) continue;
            if (partName.Length <= 1 || partName.EndsWith("/", StringComparison.Ordinal)) continue;

            var dot = partName.LastIndexOf('.');
            if (dot < 0) continue;
            var ext = partName[(dot + 1)..];
            if (defaults.TryGetValue(ext, out var ct))
                _parts[partName] = new PackagePart(partName, ct);
        }
    }

    /// <summary>
    /// Discovers and parses every .rels file in the zip, populating _relationships.
    /// The package root's .rels lives at "_rels/.rels"; other parts' .rels files
    /// live at "&lt;dir&gt;/_rels/&lt;filename&gt;.rels". We map each .rels file back to its
    /// source URI by reversing this convention.
    /// </summary>
    private void LoadAllRelationships()
    {
        foreach (var entry in _zip.Entries)
        {
            var name = NormalizePartName(entry.FullName).Substring(1);
            if (!name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;

            var sourceUri = RelsPathToSourceUri(name);
            if (_relationships.ContainsKey(sourceUri)) continue;   // case-only duplicate: first wins
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                IgnoreWhitespace = true,
                IgnoreComments = true,
                CloseInput = false,
            });

            var list = new List<PackageRelationship>();
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName != "Relationship") continue;

                var id = reader.GetAttribute("Id");
                var type = reader.GetAttribute("Type");
                var target = reader.GetAttribute("Target");
                var targetMode = reader.GetAttribute("TargetMode");
                if (id is null || type is null || target is null) continue;

                var isExternal = string.Equals(targetMode, "External", StringComparison.OrdinalIgnoreCase);
                // An internal target is a part name: accept '\' as its separator.
                if (!isExternal && target.IndexOf('\\') >= 0) target = target.Replace('\\', '/');
                list.Add(new PackageRelationship(id, type, target, isExternal));
            }

            if (list.Count > 0)
                _relationships[sourceUri] = list;
        }
    }

    /// <summary>
    /// Reverses GetRelsPathFor: given a .rels entry name in the zip, returns the source URI
    /// it belongs to. "_rels/.rels" → "/". "xl/_rels/workbook.xml.rels" → "/xl/workbook.xml".
    /// </summary>
    private static string RelsPathToSourceUri(string relsZipEntry)
    {
        if (string.Equals(relsZipEntry, "_rels/.rels", StringComparison.OrdinalIgnoreCase))
            return "/";

        // "xl/_rels/workbook.xml.rels"  →  "/xl/workbook.xml"
        // "xl/worksheets/_rels/sheet1.xml.rels"  →  "/xl/worksheets/sheet1.xml"
        var lastRels = relsZipEntry.LastIndexOf("/_rels/", StringComparison.OrdinalIgnoreCase);
        if (lastRels < 0)
        {
            // "_rels/foo.xml.rels" at top level → "/foo.xml"
            const string prefix = "_rels/";
            if (relsZipEntry.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var fileName = relsZipEntry.Substring(prefix.Length);
                if (fileName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                    fileName = fileName.Substring(0, fileName.Length - 5);
                return "/" + fileName;
            }
            return "/" + relsZipEntry; // best effort
        }

        var dir = relsZipEntry.Substring(0, lastRels);
        var file = relsZipEntry.Substring(lastRels + "/_rels/".Length);
        if (file.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            file = file.Substring(0, file.Length - 5);
        return "/" + dir + "/" + file;
    }

    // ---- Internal: hardened read helpers --------------------------------------------

    /// <summary>A bounded reader for a manifest part ([Content_Types].xml or a .rels part); null when it is missing.</summary>
    private XmlReader? OpenManifest(string key)
    {
        if (!_entries!.TryGetValue(key, out var entry)) return null;
        Stream s = BoundedZip.OpenEntry(entry, key[1..], _limits!.MaxManifestBytes, _ct);
        try
        {
            return BoundedXml.Create(s, key[1..], _limits.MaxXmlDepth, _limits.Elements, _limits.Attributes,
                _limits.MaxXmlAttributesPerElement, _ct);
        }
        catch
        {
            s.Dispose();
            throw;
        }
    }

    /// <summary>[Content_Types].xml with the limits applied; the same rules as <see cref="LoadContentTypes"/>, with
    /// override part names percent-decoded.</summary>
    private void LoadContentTypesBounded()
    {
        const string key = "/" + ContentTypesPath;
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using XmlReader? reader = OpenManifest(key);
            if (reader is null)
                throw new InvalidDataException("Package is missing [Content_Types].xml; not a valid OOXML package.");
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName == "Default")
                {
                    var ext = reader.GetAttribute("Extension");
                    var ct = reader.GetAttribute("ContentType");
                    if (ext is not null && ct is not null) defaults.TryAdd(ext.TrimStart('.'), ct);
                }
                else if (reader.LocalName == "Override")
                {
                    var partName = reader.GetAttribute("PartName");
                    var contentType = reader.GetAttribute("ContentType");
                    if (!string.IsNullOrEmpty(partName) && contentType is not null)
                        overrides.TryAdd(NormalizePartName(UnescapePartName(partName)), contentType);
                }
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Malformed XML in '[Content_Types].xml': " + ex.Message, ex);
        }

        foreach (var (partName, contentType) in overrides)
        {
            if (contentType.Length == 0 || partName.Length <= 1) continue;
            _parts[partName] = new PackagePart(partName, contentType);
        }
        foreach (string partName in _entries!.Keys)
        {
            if (_parts.ContainsKey(partName)) continue;
            if (partName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(partName, key, StringComparison.OrdinalIgnoreCase)) continue;
            var dot = partName.LastIndexOf('.');
            if (dot < 0) continue;
            if (defaults.TryGetValue(partName[(dot + 1)..], out var ct)) _parts[partName] = new PackagePart(partName, ct);
        }
    }

    /// <summary>
    /// The relationships of one source, with the limits applied. The source is marked as read first, so a damaged
    /// .rels part throws once (<see cref="InvalidDataException"/>) and then reads as having no relationships.
    /// </summary>
    private void LoadRelationshipsBounded(string sourceUri)
    {
        if (!_relsLoaded!.Add(sourceUri)) return;
        string key = "/" + GetRelsPathFor(sourceUri);
        var list = new List<PackageRelationship>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using XmlReader? reader = OpenManifest(key);
            if (reader is null) return;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship") continue;
                var id = reader.GetAttribute("Id");
                var type = reader.GetAttribute("Type");
                var target = reader.GetAttribute("Target");
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(type) || string.IsNullOrEmpty(target) || !ids.Add(id)) continue;
                var isExternal = string.Equals(reader.GetAttribute("TargetMode"), "External", StringComparison.OrdinalIgnoreCase);
                if (!isExternal && target.IndexOf('\\') >= 0) target = target.Replace('\\', '/');
                list.Add(new PackageRelationship(id, type, target, isExternal));
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException("Malformed XML in '" + key[1..] + "': " + ex.Message, ex);
        }
        if (list.Count > 0) _relationships[sourceUri] = list;
    }

    private void EnsureHardened()
    {
        EnsureReadMode();
        if (_limits is null) throw new InvalidOperationException("This method needs a package opened with PackageReadLimits.");
    }

    // ---- Guards --------------------------------------------------------------------

    private void EnsureWriteMode()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_writeMode) throw new InvalidOperationException("Package was opened for read; write operations are not permitted.");
    }

    private void EnsureReadMode()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_writeMode) throw new InvalidOperationException("Package was created for write; read operations are not permitted until reopened.");
    }

    private void EnsureNotClosed()
    {
        if (_closed) throw new InvalidOperationException("Package has been closed; no further writes are permitted.");
    }

    // ---- Disposal ------------------------------------------------------------------

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_writeMode && !_closed)
        {
            // Defensive: auto-close on dispose so callers don't leave packages half-written.
            // We swallow exceptions here only to avoid masking the original exception that may
            // have prevented an explicit Close() call. Callers should still prefer to call
            // Close() explicitly so any errors surface cleanly.
            try { Close(); } catch { /* surface nothing during Dispose */ }
        }

        _zip.Dispose();
    }
}

/// <summary>
/// Small array helper used internally. Lives here to keep step 1 a single file plus its two types.
/// </summary>
internal static class ArrayFillExtensions
{
    public static string[] Fill(this string[] arr, string value)
    {
        for (int i = 0; i < arr.Length; i++) arr[i] = value;
        return arr;
    }
}
