using System;
using System.Text;

namespace Chuvadi.Mail.Mapi.Internal;

/// <summary>
/// Code-page numbers to encodings ("Code Page Identifiers"). Decoding never throws: bytes that do not decode
/// become U+FFFD in the returned string; the exact bytes stay available to the caller.
/// </summary>
internal static class CodePages
{
    // DecoderFallback.ReplacementFallback replaces with "?" (measured on .NET 10 for code page 932), which would make a
    // bad byte look like a real question mark. U+FFFD says plainly that a byte did not decode.
    private static readonly DecoderFallback Replacement = new DecoderReplacementFallback("\uFFFD");

    /// <summary>The encoding for <paramref name="codePage"/> with replacement fallbacks, or null if this platform
    /// has none (unknown number, or a code page .NET cannot decode).</summary>
    public static Encoding? TryGet(int codePage)
    {
        if (codePage <= 0 || codePage > 65535)
            return null;
        try
        {
            // Code pages the BCL decodes itself (UTF-8, UTF-16, ASCII, Latin-1, UTF-32, UTF-7) come from Encoding;
            // the Windows and ISO pages from the in-box CodePagesEncodingProvider (no package needed on .NET 10).
            Encoding? e = CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ReplacementFallback, Replacement);
            if (e is not null)
                return e;
            return Encoding.GetEncoding(codePage, EncoderFallback.ReplacementFallback, Replacement);
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
