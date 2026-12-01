using System;
using System.IO;
using System.Text;

namespace Chuvadi.Slides.PresetGen;

/// <summary>
/// Generates src/Chuvadi.Slides/Internal/Geometry/PresetShapes.g.cs from the pinned presetShapeDefinitions.xml.
/// Usage: PresetGen &lt;presetShapeDefinitions.xml&gt; &lt;PresetShapes.g.cs&gt;. The output depends only on the input:
/// the same file gives the same bytes, and the header records the input's SHA-256. See README.md.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 2)
        {
            Console.Error.WriteLine("Usage: Chuvadi.Slides.PresetGen <presetShapeDefinitions.xml> <PresetShapes.g.cs>");
            return 2;
        }
        byte[] input = File.ReadAllBytes(args[0]);
        string text = PresetFile.Generate(input);
        File.WriteAllText(args[1], text, new UTF8Encoding(false));
        Console.WriteLine("Wrote " + args[1] + " (" + text.Length + " characters).");
        return 0;
    }
}
