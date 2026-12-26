using System;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.OpenType.Outlines;
using Chuvadi.OpenType.Tables;

namespace Chuvadi.OpenType;

/// <summary>Glyph outlines (TrueType, CFF and CFF2 at the default instance).</summary>
public sealed partial class OpenTypeFont
{
    /// <summary>Gets whether the font has an outline table this version draws: 'glyf' with 'loca', 'CFF ' or 'CFF2'.</summary>
    public bool HasDrawableOutlines => OutlineFormat != OutlineFormat.None;

    /// <summary>
    /// Draws a glyph's outline into a sink, in font units with y up, unhinted. The sink is called only when the
    /// whole outline was read (<see cref="GlyphOutlineStatus.Drawn"/>, or <see cref="GlyphOutlineStatus.Repaired"/>
    /// when the data needed a repair); for any other status it is not called at all. Font data never makes this throw.
    /// </summary>
    /// <param name="glyphId">The glyph index. One outside the font gives <see cref="GlyphOutlineStatus.Malformed"/>.</param>
    /// <param name="sink">Receives the outline.</param>
    /// <param name="options">Limits and instance, or null for <see cref="GlyphOutlineOptions.Default"/>.</param>
    /// <param name="cancellationToken">Checked before reading, per composite component and every 1,024 charstring operations.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sink"/> is null.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public GlyphOutlineStatus DrawGlyph(int glyphId, IGlyphOutlineSink sink, GlyphOutlineOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sink);
        OutlineRecorder r = OutlineRecorder.Rent();
        try
        {
            GlyphOutlineStatus status = ReadOutline(glyphId, options, cancellationToken, r);
            if (HasOutline(status))
            {
                r.Replay(ref sink);
            }

            return status;
        }
        finally
        {
            OutlineRecorder.Return(r);
        }
    }

    /// <summary>
    /// Draws a glyph's outline into a struct sink, with no boxing. Otherwise as
    /// <see cref="DrawGlyph(int, IGlyphOutlineSink, GlyphOutlineOptions?, CancellationToken)"/>.
    /// </summary>
    /// <typeparam name="TSink">The sink type.</typeparam>
    /// <param name="glyphId">The glyph index.</param>
    /// <param name="sink">Receives the outline; changes the sink makes to itself are kept.</param>
    /// <param name="options">Limits and instance, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked as for the interface form.</param>
    /// <returns>The status.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public GlyphOutlineStatus DrawGlyph<TSink>(int glyphId, ref TSink sink, GlyphOutlineOptions? options = null,
        CancellationToken cancellationToken = default)
        where TSink : struct, IGlyphOutlineSink
    {
        OutlineRecorder r = OutlineRecorder.Rent();
        try
        {
            GlyphOutlineStatus status = ReadOutline(glyphId, options, cancellationToken, r);
            if (HasOutline(status))
            {
                r.Replay(ref sink);
            }

            return status;
        }
        finally
        {
            OutlineRecorder.Return(r);
        }
    }

    /// <summary>
    /// Gets a glyph's outline as a list of commands (a new list each call). The list is empty for every status but
    /// <see cref="GlyphOutlineStatus.Drawn"/> and <see cref="GlyphOutlineStatus.Repaired"/>.
    /// </summary>
    /// <param name="glyphId">The glyph index.</param>
    /// <param name="outline">The commands.</param>
    /// <param name="options">Limits and instance, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked as for <see cref="DrawGlyph(int, IGlyphOutlineSink, GlyphOutlineOptions?, CancellationToken)"/>.</param>
    /// <returns>The status.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public GlyphOutlineStatus GetGlyphOutline(int glyphId, out IReadOnlyList<GlyphOutlineCommand> outline,
        GlyphOutlineOptions? options = null, CancellationToken cancellationToken = default)
    {
        OutlineRecorder r = OutlineRecorder.Rent();
        try
        {
            GlyphOutlineStatus status = ReadOutline(glyphId, options, cancellationToken, r);
            outline = HasOutline(status) ? r.ToCommands() : Array.Empty<GlyphOutlineCommand>();
            return status;
        }
        finally
        {
            OutlineRecorder.Return(r);
        }
    }

    /// <summary>
    /// Gets the exact box of a glyph's outline: contour points, segment ends and the extremes of every curve, rounded
    /// outwards to whole units. Works for every outline format, CFF2 included. Unlike <see cref="TryGetGlyphBounds"/>,
    /// a TrueType glyph's box is computed from its outline, not read from its header.
    /// </summary>
    /// <param name="glyphId">The glyph index.</param>
    /// <param name="bounds">The box; default for every status but <see cref="GlyphOutlineStatus.Drawn"/> and
    /// <see cref="GlyphOutlineStatus.Repaired"/>.</param>
    /// <param name="options">Limits and instance, or null for the defaults.</param>
    /// <param name="cancellationToken">Checked as for <see cref="DrawGlyph(int, IGlyphOutlineSink, GlyphOutlineOptions?, CancellationToken)"/>.</param>
    /// <returns>The status.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public GlyphOutlineStatus TryGetOutlineBounds(int glyphId, out GlyphBounds bounds, GlyphOutlineOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        bounds = default;
        OutlineRecorder r = OutlineRecorder.Rent();
        try
        {
            GlyphOutlineStatus status = ReadOutline(glyphId, options, cancellationToken, r);
            if (HasOutline(status) && !r.TryGetBounds(out bounds))
            {
                return GlyphOutlineStatus.Empty;
            }

            return status;
        }
        finally
        {
            OutlineRecorder.Return(r);
        }
    }

    private static bool HasOutline(GlyphOutlineStatus status) =>
        status is GlyphOutlineStatus.Drawn or GlyphOutlineStatus.Repaired;

    // TRACE R-OT-0061
    private GlyphOutlineStatus ReadOutline(int glyphId, GlyphOutlineOptions? options, CancellationToken cancellationToken, OutlineRecorder r)
    {
        options ??= GlyphOutlineOptions.Default;
        cancellationToken.ThrowIfCancellationRequested();
        if (options.NormalizedCoordinates is not null)
        {
            return GlyphOutlineStatus.NotSupported;
        }

        if ((uint)glyphId >= (uint)GlyphCount)
        {
            // TRACE R-OT-0090
            r.FailureReason ??= "the glyph id is outside the font";
            return GlyphOutlineStatus.Malformed;
        }

        GlyphOutlineStatus status = ReadFormat(glyphId, options, cancellationToken, r);

        // TRACE R-OT-0070
        return HasOutline(status) && r.HasNonFinite ? GlyphOutlineStatus.Malformed : status;
    }

    private GlyphOutlineStatus ReadFormat(int glyphId, GlyphOutlineOptions options, CancellationToken cancellationToken, OutlineRecorder r)
    {
        switch (OutlineFormat)
        {
            case OutlineFormat.TrueType:
                return GlyfOutlines.Read(TableSpan(GlyfTag), TableSpan(LocaTag), Head.IndexToLocFormat, GlyphCount, glyphId, options,
                    cancellationToken, r);
            case OutlineFormat.Cff:
                return Cff().Draw(glyphId, UnitsPerEm, options, cancellationToken, r);
            case OutlineFormat.Cff2:
                return Cff2().Draw(glyphId, UnitsPerEm, options, cancellationToken, r);
            default:
                return GlyphOutlineStatus.NotSupported;
        }
    }
}
