// Bench's black-box regression pack (D-520): every row of the Bench statements with its exact input, font, script,
// features and expected output, re-run here against Chuvadi.Text.Shaping. The pack's own runner uses the oracle; this
// one reads only the rows and the font hashes from regression-rows.json.
//
//   --regression <folder with regression-rows.json> [--mods <folder with the test-only copies, <name>.ttf>]
//
// Fonts are found by their source file name in the pack's fonts/ and oldtags/fonts/ folders and checked against the
// recorded SHA-256. Rows on a test-only copy are skipped when --mods isn't given or the copy is missing; rows in the
// 'names' format (glyph names, which Chuvadi.OpenType doesn't read) are skipped. Both are counted in the report.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Chuvadi.OpenType;

namespace Chuvadi.Text.Shaping.Gate;

internal static class Regression
{
    internal static bool Run(string packFolder, string? modsFolder, string shapingPack, int maxDiffs, StringBuilder report)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(packFolder, "regression-rows.json")));
        JsonElement root = doc.RootElement;
        Dictionary<string, ShapingFont?> fonts = new Dictionary<string, ShapingFont?>(StringComparer.Ordinal);
        List<string> problems = new List<string>();
        foreach (JsonProperty f in root.GetProperty("fonts").EnumerateObject())
        {
            string source = f.Value.GetProperty("source").GetString()!;
            string? path = new[] { Path.Combine(shapingPack, "fonts", source), Path.Combine(shapingPack, "oldtags", "fonts", source) }.FirstOrDefault(File.Exists);
            if (path is null)
            {
                problems.Add($"font {f.Name}: {source} not found in the pack");
                fonts[f.Name] = null;
                continue;
            }

            byte[] bytes = File.ReadAllBytes(path);
            string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (sha != f.Value.GetProperty("source_sha256").GetString())
            {
                problems.Add($"font {f.Name}: {source} SHA-256 {sha} differs from the pack's");
                fonts[f.Name] = null;
                continue;
            }

            fonts[f.Name] = ShapingFont.Get(OpenTypeFont.Load(bytes));
        }

        int total = 0, ran = 0, matched = 0;
        Dictionary<string, int> skipped = new Dictionary<string, int>(StringComparer.Ordinal);
        SortedDictionary<string, (int Ran, int Match)> byStatement = new SortedDictionary<string, (int, int)>(StringComparer.Ordinal);
        List<string> diffs = new List<string>();
        GlyphBuffer buffer = new GlyphBuffer();
        foreach (JsonElement row in root.GetProperty("rows").EnumerateArray())
        {
            total++;
            string id = row.GetProperty("id").GetString()!;
            string statement = row.GetProperty("statement").GetString()!;
            string fontKey = row.GetProperty("font").GetString()!;
            bool names = row.GetProperty("format").GetString() == "names";

            ShapingFont? font;
            if (fontKey.StartsWith("mod:", StringComparison.Ordinal))
            {
                string? modPath = modsFolder is null ? null : Path.Combine(modsFolder, fontKey.Substring(4) + ".ttf");
                if (modPath is null || !File.Exists(modPath))
                {
                    Skip(skipped, "test-only copy not given");
                    continue;
                }

                if (!fonts.TryGetValue(fontKey, out font))
                {
                    font = fonts[fontKey] = ShapingFont.Get(OpenTypeFont.Load(File.ReadAllBytes(modPath)));
                }
            }
            else if (!fonts.TryGetValue(fontKey, out font) || font is null)
            {
                Skip(skipped, "font missing");
                continue;
            }

            string script = row.GetProperty("script").GetString() ?? string.Empty;
            List<Feature> features = new List<Feature>();
            bool d68 = row.GetProperty("features").GetString() == "D-68";
            if (d68)
            {
                features.Add(Feature.Create("cpsp", 0));
                if (row.TryGetProperty("features_off", out JsonElement off) && off.ValueKind == JsonValueKind.Array)
                {
                    features.AddRange(off.EnumerateArray().Select(t => Feature.Create(t.GetString()!, 0)));
                }
            }

            // A row may name a BCP 47 language (pack v8 on, statement 21), set on the buffer as the oracle did; with none,
            // the default language.
            string? language = row.TryGetProperty("language", out JsonElement lang) && lang.ValueKind == JsonValueKind.String ? lang.GetString() : null;
            ShapeOptions options = new ShapeOptions
            {
                Script = script.Length == 0 ? Script.Detect : Script.Parse(script),
                Language = string.IsNullOrEmpty(language) ? Language.Default : Language.FromBcp47(language),
                Features = features,
            };
            string text = string.Concat(row.GetProperty("input").GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(h => char.ConvertFromUtf32(int.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture))));
            string actual;
            try
            {
                TextShaper.Shape(font!, text, options, buffer);
                StringBuilder sb = new StringBuilder();
                string[]? glyphNames = names ? GlyphNames(font!.Font) : null;
                for (int i = 0; i < buffer.Count; i++)
                {
                    sb.Append(i == 0 ? string.Empty : " ");
                    if (glyphNames is not null)
                    {
                        int gid = buffer.GlyphIds[i];
                        sb.Append(gid < glyphNames.Length ? glyphNames[gid] : "gid" + gid.ToString(CultureInfo.InvariantCulture))
                            .Append(CultureInfo.InvariantCulture, $"({buffer.XOffsets[i]},{buffer.YOffsets[i]})");
                    }
                    else
                    {
                        sb.Append(CultureInfo.InvariantCulture,
                            $"{buffer.GlyphIds[i]}:{buffer.Clusters[i]}:{buffer.XAdvances[i]}:{buffer.XOffsets[i]}:{buffer.YOffsets[i]}");
                    }
                }

                actual = sb.ToString();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                actual = ex.GetType().Name + ": " + ex.Message;
            }

            ran++;
            string expected = row.GetProperty("expected").GetString()!;
            bool ok = actual == expected;
            matched += ok ? 1 : 0;
            (int r, int m) = byStatement.TryGetValue(statement, out var s) ? s : (0, 0);
            byStatement[statement] = (r + 1, m + (ok ? 1 : 0));
            if (!ok && diffs.Count < maxDiffs)
            {
                diffs.Add($"  {id} {statement} {row.GetProperty("section").GetString()} {row.GetProperty("row").GetString()} {fontKey} {script}{(string.IsNullOrEmpty(language) ? string.Empty : " " + language)} [{row.GetProperty("input").GetString()}]\n    expected {expected}\n    actual   {actual}");
            }
        }

        report.AppendLine();
        report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"Bench regression pack: {matched} of {ran} rows match ({total} rows, {total - ran} skipped)."));
        foreach (string p in problems)
        {
            report.AppendLine("  setup: " + p);
        }

        foreach ((string st, (int r, int m)) in byStatement)
        {
            report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  {st,-4} {m,4} / {r,4}"));
        }

        foreach ((string reason, int n) in skipped)
        {
            report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"  skipped: {n} rows, {reason}"));
        }

        foreach (string d in diffs)
        {
            report.AppendLine(d);
        }

        return problems.Count == 0 && matched == ran;
    }

    /// <summary>
    /// Glyph names from a version 2.0 'post' table, for the rows given as names. Of the 258 standard Macintosh names
    /// only the ones the rows use are spelled out (0 .notdef, 3 space); any other shows as "#std" and its index, so a
    /// row that needs it fails visibly rather than matching by chance.
    /// </summary>
    private static string[] GlyphNames(OpenTypeFont font)
    {
        ReadOnlySpan<byte> post = font.GetTableData(Tag.Parse("post")).Span;
        string[] result = new string[font.GlyphCount];
        if (post.Length < 34 || post[0] != 0 || post[1] != 2 || post[2] != 0 || post[3] != 0)
        {
            return result.Select((_, i) => "gid" + i.ToString(CultureInfo.InvariantCulture)).ToArray();
        }

        int count = (post[32] << 8) | post[33];
        int at = 34 + (2 * count);
        List<string> custom = new List<string>();
        while (at < post.Length)
        {
            int len = post[at];
            custom.Add(Encoding.ASCII.GetString(post.Slice(at + 1, Math.Min(len, post.Length - at - 1))));
            at += 1 + len;
        }

        for (int g = 0; g < Math.Min(count, result.Length); g++)
        {
            int index = (post[34 + (2 * g)] << 8) | post[35 + (2 * g)];
            result[g] = index >= 258 ? (index - 258 < custom.Count ? custom[index - 258] : "?")
                : index == 0 ? ".notdef" : index == 3 ? "space" : "#std" + index.ToString(CultureInfo.InvariantCulture);
        }

        return result;
    }

    private static void Skip(Dictionary<string, int> skipped, string reason) =>
        skipped[reason] = skipped.TryGetValue(reason, out int n) ? n + 1 : 1;
}
