using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal sealed partial class DocBuilder
{
    /// <summary>A note or comment referenced from a story CP: where its own text is, and its Docs object once made.</summary>
    private sealed class SubRef
    {
        public int TextStart, TextEnd;
        public bool Custom;
        public Note? Note;
        public NoteKind Kind;
        public Comment? Comment;
        public string Author = "", Initials = "";
        public int Tag = -1;
        public bool HasRange, RangeStarted;
    }

    private readonly Dictionary<int, SubRef> _noteRefs = new();
    private readonly Dictionary<int, SubRef> _commentRefs = new();
    private bool _inSubStory;

    private void ReadNotesAndComments()
    {
        var fib = _f.Fib;
        ReadNotes(FcLcb.PlcffndRef, FcLcb.PlcffndTxt, fib.CcpText, fib.CcpFtn, NoteKind.Footnote);
        int ednBase = fib.CcpText + fib.CcpFtn + fib.CcpHdd + fib.CcpMcr + fib.CcpAtn;
        ReadNotes(FcLcb.PlcfendRef, FcLcb.PlcfendTxt, ednBase, fib.CcpEdn, NoteKind.Endnote);

        var refs = Plc.Read(_f.Table, fib.Get(FcLcb.PlcfandRef), 30, "PlcfandRef");
        var txt = Plc.Read(_f.Table, fib.Get(FcLcb.PlcfandTxt), 0, "PlcfandTxt");
        if (refs is null || txt is null) return;
        var owners = ReadXsts(fib.Get(FcLcb.GrpXstAtnOwners));
        int atnBase = fib.CcpText + fib.CcpFtn + fib.CcpHdd + fib.CcpMcr;
        for (int i = 0; i < refs.Count && i + 1 < txt.Cps.Length; i++)
        {
            var e = refs.Element(i);
            int cch = Math.Min(9, (int)Le.U16(e, 0, "ATRD"));
            var initials = new StringBuilder();
            for (int k = 0; k < cch; k++) initials.Append((char)(e[2 + k * 2] | (e[3 + k * 2] << 8)));
            int ibst = Le.I16(e, 20, "ATRD");
            var r = new SubRef
            {
                TextStart = atnBase + txt.Cps[i],
                TextEnd = Math.Min(atnBase + txt.Cps[i + 1], atnBase + fib.CcpAtn),
                Initials = Clean(initials.ToString()),
                Author = ibst >= 0 && ibst < owners.Count ? Clean(owners[ibst]) : "",
                Tag = Le.I32(e, 26, "ATRD"),
            };
            _commentRefs.TryAdd(refs.Cps[i], r);
        }
        ReadCommentRanges();
    }

    private void ReadNotes(int refIndex, int txtIndex, int storyBase, int storyLength, NoteKind kind)
    {
        var refs = Plc.Read(_f.Table, _f.Fib.Get(refIndex), 2, kind == NoteKind.Footnote ? "PlcffndRef" : "PlcfendRef");
        var txt = Plc.Read(_f.Table, _f.Fib.Get(txtIndex), 0, kind == NoteKind.Footnote ? "PlcffndTxt" : "PlcfendTxt");
        if (refs is null || txt is null) return;
        for (int i = 0; i < refs.Count && i + 1 < txt.Cps.Length; i++)
        {
            var r = new SubRef
            {
                Kind = kind,
                TextStart = storyBase + txt.Cps[i],
                TextEnd = Math.Min(storyBase + txt.Cps[i + 1], storyBase + storyLength),
                Custom = Le.I16(refs.Element(i), 0, "FRD") == 0,
            };
            _noteRefs.TryAdd(refs.Cps[i], r);
        }
    }

    private List<string> ReadXsts((uint Fc, uint Lcb) at)
    {
        var list = new List<string>();
        if (at.Lcb == 0) return list;
        var b = Le.Slice(_f.Table, at.Fc, at.Lcb, "GrpXstAtnOwners");
        int pos = 0;
        while (pos + 2 <= b.Length)
        {
            int cch = b[pos] | (b[pos + 1] << 8);
            pos += 2;
            if (pos + cch * 2 > b.Length) break;
            var sb = new StringBuilder(cch);
            for (int k = 0; k < cch; k++) sb.Append((char)(b[pos + 2 * k] | (b[pos + 2 * k + 1] << 8)));
            list.Add(sb.ToString());
            pos += cch * 2;
        }
        return list;
    }

    /// <summary>A note's Docs object and its text, made at its reference.</summary>
    private Note MakeNote(SubRef r)
    {
        var note = r.Kind == NoteKind.Footnote ? _doc.Footnotes.AddEmpty() : _doc.Endnotes.AddEmpty();
        r.Note = note;
        var paras = _reader.Read(r.TextStart, r.TextEnd);
        if (paras.Count > 1 && paras[^1].Runs.Count == 0) paras.RemoveAt(paras.Count - 1);
        bool saved = _inSubStory;
        _inSubStory = true;
        var savedKind = _noteKind;
        _noteKind = r.Kind;
        EmitStory(paras, new NoteSink(note), body: false);
        _noteKind = savedKind;
        _inSubStory = saved;
        if (note.Paragraphs.Count == 0) note.Paragraphs.Add(new Paragraph { StyleId = r.Kind == NoteKind.Footnote ? "FootnoteText" : "EndnoteText" });
        return note;
    }

    private NoteKind? _noteKind;

    private Comment MakeComment(SubRef r)
    {
        var author = r.Author.Length > 0 ? r.Author : r.Initials.Length > 0 ? r.Initials : "Unknown";
        if (r.Author.Length == 0) Warnings.Add("A comment has no author in the file; it is shown as \"" + author + "\".");
        var c = _doc.Comments.Add(author, "", r.Initials.Length > 0 ? r.Initials : null, DateTime.MinValue);
        c.Date = null; // .doc keeps no comment date before Word 2002's extra table; none is invented
        c.Paragraphs.Clear();
        var paras = _reader.Read(r.TextStart, r.TextEnd);
        if (paras.Count > 1 && paras[^1].Runs.Count == 0) paras.RemoveAt(paras.Count - 1);
        bool saved = _inSubStory;
        _inSubStory = true;
        EmitStory(paras, new CommentSink(c), body: false);
        _inSubStory = saved;
        if (c.Paragraphs.Count == 0) c.Paragraphs.Add(new Paragraph { StyleId = "CommentText" });
        r.Comment = c;
        return c;
    }

    // ---- Bookmarks and comment ranges ---------------------------------------------------------------

    /// <summary>Markers at CPs of the main story: bookmark starts and ends, comment range starts and ends.</summary>
    private readonly SortedDictionary<int, List<(bool Start, string? Bookmark, SubRef? Comment)>> _markers = new();

    private void AddMarker(int cp, bool start, string? bookmark, SubRef? comment)
    {
        if (!_markers.TryGetValue(cp, out var l)) _markers[cp] = l = new();
        if (start) l.Add((true, bookmark, comment)); else l.Insert(0, (false, bookmark, comment));
    }

    private void ReadBookmarks()
    {
        var names = Sttb.Read(_f.Table, _f.Fib.Get(FcLcb.SttbfBkmk), "SttbfBkmk");
        var bkf = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfBkf), 4, "PlcfBkf");
        var bkl = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfBkl), 0, "PlcfBkl");
        if (bkf is null || bkl is null) return;
        for (int i = 0; i < bkf.Count && i < names.Count; i++)
        {
            int ibkl = Le.U16(bkf.Element(i), 0, "FBKF");
            if (ibkl >= bkl.Cps.Length) continue;
            int start = bkf.Cps[i], end = bkl.Cps[ibkl];
            if (end < start || start > _f.Fib.CcpText) continue;
            var name = Clean(names[i].Text);
            if (name.Length == 0) continue;
            AddMarker(start, true, name, null);
            AddMarker(Math.Min(end, _f.Fib.CcpText), false, name, null);
        }
    }

    private void ReadCommentRanges()
    {
        var tags = Sttb.Read(_f.Table, _f.Fib.Get(FcLcb.SttbfAtnBkmk), "SttbfAtnBkmk");
        var bkf = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfAtnBkf), 4, "PlcfAtnBkf");
        var bkl = Plc.Read(_f.Table, _f.Fib.Get(FcLcb.PlcfAtnBkl), 0, "PlcfAtnBkl");
        if (bkf is null || bkl is null) return;
        var byTag = new Dictionary<int, SubRef>();
        foreach (var r in _commentRefs.Values) if (r.Tag >= 0) byTag.TryAdd(r.Tag, r);
        for (int i = 0; i < bkf.Count && i < tags.Count; i++)
        {
            var extra = tags[i].Extra;
            if (extra.Length < 6) continue;
            int tag = extra[2] | (extra[3] << 8) | (extra[4] << 16) | (extra[5] << 24);
            if (!byTag.TryGetValue(tag, out var r)) continue;
            int ibkl = Le.U16(bkf.Element(i), 0, "FBKF");
            if (ibkl >= bkl.Cps.Length) continue;
            int start = bkf.Cps[i], end = bkl.Cps[ibkl];
            if (end < start || start > _f.Fib.CcpText) continue;
            AddMarker(start, true, null, r);
            AddMarker(Math.Min(end, _f.Fib.CcpText), false, null, r);
            r.HasRange = true;
        }
    }
}
