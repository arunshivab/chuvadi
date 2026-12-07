using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

/// <summary>
/// An OpenDocument text file opened for reading: a zip package (.odt, .ott) or a flat XML document (.fodt).
/// Every XML part goes through the guarded reader (no DTDs, depth limit, element budget, cancellation), every zip
/// entry through the guarded part stream, and the container through <see cref="PackageGuard.Scan"/>, all with the
/// caller's <see cref="DocxReaderOptions"/>. A password-protected package (2.5.0, Q-ODT1) is decrypted entry by entry
/// on read, or, for LibreOffice's "wholesome" encryption, replaced by the package inside it (<see cref="OdfEncryption"/>).
/// </summary>
internal sealed class OdfPackage
{
    public const string TextMime = "application/vnd.oasis.opendocument.text";
    public const string TemplateMime = "application/vnd.oasis.opendocument.text-template";
    public const string MasterMime = "application/vnd.oasis.opendocument.text-master";
    public const string MasterTemplateMime = "application/vnd.oasis.opendocument.text-master-template";

    private readonly byte[] _bytes;
    private readonly DocxReaderOptions _o;
    private readonly CancellationToken _ct;
    private Dictionary<string, ZipArchiveEntry>? _entries;
    private ZipArchive? _zip;
    private readonly string? _password;
    private Dictionary<string, OdfEntryEncryption>? _encrypted;
    private OdfEncryption? _crypto;
    private long _inflated;

    /// <summary>True when the package was password-protected (decrypted with the password given).</summary>
    public bool WasEncrypted { get; private set; }

    public XElement? Content { get; private set; }
    public XElement? Styles { get; private set; }
    public XElement? Meta { get; private set; }
    public XElement? Settings { get; private set; }
    public bool IsFlat => _zip is null;
    public List<DocxSkippedPart> Skipped { get; } = new();

    private OdfPackage(byte[] bytes, DocxReaderOptions o, CancellationToken ct, ZipArchive? zip, string? password = null)
    {
        _bytes = bytes;
        _o = o;
        _ct = ct;
        _zip = zip;
        _password = password;
        if (zip is not null)
        {
            _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (var e in zip.Entries) _entries.TryAdd(e.FullName, e);
        }
    }

    /// <summary>True when the bytes start like a zip (PK\3\4).</summary>
    public static bool IsZip(ReadOnlySpan<byte> b) => b.Length >= 4 && b[0] == 0x50 && b[1] == 0x4B && b[2] == 3 && b[3] == 4;

    public static OdfPackage Open(byte[] bytes, DocxReaderOptions o, CancellationToken ct, string? password = null)
    {
        if (!IsZip(bytes))
        {
            var flat = new OdfPackage(bytes, o, ct, null);
            flat.LoadFlat();
            return flat;
        }
        using (var scan = new MemoryStream(bytes, writable: false))
            PackageGuard.Scan(scan, o, ct);
        var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        var pkg = new OdfPackage(bytes, o, ct, zip, password);
        pkg.LoadZip();
        return pkg;
    }

    private void LoadFlat()
    {
        var root = LoadXml(new MemoryStream(_bytes, writable: false), "document.fodt")
            ?? throw new DocxFormatException("Not an OpenDocument text file: the XML has no root element.");
        if (root.Name != OdfNs.Office + "document")
            throw new DocxFormatException("Not an OpenDocument text file: it is neither a zip package nor a flat office:document.");
        CheckMime((string?)root.Attribute(OdfNs.Office + "mimetype"), required: false);
        CheckBody(root);
        Content = root;
        Styles = root;
        Meta = root.Element(OdfNs.Office + "meta") is { } m ? root : null;
        Settings = root.Element(OdfNs.Office + "settings") is { } s ? root : null;
    }

    private void LoadZip()
    {
        CheckMimeEntry();
        ReadEncryption();
        if (!_entries!.ContainsKey("content.xml"))
            throw new DocxFormatException("Not an OpenDocument text file: the package has no content.xml.");
        Content = LoadPart("content.xml", required: true);
        CheckBody(Content!);
        Styles = LoadPart("styles.xml", required: false);
        Meta = LoadPart("meta.xml", required: false);
        Settings = LoadPart("settings.xml", required: false);
    }

    /// <summary>The body must be text: office:spreadsheet, office:presentation, office:drawing and the like are refused by name.</summary>
    private static void CheckBody(XElement root)
    {
        if (BodyText(root) is not null || root.Element(OdfNs.Office + "body") is not { } body) return;
        var kind = body.Elements().FirstOrDefault()?.Name.LocalName ?? "empty";
        throw new DocxFormatException("Not an OpenDocument text file: the document body is office:" + Shorten(kind) + ".");
    }

    /// <summary>
    /// The text body: office:text, or, as LibreOffice reads it, the body's one other office element when it is not
    /// another kind of document (spreadsheet, presentation, drawing, chart, image).
    /// </summary>
    public static XElement? BodyText(XElement root)
    {
        if (root.Element(OdfNs.Office + "body") is not { } body) return null;
        if (body.Element(OdfNs.Office + "text") is { } t) return t;
        var first = body.Elements().FirstOrDefault();
        if (first is null || first.Name.Namespace != OdfNs.Office) return null;
        return first.Name.LocalName is "spreadsheet" or "presentation" or "drawing" or "chart" or "image" or "database" ? null : first;
    }

    public static List<XElement> BodyTexts(XElement root)
    {
        var list = new List<XElement>();
        if (BodyText(root) is not { } first) return list;
        list.Add(first);
        if (first.Name == OdfNs.Office + "text")
            foreach (var more in first.ElementsAfterSelf(OdfNs.Office + "text")) list.Add(more);
        return list;
    }

    private static void CheckMime(string? mime, bool required)
    {
        if (mime is null) { if (required) throw new DocxFormatException("Not an OpenDocument text file: no mimetype."); return; }
        if (mime is TextMime or TemplateMime or MasterMime or MasterTemplateMime) return;
        throw new DocxFormatException("Not an OpenDocument text file: its type is '" + Shorten(mime) + "'.");
    }

    private static string Shorten(string s) => s.Length > 100 ? s[..100] + "…" : s;

    /// <summary>The mimetype entry (first, stored) says what the package is. A package without one is read if it has content.xml.</summary>
    private void CheckMimeEntry()
    {
        if (!_entries!.TryGetValue("mimetype", out var mimeEntry)) return;
        string mime;
        using (var s = GuardedPartStream.Wrap(mimeEntry.Open(), 4096, _ct, "mimetype"))
        using (var r = new StreamReader(s, Encoding.ASCII))
            mime = r.ReadToEnd().Trim();
        CheckMime(mime, required: true);
    }

    /// <summary>
    /// The manifest's encryption data (Q-ODT1). Without a password an encrypted package is
    /// <see cref="DocxPasswordRequiredException"/>; with one, its entries are decrypted as they are read, and a
    /// "wholesome" package (one encrypted-package entry) is decrypted now and replaced by the package inside it.
    /// </summary>
    private void ReadEncryption()
    {
        if (!_entries!.ContainsKey("META-INF/manifest.xml")) return;
        var manifest = LoadPart("META-INF/manifest.xml", required: false);
        if (manifest is null) return;
        if (!manifest.Elements(OdfNs.Manifest + "file-entry").Any(fe => fe.Element(OdfNs.Manifest + "encryption-data") is not null)) return;
        // The password is asked for first: without one, nothing of the encryption data is needed.
        if (string.IsNullOrEmpty(_password))
            throw new DocxPasswordRequiredException("This file is encrypted; supply a password to read it.");
        var encrypted = OdfEncryption.Read(manifest);
        if (encrypted.Count == 0) return;
        WasEncrypted = true;
        _encrypted = encrypted;
        _crypto = new OdfEncryption(_password, _o, _ct);
        if (!encrypted.TryGetValue(OdfEncryption.WholesomeEntry, out var whole)) return;

        // LibreOffice's wholesome encryption: the decrypted entry is the real package (a zip), read as any package is.
        var inner = ReadEncrypted(OdfEncryption.WholesomeEntry, whole);
        if (!IsZip(inner))
            throw new DocxFormatException("The encrypted package decrypted with the right password but does not hold a zip package.");
        using (var scan = new MemoryStream(inner, writable: false))
            PackageGuard.Scan(scan, _o, _ct);
        _zip = new ZipArchive(new MemoryStream(inner, writable: false), ZipArchiveMode.Read);
        _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        foreach (var e in _zip.Entries) _entries.TryAdd(e.FullName, e);
        _encrypted = null;
        CheckMimeEntry();
        if (_entries.ContainsKey("META-INF/manifest.xml") && LoadPart("META-INF/manifest.xml", required: false) is { } innerManifest
            && OdfEncryption.Read(innerManifest).Count > 0)
            throw new DocxFormatException("The encrypted package holds a package that is encrypted again; that is not read.");
    }

    /// <summary>An encrypted entry's stored bytes, within MaxPartBytes, decrypted and inflated.</summary>
    private byte[] ReadEncrypted(string name, OdfEntryEncryption e)
    {
        var entry = _entries![name];
        if (_o.MaxPartBytes is long max && entry.Length > max)
            throw new DocxSecurityLimitException(DocxLimit.PartBytes, entry.Length, max, "/" + name);
        byte[] stored;
        using (var raw = entry.Open())
        using (var s = GuardedPartStream.Wrap(raw, _o.MaxPartBytes, _ct, "/" + name))
        using (var ms = new MemoryStream())
        {
            s.CopyTo(ms);
            stored = ms.ToArray();
        }
        return _crypto!.Decrypt(e, stored, ref _inflated);
    }

    /// <summary>The entry's bytes as a stream: decrypted when the manifest says it is encrypted.</summary>
    private Stream OpenEntry(string name, ZipArchiveEntry entry)
    {
        if (_encrypted is not null && _encrypted.TryGetValue(name, out var e))
            return new MemoryStream(ReadEncrypted(name, e), writable: false);
        return entry.Open();
    }

    /// <summary>Loads a zip entry as XML; null (recorded as skipped) when an optional part is missing or unreadable.</summary>
    private XElement? LoadPart(string name, bool required)
    {
        if (!_entries!.TryGetValue(name, out var entry))
        {
            if (required) throw new DocxFormatException("Not an OpenDocument text file: the package has no " + name + ".");
            return null;
        }
        try
        {
            using var raw = OpenEntry(name, entry);
            using var s = GuardedPartStream.Wrap(raw, _o.MaxPartBytes, _ct, "/" + name);
            return LoadXml(s, "/" + name);
        }
        catch (Exception ex) when (!required && !DocxErrors.IsContract(ex) && ex is XmlException or InvalidDataException or IOException)
        {
            Skipped.Add(new DocxSkippedPart("/" + name, ex is XmlException ? DocxSkippedPartReason.NotWellFormed : DocxSkippedPartReason.Unreadable, ex));
            return null;
        }
    }

    private XElement? LoadXml(Stream s, string partName)
    {
        using var r = GuardedXmlReader.Create(s, _o.MaxXmlDepth, _o.MaxAttributesPerElement, _o.OperationBudget, _ct, partName, ignoreWhitespace: false, ignoreComments: true);
        var doc = XDocument.Load(r, LoadOptions.PreserveWhitespace);
        return doc.Root;
    }

    /// <summary>
    /// The bytes of a picture: a package entry named by xlink:href (relative to the package root), or the
    /// office:binary-data child of a draw:image (flat XML). Null, recorded as skipped, when it is missing,
    /// external, or larger than MaxPartBytes allows; limits and cancellation are thrown.
    /// </summary>
    public byte[]? Picture(XElement image)
    {
        if (image.Element(OdfNs.Office + "binary-data") is { } bin)
        {
            try
            {
                var b64 = bin.Value;
                if (_o.MaxPartBytes is long max && b64.Length / 4L * 3 > max)
                    throw new DocxSecurityLimitException(DocxLimit.PartBytes, b64.Length / 4L * 3, max, "office:binary-data");
                return Convert.FromBase64String(b64);
            }
            catch (FormatException ex)
            {
                Skipped.Add(new DocxSkippedPart("office:binary-data", DocxSkippedPartReason.Unreadable, ex));
                return null;
            }
        }
        var href = (string?)image.Attribute(OdfNs.XLink + "href");
        if (string.IsNullOrEmpty(href) || _entries is null) return null;
        if (href.Contains("://", StringComparison.Ordinal) || href.StartsWith('/') || href.StartsWith("..", StringComparison.Ordinal))
            return null; // a linked (external) picture is never fetched
        var name = href.StartsWith("./", StringComparison.Ordinal) ? href[2..] : href;
        name = Uri.UnescapeDataString(name);
        if (!_entries.TryGetValue(name, out var entry))
        {
            Skipped.Add(new DocxSkippedPart("/" + name, DocxSkippedPartReason.Missing, null));
            return null;
        }
        try
        {
            using var raw = OpenEntry(name, entry);
            using var s = GuardedPartStream.Wrap(raw, _o.MaxPartBytes, _ct, "/" + name);
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
        catch (Exception ex) when (!DocxErrors.IsContract(ex) && ex is InvalidDataException or IOException)
        {
            Skipped.Add(new DocxSkippedPart("/" + name, DocxSkippedPartReason.Unreadable, ex));
            return null;
        }
    }
}
