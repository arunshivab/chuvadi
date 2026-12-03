using System;
using System.Collections.Generic;
using System.Text;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>
/// Word's built-in style identifiers (sti, MS-DOC 2.9.271) and their English names, which Word writes in .docx whatever the
/// language of the file's own names (a Dutch "Platte tekst" is "Body Text"). Unknown stis keep the file's name.
/// </summary>
internal static class Sti
{
    private static readonly string[] Names =
    {
        "Normal", "heading 1", "heading 2", "heading 3", "heading 4", "heading 5", "heading 6", "heading 7", "heading 8", "heading 9",
        "index 1", "index 2", "index 3", "index 4", "index 5", "index 6", "index 7", "index 8", "index 9",
        "toc 1", "toc 2", "toc 3", "toc 4", "toc 5", "toc 6", "toc 7", "toc 8", "toc 9",
        "Normal Indent", "footnote text", "annotation text", "header", "footer", "index heading", "caption", "table of figures",
        "envelope address", "envelope return", "footnote reference", "annotation reference", "line number", "page number",
        "endnote reference", "endnote text", "table of authorities", "macro", "toa heading", "List", "List Bullet", "List Number",
        "List 2", "List 3", "List 4", "List 5", "List Bullet 2", "List Bullet 3", "List Bullet 4", "List Bullet 5",
        "List Number 2", "List Number 3", "List Number 4", "List Number 5", "Title", "Closing", "Signature", "Default Paragraph Font",
        "Body Text", "Body Text Indent", "List Continue", "List Continue 2", "List Continue 3", "List Continue 4", "List Continue 5",
        "Message Header", "Subtitle", "Salutation", "Date", "Body Text First Indent", "Body Text First Indent 2", "Note Heading",
        "Body Text 2", "Body Text 3", "Body Text Indent 2", "Body Text Indent 3", "Block Text", "Hyperlink", "FollowedHyperlink",
        "Strong", "Emphasis", "Document Map", "Plain Text", "E-mail Signature", "HTML Top of Form", "HTML Bottom of Form",
        "Normal (Web)", "HTML Acronym", "HTML Address", "HTML Cite", "HTML Code", "HTML Definition", "HTML Keyboard",
        "HTML Preformatted", "HTML Sample", "HTML Typewriter", "HTML Variable", "Normal Table", "annotation subject", "No List",
    };

    private static readonly Dictionary<int, string> Later = new()
    {
        [153] = "Balloon Text", [154] = "Table Grid", [156] = "Placeholder Text", [157] = "No Spacing",
        [179] = "List Paragraph", [180] = "Quote", [181] = "Intense Quote", [261] = "Subtle Emphasis", [262] = "Intense Emphasis",
        [263] = "Subtle Reference", [264] = "Intense Reference", [265] = "Book Title", [266] = "Bibliography", [267] = "TOC Heading",
    };

    /// <summary>The English built-in name for <paramref name="sti"/>; null for a user style (4094) or an unknown sti.</summary>
    public static string? Name(int sti)
    {
        if (sti >= 0 && sti < Names.Length) return Names[sti];
        return Later.TryGetValue(sti, out var n) ? n : null;
    }

    /// <summary>The style id Word gives a built-in name in .docx: "heading 1" is Heading1, "annotation text" CommentText, "toc 1" TOC1.</summary>
    public static string Id(string name)
    {
        switch (name)
        {
            case "annotation text": return "CommentText";
            case "annotation reference": return "CommentReference";
            case "annotation subject": return "CommentSubject";
            case "Normal (Web)": return "NormalWeb";
            case "E-mail Signature": return "E-mailSignature";
        }
        if (name.StartsWith("toc ", StringComparison.Ordinal)) return "TOC" + name[4..];
        if (name.StartsWith("toa ", StringComparison.Ordinal)) return "TOA" + Cap(name[4..]);
        var sb = new StringBuilder(name.Length);
        bool up = true;
        foreach (var c in name)
        {
            if (char.IsLetterOrDigit(c)) { sb.Append(up ? char.ToUpperInvariant(c) : c); up = false; }
            else up = true;
        }
        return sb.ToString();
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
