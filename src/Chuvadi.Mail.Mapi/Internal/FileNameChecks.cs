using System;
using System.Collections.Generic;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>Computes <see cref="MapiFileNameWarnings"/> for an attachment. Only reads the names; never changes them.</summary>
internal static class FileNameChecks
{
    // A deliberately small table: only types whose usual extensions are not in doubt. A type not listed is never flagged.
    private static readonly Dictionary<string, string[]> KnownExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["application/pdf"] = new[] { "pdf" },
        ["image/png"] = new[] { "png" },
        ["image/jpeg"] = new[] { "jpg", "jpeg", "jpe", "jfif" },
        ["image/gif"] = new[] { "gif" },
        ["image/bmp"] = new[] { "bmp" },
        ["image/tiff"] = new[] { "tif", "tiff" },
        ["image/webp"] = new[] { "webp" },
        ["text/plain"] = new[] { "txt", "text", "log", "csv", "ini" },
        ["text/html"] = new[] { "htm", "html" },
        ["text/csv"] = new[] { "csv" },
        ["text/calendar"] = new[] { "ics", "ical", "ifb" },
        ["text/vcard"] = new[] { "vcf", "vcard" },
        ["text/x-vcard"] = new[] { "vcf", "vcard" },
        ["application/zip"] = new[] { "zip" },
        ["application/msword"] = new[] { "doc", "dot" },
        ["application/vnd.ms-excel"] = new[] { "xls", "xlt", "xla" },
        ["application/vnd.ms-powerpoint"] = new[] { "ppt", "pot", "pps" },
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = new[] { "docx" },
        ["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"] = new[] { "xlsx" },
        ["application/vnd.openxmlformats-officedocument.presentationml.presentation"] = new[] { "pptx" },
        ["application/vnd.ms-outlook"] = new[] { "msg" },
        ["message/rfc822"] = new[] { "eml" },
        ["application/ms-tnef"] = new[] { "dat", "tnef" },
        ["application/vnd.ms-tnef"] = new[] { "dat", "tnef" },
        ["audio/mpeg"] = new[] { "mp3" },
        ["video/mp4"] = new[] { "mp4", "m4v" },
    };

    // D-518 (Q2): extensions Windows runs, or hands to a script host or installer, when the file is opened. Deliberately
    // small and Windows-only; an extension not listed is never treated as executable.
    internal static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "com", "scr", "pif", "cpl", "msi", "msp", "mst", "bat", "cmd", "ps1", "psm1", "vbs", "vbe", "js", "jse",
        "wsf", "wsh", "wsc", "hta", "jar", "lnk", "url", "scf", "reg", "inf", "msc", "application", "appref-ms", "gadget",
    };

    private static readonly HashSet<string> DeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    public static MapiFileNameWarnings Check(string? longName, string? shortName, string? mimeType, string? displayName = null)
    {
        string? name = !string.IsNullOrEmpty(longName) ? longName : shortName;
        if (string.IsNullOrEmpty(name))
            return MapiFileNameWarnings.Empty;

        var w = MapiFileNameWarnings.None;
        foreach (char c in name)
        {
            if (c == '/' || c == '\\') w |= MapiFileNameWarnings.PathSeparator;
            else if (c < 0x20 || (c >= 0x7F && c <= 0x9F)) w |= MapiFileNameWarnings.ControlCharacter;
            else if (IsBidiControl(c)) w |= MapiFileNameWarnings.BidiControl;
            else if (c is ':' or '*' or '?' or '"' or '<' or '>' or '|') w |= MapiFileNameWarnings.WindowsInvalidCharacter;
        }

        if (name[0] == '/' || name[0] == '\\' || (name.Length >= 2 && name[1] == ':' && IsAsciiLetter(name[0])))
            w |= MapiFileNameWarnings.Rooted;

        foreach (string segment in name.Split('/', '\\'))
        {
            if (segment == "..") w |= MapiFileNameWarnings.DotDotSegment;
            string trimmed = segment.TrimEnd('.', ' ');
            int dot = trimmed.IndexOf('.');
            string stem = dot >= 0 ? trimmed[..dot] : trimmed;
            if (DeviceNames.Contains(stem.TrimEnd(' '))) w |= MapiFileNameWarnings.WindowsDeviceName;
        }

        char last = name[^1];
        if (last == '.' || last == ' ') w |= MapiFileNameWarnings.TrailingDotOrSpace;

        if (HasPadding(name)) w |= MapiFileNameWarnings.PaddedName;

        if (!string.IsNullOrEmpty(displayName))
        {
            string? shown = PlausibleExtension(displayName);
            if (shown is not null ? !string.Equals(shown, Extension(name), StringComparison.OrdinalIgnoreCase)
                                  : ExecutableExtensions.Contains(Extension(name))) // D-518, Q2: "invoice" over "invoice.exe"
                w |= MapiFileNameWarnings.DisplayNameDiffers;
        }

        if (!string.IsNullOrEmpty(longName) && !string.IsNullOrEmpty(shortName)
            && !string.Equals(Extension(longName), Extension(shortName), StringComparison.OrdinalIgnoreCase))
            w |= MapiFileNameWarnings.LongAndShortNameDiffer;

        if (!string.IsNullOrEmpty(mimeType))
        {
            string mime = mimeType;
            int semi = mime.IndexOf(';');
            if (semi >= 0) mime = mime[..semi];
            if (KnownExtensions.TryGetValue(mime.Trim(), out string[]? allowed)
                && Array.IndexOf(allowed, Extension(name).ToLowerInvariant()) < 0)
                w |= MapiFileNameWarnings.ExtensionDiffersFromMimeType;
        }
        return w;
    }

    /// <summary>MP-01: a run of 8 or more blanks just before the last dot of the last path segment.</summary>
    private static bool HasPadding(string name)
    {
        int sep = name.LastIndexOfAny(new[] { '/', '\\' });
        string segment = sep >= 0 ? name[(sep + 1)..] : name;
        int dot = segment.LastIndexOf('.');
        if (dot <= 0) return false;
        // A run of 8 or more blanks right before the last dot ("invoice.pdf" + 60 spaces + ".exe"), or, from D-523 (R-1),
        // anywhere before it when the text before the run already looks like a whole name ("invoice.pdf" + 60 spaces +
        // "a.exe"). A gap inside an ordinary name ("long        gap in the middle of a name.txt") is not flagged.
        int i = 0;
        while (i < dot)
        {
            if (!IsBlank(segment[i])) { i++; continue; }
            int start = i;
            while (i < dot && IsBlank(segment[i])) i++;
            if (i - start >= 8 && (i == dot || PlausibleExtension(segment[..start]) is not null))
                return true;
        }
        return false;
    }

    /// <summary>Spaces and the characters that show as nothing: Unicode spaces, zero-width and other invisible format
    /// characters, fillers, the Braille blank and the soft hyphen (D-523, R-1).</summary>
    private static bool IsBlank(char c) =>
        char.IsWhiteSpace(c) || c is '\u200B' or '\u200C' or '\u200D' or '\u200E' or '\u200F' or '\u2060' or '\u2061'
            or '\u2062' or '\u2063' or '\u2064' or '\uFEFF' or '\u115F' or '\u1160' or '\u3164' or '\uFFA0' or '\u2800'
            or '\u00AD' or '\u034F' or '\u180E' or '\u17B4' or '\u17B5';

    /// <summary>MP-02: the display name's extension when it looks like one (1 to 16 letters or digits after the last dot,
    /// so "Mr. Narayana Murthy's speech" has none); otherwise null.</summary>
    private static string? PlausibleExtension(string displayName)
    {
        string ext = Extension(displayName);
        if (ext.Length is < 1 or > 16) return null;
        foreach (char c in ext)
            if (!char.IsLetterOrDigit(c)) return null;
        return ext;
    }

    /// <summary>The text after the last '.' of the last path segment ("" if none).</summary>
    internal static string Extension(string name)
    {
        int sep = name.LastIndexOfAny(new[] { '/', '\\' });
        string segment = sep >= 0 ? name[(sep + 1)..] : name;
        int dot = segment.LastIndexOf('.');
        return dot >= 0 ? segment[(dot + 1)..] : string.Empty;
    }

    private static bool IsBidiControl(char c) =>
        c is '؜' or '‎' or '‏' || (c >= '‪' && c <= '‮') || (c >= '⁦' && c <= '⁩');

    private static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
}
