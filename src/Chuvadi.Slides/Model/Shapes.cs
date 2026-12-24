using System;
using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>Which level of the deck a drawn shape comes from.</summary>
public enum ShapeOrigin
{
    /// <summary>The slide itself.</summary>
    Slide,
    /// <summary>The slide's layout (drawn on every slide that uses it).</summary>
    Layout,
    /// <summary>The slide master (drawn on every slide under it).</summary>
    Master,
}

/// <summary>A placeholder as stored: its type ("title", "body", "ctrTitle", "subTitle", "dt", "ftr", "sldNum", "pic",
/// "obj"...; OpenDocument's presentation:class) and index.</summary>
public sealed record PlaceholderInfo(string Type, long? Index);

/// <summary>
/// Something drawn on a slide. <see cref="Bounds"/> is in slide coordinates (EMU) after placeholder inheritance and
/// every enclosing group's transform; <see cref="Rotation"/> (degrees clockwise) and the flips are the total for the
/// shape, applied about the centre of <see cref="Bounds"/>. Shapes are listed in paint order.
/// </summary>
public abstract class SlideShape
{
    private protected SlideShape(ShapeCommon c)
    {
        Id = c.Id;
        Name = c.Name;
        AltText = c.AltText;
        Title = c.Title;
        Hidden = c.Hidden;
        Bounds = c.Bounds;
        StoredBounds = c.StoredBounds;
        Rotation = c.Rotation;
        FlipHorizontal = c.FlipH;
        FlipVertical = c.FlipV;
        Origin = c.Origin;
        Placeholder = c.Placeholder;
        Hyperlink = c.Hyperlink;
    }

    /// <summary>The shape's id as stored (unique on its slide, layout or master).</summary>
    public string? Id { get; }
    /// <summary>The shape's name as stored.</summary>
    public string? Name { get; }
    /// <summary>The alternative text (description) as stored, or null.</summary>
    public string? AltText { get; }
    /// <summary>The alternative-text title as stored, or null.</summary>
    public string? Title { get; }
    /// <summary>True when the file hides the shape. Hidden shapes are kept; the viewer decides.</summary>
    public bool Hidden { get; }
    /// <summary>Position and size on the slide.</summary>
    public EmuRect Bounds { get; }

    /// <summary>
    /// 1.2.0 r3: the bounds exactly as the file stored them, when the reader had to derive <see cref="Bounds"/> from
    /// them; null when <see cref="Bounds"/> is as stored. Today only a .ppt shape turned by 45° up to 135° or 225° up to
    /// 315° has it: the file stores the box the shape has once turned, and <see cref="Bounds"/> is that box with width
    /// and height swapped about the same centre (FORMAT-NOTES). A caller that reads the turn differently can start again
    /// from this.
    /// </summary>
    public EmuRect? StoredBounds { get; }
    /// <summary>Rotation in degrees clockwise about the centre of <see cref="Bounds"/>.</summary>
    public double Rotation { get; }
    /// <summary>Mirrored left to right.</summary>
    public bool FlipHorizontal { get; }
    /// <summary>Mirrored top to bottom.</summary>
    public bool FlipVertical { get; }
    /// <summary>Where the shape comes from.</summary>
    public ShapeOrigin Origin { get; }
    /// <summary>The placeholder the shape fills, or null.</summary>
    public PlaceholderInfo? Placeholder { get; }
    /// <summary>The hyperlink on the whole shape, or null. Never followed here.</summary>
    public SlideHyperlink? Hyperlink { get; }
}

/// <summary>The common properties, gathered while a shape is read.</summary>
internal sealed class ShapeCommon
{
    public string? Id;
    public string? Name;
    public string? AltText;
    public string? Title;
    public bool Hidden;
    public EmuRect Bounds;
    public EmuRect? StoredBounds;
    public double Rotation;
    public bool FlipH;
    public bool FlipV;
    public ShapeOrigin Origin;
    public PlaceholderInfo? Placeholder;
    public SlideHyperlink? Hyperlink;

    public ShapeCommon Clone() => (ShapeCommon)MemberwiseClone();
}

/// <summary>A drawn shape: an outline that is filled and stroked, with optional text (also a text box).</summary>
public sealed class AutoShape : SlideShape
{
    internal AutoShape(ShapeCommon c, ShapeGeometry geometry, SlideFill fill, LineStyle line, TextBody? text, bool isTextBox)
        : base(c)
    {
        Geometry = geometry;
        Fill = fill;
        Line = line;
        Text = text;
        IsTextBox = isTextBox;
    }

    /// <summary>The outline.</summary>
    public ShapeGeometry Geometry { get; }
    /// <summary>The inside's paint.</summary>
    public SlideFill Fill { get; }
    /// <summary>The outline's line.</summary>
    public LineStyle Line { get; }
    /// <summary>The text, or null when the shape has none.</summary>
    public TextBody? Text { get; }
    /// <summary>True when the file marks the shape as a text box.</summary>
    public bool IsTextBox { get; }
}

/// <summary>A picture, clipped to <see cref="Geometry"/>.</summary>
public sealed class PictureShape : SlideShape
{
    internal PictureShape(ShapeCommon c, SlideImage? image, CropRect crop, ShapeGeometry geometry, SlideFill background,
        LineStyle line, int alphaPercent)
        : base(c)
    {
        Image = image;
        Crop = crop;
        Geometry = geometry;
        Background = background;
        Line = line;
        AlphaPercent = alphaPercent;
    }

    /// <summary>The picture; null when the file's picture is missing (a warning is recorded).</summary>
    public SlideImage? Image { get; }
    /// <summary>The part of the picture shown.</summary>
    public CropRect Crop { get; }
    /// <summary>The clipping outline (a rectangle unless the file sets another).</summary>
    public ShapeGeometry Geometry { get; }
    /// <summary>Paint behind the picture (usually none).</summary>
    public SlideFill Background { get; }
    /// <summary>The border.</summary>
    public LineStyle Line { get; }
    /// <summary>Opacity in percent (100 = opaque).</summary>
    public int AlphaPercent { get; }
    /// <summary>
    /// The picture's adjustments (washout, greyscale, a transparent colour...), in the file's order and as stored. A
    /// renderer applies them in order; empty when the picture is shown as stored. See <see cref="PictureAdjustment"/>.
    /// </summary>
    public IReadOnlyList<PictureAdjustment> Adjustments { get; internal init; } = Array.Empty<PictureAdjustment>();
}

/// <summary>A line or connector between two points.</summary>
public sealed class ConnectorShape : SlideShape
{
    internal ConnectorShape(ShapeCommon c, ShapeGeometry geometry, LineStyle line) : base(c)
    {
        Geometry = geometry;
        Line = line;
    }

    /// <summary>The line's path.</summary>
    public ShapeGeometry Geometry { get; }
    /// <summary>How it is drawn.</summary>
    public LineStyle Line { get; }
}

/// <summary>A group: <see cref="Children"/> are already in slide coordinates.</summary>
public sealed class GroupShape : SlideShape
{
    internal GroupShape(ShapeCommon c, IReadOnlyList<SlideShape> children) : base(c) => Children = children;

    /// <summary>The shapes in the group, in paint order.</summary>
    public IReadOnlyList<SlideShape> Children { get; }
}

/// <summary>A table.</summary>
public sealed class TableShape : SlideShape
{
    internal TableShape(ShapeCommon c, SlideTable table) : base(c) => Table = table;

    /// <summary>The table.</summary>
    public SlideTable Table { get; }
}

/// <summary>What an <see cref="UnsupportedShape"/> holds.</summary>
public enum UnsupportedKind
{
    /// <summary>A chart.</summary>
    Chart,
    /// <summary>A SmartArt diagram the file stores no drawing for.</summary>
    Diagram,
    /// <summary>An embedded or linked object (OLE).</summary>
    EmbeddedObject,
    /// <summary>Audio or video (the poster picture, when stored, is <see cref="UnsupportedShape.Preview"/>).</summary>
    Media,
    /// <summary>Ink.</summary>
    Ink,
    /// <summary>A 3-D model.</summary>
    Model3D,
    /// <summary>An ActiveX control.</summary>
    Control,
    /// <summary>Something else.</summary>
    Unknown,
}

/// <summary>
/// Content this library does not draw. <see cref="Preview"/> is the picture the file stores for it, when there is one
/// (often an EMF); otherwise show a placeholder at <see cref="SlideShape.Bounds"/>. A warning is recorded.
/// </summary>
public sealed class UnsupportedShape : SlideShape
{
    internal UnsupportedShape(ShapeCommon c, UnsupportedKind kind, SlideImage? preview, string? description) : base(c)
    {
        Kind = kind;
        Preview = preview;
        Description = description;
    }

    /// <summary>What it is.</summary>
    public UnsupportedKind Kind { get; }
    /// <summary>The stored preview picture, or null.</summary>
    public SlideImage? Preview { get; }
    /// <summary>A short description (a chart's title, an object's program id), when the file has one.</summary>
    public string? Description { get; }
}
