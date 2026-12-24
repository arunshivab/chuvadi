using System;
using System.Collections.Generic;

namespace Chuvadi.Slides;

/// <summary>A comment on a slide, as stored.</summary>
public sealed record SlideComment(string? Author, string? Initials, DateTimeOffset? Created, string Text, EmuPoint? Position,
    bool Resolved, IReadOnlyList<SlideComment> Replies);

/// <summary>
/// One slide. <see cref="Shapes"/> is everything drawn on it in paint order: the master's own shapes, then the
/// layout's, then the slide's (as the file says), each with its <see cref="SlideShape.Origin"/>. Placeholders with no
/// text of their own are not drawn, as in a slide show.
/// </summary>
public sealed class Slide
{
    internal Slide(int index, int number, bool hidden, string? name, string? layoutName, SlideFill? background,
        IReadOnlyList<SlideShape> shapes, TextBody? notes, IReadOnlyList<SlideComment> comments, string? partName)
    {
        Index = index;
        Number = number;
        Hidden = hidden;
        Name = name;
        LayoutName = layoutName;
        Background = background;
        Shapes = shapes;
        Notes = notes;
        Comments = comments;
        PartName = partName;
    }

    /// <summary>Position in the deck, from 0.</summary>
    public int Index { get; }
    /// <summary>The slide number shown on it (the deck's first slide number plus <see cref="Index"/>).</summary>
    public int Number { get; }
    /// <summary>True when the file hides the slide in a slide show. Hidden slides are kept; the viewer decides.</summary>
    public bool Hidden { get; }
    /// <summary>The slide's name as stored, or null.</summary>
    public string? Name { get; }
    /// <summary>The name of the slide's layout, or null.</summary>
    public string? LayoutName { get; }
    /// <summary>The background, resolved through layout and master; null when none is set at any level.</summary>
    public SlideFill? Background { get; }
    /// <summary>What is drawn, in paint order.</summary>
    public IReadOnlyList<SlideShape> Shapes { get; }
    /// <summary>The speaker notes' text, or null.</summary>
    public TextBody? Notes { get; }
    /// <summary>The comments, in the order stored.</summary>
    public IReadOnlyList<SlideComment> Comments { get; }
    /// <summary>The part or record the slide comes from.</summary>
    public string? PartName { get; }
}

/// <summary>Document properties as stored (core properties, OpenDocument meta, or .ppt summary information).</summary>
public sealed record PresentationProperties(string? Title, string? Subject, string? Creator, string? Keywords,
    string? Description, string? LastModifiedBy, DateTimeOffset? Created, DateTimeOffset? Modified)
{
    internal static readonly PresentationProperties Empty = new(null, null, null, null, null, null, null, null);

    // ---- 1.2.0 (Rule 5 approved, D-529). All additive init properties; "not stated"
    // is null (an empty list for Custom). Values are exactly as stored. ----

    /// <summary>The category (.pptx core <c>cp:category</c>; .ppt DocumentSummaryInformation PIDDSI_CATEGORY), as stored.</summary>
    public string? Category { get; init; }
    /// <summary>The content status (.pptx core <c>cp:contentStatus</c>), as stored.</summary>
    public string? ContentStatus { get; init; }
    /// <summary>The identifier (.pptx core <c>dc:identifier</c>), as stored.</summary>
    public string? Identifier { get; init; }
    /// <summary>The version (.pptx core <c>cp:version</c>), as stored.</summary>
    public string? Version { get; init; }
    /// <summary>The language (.pptx core and .odp meta <c>dc:language</c>), as stored.</summary>
    public string? Language { get; init; }
    /// <summary>When the file was last printed (.pptx core <c>cp:lastPrinted</c>; .odp <c>meta:print-date</c>), or null.</summary>
    public DateTimeOffset? LastPrinted { get; init; }
    /// <summary>The revision as stored: .pptx core <c>cp:revision</c>; .odp <c>meta:editing-cycles</c>.</summary>
    public string? Revision { get; init; }
    /// <summary>The company (.pptx app.xml <c>Company</c>; .ppt PIDDSI_COMPANY), as stored.</summary>
    public string? Company { get; init; }
    /// <summary>The manager (.pptx app.xml <c>Manager</c>; .ppt PIDDSI_MANAGER), as stored.</summary>
    public string? Manager { get; init; }
    /// <summary>The base for relative hyperlinks (.pptx app.xml <c>HyperlinkBase</c>), as stored. Nothing opens it.</summary>
    public string? HyperlinkBase { get; init; }
    /// <summary>The application that wrote the file (.pptx app.xml <c>Application</c>; .odp <c>meta:generator</c>), as stored.</summary>
    public string? Application { get; init; }
    /// <summary>The template (.pptx app.xml <c>Template</c>; .odp <c>meta:template</c>'s <c>xlink:href</c>), as stored. Nothing opens it.</summary>
    public string? Template { get; init; }
    /// <summary>User-defined properties in file order (.pptx custom.xml; .odp <c>meta:user-defined</c>); duplicates are kept.</summary>
    public IReadOnlyList<CustomProperty> Custom { get; init; } = Array.Empty<CustomProperty>();
}

/// <summary>What an <see cref="ExternalReference"/> points at.</summary>
public enum ExternalReferenceKind
{
    /// <summary>A hyperlink.</summary>
    Hyperlink,
    /// <summary>A linked picture.</summary>
    LinkedImage,
    /// <summary>A linked object, media file or data source.</summary>
    LinkedObject,
    /// <summary>Any other external relationship.</summary>
    Other,
}

/// <summary>An address outside the file, as stored. Nothing here opens it.</summary>
public sealed record ExternalReference(ExternalReferenceKind Kind, string Target, string? PartName);

/// <summary>
/// Active content found in the file: reported only; macros, controls and embedded objects are never run, loaded or
/// parsed.
/// </summary>
public sealed record ActiveContentReport(bool HasMacros, bool HasActiveXControls, int EmbeddedObjects,
    IReadOnlyList<ExternalReference> ExternalReferences)
{
    /// <summary>True when there is anything here at all.</summary>
    public bool Any => HasMacros || HasActiveXControls || EmbeddedObjects > 0 || ExternalReferences.Count > 0;
}
