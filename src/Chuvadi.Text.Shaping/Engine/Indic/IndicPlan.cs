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

    private readonly Dictionary<int, ConsonantForms> _forms;

    private IndicPlan(IndicScript script, bool oldModel, PlannedLookup[] first, PlannedLookup[][] basic, PlannedLookup[] presentation, PlannedLookup[] discretionary, Dictionary<int, ConsonantForms> forms)
    {
        Script = script;
        OldModel = oldModel;
        FirstStage = first;
        BasicStages = basic;
        Presentation = presentation;
        Discretionary = discretionary;
        _forms = forms;
    }

    internal IndicScript Script { get; }

    /// <summary>True when GSUB chose an old script tag (R-TS-0044, R-TS-0057).</summary>
    internal bool OldModel { get; }

    internal PlannedLookup[] FirstStage { get; }

    /// <summary>The basic shaping features, one stage each, in the script's order (R-TS-0052).</summary>
    internal PlannedLookup[][] BasicStages { get; }

    internal PlannedLookup[] Presentation { get; }

    internal PlannedLookup[] Discretionary { get; }

    internal ConsonantForms FormsOf(int codePoint) => _forms.TryGetValue(codePoint, out ConsonantForms f) ? f : ConsonantForms.None;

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
                    AddFeature(gsub, fi, BitFor(tag, oldModel), 1, stage);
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

        IndicPlan plan = new IndicPlan(script, oldModel, ToArray(first), basicStages, ToArray(presentation), ToArray(discretionary), new Dictionary<int, ConsonantForms>());
        if (haveLs)
        {
            plan.ReadConsonantForms(font, gsub!, ls, options);
        }

        return plan;
    }

    // TRACE R-TS-0068
    // Old model: 'blwf' works on Consonant + Halant (MS-DEVA note), so it would also take the base and its own halant;
    // it applies to the consonants before and after the base only (statement 4 F1 6, 8).
    private static ulong BitFor(Tag tag, bool oldModel) =>
        tag == Rphf ? RphfBit
        : tag == Half ? HalfBit
        : tag == Pstf || tag == Pref ? PostBit
        : oldModel && tag == Blwf ? HalfBit | PostBit
        : ShapePlan.GlobalBit;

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
    private void ReadConsonantForms(OpenTypeFont font, LayoutTable gsub, LanguageSystem ls, ShapeOptions options)
    {
        int halant = HalantOf(Script);
        int halantGlyph = font.CharacterMap.GetGlyph(halant);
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

        (Tag Tag, ConsonantForms Form, bool HalantFirst)[] probes =
        {
            (Rphf, ConsonantForms.Reph, false),
            (Half, ConsonantForms.Half, false),
            (Pref, ConsonantForms.PreBase, true),
            (Blwf, ConsonantForms.BelowBase, true),
            (Pstf, ConsonantForms.PostBase, true),
        };
        PlannedLookup[][] lookups = new PlannedLookup[probes.Length][];
        for (int p = 0; p < probes.Length; p++)
        {
            lookups[p] = Feature(probes[p].Tag);
        }

        GlyphRun run = new GlyphRun();
        LookupApplier applier = new LookupApplier();
        LookupDigest digest = new LookupDigest(gsub, font.GlyphCount, positioning: false);
        GdefTable? gdef = font.Gdef;
        for (int cp = Script.First; cp <= Script.Last; cp++)
        {
            byte c = Script.ClassOf(cp);
            if (c != IndicClass.Consonant && c != IndicClass.Ra)
            {
                continue;
            }

            int glyph = font.CharacterMap.GetGlyph(cp);
            if (glyph == 0)
            {
                continue;
            }

            ConsonantForms forms = ConsonantForms.None;
            for (int p = 0; p < probes.Length; p++)
            {
                if (lookups[p].Length == 0 || (probes[p].Form == ConsonantForms.Reph && c != IndicClass.Ra))
                {
                    continue;
                }

                // Old model: every feature is tried on Consonant + Halant (MS-DEVA note).
                bool halantFirst = probes[p].HalantFirst && !OldModel;
                run.Clear();
                run.ResetClusters(0, 1);
                run.Add(Probe(halantFirst ? halantGlyph : glyph, gdef));
                run.Add(Probe(halantFirst ? glyph : halantGlyph, gdef));
                applier.Reset(run, font, options.Limits);
                applier.ApplyGsub(gsub, lookups[p], digest);
                if (run.Count == 1)
                {
                    forms |= probes[p].Form;
                }
            }

            if (forms != ConsonantForms.None)
            {
                _forms[cp] = forms;
            }
        }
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
}
