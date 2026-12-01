using System;

namespace Chuvadi.Docs.Internal;

/// <summary>
/// The characters a Word document can hold (D-02, D-429 Q16). Text is stored exactly as the caller sets it. U+000B
/// (vertical tab, Word's manual line break when pasted) is kept and written as <c>w:br</c>, Word's own form for it, since
/// XML 1.0 cannot hold the raw character. Any other character XML 1.0 cannot hold (the other C0 controls, an unpaired
/// surrogate, U+FFFE and U+FFFF) is refused at once with an <see cref="ArgumentException"/> naming the character and
/// its position, so nothing is dropped or replaced and the save never fails later for it.
/// </summary>
internal static class XmlChars
{
    /// <summary>
    /// Returns <paramref name="value"/> unchanged, or throws for the first character a document cannot hold. With
    /// <paramref name="allowVerticalTab"/> false (attributes and field instructions, which have no line-break form),
    /// U+000B is refused too.
    /// </summary>
    public static string? Check(string? value, string paramName, bool allowVerticalTab = true)
    {
        if (value is null) return null;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c >= 0x20 && c < 0xD800) continue; // the common case
            if (c is '\t' or '\n' or '\r' || (c == '\v' && allowVerticalTab)) continue;
            if (c < 0x20)
                throw new ArgumentException($"{paramName} contains the control character U+{(int)c:X4} at index {i}. A Word document cannot hold it (XML 1.0); "
                    + (allowVerticalTab
                        ? "below U+0020 only tab, line feed, carriage return and U+000B (written as a line break) are allowed."
                        : "below U+0020 only tab, line feed and carriage return are allowed here."), paramName);
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; continue; }
                throw new ArgumentException($"{paramName} contains an unpaired surrogate U+{(int)c:X4} at index {i}. A Word document cannot hold it (XML 1.0).", paramName);
            }
            if (char.IsLowSurrogate(c))
                throw new ArgumentException($"{paramName} contains an unpaired surrogate U+{(int)c:X4} at index {i}. A Word document cannot hold it (XML 1.0).", paramName);
            if (c is '\uFFFE' or '\uFFFF')
                throw new ArgumentException($"{paramName} contains the noncharacter U+{(int)c:X4} at index {i}. A Word document cannot hold it (XML 1.0).", paramName);
        }
        return value;
    }
}
