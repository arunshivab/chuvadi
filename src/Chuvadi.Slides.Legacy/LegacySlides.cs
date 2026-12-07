using System;
using System.IO;
using System.Threading;
using Chuvadi.Slides.Internal;
using Chuvadi.Slides.Legacy.Internal;

namespace Chuvadi.Slides.Legacy;

/// <summary>
/// Opens PowerPoint 97–2003 binary presentations (.ppt, .pps, .pot) into the <see cref="Presentation"/> model of
/// Chuvadi.Slides. It also opens .pptx and .odp, so an app that takes this package needs only this call for all three.
/// The same <see cref="SlidesReadOptions"/>, limits, exceptions and model as <see cref="Presentation.Load(Stream, SlidesReadOptions?, CancellationToken)"/>;
/// the limits marked ".ppt only" apply here.
/// </summary>
public static class LegacySlides
{
    /// <summary>Reads a presentation (.ppt, .pptx or .odp; the format is detected from the bytes).</summary>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="SlidesPasswordRequiredException">A password-protected .pptx or .ppt needs a password, or the one given is wrong.</exception>
    /// <exception cref="SlidesUnsupportedException">A valid file this package does not read (for example older encryption).</exception>
    /// <exception cref="SlidesSecurityLimitException">The file exceeds a limit.</exception>
    /// <exception cref="SlidesFormatException">The file is damaged or not a presentation.</exception>
    public static Presentation Load(Stream source, SlidesReadOptions? options = null, CancellationToken cancellationToken = default)
        => Load(source, null, options, cancellationToken);

    /// <summary>As <see cref="Load(Stream, SlidesReadOptions?, CancellationToken)"/>, with the password of a password-protected
    /// .pptx or .ppt (RC4 CryptoAPI, the only encryption [MS-PPT] defines).</summary>
    public static Presentation Load(Stream source, string? password, SlidesReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead) throw new ArgumentException("The stream cannot be read.", nameof(source));
        SlidesReadOptions o = (options ?? new SlidesReadOptions()).Snapshot();
        var ctx = new ReadContext(o, cancellationToken, SlidesFormat.Unknown);
        return Presentation.Guarded(ctx, () =>
        {
            byte[] bytes = InputReader.ReadAll(source, ctx);
            return Presentation.LoadBytes(bytes, password, ctx, PptReader.Read);
        });
    }

    /// <summary>Reads a presentation from a file.</summary>
    public static Presentation Load(string path, string? password = null, SlidesReadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Load(fs, password, options, cancellationToken);
    }
}
