using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.OpenType.Internal;

namespace Chuvadi.OpenType;

/// <summary>A table that the font lists but that could not be read in full (see <see cref="OpenTypeFont.Damage"/>).</summary>
/// <param name="Table">The table's tag.</param>
/// <param name="Reason">What is wrong with it, in words, with the offsets concerned.</param>
public readonly record struct TableDamage(Tag Table, string Reason);

/// <summary>
/// The structural checks behind <see cref="OpenTypeFont.Damage"/>: every offset and every array the table's headers and
/// lists give must lie inside the table. They don't look inside subtables.
/// </summary>
internal static class TableCheck
{
    // TRACE R-OT-0059
    /// <summary>Checks a 'GSUB' or 'GPOS' table; null when its structure lies inside it.</summary>
    internal static string? Layout(ReadOnlySpan<byte> s, bool gsub)
    {
        if (s.Length < 10)
        {
            return Text($"the table is {s.Length} bytes, shorter than its 10-byte header");
        }

        int major = BigEndian.U16(s, 0), minor = BigEndian.U16(s, 2);
        if (major != 1)
        {
            return Text($"its version is {major}.{minor}; only 1.x is read");
        }

        if (minor >= 1)
        {
            if (s.Length < 14)
            {
                return Text($"the table is {s.Length} bytes, shorter than its 14-byte version 1.1 header");
            }

            int variations = BigEndian.Offset32(s, 10);
            if (variations != 0 && !BigEndian.Has(s, variations, 8))
            {
                return Outside("the feature variations", variations, s.Length);
            }
        }

        return List(s, BigEndian.U16(s, 4), "script list", 6, static (t, at) => Script(t, at))
            ?? List(s, BigEndian.U16(s, 6), "feature list", 6, static (t, at) => Array(t, at + 2, 2, "feature", at))
            ?? Lookups(s, BigEndian.U16(s, 8), gsub);
    }

    // TRACE R-OT-0059
    /// <summary>Checks a 'GDEF' table; null when its header's offsets lie inside it.</summary>
    internal static string? Gdef(ReadOnlySpan<byte> s)
    {
        if (s.Length < 12)
        {
            return Text($"the table is {s.Length} bytes, shorter than its 12-byte header");
        }

        int minor = BigEndian.U16(s, 2);
        int header = minor >= 3 ? 18 : minor >= 2 ? 14 : 12;
        if (s.Length < header)
        {
            return Text($"the table is {s.Length} bytes, shorter than its {header}-byte version 1.{minor} header");
        }

        string[] names = { "glyph class definition", "attachment list", "ligature caret list", "mark attachment class definition", "mark glyph sets" };
        for (int k = 0; k < (minor >= 2 ? 5 : 4); k++)
        {
            int offset = BigEndian.U16(s, 4 + (2 * k));
            if (offset != 0 && !BigEndian.Has(s, offset, 2))
            {
                return Outside("the " + names[k], offset, s.Length);
            }
        }

        if (minor >= 3)
        {
            int store = BigEndian.Offset32(s, 14);
            if (store != 0 && !BigEndian.Has(s, store, 2))
            {
                return Outside("the item variation store", store, s.Length);
            }
        }

        return null;
    }

    // TRACE R-OT-0059
    /// <summary>Checks a 'cmap' table; null when every subtable lies inside it.</summary>
    internal static string? Cmap(ReadOnlySpan<byte> s)
    {
        if (s.Length < 4)
        {
            return Text($"the table is {s.Length} bytes, shorter than its 4-byte header");
        }

        int count = BigEndian.U16(s, 2);
        if (!BigEndian.Has(s, 4, 8 * count))
        {
            return Text($"its {count} encoding records run past the end of the table ({s.Length} bytes)");
        }

        for (int i = 0; i < count; i++)
        {
            int offset = BigEndian.Offset32(s, 4 + (8 * i) + 4);
            if (offset < 0 || !BigEndian.Has(s, offset, 2))
            {
                return Outside($"subtable {i}", offset, s.Length);
            }

            int format = BigEndian.U16(s, offset);
            long length = format switch
            {
                0 or 2 or 4 or 6 => BigEndian.U16(s, offset + 2),
                8 or 10 or 12 or 13 => BigEndian.U32(s, offset + 4),
                14 => BigEndian.U32(s, offset + 2),
                _ => 0,
            };

            if (length > 0 && offset + length > s.Length)
            {
                return Text($"subtable {i} (format {format}, at {offset}) gives a length of {length}, past the end of the table ({s.Length} bytes)");
            }
        }

        return null;
    }

    private delegate string? Check(ReadOnlySpan<byte> s, int at);

    private static string? List(ReadOnlySpan<byte> s, int offset, string name, int recordSize, Check each)
    {
        if (offset == 0)
        {
            return null;
        }

        if (!BigEndian.Has(s, offset, 2))
        {
            return Outside("the " + name, offset, s.Length);
        }

        int count = BigEndian.U16(s, offset);
        if (!BigEndian.Has(s, offset + 2, recordSize * count))
        {
            return Text($"the {name} at {offset} has {count} records, which run past the end of the table ({s.Length} bytes)");
        }

        for (int i = 0; i < count; i++)
        {
            int target = BigEndian.U16(s, offset + 2 + (recordSize * i) + recordSize - 2);
            if (!BigEndian.Has(s, offset + target, 4))
            {
                return Outside($"record {i} of the {name}", offset + target, s.Length);
            }

            if (each(s, offset + target) is string problem)
            {
                return problem;
            }
        }

        return null;
    }

    private static string? Script(ReadOnlySpan<byte> s, int at)
    {
        int defaultLanguage = BigEndian.U16(s, at);
        if (defaultLanguage != 0 && !BigEndian.Has(s, at + defaultLanguage, 6))
        {
            return Outside("a script's default language system", at + defaultLanguage, s.Length);
        }

        int count = BigEndian.U16(s, at + 2);
        if (!BigEndian.Has(s, at + 4, 6 * count))
        {
            return Text($"the script at {at} has {count} language systems, which run past the end of the table ({s.Length} bytes)");
        }

        for (int i = 0; i < count; i++)
        {
            int language = BigEndian.U16(s, at + 4 + (6 * i) + 4);
            if (!BigEndian.Has(s, at + language, 6))
            {
                return Outside("a language system", at + language, s.Length);
            }
        }

        return null;
    }

    private static string? Array(ReadOnlySpan<byte> s, int countAt, int itemSize, string name, int owner) =>
        BigEndian.Has(s, countAt + 2, itemSize * BigEndian.U16(s, countAt))
            ? null
            : Text($"the {name} at {owner} has {BigEndian.U16(s, countAt)} entries, which run past the end of the table ({s.Length} bytes)");

    private static string? Lookups(ReadOnlySpan<byte> s, int offset, bool gsub)
    {
        if (offset == 0)
        {
            return null;
        }

        if (!BigEndian.Has(s, offset, 2))
        {
            return Outside("the lookup list", offset, s.Length);
        }

        int count = BigEndian.U16(s, offset);
        if (!BigEndian.Has(s, offset + 2, 2 * count))
        {
            return Text($"the lookup list at {offset} has {count} lookups, which run past the end of the table ({s.Length} bytes)");
        }

        int extension = gsub ? 7 : 9;
        for (int i = 0; i < count; i++)
        {
            int lookup = offset + BigEndian.U16(s, offset + 2 + (2 * i));
            if (!BigEndian.Has(s, lookup, 6))
            {
                return Outside($"lookup {i}", lookup, s.Length);
            }

            int type = BigEndian.U16(s, lookup);
            int subtables = BigEndian.U16(s, lookup + 4);
            bool filter = (BigEndian.U16(s, lookup + 2) & 0x0010) != 0;
            if (!BigEndian.Has(s, lookup + 6, (2 * subtables) + (filter ? 2 : 0)))
            {
                return Text($"lookup {i} at {lookup} has {subtables} subtables, which run past the end of the table ({s.Length} bytes)");
            }

            for (int k = 0; k < subtables; k++)
            {
                int sub = lookup + BigEndian.U16(s, lookup + 6 + (2 * k));
                if (!BigEndian.Has(s, sub, 2))
                {
                    return Outside($"subtable {k} of lookup {i}", sub, s.Length);
                }

                if (type == extension)
                {
                    int target = BigEndian.Offset32(s, sub + 4);
                    if (!BigEndian.Has(s, sub, 8) || target < 0 || !BigEndian.Has(s, sub + target, 2))
                    {
                        return Outside($"the extension subtable {k} of lookup {i}", target < 0 ? target : sub + target, s.Length);
                    }
                }
            }
        }

        return null;
    }

    private static string Outside(string what, long at, int length) =>
        Text($"{what} at offset {at} lies outside the table ({length} bytes)");

    private static string Text(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
