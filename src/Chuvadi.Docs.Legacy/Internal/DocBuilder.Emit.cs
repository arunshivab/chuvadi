using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    /// <summary>An open field: its instruction (text and nested fields) until the separator, then its result.</summary>
    private sealed class FieldState
    {
        public readonly StringBuilder Instr = new();
        public readonly List<object> Parts = new();
        public readonly StringBuilder Result = new();
        public bool InResult;
        public Field? Field;    // made at the separator (or the end) when its markers are written
        public bool Emitted;    // its Begin marker is in the document
        public TextFormat? Format;

        public void AddText(string s) { Instr.Append(s); }
        public void FlushText() { if (Instr.Length > 0) { Parts.Add(Instr.ToString()); Instr.Clear(); } }
    }

    private List<FieldState> _fields = new();
    private Paragraph? _lastParagraph;
    private bool _emittingBody;
    private readonly Dictionary<string, Bookmark> _openBookmarks = new(StringComparer.Ordinal);
    private IEnumerator<KeyValuePair<int, List<(bool Start, string? Bookmark, SubRef? Comment)>>>? _markerCursor;
    private KeyValuePair<int, List<(bool Start, string? Bookmark, SubRef? Comment)>>? _nextMarker;

    /// <summary>True while text belongs to a field instruction (here or in an enclosing field), not to the document.</summary>
    private bool Collecting => _fields.Exists(f => !f.InResult);

    private void EmitParagraph(IrPara ir, ISink sink)
    {
        var pap = ir.Pap;
        var p = new Paragraph();
        if (StyleId(pap.Istd) is { } sid) p.StyleId = sid;
        else if (_noteKind is { } nk) p.StyleId = nk == NoteKind.Footnote ? "FootnoteText" : "EndnoteText";
        ApplyPap(pap, p.Format);
        if (pap.Ilfo is int ilfo && ilfo > 0 && ListFor(ilfo) is { } list) p.SetList(list, Math.Clamp(pap.Ilvl ?? 0, 0, 8));
        // sprmPIlfo 0 on the paragraph itself: "not numbered", switching off the numbering its style would give it
        // (Word shows no number; it is written as w:numId="0"). Found in real Word files: titles and "Contents" in a
        // numbered heading style took numbers Word does not show, and every later number was off by as many.
        else if (pap.Ilfo == 0) p.NumberingSuppressed = true;
        p.Format.MarkFormat = ToFormat(ir.MarkChp, StyleToggles(pap.Istd, ir.MarkChp.Istd ?? 0));
        foreach (var run in ir.Runs) EmitRun(p, run, pap);
        if (_emittingBody) FlushMarkers(p, ir.CpEnd - 1);
        if (_o.ReadRevisions)
        {
            if (ir.MarkChp.RMarkIns == true) p.MarkRevision = new RevisionMark(RevisionType.Insert, Author(ir.MarkChp.IbstRMark), Word.Date(ir.MarkChp.DttmRMark ?? 0));
            else if (ir.MarkChp.RMarkDel == true) p.MarkRevision = new RevisionMark(RevisionType.Delete, Author(ir.MarkChp.IbstRMarkDel), Word.Date(ir.MarkChp.DttmRMarkDel ?? 0));
        }
        sink.Add(p);
        _lastParagraph = p;
    }

    private string Author(int? ibst) => ibst is int i && i >= 0 && i < _authors.Count && Clean(_authors[i]) is { Length: > 0 } a ? a : "Unknown";

    private void EmitRun(Paragraph p, IrRun run, Pap pap)
    {
        var chp = run.Chp;
        switch (run.Kind)
        {
            case IrKind.Text:
                EmitText(p, run.Text, run.Cp, chp, pap);
                return;
            case IrKind.Tab:
                EmitText(p, "\t", run.Cp, chp, pap);
                return;
            case IrKind.LineBreak:
                EmitText(p, "\n", run.Cp, chp, pap);
                return;
            case IrKind.FieldBegin:
                if (_emittingBody) FlushMarkers(p, run.Cp);
                _fields.Add(new FieldState { Format = Fmt(chp, pap) });
                return;
            case IrKind.FieldSeparator:
                if (_fields.Count == 0) return;
                {
                    var f = _fields[^1];
                    if (f.InResult) return;
                    f.FlushText();
                    f.InResult = true;
                    if (!Collecting) { f.Field = MakeField(f); p.FieldMarker(f.Field, FieldMarkType.Begin, f.Format); p.FieldMarker(f.Field, FieldMarkType.Separate, f.Format); f.Emitted = true; }
                }
                return;
            case IrKind.FieldEnd:
                if (_fields.Count == 0) return;
                {
                    var f = _fields[^1];
                    _fields.RemoveAt(_fields.Count - 1);
                    f.FlushText();
                    if (Collecting)
                    {
                        // A field inside another's instruction (IF { MERGEFIELD x } …): a nested part of that instruction.
                        var nested = MakeField(f);
                        nested.CachedResult = Clean(f.Result.ToString());
                        var parent = _fields[^1];
                        if (parent.InResult) parent.Result.Append(f.Result); // inside a nested result: its text only
                        else { parent.FlushText(); parent.Parts.Add(nested); }
                        return;
                    }
                    if (!f.Emitted) { f.Field = MakeField(f); p.FieldMarker(f.Field, FieldMarkType.Begin, f.Format); }
                    p.FieldMarker(f.Field!, FieldMarkType.End, f.Format);
                }
                return;
        }
        if (Collecting) return; // objects inside an instruction (rare) are not part of the field's text
        if (_emittingBody) FlushMarkers(p, run.Cp);
        var fmt = Fmt(chp, pap);
        switch (run.Kind)
        {
            case IrKind.PageBreak: p.Break(BreakType.Page, fmt); break;
            case IrKind.ColumnBreak: p.Break(BreakType.Column, fmt); break;
            case IrKind.Symbol:
                if (chp.Symbol is { } sym && sym.Xchar >= ' ' && !char.IsSurrogate(sym.Xchar) && sym.Xchar is not ('\uFFFE' or '\uFFFF'))
                    p.Symbol(_f.Styles.Font(sym.Ftc) ?? "Symbol", sym.Xchar, fmt);
                break;
            case IrKind.NoteReference:
                if (_noteKind is { } kind && _inSubStory) { p.NoteMark(kind); break; }
                if (_noteRefs.TryGetValue(run.Cp, out var nr)) p.NoteReference(nr.Note ?? MakeNoteIsolated(nr), fmt);
                break;
            case IrKind.AnnotationReference:
                if (_commentRefs.TryGetValue(run.Cp, out var cr))
                {
                    var c = cr.Comment ?? MakeCommentIsolated(cr);
                    if (!cr.HasRange) { p.CommentStart(c); p.CommentEnd(c); }
                    p.CommentReference(c);
                }
                break;
            case IrKind.Picture:
                if (_o.ReadPictures && chp.PicLocation is int fcPic && InlinePicture(fcPic) is { } img) p.Image(img);
                break;
            case IrKind.Shape:
                if (_o.ReadPictures) FloatingShape(p, run.Cp);
                break;
        }
    }

    private TextFormat Fmt(Chp chp, Pap pap) => ToFormat(chp, StyleToggles(pap.Istd, chp.Istd ?? 0));

    private Field MakeField(FieldState f)
    {
        var field = new Field(" ");
        var parts = new List<object>();
        foreach (var part in f.Parts)
        {
            if (part is string s) { var c = Clean(s).Replace("\u000B", " "); if (c.Length > 0) parts.Add(c); }
            else parts.Add(part);
        }
        if (parts.Count == 1 && parts[0] is string only) field.Instruction = only;
        else if (parts.Count > 0) field.SetInstructionParts(parts);
        return field;
    }

    private void EmitText(Paragraph p, string text, int cp, Chp chp, Pap pap)
    {
        if (_fields.Count > 0)
        {
            var top = _fields[^1];
            if (!top.InResult) { top.AddText(text); return; }
            if (Collecting) { top.Result.Append(text); return; }
        }
        // Split at markers inside the text (bookmarks, comment ranges) and at a custom note mark.
        int pos = 0;
        while (pos < text.Length)
        {
            int at = cp + pos;
            if (_emittingBody) FlushMarkers(p, at);
            int next = text.Length;
            if (_emittingBody && _nextMarker is { } m && m.Key > at && m.Key < cp + text.Length) next = m.Key - cp;
            if (_noteRefs.TryGetValue(at, out var custom) && custom.Custom && custom.Note is null && !_inSubStory)
            {
                p.NoteReference(MakeNoteIsolated(custom), text.Substring(pos, 1), Fmt(chp, pap));
                pos++;
                continue;
            }
            for (int k = pos + 1; k < next; k++)
                if (_noteRefs.TryGetValue(cp + k, out var cn) && cn.Custom && cn.Note is null && !_inSubStory) { next = k; break; }
            Text(p, text.Substring(pos, next - pos), chp, pap);
            pos = next;
        }
    }

    private void Text(Paragraph p, string text, Chp chp, Pap pap)
    {
        if (text.Length == 0) return;
        var fmt = Fmt(chp, pap);
        string? cs = chp.Istd is int ci ? StyleId(ci) : null;
        // Revisions are added as built (Paragraph.Add, D-434 Q-L1): the character style is kept, a revision the file
        // doesn't date stays undated (Word shows no date), and a deletion of an insertion keeps both marks.
        if (chp.RMarkDel == true)
        {
            if (!_o.ReadRevisions) return; // the document with every change accepted: deleted text is gone
            p.Add(new Run(text, fmt)
            {
                CharacterStyleId = cs,
                Revision = new RevisionMark(RevisionType.Delete, Author(chp.IbstRMarkDel), Word.Date(chp.DttmRMarkDel ?? 0)),
                InsertedRevision = chp.RMarkIns == true
                    ? new RevisionMark(RevisionType.Insert, Author(chp.IbstRMark), Word.Date(chp.DttmRMark ?? 0))
                    : null,
            });
            return;
        }
        if (chp.RMarkIns == true && _o.ReadRevisions)
        {
            p.Add(new Run(text, fmt)
            {
                CharacterStyleId = cs,
                Revision = new RevisionMark(RevisionType.Insert, Author(chp.IbstRMark), Word.Date(chp.DttmRMark ?? 0)),
            });
            return;
        }
        if (cs is not null) p.StyledText(text, cs, fmt);
        else p.Text(text, fmt);
    }

    // ---- Markers ------------------------------------------------------------------------------------

    private void StartMarkers()
    {
        _markerCursor = _markers.GetEnumerator();
        _nextMarker = _markerCursor.MoveNext() ? _markerCursor.Current : null;
    }

    /// <summary>Writes every marker at or before <paramref name="cp"/> into <paramref name="p"/>.</summary>
    private void FlushMarkers(Paragraph p, int cp)
    {
        while (_nextMarker is { } m && m.Key <= cp)
        {
            foreach (var (start, bookmark, comment) in m.Value)
            {
                if (bookmark is not null)
                {
                    if (start)
                    {
                        if (_openBookmarks.ContainsKey(bookmark)) continue;
                        Bookmark b;
                        try { b = new Bookmark(bookmark); }
                        catch (ArgumentException) { Warnings.Add("A bookmark Word allows but a .docx cannot hold was left out: " + bookmark); continue; }
                        _openBookmarks[bookmark] = b;
                        p.BookmarkStart(b);
                    }
                    else if (_openBookmarks.Remove(bookmark, out var b)) p.BookmarkEnd(b);
                }
                else if (comment is not null)
                {
                    if (start)
                    {
                        var c = comment.Comment ?? MakeCommentIsolated(comment);
                        comment.RangeStarted = true;
                        p.CommentStart(c);
                    }
                    else if (comment.Comment is { } c && comment.RangeStarted) p.CommentEnd(c);
                }
            }
            _nextMarker = _markerCursor!.MoveNext() ? _markerCursor.Current : null;
        }
    }

    // ---- Sub-stories inside a paragraph: their own field and table state ---------------------------

    private Note MakeNoteIsolated(SubRef r)
    {
        var (fields, last, body) = (_fields, _lastParagraph, _emittingBody);
        _fields = new List<FieldState>();
        _emittingBody = false;
        try { var n = MakeNote(r); CloseOpenFields(); return n; }
        finally { (_fields, _lastParagraph, _emittingBody) = (fields, last, body); }
    }

    private Comment MakeCommentIsolated(SubRef r)
    {
        var (fields, last, body) = (_fields, _lastParagraph, _emittingBody);
        _fields = new List<FieldState>();
        _emittingBody = false;
        try { var c = MakeComment(r); CloseOpenFields(); return c; }
        finally { (_fields, _lastParagraph, _emittingBody) = (fields, last, body); }
    }

    /// <summary>At a story's end: fields left open are closed in its last paragraph, so the document stays well formed.</summary>
    private void CloseOpenFields()
    {
        if (_lastParagraph is null) { _fields.Clear(); return; }
        for (int i = _fields.Count - 1; i >= 0; i--)
        {
            var f = _fields[i];
            if (f.Emitted && f.Field is not null) _lastParagraph.FieldMarker(f.Field, FieldMarkType.End, f.Format);
        }
        _fields.Clear();
    }
}
