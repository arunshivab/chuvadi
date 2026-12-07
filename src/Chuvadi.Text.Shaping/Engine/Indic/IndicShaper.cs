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
        if (f.Gsub is LayoutTable gsub)
        {
            LookupDigest digest = font.GsubDigest!;
            Apply(applier, gsub, indic.FirstStage, digest);

            // TRACE R-TS-0073
            // The basic and presentation forms apply to the syllable (MS-* "Shape glyph sequences": "to the cluster or a
            // relevant portion of the cluster", "to the entire cluster"): no lookup reaches into the syllable before or
            // after (statement 6 J3, J4 3, 4).
            applier.WithinSyllable = true;
            foreach (PlannedLookup[] stage in indic.BasicStages)
            {
                Apply(applier, gsub, stage, digest);
            }

            FinalReordering(indic, run, syllables);
            Apply(applier, gsub, indic.Presentation, digest);
            applier.WithinSyllable = false;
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
            i++;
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

            if (r + 1 < n && run[r].IndicClass == IndicClass.Halant && IsConsonant(run[r + 1].IndicClass))
            {
                q = r + 2;
            }
            else if (q + 1 < n && run[q].IndicClass == IndicClass.Zwj && IsConsonant(run[q + 1].IndicClass))
            {
                q += 2;
            }

            // TRACE R-TS-0066
            // An avagraha takes no vowel sign but U+0B55 (statement 5 S5-1 1 to 7, 10 to 12); U+09FC takes them all
            // (S5-1 8, 9).
            return Tail(run, q, afterBase: true, vowelSigns: c != IndicClass.Avagraha || vowel == 0x09FC);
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
            // halant + consonant after it; one only (statement 7 K1). Bengali Yya never (R-TS-0063).
            int r = s;
            while (r < n && run[r].IndicClass == IndicClass.Nukta)
            {
                r++;
            }

            if (r + 1 < n && run[r].IndicClass == IndicClass.Halant && IsConsonant(run[r + 1].IndicClass)
                && !StartsOwnSyllable(run, r + 1, script))
            {
                int consonant = r + 1;
                ConsonantForms forms = indic.FormsOf(run[consonant].CodePoint);
                int after = consonant + 1;
                while (after < n && run[after].IndicClass == IndicClass.Nukta)
                {
                    after++;
                }

                bool chainFollows = after + 1 < n && run[after].IndicClass == IndicClass.Halant && IsConsonant(run[after + 1].IndicClass);
                if ((forms & ConsonantForms.BelowBase) != 0 || ((forms & ConsonantForms.PostBase) != 0 && !chainFollows))
                {
                    return Tail(run, after, afterBase: true);
                }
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
        if (afterBase && p + 1 < n && IsJoiner(run[p].IndicClass)
            && (run[p + 1].IndicClass == IndicClass.Matra || run[p + 1].IndicClass == IndicClass.SyllableModifier
                || run[p + 1].IndicClass == IndicClass.Halant))
        {
            p++;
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
        }

        bool modifiers = modifiersSeen;
        while (p < n && run[p].IndicClass == IndicClass.SyllableModifier)
        {
            modifiers = true;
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
        while (p < n && p > first && IsGurmukhiNasal(run[p].CodePoint) && run[p - 1].CodePoint is 0x0A51 or 0x0A01 or 0x0A02)
        {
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
                int at = p;
                run.Insert(at, 1);
                GlyphInfo g = run[at + 1];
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

                if (i == firstConsonant || AfterHalantZwj(run, i, rephEnd))
                {
                    // TRACE R-TS-0065
                    // A consonant after halant + ZWJ takes no subjoined form, so it is the base (statement 4 H1 6, 9 to
                    // 13; H9 1, 2; statement 3 G8 1 to 5).
                    baseIndex = i;
                    break;
                }

                ConsonantForms forms = indic.FormsOf(run[i].CodePoint);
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
                pos = (forms & ConsonantForms.BelowBase) != 0 ? IndicPosition.BelowBaseConsonant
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
                pos = IndicPosition.End;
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
                case IndicPosition.AboveBaseConsonant:
                    g.Mask |= IndicPlan.PostBit;
                    break;
            }
        }

        // TRACE R-TS-0065
        // A ZWJ between a halant and a consonant: no ligature looks past it (statement 4 H1 6, 10, 11).
        for (int i = s + 1; i + 1 < e; i++)
        {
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
            for (int k = baseIndex; k <= h + 1; k++)
            {
                run[k].Mask |= IndicPlan.HalfBit;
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

        if (!indic.OldModel)
        {
            return;
        }

        // TRACE R-TS-0068
        // Old model: the halant of a consonant with a below-base form goes after it, where the old features look for
        // Consonant + Halant (MS-DEVA note; statement 4 F1 3, 6: the second Ra becomes the rakaar under the consonant
        // before it). A consonant placed below the base only because it has no form keeps its halant in front.
        for (int i = s + 1; i < e; i++)
        {
            if (run[i].IndicPosition == IndicPosition.BelowBaseConsonant && IsConsonant(run[i].IndicClass)
                && (indic.FormsOf(run[i].CodePoint) & ConsonantForms.BelowBase) != 0
                && run[i - 1].IndicClass == IndicClass.Halant && run[i - 1].IndicPosition == IndicPosition.BelowBaseConsonant)
            {
                (run[i - 1], run[i]) = (run[i], run[i - 1]);
            }
        }
    }

    /// <summary>
    /// Merges the clusters of every stretch a glyph moved across: a glyph that ends up before glyphs that came before it
    /// in the text takes them into one cluster with it, from its new place to the last of them (statement Q1 8, 9).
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

            if (last > i)
            {
                MergeClusters(run, i, last);
            }
        }
    }

    // TRACE R-TS-0047
    /// <summary>
    /// Gives the glyphs from <paramref name="from"/> to <paramref name="to"/> the smallest cluster among them, together
    /// with the neighbours that share the clusters at either end.
    /// </summary>
    internal static void MergeClusters(GlyphRun run, int from, int to)
    {
        for (int k = from + 1; k <= to; k++)
        {
            run.UnionClusters(run[from].Cluster, run[k].Cluster);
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
                if (_wordStart![id])
                {
                    // init (Bengali): the initial forms of the pre-base vowel signs, at the start of a word (MS-BENG 'init').
                    run[s].Mask |= IndicPlan.InitBit;
                }
            }

            s = e;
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
            for (int i = baseIndex - 1; i > matraEnd; i--)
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

            if (target > matraEnd)
            {
                // Move [matra, matraEnd] to just after target.
                int count = matraEnd - matra + 1;
                GlyphInfo[] scratch = Scratch(count);
                Array.Copy(run.Items, matra, scratch, 0, count);
                Array.Copy(run.Items, matraEnd + 1, run.Items, matra, target - matraEnd);
                Array.Copy(scratch, 0, run.Items, target - count + 1, count);
            }
        }

        // Reph.
        if (!reph || run[s].IndicPosition != IndicPosition.Start || !run[s].Ligated)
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
