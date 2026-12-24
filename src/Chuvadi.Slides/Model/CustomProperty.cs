using System;

namespace Chuvadi.Slides;

// 1.2.0 (Rule 5 approved, D-529). 

/// <summary>The kind of a <see cref="CustomProperty"/>'s value.</summary>
public enum CustomPropertyType
{
    /// <summary>Text: <see cref="CustomProperty.Value"/> is a <see cref="string"/>.</summary>
    Text,
    /// <summary>A whole number: <see cref="CustomProperty.Value"/> is a <see cref="long"/> (null when it does not fit).</summary>
    Integer,
    /// <summary>A real number: <see cref="CustomProperty.Value"/> is a <see cref="double"/>.</summary>
    Real,
    /// <summary>Yes or no: <see cref="CustomProperty.Value"/> is a <see cref="bool"/>.</summary>
    Boolean,
    /// <summary>A date or time: <see cref="CustomProperty.Value"/> is a <see cref="DateTimeOffset"/> when the file gives a
    /// zone, otherwise a <see cref="DateTime"/> of unspecified kind.</summary>
    DateTime,
    /// <summary>A length of time (.odp <c>time</c>): <see cref="CustomProperty.Value"/> is a <see cref="TimeSpan"/>.</summary>
    Duration,
    /// <summary>Bytes: <see cref="CustomProperty.Value"/> is a <see cref="ReadOnlyMemory{T}"/> of <see cref="byte"/>.</summary>
    Binary,
    /// <summary>A type this library does not map; <see cref="CustomProperty.Value"/> is null and the stored text is kept.</summary>
    Other,
}

/// <summary>
/// A user-defined document property, exactly as stored. <see cref="Value"/> is the parsed value (null when it cannot be
/// parsed; a warning says so); <see cref="StoredType"/> names the type as the file does (such as "lpwstr" or "float");
/// <see cref="StoredText"/> is the value's text as stored, for formats that store text.
/// </summary>
/// <param name="Name">The name as stored; null when the file gives none (.pptx allows that).</param>
/// <param name="Type">The kind of value.</param>
/// <param name="Value">The parsed value, or null.</param>
/// <param name="StoredType">The type as the file names it, or null when the format's default applies (.odp "string").</param>
/// <param name="StoredText">The value's text exactly as stored, or null for binary formats.</param>
public sealed record CustomProperty(string? Name, CustomPropertyType Type, object? Value, string? StoredType, string? StoredText)
{
    /// <summary>Where the value is linked from (.pptx <c>linkTarget</c>: a bookmark, table or named cell), as stored, or null.</summary>
    public string? LinkTarget { get; init; }
}
