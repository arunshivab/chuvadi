using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Chuvadi.Internal;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// The state of one load: the options (a snapshot), the cancellation token, the element and text counts shared by every
/// part, the group-nesting guard and the warnings. One load runs on one thread, so nothing here is locked.
/// </summary>
internal sealed class ReadContext
{
    public SlidesReadOptions Options { get; }
    public CancellationToken Cancellation { get; }
    public SlidesFormat Format { get; set; }
    public List<SlidesWarning> Warnings { get; } = new();

    private long _textChars;
    private int _groupDepth;

    public ReadContext(SlidesReadOptions options, CancellationToken ct, SlidesFormat format)
    {
        Options = options;
        Cancellation = ct;
        Format = format;
        Elements = new XmlElementBudget(options.MaxElements);
        Attributes = new XmlAttributeBudget(options.MaxAttributes);
    }

    /// <summary>The element budget every XML part of this load counts against, shared with the package code.</summary>
    public XmlElementBudget Elements { get; }

    /// <summary>The load's one attribute budget (<see cref="SlidesReadOptions.MaxAttributes"/>), shared with the package's
    /// manifests and counted by the shared bounded XML reader.</summary>
    public XmlAttributeBudget Attributes { get; }

    public void ThrowIfCancelled() => Cancellation.ThrowIfCancellationRequested();

    /// <summary>Counts one XML element against <see cref="SlidesReadOptions.MaxElements"/>.</summary>
    public void CountElement(string part)
    {
        if (!Elements.TryAdd())
            throw new SlidesSecurityLimitException(SlidesLimit.Elements, Elements.Count, Elements.Max ?? 0, part, Format);
    }

    /// <summary>Counts <paramref name="n"/> XML elements read again (a tree walked once more) against
    /// <see cref="SlidesReadOptions.MaxElements"/>.</summary>
    public void CountElements(long n, string part)
    {
        if (!Elements.TryAdd(n))
            throw new SlidesSecurityLimitException(SlidesLimit.Elements, Elements.Count + n, Elements.Max ?? 0, part, Format);
    }

    private long _geometryCommands;
    /// <summary>Counts the path commands of one built outline against <see cref="SlidesReadOptions.MaxTotalGeometryCommands"/>.</summary>
    public void CountGeometryCommands(int n, string? part)
    {
        _geometryCommands += n;
        if (Options.MaxTotalGeometryCommands is long max && _geometryCommands > max)
            throw new SlidesSecurityLimitException(SlidesLimit.TotalGeometryCommands, _geometryCommands, max, part, Format);
    }

    /// <summary>Counts characters of text against <see cref="SlidesReadOptions.MaxTextChars"/>.</summary>
    public void CountText(int chars, string? part)
    {
        _textChars += chars;
        if (Options.MaxTextChars is long max && _textChars > max)
            throw new SlidesSecurityLimitException(SlidesLimit.TextChars, _textChars, max, part, Format);
    }

    /// <summary>Goes one group level deeper; pair with <see cref="ExitGroup"/> in a finally block.</summary>
    public void EnterGroup(string? part)
    {
        int depth = _groupDepth + 1;
        if (Options.MaxGroupDepth is int max && depth > max)
            throw new SlidesSecurityLimitException(SlidesLimit.GroupDepth, depth, max, part, Format);
        if (depth > SlidesReadOptions.StackSafeGroupDepth) RuntimeHelpers.EnsureSufficientExecutionStack();
        _groupDepth = depth;
    }

    public void ExitGroup() => _groupDepth--;

    /// <summary>The most warnings one load keeps. A hostile file could otherwise make millions (one per damaged shape,
    /// say) and hold them all in memory; past this, one last warning says that further ones are not listed.</summary>
    internal const int MaxWarnings = 10_000;

    public void Warn(SlidesWarningCode code, string message, int? slideIndex = null, string? part = null)
    {
        if (Warnings.Count < MaxWarnings)
            Warnings.Add(new SlidesWarning(code, message, slideIndex, part));
        else if (Warnings.Count == MaxWarnings)
            Warnings.Add(new SlidesWarning(code, "Further warnings are not listed: the first " + MaxWarnings.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " are kept. The next one was: "
                + message, slideIndex, part));
    }

    public SlidesSecurityLimitException Limit(SlidesLimit limit, long actual, long allowed, string? part = null)
        => new(limit, actual, allowed, part, Format);

    public SlidesFormatException Malformed(string message, string? part = null, Exception? inner = null)
        => new(message, Format, part, inner);
}
