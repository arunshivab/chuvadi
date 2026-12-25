using System;
using System.Collections.Generic;
using Chuvadi.OpenType;
using Chuvadi.OpenType.Layout;
using LayoutFeature = Chuvadi.OpenType.Layout.Feature;

namespace Chuvadi.Text.Shaping.Engine.Indic;

/// <summary>Consonant forms a font gives a consonant (R-TS-0048).</summary>
[Flags]
internal enum ConsonantForms : byte
{
    None = 0,
    Reph = 1,
    Half = 2,
    BelowBase = 4,
    PostBase = 8,
    PreBase = 16,

    // TRACE R-TS-0092
    /// <summary>'rphf' makes one ligature of Ra + Halant + ZWJ (the Telugu font's reph, statement 10 P3-A4).</summary>
    RephWithZwj = 32,
}

/// <summary>
/// The Indic part of a shaping plan: the model (new or old tags), the GSUB stages with their lookups, the mask bits
/// of the positional features and the consonant forms read from the font. Immutable once built; cached with its
/// ShapePlan (E11).
/// </summary>
internal sealed class IndicPlan
{
    internal const ulong RphfBit = 1UL << 60;
    internal const ulong HalfBit = 1UL << 61;
    internal const ulong PostBit = 1UL << 62;
    internal const ulong InitBit = 1UL << 63;

    /// <summary>
    /// Not a feature bit: marks a ZWJ after a halant, before a consonant, that no ligature looks past (R-TS-0065).
    /// </summary>
    internal const ulong HalantZwjBit = 1UL << 59;

    /// <summary>The first bit the Indic engine reserves; ranged settings stop below it.</summary>
    internal const int FirstReservedBit = 59;

    private static readonly Tag[] FirstStageTags = Tags("rvrn", "ccmp", "locl");
    private static readonly Tag[] AllBasicTags = Tags("nukt", "akhn", "rphf", "rkrf", "pref", "blwf", "abvf", "half", "pstf", "vatu", "cjct");
    private static readonly Tag[] PresentationTags = Tags("init", "pres", "abvs", "blws", "psts", "haln");
    private static readonly Tag Locl = Tag.Parse("locl");
    private static readonly Tag Rphf = Tag.Parse("rphf");
    private static readonly Tag Half = Tag.Parse("half");
    private static readonly Tag Blwf = Tag.Parse("blwf");
    private static readonly Tag Pstf = Tag.Parse("pstf");
    private static readonly Tag Pref = Tag.Parse("pref");
    private static readonly Tag Abvf = Tag.Parse("abvf");
    private static readonly Tag Init = Tag.Parse("init");
    private static readonly Tag Liga = Tag.Parse("liga");

    private static readonly (Tag Tag, ConsonantForms Form, bool HalantFirst)[] Probes =
    {
        (Rphf, ConsonantForms.Reph, false),
        (Half, ConsonantForms.Half, false),
        (Pref, ConsonantForms.PreBase, true),
        (Blwf, ConsonantForms.BelowBase, true),
        (Pstf, ConsonantForms.PostBase, true),
    };

    // The consonant forms, read from the font the first time a consonant is asked for (R-TS-0102): one byte per code
    // point of the script's block, 0 until read, then the forms with FormsRead set. Reads need no lock; a consonant is
    // read under _formsLock, and reading it twice gives the same byte, so a race costs time, never a different answer.
    private const byte FormsRead = 0x80;
    private readonly byte[] _forms;
    private readonly object _formsLock = new object();
    private ProbeState? _probe;

    private IndicPlan(IndicScript script, bool oldModel, PlannedLookup[] first, PlannedLookup[][] basic, PlannedLookup[] presentation, PlannedLookup[] discretionary)
    {
        Script = script;
        OldModel = oldModel;
        FirstStage = first;
        BasicStages = basic;
        Presentation = presentation;
        Discretionary = discretionary;
        _forms = new byte[script.Last - script.First + 1];
    }

    internal IndicScript Script { get; }

    // TRACE R-TS-0137
    // TRACE R-TS-0138
    /// <summary>
    /// True when GSUB's script list has one of the script's tags, new or old (DFLT doesn't count; GPOS's list makes no
    /// difference, statement 19). A record with no features still counts (Rule 5 item 167).
    /// </summary>
    internal bool FontDeclaresScript { get; private set; }

    /// <summary>True when GSUB chose an old script tag (R-TS-0044, R-TS-0057).</summary>
    internal bool OldModel { get; }

    internal PlannedLookup[] FirstStage { get; }

    /// <summary>The basic shaping features, one stage each, in the script's order (R-TS-0052).</summary>
    internal PlannedLookup[][] BasicStages { get; }

    internal PlannedLookup[] Presentation { get; }

    internal PlannedLookup[] Discretionary { get; }

    // TRACE R-TS-0102
    internal ConsonantForms FormsOf(int codePoint)
    {
        int i = codePoint - Script.First;
        if ((uint)i >= (uint)_forms.Length || _probe is null)
        {
            return ConsonantForms.None;
        }

        byte b = System.Threading.Volatile.Read(ref _forms[i]);
        if (b == 0)
        {
            lock (_formsLock)
            {
                b = _forms[i];
                if (b == 0)
                {
                    b = (byte)((byte)ReadConsonantForms(codePoint) | FormsRead);
                    System.Threading.Volatile.Write(ref _forms[i], b);
                }
            }
        }

        return (ConsonantForms)(b & ~FormsRead);
    }

    // TRACE R-TS-0044
    // TRACE R-TS-0052
    // TRACE R-TS-0058
    internal static IndicPlan Build(OpenTypeFont font, ShapeOptions options, IndicScript script, Dictionary<Tag, List<(uint Value, ulong Bit)>> byTag)
    {
        LayoutTable? gsub = font.Gsub;
        LanguageSystem ls = default;
        bool haveLs = gsub is not null && ShapePlan.TryFindLanguageSystem(gsub, options, out ls);
        bool oldModel = haveLs && ChosenTagIsOld(gsub!, options);

        SortedDictionary<int, PlannedLookup> first = new SortedDictionary<int, PlannedLookup>();
        SortedDictionary<int, PlannedLookup> presentation = new SortedDictionary<int, PlannedLookup>();
        SortedDictionary<int, PlannedLookup> discretionary = new SortedDictionary<int, PlannedLookup>();
        Dictionary<Tag, SortedDictionary<int, PlannedLookup>> basic = new Dictionary<Tag, SortedDictionary<int, PlannedLookup>>();
        foreach (Tag t in script.BasicFeatures)
        {
            basic[t] = new SortedDictionary<int, PlannedLookup>();
        }

        if (haveLs)
        {
            if (ls.RequiredFeatureIndex >= 0)
            {
                AddFeature(gsub!, ls.RequiredFeatureIndex, ShapePlan.GlobalBit, 1, first);
            }

            for (int i = 0; i < ls.FeatureIndices.Count; i++)
            {
                int fi = ls.FeatureIndices[i];
                if (fi == ls.RequiredFeatureIndex)
                {
                    continue;
                }

                Tag tag = gsub!.Features.GetTag(fi);
                if (basic.TryGetValue(tag, out SortedDictionary<int, PlannedLookup>? stage))
                {
                    // Basic shaping forms: always on (C4); the positional ones only where their position allows (R-TS-0051).
                    AddFeature(gsub, fi, BitFor(tag, oldModel, script), 1, stage);
                }
                else if (Array.IndexOf(PresentationTags, tag) >= 0)
                {
                    if (tag != Init || script.HasInit)
                    {
                        AddFeature(gsub, fi, tag == Init ? InitBit : ShapePlan.GlobalBit, 1, presentation);
                    }
                }
                else if (Array.IndexOf(AllBasicTags, tag) >= 0)
                {
                    // A basic feature this script's spec does not list: not applied.
                }
                else if (tag == Liga)
                {
                    // TRACE R-TS-0126
                    // 'liga' doesn't apply under an Indic script, not even when asked for (statement 12 Q5 3, 4 and
                    // controls 4, 10, 11; feature table).
                }
                else if (byTag.TryGetValue(tag, out List<(uint Value, ulong Bit)>? settings))
                {
                    SortedDictionary<int, PlannedLookup> target = Array.IndexOf(FirstStageTags, tag) >= 0 ? first : discretionary;
                    foreach ((uint value, ulong bit) in settings)
                    {
                        AddFeature(gsub, fi, bit, value, target);
                    }
                }
            }
        }

        PlannedLookup[][] basicStages = new PlannedLookup[script.BasicFeatures.Length][];
        for (int k = 0; k < script.BasicFeatures.Length; k++)
        {
            basicStages[k] = ToArray(basic[script.BasicFeatures[k]]);
        }

        IndicPlan plan = new IndicPlan(script, oldModel, ToArray(first), basicStages, ToArray(presentation), ToArray(discretionary));
        plan.FontDeclaresScript = Declares(font.Gsub, options);
        if (haveLs)
        {
            plan.PrepareConsonantForms(font, gsub!, ls, options);
        }

        return plan;
    }

    // TRACE R-TS-0068
    // Old model: 'blwf' works on Consonant + Halant (MS-DEVA note), so it would also take the base and its own halant;
    // it applies to the consonants before and after the base only (statement 4 F1 6, 8).
    // TRACE R-TS-0085
    // TRACE R-TS-0112
    // Only where that was observed: Devanagari. Elsewhere, under an old tag, 'blwf' takes the consonants after the base
    // (PostBit), and a consonant before the base takes its half form (old Malayalam La + Virama).
    private static ulong BitFor(Tag tag, bool oldModel, IndicScript script) =>
        tag == Rphf ? RphfBit
        : tag == Half ? HalfBit
        : tag == Pstf || tag == Pref ? PostBit
        : oldModel && tag == Blwf ? (script == IndicScript.Devanagari ? HalfBit | PostBit : PostBit)
        : tag == Blwf && script.BlwfAfterBaseOnly ? PostBit // TRACE R-TS-0089
        : ShapePlan.GlobalBit;

    private static bool Declares(LayoutTable? table, ShapeOptions options)
    {
        ReadOnlySpan<Tag> tags = Layout.ScriptTags.For(options.Script);
        for (int i = 0; table is not null && i < tags.Length; i++)
        {
            if (table.Scripts.TryFind(tags[i], out _))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ChosenTagIsOld(LayoutTable table, ShapeOptions options)
    {
        ReadOnlySpan<Tag> tags = Layout.ScriptTags.For(options.Script);
        for (int i = 0; i < tags.Length; i++)
        {
            if (table.Scripts.TryFind(tags[i], out _))
            {
                // The new tags end in '2' (dev2, bng2, ...); the old ones do not.
                return (tags[i].Value & 0xFF) != '2';
            }
        }

        return false;
    }

    // TRACE R-TS-0048
    // TRACE R-TS-0102
    // Collects what reading a consonant's forms needs: the lookups of each probed feature (with locl), the halant glyph,
    // and scratch state. Nothing is applied yet.
    private void PrepareConsonantForms(OpenTypeFont font, LayoutTable gsub, LanguageSystem ls, ShapeOptions options)
    {
        int halantGlyph = font.CharacterMap.GetGlyph(HalantOf(Script));
        if (halantGlyph == 0)
        {
            return;
        }

        PlannedLookup[] Feature(Tag tag)
        {
            SortedDictionary<int, PlannedLookup> d = new SortedDictionary<int, PlannedLookup>();
            for (int i = 0; i < ls.FeatureIndices.Count; i++)
            {
                Tag t = gsub.Features.GetTag(ls.FeatureIndices[i]);
                if (t == tag || t == Locl)
                {
                    AddFeature(gsub, ls.FeatureIndices[i], ShapePlan.GlobalBit, 1, d);
                }
            }

            return ToArray(d);
        }

        PlannedLookup[][] lookups = new PlannedLookup[Probes.Length][];
        for (int p = 0; p < Probes.Length; p++)
        {
            lookups[p] = Feature(Probes[p].Tag);
        }

        _probe = new ProbeState(font, gsub, lookups, halantGlyph, options.Limits);
    }

    // TRACE R-TS-0048
    // Called under _formsLock.
    private ConsonantForms ReadConsonantForms(int cp)
    {
        ProbeState probe = _probe!;
        byte c = Script.ClassOf(cp);
        if (c != IndicClass.Consonant && c != IndicClass.Ra)
        {
            return ConsonantForms.None;
        }

        OpenTypeFont font = probe.Font;
        int glyph = font.CharacterMap.GetGlyph(cp);
        if (glyph == 0)
        {
            return ConsonantForms.None;
        }

        GdefTable? gdef = font.Gdef;
        GlyphRun run = probe.Run;
        LookupApplier applier = probe.Applier;
        ConsonantForms forms = ConsonantForms.None;
        for (int p = 0; p < Probes.Length; p++)
        {
            if (probe.Lookups[p].Length == 0 || (Probes[p].Form == ConsonantForms.Reph && c != IndicClass.Ra))
            {
                continue;
            }

            // Old model: every feature is tried on Consonant + Halant (MS-DEVA note).
            bool halantFirst = Probes[p].HalantFirst && !OldModel;
            run.Clear();
            run.ResetClusters(0, 1);
            run.Add(Probe(halantFirst ? probe.HalantGlyph : glyph, gdef));
            run.Add(Probe(halantFirst ? glyph : probe.HalantGlyph, gdef));
            applier.Reset(run, font, probe.Limits);
            applier.ApplyGsub(probe.Gsub, probe.Lookups[p], probe.Digest);

            // TRACE R-TS-0081
            // The two glyphs formed a ligature (MS-*: "If these two glyphs form a ligature ... the consonant has the
            // corresponding form"), even when a later lookup of the feature splits it again (old Malayalam 'blwf':
            // La + Virama, then the subscript split into Virama + La).
            if (run.Count == 1 || run[0].Ligated)
            {
                forms |= Probes[p].Form;
            }
        }

        // TRACE R-TS-0092
        // A reph the font makes from Ra + Halant + ZWJ: the three glyphs become one under 'rphf'.
        int zwjGlyph = font.CharacterMap.GetGlyph(0x200D);
        if (c == IndicClass.Ra && zwjGlyph != 0 && probe.Lookups[0].Length != 0)
        {
            run.Clear();
            run.ResetClusters(0, 1);
            run.Add(Probe(glyph, gdef));
            run.Add(Probe(probe.HalantGlyph, gdef));
            run.Add(Probe(zwjGlyph, gdef));
            applier.Reset(run, font, probe.Limits);
            applier.ApplyGsub(probe.Gsub, probe.Lookups[0], probe.Digest);
            if (run.Count == 1)
            {
                forms |= ConsonantForms.RephWithZwj;
            }
        }

        return forms;
    }

    private static GlyphInfo Probe(int glyph, GdefTable? gdef)
    {
        GlyphInfo g = default;
        g.Glyph = glyph;
        g.Mask = ShapePlan.GlobalBit;
        g.Class = gdef is null ? (byte)0 : (byte)gdef.GetGlyphClass(glyph);
        return g;
    }

    internal static int HalantOf(IndicScript script) => script.First + 0x4D;

    private static void AddFeature(LayoutTable table, int featureIndex, ulong bit, uint value, SortedDictionary<int, PlannedLookup> lookups)
    {
        LayoutFeature feature = table.GetFeatureAtDefaultInstance(featureIndex);
        for (int k = 0; k < feature.LookupIndices.Count; k++)
        {
            int li = feature.LookupIndices[k];
            if (li >= table.Lookups.Count)
            {
                continue;
            }

            lookups[li] = lookups.TryGetValue(li, out PlannedLookup old) ? old with { Mask = old.Mask | bit } : new PlannedLookup(li, bit, value);
        }
    }

    private static PlannedLookup[] ToArray(SortedDictionary<int, PlannedLookup> d)
    {
        PlannedLookup[] result = new PlannedLookup[d.Count];
        d.Values.CopyTo(result, 0);
        return result;
    }

    private static Tag[] Tags(params string[] tags) => Array.ConvertAll(tags, Tag.Parse);

    /// <summary>What reading consonant forms needs; its scratch run and applier are used only under the plan's lock.</summary>
    private sealed class ProbeState
    {
        internal ProbeState(OpenTypeFont font, LayoutTable gsub, PlannedLookup[][] lookups, int halantGlyph, ShapingLimits limits)
        {
            Font = font;
            Gsub = gsub;
            Lookups = lookups;
            HalantGlyph = halantGlyph;
            Limits = limits;
            Digest = new LookupDigest(gsub, font.GlyphCount, positioning: false);
        }

        internal OpenTypeFont Font { get; }

        internal LayoutTable Gsub { get; }

        internal PlannedLookup[][] Lookups { get; }

        internal int HalantGlyph { get; }

        internal ShapingLimits Limits { get; }

        internal LookupDigest Digest { get; }

        internal GlyphRun Run { get; } = new GlyphRun();

        internal LookupApplier Applier { get; } = new LookupApplier();
    }
}
