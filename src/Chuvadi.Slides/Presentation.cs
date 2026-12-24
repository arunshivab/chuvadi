using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Chuvadi.Slides.Internal;

namespace Chuvadi.Slides;

/// <summary>
/// A presentation read into memory: its slides with everything drawn on them, notes and comments, properties, active
/// content and warnings. Read-only. Reading is bounded by <see cref="SlidesReadOptions"/> (safe defaults for untrusted
/// files), never uses the network, and touches the disk only when given a path.
/// <para>Pictures are read on demand while the presentation is open; dispose it when done. Everything else stays
/// usable after disposal.</para>
/// </summary>
public sealed class Presentation : IDisposable
{
    private readonly ImageStore? _images;

    internal Presentation(SlidesFormat format, SlideSize size, int firstSlideNumber, IReadOnlyList<Slide> slides,
        PresentationProperties properties, ActiveContentReport activeContent, IReadOnlyList<SlidesWarning> warnings,
        ImageStore? images, bool wasEncrypted)
    {
        Format = format;
        Size = size;
        FirstSlideNumber = firstSlideNumber;
        Slides = slides;
        Properties = properties;
        ActiveContent = activeContent;
        Warnings = warnings;
        _images = images;
        WasEncrypted = wasEncrypted;
    }

    /// <summary>The file's format.</summary>
    public SlidesFormat Format { get; }
    /// <summary>True when the file was password-protected.</summary>
    public bool WasEncrypted { get; }
    /// <summary>The slide size.</summary>
    public SlideSize Size { get; }
    /// <summary>The number shown on the first slide (usually 1).</summary>
    public int FirstSlideNumber { get; }
    /// <summary>The slides, in order (hidden ones included).</summary>
    public IReadOnlyList<Slide> Slides { get; }
    /// <summary>The document properties.</summary>
    public PresentationProperties Properties { get; }
    /// <summary>Macros, controls, embedded objects and external addresses found; none of them is run or opened.</summary>
    public ActiveContentReport ActiveContent { get; }
    /// <summary>What was skipped or could not be shown, and why.</summary>
    public IReadOnlyList<SlidesWarning> Warnings { get; }
    /// <summary>The fonts stored in the file (.pptx and .odp), in the file's order; empty when there are none. A .ppt's
    /// embedded fonts are not exposed yet: a warning says when a file has them.</summary>
    public IReadOnlyList<EmbeddedFont> EmbeddedFonts { get; internal init; } = Array.Empty<EmbeddedFont>();

    /// <summary>1.2.0: the sections, in file order (empty when the format or file has none).</summary>
    public IReadOnlyList<SlideSection> Sections { get; internal init; } = Array.Empty<SlideSection>();

    /// <summary>1.2.0: the custom shows, in file order.</summary>
    public IReadOnlyList<CustomShow> CustomShows { get; internal init; } = Array.Empty<CustomShow>();

    /// <summary>
    /// Reads a presentation (.pptx or .odp; the format is detected from the bytes). The stream is read to its end
    /// (within <see cref="SlidesReadOptions.MaxInputBytes"/>) and left open; nothing else refers to it afterwards.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="SlidesPasswordRequiredException">The file is password-protected.</exception>
    /// <exception cref="SlidesUnsupportedException">A valid file this package does not read (a .ppt needs Chuvadi.Slides.Legacy).</exception>
    /// <exception cref="SlidesSecurityLimitException">The file exceeds a limit.</exception>
    /// <exception cref="SlidesFormatException">The file is damaged or not a presentation.</exception>
    public static Presentation Load(Stream source, SlidesReadOptions? options = null, CancellationToken cancellationToken = default)
        => Load(source, null, options, cancellationToken);

    /// <summary>As <see cref="Load(Stream, SlidesReadOptions?, CancellationToken)"/>, with the password of a
    /// password-protected .pptx (ignored for other files; Chuvadi.Slides.Legacy's <c>LegacySlides.Load</c> also
    /// uses it for a password-protected .ppt).</summary>
    public static Presentation Load(Stream source, string? password, SlidesReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("The stream cannot be read.", nameof(source));
        SlidesReadOptions o = (options ?? new SlidesReadOptions()).Snapshot();
        var ctx = new ReadContext(o, cancellationToken, SlidesFormat.Unknown);
        return Guarded(ctx, () =>
        {
            byte[] bytes = InputReader.ReadAll(source, ctx);
            return LoadBytes(bytes, password, ctx, allowLegacy: null);
        });
    }

    /// <summary>Reads a presentation from a file.</summary>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    public static Presentation Load(string path, string? password = null, SlidesReadOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Load(fs, password, options, cancellationToken);
    }

    /// <summary>
    /// Detects the format from the file's bytes. Pass the whole file: a zip package is told apart by its part names,
    /// which may sit at its end; a compound file by its directory.
    /// </summary>
    public static SlidesFormat Sniff(ReadOnlySpan<byte> bytes) => FormatSniffer.Sniff(bytes, out _);

    /// <summary>The text of every slide, in shape order. See <see cref="TextExtractOptions"/>.</summary>
    public string ExtractText(TextExtractOptions? options = null, CancellationToken cancellationToken = default)
        => TextExtractor.Extract(this, options ?? new TextExtractOptions(), null, cancellationToken);

    /// <summary>
    /// The same text as <see cref="ExtractText"/>, with a list of what it left out and why: content the options exclude
    /// (hidden slides and shapes, master and layout shapes, notes, comments, alt text) and shapes whose content has no
    /// text form (charts, SmartArt, embedded objects, media). 1.1.0 rev3 (audit F-3): nothing is left out silently.
    /// </summary>
    public TextExtractResult ExtractTextDetailed(TextExtractOptions? options = null, CancellationToken cancellationToken = default)
    {
        var omitted = new List<TextOmission>();
        string text = TextExtractor.Extract(this, options ?? new TextExtractOptions(), omitted, cancellationToken);
        return new TextExtractResult(text, omitted);
    }

    /// <summary>Releases the pictures' source. Pictures can no longer be read afterwards.</summary>
    public void Dispose() => _images?.Dispose();

    // ---- Shared with Chuvadi.Slides.Legacy ------------------------------------------------------------------------

    /// <summary>Reads already-buffered bytes. <paramref name="allowLegacy"/> is the .ppt reader when the caller has one.</summary>
    internal static Presentation LoadBytes(byte[] bytes, string? password, ReadContext ctx,
        Func<byte[], string?, ReadContext, Presentation>? allowLegacy)
    {
        SlidesFormat f = FormatSniffer.Sniff(bytes, out string? other);
        ctx.Format = f;
        switch (f)
        {
            case SlidesFormat.Pptx:
                return Internal.Pptx.PptxReader.Read(bytes, ctx, wasEncrypted: false);
            case SlidesFormat.Odp:
                return Internal.Odp.OdpReader.Read(bytes, ctx);
            case SlidesFormat.EncryptedPackage:
            {
                byte[] plain = Decryption.Decrypt(bytes, password, ctx);
                SlidesFormat inner = FormatSniffer.Sniff(plain, out string? innerOther);
                if (inner != SlidesFormat.Pptx)
                    throw new SlidesUnsupportedException(innerOther is not null
                        ? "The password-protected file is " + innerOther + ", not a presentation."
                        : "The password-protected file does not hold a presentation.", inner);
                ctx.Format = SlidesFormat.Pptx;
                return Internal.Pptx.PptxReader.Read(plain, ctx, wasEncrypted: true);
            }
            case SlidesFormat.Ppt:
                if (allowLegacy is not null) return allowLegacy(bytes, password, ctx);
                throw new SlidesUnsupportedException("This is a PowerPoint 97-2003 file (.ppt). It is read by the "
                    + "Chuvadi.Slides.Legacy package (LegacySlides.Load).", SlidesFormat.Ppt);
            default:
                throw other is not null
                    ? new SlidesUnsupportedException("The file is " + other + ", not a presentation.")
                    : new SlidesFormatException("The file is not a presentation this library reads (.pptx, .odp; "
                        + ".ppt with Chuvadi.Slides.Legacy).");
        }
    }

    /// <summary>
    /// The exception contract: argument errors happen before this; the contract exceptions pass through, everything
    /// else raised while reading becomes <see cref="SlidesFormatException"/> with the original as InnerException.
    /// </summary>
    internal static T Guarded<T>(ReadContext ctx, Func<T> body)
    {
        try
        {
            return body();
        }
        catch (Exception ex) when (!IsContract(ex))
        {
            throw new SlidesFormatException("The file could not be read: " + ex.Message, ctx.Format, null, ex);
        }
    }

    internal static bool IsContract(Exception ex) =>
        ex is SlidesFormatException or OperationCanceledException or ObjectDisposedException
            or OutOfMemoryException or InsufficientExecutionStackException;
}

/// <summary>What <see cref="Presentation.ExtractText"/> includes.</summary>
public sealed class TextExtractOptions
{
    /// <summary>Include hidden slides. Default true (the file's content, whatever the slide show shows).</summary>
    public bool IncludeHiddenSlides { get; set; } = true;
    /// <summary>Include hidden shapes. Default false.</summary>
    public bool IncludeHiddenShapes { get; set; }
    /// <summary>Include the text the master and layout draw on each slide (footers, logos' captions). Default false.</summary>
    public bool IncludeMasterAndLayoutShapes { get; set; }
    /// <summary>Include the speaker notes after each slide. Default false.</summary>
    public bool IncludeNotes { get; set; }
    /// <summary>Include the comments after each slide. Default false.</summary>
    public bool IncludeComments { get; set; }
    /// <summary>Write "Slide n" before each slide's text. Default true.</summary>
    public bool SlideHeadings { get; set; } = true;
    /// <summary>
    /// Include each shape's alternative text, title and stored description (a chart's title, an object's program id),
    /// as lines starting "Alt text: ", "Title: " and "Description: ", after the shape's own text. These are the only
    /// searchable text of pictures, charts and objects. Default false, so the default output is unchanged.
    /// </summary>
    public bool IncludeAltText { get; set; }
}

/// <summary>What <see cref="Presentation.ExtractTextDetailed"/> returns: the text, and what it left out.</summary>
public sealed class TextExtractResult
{
    internal TextExtractResult(string text, IReadOnlyList<TextOmission> omitted)
    {
        Text = text;
        Omitted = omitted;
    }

    /// <summary>Exactly what <see cref="Presentation.ExtractText"/> returns for the same options.</summary>
    public string Text { get; }

    /// <summary>What is not in <see cref="Text"/>, in slide and shape order. Empty when nothing was left out.</summary>
    public IReadOnlyList<TextOmission> Omitted { get; }
}

/// <summary>Why content is not in the extracted text.</summary>
public enum TextOmissionKind
{
    /// <summary>A hidden slide (<see cref="TextExtractOptions.IncludeHiddenSlides"/> is off).</summary>
    HiddenSlide,
    /// <summary>A hidden shape with text (<see cref="TextExtractOptions.IncludeHiddenShapes"/> is off).</summary>
    HiddenShape,
    /// <summary>A master or layout shape with text (<see cref="TextExtractOptions.IncludeMasterAndLayoutShapes"/> is off).</summary>
    MasterOrLayoutShape,
    /// <summary>The slide's notes (<see cref="TextExtractOptions.IncludeNotes"/> is off).</summary>
    Notes,
    /// <summary>The slide's comments (<see cref="TextExtractOptions.IncludeComments"/> is off).</summary>
    Comments,
    /// <summary>A shape's alt text, title or description (<see cref="TextExtractOptions.IncludeAltText"/> is off).</summary>
    AltText,
    /// <summary>A chart, SmartArt diagram, embedded object, media or other <see cref="UnsupportedShape"/>: its content
    /// has no text form here (whatever the options).</summary>
    UnsupportedShape,
}

/// <summary>One thing left out of the extracted text.</summary>
/// <param name="SlideIndex">The slide's <see cref="Slide.Index"/>.</param>
/// <param name="Kind">Why it was left out.</param>
/// <param name="ShapeId">The shape's id as stored, or null for slide-level items.</param>
/// <param name="ShapeName">The shape's name as stored, or null.</param>
/// <param name="Detail">More about it: for <see cref="TextOmissionKind.UnsupportedShape"/> the
/// <see cref="UnsupportedKind"/> name; otherwise null.</param>
public sealed record TextOmission(int SlideIndex, TextOmissionKind Kind, string? ShapeId, string? ShapeName, string? Detail);
