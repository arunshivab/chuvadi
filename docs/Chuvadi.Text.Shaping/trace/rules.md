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
