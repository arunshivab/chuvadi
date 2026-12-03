namespace Chuvadi.Slides;

/// <summary>What kind of thing a <see cref="SlidesWarning"/> reports.</summary>
public enum SlidesWarningCode
{
    /// <summary>A slide's own part is damaged; the slide is kept, empty, so the slide numbers stay true.</summary>
    DamagedSlide,
    /// <summary>A part the file refers to is missing (a layout, a picture, a notes page, a theme...).</summary>
    MissingPart,
    /// <summary>Content this library does not draw (a chart, an embedded object, ink...); it is an
    /// <see cref="UnsupportedShape"/>, with its stored preview picture when the file has one.</summary>
    ContentNotDrawn,
    /// <summary>A table refers to a table style the file does not contain; the table is shown without it.</summary>
    MissingTableStyle,
    /// <summary>A shape's outline could not be built (an unknown preset, a formula error); its bounding box is used.</summary>
    GeometryFallback,
    /// <summary>A style, colour or font reference could not be resolved; the default is used.</summary>
    UnresolvedReference,
    /// <summary>A document property could not be read (for example an unknown code page in a .ppt).</summary>
    PropertySkipped,
    /// <summary>A part, record or element is malformed and was skipped; the rest of the slide is kept.</summary>
    DamagedContent,
}

/// <summary>
/// Something in the file that was skipped or could not be shown as stored, and why. Warnings never change what is
/// read from the file; they say what is missing from the model.
/// </summary>
/// <param name="Code">The kind of warning.</param>
/// <param name="Message">A sentence for a log.</param>
/// <param name="SlideIndex">The slide concerned (0-based), or null for the presentation.</param>
/// <param name="PartName">The part, stream or record concerned, when there is one.</param>
public sealed record SlidesWarning(SlidesWarningCode Code, string Message, int? SlideIndex, string? PartName);
