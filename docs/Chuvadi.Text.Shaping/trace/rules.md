# Chuvadi.Text.Shaping — trace log (D-74)

Every behaviour rule in the code carries a `// TRACE R-TS-nnnn` tag. Each entry says what the rule is,
where it comes from, and which files carry the tag. The check in `tests/Chuvadi.Text.Shaping.Tests`
(TraceLogTests) fails when a tag has no entry or an entry names a file that does not carry its tag.
The log is append-only: a changed rule gets a new entry that says which entry it supersedes.
Experiments against the corpus are recorded in `../experiments/` (none yet: phase 0 has no shaping
rules inferred from the corpus).

Source types: **spec** (public specification or Unicode data file, read 2026-11-01, see sources.md),
**decision** (Chuvadi design decision; behaviour-visible ones are listed for Arun's approval),
**technique** (engineering with no shaping content).

Short names:
- UAX44 = Unicode Standard Annex #44, Unicode Character Database, https://www.unicode.org/reports/tr44/
- UAX15 = Unicode Standard Annex #15, Unicode Normalization Forms, https://www.unicode.org/reports/tr15/
- TUS = The Unicode Standard, Version 17.0, Chapter 3 "Conformance" (read for phase 0). The data is now UCD 18.0.0; the normalization rules cited are checked against NormalizationTest.txt 18.0.0
- UCD = the Unicode Character Database 18.0.0 files in tools/ucd/18.0.0/ (17.0.0 until 2026-11-05, D-190)

## R-TS-0001
- Rule: General_Category and Canonical_Combining_Class come from UnicodeData.txt fields 2 and 3; a "<…, First>" / "<…, Last>" pair gives one value to the whole range; code points not listed are Cn with class 0. The UCD version is read from the first line of Scripts.txt. Category order in the tables: Cn first, then the order of UAX44 Table 12.
- Source: spec. UAX44 §4.2.3 "Code Point Ranges" (First/Last pairs in UnicodeData.txt), §4.2.9 "Default Values" (unassigned = Cn, class 0), §5.7.1 "General Category Values" (Table 12); UnicodeData.txt field order per UAX44 §5.3 "Property Definitions".
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs, src/Chuvadi.Text.Shaping/Unicode/UnicodeData.cs

## R-TS-0002
- Rule: Canonical decomposition mappings are UnicodeData.txt field 5 when it has no "<tag>" (tagged mappings are compatibility mappings and are left out). Primary composites are the two-character canonical decompositions, excluding Full_Composition_Exclusion: CompositionExclusions.txt, singletons (one-character mappings) and non-starter decompositions (the character or its first mapped character has a non-zero combining class).
- Source: spec. UAX44 §5.7.3 "Character Decomposition Mapping", §5.7.5 "Decompositions and Normalization", and the Full_Composition_Exclusion derivation (DerivedNormalizationProps.txt header: exclusions + singletons + non-starter decompositions); TUS §3.11 D113 "Full composition exclusion", D114 "Primary composite"; CompositionExclusions.txt.
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs, src/Chuvadi.Text.Shaping/Unicode/UnicodeData.cs

## R-TS-0003
- Rule: Indic_Syllabic_Category and Indic_Positional_Category are read from their files (code point or range; value); unlisted code points get the defaults Other and NA.
- Source: spec. UAX44 §4.2.1 "Data Fields", §4.2.3 "Code Point Ranges", §4.2.9 "Default Values"; the @missing lines in IndicSyllabicCategory.txt and IndicPositionalCategory.txt.
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs

## R-TS-0004
- Rule: Default_Ignorable_Code_Point is read from DerivedCoreProperties.txt.
- Source: spec. UAX44 §5.3 "Property Definitions" (Default_Ignorable_Code_Point), §4.2.7 "Binary Property Values"; DerivedCoreProperties.txt.
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs

## R-TS-0005
- Rule: The Script property comes from Scripts.txt (long names), mapped to ISO 15924 codes through the "sc" lines of PropertyValueAliases.txt; unlisted code points are Zzzz (Unknown).
- Source: spec. UAX44 §5.8.2 "Property Value Aliases" (PropertyValueAliases.txt, sc entries), §4.2.9 "Default Values"; the @missing line of Scripts.txt (Unknown).
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs, src/Chuvadi.Text.Shaping/Script.cs

## R-TS-0006
- Rule: Per-code-point properties are stored in three-stage lookup tables (4096-code-point pages, 64-code-point blocks, byte values) with identical blocks and pages shared; the property tuple (general category, combining class, the two Indic categories, default-ignorable) is one record index per code point.
- Source: technique (compact table layout; no Unicode semantics).
- Code: tools/Chuvadi.Text.Shaping.UcdGen/Program.cs, src/Chuvadi.Text.Shaping/Unicode/UnicodeData.cs

## R-TS-0007
- Rule: Hangul syllables decompose and compose algorithmically (SBase U+AC00, LBase U+1100, VBase U+1161, TBase U+11A7, LCount 19, VCount 21, TCount 28).
- Source: spec. TUS §3.12 "Conjoining Jamo Behavior", §3.12.2 "Hangul Syllable Decomposition", §3.12.3 "Hangul Syllable Composition" (constants and arithmetic).
- Code: src/Chuvadi.Text.Shaping/Unicode/Normalization.cs

## R-TS-0008
- Rule: Canonical ordering: in each run of characters with non-zero combining class, sort by combining class, keeping characters of equal class in their original order.
- Source: spec. TUS §3.11 D108 "Reorderable pair", D109 "Canonical Ordering Algorithm".
- Code: src/Chuvadi.Text.Shaping/Unicode/Normalization.cs

## R-TS-0009
- Rule: Canonical composition: after full canonical decomposition and ordering, each character C is combined with the last starter S when C is not blocked from S (no character between them has class 0 or a class >= C's class; a starter directly after S is not blocked) and a primary composite of S and C exists; the composite replaces S and C is removed.
- Source: spec. TUS §3.11 D115 "Blocked", D116 "Non-blocked pair", D117 "Canonical Composition Algorithm"; TUS §3.12.3 "Hangul Syllable Composition". Verified with NormalizationTest.txt (all parts; every other code point unchanged).
- Code: src/Chuvadi.Text.Shaping/Unicode/Normalization.cs

## R-TS-0010
- Rule: One ShapingFont per OpenTypeFont, kept in a ConditionalWeakTable so it lives exactly as long as the font; per-font shaping data is built once and reused (CONTRACT.md "Repeated calls should be fast"; design note v1 T2).
- Source: decision (approved S6 / T2).
- Code: src/Chuvadi.Text.Shaping/ShapingFont.cs

## R-TS-0011
- Rule (phase 0): each code point maps through the font's character map to one glyph with its 'hmtx' advance and no offsets; its cluster is the UTF-16 index of the code point in the text passed in. Superseded in later phases by the full pipeline.
- Source: decision. Cluster unit: D-66 (UTF-16 indices) and CONTRACT.md `Cluster`; positions in exact font units: D-67.
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0012
- Rule: The run is read as UTF-16. A high surrogate followed by a low surrogate inside the run is one code point; any other surrogate (including half of a pair cut by the run's boundary) is read as U+FFFD.
- Source: spec/decision. CONTRACT.md "An unpaired surrogate is treated as U+FFFD"; TUS §3.9 D91 (UTF-16 code unit sequences), TUS §3.9.6 "U+FFFD Substitution of Maximal Subparts". A pair cut by the run boundary being unpaired: decision.
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0013
- Rule: A script is looked up in a font's script list by its OpenType tags, in order: Devanagari dev2 then deva, Bengali bng2/beng, Gurmukhi gur2/guru, Gujarati gjr2/gujr, Odia ory2/orya, Tamil tml2/taml, Telugu tel2/telu, Kannada knd2/knda, Malayalam mlm2/mlym; Latin latn; any other script its ISO 15924 code in lower case. Common, Inherited and Unknown have no tags of their own. The default script tag is DFLT. The tag arrays are built once, so a lookup does not allocate.
- Source: spec + decision. OpenType 1.9.1 "Script tags" registry (each Indic script has a "v.2" tag alongside its original tag; "DFLT" is the default script; the other scripts' tags are their ISO 15924 codes in lower case). Trying the v.2 tag first, then the original one (so fonts with only the original tags still work; the oldtags gate set checks this): decision, listed for Arun in the phase-1 report (rule 5 item L1).
- Code: src/Chuvadi.Text.Shaping/Layout/ScriptTags.cs

## R-TS-0014
- Rule: Shaping reports typed diagnostics on the result (GlyphBuffer.Diagnostics, ShapedRun.Diagnostics), each kind at most once per call, in the order first found; the list is empty, with nothing allocated, when there is nothing to report. MissingGlyph: a code point with no glyph in the font (glyph 0 used); the message names the first such code point and its UTF-16 index.
- Source: decision D-195 → D-246 (Arun): typed diagnostics, MissingGlyph and ScriptNotInFont first, once per call, no allocation when none.
- Code: src/Chuvadi.Text.Shaping/GlyphBuffer.cs, src/Chuvadi.Text.Shaping/TextShaper.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0015
- Rule: ScriptNotInFont is reported when the font has a GSUB or GPOS table and neither lists any of the requested script's tags (R-TS-0013). It is not reported for Common, Inherited or Unknown, nor for a font with no layout tables (nothing to choose between).
- Source: decision D-246; what "lists" means: OpenType 1.9.1 chapter2 "Script List Table and Script Record" (a font without the script's tag uses its DFLT script, or no script, for that text).
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0016
- Rule: The language system is chosen per layout table: the first of the script's tags (R-TS-0013) the table lists, else DFLT; within that script, the requested language tag if listed, else the script's default language system. A table with neither the script nor DFLT contributes no features.
- Source: spec. OpenType 1.9.1 chapter2 "Script List Table and Script Record" (DFLT is used when no script table is present for the specific script), "Script Table and Language System Record" (the default language system is used "in the absence of language-specific information"; one or the other is used, "but not both").
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs

## R-TS-0017
- Rule: Features for the default path: always on rvrn, rlig, rclt, curs, dist, abvm, blwm; on by default (switched off by a setting with value 0) ccmp, locl, calt, liga, cpsp, kern, mark, mkmk. Settings apply in order after these; a later setting for the same tag and range replaces an earlier one. A setting with a range gets its own mask bit, at most 63 bits in all (bit 0 is the global bit); settings past that are ignored.
- Source: spec + decision. OpenType 1.9.1 featuretags registry ("UI suggestion" and "Application interface" notes: ccmp, locl, rlig, rclt, rvrn, curs, dist, abvm, blwm on by default or required; calt, liga, kern, mark, mkmk on by default) and the contract's default list (P4 a, D-188). Which ones can be switched off, and the 63-bit cap: decision E5 a (D-319), listed for Arun (rule 5).
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs

## R-TS-0018
- Rule: The lookups of every chosen feature, plus the language system's required feature, are gathered into one list in LookupList index order; a lookup referenced by several features applies to the union of their masks. A feature's lookups are read at the default instance (FeatureVariations, R-OT entries in Chuvadi.OpenType). An alternate value is carried per lookup.
- Source: spec. OpenType 1.9.1 chapter2 "Language System Table" (requiredFeatureIndex), "Feature List Table" (the client "arranges the indices numerically into their LookupList order"), "Lookup List Table" ("If the different features have been applied to different glyph sub-sequences … each lookup is applied only to the sub-sequence to which the feature … was applied").
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs

## R-TS-0019
- Rule: Automatic fractions: a run of decimal digits, U+2044 FRACTION SLASH, a run of decimal digits gets 'frac' on the whole span, 'numr' on the digits before the slash and 'dnom' on the digits after. Off when a global setting frac=0 is given.
- Source: spec + decision. OpenType 1.9.1 featuretags 'frac' ("the application … identifies … numerators and denominators"), 'numr', 'dnom'; UCD General_Category Nd (decimal digits). Automatic marking and the frac=0 switch: decision E7 a (D-319).
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0020
- Rule: Glyph skipping while matching: default ignorables are skipped in GPOS (in Indic text a ZWJ stops some mark attachments, R-TS-0076); in GSUB all default ignorables except ZWJ and ZWNJ are skipped. Then the lookup flags: IGNORE_BASE_GLYPHS, IGNORE_LIGATURES, IGNORE_MARKS by GDEF class; USE_MARK_FILTERING_SET skips marks not in the set; a non-zero mark attachment type skips marks of any other attachment class. The current glyph is never skipped by flags.
- Source: spec + decision. OpenType 1.9.1 chapter2 "Lookup Table" (LookupFlag bits, markFilteringSet; "Lookup flags affect pattern matching for other glyphs in the input sequence but not the current glyph"); GDEF "Glyph Class Definition Table", "Mark Attachment Class Definition Table", "Mark Glyph Sets Table". Ignorables: UAX44 Default_Ignorable_Code_Point; letting GSUB see ZWJ/ZWNJ: decision E8 a (D-319), listed for Arun (rule 5).
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0021
- Rule: Single substitution replaces the current glyph by its substitute and keeps its cluster and other properties; the GDEF class is re-read for the new glyph.
- Source: spec. OpenType 1.9.1 GSUB "Lookup Type 1: Single Substitution Subtable"; GDEF "Glyph Class Definition Table".
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0022
- Rule: Ligature substitution: the first ligature in the set whose components match (skipping per R-TS-0020) replaces them; skipped marks between components stay, in order, after the ligature and take its ligature ID and the number of the component they followed; the clusters of the span it covers are merged (R-TS-0047), so the ligature and those marks take the smallest. The ligature glyph is marked as a ligature for mark-to-mark (R-TS-0026), and in Indic text it is the base when any component was.
- Source: spec + decision. OpenType 1.9.1 GSUB "Lookup Type 4: Ligature Substitution Subtable" (ligatures in preference order; component glyphs). Mark component numbering (for mark-to-ligature, GPOS "Lookup Type 5") and the cluster rule (contract clusters, D-66): decision.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0023
- Rule: Reverse chaining single substitution (type 8, also inside an extension lookup) is applied from the end of the run to the start, one glyph at a time.
- Source: spec. OpenType 1.9.1 GSUB "Lookup type 8 subtable: reverse chained contexts single substitution" ("processing of input glyph sequence goes from end to start").
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0024
- Rule: Single adjustment adds its value record (x placement, y placement, x advance) to the current glyph at the default instance.
- Source: spec. OpenType 1.9.1 GPOS "Lookup Type 1: Single Adjustment Positioning Subtable", "Value Record".
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0025
- Rule: Cursive attachment joins the current glyph's exit anchor to the next (filtered) glyph's entry anchor: the current glyph's advance becomes exit.X − entry.X (left to right) and the next glyph is attached with the y difference.
- Source: spec. OpenType 1.9.1 GPOS "Lookup Type 3: Cursive Attachment Positioning Subtable" (entry and exit anchors aligned).
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0026
- Rule: Mark attachment: mark-to-base attaches to the previous glyph that is neither a mark nor ignorable; mark-to-ligature to the previous ligature, on the component the mark follows; mark-to-mark to the previous filtered glyph when it is a mark of the same ligature ID and component, where a mark glyph that a ligature substitution produced counts as ligature ID 0 (a ligated mark such as an Indic below-base form takes marks like any mark). The mark anchor is aligned with the base's anchor for the mark's class.
- Source: spec + decision. OpenType 1.9.1 GPOS "Lookup Type 4: Mark-to-Base", "Lookup Type 5: Mark-to-Ligature", "Lookup Type 6: Mark-to-Mark Attachment Positioning Subtable" ("the mark2 glyph … is the glyph preceding the mark1 glyph in glyph string order (skipping glyphs according to LookupFlags)"), "Mark Array Table". The spec doesn't say how a ligated mark compares; ID 0 for it: decision (phase 2), listed for Arun under rule 5.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0027
- Rule: A mark positioned by mark attachment gets advance 0 (E9 b); after GPOS every attached glyph's offset is resolved against the glyph it is attached to: y adds the parent's y offset, x adds the parent's x offset and subtracts the advances from the parent up to the glyph before it.
- Source: spec + decision. OpenType 1.9.1 GPOS "Lookup Type 4" ("Placement of the base glyph and advances of both glyphs are not affected"); zeroing the advance anyway: decision E9 b (D-319), listed for Arun (rule 5). Offset resolution: technique (the contract's offsets are relative to the pen position).
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0028
- Rule: Sequence and chained sequence context, formats 1 to 3, in GSUB and GPOS: the first matching rule wins; backtrack is matched backwards and lookahead forwards, with the lookup's flags; the sequence lookup records are applied in order, each on the result of the one before, with later positions moved by the change in length.
- Source: spec. OpenType 1.9.1 chapter2 "Sequence context format 1: simple glyph contexts", "Sequence context format 2: class-based glyph contexts", "Sequence context format 3: coverage-based glyph contexts", "Chained sequence context format 1: simple glyph contexts" (and formats 2 and 3), "Sequence lookup record" ("processed in order, and each applies to the results of the actions indicated by the preceding record"; "Lookup flags affect matching in backtrack and lookahead sequences").
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0029
- Rule: After GSUB, every default ignorable still in the run becomes the font's space glyph (glyph 0 when the font has none) with advance 0 and no GDEF class; every other glyph takes its 'hmtx' advance.
- Source: spec + decision. UAX44 Default_Ignorable_Code_Point (not rendered); OpenType 1.9.1 hmtx. The space glyph and zero advance: decision E8 a (D-319), as observed in the black-box statement docs/Chuvadi.Text.Shaping/inputs/d345-joiners-statement.md.
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0030
- Rule: When a limit stops shaping (R-TS-0040), the run is returned as shaped so far and LimitReached is reported once.
- Source: decision E12 (D-319).
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0031
- Rule: Initial clusters (level 0): a combining mark (General_Category Mn, Mc, Me) or ZWJ joins the cluster of the character before it; ZWNJ, a joiner at the start of the run and every other character start their own cluster (the UTF-16 index of the character).
- Source: spec + decision. UAX44 General_Category; contract clusters (D-66). ZWJ joining the cluster before it and ZWNJ starting its own: decision E3 b (D-345), resting on the black-box statement docs/Chuvadi.Text.Shaping/inputs/d345-joiners-statement.md.
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0032
- Rule: Normalisation against the font, one cluster at a time: a single character the font maps is kept; otherwise the cluster is fully decomposed, put into canonical order and recomposed only into characters the font maps. The result is used when the font maps all of it or it leaves fewer characters without glyphs than the text as given; otherwise the text as given is used, still put into canonical order (D-354).
- Source: spec + decision. TUS §3.11 (R-TS-0008, R-TS-0009; canonical equivalence of reordered marks). Composition limited to the font and the choice between the two forms: decision E2 b (D-319). Canonical order on the kept text: the black-box statement docs/Chuvadi.Text.Shaping/inputs/d345-fallback-statement.md ("marks are first put into canonical order"), D-354; approved D-361 (only the shaped glyph order changes, the stored text never).
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0033
- Rule: Legacy 'kern' table, only when the font has no GPOS and 'kern' is on: horizontal format 0 subtables that are not cross-stream or minimum add their pair value to the first glyph's advance (an override subtable replaces the sum so far); default ignorables are skipped.
- Source: spec + decision. OpenType 1.9.1 kern ("kern Table Format 0", coverage bits horizontal, minimum, cross-stream, override). Only without GPOS: decision E10 (D-319).
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0034
- Rule: Each shaping font keeps at most 16 shape plans, keyed by the options' script, language, default-features switch and feature settings; the least recently used is dropped. Access is locked.
- Source: decision E11 b (D-319).
- Code: src/Chuvadi.Text.Shaping/ShapingFont.cs

## R-TS-0035
- Rule: The nine Indic scripts (Devanagari, Bengali, Gurmukhi, Gujarati, Odia, Tamil, Telugu, Kannada, Malayalam) keep the phase-0 mapping (R-TS-0011) until their shaping model is built; every other script uses the default engine. Narrows R-TS-0011.
- Source: decision E1 (D-319).
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0036
- Rule: A space character the font has no glyph for takes the font's space glyph with a width by kind, rounded to nearest: U+2000, U+2002 1/2 em; U+2001, U+2003, U+3000 1 em; U+2004 1/3; U+2005 1/4; U+2006 1/6; U+2009 1/5; U+200A 1/16; U+202F 1/8; U+205F 4/18; U+00A0 the space glyph's advance; U+2007 the advance of the digit zero, else the space's; U+2008 the advance of the full stop, else the space's. U+1680 is not replaced. No MissingGlyph is reported for a replaced space (a real glyph is drawn; D-363).
- Source: spec + statement. TUS chapter 6 §6.2 "General Punctuation", Table 6-2 "Unicode Space Characters" (en, em, three-, four-, six-per-em, thin, figure, punctuation, no-break, medium mathematical). Hair space 1/16 and narrow no-break space 1/8 (the standard gives no number) and the rounding: the black-box statement docs/Chuvadi.Text.Shaping/inputs/d345-fallback-statement.md, decision D-354 b. Applies only when the font lacks the glyph (rule 5).
- Code: src/Chuvadi.Text.Shaping/Engine/Fallback.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0037
- Rule: In a font with no GPOS table, a combining mark that maps to glyph 0 gets advance 0 and keeps its base's cluster. Horizontally it is centred on its base's advance (x = base start + advance/2 − the mark's ink centre, the half rounded toward zero); the right classes (216, 222, 226, 232) put the mark's ink right edge at the end of the base's advance, the left classes (200, 218, 224, 228) its ink left edge at the start, the double classes (233, 234) centre on the end of the base's advance. Vertically, by canonical combining class with a gap of 1/16 em rounded down: above classes (228, 230, 232, 234) one gap above the base's ink top or the previous above mark; attached above (214, 216) touching; below classes (218, 220, 222, 233) one gap below the base's ink bottom or the previous below mark; attached below (200, 202) touching; overlay and others y 0. A mark with no base in its cluster is moved back by its own advance.
- Source: spec + statement. TUS chapter 3 §3.11 (canonical combining classes), chapter 5 "Rendering Nonspacing Marks" (marks stack outward from the base by position). The distances, the per-class placements and the no-GPOS scope: the black-box statement docs/Chuvadi.Text.Shaping/inputs/d345-fallback-statement.md, decision D-354 b; centring on the advance rather than the ink box, and the horn's right edge at the end of the advance: the corrected statement docs/Chuvadi.Text.Shaping/inputs/fallback-narrow-base-statement.md, which replaces the first statement's "ink box". The classes 222, 226, 232 and the left classes follow the same reference by analogy (the statement covers 216 only); the rounding of an odd half advance is not settled by either statement. Applies only when the font lacks the glyph and the font has no GPOS table (rule 5, approved D-361).
- Code: src/Chuvadi.Text.Shaping/Engine/Fallback.cs, src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0038
- Rule: Multiple substitution replaces the current glyph by its sequence, every glyph keeping the cluster; an empty sequence deletes the glyph. Alternate substitution picks alternate number value − 1 (value 1 is the first); a value past the set leaves the glyph unchanged (no substitution).
- Source: spec + decision. OpenType 1.9.1 GSUB "Lookup type 2 subtable: multiple substitution", "Lookup type 3 subtable: alternate substitution"; featuretags 'aalt', 'salt' (the alternate chosen by the application). The spec does not say what a value past the set does; leaving the glyph: decision D-363. An empty sequence is out of spec (GSUB: "The use of multiple substitution for deletion of an input glyph is prohibited. The glyphCount value must always be greater than 0."); deleting the glyph when a font has one anyway, as lenient handling of a broken font: decision D-363.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0039
- Rule: Pair adjustment applies the first value record to the current glyph and the second to the next filtered glyph; matching continues from the second glyph when it has no value record of its own, else after it.
- Source: spec + decision. OpenType 1.9.1 GPOS "Lookup Type 2: Pair Adjustment Positioning Subtable" (formats 1 and 2). Where matching continues: decision.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0040
- Rule: Limits: lookups nested deeper than MaxNestingDepth (default 16) are not applied; the operations budget is the larger of MinOperations (16 384) and MaxOperationsPerGlyph (64) times the glyph count; when it runs out shaping stops. Each attempt to apply a lookup at a glyph costs one operation; a glyph the lookup cannot start at (R-TS-0042) costs nothing.
- Source: decision E12 (D-319). OpenType 1.9.1 chapter2 "Sequence Lookup Record" (nested lookups) shows the recursion being bounded.
- Code: src/Chuvadi.Text.Shaping/ShapingLimits.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0041
- Rule: One GSUB pass and then one GPOS pass, each applying its lookups in LookupList order, every lookup over the whole run before the next starts; each lookup applies only to glyphs whose mask carries one of its features' bits.
- Source: spec. OpenType 1.9.1 chapter2 "Feature List Table" ("processes the lookups … in the order the lookup definitions occur in the LookupList"), "Lookup List Table"; GSUB "Lookup List Table" ("apply the lookups in the order given"). One pass each: decision E6 (D-319).
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0042
- Rule: Per font and layout table, each lookup keeps a lazily filled glyph set (pages of 256 glyphs): whether any of its subtables covers the glyph with the coverage the current glyph is tested against (GSUB 1 to 4 and 8 their coverage, 5 and 6 the context coverage; GPOS 1 to 3 their coverage, 4 to 6 the mark coverage, 7 and 8 the context coverage; extensions resolved). The top-level pass skips a glyph the lookup cannot start at; nested lookups are not filtered. No result changes.
- Source: technique, decision E11 (D-319: per-lookup glyph bit sets). That the current glyph must be in the subtable's (first) coverage for the subtable to apply: OpenType 1.9.1 chapter2 "Coverage Table" and each lookup type's description.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupDigest.cs, src/Chuvadi.Text.Shaping/ShapingFont.cs

## R-TS-0043
- Rule: Devanagari, Gujarati, Gurmukhi, Bengali and Odia use the Indic engine. Tamil, Telugu, Kannada and Malayalam keep the phase-0 mapping until phase 3. Every other script uses the default engine. Narrows R-TS-0035.
- Source: decision D-205 (phase table), D-386 (scope and order).
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0044
- Rule: GSUB tries the new tags (dev2, gjr2, gur2, bng2, ory2) first, then the old ones (deva, gujr, guru, beng, orya), then DFLT (R-TS-0013 order). The tag GSUB chose sets the model: a new tag the new model, an old tag the old model (R-TS-0057); DFLT, or no GSUB, the new model. GPOS chooses its own tag in the same order; the model doesn't change that.
- Source: spec + decision. MS-DEVA "Retrieving dynamic character properties" (note on old shaping-engine implementations), Appendix A "Writing System Tags"; OpenType scripttags registry. GPOS choosing its own tag: OpenType 1.9.1 chapter2 "Script List Table" (each table has its own script list). DFLT and no GSUB giving the new model: decision C5 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0045
- Rule: A character's syllable class comes from UCD Indic_Syllabic_Category: Consonant, Consonant_Dead and Consonant_With_Stacker → C (Ra where the code point is the script's Ra: U+0930, U+0AB0, U+0A30, U+09B0, U+09F0, U+0B30); Consonant_Placeholder and Number (digits, the ASCII digits too) → placeholder; Vowel_Independent → V; Avagraha → a base of its own (R-TS-0066); Nukta → N; Virama → H; Vowel_Dependent and Consonant_Medial → M; Bindu (a mark), Visarga, Gemination_Mark and Syllable_Modifier (U+09FE) → SM, and a Bindu that is a letter (U+09FC) → the avagraha's class (R-TS-0066); Cantillation_Mark and Tone_Mark → VD; U+0952 → A; U+200C, U+200D → ZWNJ, ZWJ; U+00A0 → placeholder; U+25CC → dotted circle. A combining mark of the script's block with no category (U+0953, U+0954) → VD. Everything else is outside the syllable grammar.
- Source: spec + statement + decision. MS-* "Find next syllable" legend (C, V, N, H, ZWNJ, ZWJ, M, SM, VD, A, NBSP); UCD IndicSyllabicCategory.txt 18.0.0; categories from UCD with a small override table: decision C7 (D-386). Digits as bases: inputs/phase2-blackbox-statement-3.md G1 (with its controls; Latin letters stay outside, Q2 21). Consonant_Medial (Gurmukhi yakash) as M: statement 3 G3 8, 9. A mark with no category needing a base like a vedic sign: inputs/phase2-blackbox-statement.md Q2 (every mark without a base gets a dotted circle).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0046
- Rule: From the current position, the first pattern that applies, taken as far as it goes:
  - consonant syllable: `[Ra+H] + C+{N} + {H+[ZWNJ|ZWJ]+C+{N} | [ZWNJ|ZWJ]+H+C+{N}} + tail`;
  - vowel syllable: `[Ra+H] + V+{N} + [[ZWJ|ZWNJ]+H+C | ZWJ+C] + tail`;
  - stand-alone syllable: the same with a placeholder (NBSP, a digit, a typed U+25CC) in place of V (R-TS-0056);
  - tail: `[ZWNJ|ZWJ]` before a matra or modifier, then either `H+[ZWNJ|ZWJ]` or `{M}+[N]+[H]`, then `{SM}`, then `{VD|A}`. Before the matras, the signs of R-TS-0067 may stand; the yakash isn't an M after a matra; the Gurmukhi udaat and nasal signs follow R-TS-0067; an avagraha base takes no M but U+0B55 (R-TS-0066).

  Nuktas, matras, modifiers and vedic signs may repeat; every one stays in the syllable (statement Q2 9, 10, 20, 27; statement 3 G2, G3 4, 10, 11). A second halant (Q2 11; statement 3 G3 7), a matra after a halant, modifier, vedic sign or anudatta (statement 3 G3 1, 2, 3, 5), and a "Do Not Use" vowel spelling (R-TS-0060) end the syllable; what follows is a broken syllable (R-TS-0055). The spec's `[A]` slot straight after the base is not used: an anudatta there followed by a matra breaks the syllable (statement 3 G3 1). A character no pattern starts on, and that is not a mark, passes through as its own one-character run. The new-model split of Ra H Ra H C (Q1 20) is **pending** (follow-up F1).
- Source: spec + statement. MS-DEVA "Find next syllable in the input" (patterns and legend); the same patterns in MS-GUJR, MS-GURU, MS-BENG, MS-ORYA. The spec's constraints allow one matra of each class and one syllable modifier; the statements show repeats staying in the syllable, so the matcher follows them: inputs/phase2-blackbox-statement.md Q2 9, 10, 11, 20, 27; inputs/phase2-blackbox-statement-3.md G2, G3, G5 (a joiner between the base and a matra or modifier gives no circle).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0047
- Rule: Clusters start as R-TS-0031 sets them (level 0). Inside Indic text they are then merged only where glyphs combine or move: a ligature merges the clusters of everything it covers (R-TS-0022); after final reordering, a glyph that ends up before glyphs that came before it in the text merges the clusters from its new place to the last of them. Merging is a union over source clusters, so a later merge also joins glyphs that took part in an earlier one; each glyph's output cluster is the smallest UTF-16 index in its group. Nothing else merges: a syllable with no ligature and no movement keeps the R-TS-0031 clusters (a ZWNJ opens its own cluster with the mark after it, statement 3 G5 2, 4; the consonant after halant + ZWJ opens its own, G8). The default engine merges through the same union, which gives the R-TS-0022 result unchanged there.
- Source: statement + decision. inputs/phase2-blackbox-statement.md Q1 8, 9 (the stretch a moved glyph crossed shares one cluster), Q1 15, Q2 15; inputs/phase2-blackbox-statement-3.md G5, G8; contract clusters (D-66) and level 0 (D-345). The union over source clusters: technique, so that the result doesn't depend on the order merges happen in.
- Code: src/Chuvadi.Text.Shaping/Engine/GlyphRun.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0048
- Rule: For each consonant of the script, once per font and model: apply locl together with rphf (Ra only) and with half to Consonant + Halant, and locl together with each of pref, blwf and pstf to Halant + Consonant (old model: all of them to Consonant + Halant). The consonant has that form when the two glyphs become one. A consonant can have several forms. Cached in the plan.
- Source: spec. MS-DEVA "Retrieving dynamic character properties from Indic fonts" (features, sequences, "if these two glyphs form a ligature, with no additional glyphs in context"; "for fonts that support the old implementation, all features are applied to Consonant + Halant sequences"). Caching: technique (E11).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0049
- Rule: Reph: a syllable starting with Ra + Halant, with no joiner after the halant, where the font gives Ra a reph form and a consonant, vowel or placeholder follows. Base: from the end of the syllable backwards, skip a consonant that has a below-base form and follows a halant (a joiner may stand between), and one with a post-base form that follows a halant when no below-base consonant has been skipped yet; the first consonant reached that is not skipped is the base, else the first consonant after the reph. In a vowel or stand-alone syllable the vowel or placeholder is the base.
- Source: spec. MS-DEVA "Find base consonant", "Identify key positions inside syllable" ("post-base forms must follow below-base forms"), "Effect of ZWJ, ZWNJ and NBSP" ("use of either joiner ... should prevent formation and re-ordering of reph").
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0050
- Rule: Before any feature, the two-part matras U+09CB, U+09CC, U+0B48, U+0B4B, U+0B4C are split into their parts (canonical decomposition), whatever E2 chose. Then each syllable is sorted, keeping typed order within a position, by position: reph; pre-base matras; pre-base consonants; base; AfterMain; above-base consonants; BeforeSub; below-base consonants; AfterSub; BeforePost; post-base consonants; AfterPost; end. A halant or joiner before a consonant after the base takes that consonant's position; a nukta, halant or joiner otherwise goes with the glyph before it; vedic signs and anudatta go to the end; syllable modifiers never move before an earlier modifier (statement 3 G3 10, 11). Matra and modifier positions per script (pre-base matras are BeforeHalf in every table):
  - Devanagari: reph BeforePost; every other matra AfterSub, the later additions (U+093A, U+093B, U+094F, U+0955 to U+0957) too.
  - Gujarati: reph AfterPost (not the spec's BeforePost: it goes after the right-side and below matras, statement 3 G6 1, 2, 5); 0AC5, 0AC7, 0AC8 AfterSub; 0AC1 to 0AC4, 0AE2, 0AE3, 0ABE, 0AC0, 0AC9, 0ACB, 0ACC and unlisted matras AfterPost; the shadda 0AFB keeps its typed place (R-TS-0067).
  - Gurmukhi: reph BeforeSub; every matra and 0A01, 0A02, 0A70, 0A71 AfterPost (the spec puts 0A47, 0A48, 0A4B, 0A4C AfterSub; they come after the post-base Ya, statement 3 G7).
  - Bengali: reph AfterSub; 09C1 to 09C4, 09E2, 09E3 AfterSub; 09BE, 09C0, 09D7, 0981 AfterPost.
  - Odia: reph AfterMain; 0B3F, 0B56 AfterMain; 0B41 to 0B43 AfterSub; 0B3E, 0B40, 0B57 AfterPost; 0B01 BeforeSub.
  - Bengali and Odia matras the table doesn't list: a below sign AfterSub (U+0B44 with 0B41 to 0B43), a right sign AfterPost; a top sign in Odia AfterMain, the class of the table's top signs 0B3F and 0B56 (U+0B53, U+0B54, R-TS-0070), except U+0B55, which keeps its typed place (statement 3 G9); a top sign in Bengali keeps its typed place.
  - Other modifiers: end.
- Source: spec + statement. The consonant positions (R-2): MS-* "Identify key positions inside syllable": "Syllable structure consists of the following parts: Reph + HalfConsonant(s) + MainConsonant(s) + BelowBaseConsonant(s) + PostBaseConsonant(s) + PreBaseReorderingRa + MatrasAndSigns", "The consonant parts include all associated halants and nuktas" (the halant before a consonant after the base takes its position), and "All other elements are classified by their position relative to the base: pre-base (half forms and reordering pre-base Ra forms), below-base, above-base and post-base"; the above-base consonant is the reph only (MS-DEVA glossary "Above-base form of consonants": "only the consonant Ra has an above-base form, known as 'reph'"), so no consonant takes AboveBase after the base. The matra positions: MS-* "Decompose and reorder Matras" ("Before first half form in the syllable", "After subjoined consonants", "After post-form consonant", "After main consonant (for above marks)"), "Character reordering Classes for {script}" (the MS-GUJR table prints "0AC" for 0AC7, read from its row "0AC5, 0AC, 0AC8" and the Gujarati block); TUS-12 for the two-part vowels (12.2 Bengali, 12.5 Oriya); UCD IndicPositionalCategory.txt 18.0.0 for the side of unlisted matras. The three departures from the tables: inputs/phase2-blackbox-statement-3.md G6, G7, G9; the Gujarati shadda and the Odia top signs: inputs/phase2-blackbox-statement-4.md H5, H8, H9 (R-TS-0067, R-TS-0070). Decomposition regardless of E2: plan change 7 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0051
- Rule: rphf applies only to the reph's Ra + Halant; half only to the glyphs before the base, and to the base, its halant and the ZWJ when the base is followed by Halant + ZWJ; pref and pstf only to the consonants after the base and the halants and joiners that go with them. Every other basic feature, blwf and abvf included, applies to the whole syllable, except blwf under an old tag, which skips the base and the reph (R-TS-0068). Ranged feature settings use mask bits below 59 for Indic text; 60 to 63 hold rphf, half, pref/pstf and init, and 59 marks a halant + ZWJ that no ligature looks past (R-TS-0065).
- Source: spec + decision. MS-DEVA "Retrieving dynamic character properties" (the sequences each feature acts on), "Effect of ZWJ, ZWNJ and NBSP" (Consonant + Halant + ZWJ gives the half form), "Shape glyph sequences" ("applied one at a time to the cluster or a relevant portion of the cluster"). blwf over the whole syllable (the font's own context decides; a below-base Ra in a pre-base stack keeps its form) and pstf only after the base: decision, a spec reading for Arun under rule 5.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0052
- Rule: GSUB in stages, each a separate pass whose lookups run in LookupList order: (1) rvrn, ccmp, locl and the required feature; (2) the basic shaping forms one at a time, in the script's spec order (Devanagari and Gujarati nukt akhn rphf rkrf blwf half vatu cjct; Gurmukhi nukt akhn rphf blwf half pstf vatu cjct; Bengali nukt akhn rphf blwf half pstf vatu cjct; Odia nukt akhn rphf blwf pstf cjct), a basic feature the spec doesn't list for the script not applied; (3) final reordering (R-TS-0053); (4) the presentation forms together: init (Bengali, word-initial syllables only), pres, abvs, blws, psts, haln; (5) the other requested GSUB features together. Then GPOS as on the default path (R-TS-0041), with every requested GPOS feature together.
- Source: spec + decision. MS-* "Shape glyph sequences (GSUB processing)" ("features for localized forms and basic shaping forms are applied one at a time"; "features for presentation forms are applied to the entire cluster simultaneously"; final reordering between them) and the per-script feature tables; "Position glyph sequences" ("All features are applied simultaneously"). Separate passes: decision C3 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0053
- Rule: After the basic forms, per syllable:
  - Pre-base matras move to just after the last halant glyph left standing before the base (and past a joiner after it); a halant followed by ZWJ + consonant doesn't count (R-TS-0071).
  - A reph that formed (rphf gave one glyph) moves: (b) in every script and both models: after the first halant glyph left standing before the base (and past a joiner) (R-TS-0072); else (c) AfterMain: after the base and the glyphs after it whose position is at most AfterMain; else (d) BeforePost: before the first post-base consonant; else (e) before the first matra, modifier or vedic sign whose position is after the reph class; else (f) the end of the syllable.
  - Then clusters are merged by movement (R-TS-0047), and in Bengali the first glyph of a word-initial syllable takes the init mask. A word starts after anything that is not a letter, a mark or a format character (R-TS-0074).
- Source: spec. MS-DEVA "Final reordering" (pre-base matra; reph steps a to f; its note that old-implementation fonts never place the reph by step b is a remark about those fonts, and doesn't hold for these: R-TS-0072), the same section in MS-GUJR, MS-GURU, MS-BENG, MS-ORYA; MS-BENG 'init' ("word-initial"). Step (c) including the glyphs at AfterMain: spec reading of "after the main consonant" for Odia, where 0B3F and 0B56 share that class.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0054
- Rule: ZWNJ after a halant before the base stops the half form of the consonant before it. Either joiner after an initial Ra + Halant stops the reph (R-TS-0049). Otherwise joiners need no action: they stay in the run and block lookups by being in the glyph stream, and become the space glyph with zero advance unless a lookup consumed them (R-TS-0029). Whether a joiner is looked past while a lookup matches is **pending** (follow-up H1).
- Source: spec + statement. MS-DEVA "Effect of ZWJ, ZWNJ and NBSP on Consonant Shaping"; TUS-12 12.1 "Preventing Conjunct Forms", "Independent Half-Forms"; docs/Chuvadi.Text.Shaping/inputs/d345-joiners-statement.md (glyph and clusters of joiners); decision E8 a (D-319).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0055
- Rule: Marks with no base (a run of matras, nuktas, halants, modifiers and vedic signs, after any leading joiners) form one broken syllable, and one U+25CC from the font's cmap is inserted at its start as its base; if the font doesn't map U+25CC nothing is inserted. The circle is shaped like a placeholder base: pre-base matras move in front of it, the other marks follow it and the font's GPOS positions them on it. A space, a joiner or a letter of another script isn't a base. The circle takes the cluster of the syllable's first character. A halant on the circle may take the consonant after it into the syllable (R-TS-0077).
- Source: spec + statement + decision. MS-DEVA "Invalid Combining Marks"; inputs/phase2-blackbox-statement.md Q2 1 to 29 and the optional run; inserting it: decision C6 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0056
- Rule: NBSP, a digit and a typed U+25CC are bases of a stand-alone syllable (R-TS-0046); no dotted circle is inserted before them, and a pre-base matra moves in front of them as before a consonant.
- Source: spec + statement. MS-DEVA "Effect of ZWJ, ZWNJ and NBSP" ("to get a shape of I-matra without the dotted circle one should type NBSP + I-matra"); TUS-12 (U+00A0 and U+25CC as base characters); digits: inputs/phase2-blackbox-statement-3.md G1 and its controls.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0057
- Rule: With an old tag, consonant forms are read from Consonant + Halant for every feature (R-TS-0048), blwf skips the base, and a below-base consonant takes its halant after it (R-TS-0068). The reph is placed by step (b) as in the new model (R-TS-0072; statement 5 S5-5: deva and dev2 identical). Everything else is as in the new model, which the statement found identical in 19 of its 22 probes (Q1 1 to 14, 16, 18, 19, 21, 22). The ZWNJ cluster after a halant (Q1 15, 17) and Ra H Ra H C (Q1 20) are **pending** (follow-ups F1, F2).
- Source: spec + statement. MS-DEVA notes on old implementations ("Analyze the text", "Retrieving dynamic character properties", "Final reordering"); inputs/phase2-blackbox-statement.md Q1. Old model at all: decision C5 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0058
- Rule: For Indic text, rvrn, ccmp, locl, the basic shaping forms and the presentation forms are always on; a setting of 0 for them is ignored. The other requested features keep their E5 rules (calt, kern, mark, mkmk and the others are switched off by 0).
- Source: spec + decision. MS-DEVA "Features" ("the shaping engine requires a fixed order for executing features ... to consistently obtain the proper basic form"; "Mandatory presentation forms"); decision C4 (D-386).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0059
- Rule: `Language.FromBcp47(tag)` reads the language subtag of a BCP 47 tag (ASCII letters, any case; "-" or "_" between subtags; spaces around the tag ignored). A three-letter subtag right after a two- or three-letter primary subtag is an extended language subtag and is the language. Region, script, variant, extension and private-use subtags are not used. A two-letter (ISO 639-1) language is read as its ISO 639-2/T code, which is the ISO 639-3 code. The result is the OpenType language-system tag the OpenType language tag registry lists for that code, when the registry lists it under exactly one current tag (deprecated rows are left out). A code the registry lists under several tags (79 codes, Chinese and Malayalam among them) or not at all, an empty or null tag, private-use and grandfathered tags, and malformed input give Language.Default (the font's default language system for the script). It never throws and doesn't allocate.
- Source: spec + decision. OpenType "Language System Tags" registry, its ISO 639 column; RFC 5646 section 2.1 (subtag syntax), 2.2.1 (primary language subtag: the shortest ISO 639 code), 2.2.2 (extended language subtags); the ISO 639-2 code list for the ISO 639-1 correspondence. API and table approach: D-205 P12, C9 (D-386). Several tags giving the default: the R6-2 lean (rule 6, D-393), listed for Arun under rule 5. "_" read as "-": decision, for callers passing POSIX-style locale names.
- Code: src/Chuvadi.Text.Shaping/Script.cs, src/Chuvadi.Text.Shaping/Layout/LanguageTags.cs

## R-TS-0060
- Rule: An independent vowel (or Gurmukhi U+0A72, U+0A73) directly followed by a vowel sign that together spell another vowel letter, and the Gujarati sign pair U+0AC5 + U+0ABE, are "Do Not Use" spellings: the syllable ends before the sign, which becomes a broken syllable with its own dotted circle (R-TS-0055). The pairs are those of The Unicode Standard 18.0 tables 12-1 (Devanagari), 12-11 (Bengali), 12-17 (Gurmukhi), 12-21 (Gujarati) and 12-23 (Odia); the longer Gujarati sequences start with a listed pair. The Devanagari <0930, 094D, 0907> entry is not a vowel + sign pair and is not handled.
- Source: spec + statement. TUS chapter 12, tables 12-1, 12-11, 12-17, 12-21, 12-23 ("Do Not Use"); inputs/phase2-blackbox-statement-3.md G4 (a circle exactly on the listed pairs, none on two pairs that aren't listed).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0061
- Rule: `Script.Detect` (`default(Script)`) is the default of `ShapeOptions.Script`. When a call's options have it, the run is shaped as the Unicode Script property (R-TS-0005) of its first code point whose script is not Common, Inherited or Unknown; a run with none is shaped as Latin, the previous default. Only the run is read, not the context around it. A run that mixes scripts is shaped as its first script; splitting text into script runs is H6 (phase 5). An explicitly set script is used as given, unchanged.
- Source: decision. Rule 6 (D-393) review R6-1, option (a), approved in D-410: a general user who shapes Hindi without setting Script must not silently get the Latin path. UAX #24 for the Script property values Common (Zyyy), Inherited (Zinh) and Unknown (Zzzz).
- Code: src/Chuvadi.Text.Shaping/Script.cs, src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0062
- Rule: In GSUB, a ligature's components, a context's input, lookahead and backtrack, and a reverse chaining context's lookahead and backtrack look past a ZWJ: when the glyph the rule expects next doesn't match and the glyph there is a ZWJ (from U+200D), the ZWJ is skipped and the glyph after it is tried. A rule that names the ZWJ glyph still matches it. ZWNJ is never looked past. A skipped ZWJ stays after the ligature, in its cluster (R-TS-0022). GPOS is unchanged (it skips both joiners, R-TS-0020). This narrows E8 a. For Indic text it is on, and a ligature doesn't look past a ZWJ that stands between a halant and a consonant (R-TS-0065).
- Source: statement + decision. inputs/phase2-blackbox-statement-4.md H1 1 to 3 (f + ZWJ + i ligates, f + ZWNJ + i doesn't), H1 9 and 12 (Bengali contexts the same with or without the ZWJ). Matching a ZWJ a rule names: decision, so that fonts with explicit ZWJ rules keep working.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0063
- Rule: Consonant chains (R-TS-0046) end at halant + ZWNJ: the tail takes the halant and the ZWNJ, and the next consonant starts a new syllable. Halant + ZWJ + consonant still continues the chain. In Bengali, Yya (U+09DF, or Ya + nukta) doesn't continue a chain after a halant; it starts its own syllable (U+09DC, U+09DD and U+09DF are composition exclusions, so they reach the matcher as letter + nukta, as statement 4 H7 1 and 2 show). In Gurmukhi, Ya with a yakash after it does the same (R-TS-0078). Any other consonant with a nukta continues the chain: the nukta changes nothing the pair forms, and where the font has no form for the pair the halant stays visible (statement 6 J1). In the tail, a joiner may stand before a halant as well as before a matra or modifier, and a ZWNJ right after the modifiers stays in the syllable. A ZWNJ after the base, before a mark that cannot follow it (a nukta or a vedic sign), stays in the syllable, and the mark starts a broken syllable with its own circle; so the circle comes after that ZWNJ. A broken syllable that starts with joiners still has its circle at its start, before them (R-TS-0055; H3 9 to 11). No statement covers a ZWNJ that starts a broken syllable after a non-letter, so it keeps that rule.
- Source: statement. inputs/phase2-blackbox-statement-4.md H2 1 to 6 (halant + ZWNJ), H7 1, 2, 4 to 6 (Bengali nukta letters); inputs/phase2-blackbox-statement-6.md J1 1 to 16 and controls 1 to 17 (the nukta changes nothing; only Yya takes no ya-phala: controls 11 to 13; Ka + Ddha and Ka + Dda have no form: controls 2, 10), H3 1 to 3 (joiner before a halant), H3 4 to 7 (Ka, ZWNJ, circle, mark; every probe has the ZWNJ after a consonant) and 9 to 11 (a leading ZWJ: circle first), H3 8 (ZWNJ after a modifier, cluster 0). The new-model split of F1 (Ra H Ra H C) was already met by the existing chain: no change.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0064
- Rule: Under an old script tag (R-TS-0057), a ZWNJ directly after a halant joins the cluster before it. Under a new tag it keeps its own cluster (R-TS-0031).
- Source: statement. inputs/phase2-blackbox-statement-4.md F2 1 to 5; inputs/phase2-blackbox-statement.md Q1 15, 17.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0065
- Rule: In a consonant syllable, a consonant right after halant + ZWJ is the base: the base search stops there, so it takes no below-base or post-base form, and the consonant before the ZWJ is pre-base and takes its half form where the font has one (else the halant stays visible). The ZWJ between that halant and consonant gets mask bit 59, and no ligature (GSUB type 4, in any feature) looks past a ZWJ with that bit, so no conjunct, rakaar or phala forms across it. Contexts (types 5, 6 and 8) still look past it (R-TS-0062), and substitution looks past a ZWJ for Indic text as elsewhere.
- Source: statement + decision. inputs/phase2-blackbox-statement-4.md H1 6 (no rakaar), 10, 11 (no ra- or ya-phala), H1 13 and H9 1, 2 (the signs after go with the consonant after the ZWJ, in its cluster), H1 9 and 12 (Bengali contexts across the ZWJ unchanged); inputs/phase2-blackbox-statement-3.md G8 1 to 5 (half form, else visible halant; no KSSA across the ZWJ). Making that consonant the base: decision, the reading that gives H1 13 and H9 2 (the signs stay with it). Ligatures only, contexts not: decision; H1 9 and 12 need the contexts, H1 6, 10, 11 and G8 2 rule out the ligatures. The applier change (`NoLigatureLookPastMask`) is in the original chat's R-TS-0062 code; reported for it.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0066
- Rule: The avagraha (UCD Indic_Syllabic_Category Avagraha: U+093D, U+09BD, U+0ABD, U+0B3D) and the Bengali vedic anusvara U+09FC (a Bindu that is a letter, gc Lo) are bases: they start a stand-alone syllable, with no reph and no circle, and take the signs after them: nukta signs, syllable modifiers, vedic signs and U+0B55. An avagraha takes no other vowel sign: one after it starts a broken syllable with its circle, a pre-base sign or part going in front of that circle. U+09FC takes every vowel sign, with no circle. Ra + halant before either makes no reph: it stays a syllable of its own. U+09FE (Syllable_Modifier) is a syllable modifier, so a visarga may follow it. Om (U+0950) and a lone U+09D7 are unchanged: no base.
- Source: statement + decision. inputs/phase2-blackbox-statement-4.md H4 1 to 8 (no circle; marks at (0, 0); 09FE then visarga in input order), 9, 10 (lone 09D7 and Om keep the circle); UCD IndicSyllabicCategory.txt 18.0.0 (Avagraha; 09FC Bindu; 09FE Syllable_Modifier) and UnicodeData.txt (09FC gc Lo); inputs/phase2-blackbox-statement-5.md S5-1 1 to 7, 10 to 12 (circle for a vowel sign after an avagraha), 8, 9 (none after U+09FC), 13, 14 (no reph).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0067
- Rule: Sign order in the tail (R-TS-0046):
  - Before the vowel signs may stand: the Gurmukhi yakash (first), then the Gujarati shadda U+0AFB or the Gurmukhi adak bindi U+0A01 or tippi U+0A70, when a vowel sign they may precede follows: after the shadda, any vowel sign; after adak bindi or tippi, U+0A40 only. The yakash counts as a vowel sign for what may follow it (any vowel sign, a halant, modifiers). The Gurmukhi bindi and addak and the Bengali candrabindu don't stand there: a vowel sign after them starts a broken syllable.
  - A yakash after a vowel sign or after a modifier starts a broken syllable.
  - Gurmukhi: an udaat right after adak bindi or bindi starts a new syllable (a ZWJ between doesn't keep it); adak bindi or bindi may follow the udaat and keep their typed place after it.
  - The Gujarati shadda keeps its typed place, so the reph (AfterPost) goes after it and before the visarga.
  - Devanagari: a modifier after a vedic sign still starts a new syllable (no change).
- Source: statement + decision. inputs/phase2-blackbox-statement-4.md H5 1 to 9, H6 1, 2, 5 to 7, H8 1 to 5, H10 1 to 3; inputs/phase2-blackbox-statement-3.md G3 8, 9 (yakash and modifiers). Which vowel signs: inputs/phase2-blackbox-statement-5.md S5-2 (every Gujarati vowel sign after the shadda; only ii after adak bindi and tippi; every vowel sign after the yakash).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0068
- Rule: Under an old script tag (R-TS-0057): blwf applies only to the glyphs before and after the base (the half and post mask bits), not to the base and its halant, nor to the reph; and in initial reordering, the halant before a consonant after the base that has a below-base form (R-TS-0048) moves after that consonant. A consonant placed below the base only because it has no form keeps its halant in front.
- Source: spec + statement. MS-DEVA "Retrieving dynamic character properties" note ("for fonts that support the old implementation, all features are applied to Consonant + Halant sequences"); inputs/phase2-blackbox-statement-4.md F1 3 (Ra H Ka H Ra: rakaar conjunct), 6 (Ra H Ra H Ra: second Ra base, third the rakaar), 8 (Ra H Ra H: second Ra full with a visible halant), and F1 4, 5, 7 (unchanged).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0069
- Rule: A ZWNJ kept in the syllable after the syllable modifiers (R-TS-0063) takes the position of the glyph before those modifiers, so it goes in front of them; the clusters it moves across merge (R-TS-0047).
- Source: statement. inputs/phase2-blackbox-statement-4.md H3 8 (Pha, ZWNJ, anusvara, then LL; the first three cluster 0).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0070
- Rule: An Odia top vowel sign the MS-ORYA table doesn't list takes the class the table gives its top signs (U+0B3F, U+0B56): AfterMain. So U+0B53 and U+0B54 go after the base and before its below-base forms. U+0B55 is the exception: it keeps its typed place (R-TS-0050).
- Source: spec + statement. MS-ORYA "Character reordering Classes for Odia"; UCD IndicPositionalCategory.txt 18.0.0 (0B53 to 0B56 Top); inputs/phase2-blackbox-statement-4.md H9 5, 6 (the .notdef of U+0B54 between Ka and the subjoined Ssa); inputs/phase2-blackbox-statement-3.md G9 1, 2 (U+0B55 in place). Only the .notdef shows where U+0B53 and U+0B54 land: the font has neither.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0071
- Rule: In final reordering, a halant followed by a ZWJ that has the halant + ZWJ bit (R-TS-0065) isn't a target for the pre-base matras: they keep going back to an earlier standalone halant, or stay in front of the whole syllable. A two-part sign's pre-part does the same; its post-part stays at the end.
- Source: statement. inputs/phase2-blackbox-statement-5.md S5-3 1 to 7 (the pre-base sign in front of the whole cluster, all one cluster, in all five scripts) and its controls.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0072
- Rule: Reph step (b) of R-TS-0053 (after the first halant glyph left standing between the first post-reph consonant and the base) runs in every script and under old tags too. Gujarati's AfterPost class (R-TS-0050) governs step (e) only; MS-GUJR's class is BeforePost, under which the spec runs step (b).
- Source: spec + statement. MS-DEVA and MS-GUJR "Final reordering" step 2; MS-GUJR's Ra + halant + Da + halant + La + i example ("By not listing Da in the 'half' feature lookup, the shaping engine will read it as the first main consonant on which to position the reph"); inputs/phase2-blackbox-statement-5.md S5-4 3 to 6, its controls and sweep (reph after the halant form of a consonant with no half form), S5-5 1 to 6 (deva and dev2 identical, reph after an explicit halant).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0073
- Rule: The GSUB lookups of the basic forms and the presentation forms (R-TS-0049) match inside one syllable: a lookup that starts on a glyph of a syllable reads no glyph of another, in its input, lookahead or backtrack, and so no ligature or context reaches across a syllable boundary. The first stage (rvrn, ccmp, locl) and the discretionary features after the presentation forms (liga, calt and the rest) aren't limited, and neither is GPOS. A syllable that ends with a halant after a vowel sign therefore forms nothing with the consonant after it.
- Source: spec + statement + decision. MS-DEVA (and MS-BENG, MS-GUJR, MS-GURU, MS-ORYA) "Indic input processing": "All shaping operations are done on a syllable-by-syllable basis, independent from other characters"; "Shape glyph sequences": the localized and basic forms "are applied one at a time to the cluster or a relevant portion of the cluster", the presentation forms "to the entire cluster simultaneously"; inputs/phase2-blackbox-statement-6.md J3 1 to 12 and controls 1 to 9 (the same glyphs on their own and after another syllable; Odia u + halant, then Ra or Ka: no phala, no conjunct), J4 3, 4 (Ddha + candrabindu the same after Ba + i). Leaving locl in the unlimited first stage, and leaving calt (listed by the specs with the presentation forms) with the discretionary features: decision; no statement tests either. A halant that starts a run, followed by a consonant, is **pending** (round 7 question K1).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0074
- Rule: A Bengali syllable is word-initial (R-TS-0053, init) at the start of the text, or when the character before it is not a letter (L*), a mark (M*) or a format character (Cf: ZWJ, ZWNJ, U+00AD and the rest). A space, punctuation or a digit before it leaves it word-initial.
- Source: spec + statement. MS-BENG 'init' ("word-initial"); inputs/phase2-blackbox-statement-6.md J2 1 to 7 and controls 1 to 12 (no init after ZWJ, ZWNJ, two ZWJs, U+00AD, a letter or a syllable; init at the start and after a space, full stop or digit).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0075
- Rule: When a nukta follows the base directly (typed, or from the precomposed U+0B5C, U+0B5D) and a halant + consonant follows it in the syllable, the nukta takes the BelowBase position. So the signs placed after the base and before the below-base consonants, and the reph of a script whose reph class is AfterMain, come between the base and its nukta. In Odia those signs are the i (U+0B3F), the ai's U+0B56 part, the candrabindu, U+0B53 and U+0B54. U+0B55 (KeepPlace) and the pre-base, below-base, right-side and final signs don't. With no halant + consonant after the base, the nukta stays with it. Only Odia has signs in that range; the other scripts don't change.
- Source: statement. inputs/phase2-blackbox-statement-6.md J4 5 to 9, controls 6 to 13 (i, ai; e, o, au not; control 6 with no halant + consonant); phase2-blackbox-statement-8.md N1 1 to 7 (candrabindu between; U+0B53 and U+0B54, as .notdef, between; U+0B55 not), its controls (aa, ii, 0B57, u, vocalic l, anusvara, visarga not), N2 and its controls 7 to 9 (the reph between, before halant + consonant only), N3 1 to 8 (Rra, Ka + nukta and every consonant tried after the halant; Yya has no separate nukta).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0076
- Rule: In Indic text other than Devanagari, a mark-to-base or mark-to-ligature attachment from a GPOS lookup that the 'mark' feature lists, and that neither 'abvm' nor 'blwm' lists, stops at a ZWJ between the mark and its base: the mark keeps its offset (0, 0). A ZWNJ never stops it, and lookups from 'abvm' or 'blwm' look past both joiners as before (R-TS-0020). In Devanagari, and outside the Indic engine, nothing changes.
- Source: statement + decision. inputs/phase2-blackbox-statement-7.md K2 1 to 22 and controls 1 to 38 (ZWNJ never blocks; ZWJ blocks positions from 'mark' and not from 'abvm' or 'blwm', the feature-toggle table; the mark, an inserted or typed circle, make no difference; Devanagari 'mark' positions pass a ZWJ, under dev2 and deva); inputs/phase2-blackbox-statement-4.md H3 9 to 11. Devanagari as an exception of the script, not of the font: decision; the statement found the five fonts' data alike and couldn't separate the two. A lookup listed by both 'mark' and 'abvm' or 'blwm' looking past the ZWJ: decision; no probe has one.
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0077
- Rule: In a broken syllable (R-TS-0055) whose marks start with any nuktas, then a halant, then a consonant, that consonant and its nuktas join the syllable when the font gives it a below-base form, or a post-base form with no further halant + consonant after it. The circle is then its base, and the consonant takes the form it would take after a consonant. Only one consonant joins; a further halant + consonant ends the syllable as the tail's halant. A consonant with no such form, Bengali Yya and Gurmukhi Ya + yakash start a syllable of their own, as before.
- Source: statement. inputs/phase2-blackbox-statement-7.md K1 1 to 28 and controls 1 to 21 (Odia 1 to 9, Devanagari 12, Bengali 17 to 19, Gurmukhi 21 to 23, Gujarati 26: the form on the circle, cluster 0; Devanagari 13 to 15, Gujarati 27 and controls 19 to 21: no form, a new syllable; 24 and control 16: a post-base Ya followed by halant + consonant stays full; 6, 7: only one; 5: a vowel sign after it goes with the circle), the feature table (blwf or pstf).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0078
- Rule: In Gurmukhi, Ya (U+0A2F) followed by a yakash (U+0A75) after a halant doesn't continue a consonant chain: it starts a syllable of its own, so it takes no post-base form, and the halant before it stays visible. Ra, Va and Ha with a yakash are unchanged (their subscript forms are undone by the font's own rule).
- Source: statement. inputs/phase2-blackbox-statement-7.md K3 1 to 7 and controls 1 to 17 (the yakash, not Ddha, keeps the post-base Ya from forming; Ya in a new cluster; other marks keep it; Ra, Va, Ha by the font's blws rule, in cluster 0); inputs/phase2-blackbox-statement-4.md H6 3, 4.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0079
- Rule: Malayalam (U+0D00 to U+0D7F, tags mlm2 and mlym) is shaped by the Indic engine. Ra is U+0D30; the reph class is AfterMain; the basic features, in order, are nukt, akhn, rphf, pref, blwf, half, pstf and cjct; no init. Vowel signs U+0D46 to U+0D48 are pre-base; U+0D3E to U+0D44, U+0D57, U+0D62 and U+0D63 go after the post-base consonants (AfterPost). U+0D4A splits into U+0D46 + U+0D3E, U+0D4B into U+0D47 + U+0D3E, and U+0D4C into U+0D46 + U+0D57, also when the font maps the precomposed character. The chillus (Consonant_Dead) are consonants.
- Source: spec + UCD + decision. MS-MLYM "Character reordering Classes for Malayalam" (U+0D30 AfterMain; U+0D46 to U+0D48 BeforeMain; U+0D3E to U+0D43 and U+0D57 AfterPostscript), "Shaping features" (the basic forms and their order), "Decompose and reorder Matras"; UCD 18.0.0 IndicSyllabicCategory (Consonant_Dead U+0D54 to U+0D56, U+0D7A to U+0D7F), IndicPositionalCategory (U+0D44, U+0D62, U+0D63 Bottom, like U+0D41 to U+0D43) and the canonical decompositions of U+0D4A to U+0D4C. Giving U+0D44, U+0D62 and U+0D63, which the table doesn't list, the class of the other below signs: decision.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0080
- Rule: A consonant with a pre-base form ('pref', R-TS-0048) that follows a halant is no candidate for the base, and takes the PreBaseReorderingRa position after the base, with its halant; 'pref' applies to it. After the basic features, a glyph at that position that is still the nominal halant, Ra or Ra2 was not made by 'pref': it becomes a post-base consonant. The first glyph that 'pref' made moves, in final reordering, to the pre-base matra's target: after the last standalone halant before the base (and a joiner after it), then past any pre-base matras there; with no such halant, just before the main consonant.
- Source: spec. MS-MLYM "Find base consonant" (the pre-base reordering Ra is skipped), "Reorder pre-base reordering consonants": "Only reorder a glyph produced by substitution during application of the 'pref' feature", "Try to find a target position the same way as for pre-base matra. If it is found, reorder pre-base consonant glyph", "If position is not found, reorder immediately before main consonant".
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0081
- Rule: When the consonant forms are read from the font (R-TS-0048), the consonant has the form if the feature's lookups leave one glyph, or if the first glyph is a ligature, even when a later lookup of the same feature split that ligature again.
- Source: spec. MS-MLYM "Retrieving dynamic character properties": "If these two glyphs form a ligature, with no additional glyphs in context, this means the consonant has the corresponding form". The old Malayalam test font's 'blwf' ligates La + Virama and then splits the ligature into Virama + La.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0082
- Rule: Under an old script tag, the halant before a consonant after the base that has a post-base form also moves after that consonant, as for the below-base forms (R-TS-0068), when the halant has the consonant's position.
- Source: spec. MS-MLYM "Retrieving dynamic character properties" note: "for fonts that support the old implementation, all features are applied to Consonant + Halant sequences".
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0083
- Rule: The dot reph U+0D4E (Consonant_Preceding_Repha) is the reph of the consonant, independent vowel or placeholder that follows it, as Ra + Halant is, and is placed as the reph is (AfterMain, steps a to f). Followed by anything else, or by nothing, it starts a broken syllable whose dotted circle goes after it, and it is that circle's reph: with a halant after the circle, it goes after the halant and a joiner after it.
- Source: Unicode + decision. The Unicode Standard 18.0, chapter 12, Malayalam "Dot Reph": "it should be rendered as a mark over the following consonant", "Conceptually, dot reph is analogous to the sequence <ra, virama>"; MS-MLYM "Reorder reph" step b (after the first explicit halant, past a following joiner). Taking an independent vowel or placeholder as its base, and the circle after it: decision, the narrowest reading of the corpus, which agrees.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0084
- Rule: In Malayalam and Tamil (reorder class BeforeMain), final reordering moves each pre-base matra glyph in turn immediately before the main consonant, after any half forms and after a halant + ZWJ before it. Two pre-base matras end up in reverse order.
- Source: spec + decision. MS-MLYM and MS-TAML "Character reordering Classes" (U+0D46 to U+0D48, U+0BC6 to U+0BC8 BeforeMain), "Reorder matras": "the glyph can be moved closer to the main consonant based on whether half-forms had been formed". One glyph at a time, so two reverse: decision, which the corpus agrees with (one Malayalam line, two Tamil lines); Bench question P3-A1.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0085
- Rule: Supersedes R-TS-0068 in part (its 'blwf' mask outside Devanagari). Under an old script tag, 'blwf' applies to the glyphs before the base too (the half mask bit) in Devanagari only. In the other scripts it applies to the glyphs after the base (the post mask bit), so a consonant before the base takes its half form.
- Source: decision. The Devanagari reading of R-TS-0068 came from inputs/phase2-blackbox-statement-4.md F1; the old Malayalam corpus (C + Virama + La, La + Virama + C) shows the other. No spec text separates them.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0086
- Rule: The Malayalam pure killers U+0D3B and U+0D3C (Pure_Killer) are vowel signs for the syllable: they take the vowel sign's slot, a vowel sign may follow, and an avagraha takes none. They go after the below-base consonants and before the post-base ones (BeforePost), so before U+0D3E and U+0D57 too.
- Source: UCD + decision. UCD 18.0.0 IndicSyllabicCategory (Pure_Killer U+0D3B, U+0D3C); The Unicode Standard 18.0, chapter 12 (U+0D3B "only represents a vowel-killing vertical stroke"). MS-MLYM doesn't list them. The position: decision, the narrowest reading of the corpus; Bench question P3-A2.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0087
- Rule: Tamil (U+0B80 to U+0BFF, tags tml2 and taml) is shaped by the Indic engine. Ra is U+0BB0; the reph class is AfterPost; the basic features, in order, are nukt, akhn, rphf, pref and half; no init. Vowel signs U+0BC6 to U+0BC8 are pre-base, with the BeforeMain class (R-TS-0084); U+0BC0 goes after the below-base consonants (AfterSub); U+0BBE, U+0BBF, U+0BC1, U+0BC2 and U+0BD7 go after the post-base consonants (AfterPost). U+0BCA splits into U+0BC6 + U+0BBE, U+0BCB into U+0BC7 + U+0BBE, and U+0BCC into U+0BC6 + U+0BD7, also when the font maps the precomposed character.
- Source: spec + UCD. MS-TAML "Character reordering Classes for Tamil" (U+0BB0 After Postscript; U+0BC6 to U+0BC8 BeforeMain; U+0BC0 AfterSubscript; U+0BBF, U+0BC1, U+0BC2, U+0BBE, U+0BD7 AfterPostscript), "Shaping features" (the basic shaping forms nukt, akhn, rphf, pref, half), "Decompose and reorder Matras"; UCD 18.0.0 canonical decompositions of U+0BCA to U+0BCC.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0088
- Rule: Telugu (U+0C00 to U+0C7F, tags tel2 and telu) and Kannada (U+0C80 to U+0CFF, tags knd2 and knda) are shaped by the Indic engine. Ra is U+0C30 and U+0CB0; the reph class is AfterPost; the basic features, in order, are nukt, akhn, rphf, pref, blwf, half, pstf and cjct; no init; no pre-base vowel signs. Telugu: U+0C3E to U+0C42, U+0C46, U+0C47, U+0C4A to U+0C4C, U+0C55, U+0C56, U+0C62 and U+0C63 go after the base and before the below-base consonants (BeforeSub); U+0C43 and U+0C44 after them (AfterSub). Kannada: U+0CBE, U+0CBF, U+0CC1, U+0CC2, U+0CC6, U+0CCC, U+0CE2 and U+0CE3 BeforeSub; U+0CC3, U+0CC4, U+0CD5 and U+0CD6 AfterSub. Splits: U+0C48 into U+0C46 + U+0C56; U+0CC0 into U+0CBF + U+0CD5; U+0CC7 into U+0CC6 + U+0CD5; U+0CC8 into U+0CC6 + U+0CD6; U+0CCA into U+0CC6 + U+0CC2; U+0CCB into U+0CCA + U+0CD5, whose first part splits again; also when the font maps the precomposed characters.
- Source: spec + UCD + decision. MS-TELU and MS-KNDA "Character reordering Classes" and "Shaping features"; UCD 18.0.0 canonical decompositions. One cell of the MS-TELU table (U+0C3F, U+0C40, U+0C46, U+0C47, U+0C4A to U+0C4C, U+0C55) reads "BeforeSubscript/", cut off in the source: read as BeforeSubscript, like every other cell of that table. U+0C62 and U+0C63, which MS-TELU doesn't list, take the class MS-KNDA gives U+0CE2 and U+0CE3: decision, which 41 Telugu word lines agree with.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0089
- Rule: Supersedes R-TS-0051 in part (its 'blwf' over the whole syllable, in Telugu and Kannada). In Telugu and Kannada, 'blwf' applies only to the glyphs after the base (the post mask bit), not to the whole syllable: a consonant before the base keeps its halant form even when it has a below-base form.
- Source: decision. The corpus (Telugu 13 word lines, Kannada 8: C + H + C + H + base, the middle consonant in its halant form, in its own cluster); MS-TELU and MS-KNDA "Shape glyph sequences" (below-base forms are the forms of the consonants after the base) don't say which part of the cluster 'blwf' is applied to. The north scripts keep R-TS-0049 (statement 4).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0090
- Rule: A Consonant_With_Stacker letter of the script's own block (Kannada U+0CF1, U+0CF2) has the avagraha's class (R-TS-0066): a base for the signs after it, with no vowel sign: one after it starts a broken syllable with its circle. Outside the script's block (U+1CF5, U+1CF6) nothing changes.
- Source: UCD + decision. UCD 18.0.0 IndicSyllabicCategory; the corpus (six Kannada word lines: U+0CF1 or U+0CF2 + a vowel sign, on a circle). Whether it takes syllable modifiers: decision, untested by the corpus; Bench question P3-A7.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0091
- Rule: Supersedes R-TS-0066 in part (it named U+09FC only). A Bindu that is a letter (gc Lo: U+09FC, U+0C80, U+0D04) takes every vowel sign, with no circle.
- Source: statement + UCD. inputs/phase2-blackbox-statement-5.md S5-1 8, 9 (U+09FC); UCD 18.0.0 IndicSyllabicCategory Bindu with gc Lo; the corpus (three Kannada word lines: U+0C80 + a vowel sign, no circle).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0092
- Rule: In Telugu and Kannada, a syllable that starts with Ra + Halant + ZWJ: when the font's 'rphf' makes one glyph of the three (read from the font, as R-TS-0048 reads the forms), they are the reph, placed as a reph; with nothing after them, they still take 'rphf'. Otherwise the ZWJ only stops the reph: Ra stays a base candidate, the ZWJ stays with Ra, the consonant after the ZWJ is no base for being after halant + ZWJ (R-TS-0065 doesn't apply to it) and keeps its below-base or post-base form, and with nothing after them Ra + Halant + ZWJ asks for no half form.
- Source: statement + spec. inputs/phase3-blackbox-statement-10.md P3-A4 1 to 10 and controls 1 to 13 (Telugu's 'rphf' is Ra + virama + U+200D, Kannada's Ra + virama; "Ra + H + ZWJ + C isn't like Ka + H + ZWJ + C"); MS-TELU and MS-KNDA: a ZWJ after an initial Ra + Halant stops the reph (the half form for it is named only for Devanagari and Gujarati).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0093
- Rule: Supersedes R-TS-0077 in part (its "only one consonant joins"). A halant on a dotted circle (R-TS-0077), on a typed circle or on a placeholder takes each halant + consonant after it whose consonant has a below-base form, or a post-base form with no further halant + consonant after it, as a real consonant base would; it stops at the first that has neither.
- Source: statement. inputs/phase3-blackbox-statement-10.md P3-A5 1 to 8 and controls 1 to 9 (Kannada and Telugu: two or three consonants; "the same as a real consonant base"); inputs/phase2-blackbox-statement-7.md K1 6, 7, 15, 24 (the second consonant has no such form, or a ZWJ comes first: one only).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0094
- Rule: In Telugu, a length mark (U+0C55, U+0C56) goes in front of a nukta just before it in the syllable, whichever was typed first. The nukta keeps its order with the other signs.
- Source: statement. inputs/phase3-blackbox-statement-10.md P3-A6 1 to 5 and controls 1 to 10.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0095
- Rule: Supersedes R-TS-0090. Kannada U+0CF1 and U+0CF2 are a base for no sign: an anusvara, visarga, candrabindu, nukta, virama, halant + consonant or vowel sign after them goes on a dotted circle. Corrects R-TS-0090.
- Source: statement. inputs/phase3-blackbox-statement-10.md P3-A7 1 to 7 and controls 3 to 6.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0096
- Rule: An avagraha (not a Bindu letter, R-TS-0091) takes no halant: a halant after it, with its consonant, goes on a dotted circle. It still takes the signs R-TS-0066 gives it.
- Source: statement + decision. inputs/phase3-blackbox-statement-10.md P3-A7 controls 1, 2, 7 (Kannada). The north statements don't try a halant after an avagraha; giving every avagraha the same rule: decision.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0097
- Rule: Supersedes R-TS-0047 in part (its union over source clusters, for glyphs that move in final reordering). The merge for a glyph that moved stays inside its syllable: the syllable's glyphs start in one group per cluster they have at that point, the stretch a glyph moved across joins into one group, and each glyph of a group takes the group's smallest cluster. A glyph of another syllable that shares a source cluster with a glyph that moved keeps its cluster. Ligature merges (R-TS-0022) are unchanged.
- Source: statement + decision. inputs/phase3-blackbox-statement-10.md P3-A8 1, 2 and control 6 (Kannada: the ZWNJ's glyph moves in front of the anusvara into cluster 0; the inserted circle and the candrabindu or vowel sign after it keep the ZWNJ's cluster), with R-TS-0047's sources (phase2-blackbox-statement.md Q1 8, 9: the stretch a moved glyph crossed shares one cluster). Grouping by the syllable: decision, the narrowest reading that keeps every earlier statement and the corpus.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0098
- Rule: In the signs after a base, the Kannada sign U+0CF3 (combining anusvara above right) ends the syllable modifiers: a syllable modifier after it starts a broken syllable, with its dotted circle. A ZWNJ right after it still stays in the syllable and moves in front of the modifiers (R-TS-0063, R-TS-0069).
- Source: statement + decision. inputs/phase3-blackbox-statement-10.md P3-A8 4 (Ddha + anusvara + U+0CF3 + candrabindu: a circle for the candrabindu) and controls 1 (anusvara + candrabindu: no circle) and 4 (anusvara + U+0CF3: no circle). Applying it to every modifier after U+0CF3, not the candrabindu only: decision; Bench question phase3-blackbox-questions-4.md Q1.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0100
- Rule: A shaped run records its range: `GlyphBuffer.TextStart` and `TextLength` (0 after `Clear`) and the same on `ShapedRun`. `ClusterMap.Create` maps the run's text to its glyphs: a cluster is the glyphs sharing a cluster value; its text runs from that value to the next cluster's value, or to the run's end. Text before the first value joins the first cluster; text with no glyph joins the cluster before it. A new cluster starts only at a value above every value seen so far; a glyph whose value is below the current cluster's start takes back the clusters it crosses, which become one cluster from its value (or join the cluster that starts there), so every cluster's text and glyphs are contiguous. `IndexOfText` and `IndexOfGlyph` find a cluster by binary search and throw `ArgumentOutOfRangeException` outside the run. Left-to-right output only, the only direction shaped today.
- Source: decision. D-503 (N3 approved: ClusterMap with lookups both ways, TextStart and TextLength on GlyphBuffer and ShapedRun); the cluster model of R-TS-0047. The merge of out-of-order glyphs: decision (no corpus line has one; the gate's cluster check counts them).
- Code: src/Chuvadi.Text.Shaping/ClusterMap.cs, src/Chuvadi.Text.Shaping/GlyphBuffer.cs, tools/Chuvadi.Text.Shaping.Gate/Program.cs

## R-TS-0101
- Rule: `ScriptItemizer.Split` divides text into runs of one script. Combining marks (Mn, Mc, Me) and Inherited characters stay in the current run; at the start, a mark of a specific script names the run's script. Common and Unknown characters stay in the current run; at the start they wait for the first specific script. A character of a specific script stays in the current run when it is that script or its Script_Extensions holds it; otherwise a new run starts. A paired bracket (Bidi_Paired_Bracket) that opens records the current script (up to 63 open; an opening bracket past 63 is not recorded); the closing bracket that matches it, searching from the innermost, closes it and anything opened inside, and when its recorded script differs from the current run a new run of the recorded script starts at the closing bracket. U+2329 and U+232A match as U+3008 and U+3009. Brackets opened before the first specific script take that script. Text with no specific script is one Latin run. Unpaired surrogates are Common. `Script.Detect` in `TextShaper.Shape` is unchanged.
- Source: spec + decision. UAX #24 revision 41 section 5.1 (Common takes the script of the preceding character; "paired punctuation ... should therefore match the script of the enclosing text", opening and closing alike), 5.2 (a combining mark takes the script of its base; a Common base may take the script of its first mark), 5.3 (Script_Extensions); UCD ScriptExtensions.txt and BidiBrackets.txt 18.0.0; UAX #9 BD16 (canonical equivalents of brackets). The 63-level limit (the stack size of UAX #9 BD16, which stops pairing altogether past it; here only the extra brackets go unpaired), all-Common as Latin and Detect unchanged: decision, D-503.
- Code: src/Chuvadi.Text.Shaping/ScriptItemizer.cs, src/Chuvadi.Text.Shaping/Unicode/UnicodeData.cs, tools/Chuvadi.Text.Shaping.UcdGen/Program.cs

## R-TS-0102
- Rule: The Indic plan reads a consonant's forms from the font (R-TS-0048, R-TS-0081) the first time the shaper asks for them, not for every consonant of the script when the plan is built. The forms are the same as before, read the same way; each is read once per plan, under the plan's lock, and kept for the plan's life. Reads after that take no lock.
- Source: technique. D-500 (N2: the Indic plan-build speed fix, no output change); checked by the gate (identical report) and byte-array parity.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0103
- Rule: Supersedes R-TS-0027 in part (its advance zeroing, in the Indic engine). In the Indic engine a mark positioned by mark attachment keeps its advance; the font's own positioning lookups (for example 'dist') adjust it as they would any glyph. The default engine still zeroes it (E9 b).
- Source: spec + decision. OpenType 1.9.1 GPOS "Lookup Type 4" ("Placement of the base glyph and advances of both glyphs are not affected"); the corpus: the Tamil anusvara U+0B82 (a GDEF mark with a 352-unit advance, attached by 'abvm' and 'mark', its advance taken back by a 'dist' SinglePos) keeps 352 where 'dist' doesn't apply and ends at 0 where it does (132 syllable and 88 word lines), while a Latin word line (words:9013) needs E9 b. Scoping by engine: decision, the narrowest reading; Bench question phase3-blackbox-questions-2.md Q3.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0104
- Rule: Mark attachment (mark to base, mark to ligature, mark to mark) places the mark by its anchors alone: an x or y offset that an earlier lookup gave the mark is replaced, not added to. Offsets that later lookups give it are added as before.
- Source: spec + decision. OpenType 1.9.1 GPOS "Lookup Type 4" (the mark is positioned by aligning its anchor with the base's anchor); the corpus: the Kannada nukta U+0CBC, moved down 98 units by an 'abvm' chained SinglePos and then attached by the next 'abvm' MarkToBase lookup, ends at y 0 (six word lines). Replace rather than add: decision; Bench question phase3-blackbox-questions-2.md Q4.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0105
- Rule: Supersedes R-TS-0062 in part (its "ZWNJ is never looked past", for 'calt'). In a GSUB lookup that the 'calt' feature lists, a context's backtrack and lookahead look past a ZWNJ, as they do a ZWJ: when the glyph the rule expects there doesn't match and the glyph there is a ZWNJ, the ZWNJ is skipped and the glyph after it is tried. Every other feature's contexts, and every ligature's components, still stop at a ZWNJ. In both engines.
- Source: statement. inputs/phase3-blackbox-statement-11.md Q1 1, 2, 4 (Odia 'calt' lookup 25 gives uni0B56.umbrella past one or two ZWNJs), the sweep table (ZWNJ stops contexts in ccmp, locl, abvs, blws and psts in every font, and not in 'calt', Odia and Carlito, backtrack and lookahead), the modified-font table (lookup 25 moved to psts is stopped; Gujarati lookup 109 moved to 'calt' is not), Q2 6 and controls 11, 12 (no fi past a ZWNJ).
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0106
- Rule: Supersedes R-TS-0076 in part (its Devanagari exception). A ZWJ stops a 'mark'-feature attachment (R-TS-0076) unless the font's GDEF classes the glyph its cmap gives U+200D as a mark; then nothing stops at the ZWJ, in any Indic script.
- Source: statement. inputs/phase3-blackbox-statement-11.md "Correction to statement 7 (K2)" (both Devanagari fonts class uni200C and uni200D as marks, the other north fonts don't; Devanagari with its joiners unclassified stops at the ZWJ, Bengali with them classed as marks doesn't), Q2 control 22 and the note on Kannada's uni200D.
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs

## R-TS-0107
- Rule: After a base, a run of more than one joiner (ZWJ or ZWNJ) before a vowel sign, a syllable modifier or a halant stays in the syllable, as one joiner does.
- Source: statement + decision. inputs/phase3-blackbox-statement-11.md Q1 4 (Ka + ZWNJ + ZWNJ + ai: one syllable, the ai's parts in place, no circle). Any mix of joiners rather than two ZWNJs only: decision.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0109
- Rule: Supersedes R-TS-0062 in part (its ligature look-past, in the Indic syllable stages). In the Indic engine's basic and presentation stages (the lookups that match within the syllable, R-TS-0073), a ligature's components don't look past a ZWJ; contexts still do. Elsewhere (the default engine, the Indic global and discretionary stages) a ligature looks past a ZWJ as before. A joiner glyph that the lookup flag skips by its GDEF class is skipped as any glyph is.
- Source: statement + decision. inputs/phase3-blackbox-statement-11.md Q2 9 and control 21 (Telugu Ka + ZWJ + ai: no 'abvs' ligature, the circle forms), control 22 and the Kannada note (Kannada's ZWJ is a GDEF mark, skipped by the lookup's flag: the form stays), Q2 control 12 (Carlito f + ZWJ + i ligates under 'liga'); the sweep ("a ZWJ never stopped a context"). Drawing the line at the syllable stages: decision, the narrowest reading; Bench question round 3.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0120
- Rule: Supersedes R-TS-0035 and R-TS-0011 (the phase-0 path). Every one of the nine Indic scripts is now shaped by the Indic engine and every other script by the default engine; no run is mapped character by character with default advances any more.
- Source: decision. D-500 phase 3 (the south Indic engine, D-415 drops 1 to 3) leaves the phase-0 path unreachable; the D-514 stage 7 audit, TS-01.
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0121
- Rule: A run whose script needs a shaping engine the shaper lacks is shaped by the default engine and reported once per call as `ScriptNotShaped` (5). Such a script is one with a character whose Indic_Positional_Category is Left, Top_And_Left, Top_And_Left_And_Right, Left_And_Right or Bottom_And_Left (part of it is written before the base) or whose Indic_Syllabic_Category is Virama or Invisible_Stacker (conjuncts are stacked), other than the nine with the Indic engine (41 scripts in UCD 18.0.0, among them Sinhala, Khmer, Myanmar, Tibetan, Balinese and Javanese). Visual-order scripts (Thai, Lao, Tai Viet) have neither and are not reported. Joining scripts written left to right (Mongolian, Phags-pa) are not covered until the joining data is pinned with the Arabic work.
- Source: spec + decision. UCD 18.0.0 IndicPositionalCategory.txt, IndicSyllabicCategory.txt and Scripts.txt (UAX #44); the audit's probes (Sinhala, Khmer and Myanmar pre-base vowel signs left after the consonant). Deriving the list from those two properties: decision; D-514 stage 7 audit TS-02 (name proposed by the audit). A test derives the list again from the pinned files.
- Code: src/Chuvadi.Text.Shaping/ScriptClasses.cs, src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0122
- Rule: A run whose script is written right to left, shaped left to right (the direction left at its default, the script given or detected), is shaped as before (logical order, no joining) and reported once per call as `DirectionNotSupported` (6). A right-to-left script is one with a character whose Bidi_Class is R or AL (37 scripts in UCD 18.0.0). An explicit `TextDirection.RightToLeft` is still refused with `NotSupportedException`, as before.
- Source: spec + decision. UCD 18.0.0 UnicodeData.txt (Bidi_Class, field 4) and Scripts.txt; UAX #9 (R and AL are the strong right-to-left classes). Reporting rather than refusing, so a caller's mixed document still shapes: decision; D-514 stage 7 audit TS-03.
- Code: src/Chuvadi.Text.Shaping/ScriptClasses.cs, src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0123
- Rule: When `OpenTypeFont.Damage` (R-OT-0059) lists 'cmap', 'GDEF', 'GSUB' or 'GPOS', every call with that font reports `FontTableDamaged` (8) once, naming the first such table and the reason. The output is unchanged: damaged parts read as empty (the malformed-font contract).
- Source: decision. D-514 stage 7 audit TS-05 (name proposed by the audit); Chuvadi.OpenType's damaged-data rule (README "Behaviour on damaged data").
- Code: src/Chuvadi.Text.Shaping/ShapingFont.cs, src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0124
- Rule: Under `Script.Detect`, when a character after the first one that has a script (not Common, Inherited or Unknown) has another such script and its Script_Extensions don't list the first, the run is still shaped as the first script (R-TS-0061) and `MixedScriptRun` (7) is reported once per call. An explicit script is not checked.
- Source: spec + decision. UAX #24 (Script and Script_Extensions); UCD 18.0.0 Scripts.txt and ScriptExtensions.txt. Reporting rather than splitting: decision, pending Arun's choice (D-514 stage 7 audit TS-04; the triage note's question 1).
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0125
- Rule: Supersedes R-TS-0073 in part (its "the first stage ... isn't limited"). In the Indic engine the first stage (rvrn, ccmp, locl) also matches inside one syllable, as the basic and presentation forms do. Its ligatures still look past a ZWJ (R-TS-0062): the ligature ZWJ stop of R-TS-0109 applies to the basic and presentation forms only. The discretionary features after the presentation forms (calt, clig, rlig and the rest) stay unlimited.
- Source: statement. inputs/phase3-blackbox-statement-12.md Q5 feature table (Telugu Ka + e: 'ccmp' and 'locl' form past a ZWJ; Carlito f + i under Telu: nothing forms in 'ccmp' or 'locl', while 'calt', 'clig' and 'rlig' form fi) and controls 5, 6; "Rule observed for Q5" ("ccmp and locl also stay inside one syllable"). 'rvrn' goes with the stage it is applied in: decision, untested.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0126
- Rule: Under the Indic engine the 'liga' feature is not applied, whether by default or asked for with a feature setting. Its lookups still apply under the default engine.
- Source: statement. inputs/phase3-blackbox-statement-12.md Q5 3, 4 and controls 4, 10, 11 ("a liga lookup never runs in this setup, even with liga switched on explicitly"), the feature table's 'liga' row (forms under Latn only). Ignoring an explicit setting too: following the statement; listed for approval.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0127
- Rule: Supersedes R-TS-0017 in part (its default list). 'clig' is on by default in both engines, with ccmp, locl, calt, liga, cpsp, kern, mark and mkmk, and a setting with value 0 switches it off. In the Indic engine it applies with the discretionary features (not limited to a syllable; its ligatures look past a ZWJ).
- Source: spec + statement. OpenType 1.9.1 feature registry, 'clig' ("UI suggestion: This feature should be active by default"); inputs/phase3-blackbox-statement-12.md Q5 feature table ('clig' forms under Latn and under Telu, past a ZWJ, and across f and i).
- Code: src/Chuvadi.Text.Shaping/Engine/ShapePlan.cs

## R-TS-0110
- Rule: Supersedes R-TS-0083 (the same rule; its source is now a statement, not a decision). The dot reph U+0D4E (Consonant_Preceding_Repha) is the reph of the consonant, independent vowel or placeholder that follows it, as Ra + Halant is, and is placed as the reph is (AfterMain, steps a to f). Followed by anything else, or by nothing, it starts a broken syllable whose dotted circle goes after it, and it is that circle's reph: with a halant after the circle, it goes after the halant and a joiner after it.
- Source: Unicode + statement. The Unicode Standard 18.0, chapter 12, Malayalam "Dot Reph"; MS-MLYM "Reorder reph" step b; inputs/phase3-blackbox-statement-9.md P3-A3 1 to 11 and controls 1 to 11 (over a consonant, conjunct, chillu, typed circle, NBSP, independent vowel or digit; on an inserted circle before a joiner, a space, a virama, another dot reph or nothing, after the virama and its joiner; both Malayalam fonts).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0111
- Rule: Supersedes R-TS-0084 (the same rule; its "two reverse" is now a statement, not a decision). In Malayalam and Tamil (reorder class BeforeMain), final reordering moves each pre-base matra glyph in turn immediately before the main consonant, after any half forms and after a halant + ZWJ before it. Two pre-base matras end up in reverse order.
- Source: spec + statement. MS-MLYM and MS-TAML "Character reordering Classes" (BeforeMain), "Reorder matras"; inputs/phase3-blackbox-statement-9.md P3-A1 1 to 8 and controls 1 to 9 (two or three pre-base signs always reversed, on a consonant, independent vowel, chillu, typed or inserted circle, conjunct, after a half form or a visible virama; both Malayalam fonts); the corpus (one Malayalam line, two Tamil lines).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0112
- Rule: Supersedes R-TS-0085 (the same rule; Malayalam now rests on a statement). Supersedes R-TS-0068 in part (its 'blwf' mask outside Devanagari), as R-TS-0085 did. Under an old script tag, 'blwf' applies to the glyphs before the base too (the half mask bit) in Devanagari only. In the other scripts it applies to the glyphs after the base (the post mask bit), so a consonant before the base takes its half form.
- Source: statement + decision. inputs/phase2-blackbox-statement-4.md F1 (Devanagari); inputs/phase3-blackbox-statement-9.md P3-A1 5 and P3-A2 12 (mlym: La or Ra + Virama before the base gives its half form, 150 or 148, not a below-base form). The other scripts: decision, as before.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0113
- Rule: Supersedes R-TS-0086 (the same rule; its position is now a statement, not a decision). The Malayalam pure killers U+0D3B and U+0D3C (Pure_Killer) are vowel signs for the syllable: they take the vowel sign's slot, a vowel sign may follow, and an avagraha takes none. They go after the below-base consonants and before the post-base ones (BeforePost), so before U+0D3E and U+0D57 too.
- Source: UCD + statement. UCD 18.0.0 IndicSyllabicCategory (Pure_Killer); inputs/phase3-blackbox-statement-9.md P3-A2 1 to 14 and controls 1 to 13 (straight after the base or its conjunct and below-base forms, before post-base forms and every vowel sign after the base, whatever the input order; on a circle after an anusvara or visarga and on an avagraha; on a chillu with no circle; two killers in typed order; both Malayalam fonts).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0114
- Rule: Supersedes R-TS-0050 in part (its "vedic signs go to the end", for the Gurmukhi udaat). The Gurmukhi udaat U+0A51 goes after the base and its below-base forms and before a post-base consonant (BeforePost), but not ahead of a sign typed before it (it then keeps that sign's position, after it).
- Source: statement + corpus. inputs/phase2-blackbox-statement-7.md K3 control 6 (Ka + Halant + Ya + udaat: udaat before the post-base Ya), controls 15, 16 (after the below-base Ra and Va); inputs/phase2-blackbox-statement-4.md H6 (the udaat with the nasal signs, unchanged); the corpus (words 2162 and 2882: Ka + yakash + udaat keeps the typed order). Every Gurmukhi row of statements 3 to 7 matches (102 of 102).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0128
- Rule: Supersedes R-TS-0098 (U+0CF3 no longer ends the modifiers). A Kannada syllable takes at most two syllable modifiers after its signs (anusvara U+0C82, visarga U+0C83, candrabindu U+0C81, U+0CF3), in any order, repeated or not. A third starts a broken syllable with its dotted circle. A vowel sign or nukta after a modifier still starts one (as before).
- Source: statement. inputs/phase3-blackbox-statement-13.md Q6 1 to 6 and controls 1 to 12 (U+0CF3 followed by an anusvara, visarga, candrabindu or U+0CF3: no circle; the third modifier always on a circle, whichever it is); statement 10 P3-A8 4 (the candrabindu there is the third). Kannada only: the statement tests Kannada; other scripts unchanged (decision, the narrowest reading).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0129
- Rule: After a vowel sign, a ZWNJ followed by a syllable modifier stays in the syllable, and the modifiers follow it there (no dotted circle). The ZWNJ takes the position of the sign before it (R-TS-0050), and opens its own cluster with the mark after it (R-TS-0047).
- Source: statement. inputs/phase3-blackbox-statement-13.md Q7 controls 9 and 10 (Devanagari Ka + i or u + ZWNJ + candrabindu: no circle, the ZWNJ and candrabindu in cluster 2, the ZWNJ before Ka with the i).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0130
- Rule: Supersedes R-TS-0097 (its grouping by syllable). The merge for a glyph that moved (R-TS-0047) is a union over source clusters again, except for a ZWNJ in the stretch: it takes the merged cluster on its own, and the glyphs that share its source cluster (the mark after it, in its syllable or the next) keep theirs. When the ZWNJ's cluster is the smallest of the stretch, it is joined as before.
- Source: statement. inputs/phase3-blackbox-statement-10.md P3-A8 1, 2 and control 6; inputs/phase3-blackbox-statement-13.md Q7 1 to 4 (Devanagari, Bengali, Telugu: the circle and mark after a moved ZWNJ keep its index) and controls 9, 10 (in the same syllable, the candrabindu after a moved ZWNJ keeps 2); the Bengali and Odia reph lines of the corpus (a vowel sign sharing the base's cluster joins the merge), which ruled out a merge by position only.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0115
- Rule: Supersedes R-TS-0093 in part (its "on a dotted circle, on a typed circle or on a placeholder"). A Bindu that is a letter (R-TS-0091: U+09FC, U+0C80, U+0D04) also takes each further halant + consonant with such a form, as a consonant base does; an avagraha still takes none (R-TS-0096).
- Source: statement. inputs/phase3-blackbox-statement-14.md P3-A10 11 and control 5 (U+0C80 + halant + Ssa + halant + Ka: both consonants subscript, one cluster, no circle); P3-A10 10, 12 (U+09FC and U+0D04: the consonant has no such form, so it stands alone, unchanged); P3-A10 1 to 7 (avagraha: unchanged).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0116
- Rule: Supersedes R-TS-0093 in part (its "a below-base form, or a post-base form"). A consonant with a pre-base form (the pre-base Ra, 'pref') also joins a dotted circle, a typed circle or a placeholder, and then goes in front of it, as it goes in front of a consonant base; where the font makes the Ra post-base instead (mlym, 'pstf'), it stays after it.
- Source: statement. inputs/phase3-blackbox-statement-14.md P3-A15 3 (mlm2: Ra 162 in front of the inserted circle; mlym: after it, one cluster) and controls 3 to 6 (Ka and the typed circle the same way), P3-A15 1, 2, 4 to 8 (post-base and below-base forms, unchanged).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0131
- Rule: Supersedes R-TS-0061 in part (its "a run that mixes scripts is shaped as its first script") and supersedes R-TS-0124 (MixedScriptRun is withdrawn; value 7 is left unused). Under `Script.Detect` the run is split into script runs by `ScriptItemizer` (R-TS-0101, UAX #24), and each run is shaped with its own script and engine into the one buffer, its clusters the UTF-16 indices of the whole text. The diagnostics are checked per run, each kind still at most once per call (R-TS-0014). A run with no letter of a specific script is one Latin run, as before. With an explicit script nothing is split.
- Source: decision + spec. D-520 (Arun, the stage-7 triage question 1, option (a)); UAX #24 section 5 through R-TS-0101; the D-514 stage 7 audit TS-04 ("Dr. रमेश" in one run).
- Code: src/Chuvadi.Text.Shaping/TextShaper.cs

## R-TS-0132
- Rule: The local gate takes Bench's black-box regression pack (`--regression <folder>`, with `--mods <folder>` for the test-only font copies): every row of regression-rows.json is shaped with its font (checked against the pack's source SHA-256), script, features (D-68 is the default features with cpsp off, then each listed feature off) and input, and compared with the expected output, glyph ids or glyph names (from a version 2.0 'post' table) as the row gives them. A row that doesn't match fails the gate; rows that can't run are counted as skipped.
- Source: decision. D-520 (add the pack to the gate); the pack's README (row fields, the D-68 feature set, the names format).
- Code: tools/Chuvadi.Text.Shaping.Gate/Program.cs

## R-TS-0133
- Rule: Supersedes R-TS-0022 in part (in Indic text). A ligature that takes in the base consonant is the base (as before) and also takes the base's feature mask, so the features meant for glyphs before the base (half) don't apply to it.
- Source: statement. inputs/phase2-blackbox-statement.md Q1 13 (Ka + Halant + Ssa + Halant: the KSSA conjunct 90 and a visible halant 103, not the half form of the conjunct); Bench regression pack row R0039.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0134
- Rule: Supersedes R-TS-0129 in part (ZWNJ only). After a vowel sign, a joiner (ZWJ or ZWNJ) followed by a syllable modifier or by a second joiner stays in the syllable; the modifiers after it join it, and a second joiner starts a broken syllable with its dotted circle before it. A ZWJ stays in the cluster before it (level 0); a ZWNJ opens its own (R-TS-0047).
- Source: statement. inputs/phase3-blackbox-statement-16.md Q9 1 to 5 and controls 1 to 10 (ZWJ or ZWNJ: no circle; two ZWNJs or two ZWJs: a circle after the first; the clusters).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0135
- Rule: Supersedes R-TS-0128 in part (its "Kannada only"). Every Indic script's syllable takes at most two syllable modifiers (candrabindu, anusvara, visarga, Kannada U+0CF3, Gurmukhi adak bindi and bindi, the nasal signs after the udaat counted too); the third starts a broken syllable with its dotted circle, which takes the fourth as well. The Tamil visarga U+0B83 isn't a modifier there (unchanged: it stands on its own).
- Source: statement. inputs/phase3-blackbox-statement-16.md Q8 1 to 11 and controls 1 to 12 (Devanagari, Bengali, Gujarati, Odia, Gurmukhi, Telugu, Malayalam in both fonts, Tamil, Kannada; control 8, Tamil visarga).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0136
- Rule: Supersedes R-TS-0027 in part (its advance zeroing, in the default engine). After GPOS (and before attachment offsets are resolved), the default engine sets the advance of every glyph the font's GDEF classes as a mark to 0, attached or not, whatever lookups ran. The Indic engine keeps mark advances (R-TS-0103, confirmed).
- Source: statement. inputs/phase3-blackbox-statement-15.md Q3 9 and controls 6 to 8 (Tamil text as Latn: the anusvara's 352 is 0 with dist, mark, abvm and kern off; the copy with the anusvara unclassified keeps 352), Q3 1 to 5 and controls 1 to 5, 9 to 12 (Indic shaping keeps it; only 'dist' takes it back). Zeroing after GPOS rather than before: decision, the rows can't tell them apart.
- Code: src/Chuvadi.Text.Shaping/Engine/DefaultShaper.cs

## R-TS-0137
- Rule: Supersedes R-TS-0027 in part (its advance zeroing at attachment, E9 b, now removed in both engines) and R-TS-0103 in part (its condition). Attaching a glyph by a mark-attachment lookup never changes its advance; the default engine's zeroing of every GDEF mark after GPOS (R-TS-0136) is the only rule that sets a mark's advance to 0, so a glyph the font doesn't class as a mark keeps its advance when attached. The Indic engine keeps mark advances (R-TS-0103) only when the font declares the script, by its new or its old tag (for example tml2 or taml), in GSUB or GPOS; DFLT doesn't count. When it doesn't, every GDEF mark ends at advance 0, as in the default engine.
- Source: statement + spec. inputs/phase3-blackbox-statement-15-latin-rows.md (the Latin rows restated, D-615): rows 6 and 7 (U+0323, glyph 1775, a GDEF mark, ends at 0 under Latn attached or not), row 10 (shaped as Tamil or Devanagari in a font that declares neither, it ends at 0, not 495), the copy with the mark class removed (it keeps 495 under both scripts, attached by the same lookup), the copies declaring tml2 or taml (row 10 keeps 495). OpenType 1.9.1 GPOS "Lookup Type 4" ("Placement of the base glyph and advances of both glyphs are not affected"). Counting a declaration in GSUB or GPOS alone: decision, Bench didn't test one table alone (asked, D-623).
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs

## R-TS-0138
- Rule: Supersedes R-TS-0137 in part (which tables count). The Indic engine keeps mark advances only when the font's GSUB script list has one of the script's tags, new or old (for example tml2 or taml, dev2 or deva); GPOS's script list makes no difference, and DFLT doesn't count. A font with the tag in GPOS only, or with no GSUB, has its GDEF marks end at advance 0 under that script, as in the default engine. A GSUB script record with the tag counts whatever features it lists.
- Source: statement + decision. inputs/phase3-blackbox-statement-19.md (D-633): the Latin font with tml2, taml or dev2 added to GSUB only keeps the dot below's 495 under Tamil or Devanagari, attached or not (rows 1, 2, 5, 6, 9, 10); added to GPOS only, it ends at 0, as with neither (rows 3, 4, 7, 8, 11, 12; controls 1 to 4); in both, 495 (controls 5 to 8); the attachment is the same in every case. A record with no features counting: decision (statement 19 "Not tested"; Rule 5 item 167).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicPlan.cs, src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs


## R-TS-0117
- Rule: Supersedes R-TS-0111 in part (its "two pre-base matras end up in reverse order", for joiners). In Malayalam and Tamil, when final reordering moves the pre-base matra glyphs before the main consonant and reverses them, a joiner (ZWJ or ZWNJ) right after a matra glyph stays right after that glyph: the matra glyphs swap, each with the joiners that follow it.
- Source: statement. inputs/phase3-blackbox-statement-17.md P3-A16 4 (both Malayalam fonts), 8 and control 16 (Tamil), P3-A17 5, 6 (both fonts), P3-A19 4 (the joiner right after the pre-base e, in front of the base); the rule observed for P3-A16 ("the joiner follows the last part of the vowel sign"). The other scripts already matched (P3-A16 1, 9, 13; P3-A17 1 to 4).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0118
- Rule: Supersedes R-TS-0130 in part (its "the glyphs that share the ZWNJ's source cluster keep theirs", under the old model). Under the old model (mlym), a syllable whose final order has a pre-base matra in front of its base takes everything from that matra to the syllable's end into one cluster, the smallest; a ZWNJ and the mark after it are included. Glyphs in front of the matra (a Ra + virama) keep their cluster. The new model (mlm2) is unchanged.
- Source: statement. inputs/phase3-blackbox-statement-17.md P3-A16 4, 5, P3-A17 5, P3-A18 3 (mlym: all cluster 0; mlm2: the ZWNJ and the anusvara keep the ZWNJ's index) and P3-A17 6 (mlym: the Ra + virama in front keeps cluster 0, the rest cluster 2); the rule observed for P3-A19 (the mlym exception). From the matra to the syllable's end: the narrowest reading of what was observed (every mlym row has the ZWNJ after the matra).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0119
- Rule: Supersedes R-TS-0109 in part (its "contexts still do", for a context's input glyphs). In the Indic basic and presentation stages (LigatureStopsAtZwj), a context lookup's input glyphs don't look past a ZWJ, as a ligature's components don't; its backtrack and lookahead still look past one, and elsewhere nothing changes.
- Source: statement + font. inputs/phase3-blackbox-statement-17.md P3-A16 3 against control 3 (Bengali aa + ZWJ + candrabindu: the candrabindu stays after the aa-part and the ZWJ, at (−150, 0); without the ZWJ it comes between Ka and the aa-part). The Bengali font's 'abvs' lookup 160 (LookupFlag 0, a context with input aa + candrabindu that swaps them through lookup 13): read from the font's GSUB. Input only: the narrowest reading; R-TS-0109's sources (statement 11 Q2) are unchanged.
- Code: src/Chuvadi.Text.Shaping/Engine/LookupApplier.cs

## R-TS-0139
- Rule: (Number confirmed by Shaping, D-656: Shaping's next free number, given to the D-415 author.) Supersedes R-TS-0134 in part (its "after a vowel sign", for a broken syllable). In a broken syllable that starts with a vowel sign, a joiner (ZWJ or ZWNJ) followed by a syllable modifier stays in the syllable, and the modifiers after it join it: one dotted circle, inserted as the base, with the vowel sign and the joiner placed as on any base. A second joiner there is not covered (not observed).
- Source: statement. inputs/phase3-blackbox-statement-17.md P3-A18 control 5 (Devanagari i + ZWJ + candrabindu with no base: one circle, the i and the ZWJ in front of it, all cluster 0).
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicShaper.cs

## R-TS-0140
- Rule: Supersedes R-TS-0079 in part (its source: the decision for U+0D44, U+0D62 and U+0D63 is now a statement; the rule is unchanged). Malayalam U+0D44, U+0D62 and U+0D63, which the MS-MLYM table doesn't list, take the class of the other below signs: after the post-base consonants (AfterPost).
- Source: statement. inputs/phase3-blackbox-statement-14.md P3-A13 6 to 9 and controls 14, 15, 20, 21 (both Malayalam fonts: U+0D44 and U+0D62 after the post-base Ya and Va; after a killer; in input order with aa), and P3-A13 10 with controls 4 to 13 (the mlm2 difference there is the font's Ka + La conjunct, not the class); the rule observed for P3-A13.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0141
- Rule: Supersedes R-TS-0088 in part (its source: the decision for Telugu U+0C62 and U+0C63 is now a statement; the rule is unchanged). Telugu U+0C62 and U+0C63, which MS-TELU doesn't list, take the class MS-KNDA gives U+0CE2 and U+0CE3: after the base and before the below-base consonants (BeforeSub).
- Source: statement. inputs/phase3-blackbox-statement-14.md P3-A13 1 to 5 and controls 1 to 3, 16 to 19 (U+0C62 goes where the u goes, in front of a post-base Va form, while the vocalic r goes after it; Kannada U+0CE2 the same, control 19); the rule observed for P3-A13. The reading of MS-TELU's cut-off "BeforeSubscript/" cell stays R-TS-0088's.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs

## R-TS-0142
- Rule: Supersedes R-TS-0089 (its source: the decision is now a statement; the rule is unchanged). In Telugu and Kannada, 'blwf' applies only to the glyphs after the base (the post mask bit), not to the whole syllable: a consonant before the base keeps its halant form even when it has a below-base form.
- Source: statement. inputs/phase3-blackbox-statement-14.md P3-A12 1 to 8 and controls 1 to 13 (Telugu and Kannada: a consonant after a halant with no below-base form starts a new syllable, the consonants before it keep their 'haln' forms, and the reph goes between the two parts; only an 'akhn' conjunct holds together); the rule observed for P3-A12 ("This confirms R-TS-0089"). The corpus lines of R-TS-0089 still agree.
- Code: src/Chuvadi.Text.Shaping/Engine/Indic/IndicCategories.cs
