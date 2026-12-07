namespace Chuvadi.Internal.Rtf;

/// <summary>
/// The RTF 1.9.1 font-table <c>\fcharsetN</c> to Windows code page mapping (spec page 19; the same table LibreOffice's
/// RTF reader uses). Decoding the bytes is the consumer's job, through <c>CodePagesEncodingProvider</c>.
/// </summary>
internal static class RtfCharsets
{
    /// <summary>
    /// The code page for an <c>\fcharset</c> value, or null when there is none: 1 (default: use the document's
    /// <c>\ansicpg</c>), 2 (Symbol: the bytes index the font's own glyphs) and any value not in the table.
    /// </summary>
    public static int? ToCodePage(int fcharset) => fcharset switch
    {
        0 => 1252,     // ANSI
        77 => 10000,   // Mac Roman
        78 => 10001,   // Mac Shift-JIS
        79 => 10003,   // Mac Hangul
        80 => 10008,   // Mac GB2312
        81 => 10002,   // Mac Big5
        83 => 10005,   // Mac Hebrew
        84 => 10004,   // Mac Arabic
        85 => 10006,   // Mac Greek
        86 => 10081,   // Mac Turkish
        87 => 10021,   // Mac Thai
        88 => 10029,   // Mac East Europe
        89 => 10007,   // Mac Russian
        128 => 932,    // Shift-JIS
        129 => 949,    // Hangul
        130 => 1361,   // Johab
        134 => 936,    // GB2312
        136 => 950,    // Big5
        161 => 1253,   // Greek
        162 => 1254,   // Turkish
        163 => 1258,   // Vietnamese
        177 => 1255,   // Hebrew
        178 => 1256,   // Arabic
        186 => 1257,   // Baltic
        204 => 1251,   // Russian
        222 => 874,    // Thai
        238 => 1250,   // Eastern European
        254 => 437,    // PC 437
        255 => 850,    // OEM
        _ => null,
    };

    /// <summary>The document character set's code page: <c>\ansi</c> 1252, <c>\mac</c> 10000, <c>\pc</c> 437, <c>\pca</c> 850; null for other words.</summary>
    public static int? FromCharacterSetWord(string word) => word switch
    {
        "ansi" => 1252,
        "mac" => 10000,
        "pc" => 437,
        "pca" => 850,
        _ => null,
    };
}
