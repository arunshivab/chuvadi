# Chuvadi.Docs

A pure-BCL Word document (`.docx`) library for .NET 10. Write professional reports, read documents, fill designed templates, and protect files with real encryption — with **zero NuGet dependencies**. The shipped DLL is a single assembly built only on the .NET Base Class Library.

Part of the [Chuvadi](https://github.com/arunshivab/chuvadi) document library family, alongside `Chuvadi.Sheets` (xlsx + zip).

## Why

- **Zero dependencies.** Nothing to audit but this library and the .NET runtime. No transitive supply chain.
- **Real encryption.** Password protection uses OOXML Agile Encryption ([MS-OFFCRYPTO]): AES-256-CBC, iterated SHA-512 key derivation (100,000 rounds), and HMAC-SHA512 integrity that is **verified on read** — a tampered file is rejected, not silently opened.
- **Hardened reading.** Safe defaults for files from anywhere (2.4.1): decompression-bomb, memory and nesting limits on by default, DTD processing prohibited, no XXE surface; presets for untrusted and for very large trusted files.
- **Template-first report generation.** Design the document in Word; fill `{{Placeholders}}` from code with everything — styles, images, themes — preserved.

## Write a report

```csharp
using Chuvadi.Docs.Model;

var doc = new Document();
doc.AddParagraph("Quarterly Report", ParagraphStyle.Title);
doc.AddHeading("Financial Summary", 1);
doc.AddParagraph()
   .Text("Revenue grew ")
   .Text("18%", new TextFormat { Bold = true, ColorHex = "C00000" })
   .Text(" year over year.");

doc.AddBullet("Strong margins in services");
doc.AddBullet("New regional expansion", level: 1);
doc.AddNumbered("Review contracts");
doc.AddNumbered("Approve budget");

var t = doc.AddTable(3);
t.ColumnWidthsPt = new double[] { 180, 90, 110 };
t.HeaderRow("Item", "Qty", "Amount").Shade("DDE7F5");
t.AddRow("Widgets", "4", "Rs 480.00");
var total = t.AddRow();
total.Cell(0).SetText("Total", TextFormat.BoldText);
total.Cell(0).ColumnSpan = 2;
total.Cell(2).SetText("Rs 480.00", TextFormat.BoldText);

doc.Header.SetText("Acme Pvt Ltd - Confidential");
doc.Footer.Add(new Paragraph { Alignment = ParagraphAlignment.Right }
    .PageNumber(includeTotal: true)); // "Page 1 of 4"

doc.Page.Size = PageSize.A4;
doc.Page.Orientation = PageOrientation.Portrait;

doc.SaveTo("report.docx");
```

Every save to a path (`SaveTo(path)`, `SaveTo(path, EncryptionOptions)`, `DocxTemplate.Fill(inputPath, outputPath, …)`) writes beside the target and replaces it only when the save succeeded, so a failing save never leaves a truncated file or destroys the one being overwritten. An existing file keeps its permissions (Unix) or attributes and security settings (Windows), and a symbolic link stays a link (the file it points to is written). A missing folder, a read-only target and a folder at the path fail before anything is written, with the target's name in the error.

Paragraph styles: `Title`, `Heading1`–`Heading9`, `Quote`, `Normal`, plus lists, hyperlinks (`p.Hyperlink(text, url)`), page breaks (`doc.AddPageBreak()`), different first-page headers/footers (`doc.FirstPageHeader`), and landscape/Letter/Legal page setups.

## Character formatting, scripts and breaks

`TextFormat` covers the full run-property set: fonts per script slot, complex-script bold/italic/size, language, every underline style, caps/small caps, hidden, outline/shadow/emboss/engrave, superscript/subscript, baseline shift, character spacing and scaling, kerning, theme colors and arbitrary shading.

```csharp
// Indic text: Font works for Tamil and other complex-script text too (2.5.0): a run you build with Font,
// no ComplexScriptFont and Tamil text is saved with the font in the complex-script slot and marked
// complex script (w:cs), as Word does (see "Complex-script runs" below). FontForAllScripts sets every slot,
// East Asian included.
var tamil = new TextFormat { Font = "Nirmala UI", SizePt = 12, Bold = true, ComplexScriptLanguage = "ta-IN" };
doc.AddParagraph().Text("நோயாளி அறிக்கை — Patient report", tamil);

doc.AddParagraph().Text("H").Text("2", TextFormat.SubscriptText).Text("O, E = mc").Text("2", TextFormat.SuperscriptText);
doc.AddParagraph().Text("Ref:").Tab().Text("APL/2026/0042");
doc.Footer.Add(new Paragraph("Confidential").PositionalTab(PositionalTabAlignment.Right).PageNumber());   // right edge, whatever the tab stops
doc.AddParagraph("Example Clinic\n12 Sample Road, Testville");        // \n → line break
doc.AddParagraph().Text("Part 1").Break(BreakType.Page).Text("Part 2");
```

### Complex-script runs (2.2.0)

Word shows a run's complex-script font (`ComplexScriptFont`, `w:rFonts/@w:cs`) only when the run is marked complex script (`w:cs`); otherwise Tamil text shows in the Latin font (checked in Word on 11 Nov 2026). So when you save, a run **you built** gets `<w:cs/>` when all of these hold:
- `ComplexScriptFont` is set (directly or through `FontForAllScripts`), or, since 2.5.0 (D-01), `Font` is set and `ComplexScriptFont` and `ComplexScriptThemeFont` are not: then `Font` is also written as the complex-script font (`w:rFonts/@w:cs`). `ComplexScriptFont` still reads null; a template run that states its own complex-script font keeps it;
- `ComplexScript` is left unset (`ComplexScript = false` writes no flag, `true` writes it as always);
- its text has at least one character in the blocks below.

The whole run is marked, so a run mixing Tamil and English uses the complex-script font, size and bold for all of it, as Word does for text typed that way; split the run to keep English in the Latin font. Documents you load are saved as they were: their formats have `MirrorToComplexScript` off, and nothing is added.

The blocks (fixed; inclusive code points): Hebrew 0590–05FF, Arabic 0600–06FF, Syriac 0700–074F, Arabic Supplement 0750–077F, Thaana 0780–07BF, NKo 07C0–07FF, Samaritan 0800–083F, Mandaic 0840–085F, Syriac Supplement 0860–086F, Arabic Extended-B 0870–089F, Arabic Extended-A 08A0–08FF, Devanagari 0900–097F, Bengali 0980–09FF, Gurmukhi 0A00–0A7F, Gujarati 0A80–0AFF, Oriya 0B00–0B7F, Tamil 0B80–0BFF, Telugu 0C00–0C7F, Kannada 0C80–0CFF, Malayalam 0D00–0D7F, Sinhala 0D80–0DFF, Thai 0E00–0E7F, Lao 0E80–0EFF, Tibetan 0F00–0FFF, Myanmar 1000–109F, Khmer 1780–17FF, Mongolian 1800–18AF, Khmer Symbols 19E0–19FF, Vedic Extensions 1CD0–1CFF, Devanagari Extended A8E0–A8FF, Myanmar Extended-B A9E0–A9FF, Myanmar Extended-A AA60–AA7F, Hebrew presentation forms FB1D–FB4F, Arabic Presentation Forms-A FB50–FDFF, Arabic Presentation Forms-B FE70–FEFF, Rumi Numeral Symbols 10E60–10E7F, Tamil Supplement 11FC0–11FFF, Arabic Mathematical Alphabetic Symbols 1EE00–1EEFF.

This applies to documents saved with `SaveTo` and, since 2.3.0, to `DocxTemplate.Fill`: a filled value whose format has a complex-script font and whose text has complex-script characters gets `<w:cs/>` in the template run's properties. A `w:cs` the template run already states (on or off) is kept, and `ComplexScript = false` on the value still writes no flag.

Toggles added in 1.2 are tri-state (`bool?`): `null` inherits, `false` switches an inherited effect off.

## Paragraph formatting

Every paragraph owns a `ParagraphFormat`: spacing, line spacing, indents, pagination control, borders, shading, tab stops, outline level, bidi and East Asian typography.

```csharp
doc.AddParagraph("The patient was admitted with chest pain …").Configure(f =>
{
    f.Alignment = ParagraphAlignment.Justify;
    f.FirstLineIndentPt = 24;
    f.LineSpacing = LineSpacing.Multiple(1.5);
    f.SpaceAfterPt = 8;
});

// A boxed, shaded call-out:
doc.AddParagraph("Continue dual antiplatelet therapy for 12 months.").Configure(f =>
{
    f.Borders = ParagraphBorders.Box(new BorderSpec { WidthPt = 1.5, ColorHex = "C00000", SpacePt = 4 });
    f.Shading = Shading.Fill("FDE9E7");
});

// Invoice lines with a right-aligned, dot-leader tab:
doc.AddParagraph().Text("Angioplasty package").Tab().Text("₹ 1,85,000.00")
   .Configure(f => f.TabStops.Add(new TabStop(430, TabAlignment.Right, TabLeader.Dot)));

// Reuse settings across paragraphs (copies, never shares):
var body = new ParagraphFormat { SpaceAfterPt = 6, LineSpacing = LineSpacing.Multiple(1.15) };
doc.AddParagraph("…").ApplyFormat(body);
```

Headings run from `AddHeading(text, 1)` to `AddHeading(text, 9)`.

### Default spacing of a new document (2.3.0)

A new `Document` starts with Word's spacing for a new document: **8 pt after each paragraph and 1.08 lines** (`DocumentDefaults.StandardParagraphFormat`, written as `<w:spacing w:after="160" w:line="259" w:lineRule="auto"/>` in `w:pPrDefault`). Styles and paragraphs that set their own spacing keep it: the headings and the title keep their own space before and after, and note text keeps 0 pt after and single lines.

Without that spacing, Word lets the next line paint over marks that reach below their own line: at 0 pt after and single lines, Latha's Tamil vowel signs (ு, ூ, ழு) lose their lower part in Word. Chuvadi.Layout never clips body text, so its previews and PDFs show them whole either way.

Choose when you create the document:

```csharp
var forWord  = new Document();                            // DocumentPreset.Word: 8 pt after, 1.08 lines (the default)
var minimal  = new Document(DocumentPreset.Minimal);      // no default spacing: 0 pt after, single lines (the output before 2.3.0)

forWord.Defaults.ParagraphFormat.SpaceAfterPt = 6;        // or change one value
forWord.Defaults.ParagraphFormat = new ParagraphFormat(); // or drop the spacing later (the same as Minimal)
```

**Headers and footers** (D-374). As in Word, header and footer paragraphs do not take the body's spacing: a `Word` document has Word's Header and Footer styles (based on Normal, no space after, single lines, a centre tab at 225.65 pt and a right tab at 451.3 pt, the middle and end of an A4 page's text width with 1-inch margins), and every header or footer paragraph whose style is not set uses them, whether you add it with `Add`, `SetText` or in a table cell. It is saved with that style, and `GetEffectiveParagraphFormat` resolves it so, so Chuvadi.Layout lays it out as Word does. A paragraph whose style you set keeps it, an explicit `Style = ParagraphStyle.Normal` included (2.4.0, D-387: `Paragraph.IsStyleSet` says which; `ResetStyle()` makes it "not set" again). Text boxes in headers keep Normal.

```csharp
doc.Header.Add(new Paragraph("Clinic name"));          // style not set: written and resolved in Header (0 pt after, single lines)
doc.Header.Add(new Paragraph("Address") { Style = ParagraphStyle.Normal }); // set to Normal: stays Normal (2.4.0)
doc.Defaults.HeaderParagraphStyleId = null;           // header paragraphs in Normal instead
doc.Defaults.FooterParagraphStyleId = "MyFooter";     // or your own paragraph style
```

The Header style's tab stops come first, as in Word (D-376). A header written as text, Tab, text, with its own right tab stop, now puts the second text on the centre tab (225.65 pt) rather than at the right tab, exactly as Word shows it. To keep the 2.2.0 look, use one of these:

```csharp
p.Configure(f => f.TabStops.Add(new TabStop(225.65, TabAlignment.Clear)));   // remove the centre tab for this paragraph
doc.Defaults.HeaderParagraphStyleId = null;                                    // or keep header paragraphs in Normal
```

**Other page sizes** (2.4.0, D-387). The Header and Footer tabs are the ones Word writes for a new A4 document, and they don't move when you change the page size or margins, as in Word, whose styles keep the tabs they were created with. For US Letter with 1-inch margins (468 pt of text width), set them once on the two styles:

```csharp
doc.Section.Page.Size = PageSize.Letter;                                  // 8.5 x 11 in; the margins stay 1 inch
foreach (var id in new[] { "Header", "Footer" })
{
    var tabs = doc.Styles[id].ParagraphFormat.TabStops;
    tabs.Clear();
    tabs.Add(new TabStop(234, TabAlignment.Center));                      // the middle of 468 pt
    tabs.Add(new TabStop(468, TabAlignment.Right));                       // the end
}
```

For any other page, use half the text width (page width less the left and right margins) for the centre tab and the full width for the right tab.

Use `Word` for documents people will open in Word. `Minimal` suits documents only shown through Chuvadi, or callers who set every paragraph's spacing themselves. The two presets differ only in this spacing and the Header and Footer styles (a `Minimal` document is the 2.2.0 output byte for byte): both have the other built-in styles, Calibri 11 pt and compatibility mode 15.

A loaded document keeps the defaults its file has (or none), and its header and footer paragraphs keep the style the file gives them, so loading and saving never adds spacing or styles. Markdown, HTML and text imports into a new document get the new spacing; imports into a document you pass keep that document's defaults.

## Styles and effective formatting

```csharp
var doc = new Document();
doc.Defaults.RunFormat = new TextFormat { FontForAllScripts = "Nirmala UI", SizePt = 10.5 };

var note = doc.Styles.AddParagraphStyle("ClinicalNote", "Clinical Note");   // based on Normal
note.ParagraphFormat.IndentLeftPt = 18;
note.RunFormat = new TextFormat { Italic = true, ColorHex = "404040" };

var drug = doc.Styles.AddCharacterStyle("DrugName", "Drug Name");
drug.RunFormat = new TextFormat { Bold = true };

doc.AddParagraph("Patient tolerated the procedure well.").StyleId = "ClinicalNote";
doc.AddParagraph().Text("Give ").StyledText("Clopidogrel", "DrugName").Text(" 75 mg daily.");
```

To render or measure text exactly as Word would style it, resolve the effective formatting — defaults, then the paragraph style chain, then the character style chain, then direct formatting, with Word's exclusive-or rule for bold/italic/caps toggles:

```csharp
var loaded = Document.Load("report.docx");
foreach (var p in loaded.Blocks.OfType<Paragraph>())
{
    ParagraphFormat pf = loaded.GetEffectiveParagraphFormat(p);
    foreach (var run in p.Runs)
    {
        TextFormat f = loaded.GetEffectiveRunFormat(p, run);   // f.SizePt, f.Bold, f.ComplexScriptFont …
    }
}
```

### Theme fonts and colours

A run can name a theme font (`TextFormat.AsciiThemeFont` … `ComplexScriptThemeFont`, for example `ThemeFont.MinorHAnsi`) or a theme colour (`ThemeColor.Accent1` with a tint or shade) instead of a name or a hex value. `Document.Theme` reads the document's theme (`word/theme/theme1.xml`), and two methods turn the references into names and colours:

```csharp
var loaded = Document.Load("report.docx");
string? body = loaded.GetThemeFontName(ThemeFont.MinorHAnsi);          // "Calibri"
string? tamil = loaded.GetThemeFontName(ThemeFont.MinorBidi);          // "Latha" when the file's theme-font language is ta-IN
string accent = loaded.GetThemeColorHex(ThemeColor.Accent1, tint: 0x99); // "8FAADC"
IReadOnlyDictionary<string, string> scripts = loaded.Theme.MinorFonts.ScriptFonts; // script code → typeface, for example "Taml" → "Latha"
```

- **Fonts** follow ECMA-376 §17.15.1.88: the language for the slot comes from `Document.ThemeFontLanguages` (Latin for Ascii and HAnsi, EastAsia, ComplexScript for Bidi); if the theme has a script font for that language's script, that font, otherwise the scheme's Latin, East Asian or complex-script typeface. The East Asian and complex-script typefaces are often empty in Office themes, and then the result is null when no script font applies: use the run's own font. The language → script table is Chuvadi's (Word's is not published) and covers the scripts Office themes list. When the file states no theme-font languages, Word guesses from the Office install language and the keyboards; Chuvadi follows the standard and uses the scheme's fonts.
- **Colours** are six-digit hex. `Text1`, `Background1`, `Text2`, `Background2` and the accent and hyperlink colours go through `Document.ColorSchemeMapping` (Word's default mapping when the file states none); the tint and shade change the HSL lightness, as Word does.
- **Without a theme part** (new documents, many generated files), the Office 2013–2022 defaults apply: Calibri Light and Calibri, no East Asian or complex-script font, the Office colours. `Theme.IsBuiltInDefault` says so. Chuvadi.Layout uses the same defaults.

### Document settings and compatibility mode

`word/settings.xml` holds document-wide settings. Load reads them and Save writes them back:

```csharp
var doc = new Document();
// doc.Compatibility.Mode is 15 (Word 2013 and later): Word opens the file without "[Compatibility Mode]".
doc.Compatibility.NoColumnBalance = true;          // Word's "Don't balance columns" (w:compat/w:noColumnBalance)
doc.AutoHyphenation = true;
doc.HyphenationZonePt = 18;
doc.ThemeFontLanguages.ComplexScript = "ta-IN";
doc.DecimalSymbol = ",";
```

- **`Compatibility`:** the compatibility mode (`Mode`: 11 = Word 2003, 12 = Word 2007, 14 = Word 2010, 15 = Word 2013 and later), the 65 legacy layout options of `w:compat` as `bool` properties named after their elements (`NoColumnBalance`, `UseFELayout`, `DoNotExpandShiftReturn`, …), and every other `w:compatSetting` in `OtherSettings`, kept as found. A new document is in mode 15. A loaded document keeps the file's mode, or none when the file states none (Word then opens it in compatibility mode, as it did before).
- **Also:** `ThemeFontLanguages`, `ColorSchemeMapping`, `AutoHyphenation`, `ConsecutiveHyphenLimit`, `HyphenationZonePt`, `DoNotHyphenateCaps`, `CharacterSpacingControl`, `NoPunctuationKerning`, `BookFoldPrinting`, `BookFoldReversePrinting`, `BookFoldPrintingSheets`, `DisplayBackgroundShape`, `DecimalSymbol` and `ListSeparator`, next to the older `DifferentOddAndEvenPages`, `MirrorMargins`, `GutterAtTop`, `DefaultTabStopPt`, `UpdateFieldsOnOpen`, `TrackRevisions`, `EmbedTrueTypeFonts` and `SaveSubsetFonts`.
- **Not kept** through load → save: editor state (zoom, view, proofing state, revision IDs, document variables, mail merge, the attached template). `DocxTemplate` copies the template's settings.xml unchanged.

## Tables

```csharp
var t = doc.AddTable(4);
t.ColumnWidthsPt = new double[] { 150, 70, 70, 110 };
t.Format.Borders = TableBorders.Horizontal(BorderSpec.Single(0.75, "7F7F7F"));
t.Format.CellMargins = new CellMargins { LeftPt = 5.4, RightPt = 5.4 };
t.Format.Caption = "Lab results";                       // read by screen readers

var head = t.HeaderRow("Test", "Result", "Unit", "Reference");   // repeats on every page
head.CantSplit = true;

var hb = t.AddRow("Haemoglobin", "13.2", "g/dL", "13.0–17.0");
hb.Cell(0).VerticalMerge = VerticalMerge.Restart;        // merge down
t.AddRow("", "4.8", "×10⁶/µL", "4.5–5.5").Cell(0).VerticalMerge = VerticalMerge.Continue;
hb.Cell(1).Shading = Shading.Fill("FFC7CE");              // flag an abnormal value
hb.Cell(2).VerticalAlignment = CellVerticalAlignment.Center;

var notes = t.AddRow();
notes.Cell(0).SetText("Remarks");
notes.Cell(0).ColumnSpan = 3;
var inner = notes.Cell(3).AddTable(2);                   // nested table
```

Table styles carry conditional formats for the header row, total row, first/last column, banding and corner cells:

```csharp
var st = doc.Styles.AddTableStyle("LabGrid", "Lab Grid");
st.TableFormat.Borders = TableBorders.Horizontal(BorderSpec.Single(0.5, "BFBFBF"));
st.Conditional(TableRegion.FirstRow).CellFormat.Shading = Shading.Fill("1F3864");
st.Conditional(TableRegion.FirstRow).RunFormat = new TextFormat { Bold = true, ColorHex = "FFFFFF" };
st.Conditional(TableRegion.OddRowBand).CellFormat.Shading = Shading.Fill("DEEAF6");
t.Format.StyleId = "LabGrid";
t.Format.Look = TableLook.FirstRow | TableLook.NoVerticalBand;

// Renderers: resolve what Word would draw for a cell, and the text inside it.
TableCellFormat cell = doc.GetEffectiveCellFormat(new TableCellRef(t, Row: 2, Column: 1));
TextFormat text = doc.GetEffectiveRunFormat(paragraph, run, new TableCellRef(t, 2, 1));
```

Regions apply in the order Word uses (whole table, column bands, row bands, first/last row, first/last column, corner cells); with no `TableLook` set anywhere, Word's default look (header row, first column, banded rows) applies. Loaded tables are capped at Word's 63 columns.

## Lists

`AddBullet` / `AddNumbered` use built-in default lists. For anything else, create lists in `doc.Numbering`:

```csharp
var steps = doc.Numbering.AddNumberedList(NumberFormat.LowerRoman, "({0})");    // (i) (ii) (iii)
doc.AddListItem("Collect the sample", steps);
doc.AddListItem("Label it", steps);

var again = doc.Numbering.Restart(steps);                 // Word's "Restart at 1"
var from10 = doc.Numbering.Restart(steps, startAt: 10);

var legal = doc.Numbering.AddList(NumberingDefinition.PerLevel(
    (NumberFormat.UpperRoman, "%1."), (NumberFormat.Decimal, "%1.%2")));
legal.Definition.Level(1).IsLegal = true;                 // I.  then 1.1 (decimals under roman)

var tamil = NumberingDefinition.Numbered(NumberFormat.Custom, "{0}.");
tamil.Level(0).CustomFormat = "௧, ௨, ௩, ...";             // Tamil digits

// Numbered headings through styles: 1. / 1.1. / 1.2. …
var outline = doc.Numbering.AddOutlineList();
outline.Definition.Level(0).ParagraphStyleId = "Heading1";
doc.Styles["Heading1"].ListInstance = outline;

// Renderers: the label Word shows for each list paragraph.
foreach (var (paragraph, label) in doc.GetListLabels())
    Console.WriteLine($"{label.Text}\t{paragraph.GetText()}");
```

Every list option is in the model: all 63 number formats, custom formats, start values, restart rules, legal numbering, suffix (tab/space/nothing), label alignment, level indents and tabs, label font, linked styles, `numStyleLink`, and per-list level overrides. Labels are computed the way Word counts them (verified against LibreOffice); formats without a built-in rendering (East Asian counting systems, Hebrew, Arabic and Thai letters, text in other languages) fall back to decimal digits in `GetListLabels`, but are still written and read exactly.

## Sections, columns, headers and watermarks

```csharp
doc.Section.PageNumbering.Format = NumberFormat.LowerRoman;   // i, ii, iii for the front matter
doc.Header.SetText("Lab Report");
doc.AddParagraph("Preface …");

var results = doc.AddSectionBreak(SectionStart.NextPage);      // new section; headers linked to the previous
results.Page.Orientation = PageOrientation.Landscape;
results.PageNumbering.Format = NumberFormat.Decimal;
results.PageNumbering.Start = 1;
results.Columns.Count = 2;
results.Columns.Separator = true;
results.EvenPageHeader.SetText("Results — even pages");        // turns on odd/even headers
results.Watermark = new TextWatermark("DRAFT");                 // Word's WordArt watermark
results.Page.SetCustomSize(288, 432);                           // or A3, A5, B5, Executive, Tabloid…
```

Every section property is in the model: start type, page size/orientation/margins/gutter/header distance, columns (equal or unequal, separator line), default/first/even headers and footers (linked or blank, with tables), page numbering (format, restart, chapter numbers), line numbers, page borders, vertical alignment, text direction, right-to-left layout and the document grid. `Document.Load` reads all of it back, headers and footers included.

## Fields, notes, bookmarks and text boxes

```csharp
doc.AddTableOfContents(1, 3);                                   // TOC field; Word fills it in on open
doc.AddHeading("Results", 1).Bookmarked("Results", "");
doc.AddParagraph("See ").InternalLink("the results", "Results").Text(" on page ").PageRef("Results");
doc.AddParagraph("Total: ").Field("REF Total \\h", "₹ 1,85,000");    // any field, with its cached result
doc.AddParagraph("Dose as per protocol").Footnote(doc, "NCCN guideline, 2026.");
doc.AddParagraph("Printed on ").Date("dd/MM/yyyy");
var box = new TextBox { WidthPt = 200, HeightPt = 80, FillHex = "FFF2CC" };
box.Paragraphs.Add(new Paragraph("Fasting from midnight."));
doc.AddParagraph("Instructions").TextBox(box);
doc.Properties.Title = "Discharge summary";
doc.Properties.SetCustom("PatientId", "P-0042");
doc.Append(Document.Load("annexure.docx"), new AppendOptions { StartSection = SectionStart.NextPage });
```

Loaded documents keep their footnotes, endnotes, bookmarks, fields, text boxes, floating tables, embedded fonts and properties through load → save.

### Comments and tracked changes

```csharp
var note = doc.Comments.Add("Dr. Jane Example", "Please confirm the dose.");
doc.AddParagraph("The dose is ").Commented("2 Gy per fraction", note);
doc.Comments.Reply(note, "Physicist", "Confirmed against the plan.").Done = true;

doc.TrackRevisions = true;
doc.AddParagraph("Dose: ").TrackedDelete("2 Gy", "Reviewer").TrackedInsert("1.8 Gy", "Reviewer");
foreach (var r in doc.GetRevisions()) Console.WriteLine($"{r.Mark.Type} by {r.Mark.Author}");
doc.AcceptAllRevisions();                                       // or RejectAllRevisions()
```

`TrackedInsert` and `TrackedDelete` date a revision now when you give no date. For anything they don't cover, such as a tracked insertion in a character style, a revision with no date, or a deletion of someone else's insertion, build the `Run` and add it with `Paragraph.Add` (2.5.0); it is kept exactly as built:

```csharp
doc.AddParagraph("Dose: ").Add(new Run("1.8 Gy", TextFormat.None)
{
    CharacterStyleId = "Strong",
    Revision = new RevisionMark(RevisionType.Insert, "Reviewer"),   // no date: Word shows none
});
```

## Fill a template (the recommended way to generate reports)

Design `invoice-template.docx` in Word — logo, fonts, layout, everything — with `{{Placeholders}}` where values go:

```csharp
DocxTemplate.Fill("invoice-template.docx", "invoice-0042.docx", new Dictionary<string, string>
{
    ["CustomerName"] = "Acme Pvt Ltd",
    ["InvoiceNo"]    = "0042",
    ["Total"]        = "Rs 54,000.00",
});
```

Everything in the template is preserved byte-for-byte except the replaced text — images, styles, themes, tables. Line feeds and tabs inside a value become line breaks and tabs in the same run. Placeholders are replaced in the body, headers, footers, footnotes, and endnotes. Word frequently splits typed text across runs; a split placeholder is gathered into its first run and the surrounding runs keep their own formatting. Unmatched placeholders are left as-is so they're visible during review.

### Repeating rows, blocks and conditions

```
| Test             | Result      | Unit              |        ← header row, untouched
| {{#Tests}}{{Name}} | {{Result}} | {{Unit}}{{/Tests}} |      ← repeated once per test

{{#Groups}}                    ← marker paragraphs: the paragraphs/tables between repeat
Heading: {{Title}}
  …a table with its own {{#Tests}} rows (nested repeat, item scope)…
{{/Groups}}

{{?Urgent}}URGENT{{/Urgent}}{{^Urgent}}routine{{/Urgent}}     ← inline conditions
Tags: {{#Tags}}[{{.}}]{{/Tags}}                               ← inline repeat of plain values
{{Customer.Name}}                                             ← nested object
```

```csharp
var data = new TemplateData()
    .Set("Patient", "R. Kumar")
    .SetFlag("Urgent", true)
    .Set("Flag", TemplateValue.Formatted("HIGH", new TextFormat { Bold = true, ColorHex = "C00000" }))
    .SetImage("Logo", ImageSpec.FromFile("logo.png", widthPt: 80, heightPt: 40));
foreach (var t in tests)
    data.AddItem("Tests").Set("Name", t.Name).Set("Result", t.Value).Set("Unit", t.Unit);

DocxTemplate.Fill("report-template.docx", "report.docx", data,
    new TemplateOptions { Strict = true });                   // throws DocxTemplateException listing every missing value

DocxTemplate.Fill(templateStream, outputStream, data);         // streams (non-seekable input is fine)
var placeholders = DocxTemplate.GetPlaceholders("report-template.docx");   // names, kinds, nesting, part
var problems = DocxTemplate.CheckTemplate("report-template.docx");        // unpaired / misplaced markers
```

A repeat expands table rows when its markers are in table rows (one row, a group of rows, rows inside content controls, or a one-cell row holding the whole block), paragraphs and tables when the markers stand in their own paragraphs, and run text when both markers are in one paragraph. Lookups follow the template's nesting outwards, so outer values work inside items. Filled values are never read as template syntax, so user text containing `{{…}}` stays as typed. Formatted values are layered over the placeholder's own formatting; images can be set per item, and a picture in the template whose alt text equals an image key gets its picture swapped.

Encrypted templates and encrypted output both work:

```csharp
DocxTemplate.Fill(template, output, values,
    password: "template-pass",
    outputEncryption: new EncryptionOptions { Password = "out-pass" });
```

## Read documents

```csharp
using var r = DocxReader.Open("contract.docx");           // add password: "..." if encrypted
foreach (var p in r.Paragraphs())
    Console.WriteLine($"[{p.StyleId}] {p.Text}");

foreach (string[][] table in r.Tables())
    Console.WriteLine($"table: {table.Length} rows");

string everything = r.ExtractText();

foreach (var skipped in r.SkippedParts)                    // parts the reader could not use
    Console.WriteLine($"{skipped.PartName}: {skipped.Reason}");
```

A header or footer that is missing, cannot be opened or is not well-formed XML reads as blank, as in `Document.Load`; a picture whose part is missing or cannot be opened is left out of `Images()`. Nothing is dropped silently: each such part is listed once in `SkippedParts` (`PartName`, `Reason`: `Missing`, `Unreadable` or `NotWellFormed`, and the `Error`). The list grows as the lazy readers reach the parts. The main document part is never skipped: a problem there is a `DocxFormatException`. `GetActiveContent` and the template methods stay strict: a part they cannot read is an error.

**Which call returns what (2.5.0, D-06 and D-17).** From cheapest to most complete:

| Call | Returns | Body | Headers and footers | Notes and comments | Text boxes | Cost |
|---|---|---|---|---|---|---|
| `ExtractText()` | one string | yes | with `IncludeHeadersAndFooters` (default on) | with `IncludeNotes` / `IncludeComments` (2.5.0; default off) | always, each box paragraph on its own line (2.5.0) | lowest: one pass, no model |
| `Paragraphs()` | text and style id per paragraph | yes | with `IncludeHeadersAndFooters` | never (a plain paragraph can't say it came from a note) | always, as `ExtractText` | low: streaming |
| `Tables()` | each table as `string[][]` | yes | with `IncludeHeadersAndFooters` | never | inside cells, always | low: streaming |
| `FormattedParagraphs()` | runs with their effective formatting, and where each paragraph came from (`Part`, `Note`, `Comment`, `TextBox`) | yes | with `IncludeHeadersAndFooters` | with `IncludeNotes` / `IncludeComments` | with `IncludeTextBoxes` (yielded after their host); otherwise inside the host's runs | medium: streaming, styles resolved |
| `Document.Load` | the whole editable document | yes | yes | yes | yes | highest: everything in memory |

`IncludeTextBoxes` changes only `FormattedParagraphs()`: text-box text is inside the paragraph that holds the box, so `ExtractText()` and `Paragraphs()` always have it. Since 2.5.0 (D-17b) they put each text-box paragraph on its own line, so "Body" with a box holding "Note" reads `Body` and `Note`, not `BodyNote`.

### Formatted text without loading the whole document (2.2.0)

`FormattedParagraphs()` streams each paragraph with its runs and their **effective** formatting: document defaults, the table style (in table cells), the paragraph style chain, the character style chain and the run's own formatting, resolved exactly as `Document.GetEffectiveRunFormat` resolves them. Only one paragraph, or one top-level table, is held at a time, so a viewer can show bold, italic, sizes and colours without the memory of `Document.Load`.

```csharp
using var r = DocxReader.Open(attachment, password: null, DocxReaderOptions.ForUntrustedInput(), token);
foreach (var item in r.FormattedParagraphs())
{
    for (int i = 0; i < item.Paragraph.Runs.Count; i++)
    {
        var run = item.Paragraph.Runs[i];
        if (run.IsDeleted) continue;                         // tracked deletion
        TextFormat f = item.RunFormats[i];                   // effective: f.Bold, f.Italic, f.SizePt, f.ColorHex…
        string? font = f.AsciiThemeFont is ThemeFont t ? r.GetThemeFontName(t) : f.AsciiFont;
        Show(run.TextContent, f, font);
    }
    // item.ParagraphFormat (effective alignment, indents, spacing), item.Cell (table, row, grid column), item.Part
}
```

- **Order:** the body in document order, with the paragraphs of table cells (nested tables included) in place, then the headers, then the footers (`IncludeHeadersAndFooters`), then the footnotes and endnotes (`IncludeNotes`), then the comments (`IncludeComments`). With `IncludeTextBoxes`, each text box's paragraphs follow the paragraph that holds it.
- **What each item holds:** `Paragraph` (the same model `Document.Load` builds: text, direct formatting, hyperlinks, fields, bookmarks, symbols, pictures, text boxes, tracked changes), `RunFormats` (one effective `TextFormat` per run, in order), `ParagraphFormat` (effective, list indents included), `ListLabel` ("1.", "a)", "•", as `Document.GetListLabel` gives it; 2.4.0), `Part` and `Cell` (`TableCellRef`, null outside tables). The objects are a read snapshot: changing them changes nothing.
- **Notes, comments and text boxes (2.4.0, D-387), each off by default:**
  - `IncludeNotes`: the footnotes and endnotes parts are read before the body, the body keeps its footnote and endnote reference runs, and every note paragraph is yielded after the footers (footnotes, then endnotes), with `item.Note` set.
  - `IncludeComments`: the same for comments, with `item.Comment` (author, initials, date, done, the reply parent) and the comment reference and range runs in the body.
  - `IncludeTextBoxes`: each text box's paragraphs are yielded right after their host paragraph, with `item.TextBox` and `item.Host` set (and `item.Cell` for a table inside the box).
  - Without these options the stream is the 2.3.0 one: no notes, comments or reference runs, and text boxes stay inside their host's runs. With them, the notes and comments parts are held until the enumeration ends, and their elements count towards its `MaxElements`.
- **List labels** are always given, counted as the stream goes, exactly as `Document.GetListLabels` counts them: one count for the body, one per header or footer part, one for all footnotes and one for all endnotes. Comments and text boxes have none, as in `GetListLabel`.
- **Theme references** stay references, as in `Document`; `GetThemeFontName(ThemeFont)` and `GetThemeColorHex(ThemeColor, tint, shade)` turn them into names and colours from the file's theme and settings.
- **Styles are read once:** the styles, numbering, theme and settings parts are read on the first call and kept for the reader's life. Their elements count towards that call's `MaxElements`; each call is one operation with its own count, as for the other read calls. Cancellation and errors follow the reader's rules.
- **A missing or broken styles, numbering, theme or settings part** is listed in `SkippedParts` and the formatting falls back to the defaults without it. (`Document.Load` is stricter: it rejects malformed styles or numbering.)
- **Measured** on 10–11 MB Word-like files (2 cores, .NET 10): about 130 MB of heap at the peak against 0.55–0.9 GB for `Document.Load`, in a little less time than `Load`.

`Document.Load` keeps the same kind of list in `Document.SkippedParts`, with the same types. It covers every optional part Load left out: a header, footer, picture, theme, styles, numbering, settings, font table or embedded font, footnotes, endnotes, comments or a document-properties part that is missing, cannot be opened or is not well-formed XML. Load itself behaves as it always has (a broken header loads blank, a broken settings part leaves the defaults); the list only says what happened. It describes the load: edits don't change it, and saving doesn't use it.

## Read OpenDocument text (.odt) (2.5.0)

```csharp
var doc = Document.LoadOdt("minutes.odt");                       // also .ott templates and flat .fodt
doc.SaveTo("minutes.docx");                                       // edit it like any loaded document
foreach (var rev in doc.GetRevisions())                           // LibreOffice's tracked changes
    Console.WriteLine($"{rev.Mark.Type} by {rev.Mark.Author}");
```

`Document.LoadOdt` reads an OpenDocument text file into the same editable `Document` as `Document.Load`. It is read-only support: .odt is not written.

- **Styles:** named paragraph and character styles with their inheritance. The default style becomes `Defaults`, "Default Paragraph Style" becomes Normal and "Heading 1"…"9" Word's heading styles; automatic styles become direct formatting. Fonts per script, sizes (percentages resolved), weight, posture, underline kinds, strike, colours, highlight, positions, caps and small caps, hidden text, spacing, scaling, languages; alignment, indents, spacing, line spacing, keeps, breaks, widows, shading, borders and tab stops.
- **Lists:** bullets and numbers with their labels (prefix, suffix, levels shown, `num-list-format`, custom formats such as "001, 002, …"), positions, restarts, `continue-numbering` and `continue-list`, list headers, a paragraph style's list, and the outline numbering of headings.
- **Tables:** column widths, row heights, header rows, column and row spans, cell shading, borders, padding and vertical alignment, nested tables. A table wider than Word's 63 columns keeps the extra cells' text in the row's last cell.
- **Frames:** pictures from the package (or embedded in flat XML), as characters or floating; text boxes; the text of a shape becomes a text box. A linked (external) picture is never fetched.
- **Pages:** size, orientation, margins and columns per master page (a paragraph naming another master page starts a section); headers and footers, including left (even) and first-page ones.
- **Notes, comments, bookmarks, links:** footnotes and endnotes (custom labels kept), comments with their range, bookmarks, links kept exactly as written and never followed. Fields show their current text; page number and page count become PAGE and NUMPAGES fields.
- **Tracked changes become Docs revisions:** insertions and deletions of text, of paragraph breaks and of table rows, and format changes. ODF does not record the formatting before a format change, so its old format is the current one: rejecting it changes nothing.

What it does not read: drawing shapes without text, embedded objects without a replacement picture, SVG pictures without a raster alternative, forms. Missing or unreadable pictures and optional parts are listed in `SkippedParts`. Every `DocxReaderOptions` limit applies, as for .docx.

### Password-protected .odt (2.5.0)

```csharp
var doc = Document.LoadOdt("minutes.odt", "the password");
var doc2 = Document.LoadOdt(stream, "the password", DocxReaderOptions.ForUntrustedInput(), cancellationToken);
```

All three kinds of OpenDocument encryption are read:

| Kind | Who writes it | Cipher and key |
|---|---|---|
| AES-CBC | LibreOffice 3.5 and later, by default (ODF 1.2 and later) | AES-256-CBC (AES-128 and AES-192 are read too); PBKDF2-HMAC-SHA1 over a SHA-256 of the password; checked by a SHA-256 of the first 1 KiB |
| Blowfish CFB | OpenOffice.org, and LibreOffice saving as ODF 1.1 | Blowfish with 64-bit cipher feedback; PBKDF2 over a SHA-1 of the password; checked by a SHA-1 of the first 1 KiB |
| "Wholesome" AES-GCM | LibreOffice 24.2 and later, experimental | the whole package in one entry, AES-256-GCM (authenticated); Argon2id over a SHA-256 of the password |

- **Older files open too.** As LibreOffice does, the password is also tried as StarOffice encoded it (Windows-1252), and with the faulty SHA-1 that LibreOffice used before 6.1 (bug tdf#114939, for 52- to 55-byte passwords). An AES file from LibreOffice 3.6 or earlier, which used SHA-256 without saying so, opens as well.
- **Errors:**
  - no password, or a wrong one: `DocxPasswordRequiredException`, with "This file is encrypted; supply a password to read it." or "Incorrect password.";
  - another encryption (another cipher, key derivation or checksum): `DocxPasswordRequiredException`, "The document's encryption is not supported: …", naming it;
  - a file damaged after the password checked out: `DocxFormatException`.
- **Limits, checked before any work:**
  - PBKDF2's iteration count is bounded by `MaxSpinCount` (LibreOffice writes 100,000).
  - Argon2id's memory by `MaxArgon2MemoryKib` (256 MiB by default; LibreOffice writes 64 MiB).
  - Argon2id's passes by `MaxArgon2Iterations` (10 by default; LibreOffice writes 3).
  - Every decrypted part is inflated within `MaxPartBytes`, `MaxCompressionRatio`, `MaxTotalUncompressedBytes` and the size the file declares for it. A decrypt-then-inflate step would otherwise get round the zip's own ratio check.
- **Speed:** a LibreOffice AES or Blowfish file opens in about 0.1 to 0.3 s; a wholesome one, Argon2id over 64 MiB, in about 0.4 s.
- **Integrity:** AES-CBC and Blowfish files carry no integrity check past the first 1 KiB, in LibreOffice as here, so bytes changed later can read as other text. Wholesome (AES-GCM) files authenticate every byte.
- **Not written:** Docs reads .odt only, and saves as .docx (encrypted with `EncryptionOptions` if you choose).

## Untrusted input (mail attachments, uploads)

**The defaults are safe for files from anywhere** (2.4.1): they refuse decompression and memory bombs and nesting deep enough to crash the process, and still open documents of several hundred pages. Three presets cover the rest:

```csharp
var strict  = DocxReaderOptions.ForUntrustedInput();   // uploads on a shared server, mail attachments: tighter
var big     = DocxReaderOptions.ForTrustedInput();     // a very large document you trust: the 2.4.0 limits
var nothing = DocxReaderOptions.CreateUnrestricted();  // every limit off
var doc = Document.Load(upload, password: null, strict, cancellationToken);   // each preset: a new instance, adjust as needed
```

Every open applies resource limits **before anything is decompressed**, and the same limits guard `Document.Load` and `DocxTemplate.Fill`:

| Limit (`DocxReaderOptions`) | Default | `ForUntrustedInput()` | `ForTrustedInput()` (2.4.1) | Checked |
|---|---|---|---|---|
| `MaxPackageBytes` | 1 GiB (the input file/stream itself) | 50 MiB | 1 GiB | at open |
| `MaxEntries` | 10,000 zip entries | 10,000 | 10,000 | at open |
| `MaxTotalUncompressedBytes` | 1 GiB (sum of declared sizes — a hard ceiling the runtime enforces) | 256 MiB | 1 GiB | at open |
| `MaxCompressionRatio` | **200 : 1** (2.4.1; 1,000 : 1 before) for entries ≥ `CompressionRatioThresholdBytes` (1 MiB) | 200 : 1 | 1,000 : 1 | at open |
| `MaxSpinCount` | 500,000 (encrypted files; checked before key derivation, which the `CancellationToken` interrupts) | 500,000 | 500,000 | at open |
| `MaxXmlDepth` | 256 nested elements | 128 | 256 | while reading |
| `MaxPartBytes` | none | 64 MiB | none | while reading |
| `MaxElements` (2.1.0) | **2,000,000** XML elements (2.4.1; none before) | 1,000,000 | none | while reading, per operation |
| `MaxNestingDepth` (2.4.1) | **64** levels | 32 | 64 | while reading, before each level |
| `MaxAttributesPerElement` (2.5.0) | **1,000** attributes on one element | 256 | 10,000 | while reading, on the raw bytes before the XML reader |
| `MaxArgon2MemoryKib` (2.5.0) | **262,144** KiB (256 MiB) of Argon2id memory, for encrypted .odt | 131,072 | 2,097,152 | at open, before the key is derived |
| `MaxArgon2Iterations` (2.5.0) | **10** Argon2id passes, for encrypted .odt | 4 | 32 | at open, before the key is derived |

`ForTrustedInput()` is exactly the 2.4.0 defaults, plus `MaxNestingDepth` and `MaxAttributesPerElement`. When the defaults refuse a document for its ratio or its element count, the exception's message says so and names `ForTrustedInput()`; use it when you trust where the file came from (memory then grows with the document: about 1 GB for a 28 MB document of 5 million elements). **That includes very large documents your own program wrote:** a report of several million paragraphs saved by Chuvadi.Docs can exceed the default element count when read back, so read your own output with `ForTrustedInput()`. `ForTrustedInput()` keeps bounded limits (a large file is still refused if it's hostile); `CreateUnrestricted()` turns every limit off, for files you produce and read in the same process.

**Why `MaxElements`:** a loaded document's memory follows its number of XML elements, not its size in bytes. Measured on .NET 10:
- **A Word-like document:** about 200 bytes per element. 20,000 paragraphs (about 800 pages, 860,000 elements) load in 225 MB.
- **Empty paragraphs:** up to about 520 bytes per element. An 18 KB file of two million empty paragraphs takes 1.1 GB to load, though it passes every byte limit.

`MaxElements` counts every element one operation reads, across all its parts:
- one `Document.Load`;
- one template call;
- each `DocxReader` read call (each enumeration of `Paragraphs()`/`Tables()`).

It stops the operation as soon as the count passes the limit, before most of the memory is used. With the default (2,000,000), the worst case measured was about 1 GB and two seconds for `Load` (the streaming reader stays near 175 MB); with the untrusted preset, about 600 MB and a few seconds.

**Why `MaxAttributesPerElement`** (2.5.0): the XML reader parses every attribute of an element before any other check can run, so a 7 MB file with 3,000,000 attributes on one paragraph took 1,020 MB and 5.7 s to load, though it passes every other limit. The attributes are counted on the raw bytes of each part (UTF-8, UTF-16 or UTF-32; namespace declarations count; quoted values, comments and CDATA don't), before the XML reader sees the element, so that file is refused in 75 ms at 70 MB. It applies to every part `Load`, `DocxReader`, `DocxTemplate` and `LoadOdt` read, and to the theme when the document is loaded. Real documents stay far below it: the most on one element in 674 real .docx and .odt files was 43.

**Why `MaxNestingDepth`** (2.4.1): `Document.Load` reads nested content by recursion, and recursion that goes too deep ends in a stack overflow, which .NET cannot catch: it ends the whole process. 248 nested hyperlinks did that in 2.4.0 on a 256 KB thread (the stack of an IIS worker thread). The limit counts, together:
- one level for each table (nested tables, and rows or cells inside nested content controls or custom XML);
- one level for each hyperlink, tracked change or simple field inside another;
- four levels for each text box (a text box takes about four times the stack), so the default admits 16 text boxes inside each other.

It is checked before each level is read, so a breach is a catchable `DocxSecurityLimitException`. Every document the default admits loads, saves and converts on a 256 KB stack (64 nested tables need about 160 KB). Real documents nest 1–5 levels. With a raised limit or none, each level beyond 64 checks the stack that is left and throws `InsufficientExecutionStackException` rather than crashing. Templates and the plain readers (`Paragraphs`, `Tables`, `ExtractText`) don't recurse; `MaxXmlDepth` bounds them.

`DocxTemplate.Fill` applies the same defaults; its options overload takes `DocxReaderOptions` and a `CancellationToken`. A breach throws `DocxSecurityLimitException` (a `DocxFormatException`) with `Limit`, `Actual`, `Allowed` and `PartName`. Set any limit to `null` to disable it, or start from `DocxReaderOptions.ForTrustedInput()` or `CreateUnrestricted()` for trusted input.

**Active content is detected, never executed or fetched:**

```csharp
using var r = DocxReader.Open(attachment, password: null, options, cancellationToken);
if (r.HasMacros) Warn("This document contains macros.");   // .docm/.dotm or vbaProject.bin
var a = r.GetActiveContent();
// a.HasActiveXControls, a.HasEmbeddedObjects, a.HasAltChunks, a.HasDdeFields,
// a.HasRemoteTemplate, a.HasExternalResources, a.ExternalReferences (verbatim targets)
```

**Cancellation:** `Open`, `Paragraphs`, `FormattedParagraphs`, `Tables`, `ExtractText`, `Images`, `SaveImages`, `GetActiveContent` and `Document.Load` all have `CancellationToken` overloads. The token is checked on every XML node and every decompression buffer, so cancellation lands within milliseconds as `OperationCanceledException`.

**The token given to `DocxReader.Open` also covers the reader's later reads** (since 2.1.0):
- the read methods without a token observe it;
- the overloads with their own token observe both.

So open with a token that lives as long as the reader, for example a request's token or a timeout for the whole job. A reader whose `Open` token was cancelled can't read any more.


`Document.Load(path)` instead builds an **editable** model — paragraphs with full run and paragraph formatting, styles (with the theme), lists with their full numbering definitions, pictures in place with their full positioning, and structured tables with their properties, merges, nested tables and table styles — which you can modify and save. Fields, footnotes and endnotes, bookmarks, text boxes, comments, tracked changes and document properties survive a load-save round-trip (since 1.6.0). Content the model can't represent yet is not preserved: charts are dropped, shapes other than text boxes and old-style VML pictures keep only their text, and content controls keep their content but lose the control itself. Use `DocxTemplate` when everything else in the file must stay as it is.

## Errors

Every reading entry point — `Document.Load`, `DocxReader.Open` and its readers (`Paragraphs`, `FormattedParagraphs`, `Tables`, `ExtractText`, `Images`, `SaveImages`, `GetActiveContent`, `ContainsVbaProject`, `GetThemeFontName`, `GetThemeColorHex`), and `DocxTemplate.Fill`, `GetPlaceholders` and `CheckTemplate` — reports a file it cannot read as one exception type:

| Exception | When |
|---|---|
| `DocxFormatException` | The input is not a readable docx package: not a zip, truncated, a part that is not well-formed XML, a missing or broken `[Content_Types].xml` or relationships part, a main part that is not a Word document, missing from the package or corrupt, or an encrypted container that is damaged (opened with a password). A broken header or footer is the exception for the readers and `Document.Load`: it reads as blank and both list it in their `SkippedParts` (see **Read documents**). The original error (`XmlException`, `InvalidDataException`, …) is the `InnerException`. A read failure of the caller's own stream is reported the same way, with the `IOException` inside. |
| `DocxSecurityLimitException` (a `DocxFormatException`) | A resource limit was exceeded (see **Untrusted input**). Thrown as itself, never wrapped. |
| `DocxPasswordRequiredException` | The file is encrypted and the password is missing or wrong. Without a password the container is not read, so a damaged encrypted file also asks for one. |
| `DocxTemplateException` | A fill problem: a strict fill with missing values, or a template limit (`MaxGeneratedItems`, …). Lists every problem. |
| `OperationCanceledException` | The `CancellationToken` was cancelled. |
| `OutOfMemoryException`, `InsufficientExecutionStackException` | The process ran out of memory, or (with `MaxNestingDepth` raised or off) the thread out of stack. Thrown as themselves, never wrapped (2.4.1; before, an out-of-memory was reported as `DocxFormatException`). |

Caller mistakes keep their own types: `ArgumentException` / `ArgumentNullException` for bad arguments, `FileNotFoundException` and other file-system errors when opening or writing a file by path (`SaveImages` writing a picture, for example), `ObjectDisposedException` for a disposed reader. `DocxReader` lazy readers (`Paragraphs()`, `Tables()`) throw while being enumerated, not when called.

Docs.Conversion's importers report an input limit as `DocxLimitExceededException` (in `Chuvadi.Docs.Model`), with `LimitName`, `Limit` and `Actual`. Like Chuvadi.Sheets' `XlsxLimitExceededException` it derives from `IOException` and is never wrapped.

**Which limit throws which type (D-07).** There are two limit types, and neither derives from the other:

| Thrown by | Type | Base type | Properties |
|---|---|---|---|
| `DocxReaderOptions` limits, in every reading entry point above and in `Document.LoadOdt` | `DocxSecurityLimitException` | `DocxFormatException` | `Limit`, `Actual`, `Allowed`, `PartName` |
| Docs.Conversion's import limits (`TextImportOptions`, `RtfImportOptions`, `MarkdownImportOptions`, `HtmlImportOptions`: `MaxInputChars`, `MaxInputBytes`, `MaxParagraphs`, `MaxRuns`, …) | `DocxLimitExceededException` | `IOException` | `LimitName`, `Limit`, `Actual` |

So code that reads both .docx files and converted text catches both, or `DocxFormatException` and `IOException`. They stay apart because changing either base type would break every `catch` already written against it; one common base type is planned for Chuvadi.Docs 3.0.

**Values you set are checked where you set them (2.5.0).** A string that goes into the document (a style name, a font, a comment author, a document property, …) with a character XML can't hold, a colour that isn't six hex digits or `auto`, or a highlight that isn't one of Word's names throws `ArgumentException` at the setter, naming the property. Values read from a file are never checked this way: they're kept exactly as the file had them.

## Images

Insert images inline (in the text flow) or floating (absolutely positioned, with text wrap):

```csharp
var doc = new Document();

// Inline — auto-sized from the file's pixel dimensions and DPI:
doc.AddImage(ImageSpec.FromFile("chart.png"));

// Inline with an explicit display size, inside a paragraph:
var p = new Paragraph();
p.Text("Logo: ").Image(ImageSpec.Inline(File.ReadAllBytes("logo.png"), "image/png", 80, 40));
doc.AddParagraph(p);

// Inside a table cell:
table.Rows[0].Cell(1).SetImage(ImageSpec.FromFile("seal.jpg", widthPt: 48, heightPt: 48));

// Floating watermark, centred on the page, behind the text:
doc.AddImage(ImageSpec.Float(
    File.ReadAllBytes("wm.png"), "image/png", widthPt: 300, heightPt: 150,
    new FloatingPosition
    {
        HorizontalAnchor = HorizontalAnchor.Page, HAlign = HorizontalAlignment.Center,
        VerticalAnchor   = VerticalAnchor.Page,   VAlign = VerticalAlignment.Center,
        Wrap = TextWrap.None, BehindText = true,
    }));
```

`ImageSpec` auto-sizes from PNG, JPEG, BMP, GIF, and TIFF (reading dimensions and DPI in pure BCL); use `Inline`/`Float` with explicit points for any format, including EMF/WMF. `ScaleToWidth`/`ScaleToHeight` rescale while preserving aspect ratio.

**Reading images back:**

```csharp
using var r = DocxReader.Open("report.docx");
foreach (var img in r.Images())
    Console.WriteLine($"{img.FileName} {img.ContentType} {img.WidthPt}x{img.HeightPt}pt " +
                      $"{img.Placement} table={img.TableIndex} r{img.TableRow} c{img.TableColumn}");

r.SaveImages("./extracted");   // writes image1.png, image2.jpeg, ...
```

Every `ImageInfo` carries the raw bytes, content type, display size, placement, floating position, host (body/header/footer), and table location — everything a downstream PDF renderer needs.

**Images in templates** — two ways, set up entirely in Word:

```csharp
DocxTemplate.Fill("template.docx", "out.docx",
    textValues:  new Dictionary<string,string> { ["Customer"] = "Acme Pvt Ltd" },
    imageValues: new Dictionary<string,ImageSpec>
    {
        // (a) text-to-image: a {{Logo}} placeholder becomes this image, in place.
        ["Logo"]  = ImageSpec.FromFile("acme-logo.png", widthPt: 90, heightPt: 30),
        // (b) replace-by-alt-text: an existing template image whose Alt Text is "Seal"
        //     has its bytes swapped, keeping the template's position and size.
        ["Seal"]  = ImageSpec.FromFile("seal-2026.png"),
    });
```

## Password protection

```csharp
// Encrypt: file cannot be opened without the password.
doc.SaveTo("secret.docx", new EncryptionOptions { Password = "S3cret!" });
doc.SaveTo(outputStream, new EncryptionOptions { Password = "S3cret!" });   // to a stream (left open)

// Decrypt: works with Word-encrypted files too.
var loaded = Document.Load("secret.docx", "S3cret!");
// Wrong/missing password -> DocxPasswordRequiredException.
```

Compatible both directions with Microsoft Word and with the `msoffcrypto-tool` reference implementation. Integrity (the file's HMAC) is verified on every decrypt.

**Which encrypted files open (2.5.0).** Agile encryption, as Office 2010 and later write it, with the algorithms the file declares: AES-128, AES-192 or AES-256; SHA-1, SHA-256, SHA-384, SHA-512 or MD5; CBC (or CFB) chaining. Office 2010 writes AES-128 with SHA-1; Office 2013 and later AES-256 with SHA-512. Docs always writes AES-256 with SHA-512. A file encrypted another way (Standard encryption as Office 2007 writes it, extensible encryption, another cipher, or a key encrypted only for a certificate) throws `DocxPasswordRequiredException` with "The document's encryption is not supported: …" and the reason; before 2.5.0 most of these said "Incorrect password".

By default, the plaintext package of an encrypted save never reaches the disk and is never held fully in memory. It is spooled to a temporary file that is itself encrypted (AES-256, a one-time key held only in memory), created readable and writable by the current user only, opened exclusively, and deleted when the save ends. On Windows the file is also deleted if the process dies; elsewhere a file left by a crash holds only ciphertext whose key is gone. Saving to a path replaces the target only when the save succeeded (see **Write a report**).

The temporary file goes to the system temp folder (`Path.GetTempPath()`), or to a folder you choose:

```csharp
doc.SaveTo(outputStream, new EncryptionOptions { Password = "S3cret!", TempDirectory = "/var/app/tmp" });
```

If that folder is missing or can't be written to, the save throws (the system's `DirectoryNotFoundException` or `IOException`, naming the temporary file) before anything is written. `DocxTemplate.Fill` with `OutputEncryption` encrypts in memory and writes no temporary file.

On a read-only file system, or when no temporary file is wanted at all, build the package in memory instead:

```csharp
doc.SaveTo(outputStream, new EncryptionOptions { Password = "S3cret!", TempStorage = TempStorage.Memory });
```

With `TempStorage.Memory` no file is created anywhere and `TempDirectory` is ignored. The in-memory copy is not encrypted (it holds the text the document already holds in memory, and is gone when the save returns). It costs about two and a half times the package size in memory at the peak (an 11.8 MB package: about 90 MB more than the file spool, at the same speed), and a package over about 2 GB fails with an `IOException`. The encrypted file is the same either way. Chuvadi.Sheets has the same `TempStorage` setting.

On Windows, real-time antivirus (Microsoft Defender) scans an encrypted Office file when it is opened, by trying the default Office password, which runs the full key derivation at the file's declared spin count. That happens inside the operating system's file-open call, before the library reads a byte, so neither `MaxSpinCount` nor the `CancellationToken` can shorten it: a 3,000,000-spin file took about 13 s to open the first time on a test machine, then milliseconds once the scan result was cached. Both limits apply in full to the library's own work, and to streams that are already open or held in memory.

There is also cooperative "restrict editing" protection — `doc.Protect("pass", DocumentProtectionMode.ReadOnly)` — which, like Excel's sheet protection, signals intent but does not encrypt; anyone can still read the content.

**Restrict editing (2.5.0, D-441).**
- **Kept:** a loaded document keeps Word's `w:documentProtection` exactly as the file has it, so a protected document stays protected after passing through Docs. Before 2.5.0 it was lost on save.
- **Hashed as Word does:** `Protect()` hashes the password through Word's legacy password key (ECMA-376 Part 1, §17.15.1.29), as Word needs to accept it. Before 2.5.0 it hashed the plain password, and Word refused the right password.

```csharp
doc.Protect("restrict-password", DocumentProtectionMode.Comments);
var dp = doc.DocumentProtection;                      // Mode, Enforced, HasPassword, AlgorithmName, SpinCount
bool ok = doc.CheckDocumentProtection("restrict-password"); // also accepts what Docs 2.4 and earlier wrote
doc.RemoveDocumentProtection();
```

**Password to modify and read-only recommended (2.5.0, D-437).** Word's Save As → Tools → General Options has a second password, the "password to modify". Word opens the document read-only unless it is given, and can also recommend opening read-only. Docs keeps it on a loaded document exactly as the file has it, every attribute in order, so a document that passes through Docs still asks for it. Before 2.5.0 it was lost on save.

```csharp
doc.SetWriteProtection("modify-password", readOnlyRecommended: true); // Word's form: SHA-512, 100,000 rounds, random salt
doc.SetWriteProtection(null, readOnlyRecommended: true);               // read-only recommended alone
bool ok = doc.CheckWriteProtection("modify-password");                   // checks against Word's hash too
doc.RemoveWriteProtection();
var wp = doc.WriteProtection;                                            // HasPassword, ReadOnlyRecommended, AlgorithmName, SpinCount
```

The names are the same in Chuvadi.Sheets (D-440); Sheets adds Excel's `userName`. It works with a password to open as well (`EncryptionOptions`): a file can carry all three passwords (to open, to modify, restrict editing), and all survive. Checking bounds the file's iteration count by `DocxReaderOptions.DefaultMaxSpinCount` (500,000) unless you pass another bound. Like "restrict editing", it is cooperative; only encryption keeps the content private.

## Platforms and threads

- **Platforms:** pure managed code for plain `net10.0`, with no native code and no Windows-only API. It runs the same on Windows, macOS, Linux and Android, and in server processes. The package is marked trim- and NativeAOT-compatible, and the analyzers run on every build.
- **Streams everywhere:** every method that takes a path has a stream or byte-array version. Use those for Android content URIs, uploads and cloud storage.
- **The disk:** only two things write temporary files, and nothing is read from fixed locations:
  - an encrypted `SaveTo` spools to the temp folder or `EncryptionOptions.TempDirectory`, or to memory with `TempStorage.Memory` (see **Password protection**);
  - a save to a path writes beside the target, then replaces it.
- **Threads:** the library has no mutable static state, so any number of threads can work at once, each on its own documents. A single `Document` or `DocxReader` is not safe for concurrent use: give each request or thread its own.
- **Untrusted files:** use `DocxReaderOptions.ForUntrustedInput()` and pass a `CancellationToken` (see **Untrusted input**).
- **Fonts:** none are shipped or loaded. Only font names are written into documents; showing them is the job of the program that renders the document.

## Scope

Included:
- paragraphs and rich run formatting, styles, lists, tables, hyperlinks
- multiple sections with headers and footers, page setup
- **images** (inline and floating, read and write, in templates)
- fields, footnotes and endnotes, bookmarks, text boxes, embedded fonts
- comments and tracked changes, with accept and reject
- templates, encryption, and restrict-editing protection
- reading OpenDocument text (.odt, .ott, .fodt), tracked changes included (2.5.0)

Conversions to and from plain text, Markdown and HTML, plus a safe HTML preview, are in the companion package [Chuvadi.Docs.Conversion](../Chuvadi.Docs.Conversion/README.md). It depends on Chuvadi.Markup; Chuvadi.Docs itself stays dependency-free.

Deliberately not included yet:
- legacy `.doc` (the pre-2007 binary format)
- writing or running macros (`.docm` files are opened and flagged, never executed)
- table-level tracked changes (cell insertions and deletions, table and row property changes)

Page-to-image rendering is intentionally out of scope for a pure-BCL library. It is planned via a future Word→PDF pipeline; the reader already exposes the image bytes and geometry that pipeline needs.

## License

Proprietary. Copyright (c) 2026 Sthraas Intelligence Pvt Ltd. All rights reserved. See the LICENSE file in the package.
