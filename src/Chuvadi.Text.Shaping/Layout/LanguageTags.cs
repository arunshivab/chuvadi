using System;
using Chuvadi.OpenType;

namespace Chuvadi.Text.Shaping.Layout;

/// <summary>BCP 47 language tags to OpenType language systems (R-TS-0059), over the generated LanguageTags.g.cs.</summary>
internal static partial class LanguageTags
{
    // TRACE R-TS-0059
    internal static Language FromBcp47(string? tag)
    {
        if (string.IsNullOrEmpty(tag))
        {
            return Language.Default;
        }

        ReadOnlySpan<char> rest = tag.AsSpan().Trim();
        ReadOnlySpan<char> language = NextSubtag(ref rest);

        // An extended language subtag (three letters right after a two- or three-letter primary subtag) names the
        // language itself: "zh-yue" is Cantonese (RFC 5646 section 2.2.2).
        ReadOnlySpan<char> afterPrimary = rest;
        ReadOnlySpan<char> second = NextSubtag(ref afterPrimary);
        if (language.Length is 2 or 3 && second.Length == 3 && IsLetters(second))
        {
            language = second;
        }

        if (language.Length is not (2 or 3) || !IsLetters(language))
        {
            // Private use (x-...), grandfathered (i-...) and four- to eight-letter primary subtags.
            return Language.Default;
        }

        uint code = Pack(language);
        if (language.Length == 2)
        {
            int k = Iso6391Codes.BinarySearch(code);
            if (k < 0)
            {
                return Language.Default;
            }

            code = Iso6391To3[k];
        }

        int i = Iso6393Codes.BinarySearch(code);
        return i < 0 ? Language.Default : new Language(new Tag(OpenTypeTags[i]));
    }

    private static ReadOnlySpan<char> NextSubtag(ref ReadOnlySpan<char> rest)
    {
        int end = rest.IndexOfAny('-', '_');
        ReadOnlySpan<char> subtag = end < 0 ? rest : rest.Slice(0, end);
        rest = end < 0 ? ReadOnlySpan<char>.Empty : rest.Slice(end + 1);
        return subtag;
    }

    private static bool IsLetters(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static uint Pack(ReadOnlySpan<char> s)
    {
        uint v = 0;
        foreach (char c in s)
        {
            v = (v << 8) | char.ToLowerInvariant(c);
        }

        return v;
    }
}
