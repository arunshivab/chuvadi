using System;
using System.Collections.Generic;
using System.Globalization;

namespace Chuvadi.Slides.Internal.Geometry;

/// <summary>
/// Decodes the compact text form of a preset outline, as written into PresetShapes.g.cs by
/// tools/Chuvadi.Slides.PresetGen from the standard's presetShapeDefinitions.xml. The form is one record per line, each
/// a letter, a space and its fields, in the definition's own order:
/// <list type="bullet">
/// <item><c>a NAME FORMULA</c>: an adjust value (avLst) with its default; <c>g NAME FORMULA</c>: a guide (gdLst).</item>
/// <item><c>r L T R B</c>: the text rectangle.</item>
/// <item><c>p W H FILL STROKE</c>: a new path (w, h, fill as ST_PathFillMode, stroke 1 or 0).</item>
/// <item><c>m X Y</c>, <c>l X Y</c>, <c>q X1 Y1 X2 Y2</c>, <c>c X1 Y1 X2 Y2 X3 Y3</c>, <c>t WR HR STANG SWANG</c>
/// (arcTo), <c>z</c> (close): the steps of the current path.</item>
/// </list>
/// The result is the same <see cref="GeometryDefinition"/> that <see cref="GeometryBuilder.ReadCustom"/> gives for the
/// same outline written as a:custGeom; a test checks this. The data is the library's own, so a malformed string is a
/// build error, reported as <see cref="FormatException"/>.
/// </summary>
internal static class PresetCodec
{
    public static GeometryDefinition Decode(string data)
    {
        var adjust = new List<GuideDef>();
        var guides = new List<GuideDef>();
        var paths = new List<PathDef>();
        string[]? textRect = null;
        long pw = 0, ph = 0;
        PathFillMode fill = PathFillMode.Normal;
        bool stroke = true;
        List<PathStep>? steps = null;

        void EndPath()
        {
            if (steps is not null) paths.Add(new PathDef(pw, ph, fill, stroke, steps));
            steps = null;
        }

        foreach (string line in data.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (f[0])
            {
                case "a":
                case "g":
                    if (f.Length < 3) throw Bad(line);
                    (f[0] == "a" ? adjust : guides).Add(new GuideDef(f[1], string.Join(' ', f, 2, f.Length - 2)));
                    break;
                case "r":
                    textRect = Fields(f, 4, line);
                    break;
                case "p":
                    if (f.Length != 5) throw Bad(line);
                    EndPath();
                    pw = Math.Max(0, long.Parse(f[1], NumberStyles.None, CultureInfo.InvariantCulture));
                    ph = Math.Max(0, long.Parse(f[2], NumberStyles.None, CultureInfo.InvariantCulture));
                    fill = GeometryBuilder.FillMode(f[3]);
                    stroke = f[4] switch { "1" => true, "0" => false, _ => throw Bad(line) };
                    steps = new List<PathStep>();
                    break;
                default:
                    if (steps is null) throw Bad(line);
                    steps.Add(f[0] switch
                    {
                        "m" => new PathStep(StepKind.MoveTo, Fields(f, 2, line)),
                        "l" => new PathStep(StepKind.LineTo, Fields(f, 2, line)),
                        "q" => new PathStep(StepKind.QuadTo, Fields(f, 4, line)),
                        "c" => new PathStep(StepKind.CubicTo, Fields(f, 6, line)),
                        "t" => new PathStep(StepKind.ArcTo, Fields(f, 4, line)),
                        "z" when f.Length == 1 => new PathStep(StepKind.Close, Array.Empty<string>()),
                        _ => throw Bad(line),
                    });
                    break;
            }
        }
        EndPath();
        return new GeometryDefinition { Adjust = adjust, Guides = guides, Paths = paths, TextRect = textRect };
    }

    private static string[] Fields(string[] f, int n, string line)
    {
        if (f.Length != n + 1) throw Bad(line);
        var r = new string[n];
        Array.Copy(f, 1, r, 0, n);
        return r;
    }

    private static FormatException Bad(string line) => new("A preset outline record is malformed: '" + line + "'.");
}
