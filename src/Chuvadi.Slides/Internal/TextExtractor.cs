using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// <see cref="Presentation.ExtractText"/>: each slide's text in shape order (paint order, the default reading order),
/// group members in order, table cells row by row (covered cells skipped), then notes and comments when asked for.
/// Paragraphs end with "\n"; a line break inside a paragraph is "\v" as stored. Text is never changed. In a table row,
/// cells are separated by "\t" and a paragraph break inside a cell is "\v" (D-505: it was a space, which changed the text).
/// </summary>
internal static class TextExtractor
{
    // omitted: when not null, receives what is left out (rev3, audit F-3); the text is the same either way.
    public static string Extract(Presentation p, TextExtractOptions o, List<TextOmission>? omitted, CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (Slide s in p.Slides)
        {
            ct.ThrowIfCancellationRequested();
            if (s.Hidden && !o.IncludeHiddenSlides)
            {
                omitted?.Add(new TextOmission(s.Index, TextOmissionKind.HiddenSlide, null, null, null));
                continue;
            }
            if (o.SlideHeadings)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("Slide ").Append(s.Number).Append('\n');
            }
            foreach (SlideShape shape in s.Shapes) Shape(shape, o, sb, s.Index, omitted);
            if (o.IncludeNotes && s.Notes is not null)
            {
                sb.Append("Notes:\n");
                Body(s.Notes, sb);
            }
            else if (s.Notes is { Text.Length: > 0 })
                omitted?.Add(new TextOmission(s.Index, TextOmissionKind.Notes, null, null, null));
            if (o.IncludeComments)
                foreach (SlideComment c in s.Comments) Comment(c, sb, 0);
            else if (s.Comments.Count > 0)
                omitted?.Add(new TextOmission(s.Index, TextOmissionKind.Comments, null, null, null));
        }
        return sb.ToString();
    }

    private static void Shape(SlideShape shape, TextExtractOptions o, StringBuilder sb, int slide, List<TextOmission>? omitted)
    {
        if (shape.Hidden && !o.IncludeHiddenShapes)
        {
            if (omitted is not null && HasContent(shape)) omitted.Add(Omission(slide, TextOmissionKind.HiddenShape, shape, null));
            return;
        }
        if (shape.Origin != ShapeOrigin.Slide && !o.IncludeMasterAndLayoutShapes)
        {
            if (omitted is not null && HasContent(shape)) omitted.Add(Omission(slide, TextOmissionKind.MasterOrLayoutShape, shape, null));
            return;
        }
        Described(shape, o, sb);
        if (omitted is not null && !o.IncludeAltText && HasDescription(shape)) omitted.Add(Omission(slide, TextOmissionKind.AltText, shape, null));
        if (omitted is not null && shape is UnsupportedShape u) omitted.Add(Omission(slide, TextOmissionKind.UnsupportedShape, shape, u.Kind.ToString()));
        switch (shape)
        {
            case AutoShape a when a.Text is not null:
                Body(a.Text, sb);
                break;
            case GroupShape g:
                foreach (SlideShape c in g.Children) Shape(c, o, sb, slide, omitted);
                break;
            case TableShape t:
                foreach (TableRow row in t.Table.Rows)
                {
                    var cells = new List<string>();
                    foreach (TableCell cell in row.Cells)
                        if (!cell.IsCovered) cells.Add(CellText(cell.Text));
                    sb.Append(string.Join('\t', cells)).Append('\n');
                }
                break;
        }
    }

    private static TextOmission Omission(int slide, TextOmissionKind kind, SlideShape shape, string? detail)
        => new(slide, kind, shape.Id, shape.Name, detail);

    private static bool HasDescription(SlideShape s)
        => !string.IsNullOrEmpty(s.Title) || !string.IsNullOrEmpty(s.AltText) || s is UnsupportedShape { Description.Length: > 0 };

    /// <summary>True when leaving the shape out loses something the text would hold: text, a table, alt text, or an
    /// unsupported shape's content.</summary>
    private static bool HasContent(SlideShape s) => HasDescription(s) || s switch
    {
        AutoShape a => a.Text is { Text.Length: > 0 },
        TableShape => true,
        UnsupportedShape => true,
        GroupShape g => g.Children.Any(HasContent),
        _ => false,
    };

    /// <summary>A cell's paragraphs joined by "\v" (the cell's text exactly, as before, without bullets).</summary>
    private static string CellText(TextBody body) => body.Text.Replace('\n', '\v');

    /// <summary>With <see cref="TextExtractOptions.IncludeAltText"/>: the shape's alt text, title and description.
    /// Written before the shape's own text, so a group's lines come before its members'.</summary>
    private static void Described(SlideShape shape, TextExtractOptions o, StringBuilder sb)
    {
        if (!o.IncludeAltText) return;
        if (!string.IsNullOrEmpty(shape.Title)) sb.Append("Title: ").Append(shape.Title).Append('\n');
        if (!string.IsNullOrEmpty(shape.AltText)) sb.Append("Alt text: ").Append(shape.AltText).Append('\n');
        if (shape is UnsupportedShape { Description: { Length: > 0 } d }) sb.Append("Description: ").Append(d).Append('\n');
    }

    private static void Body(TextBody body, StringBuilder sb)
    {
        foreach (TextParagraph para in body.Paragraphs)
        {
            if (para.Bullet.Kind is BulletKind.Character or BulletKind.AutoNumber && para.Runs.Count > 0)
                sb.Append(para.Bullet.Text).Append(' ');
            sb.Append(para.Text).Append('\n');
        }
    }

    private static void Comment(SlideComment c, StringBuilder sb, int depth)
    {
        sb.Append(new string(' ', depth * 2)).Append("Comment");
        if (c.Author is not null) sb.Append(" (").Append(c.Author).Append(')');
        sb.Append(": ").Append(c.Text).Append('\n');
        foreach (SlideComment r in c.Replies) Comment(r, sb, depth + 1);
    }
}
