using System;

namespace Chuvadi.Slides;

/// <summary>
/// The file cannot be read as a presentation: it is damaged, malformed, of another kind, or exceeds a limit. The base of
/// every exception a load throws for the file's content, so one <c>catch</c> covers "this file cannot be shown".
/// Failures inside the reader are reported as this type with the original error as <see cref="Exception.InnerException"/>;
/// argument mistakes keep their <see cref="ArgumentException"/> types, and cancellation, out of memory and
/// <see cref="InsufficientExecutionStackException"/> pass through unchanged.
/// </summary>
public class SlidesFormatException : Exception
{
    /// <summary>The format being read when the problem was found, when it was known.</summary>
    public SlidesFormat Format { get; }

    /// <summary>The part, stream or entry concerned, when there is one; otherwise null.</summary>
    public string? PartName { get; }

    public SlidesFormatException(string message) : base(message) { }

    public SlidesFormatException(string message, Exception? innerException) : base(message, innerException) { }

    public SlidesFormatException(string message, SlidesFormat format, string? partName = null, Exception? innerException = null)
        : base(message, innerException)
    {
        Format = format;
        PartName = partName;
    }
}

/// <summary>
/// The file exceeds one of the limits in <see cref="SlidesReadOptions"/>: the signature of a decompression bomb,
/// pathological nesting, a key-derivation stall or a deck far larger than an attachment. Nothing is returned.
/// </summary>
public sealed class SlidesSecurityLimitException : SlidesFormatException
{
    /// <summary>The limit that was exceeded.</summary>
    public SlidesLimit Limit { get; }

    /// <summary>The value found in the file (a count, bytes, a ratio, a depth or a spin count).</summary>
    public long Actual { get; }

    /// <summary>The configured maximum.</summary>
    public long Allowed { get; }

    public SlidesSecurityLimitException(SlidesLimit limit, long actual, long allowed, string? partName = null,
        SlidesFormat format = SlidesFormat.Unknown)
        : base(BuildMessage(limit, actual, allowed, partName), format, partName)
    {
        Limit = limit;
        Actual = actual;
        Allowed = allowed;
    }

    private const string Trusted = " If the file comes from a trusted source, open it with SlidesReadOptions.ForTrustedInput().";

    private static string BuildMessage(SlidesLimit limit, long actual, long allowed, string? partName)
    {
        string where = partName is null ? "" : $" in '{partName}'";
        // r6 (D-662): every number in a limit message is written in the invariant culture, so the text does not depend on
        // the machine.
        FormattableString message = limit switch
        {
            SlidesLimit.InputBytes => $"The input is {Internal.Plural.Count(actual, "byte", "bytes")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.Entries => $"The package has {Internal.Plural.Count(actual, "zip entry", "zip entries")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.TotalUncompressedBytes => $"The package would decompress to {Internal.Plural.Count(actual, "byte", "bytes")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.CompressionRatio => $"Entry{where} has a compression ratio of {actual:N0}:1; the limit is {allowed:N0}:1 (possible decompression bomb).{Trusted}",
            SlidesLimit.PartBytes => $"Part{where} decompresses to more than {Internal.Plural.Count(allowed, "byte", "bytes")}.{Trusted}",
            SlidesLimit.ImageBytes => $"Picture{where} is more than {Internal.Plural.Count(allowed, "byte", "bytes")}.{Trusted}",
            SlidesLimit.XmlDepth => $"XML nesting depth {actual:N0}{where} exceeds the limit of {allowed:N0}.",
            SlidesLimit.Elements => $"The file has more than {Internal.Plural.Count(allowed, "XML element", "XML elements")} (the limit was passed{where}).{Trusted}",
            SlidesLimit.Slides => $"The presentation has {Internal.Plural.Count(actual, "slide", "slides")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.ShapesPerSlide => $"A slide{where} draws more than {Internal.Plural.Count(allowed, "shape", "shapes")}.{Trusted}",
            SlidesLimit.GroupDepth => $"Groups{where} are nested {actual:N0} deep; the limit is {allowed:N0}.",
            SlidesLimit.TableCells => $"A table{where} has {Internal.Plural.Count(actual, "cell", "cells")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.TextChars => $"The presentation has more than {Internal.Plural.Count(allowed, "character", "characters")} of text.{Trusted}",
            SlidesLimit.GeometryCommands => $"A shape outline{where} has more than {Internal.Plural.Count(allowed, "path command", "path commands")}.",
            SlidesLimit.FormulaSteps => $"A shape outline{where} needs more than {Internal.Plural.Count(allowed, "formula evaluation", "formula evaluations")}.",
            SlidesLimit.StyleChainDepth => $"A style chain{where} is {actual:N0} long; the limit is {allowed:N0}.",
            SlidesLimit.SpinCount => $"The password-protected file declares a key-derivation spin count of {actual:N0}; the limit is {allowed:N0}.",
            SlidesLimit.Records => $"The file has more than {Internal.Plural.Count(allowed, "record", "records")}.{Trusted}",
            SlidesLimit.RecordDepth => $"Records{where} are nested {actual:N0} deep; the limit is {allowed:N0}.",
            SlidesLimit.PersistObjects => $"The file declares {Internal.Plural.Count(actual, "persist object", "persist objects")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.EditChain => $"The file has a chain of {Internal.Plural.Count(actual, "saved edit", "saved edits")}; the limit is {allowed:N0}.{Trusted}",
            SlidesLimit.BlipBytes => $"A picture{where} decompresses to more than {Internal.Plural.Count(allowed, "byte", "bytes")}.{Trusted}",
            _ => $"The file exceeds a limit ({limit}): {actual:N0} > {allowed:N0}{where}.",
        };
        return FormattableString.Invariant(message);
    }
}

/// <summary>
/// The file is password-protected and no password was given (<see cref="WrongPassword"/> false), or the password given
/// is wrong (true).
/// </summary>
public sealed class SlidesPasswordRequiredException : SlidesFormatException
{
    /// <summary>True when a password was given and it is wrong; false when none was given.</summary>
    public bool WrongPassword { get; }

    public SlidesPasswordRequiredException(string message, bool wrongPassword, Exception? innerException = null)
        : base(message, SlidesFormat.EncryptedPackage, null, innerException)
    {
        WrongPassword = wrongPassword;
    }
}

/// <summary>
/// The file is valid but of a kind this package does not read: a .ppt opened without Chuvadi.Slides.Legacy, a
/// PowerPoint 95 file, an older encryption, a password-protected OpenDocument file, or a document or workbook passed in
/// by mistake. The message says which, and names the package that reads it where there is one.
/// </summary>
public sealed class SlidesUnsupportedException : SlidesFormatException
{
    public SlidesUnsupportedException(string message, SlidesFormat format = SlidesFormat.Unknown)
        : base(message, format) { }
}
