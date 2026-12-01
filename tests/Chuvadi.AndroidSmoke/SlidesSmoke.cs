using System;
using System.IO;
using Chuvadi.Slides;
using Chuvadi.Slides.Legacy;

namespace Chuvadi.AndroidSmoke;

/// <summary>Uses Chuvadi.Slides and Chuvadi.Slides.Legacy so that compiling this assembly proves the Android target can
/// reference them. Nothing here runs in CI.</summary>
public static class SlidesSmoke
{
    /// <summary>Loads a presentation from bytes (any of .pptx, .odp, .ppt) and returns its text, or the reason it was refused.</summary>
    public static string TextOf(byte[] file)
    {
        try
        {
            using Presentation p = LegacySlides.Load(new MemoryStream(file), new SlidesReadOptions());
            return p.ExtractText(new TextExtractOptions { IncludeNotes = true });
        }
        catch (SlidesFormatException ex)
        {
            return ex.GetType().Name + ": " + ex.Message;
        }
    }

    /// <summary>The detected format of some bytes.</summary>
    public static SlidesFormat FormatOf(byte[] file) => Presentation.Sniff(file);
}
