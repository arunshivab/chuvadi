namespace Chuvadi.OpenType.Tables;

/// <summary>
/// The CFF Standard Encoding: character code to string id (SID), from Adobe Technical Note #5176, Appendix B. Every
/// code with a glyph has the next SID in turn: codes 32 to 126 have SIDs 1 to 95, and the codes listed in
/// <see cref="Upper"/> have SIDs 96 to 149 in that order. Every other code has SID 0 (.notdef).
/// </summary>
internal static class StandardEncoding
{
    // TRACE R-OT-0067
    private static readonly byte[] Upper =
    {
        161, 162, 163, 164, 165, 166, 167, 168, 169, 170, 171, 172, 173, 174, 175,
        177, 178, 179, 180,
        182, 183, 184, 185, 186, 187, 188, 189,
        191,
        193, 194, 195, 196, 197, 198, 199, 200,
        202, 203,
        205, 206, 207, 208,
        225,
        227,
        232, 233, 234, 235,
        241,
        245,
        248, 249, 250, 251,
    };

    /// <summary>The SID for a code from 0 to 255, or 0 when the encoding has no glyph there.</summary>
    internal static int Sid(int code)
    {
        if (code >= 32 && code <= 126)
        {
            return code - 31;
        }

        int i = System.Array.IndexOf(Upper, (byte)code);
        return code >= 161 && i >= 0 ? 96 + i : 0;
    }
}
