using System;
using System.Collections.Generic;
using System.Text;
using Chuvadi.Layout.Model;

namespace Chuvadi.Layout.Import
{
    /// <summary>How plain text is laid out.</summary>
    public sealed class TextImportOptions
    {
        /// <summary>Font family. Default "Courier New" (resolved to Liberation Mono by the bundled pack, metric-compatible).</summary>
        public string FontFamily { get; set; } = "Courier New";

        public double FontSize { get; set; } = 10;

        /// <summary>Page size and margins. Null (default) uses the paper of <see cref="LayoutOptions.Culture"/>'s region (D-30: Letter or A4) with 1" margins.</summary>
        public PageGeometry? Page { get; set; }

        /// <summary>Tab interval in characters of the font's '0' advance. Default 8.</summary>
        public int TabSizeInCharacters { get; set; } = 8;

        /// <summary>
        /// Encoding to use when the bytes have no byte-order mark, for example a MIME charset (see
        /// <see cref="TextImporter.GetEncoding"/>). Null (default) detects: valid UTF-8 is read as UTF-8, anything else
        /// with <see cref="FallbackEncoding"/>. A byte-order mark always wins. Bytes the encoding cannot decode become
        /// U+FFFD and are reported by the <c>TextDecodingReplaced</c> warning; decoding never throws.
        /// </summary>
        public Encoding? Encoding { get; set; }

        /// <summary>
        /// Encoding for text that has no byte-order mark, no <see cref="Encoding"/> and is not valid UTF-8. Null
        /// (default) is windows-1252, as the HTML and plain-text readers of Chuvadi.Markup use. Set
        /// <see cref="System.Text.Encoding.Latin1"/> for the 0.3.1 behaviour. Reported by the
        /// <c>TextDecodedWithFallback</c> warning.
        /// </summary>
        public Encoding? FallbackEncoding { get; set; }

        /// <summary>Form feed (U+000C) starts a new page. Default true.</summary>
        public bool FormFeedIsPageBreak { get; set; } = true;
    }

    /// <summary>Where the encoding of decoded text came from (<see cref="TextDecodingInfo.Source"/>).</summary>
    public enum TextDecodingSource
    {
        /// <summary>A byte-order mark (UTF-8, UTF-16 LE or BE, UTF-32 LE or BE).</summary>
        Bom,

        /// <summary>The caller's encoding (<see cref="TextImportOptions.Encoding"/>).</summary>
        Caller,

        /// <summary>The bytes are valid UTF-8.</summary>
        Utf8Check,

        /// <summary>None of the above: the fallback encoding (<see cref="TextImportOptions.FallbackEncoding"/>).</summary>
        Fallback,
    }

    /// <summary>How text bytes were decoded.</summary>
    /// <param name="Encoding">The encoding used (its <see cref="System.Text.Encoding.WebName"/> names it).</param>
    /// <param name="Source">Why that encoding was chosen.</param>
    /// <param name="BomLength">Bytes of byte-order mark skipped (0 when there was none).</param>
    /// <param name="ReplacementCount">Invalid byte sequences replaced by U+FFFD.</param>
    public sealed record TextDecodingInfo(Encoding Encoding, TextDecodingSource Source, int BomLength, int ReplacementCount);

    /// <summary>Plain text to <see cref="FlowDocument"/>: one paragraph per line, single spacing, no space between lines.</summary>
    public static class TextImporter
    {
        /// <summary>
        /// Decodes text bytes: a byte-order mark (UTF-8, UTF-16 LE/BE, UTF-32 LE/BE) wins; otherwise
        /// <paramref name="encoding"/> when given; otherwise UTF-8 when the bytes are valid UTF-8; otherwise windows-1252.
        /// Never throws on bad bytes: they become U+FFFD.
        /// </summary>
        public static string Decode(ReadOnlySpan<byte> bytes, Encoding? encoding = null) => DecodeWithInfo(bytes, encoding, null, out _);

        /// <summary>
        /// Decodes as <see cref="Decode(ReadOnlySpan{byte}, Encoding?)"/>, with <paramref name="fallbackEncoding"/> (null
        /// = windows-1252) for text that is not valid UTF-8, and reports how in <paramref name="info"/>.
        /// </summary>
        public static string DecodeWithInfo(ReadOnlySpan<byte> bytes, Encoding? encoding, Encoding? fallbackEncoding, out TextDecodingInfo info)
        {
            Encoding fallback = fallbackEncoding ?? Chuvadi.Internal.Text.TextEncodingDetector.Windows1252;
            Chuvadi.Internal.Text.EncodingDetection d = Chuvadi.Internal.Text.TextEncodingDetector.Detect(bytes, encoding, fallback);
            string text = Chuvadi.Internal.Text.TextEncodingDetector.Decode(bytes, d.Encoding, d.BomLength, out int replaced);
            TextDecodingSource source = d.Source switch
            {
                Chuvadi.Internal.Text.EncodingSource.Bom => TextDecodingSource.Bom,
                Chuvadi.Internal.Text.EncodingSource.Caller => TextDecodingSource.Caller,
                Chuvadi.Internal.Text.EncodingSource.Utf8Check => TextDecodingSource.Utf8Check,
                _ => TextDecodingSource.Fallback,
            };
            info = new TextDecodingInfo(d.Encoding, source, d.BomLength, replaced);
            return text;
        }

        /// <summary>
        /// The encoding for a charset label (a MIME <c>charset=</c> value or an HTML label, case-insensitive, as in the
        /// WHATWG Encoding standard), for example "utf-8", "windows-1251", "shift_jis", "gb2312", "big5" or "koi8-r";
        /// null for an unknown label. Works without registering a code-page provider. The encodings returned replace
        /// bad bytes with U+FFFD.
        /// </summary>
        public static Encoding? GetEncoding(string label)
        {
            ArgumentNullException.ThrowIfNull(label);
            return Chuvadi.Internal.Text.TextEncodingDetector.GetEncoding(label);
        }

        /// <summary>The warnings a text decoding gives: the fallback encoding used, and bad bytes replaced.</summary>
        internal static IEnumerable<LayoutWarning> Warnings(TextDecodingInfo info)
        {
            if (info.Source == TextDecodingSource.Fallback)
            {
                yield return new LayoutWarning(Engine.LayoutWarningCodes.TextDecodedWithFallback, LayoutWarningSeverity.Info,
                    $"The text has no byte order mark and is not UTF-8; it was read as {info.Encoding.WebName}. Set TextImportOptions.Encoding when the encoding is known.");
            }
            if (info.ReplacementCount > 0)
            {
                yield return new LayoutWarning(Engine.LayoutWarningCodes.TextDecodingReplaced, LayoutWarningSeverity.ContentLoss,
                    $"{info.ReplacementCount} invalid byte sequence(s) for {info.Encoding.WebName} were replaced with U+FFFD.");
            }
        }

        /// <summary>Builds the flow document. <paramref name="defaultTabStop"/> is in points.</summary>
        public static FlowDocument ToFlowDocument(string text, TextImportOptions options, double defaultTabStop)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(options);
            FlowDocument doc = new FlowDocument { DefaultTabStop = defaultTabStop };
            FlowSection section = new FlowSection { Page = options.Page ?? PageGeometry.A4 };
            doc.Sections.Add(section);
            CharacterFormat cf = new CharacterFormat
            {
                FontFamily = options.FontFamily,
                FontSize = options.FontSize,
                GenericFamily = Fonts.GenericFontFamily.Monospace,
            };
            ParagraphFormat pf = new ParagraphFormat { WidowControl = false };
            int start = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                bool end = i == text.Length;
                char c = end ? '\0' : text[i];
                if (!end && c != '\n' && c != '\r')
                {
                    continue;
                }
                string line = text.Substring(start, i - start);
                if (!options.FormFeedIsPageBreak)
                {
                    line = line.Replace('\f', ' ');
                }
                FlowParagraph p = new FlowParagraph { Format = pf, MarkFormat = cf };
                if (line.Length > 0)
                {
                    p.Inlines.Add(new TextRun(line, cf));
                }
                if (!(end && line.Length == 0 && section.Blocks.Count > 0))
                {
                    section.Blocks.Add(p);
                }
                if (!end && c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
                start = i + 1;
            }
            return doc;
        }
    }
}
