using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>Builds a Chuvadi.Docs <see cref="Document"/> from an opened .doc, through Chuvadi.Docs' public API.</summary>
internal sealed partial class DocBuilder
{
    private readonly DocFile _f;
    private readonly LegacyDocReaderOptions _o;
    private readonly CancellationToken _ct;
    private readonly Document _doc;
    private readonly StoryReader _reader;
    public readonly List<string> Warnings = new();
    private readonly List<string> _authors;

    public DocBuilder(DocFile f, LegacyDocReaderOptions o, CancellationToken ct)
    {
        _f = f;
        _o = o;
        _ct = ct;
        _doc = new Document(DocumentPreset.Minimal);
        _reader = new StoryReader(f, o, Warnings, ct);
        _authors = Sttb.Read(f.Table, f.Fib.Get(FcLcb.SttbfRMark), "SttbfRMark").Select(e => e.Text).ToList();
    }

    /// <summary>
    /// Title, author, dates and the rest, from the two property-set streams. In a file encrypted with RC4 CryptoAPI
    /// that also encrypts its properties, these streams hold only placeholders, and so do the properties read here.
    /// </summary>
    private void ReadProperties()
    {
        if (_f.Cfb is not { } cfb) return;
        byte[]? Get(string name)
        {
            if (cfb.Find(name) is not { IsStream: true } e) return null;
            if (e.Size > 4 << 20) { Warnings.Add($"The document's {name.TrimStart('\u0005')} stream is larger than 4 MB; its properties were left out."); return null; }
            return cfb.ReadAll(e, 4 << 20, _ct);
        }
        PropertySets.ReadSummary(Get("\u0005SummaryInformation"), _doc.Properties, Warnings);
        PropertySets.ReadDocSummary(Get("\u0005DocumentSummaryInformation"), _doc.Properties, Warnings);
    }

    public Document Build()
    {
        CreateStyles();
        ReadLists();
        ReadBookmarks();
        ReadNotesAndComments();
        ReadSections();
        var fib = _f.Fib;
        var main = _reader.Read(0, fib.CcpText, _sectionEnds);
        _ct.ThrowIfCancellationRequested();
        StartMarkers();
        _emittingBody = true;
        EmitStory(main, new BodySink(_doc), body: true);
        if (_lastParagraph is not null) FlushMarkers(_lastParagraph, int.MaxValue);
        CloseOpenFields();
        _emittingBody = false;
        FinishSections();
        ReadDop();
        ReadProperties();
        if (_picturesSkipped > 0) Warnings.Add($"{_picturesSkipped} picture(s) or shape(s) could not be shown (an old-style or Macintosh picture, a drawing shape without a picture or text, or a damaged one) and were left out.");
        return _doc;
    }

    // ---- Styles -----------------------------------------------------------------------------------

    private readonly Dictionary<int, string> _styleIds = new();

    private void CreateStyles()
    {
        var styles = _f.Styles;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // The defaults: Word's ftcAsci etc. in the STSHI and a 10 pt size (Word 97's own default) unless Normal says more.
        _doc.Defaults.RunFormat = new TextFormat
        {
            AsciiFont = styles.Font(styles.FtcAsciDefault) ?? "Times New Roman",
            HighAnsiFont = styles.Font(styles.FtcOtherDefault) ?? "Times New Roman",
            EastAsiaFont = styles.Font(styles.FtcFEDefault),
            SizePt = 10,
        };
        foreach (var s in styles.Styles)
        {
            if (s is null || s.Stk is not (1 or 2)) continue;
            if (s.Sti is 65 or 105 or 107) continue; // Default Paragraph Font, Normal Table, No List: Docs' own defaults
            // A built-in style keeps Docs' id for it; a user style gets an id from its name (CustomId records it as used).
            // A second style with the same built-in sti, or a name that is already taken, gets a numbered id.
            var id = BuiltInId(s) is { } builtIn && used.Add(builtIn) ? builtIn : CustomId(s.Name, used);
            _styleIds[s.Istd] = id;
        }
        foreach (var s in styles.Styles)
        {
            if (s is null || !_styleIds.TryGetValue(s.Istd, out var id)) continue;
            var def = new StyleDefinition(id, s.Stk == 1 ? StyleType.Paragraph : StyleType.Character)
            {
                Name = BuiltInName(s) ?? (s.Name.Length > 0 ? Clean(s.Name) : id),
                BasedOn = s.IstdBase != StyleSheet.IstdNil && _styleIds.TryGetValue(s.IstdBase, out var b) && b != id ? b : null,
                IsCustom = BuiltInName(s) is null,
            };
            if (s.Stk == 1 && s.IstdNext != StyleSheet.IstdNil && _styleIds.TryGetValue(s.IstdNext, out var next)) def.Next = next;
            var chp = new Chp();
            chp.Apply(Sprms.Parse(s.Chpx));
            def.RunFormat = ToFormat(chp, null);
            if (s.Stk == 1)
            {
                var pap = new Pap();
                pap.Apply(Sprms.Parse(s.Papx));
                ApplyPap(pap, def.ParagraphFormat);
                _stylePaps[s.Istd] = pap;
            }
            _doc.Styles.AddOrReplace(def);
        }
    }

    private readonly Dictionary<int, Pap> _stylePaps = new();

    /// <summary>A built-in style's Docs id, from Word's English name for its sti (a Docs built-in where one exists).</summary>
    private static string? BuiltInId(Std s) => Internal.Sti.Name(s.Sti) is { } n ? Internal.Sti.Id(n) : null;

    /// <summary>The English built-in name for a style, or null for a user style.</summary>
    private static string? BuiltInName(Std s) => Internal.Sti.Name(s.Sti);

    private string CustomId(string name, HashSet<string> used)
    {
        var sb = new StringBuilder();
        foreach (var c in name) if (char.IsLetterOrDigit(c)) sb.Append(c);
        var id = sb.Length > 0 ? sb.ToString() : "LegacyStyle";
        if (id.Length > 200) id = id[..200];
        var unique = id;
        for (int n = 2; used.Contains(unique); n++)
            unique = id + n.ToString(CultureInfo.InvariantCulture);
        used.Add(unique);
        return unique;
    }

    /// <summary>A style name with any character a document cannot hold left out.</summary>
    private static string Clean(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c < ' ' || c is '\uFFFE' or '\uFFFF') continue;
            if (char.IsHighSurrogate(c) && (i + 1 >= s.Length || !char.IsLowSurrogate(s[i + 1]))) continue;
            if (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(s[i - 1]))) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private string? StyleId(int istd) => _styleIds.TryGetValue(istd, out var id) ? id : null;

    // ---- Document properties (DOP) ----------------------------------------------------------------

    private void ReadDop()
    {
        var (fc, lcb) = _f.Fib.Get(FcLcb.Dop);
        if (lcb < 2 || fc + lcb > _f.Table.Length) return;
        if ((_f.Table[fc] & 1) != 0) _doc.DifferentOddAndEvenPages = true; // fFacingPages
        if (lcb >= 12)
        {
            int dxaTab = _f.Table[fc + 10] | (_f.Table[fc + 11] << 8);
            if (dxaTab > 0 && dxaTab <= 31680) _doc.DefaultTabStopPt = dxaTab / 20.0;
        }
    }
}
