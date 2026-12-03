using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// <see cref="Presentation.ExtractText"/>: each slide's text in shape order (paint order, the default reading order),
/// group members in order, table cells row by row (covered cells skipped), then notes and comments when asked for.
/// Paragraphs end with "\n"; a line break inside a paragraph is "\v" as stored. Text is never changed.
/// </summary>
internal static class TextExtractor
{
    public static string Extract(Presentation p, TextExtractOptions o, CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (Slide s in p.Slides)
        {
            ct.ThrowIfCancellationRequested();
            if (s.Hidden && !o.IncludeHiddenSlides) continue;
            if (o.SlideHeadings)
            {
                if (sb.Length > 0) sb.Append('\n');
                sb.Append("Slide ").Append(s.Number).Append('\n');
            }
            foreach (SlideShape shape in s.Shapes) Shape(shape, o, sb);
            if (o.IncludeNotes && s.Notes is not null)
            {
                sb.Append("Notes:\n");
                Body(s.Notes, sb);
            }
            if (o.IncludeComments)
                foreach (SlideComment c in s.Comments) Comment(c, sb, 0);
        }
        return sb.ToString();
    }

    private static void Shape(SlideShape shape, TextExtractOptions o, StringBuilder sb)
    {
        if (shape.Hidden && !o.IncludeHiddenShapes) return;
        if (shape.Origin != ShapeOrigin.Slide && !o.IncludeMasterAndLayoutShapes) return;
        switch (shape)
        {
            case AutoShape a when a.Text is not null:
                Body(a.Text, sb);
                break;
            case GroupShape g:
                foreach (SlideShape c in g.Children) Shape(c, o, sb);
                break;
            case TableShape t:
                foreach (TableRow row in t.Table.Rows)
                {
                    var cells = new List<string>();
                    foreach (TableCell cell in row.Cells)
                        if (!cell.IsCovered) cells.Add(cell.Text.Text.Replace('\n', ' '));
                    sb.Append(string.Join('\t', cells)).Append('\n');
                }
                break;
        }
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
