using System;

namespace Chuvadi.Docs.Internal;

/// <summary>
/// The setter checks for values a caller sets on the model (D-408: D-02b and D-03).
/// <list type="bullet">
/// <item><see cref="Text"/>: any string that is written into the document's XML. A character XML 1.0 can't hold is
/// refused where it is set, not at <c>SaveTo</c>. A value read from a file can never hold one (the XML reader refuses
/// it first), so this check needs no exception for loaders.</item>
/// <item><see cref="WordColor"/>, <see cref="RgbColor"/> and <see cref="HighlightName"/>: a value a caller sets must be a
/// colour Word can read. A value <b>read from a file</b> is kept exactly as the file had it (data integrity), so the
/// internal reading and writing code runs inside <see cref="FromFile"/>, where these three checks are off.</item>
/// </list>
/// </summary>
internal static class ValueChecks
{
    [ThreadStatic] private static int s_fromFile;

    /// <summary>
    /// Marks the current thread as building model objects from a file's own values (or re-wrapping values already in
    /// the model) until the returned scope is disposed. Nested scopes are fine.
    /// </summary>
    internal static FileScope FromFile()
    {
        s_fromFile++;
        return default;
    }

    internal readonly struct FileScope : IDisposable
    {
        public void Dispose() => s_fromFile--;
    }

    /// <summary>A string written into the XML: see <see cref="XmlChars.Check"/>. Names, ids and properties allow no U+000B.</summary>
    internal static string? Text(string? value, string name) => XmlChars.Check(value, name, allowVerticalTab: false);

    /// <summary>As <see cref="Text"/>, for a value that may not be null.</summary>
    internal static string TextRequired(string? value, string name)
        => XmlChars.Check(value ?? throw new ArgumentNullException(name), name, allowVerticalTab: false)!;

    /// <summary>
    /// A WordprocessingML colour (ST_HexColor): six hex digits, with or without a leading '#', or "auto". Null is allowed
    /// (inherit). Anything else is refused with <see cref="ArgumentException"/>, unless it comes from a file.
    /// </summary>
    internal static string? WordColor(string? value, string name)
    {
        if (value is null || s_fromFile > 0) return value;
        if (value.Equals("auto", StringComparison.OrdinalIgnoreCase) || IsHex6(value)) return value;
        throw new ArgumentException(
            $"{name} must be six hex digits (RRGGBB, with or without '#') or \"auto\"; \"{Shorten(value)}\" is not a colour Word can read.", name);
    }

    /// <summary>A DrawingML or VML colour: six hex digits, with or without '#'. "auto" has no meaning there.</summary>
    internal static string? RgbColor(string? value, string name)
    {
        if (value is null || s_fromFile > 0) return value;
        if (IsHex6(value)) return value;
        throw new ArgumentException(
            $"{name} must be six hex digits (RRGGBB, with or without '#'); \"{Shorten(value)}\" is not a colour Word can read here.", name);
    }

    /// <summary>The highlight names Word accepts (ST_HighlightColor), in the spelling it writes.</summary>
    internal static readonly string[] HighlightNames =
    {
        "black", "blue", "cyan", "green", "magenta", "red", "yellow", "white", "darkBlue", "darkCyan", "darkGreen",
        "darkMagenta", "darkRed", "darkYellow", "darkGray", "lightGray", "none",
    };

    /// <summary>A highlight name from <see cref="HighlightNames"/> (exact spelling), or null.</summary>
    internal static string? HighlightName(string? value, string name)
    {
        if (value is null || s_fromFile > 0) return value;
        if (Array.IndexOf(HighlightNames, value) >= 0) return value;
        throw new ArgumentException(
            $"{name} must be one of Word's highlight names ({string.Join(", ", HighlightNames)}); \"{Shorten(value)}\" is not. For any other colour use ShadingHex.", name);
    }

    private static bool IsHex6(string v)
    {
        int start = v.Length > 0 && v[0] == '#' ? 1 : 0;
        if (v.Length - start != 6) return false;
        for (int i = start; i < v.Length; i++)
            if (!char.IsAsciiHexDigit(v[i])) return false;
        return true;
    }

    private static string Shorten(string v)
    {
        var s = v.Length > 40 ? v[..40] + "…" : v;
        var b = new System.Text.StringBuilder(s.Length);
        foreach (var c in s) b.Append(char.IsControl(c) || char.IsSurrogate(c) ? '?' : c);
        return b.ToString();
    }

    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>
    /// D-13 (2.5.0): theme bytes a caller sets must be well-formed XML with root <c>a:theme</c> in the DrawingML namespace.
    /// DTDs are refused and nothing external is resolved. Throws <see cref="ArgumentException"/> naming what is wrong.
    /// </summary>
    internal static void ThemePart(byte[] value, string name)
    {
        try
        {
            using var r = System.Xml.XmlReader.Create(new System.IO.MemoryStream(value, writable: false), new System.Xml.XmlReaderSettings
            {
                DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
            });
            if (r.MoveToContent() != System.Xml.XmlNodeType.Element)
                throw new ArgumentException("The theme has no root element.", name);
            if (r.LocalName != "theme" || r.NamespaceURI != DrawingMl)
                throw new ArgumentException(
                    $"The theme's root is <{Shorten(r.Name)}> in \"{Shorten(r.NamespaceURI)}\"; a theme part's root is <a:theme> in \"{DrawingMl}\".", name);
            while (r.Read()) { } // well-formed to the end
        }
        catch (System.Xml.XmlException ex)
        {
            throw new ArgumentException("The theme is not well-formed XML: " + ex.Message, name, ex);
        }
    }
}
