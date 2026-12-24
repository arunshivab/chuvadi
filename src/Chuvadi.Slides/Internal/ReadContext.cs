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

    [ThreadStatic] private static ReadContext? t_current;

    /// <summary>The load running on this thread (one load runs on one thread). Static helpers that parse a stored value
    /// use it to report a value outside its range (D-505); null outside a load.</summary>
    internal static ReadContext? Current => t_current;

    public ReadContext(SlidesReadOptions options, CancellationToken ct, SlidesFormat format)
    {
        t_current = this;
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

    public void Warn(SlidesWarningCode code, string message, int? slideIndex = null, string? part = null, string? feature = null)
    {
        if (Warnings.Count < MaxWarnings)
            Warnings.Add(new SlidesWarning(code, message, slideIndex, part) { Feature = feature });
        else if (Warnings.Count == MaxWarnings)
            Warnings.Add(new SlidesWarning(code, "Further warnings are not listed: the first " + MaxWarnings.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " are kept. The next one was: "
                + message, slideIndex, part) { Feature = feature });
    }

    private readonly HashSet<(string Key, int? Slide, string? Part)> _warnedOnce = new();

    /// <summary>
    /// Warns about a feature once per slide and part (D-505): a deck with shadows on every shape gives one warning per
    /// slide part that has them, not one per shape. Pass a null slide for deck-level features, which then warn once.
    /// <paramref name="detail"/> splits one feature into separately reported kinds (the attribute that was out of range).
    /// </summary>
    public void WarnOnce(string feature, SlidesWarningCode code, string message, int? slideIndex, string? part, string? detail = null)
    {
        if (_warnedOnce.Add((detail is null ? feature : feature + "|" + detail, slideIndex, part))) Warn(code, message, slideIndex, part, feature);
    }

    /// <summary>
    /// A stored number used within its allowed range. A value outside it is clamped, as before, and now reported
    /// (<see cref="SlidesWarningFeatures.OutOfRange"/>, once per slide, part and <paramref name="what"/>): the file's value
    /// is not what is shown.
    /// </summary>
    public long InRange(long value, long min, long max, string what, int? slideIndex = null, string? part = null)
    {
        if (value >= min && value <= max) return value;
        long used = Math.Clamp(value, min, max);
        WarnOnce(SlidesWarningFeatures.OutOfRange, SlidesWarningCode.DamagedContent,
            $"{what} is {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, outside {min.ToString(System.Globalization.CultureInfo.InvariantCulture)} to {max.ToString(System.Globalization.CultureInfo.InvariantCulture)}; {used.ToString(System.Globalization.CultureInfo.InvariantCulture)} is used (out of range).",
            slideIndex, part, what);
        return used;
    }

    /// <inheritdoc cref="InRange(long, long, long, string, int?, string?)"/>
    public double InRange(double value, double min, double max, string what, int? slideIndex = null, string? part = null)
    {
        if (value >= min && value <= max) return value;
        double used = double.IsNaN(value) ? min : Math.Clamp(value, min, max);
        WarnOnce(SlidesWarningFeatures.OutOfRange, SlidesWarningCode.DamagedContent,
            $"{what} is {value.ToString(System.Globalization.CultureInfo.InvariantCulture)}, outside {min.ToString(System.Globalization.CultureInfo.InvariantCulture)} to {max.ToString(System.Globalization.CultureInfo.InvariantCulture)}; {used.ToString(System.Globalization.CultureInfo.InvariantCulture)} is used (out of range).",
            slideIndex, part, what);
        return used;
    }

    /// <summary>The same check for static parsing helpers, against the load on this thread.</summary>
    public static long StoredInRange(long value, long min, long max, string what)
        => Current is ReadContext c ? c.InRange(value, min, max, what) : Math.Clamp(value, min, max);

    /// <inheritdoc cref="StoredInRange(long, long, long, string)"/>
    public static double StoredInRange(double value, double min, double max, string what)
        => Current is ReadContext c ? c.InRange(value, min, max, what) : double.IsNaN(value) ? min : Math.Clamp(value, min, max);

    /// <summary>A stored keyword this reader does not know: the default named by <paramref name="used"/> is used, and
    /// that is reported (<see cref="SlidesWarningFeatures.OutOfRange"/>). Call only when a value was present.</summary>
    public void UnknownValue(string value, string what, string used, int? slideIndex = null, string? part = null)
        => WarnOnce(SlidesWarningFeatures.OutOfRange, SlidesWarningCode.DamagedContent,
            $"{what} is \"{value}\", which is not a value it can have; {used} is used (out of range).", slideIndex, part, what + "=" + value);

    public SlidesSecurityLimitException Limit(SlidesLimit limit, long actual, long allowed, string? part = null)
        => new(limit, actual, allowed, part, Format);

    public SlidesFormatException Malformed(string message, string? part = null, Exception? inner = null)
        => new(message, Format, part, inner);
}
