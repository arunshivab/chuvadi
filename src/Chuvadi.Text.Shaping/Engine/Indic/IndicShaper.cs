using System;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Layout;
using Chuvadi.OpenType.Tables;

namespace Chuvadi.Text.Shaping.Engine.Indic;

/// <summary>
/// The Indic engine for Devanagari, Gujarati, Gurmukhi, Bengali and Odia (phase 2, D-386): syllables, base and reph,
/// initial reordering, the GSUB stages with final reordering between the basic and presentation forms, then GPOS as
/// on the default path. Built from the Microsoft script development specs and the black-box statement
/// (docs/Chuvadi.Text.Shaping/inputs/phase2-blackbox-statement.md, phase2-blackbox-statement-3.md); see R-TS-0043 to
/// R-TS-0060.
/// </summary>
internal static class IndicShaper
{
    private const byte KindOther = 0;
    private const byte KindConsonant = 1;
    private const byte KindVowel = 2;
    private const byte KindStandalone = 3;
    private const byte KindBroken = 4;

    [ThreadStatic]
    private static GlyphRun? _cachedRun;

    [ThreadStatic]
    private static LookupApplier? _cachedApplier;

    [ThreadStatic]
    private static GlyphInfo[]? _scratch;

    [ThreadStatic]
    private static bool[]? _hasReph;

    [ThreadStatic]
    private static bool[]? _wordStart;


    // TRACE R-TS-0052
    internal static void Shape(ShapingFont font, ReadOnlySpan<char> text, int start, int length, ShapeOptions options, GlyphBuffer output)
    {
        OpenTypeFont f = font.Font;
        ShapePlan plan = font.GetPlan(options);
        IndicPlan indic = plan.Indic!;
        GlyphRun run = _cachedRun ??= new GlyphRun();
        run.Clear();

        DefaultShaper.Prepare(f, text, start, start + length, plan, run, output);
        SplitMatras(f, run);
        Classify(indic.Script, run);
        int syllables = Analyse(f, indic, run);

        LookupApplier applier = _cachedApplier ??= new LookupApplier();
        applier.Reset(run, f, options.Limits);

        // TRACE R-TS-0065
        // Substitution looks past a ZWJ (statement 4 H1 2, 9, 12), but no ligature reaches across halant + ZWJ: the
        // consonant after it takes no subjoined form and forms no conjunct (H1 6, 10, 11; statement 3 G8 2, 5).
        applier.LookPastZwj = true;
        applier.NoLigatureLookPastMask = IndicPlan.HalantZwjBit;

        // TRACE R-TS-0076
        // A ZWJ stops the 'mark' feature's attachments, outside Devanagari (statement 7 K2).
        applier.ZwjStopsMarkLookups = plan.ZwjStopsMarkLookups;
        applier.ZwnjContextLookups = plan.ZwnjContextLookups;

        // TRACE R-TS-0103
        // TRACE R-TS-0137
        // TRACE R-TS-0138
        // Marks keep their advances in the Indic engine, for the font's own positioning ('dist') to adjust, but only
        // when the font's GSUB declares the script (by its new or old tag; GPOS doesn't count); otherwise they end at 0
        // as in the default engine (statement 15 row 10, Bench's S18; statement 19).
        applier.ZeroMarkAdvances = !indic.FontDeclaresScript;
        if (f.Gsub is LayoutTable gsub)
        {
            LookupDigest digest = font.GsubDigest!;

            // TRACE R-TS-0125
            // The first stage (rvrn, ccmp, locl) also matches inside one syllable, but its ligatures look past a ZWJ
            // (statement 12 Q5 feature table, controls 5, 6).
            applier.WithinSyllable = true;
            Apply(applier, gsub, indic.FirstStage, digest);
            applier.LigatureStopsAtZwj = true;

            // TRACE R-TS-0073
            // The basic and presentation forms apply to the syllable (MS-* "Shape glyph sequences": "to the cluster or a
            // relevant portion of the cluster", "to the entire cluster"): no lookup reaches into the syllable before or
            // after (statement 6 J3, J4 3, 4).
            applier.WithinSyllable = true;
            for (int k = 0; k < indic.BasicStages.Length; k++)
            {
                Apply(applier, gsub, indic.BasicStages[k], digest);
                if (k == indic.Script.PrefStage)
                {
                    KeepPrefGlyphs(f, indic.Script, run);
                }
            }

            FinalReordering(indic, run, syllables);
            Apply(applier, gsub, indic.Presentation, digest);
            applier.WithinSyllable = false;
            applier.LigatureStopsAtZwj = false;
            Apply(applier, gsub, indic.Discretionary, digest);
        }

        DefaultShaper.Finish(font, plan, applier, run, output);
    }

    private static void Apply(LookupApplier applier, LayoutTable gsub, PlannedLookup[] stage, LookupDigest digest)
    {
        if (stage.Length > 0)
        {
            applier.ApplyGsub(gsub, stage, digest);
        }
    }

    // TRACE R-TS-0050
    private static void SplitMatras(OpenTypeFont font, GlyphRun run)
    {
        GdefTable? gdef = font.Gdef;
        for (int i = 0; i < run.Count; i++)
        {
            if (!IndicScript.TrySplit(run[i].CodePoint, out int a, out int b))
            {
                continue;
            }

            run.Insert(i + 1, 1);
            run[i + 1] = run[i];
            Set(ref run[i], a);
            Set(ref run[i + 1], b);

            // TRACE R-TS-0088
            // Look at the first part again: Kannada U+0CCB is U+0CCA + U+0CD5, and U+0CCA splits in turn.
            i--;
        }

        void Set(ref GlyphInfo g, int cp)
        {
            g.CodePoint = cp;
            g.Glyph = font.CharacterMap.GetGlyph(cp);
            g.Class = gdef is null ? (byte)0 : (byte)gdef.GetGlyphClass(g.Glyph);
        }
    }

    private static void Classify(IndicScript script, GlyphRun run)
    {
        for (int i = 0; i < run.Count; i++)
        {
            run[i].IndicClass = script.ClassOf(run[i].CodePoint);
            run[i].IndicPosition = IndicPosition.End;
        }
    }

    private static bool IsConsonant(byte c) => c == IndicClass.Consonant || c == IndicClass.Ra;

    private static bool IsJoiner(byte c) => c == IndicClass.Zwj || c == IndicClass.Zwnj;

    private static bool IsMarkClass(byte c) => c == IndicClass.Matra || c == IndicClass.Nukta || c == IndicClass.Halant
        || c == IndicClass.SyllableModifier || c == IndicClass.Vedic || c == IndicClass.Anudatta;

    // TRACE R-TS-0046
    // TRACE R-TS-0056
    // TRACE R-TS-0060
    /// <summary>Finds the next syllable starting at <paramref name="p"/>; returns its end and kind.</summary>
    private static int Match(IndicPlan indic, GlyphRun run, int p, out byte kind)
    {
        IndicScript script = indic.Script;
        int n = run.Count;
        byte c = run[p].IndicClass;

        // A Ra + Halant before an independent vowel or a placeholder base is that syllable's reph.
        int q = p;
        if (c == IndicClass.Ra && p + 2 < n && run[p + 1].IndicClass == IndicClass.Halant
            && (run[p + 2].IndicClass == IndicClass.Vowel || run[p + 2].IndicClass == IndicClass.Placeholder || run[p + 2].IndicClass == IndicClass.DottedCircle))
        {
            q = p + 2;
            c = run[q].IndicClass;
        }

        // TRACE R-TS-0083
        // TRACE R-TS-0110
        // A dot reph is the reph of the consonant, independent vowel or placeholder after it, as Ra + Halant is; with
        // none of these after it, it stands on a dotted circle.
        if (c == IndicClass.Repha)
        {
            if (p + 1 < n && (IsConsonant(run[p + 1].IndicClass) || run[p + 1].IndicClass == IndicClass.Vowel
                || run[p + 1].IndicClass == IndicClass.Placeholder || run[p + 1].IndicClass == IndicClass.DottedCircle))
            {
                q = p + 1;
                c = run[q].IndicClass;
            }
            else
            {
                kind = KindBroken;
                return Tail(run, p + 1, afterBase: true);
            }
        }

        if (IsConsonant(c))
        {
            kind = KindConsonant;
            q = ConsonantChain(run, q, script);
            return Tail(run, q, afterBase: true);
        }

        if (c == IndicClass.Vowel || c == IndicClass.Placeholder || c == IndicClass.DottedCircle || c == IndicClass.Avagraha)
        {
            // TRACE R-TS-0066
            kind = c == IndicClass.Vowel ? KindVowel : KindStandalone;
            int vowel = run[q].CodePoint;
            q++;
            if (q < n && run[q].IndicClass == IndicClass.Matra && IndicScript.IsDoNotUse(vowel, run[q].CodePoint))
            {
                // A "Do Not Use" spelling: the sign starts a broken syllable of its own (R-TS-0060).
                return q;
            }

            while (q < n && run[q].IndicClass == IndicClass.Nukta)
            {
                q++;
            }

            // [<[<ZWJ|ZWNJ>]+H+C | ZWJ+C>]
            int r = q;
            if (r < n && IsJoiner(run[r].IndicClass))
            {
                r++;
            }

            // TRACE R-TS-0096
            // An avagraha takes no halant + consonant: they go on a dotted circle (statement 10 P3-A7 control 7).
            bool avagraha = c == IndicClass.Avagraha
                && Unicode.UnicodeData.GetIndicSyllabicCategory(vowel) != Unicode.IndicSyllabicCategory.Bindu;
            if (avagraha && q < n && run[q].IndicClass == IndicClass.Halant)
            {
                return q;
            }

            if (!avagraha && r + 1 < n && run[r].IndicClass == IndicClass.Halant && IsConsonant(run[r + 1].IndicClass))
            {
                q = r + 2;

                // TRACE R-TS-0093
                // A placeholder or a typed circle takes each further halant + consonant with such a form, as the
                // inserted circle does (statement 10 P3-A5 control 4).
                // TRACE R-TS-0115
                // So does a Bindu letter (statement 14 P3-A10 control 5).
                if (c == IndicClass.Placeholder || c == IndicClass.DottedCircle || c == IndicClass.Avagraha)
                {
                    q = FurtherSubjoined(indic, run, q, script);
                }
            }
            else if (q + 1 < n && run[q].IndicClass == IndicClass.Zwj && IsConsonant(run[q + 1].IndicClass))
            {
                q += 2;
            }

            // TRACE R-TS-0066
            // An avagraha takes no vowel sign but U+0B55 (statement 5 S5-1 1 to 7, 10 to 12); U+09FC takes them all
            // (S5-1 8, 9).
            // TRACE R-TS-0091
            // A Bindu that is a letter (U+09FC, U+0C80, U+0D04) takes them all.
            return Tail(run, q, afterBase: true, vowelSigns: c != IndicClass.Avagraha
                || Unicode.UnicodeData.GetIndicSyllabicCategory(vowel) == Unicode.IndicSyllabicCategory.Bindu);
        }

        // Broken syllable: leading joiners, then marks with no base (R-TS-0055).
        int s = p;
        while (s < n && IsJoiner(run[s].IndicClass))
        {
            s++;
        }

        if (s < n && IsMarkClass(run[s].IndicClass))
        {
            kind = KindBroken;

            // TRACE R-TS-0077
            // A halant on the circle takes the consonant after it into the circle's syllable when that consonant
            // takes the form it would after a real consonant: a below-base form, or a post-base form with no further
            // halant + consonant after it (statement 7 K1; each such one, R-TS-0093). Bengali Yya never (R-TS-0063).
            int r = s;
            while (r < n && run[r].IndicClass == IndicClass.Nukta)
            {
                r++;
            }

            // TRACE R-TS-0093
            // Each further halant + consonant that takes such a form joins too, as after a real consonant (statement
            // 10 P3-A5: Kannada and Telugu take two or three; statement 7 K1's second consonants have none).
            int taken = FurtherSubjoined(indic, run, r, script);
            taken = taken > r ? taken : -1;
            if (taken >= 0)
            {
                return Tail(run, taken, afterBase: true);
            }

            return Tail(run, s, afterBase: false);
        }

        kind = KindOther;
        return p + 1;
    }

    // TRACE R-TS-0063
    private static int ConsonantChain(GlyphRun run, int p, IndicScript script)
    {
        int n = run.Count;
        while (true)
        {
            p++;

            // A second nukta stays in the syllable (statement 3 G2).
            while (p < n && run[p].IndicClass == IndicClass.Nukta)
            {
                p++;
            }

            if (p < n && run[p].IndicClass == IndicClass.Halant)
            {
                int q = p + 1;
                if (q < n && run[q].IndicClass == IndicClass.Zwnj)
                {
                    // Halant + ZWNJ ends the syllable; the tail takes both (statement 4 H2).
                    return p;
                }

                if (q < n && run[q].IndicClass == IndicClass.Zwj)
                {
                    q++;
                }

                if (q < n && IsConsonant(run[q].IndicClass) && !StartsOwnSyllable(run, q, script))
                {
                    p = q;
                    continue;
                }

                // Bengali: Yya (Ya + nukta) after a halant starts a syllable of its own (statement 4 H7 1, 2, 4; statement
                // 6 J1 controls 11 to 13). Other consonants with a nukta stay in the syllable (statement 6 J1). Gurmukhi:
                // Ya + yakash does the same (statement 7 K3 2, H6 3).
                return p;
            }

            if (p + 2 < n && IsJoiner(run[p].IndicClass) && run[p + 1].IndicClass == IndicClass.Halant && IsConsonant(run[p + 2].IndicClass))
            {
                p += 2;
                continue;
            }

            return p;
        }
    }

    // TRACE R-TS-0063
    // TRACE R-TS-0078
    /// <summary>
    /// True when the consonant at <paramref name="q"/>, after a halant, starts a syllable of its own: the Bengali Yya
    /// (R-TS-0063) and the Gurmukhi Ya with a yakash after it (statement 7 K3 2, control 17; H6 3).
    /// </summary>
    private static bool StartsOwnSyllable(GlyphRun run, int q, IndicScript script) =>
        (script == IndicScript.Bengali && IsYya(run, q))
        || (script == IndicScript.Gurmukhi && run[q].CodePoint == 0x0A2F && q + 1 < run.Count && run[q + 1].CodePoint == 0x0A75);

    /// <summary>True when the consonant at <paramref name="q"/> is the Bengali Yya: U+09DF, or Ya + nukta.</summary>
    private static bool IsYya(GlyphRun run, int q) => run[q].CodePoint == 0x09DF
        || (run[q].CodePoint == 0x09AF && q + 1 < run.Count && run[q + 1].IndicClass == IndicClass.Nukta);

    // TRACE R-TS-0093
    /// <summary>
    /// From <paramref name="r"/>, takes each halant + consonant whose consonant has a below-base form, or a post-base
    /// form with no further halant + consonant after it; returns where they end.
    /// </summary>
    private static int FurtherSubjoined(IndicPlan indic, GlyphRun run, int r, IndicScript script)
    {
        int n = run.Count;
        while (r + 1 < n && run[r].IndicClass == IndicClass.Halant && IsConsonant(run[r + 1].IndicClass)
            && !StartsOwnSyllable(run, r + 1, script))
        {
            ConsonantForms forms = indic.FormsOf(run[r + 1].CodePoint);
            int after = r + 2;
            while (after < n && run[after].IndicClass == IndicClass.Nukta)
            {
                after++;
            }

            bool chainFollows = after + 1 < n && run[after].IndicClass == IndicClass.Halant && IsConsonant(run[after + 1].IndicClass);
            // TRACE R-TS-0116
            // A pre-base form (the Malayalam pre-base Ra) joins too (statement 14 P3-A15 3).
            if ((forms & (ConsonantForms.BelowBase | ConsonantForms.PreBase)) == 0
                && ((forms & ConsonantForms.PostBase) == 0 || chainFollows))
            {
                break;
            }

            r = after;
        }

        return r;
    }

    /// <summary>
    /// The tail after the base, in the spec's order: either a halant with an optional joiner, or matras with an optional
    /// nukta and one halant; then syllable modifiers; then vedic signs. Matras and vedic signs may repeat (statement Q2 9,
    /// 10, 20, 27); a second halant, or a matra after a sign, starts a new syllable (Q2 11; statement 3 G3). A joiner may
    /// stand between the base and a matra, modifier or halant (statement 3 G5, statement 4 H3 1 to 3), but not before a
    /// nukta or a vedic sign (H3 4 to 7).
    /// </summary>
    private static int Tail(GlyphRun run, int p, bool afterBase, bool vowelSigns = true)
    {
        int n = run.Count;
        int first = p;
        bool modifiersSeen = false;
        // TRACE R-TS-0107
        // More than one joiner may stand there (statement 11 Q1 4: two ZWNJs before a vowel sign).
        int joiners = p;
        while (afterBase && joiners < n && IsJoiner(run[joiners].IndicClass))
        {
            joiners++;
        }

        if (joiners > p && joiners < n
            && (run[joiners].IndicClass == IndicClass.Matra || run[joiners].IndicClass == IndicClass.SyllableModifier
                || run[joiners].IndicClass == IndicClass.Halant))
        {
            p = joiners;
        }
        else if (afterBase && p + 1 < n && run[p].IndicClass == IndicClass.Zwnj && IsMarkClass(run[p + 1].IndicClass))
        {
            // A ZWNJ after the base, before a mark that cannot follow it (a nukta, a vedic sign), stays in this
            // syllable; the mark starts a broken syllable of its own, with its circle (statement 4 H3 4 to 7).
            return p + 1;
        }

        if (p < n && run[p].IndicClass == IndicClass.Halant)
        {
            p++;
            if (p < n && IsJoiner(run[p].IndicClass))
            {
                p++;
            }
        }
        else
        {
            // TRACE R-TS-0067
            // The signs that may stand before a vowel sign (statement 4 H5 1 to 3, 5, 7; H6 2): taken here only when a
            // vowel sign follows them, or when the yakash is among them (a modifier may follow it, statement 3 G3 8).
            // The yakash comes first: it may not follow a modifier (statement 3 G3 9).
            int k = p;
            bool yakash = k < n && run[k].CodePoint == 0x0A75;
            if (yakash)
            {
                k++;
            }

            bool slotModifier = false;
            int m = k;
            while (m < n && IsPreMatraModifier(run[m].CodePoint))
            {
                m++;
            }

            if (m > k && m < n && MayFollowPreMatraModifier(run[m - 1].CodePoint, run[m]))
            {
                slotModifier = true;
                k = m;
            }

            bool modifiersInSlot = false;
            if (yakash || slotModifier)
            {
                p = k;
                modifiersInSlot = slotModifier;
            }

            // The yakash counts as a vowel sign for what may follow it (a vowel sign, a halant: statement 4 H6 2).
            bool matras = yakash;
            while (p < n && ((run[p].IndicClass == IndicClass.Matra && run[p].CodePoint != 0x0A75 && (vowelSigns || run[p].CodePoint == 0x0B55))
                || (matras && run[p].IndicClass == IndicClass.Nukta)
                || (!afterBase && !matras && run[p].IndicClass == IndicClass.Nukta)))
            {
                if (matras && run[p].IndicClass == IndicClass.Matra && run[p - 1].IndicClass == IndicClass.Matra
                    && IndicScript.IsDoNotUse(run[p - 1].CodePoint, run[p].CodePoint))
                {
                    // A "Do Not Use" sign + sign spelling: the second sign starts a broken syllable (R-TS-0060).
                    return p;
                }

                matras = true;
                p++;
            }

            if (matras && p < n && run[p].IndicClass == IndicClass.Halant)
            {
                p++;
            }

            if (modifiersInSlot)
            {
                modifiersSeen = true;
            }

            // TRACE R-TS-0129
            // After a vowel sign, a ZWNJ before the modifiers stays in the syllable, and the modifiers with it
            // (statement 13 Q7 controls 9, 10: no circle).
            // TRACE R-TS-0134
            // A ZWJ does the same, and one joiner before a second stays too; the second starts a broken syllable
            // (statement 16 Q9 1 to 5, controls 7, 8, 10).
            // TRACE R-TS-0139
            // In a broken syllable that starts with a vowel sign, a joiner before a modifier stays too: one circle
            // (statement 17 P3-A18 control 5).
            if (matras && p + 1 < n && IsJoiner(run[p].IndicClass)
                && (afterBase ? run[p + 1].IndicClass == IndicClass.SyllableModifier || IsJoiner(run[p + 1].IndicClass)
                    : run[p + 1].IndicClass == IndicClass.SyllableModifier && first < n && run[first].IndicClass == IndicClass.Matra))
            {
                p++;
            }
        }

        bool modifiers = modifiersSeen;
        int taken = 0;
        while (p < n && run[p].IndicClass == IndicClass.SyllableModifier)
        {
            // TRACE R-TS-0098
            // TRACE R-TS-0128
            // A Kannada syllable takes at most two of the modifiers (anusvara, visarga, candrabindu, U+0CF3), in any
            // order; the third starts a broken syllable (statement 13 Q6 1 to 5, controls 1 to 12).
            // TRACE R-TS-0135
            // So does every Indic script (statement 16 Q8 1 to 11, controls 1 to 12).
            if (taken == 2)
            {
                break;
            }

            modifiers = true;
            taken++;
            p++;
        }

        if (afterBase && modifiers && p < n && run[p].IndicClass == IndicClass.Zwnj)
        {
            // A ZWNJ right after the modifiers stays in the syllable (statement 4 H3 8).
            p++;
        }

        while (p < n && (run[p].IndicClass == IndicClass.Vedic || run[p].IndicClass == IndicClass.Anudatta))
        {
            // TRACE R-TS-0067
            // Gurmukhi: the udaat after adak bindi or bindi starts a new syllable (statement 4 H6 6, 7; H10 1).
            if (run[p].CodePoint == 0x0A51 && p > first && IsGurmukhiNasal(run[p - 1].CodePoint))
            {
                return p;
            }

            p++;
        }

        // Gurmukhi: adak bindi or bindi may follow the udaat (statement 4 H6 5).
        while (p < n && p > first && IsGurmukhiNasal(run[p].CodePoint) && run[p - 1].CodePoint is 0x0A51 or 0x0A01 or 0x0A02 && taken < 2)
        {
            // TRACE R-TS-0135
            // These count towards the two modifiers too (statement 16 Q8 6: a third bindi takes a circle).
            taken++;
            p++;
        }

        return p;
    }

    /// <summary>
    /// A modifier that may stand between the base and a vowel sign (R-TS-0067): the Gujarati shadda and the Gurmukhi
    /// adak bindi and tippi (statement 4 H5 1 to 3, 5, 7). The Gurmukhi bindi and addak and the Bengali candrabindu
    /// may not (H5 6, 8, 9). The yakash, which may also stand there (H6 2), is handled with them in <see cref="Tail"/>.
    /// </summary>
    private static bool IsPreMatraModifier(int cp) => cp is 0x0AFB or 0x0A01 or 0x0A70;

    /// <summary>
    /// The vowel signs that may follow those modifiers with no circle: after the Gujarati shadda, every vowel sign;
    /// after the Gurmukhi adak bindi or tippi, U+0A40 only (statement 4 H5 1 to 3, 5, 7; statement 5 S5-2).
    /// </summary>
    private static bool MayFollowPreMatraModifier(int modifier, GlyphInfo sign) => modifier == 0x0AFB
        ? sign.IndicClass == IndicClass.Matra
        : sign.CodePoint == 0x0A40;

    private static bool IsGurmukhiNasal(int cp) => cp is 0x0A01 or 0x0A02;

    // TRACE R-TS-0049
    // TRACE R-TS-0051
    // TRACE R-TS-0055
    private static int Analyse(OpenTypeFont font, IndicPlan indic, GlyphRun run)
    {
        int circle = font.CharacterMap.GetGlyph(0x25CC);
        GdefTable? gdef = font.Gdef;
        int syllable = 0;
        bool[] hasReph = _hasReph ??= new bool[64];
        bool[] wordStart = _wordStart ??= new bool[64];
        int p = 0;
        while (p < run.Count)
        {
            int end = Match(indic, run, p, out byte kind);
            if (kind == KindBroken && circle != 0)
            {
                // One dotted circle as the base of the broken syllable, at its start (Q2 8, 18; statement 4 H3 9 to 11).
                // TRACE R-TS-0083
                // A dot reph's circle goes after it: the dot reph is that circle's reph.
                int at = run[p].IndicClass == IndicClass.Repha ? p + 1 : p;
                run.Insert(at, 1);
                GlyphInfo g = run[at == p ? p + 1 : p];
                g.CodePoint = 0x25CC;
                g.Glyph = circle;
                g.Class = gdef is null ? (byte)0 : (byte)gdef.GetGlyphClass(circle);
                g.IndicClass = IndicClass.DottedCircle;
                g.Ignorable = false;
                g.FallbackAdvance = -1;
                run[at] = g;
                end++;
            }

            if (syllable >= hasReph.Length)
            {
                Array.Resize(ref hasReph, hasReph.Length * 2);
                Array.Resize(ref wordStart, hasReph.Length);
                _hasReph = hasReph;
                _wordStart = wordStart;
            }

            hasReph[syllable] = kind != KindOther && Positions(indic, run, p, end, kind);
            wordStart[syllable] = kind != KindOther && indic.Script.HasInit && IsWordStart(run, p);
            for (int i = p; i < end; i++)
            {
                run[i].Syllable = syllable;
            }

            for (int i = p; i < end; i++)
            {
                run[i].Order = i - p;
                if (indic.OldModel && run[i].IndicClass == IndicClass.Zwnj && i > p && run[i - 1].IndicClass == IndicClass.Halant)
                {
                    // TRACE R-TS-0064
                    // Old model: a ZWNJ after a halant joins the cluster before it (statement 4 F2 3; Q1 15, 17).
                    run.UnionClusters(run[i - 1].Cluster, run[i].Cluster);
                }
            }

            if (kind != KindOther)
            {
                InitialReorder(indic, run, p, end);
            }

            syllable++;
            p = end;
        }

        return syllable;
    }

    private static bool IsWordStart(GlyphRun run, int p)
    {
        if (p == 0)
        {
            return true;
        }

        // TRACE R-TS-0074
        // A word starts after anything that is not a letter, a mark or a format character: ZWJ, ZWNJ and U+00AD block
        // init, a space, punctuation or a digit doesn't (statement 6 J2).
        Unicode.GeneralCategory gc = Unicode.UnicodeData.GetGeneralCategory(run[p - 1].CodePoint);
        return !(gc >= Unicode.GeneralCategory.UppercaseLetter && gc <= Unicode.GeneralCategory.EnclosingMark)
            && gc != Unicode.GeneralCategory.Format;
    }

    /// <summary>Sets positions and masks for one syllable; returns whether it has a reph.</summary>
    private static bool Positions(IndicPlan indic, GlyphRun run, int s, int e, byte kind)
    {
        IndicScript script = indic.Script;
        int baseIndex = -1;
        int rephEnd = s;
        bool reph = false;

        // Reph: Ra + Halant at the start, no joiner after it, the font has the form, and something follows to be the base.
        if (e - s > 2 && run[s].IndicClass == IndicClass.Ra && run[s + 1].IndicClass == IndicClass.Halant
            && !IsJoiner(run[s + 2].IndicClass) && (indic.FormsOf(run[s].CodePoint) & ConsonantForms.Reph) != 0)
        {
            for (int i = s + 2; i < e; i++)
            {
                byte c = run[i].IndicClass;
                if (IsConsonant(c) || c == IndicClass.Vowel || c == IndicClass.Placeholder || c == IndicClass.DottedCircle)
                {
                    reph = true;
                    break;
                }
            }

            if (reph)
            {
                rephEnd = s + 2;
            }
        }

        // TRACE R-TS-0092
        // Ra + Halant + ZWJ is the reph when the font's 'rphf' makes one glyph of the three (statement 10 P3-A4 1 to 3).
        bool raHalantZwj = e - s > 3 && run[s].IndicClass == IndicClass.Ra && run[s + 1].IndicClass == IndicClass.Halant
            && run[s + 2].IndicClass == IndicClass.Zwj;
        if (!reph && raHalantZwj && (indic.FormsOf(run[s].CodePoint) & ConsonantForms.RephWithZwj) != 0)
        {
            for (int i = s + 3; i < e; i++)
            {
                byte c = run[i].IndicClass;
                if (IsConsonant(c) || c == IndicClass.Vowel || c == IndicClass.Placeholder || c == IndicClass.DottedCircle)
                {
                    reph = true;
                    rephEnd = s + 3;
                    break;
                }
            }
        }

        // TRACE R-TS-0092
        // Otherwise, where the ZWJ only stops the reph, the consonant after it is no base for that reason.
        int keepFormsAt = !reph && raHalantZwj && script.ZwjAfterRaOnlyStopsReph ? s + 3 : -1;

        // TRACE R-TS-0083
        if (run[s].IndicClass == IndicClass.Repha)
        {
            reph = true;
            rephEnd = s + 1;
        }

        if (kind == KindConsonant)
        {
            // From the end backwards: skip consonants with below-base or post-base forms (post-base forms only after
            // the below-base ones), stop at the first one without, else take the first consonant.
            bool seenBelow = false;
            int firstConsonant = -1;
            for (int i = rephEnd; i < e; i++)
            {
                if (IsConsonant(run[i].IndicClass))
                {
                    firstConsonant = i;
                    break;
                }
            }

            for (int i = e - 1; i >= rephEnd; i--)
            {
                if (!IsConsonant(run[i].IndicClass))
                {
                    continue;
                }

                if (i == firstConsonant || (i != keepFormsAt && AfterHalantZwj(run, i, rephEnd)))
                {
                    // TRACE R-TS-0065
                    // A consonant after halant + ZWJ takes no subjoined form, so it is the base (statement 4 H1 6, 9 to
                    // 13; H9 1, 2; statement 3 G8 1 to 5).
                    baseIndex = i;
                    break;
                }

                ConsonantForms forms = indic.FormsOf(run[i].CodePoint);

                // TRACE R-TS-0080
                // A pre-base reordering Ra is no candidate for the base (MS-MLYM "Find base consonant").
                if ((forms & ConsonantForms.PreBase) != 0 && PrecededByHalant(run, i, rephEnd))
                {
                    continue;
                }

                if ((forms & ConsonantForms.BelowBase) != 0 && PrecededByHalant(run, i, rephEnd))
                {
                    seenBelow = true;
                    continue;
                }

                if ((forms & ConsonantForms.PostBase) != 0 && !seenBelow && PrecededByHalant(run, i, rephEnd))
                {
                    continue;
                }

                baseIndex = i;
                break;
            }

            if (baseIndex < 0)
            {
                baseIndex = firstConsonant;
            }
        }
        else
        {
            for (int i = rephEnd; i < e; i++)
            {
                byte c = run[i].IndicClass;
                if (c == IndicClass.Vowel || c == IndicClass.Placeholder || c == IndicClass.DottedCircle || c == IndicClass.Avagraha)
                {
                    baseIndex = i;
                    break;
                }
            }
        }

        if (baseIndex < 0)
        {
            return false;
        }

        // Positions, left to right.
        byte last = IndicPosition.Start;
        byte lastModifier = IndicPosition.Start;
        byte lastVedic = IndicPosition.Start;
        byte beforeModifiers = IndicPosition.Start;
        for (int i = s; i < e; i++)
        {
            ref GlyphInfo g = ref run[i];
            byte c = g.IndicClass;
            byte pos;
            if (c == IndicClass.SyllableModifier && (i == s || run[i - 1].IndicClass != IndicClass.SyllableModifier))
            {
                beforeModifiers = last;
            }

            if (i < rephEnd)
            {
                pos = IndicPosition.Start;
            }
            else if (i < baseIndex)
            {
                pos = IndicPosition.PreBaseConsonant;
            }
            else if (i == baseIndex)
            {
                pos = IndicPosition.Base;
            }
            else if (IsConsonant(c))
            {
                ConsonantForms forms = indic.FormsOf(g.CodePoint);
                pos = (forms & ConsonantForms.PreBase) != 0 && PrecededByHalant(run, i, baseIndex + 1) ? IndicPosition.PreBaseReorderingRa
                    : (forms & ConsonantForms.BelowBase) != 0 ? IndicPosition.BelowBaseConsonant
                    : (forms & ConsonantForms.PostBase) != 0 ? IndicPosition.PostBaseConsonant
                    : IndicPosition.BelowBaseConsonant;

                // The halant (and joiner) before it belong to it.
                int k = i - 1;
                for (; k > baseIndex && (run[k].IndicClass == IndicClass.Halant || IsJoiner(run[k].IndicClass)); k--)
                {
                    run[k].IndicPosition = pos;
                }

                // TRACE R-TS-0075
                // The base's nukta, when this halant follows it, goes in front of the below-base consonants: the signs
                // placed after the base and before them (Odia i, U+0B56, candrabindu, U+0B53, U+0B54) and the AfterMain
                // reph then come between the base and its nukta (statement 6 J4 5 to 9; statement 8 N1 to N3).
                int nk = k;
                while (nk > baseIndex && run[nk].IndicClass == IndicClass.Nukta)
                {
                    nk--;
                }

                if (k < i - 1 && nk == baseIndex && k > baseIndex)
                {
                    for (int m = baseIndex + 1; m <= k; m++)
                    {
                        run[m].IndicPosition = IndicPosition.BelowBaseConsonant;
                    }
                }
            }
            else if (c == IndicClass.Matra || c == IndicClass.SyllableModifier)
            {
                pos = script.MatraPosition(g.CodePoint);
                if (pos == IndicPosition.KeepPlace)
                {
                    pos = last;
                }

                if (c == IndicClass.SyllableModifier)
                {
                    // Syllable modifiers keep their typed order among themselves (statement 3 G3 10, 11), and stay
                    // after a vedic sign typed before them (Gurmukhi udaat, statement 4 H6 5; R-TS-0067).
                    pos = Math.Max(pos, Math.Max(lastModifier, lastVedic));
                    lastModifier = pos;
                }
            }
            else if (c == IndicClass.Vedic || c == IndicClass.Anudatta)
            {
                // TRACE R-TS-0114
                // The Gurmukhi udaat goes after the below-base forms and before the post-base Ya (statement 7 K3
                // control 6, controls 15, 16), but not ahead of a sign typed before it (the yakash: corpus words).
                pos = g.CodePoint != 0x0A51 ? IndicPosition.End
                    : IsMarkClass(run[i - 1].IndicClass) && last > IndicPosition.BeforePost ? last : IndicPosition.BeforePost;
                lastVedic = pos;
            }
            else if (c == IndicClass.Zwnj && i > baseIndex && run[i - 1].IndicClass == IndicClass.SyllableModifier)
            {
                // TRACE R-TS-0069
                // A ZWNJ kept after the modifiers (R-TS-0046) goes in front of them (statement 4 H3 8).
                pos = beforeModifiers;
            }
            else
            {
                pos = last; // nukta, halant, joiner: with the glyph before them
            }

            g.IndicPosition = pos;
            last = pos;
        }

        // TRACE R-TS-0092
        // The ZWJ that stopped the reph stays with Ra.
        if (keepFormsAt >= 0)
        {
            run[s + 2].IndicPosition = run[s].IndicPosition;
        }

        // Masks for the positional features (R-TS-0051).
        for (int i = s; i < e; i++)
        {
            ref GlyphInfo g = ref run[i];
            switch (g.IndicPosition)
            {
                case IndicPosition.Start:
                    g.Mask |= IndicPlan.RphfBit;
                    break;
                case IndicPosition.PreBaseConsonant:
                    g.Mask |= IndicPlan.HalfBit;
                    break;
                case IndicPosition.BelowBaseConsonant:
                case IndicPosition.PostBaseConsonant:
                case IndicPosition.PreBaseReorderingRa:
                case IndicPosition.AboveBaseConsonant:
                    g.Mask |= IndicPlan.PostBit;
                    break;
            }
        }

        // TRACE R-TS-0065
        // A ZWJ between a halant and a consonant: no ligature looks past it (statement 4 H1 6, 10, 11).
        for (int i = s + 1; i + 1 < e; i++)
        {
            if (i + 1 == keepFormsAt)
            {
                continue; // TRACE R-TS-0092
            }

            if (run[i].IndicClass == IndicClass.Zwj && run[i - 1].IndicClass == IndicClass.Halant && IsConsonant(run[i + 1].IndicClass))
            {
                run[i].Mask |= IndicPlan.HalantZwjBit;
            }
        }

        // TRACE R-TS-0054
        // ZWNJ after a pre-base halant stops that consonant's half form.
        for (int i = rephEnd + 1; i < baseIndex; i++)
        {
            if (run[i].IndicClass == IndicClass.Zwnj && run[i - 1].IndicClass == IndicClass.Halant)
            {
                for (int k = i - 1; k >= rephEnd && run[k].IndicPosition == IndicPosition.PreBaseConsonant; k--)
                {
                    run[k].Mask &= ~IndicPlan.HalfBit;
                    if (k < i - 1 && IsConsonant(run[k].IndicClass))
                    {
                        break;
                    }
                }
            }
        }

        // Base + Halant + ZWJ asks for the half form of the base (MS-DEVA "Effect of ZWJ").
        int h = baseIndex + 1;
        if (h < e && run[h].IndicClass == IndicClass.Nukta)
        {
            h++;
        }

        if (h + 1 < e && run[h].IndicClass == IndicClass.Halant && run[h + 1].IndicClass == IndicClass.Zwj)
        {
            if (baseIndex == s && h == s + 1 && run[s].IndicClass == IndicClass.Ra && script.ZwjAfterRaOnlyStopsReph)
            {
                // TRACE R-TS-0092
                // Ra + Halant + ZWJ with nothing after it: no half form there; the font's reph of the three where it
                // has one (statement 10 P3-A4 controls 3, 13).
                if ((indic.FormsOf(run[s].CodePoint) & ConsonantForms.RephWithZwj) != 0)
                {
                    for (int k = s; k <= s + 2; k++)
                    {
                        run[k].Mask |= IndicPlan.RphfBit;
                    }
                }
            }
            else
            {
                for (int k = baseIndex; k <= h + 1; k++)
                {
                    run[k].Mask |= IndicPlan.HalfBit;
                }
            }
        }

        return reph;
    }

    /// <summary>True when the consonant at <paramref name="i"/> follows halant + ZWJ inside the syllable (R-TS-0065).</summary>
    private static bool AfterHalantZwj(GlyphRun run, int i, int from) =>
        i - 2 >= from && run[i - 1].IndicClass == IndicClass.Zwj && run[i - 2].IndicClass == IndicClass.Halant;

    private static bool PrecededByHalant(GlyphRun run, int i, int from)
    {
        int k = i - 1;
        if (k >= from && IsJoiner(run[k].IndicClass))
        {
            k--;
        }

        return k >= from && run[k].IndicClass == IndicClass.Halant;
    }

    /// <summary>
    /// A stable sort of the syllable by position. Clusters are not merged here: the final order decides (MergeMoved
    /// after final reordering, R-TS-0047).
    /// </summary>
    private static void InitialReorder(IndicPlan indic, GlyphRun run, int s, int e)
    {
        for (int i = s + 1; i < e; i++)
        {
            GlyphInfo g = run[i];
            int j = i;
            while (j > s && run[j - 1].IndicPosition > g.IndicPosition)
            {
                run[j] = run[j - 1];
                j--;
            }

            if (j != i)
            {
                run[j] = g;
            }
        }

        // TRACE R-TS-0094
        // Telugu: a length mark goes in front of a nukta just before it (statement 10 P3-A6).
        if (indic.Script.LengthMarksBeforeNukta)
        {
            for (int i = s + 1; i < e; i++)
            {
                if (run[i].CodePoint is 0x0C55 or 0x0C56)
                {
                    for (int j = i; j > s && run[j - 1].IndicClass == IndicClass.Nukta; j--)
                    {
                        (run[j - 1], run[j]) = (run[j], run[j - 1]);
                    }
                }
            }
        }

        if (!indic.OldModel)
        {
            return;
        }

        // TRACE R-TS-0068
        // Old model: the halant of a consonant with a below-base form goes after it, where the old features look for
        // Consonant + Halant (MS-DEVA note; statement 4 F1 3, 6: the second Ra becomes the rakaar under the consonant
        // before it). A consonant placed below the base only because it has no form keeps its halant in front.
        // TRACE R-TS-0082
        // The same for a post-base consonant with a post-base form (old Malayalam 'pstf': Ya, Ra, Va + Virama).
        for (int i = s + 1; i < e; i++)
        {
            if (IsConsonant(run[i].IndicClass)
                && ((run[i].IndicPosition == IndicPosition.BelowBaseConsonant && (indic.FormsOf(run[i].CodePoint) & ConsonantForms.BelowBase) != 0)
                    || (run[i].IndicPosition == IndicPosition.PostBaseConsonant && (indic.FormsOf(run[i].CodePoint) & ConsonantForms.PostBase) != 0))
                && run[i - 1].IndicClass == IndicClass.Halant && run[i - 1].IndicPosition == run[i].IndicPosition)
            {
                (run[i - 1], run[i]) = (run[i], run[i - 1]);
            }
        }
    }

    // TRACE R-TS-0047
    // TRACE R-TS-0097
    // TRACE R-TS-0130
    /// <summary>
    /// Merges the clusters of every stretch a glyph moved across: a glyph that ends up before glyphs that came before it
    /// in the text takes them into one cluster with it, from its new place to the last of them (statement Q1 8, 9).
    /// A ZWNJ in the stretch takes the merged cluster on its own: the glyphs that share its cluster (the mark after it,
    /// R-TS-0047) keep theirs (statement 10 P3-A8 1, 2, control 6; statement 13 Q7 1 to 4, controls 9, 10).
    /// </summary>
    private static void MergeMoved(GlyphRun run, int s, int e)
    {
        for (int i = s; i < e; i++)
        {
            int last = -1;
            for (int j = i + 1; j < e; j++)
            {
                if (run[j].Order < run[i].Order)
                {
                    last = j;
                }
            }

            if (last <= i)
            {
                continue;
            }

            int first = -1;
            for (int k = i; k <= last; k++)
            {
                if (run[k].IndicClass == IndicClass.Zwnj)
                {
                    continue;
                }

                if (first < 0)
                {
                    first = k;
                }
                else
                {
                    run.UnionClusters(run[first].Cluster, run[k].Cluster);
                }
            }

            for (int k = i; k <= last; k++)
            {
                if (run[k].IndicClass != IndicClass.Zwnj)
                {
                    continue;
                }

                if (first < 0)
                {
                    first = k;
                }
                else if (run.FindCluster(run[k].Cluster) > run.FindCluster(run[first].Cluster))
                {
                    run[k].Cluster = run.FindCluster(run[first].Cluster);
                }
                else
                {
                    run.UnionClusters(run[first].Cluster, run[k].Cluster);
                }
            }
        }
    }


    // TRACE R-TS-0053
    // TRACE R-TS-0057
    private static void FinalReordering(IndicPlan indic, GlyphRun run, int syllables)
    {
        bool[] hasReph = _hasReph!;
        int s = 0;
        while (s < run.Count)
        {
            int id = run[s].Syllable;
            int e = s + 1;
            while (e < run.Count && run[e].Syllable == id)
            {
                e++;
            }

            if (id < syllables)
            {
                ReorderSyllable(indic, run, s, e, hasReph[id]);
                MergeMoved(run, s, e);
                if (indic.OldModel)
                {
                    MergeOldModelMatra(run, s, e);
                }
                if (_wordStart![id])
                {
                    // init (Bengali): the initial forms of the pre-base vowel signs, at the start of a word (MS-BENG 'init').
                    run[s].Mask |= IndicPlan.InitBit;
                }
            }

            s = e;
        }
    }

    // TRACE R-TS-0117
    /// <summary>
    /// Reverses the order of the pre-base matra glyphs in [from, from + count), each keeping the joiners that follow it.
    /// </summary>
    private static void ReverseMatraUnits(GlyphRun run, int from, int count)
    {
        GlyphInfo[] scratch = Scratch(count);
        Array.Copy(run.Items, from, scratch, 0, count);
        int to = from;
        int unitEnd = count;
        for (int k = count - 1; k >= 0; k--)
        {
            if (k == 0 || !IsJoiner(scratch[k].IndicClass))
            {
                int length = unitEnd - k;
                Array.Copy(scratch, k, run.Items, to, length);
                to += length;
                unitEnd = k;
            }
        }
    }

    // TRACE R-TS-0118
    /// <summary>
    /// The old model (mlym): a syllable with a pre-base matra in front of its base takes everything from that matra to
    /// the syllable's end into one cluster, a ZWNJ and the mark after it included (statement 17 P3-A16 4, 5; P3-A17 5;
    /// P3-A18 3, all mlym).
    /// </summary>
    private static void MergeOldModelMatra(GlyphRun run, int s, int e)
    {
        int from = -1;
        for (int i = s; i < e && run[i].IndicPosition != IndicPosition.Base; i++)
        {
            if (run[i].IndicPosition == IndicPosition.PreBaseMatra && run[i].IndicClass == IndicClass.Matra)
            {
                from = i;
                break;
            }
        }

        if (from < 0)
        {
            return;
        }

        int smallest = int.MaxValue;
        for (int i = from; i < e; i++)
        {
            smallest = Math.Min(smallest, run.FindCluster(run[i].Cluster));
        }

        for (int i = from; i < e; i++)
        {
            run.UnionClusters(smallest, run[i].Cluster);
        }
    }

    // TRACE R-TS-0080
    /// <summary>
    /// After 'pref': a glyph at the pre-base reordering position that is still the nominal glyph of the halant or of Ra
    /// was not made by 'pref' (a lookup may give back its input), so it takes the post-base position and final
    /// reordering leaves it alone (MS-MLYM: "Only reorder a glyph produced by substitution during application of the
    /// 'pref' feature").
    /// </summary>
    private static void KeepPrefGlyphs(OpenTypeFont font, IndicScript script, GlyphRun run)
    {
        CharacterMap cmap = font.CharacterMap;
        int halant = cmap.GetGlyph(IndicPlan.HalantOf(script));
        int ra = cmap.GetGlyph(script.RaCodePoint);
        int ra2 = script.Ra2CodePoint < 0 ? -1 : cmap.GetGlyph(script.Ra2CodePoint);
        for (int i = 0; i < run.Count; i++)
        {
            ref GlyphInfo g = ref run[i];
            if (g.IndicPosition == IndicPosition.PreBaseReorderingRa && (g.Glyph == halant || g.Glyph == ra || g.Glyph == ra2))
            {
                g.IndicPosition = IndicPosition.PostBaseConsonant;
            }
        }
    }

    private static void ReorderSyllable(IndicPlan indic, GlyphRun run, int s, int e, bool reph)
    {
        int baseIndex = -1;
        for (int i = s; i < e; i++)
        {
            if (run[i].IndicPosition == IndicPosition.Base)
            {
                baseIndex = i;
                break;
            }
        }

        if (baseIndex < 0)
        {
            return;
        }

        // Pre-base matras: after the last standalone halant between them and the base (and a joiner after it). A halant
        // followed by ZWJ + consonant (R-TS-0065) is not one: the matra stays in front of the cluster (statement 5 S5-3).
        int matra = -1;
        for (int i = s; i < baseIndex; i++)
        {
            if (run[i].IndicPosition == IndicPosition.PreBaseMatra)
            {
                matra = i;
                break;
            }
        }

        if (matra >= 0)
        {
            int matraEnd = matra;
            while (matraEnd + 1 < baseIndex && run[matraEnd + 1].IndicPosition == IndicPosition.PreBaseMatra)
            {
                matraEnd++;
            }

            int target = -1;
            for (int i = baseIndex - 1; i > matraEnd && !indic.Script.MatraBeforeMain; i--)
            {
                // TRACE R-TS-0071
                if (run[i].IndicClass == IndicClass.Halant && !run[i].Ligated
                    && !(i + 1 < baseIndex && (run[i + 1].Mask & IndicPlan.HalantZwjBit) != 0))
                {
                    target = i;
                    if (target + 1 < baseIndex && IsJoiner(run[target + 1].IndicClass))
                    {
                        target++;
                    }

                    break;
                }
            }

            if (indic.Script.MatraBeforeMain)
            {
                // TRACE R-TS-0084
                // TRACE R-TS-0111
                target = baseIndex - 1;
            }

            if (target > matraEnd)
            {
                // Move [matra, matraEnd] to just after target.
                int count = matraEnd - matra + 1;
                GlyphInfo[] scratch = Scratch(count);
                Array.Copy(run.Items, matra, scratch, 0, count);
                Array.Copy(run.Items, matraEnd + 1, run.Items, matra, target - matraEnd);
                Array.Copy(scratch, 0, run.Items, target - count + 1, count);
            }

            if (indic.Script.MatraBeforeMain)
            {
                // TRACE R-TS-0084
                // Each pre-base matra glyph in turn goes immediately before the main consonant (MS-MLYM "Reorder
                // matras": "the glyph can be moved"), so two of them end up in reverse order.
                int count = matraEnd - matra + 1;
                // TRACE R-TS-0117
                // A joiner after a pre-base matra glyph stays right after it (statement 17 P3-A16 4, 8, P3-A17 5, 6;
                // P3-A19 4): the matra glyphs swap, each with the joiners that follow it.
                ReverseMatraUnits(run, baseIndex - count, count);
            }
        }

        // TRACE R-TS-0080
        // The glyph 'pref' made: to the pre-base matra's target, after any pre-base matra there; with no target, just
        // before the main consonant (MS-MLYM "Reorder pre-base reordering consonants").
        for (int i = baseIndex + 1; i < e; i++)
        {
            if (run[i].IndicPosition != IndicPosition.PreBaseReorderingRa)
            {
                continue;
            }

            int at = baseIndex;
            for (int k = baseIndex - 1; k >= s; k--)
            {
                if (run[k].IndicClass == IndicClass.Halant && !run[k].Ligated
                    && !(k + 1 < baseIndex && (run[k + 1].Mask & IndicPlan.HalantZwjBit) != 0))
                {
                    at = k + 1;
                    if (at < baseIndex && IsJoiner(run[at].IndicClass))
                    {
                        at++;
                    }

                    while (at < baseIndex && run[at].IndicPosition == IndicPosition.PreBaseMatra)
                    {
                        at++;
                    }

                    break;
                }
            }

            GlyphInfo pref = run[i];
            Array.Copy(run.Items, at, run.Items, at + 1, i - at);
            run[at] = pref;
            baseIndex++;
            break;
        }

        // Reph.
        if (!reph || run[s].IndicPosition != IndicPosition.Start || !(run[s].Ligated || run[s].IndicClass == IndicClass.Repha))
        {
            return;
        }

        byte rephClass = indic.Script.RephPosition;
        int to = -1;
        // TRACE R-TS-0072
        // (b) after the first explicit halant between the first post-reph consonant and the last main consonant. It runs
        // for all five scripts, whose spec reph classes are none after post-base (Gujarati's AfterPost is the statement 3
        // G6 departure for step e), and in the old model too (statement 5 S5-4, S5-5; MS-GUJR's Ra + halant + Da example).
        {
            for (int i = s + 1; i < baseIndex; i++)
            {
                if (run[i].IndicClass == IndicClass.Halant && !run[i].Ligated)
                {
                    to = i;
                    if (to + 1 < e && IsJoiner(run[to + 1].IndicClass))
                    {
                        to++;
                    }

                    break;
                }
            }
        }

        if (to < 0 && rephClass == IndicPosition.AfterMain)
        {
            // (c) after the main consonant.
            to = baseIndex;
            while (to + 1 < e && run[to + 1].IndicPosition <= IndicPosition.AfterMain)
            {
                to++;
            }
        }

        if (to < 0 && rephClass == IndicPosition.BeforePost)
        {
            // (d) before the first post-base consonant form not ligated with the main consonant.
            for (int i = baseIndex + 1; i < e; i++)
            {
                if (run[i].IndicPosition == IndicPosition.PostBaseConsonant)
                {
                    to = i - 1;
                    break;
                }
            }
        }

        if (to < 0)
        {
            // (e) before the first matra, syllable modifier or vedic sign whose class comes after the reph's; (f) the end.
            to = e - 1;
            for (int i = baseIndex + 1; i < e; i++)
            {
                if (IsSign(run[i].IndicClass) && run[i].IndicPosition > rephClass)
                {
                    to = i - 1;
                    break;
                }
            }
        }

        if (to > s)
        {
            GlyphInfo r = run[s];
            Array.Copy(run.Items, s + 1, run.Items, s, to - s);
            run[to] = r;
        }
    }

    private static bool IsSign(byte c) => c == IndicClass.Matra || c == IndicClass.SyllableModifier || c == IndicClass.Vedic || c == IndicClass.Anudatta;

    private static GlyphInfo[] Scratch(int count)
    {
        GlyphInfo[] s = _scratch ??= new GlyphInfo[16];
        if (s.Length < count)
        {
            _scratch = s = new GlyphInfo[Math.Max(count, s.Length * 2)];
        }

        return s;
    }
}
