using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Internal.Odf;

internal sealed partial class OdtBuilder
{
    private sealed class ParaCtx
    {
        public ParaCtx(Paragraph p, Story story, Func<Paragraph> shell) { P = p; Story = story; Shell = shell; }
        public Paragraph P;
        public readonly Story Story;
        /// <summary>A new paragraph with this one's style, format and list (the rest after deleted paragraph breaks).</summary>
        public readonly Func<Paragraph> Shell;
        public bool SkipSpace = true; // ODF white space: a space at the paragraph start, or after a space, is dropped
        public readonly StringBuilder Pending = new();
        public Inline? PendingInline;
        public ChangeRegion? PendingIns, PendingFmt, PendingDel;
    }

    /// <summary>The formatting and link of the text being read: a character style, direct properties, a link.</summary>
    private sealed class Inline
    {
        public string? CharStyle;
        public Dictionary<string, string>? Direct;
        public string? Url, Anchor, Tooltip;
        public bool LinkStyleImplied = true;
        public TextFormat? Format;
        public readonly Dictionary<string, Inline> Children = new(StringComparer.Ordinal);

        public Inline Clone() => new()
        {
            CharStyle = CharStyle, Direct = Direct, Url = Url, Anchor = Anchor, Tooltip = Tooltip, LinkStyleImplied = LinkStyleImplied,
        };
    }

    private readonly Dictionary<string, Bookmark> _openBookmarks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Comment> _openComments = new(StringComparer.Ordinal);

    private TextFormat FormatOf(Inline i) => i.Format ??= _st.ToTextFormat(i.Direct) ?? TextFormat.None;

    // ---- Blocks -----------------------------------------------------------------------------------

    private void ReadBlocks(XElement container, Story st, ListCtx? list)
    {
        foreach (var e in container.Elements())
        {
            _ct.ThrowIfCancellationRequested();
            var n = e.Name;
            if (n.Namespace == OdfNs.Text)
            {
                switch (n.LocalName)
                {
                    case "p":
                    case "h":
                        ReadParagraph(e, st, list);
                        if (list is not null) list.LabelPending = false;
                        break;
                    case "list":
                        ReadList(e, st, list);
                        if (list is not null) list.LabelPending = false;
                        break;
                    case "numbered-paragraph":
                    case "section":
                    case "index-title":
                        Enter("text:" + n.LocalName);
                        ReadBlocks(e, st, list);
                        _nest.Exit();
                        break;
                    case "table-of-content":
                    case "alphabetical-index":
                    case "illustration-index":
                    case "table-index":
                    case "object-index":
                    case "user-index":
                    case "bibliography":
                        if (e.Element(OdfNs.Text + "index-body") is { } ib) { Enter("text:" + n.LocalName); ReadBlocks(ib, st, list); _nest.Exit(); }
                        break;
                    case "change":
                        InsertDeletion(e, st, null);
                        break;
                    case "change-start":
                        StartChange(e, null);
                        break;
                    case "change-end":
                        EndChange(e, null);
                        break;
                }
            }
            else if (n == OdfNs.Table + "table" || n == OdfNs.LoExt + "table")
            {
                if (st.IsBody && st.Deletion is null) MaybeStartSection(_st.Get("table", (string?)e.Attribute(OdfNs.Table + "style-name"), st.Scope), st);
                ReadTable(e, st);
            }
            else if (n.Namespace == OdfNs.Draw)
            {
                st.PendingFrames.Add(e); // anchored to the page: placed in the next paragraph
            }
        }
    }

    private void Enter(string what) => _nest.Enter(what);

    /// <summary>Frames that waited for a paragraph (page-anchored, between blocks) go into an empty one at the story's end.</summary>
    private void FlushPendingFrames(Story st)
    {
        if (st.PendingFrames.Count == 0) return;
        var p = new Paragraph();
        var pc = new ParaCtx(p, st, () => new Paragraph());
        TakePendingFrames(pc);
        FinishParagraph(pc);
    }

    private void TakePendingFrames(ParaCtx pc)
    {
        if (pc.Story.PendingFrames.Count == 0) return;
        var frames = pc.Story.PendingFrames.ToList();
        pc.Story.PendingFrames.Clear();
        var root = new Inline();
        foreach (var f in frames) ReadDrawing(f, pc, root, null);
    }

    // ---- Paragraphs -------------------------------------------------------------------------------

    private void ReadParagraph(XElement e, Story st, ListCtx? list)
    {
        bool heading = e.Name.LocalName == "h";
        var ps = _st.Get("paragraph", (string?)e.Attribute(OdfNs.Text + "style-name"), st.Scope);
        if (st.IsBody && st.Deletion is null) MaybeStartSection(ps, st);
        int? outline = heading ? OdfValues.Int((string?)e.Attribute(OdfNs.Text + "outline-level")) ?? 1 : null;
        // A heading without a style has its level's heading style, as LibreOffice shows it.
        if (heading && ps is null && e.Attribute(OdfNs.Text + "style-name") is null)
            ps = _st.Named("paragraph", "Heading_20_" + Math.Clamp(outline ?? 1, 1, 10).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var baseText = BaseText(ps);
        if (st.CellText is { } cellText) baseText = baseText is null ? new Dictionary<string, string>(cellText, StringComparer.Ordinal) : Overlay(cellText, baseText);

        ListInstance? listInst = null;
        int listLevel = 0;
        double? continuationIndent = null;
        if (list is not null)
        {
            if (list.LabelPending && !list.Header && list.State?.Instance is { } inst) { listInst = inst; listLevel = Math.Min(list.Level, 8); }
            else if (list.State?.Definition is { } def) continuationIndent = def.Level(Math.Min(list.Level, 8)).ParagraphFormat.IndentLeftPt;
        }
        else if (StyleList(ps, st.Scope) is { } sl) { listInst = sl; listLevel = heading ? Math.Clamp((outline ?? 1) - 1, 0, 8) : 0; }
        else if (heading && (string?)e.Attribute(OdfNs.Text + "is-list-header") != "true" && OutlineList() is { } ol && OutlineNumbered((outline ?? 1) - 1))
        {
            listInst = ol;
            listLevel = Math.Clamp((outline ?? 1) - 1, 0, 8);
        }

        Paragraph Shell()
        {
            var p = NewParagraph(ps, st, outline);
            if (baseText is not null && _st.ToTextFormat(baseText) is { } mark) p.Format.MarkFormat = mark;
            if (listInst is not null) p.SetList(listInst, listLevel);
            else if (continuationIndent is double ci && p.Format.IndentLeftPt is null) p.Format.IndentLeftPt = ci;
            return p;
        }

        var pc = new ParaCtx(Shell(), st, Shell);
        if (st.Deletion is null) TakePendingFrames(pc);
        var root = new Inline { Direct = baseText };
        var own = ps?.Automatic == true ? ps.Group(OdfStyleSheet.ParaGroup) : null;
        if (own is not null && own.TryGetValue("fo:break-before", out var bb) && bb == "column") EmitRun(pc, Run.BreakRun(BreakType.Column, FormatOf(root)));
        ReadInline(e, pc, root);
        var resolvedPara = ps is null ? null : _st.Resolve(ps).GetValueOrDefault(OdfStyleSheet.ParaGroup);
        if (resolvedPara is not null && resolvedPara.TryGetValue("fo:break-after", out var ba) && ba is "page" or "column")
            EmitRun(pc, Run.BreakRun(ba == "page" ? BreakType.Page : BreakType.Column, FormatOf(root)));
        FinishParagraph(pc);
    }

    /// <summary>A paragraph with the style of <paramref name="ps"/> (its named style) and the automatic style's own format.</summary>
    private Paragraph NewParagraph(OdfStyle? ps, Story st, int? outline)
    {
        var p = new Paragraph();
        var named = ps is null ? null : ps.Automatic ? _st.Named("paragraph", ps.Parent) : ps;
        if (named?.DocsId is { } id) p.StyleId = id;
        else if (ps is null && outline is int hl && hl is >= 1 and <= 9) p.StyleId = "Heading" + hl.ToString(System.Globalization.CultureInfo.InvariantCulture);
        else if (st.NoteKind is { } nk) p.StyleId = nk == NoteKind.Footnote ? "FootnoteText" : "EndnoteText";
        if (ps is { Automatic: true })
        {
            var resolved = _st.Resolve(ps);
            double tabBase = _tabsRelative ? MarginLeft(resolved) : 0;
            _st.ApplyParagraph(ps.Group(OdfStyleSheet.ParaGroup), p.Format, ps.TabStops, tabBase, OdfStyleSheet.IsRtl(resolved));
        }
        if (outline is int ol && ol >= 1)
        {
            int level = Math.Min(ol, 9) - 1;
            int? styleLevel = named?.OutlineLevel is int sl && sl >= 1 ? Math.Min(sl, 9) - 1 : null;
            if (styleLevel != level) p.Format.OutlineLevel = level;
        }
        return p;
    }

    /// <summary>The automatic paragraph style's own text properties: direct formatting of every run in the paragraph.</summary>
    private static Dictionary<string, string>? BaseText(OdfStyle? ps)
        => ps is { Automatic: true } ? ps.Group(OdfStyleSheet.TextGroup) is { Count: > 0 } g ? new Dictionary<string, string>(g, StringComparer.Ordinal) : null : null;

    private void FinishParagraph(ParaCtx pc)
    {
        Flush(pc);
        if (pc.Story.Deletion is { } del) pc.P.MarkRevision = del;
        else if (ActiveDel is { } d) pc.P.MarkRevision = d.Mark;
        else if (ActiveIns is { } i) pc.P.MarkRevision = i.Mark;
        pc.Story.Sink.Add(pc.P);
    }

    // ---- Inline content ---------------------------------------------------------------------------

    private void ReadInline(XElement e, ParaCtx pc, Inline inl)
    {
        foreach (var node in e.Nodes())
        {
            if (node is XText t) { AppendText(pc, inl, t.Value); continue; }
            if (node is not XElement c) continue;
            var ns = c.Name.Namespace;
            var local = c.Name.LocalName;
            if (ns == OdfNs.Text)
            {
                switch (local)
                {
                    case "span": ReadInline(c, pc, Span(inl, c, pc.Story.Scope)); break;
                    case "a": ReadInline(c, pc, Link(inl, c)); break;
                    case "s":
                        int count = Math.Clamp(OdfValues.Int((string?)c.Attribute(OdfNs.Text + "c")) ?? 1, 1, 10_000);
                        AddPending(pc, inl, new string(' ', count));
                        pc.SkipSpace = false;
                        break;
                    case "tab": EmitRun(pc, Run.TabRun(FormatOf(inl)).Rebuild(FormatOf(inl), inl.CharStyle, null, null, null)); pc.SkipSpace = false; break;
                    case "line-break": EmitRun(pc, Run.BreakRun(BreakType.Line, FormatOf(inl), inl.CharStyle)); pc.SkipSpace = false; break;
                    case "soft-page-break": break;
                    case "note": ReadNote(c, pc, inl); break;
                    case "bookmark": Bookmark(c, pc, start: true, end: true); break;
                    case "bookmark-start": Bookmark(c, pc, start: true, end: false); break;
                    case "bookmark-end": Bookmark(c, pc, start: false, end: true); break;
                    case "change": InsertDeletion(c, pc.Story, pc); break;
                    case "change-start": StartChange(c, pc); break;
                    case "change-end": EndChange(c, pc); break;
                    case "page-number": EmitRun(pc, Run.Field(" PAGE ", c.Value, FormatOf(inl), inl.CharStyle)); pc.SkipSpace = false; break;
                    case "page-count": EmitRun(pc, Run.Field(" NUMPAGES ", c.Value, FormatOf(inl), inl.CharStyle)); pc.SkipSpace = false; break;
                    case "ruby":
                        if (c.Element(OdfNs.Text + "ruby-base") is { } rb) ReadInline(rb, pc, inl);
                        break;
                    case "hidden-text":
                        ReadInline(c, pc, (string?)c.Attribute(OdfNs.Text + "is-hidden") == "true" ? Hidden(inl) : inl);
                        break;
                    case "reference-mark": case "reference-mark-start": case "reference-mark-end":
                    case "toc-mark": case "toc-mark-start": case "toc-mark-end":
                    case "alphabetical-index-mark": case "alphabetical-index-mark-start": case "alphabetical-index-mark-end":
                    case "user-index-mark": case "user-index-mark-start": case "user-index-mark-end":
                    case "tracked-changes": case "note-citation": case "note-body":
                        break;
                    default:
                        // Fields and other text elements show their content: the field's current result.
                        ReadInline(c, pc, inl);
                        break;
                }
            }
            else if (ns == OdfNs.Office)
            {
                if (local == "annotation") { ReadAnnotation(c, pc); pc.SkipSpace = false; } // an object in the text: the space after it is kept
                else if (local == "annotation-end") EndAnnotation(c, pc);
            }
            else if (ns == OdfNs.Draw || ns == OdfNs.Dc || ns == OdfNs.Svg)
            {
                if (ns == OdfNs.Draw) { ReadDrawing(c, pc, inl, null); pc.SkipSpace = false; }
            }
            else ReadInline(c, pc, inl); // other vocabularies (form fieldmarks, content controls): their text
        }
    }

    private Inline Span(Inline outer, XElement span, OdfScope scope)
    {
        var name = (string?)span.Attribute(OdfNs.Text + "style-name");
        if (name is null) return outer;
        if (outer.Children.TryGetValue(name, out var known)) return known;
        var s = _st.Get("text", name, scope);
        var inl = outer.Clone();
        if (s is not null)
        {
            if (s.Automatic)
            {
                if (_st.Named("text", s.Parent)?.DocsId is { } cs) inl.CharStyle = cs;
                if (Own(s, OdfStyleSheet.TextGroup, _st.Resolve(s)) is { Count: > 0 } own) inl.Direct = Overlay(outer.Direct, own);
            }
            else inl.CharStyle = s.DocsId;
        }
        outer.Children[name] = inl;
        return inl;
    }

    private static Dictionary<string, string> Overlay(Dictionary<string, string>? under, Dictionary<string, string> top)
    {
        var d = under is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(under, StringComparer.Ordinal);
        foreach (var (k, v) in top) d[k] = v;
        return d;
    }

    private Inline Hidden(Inline outer)
    {
        const string key = "\0hidden";
        if (outer.Children.TryGetValue(key, out var known)) return known;
        var inl = outer.Clone();
        inl.Direct = Overlay(outer.Direct, new Dictionary<string, string> { ["text:display"] = "none" });
        outer.Children[key] = inl;
        return inl;
    }

    private Inline Link(Inline outer, XElement a)
    {
        var inl = outer.Clone();
        var href = (string?)a.Attribute(OdfNs.XLink + "href") ?? "";
        inl.Url = null;
        inl.Anchor = null;
        if (href.StartsWith('#'))
        {
            var target = href[1..];
            if (target.Length > 0) inl.Anchor = Uri.UnescapeDataString(target);
        }
        else if (href.Length > 0) inl.Url = href; // kept exactly as written; never followed
        if ((string?)a.Attribute(OdfNs.Office + "title") is { Length: > 0 } title) inl.Tooltip = title;
        if (_st.Named("text", (string?)a.Attribute(OdfNs.Text + "style-name"))?.DocsId is { } cs) { inl.CharStyle = cs; inl.LinkStyleImplied = false; }
        else inl.LinkStyleImplied = true;
        if (inl.Url is null && inl.Anchor is null) inl.LinkStyleImplied = outer.LinkStyleImplied;
        return inl;
    }

    /// <summary>ODF white-space handling: tab, CR, LF become spaces; a space at the paragraph start or after a space is dropped.</summary>
    private void AppendText(ParaCtx pc, Inline inl, string text)
    {
        if (text.Length == 0) return;
        StringBuilder? sb = null;
        foreach (var ch in text)
        {
            if (ch is ' ' or '\t' or '\n' or '\r')
            {
                if (pc.SkipSpace) continue;
                (sb ??= new StringBuilder()).Append(' ');
                pc.SkipSpace = true;
            }
            else
            {
                (sb ??= new StringBuilder()).Append(ch);
                pc.SkipSpace = false;
            }
        }
        if (sb is not null) PendingAppend(pc, inl, sb);
    }

    private void AddPending(ParaCtx pc, Inline inl, string text) => PendingAppend(pc, inl, new StringBuilder(text));

    /// <summary>Adds text to the pending run; a change of formatting, link or tracked change first writes the pending run.</summary>
    private void PendingAppend(ParaCtx pc, Inline inl, StringBuilder text)
    {
        var ins = ActiveIns;
        var fmt = ActiveFmt;
        var del = ActiveDel;
        if (pc.Pending.Length > 0 && (!ReferenceEquals(pc.PendingInline, inl) || !ReferenceEquals(pc.PendingIns, ins) || !ReferenceEquals(pc.PendingFmt, fmt)
            || !ReferenceEquals(pc.PendingDel, del)))
            Flush(pc);
        pc.PendingInline = inl;
        pc.PendingIns = ins;
        pc.PendingFmt = fmt;
        pc.PendingDel = del;
        pc.Pending.Append(text);
    }

    /// <summary>Writes the pending text as one run.</summary>
    private void Flush(ParaCtx pc)
    {
        if (pc.Pending.Length == 0 || pc.PendingInline is not { } inl) { pc.Pending.Clear(); return; }
        var f = FormatOf(inl);
        var text = pc.Pending.ToString();
        pc.Pending.Clear();
        var run = new Run(text, f)
        {
            CharacterStyleId = inl.CharStyle,
            HyperlinkUrl = inl.Url,
            HyperlinkAnchor = inl.Anchor,
            HyperlinkTooltip = inl.Url is not null || inl.Anchor is not null ? inl.Tooltip : null,
            HyperlinkStyleImplied = inl.LinkStyleImplied,
        };
        pc.P.AddRun(Tracked(pc.Story, run, pc.PendingIns, pc.PendingFmt, pc.PendingDel));
    }

    private ChangeRegion? ActiveIns => _activeIns.Count > 0 ? _activeIns[^1] : null;
    private ChangeRegion? ActiveFmt => _activeFmt.Count > 0 ? _activeFmt[^1] : null;
    private ChangeRegion? ActiveDel => _activeDel.Count > 0 ? _activeDel[^1] : null;

    /// <summary>Adds a run (not text) at the current point, after the pending text, with the tracked change in force.</summary>
    private void EmitRun(ParaCtx pc, Run run)
    {
        Flush(pc);
        pc.P.AddRun(Tracked(pc.Story, run, ActiveIns, ActiveFmt, ActiveDel));
    }

    /// <summary>Adds a marker (bookmark, comment range) at the current point; markers carry no revision.</summary>
    private void AddMarker(ParaCtx pc, Run run)
    {
        Flush(pc);
        pc.P.AddRun(run);
    }

    private static Run Tracked(Story st, Run run, ChangeRegion? ins, ChangeRegion? fmt, ChangeRegion? del)
    {
        if (st.Deletion is { } deleted) return run.WithRevision(deleted, null);
        if (del is not null) return ins is null ? run.WithRevision(del.Mark, null) : run.WithInsertedDeletion(del.Mark, ins.Mark);
        RevisionMark? rev = ins?.Mark;
        // ODF does not record the formatting before a format change: the old format given is the current one, so
        // rejecting the change leaves the text as it is rather than stripping its formatting.
        RunFormatChange? fc = fmt is null ? null : new RunFormatChange(fmt.Mark, run.Format, run.CharacterStyleId);
        return rev is null && fc is null ? run : run.WithRevision(rev, fc);
    }
}
