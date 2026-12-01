using System;
using System.Globalization;
using System.IO;
using System.Text;
using Chuvadi.Slides.Legacy;

namespace Chuvadi.Slides.ManualTests
{
    /// <summary>Prints the model of a real deck (any of .pptx, .odp, .ppt) as indented text.</summary>
    internal static class Dump
    {
        public static int Run(string[] args)
        {
            string path = args[1];
            SlidesReadOptions options = Array.IndexOf(args, "--trusted") >= 0 ? SlidesReadOptions.ForTrustedInput() : new SlidesReadOptions();
            int pw = Array.IndexOf(args, "--password");
            string? password = pw >= 0 && pw + 1 < args.Length ? args[pw + 1] : null;
            try
            {
                using Presentation p = LegacySlides.Load(path, password, options);
                var sb = new StringBuilder();
                sb.AppendLine($"Format {p.Format}  size {Pt(p.Size.Width)} x {Pt(p.Size.Height)} pt ({p.Size.Kind})  slides {p.Slides.Count}  encrypted {p.WasEncrypted}");
                sb.AppendLine($"Title [{p.Properties.Title}]  creator [{p.Properties.Creator}]  created {p.Properties.Created:u}");
                sb.AppendLine($"Active content: macros {p.ActiveContent.HasMacros}, ActiveX {p.ActiveContent.HasActiveXControls}, embedded {p.ActiveContent.EmbeddedObjects}, external {p.ActiveContent.ExternalReferences.Count}");
                foreach (Slide s in p.Slides)
                {
                    sb.AppendLine();
                    sb.AppendLine($"Slide {s.Number}{(s.Hidden ? " (hidden)" : "")}  layout [{s.LayoutName}]  background {Fill(s.Background)}");
                    foreach (SlideShape shape in s.Shapes) Shape(sb, shape, 1);
                    if (s.Notes is not null) sb.AppendLine("  Notes: " + Escape(s.Notes.Text));
                    foreach (SlideComment c in s.Comments) sb.AppendLine($"  Comment by [{c.Author}]: {Escape(c.Text)}");
                }
                if (p.Warnings.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Warnings:");
                    foreach (SlidesWarning w in p.Warnings) sb.AppendLine($"  {w.Code} slide {w.SlideIndex?.ToString(CultureInfo.InvariantCulture) ?? "-"} [{w.PartName}]: {w.Message}");
                }
                Console.Write(sb.ToString());
                return 0;
            }
            catch (SlidesFormatException ex)
            {
                Console.WriteLine($"{ex.GetType().Name}: {ex.Message}");
                return 2;
            }
        }

        private static string Pt(long emu) => Emu.ToPoints(emu).ToString("0.##", CultureInfo.InvariantCulture);

        private static string Escape(string s) => s.Replace("\n", "\\n").Replace("\v", "\\v").Replace("\t", "\\t");

        private static string Fill(SlideFill? f) => f switch
        {
            null => "none set",
            NoFill => "no fill",
            SolidFill s => "solid " + s.Color.ToHex() + (s.Color.SchemeName is null ? "" : " (" + s.Color.SchemeName + ")"),
            GradientFill g => $"gradient {g.Kind} {g.Stops.Count} stops",
            PictureFill pf => "picture " + (pf.Image?.Type.ToString() ?? "missing"),
            PatternFill pt => "pattern " + pt.Pattern,
            _ => f.GetType().Name,
        };

        private static void Shape(StringBuilder sb, SlideShape s, int depth)
        {
            string pad = new string(' ', depth * 2);
            string where = $"{Pt(s.Bounds.X)},{Pt(s.Bounds.Y)} {Pt(s.Bounds.Width)}x{Pt(s.Bounds.Height)} pt" + (s.Rotation != 0 ? $" rot {s.Rotation:0.#}" : "");
            string head = $"{pad}{s.GetType().Name} [{s.Name}] {where} {s.Origin}" + (s.Placeholder is null ? "" : " ph:" + s.Placeholder.Type) + (s.Hidden ? " hidden" : "");
            switch (s)
            {
                case AutoShape a:
                    sb.AppendLine($"{head} outline {a.Geometry.PresetName ?? "custom"} fill {Fill(a.Fill)} line {(a.Line.IsVisible ? Pt(a.Line.Width) + "pt" : "none")}");
                    if (a.Text is not null) Text(sb, a.Text, depth + 1);
                    break;
                case PictureShape p:
                    sb.AppendLine($"{head} picture {p.Image?.Type.ToString() ?? "missing"} {p.Image?.Length ?? 0} bytes");
                    break;
                case TableShape t:
                    sb.AppendLine($"{head} table {t.Table.Rows.Count} x {t.Table.ColumnWidths.Count} style [{t.Table.StyleName}]");
                    foreach (TableRow r in t.Table.Rows)
                    {
                        var cells = new StringBuilder();
                        foreach (TableCell c in r.Cells) cells.Append(c.IsCovered ? "| (covered) " : "| " + Escape(c.Text.Text) + " ");
                        sb.AppendLine(pad + "  " + cells + "|");
                    }
                    break;
                case GroupShape g:
                    sb.AppendLine(head + " group");
                    foreach (SlideShape c in g.Children) Shape(sb, c, depth + 1);
                    break;
                case ConnectorShape c:
                    sb.AppendLine($"{head} line {Pt(c.Line.Width)}pt");
                    break;
                case UnsupportedShape u:
                    sb.AppendLine($"{head} not drawn: {u.Kind} preview {u.Preview?.Type.ToString() ?? "none"}");
                    break;
            }
        }

        private static void Text(StringBuilder sb, TextBody body, int depth)
        {
            string pad = new string(' ', depth * 2);
            foreach (TextParagraph p in body.Paragraphs)
            {
                string bullet = p.Bullet.Kind == BulletKind.None ? "" : "[" + p.Bullet.Text + "] ";
                sb.Append(pad).Append("¶ L").Append(p.Level).Append(' ').Append(p.Alignment).Append(' ').Append(bullet);
                foreach (TextRun r in p.Runs)
                    sb.Append('«').Append(Escape(r.Text)).Append("» ").Append(r.Font.Latin).Append(' ')
                      .Append(r.Font.Size.ToString("0.#", CultureInfo.InvariantCulture)).Append(r.Font.Bold ? "b" : "").Append(r.Font.Italic ? "i" : "")
                      .Append(' ').Append((r.Font.Fill as SolidFill)?.Color.ToHex()).Append(r.Hyperlink is null ? "" : " link").Append("  ");
                sb.AppendLine();
            }
        }
    }
}
