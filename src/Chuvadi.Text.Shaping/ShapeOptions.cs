using System;
using System.Collections.Generic;
using System.Threading;

namespace Chuvadi.Text.Shaping;

/// <summary>What to shape the text as: script, language system, direction and feature settings.</summary>
/// <remarks>
/// Features the script requires are always applied. <see cref="Features"/> are
/// settings layered over the default features; a setting with value 0 turns a
/// default feature off. With <see cref="UseDefaultFeatures"/> false, only the
/// script-required features and the listed settings apply.
/// The default features are the contract's list (ccmp, locl, calt, liga, cpsp, kern, mark, mkmk; P4 a, D-188). The
/// registry's required and on-by-default features (rvrn, rlig, rclt, curs, dist, abvm, blwm) and the automatic fraction
/// around U+2044 (frac, numr, dnom) always apply unless a setting with value 0 turns them off (E5, E7, D-319).
/// </remarks>
public sealed class ShapeOptions
{
    /// <summary>
    /// Gets a shared instance: the script taken from the text (<see cref="Script.Detect"/>), default language system,
    /// left to right, default features.
    /// </summary>
    public static ShapeOptions Default { get; } = new ShapeOptions();

    /// <summary>
    /// Gets or inits the script. Default: <see cref="Script.Detect"/>, the script of the run's first character that has
    /// one (not Common, Inherited or Unknown), or Latin when it has none.
    /// </summary>
    public Script Script { get; init; } = Script.Detect;

    /// <summary>Gets or inits the language system. Default: <see cref="Language.Default"/>.</summary>
    public Language Language { get; init; } = Language.Default;

    /// <summary>Gets or inits the direction. Default: left to right.</summary>
    public TextDirection Direction { get; init; } = TextDirection.LeftToRight;

    /// <summary>Gets or inits the feature settings, applied in order (a later setting for the same tag and range wins).</summary>
    public IReadOnlyList<Feature> Features { get; init; } = Array.Empty<Feature>();

    /// <summary>Gets or inits whether the default features apply. Default: true.</summary>
    public bool UseDefaultFeatures { get; init; } = true;

    /// <summary>Gets or inits the limits against hostile fonts. Default: <see cref="ShapingLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public ShapingLimits Limits
    {
        get => _limits;
        init => _limits = value ?? throw new ArgumentNullException(nameof(value));
    }

    private readonly ShapingLimits _limits = ShapingLimits.Default;

    // Copies of these options with a detected script, made once per script (R-TS-0061); copy-on-write, so readers never lock.
    private (Script Script, ShapeOptions Options)[] _detected = Array.Empty<(Script, ShapeOptions)>();

    /// <summary>These options with <see cref="Script"/> set to a detected script; cached, so a call allocates only once per script.</summary>
    internal ShapeOptions WithDetectedScript(Script script)
    {
        while (true)
        {
            (Script Script, ShapeOptions Options)[] current = Volatile.Read(ref _detected);
            foreach ((Script s, ShapeOptions o) in current)
            {
                if (s == script)
                {
                    return o;
                }
            }

            ShapeOptions copy = new ShapeOptions
            {
                Script = script,
                Language = Language,
                Direction = Direction,
                Features = Features,
                UseDefaultFeatures = UseDefaultFeatures,
                Limits = Limits,
            };
            (Script Script, ShapeOptions Options)[] next = new (Script, ShapeOptions)[current.Length + 1];
            current.CopyTo(next, 0);
            next[current.Length] = (script, copy);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _detected, next, current), current))
            {
                return copy;
            }
        }
    }
}
