using System.Collections.Generic;
using System.IO;
using System.Linq;
using Chuvadi.Docs.ManualTests;
using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Tests;

/// <summary>
/// CI-facing test suite. The "Suite_" facts wrap the manual verification groups (one fact
/// per group so failures localize); the rest are focused unit tests for behaviors that are
/// easiest to pin down in isolation.
/// </summary>
public class VerificationSuiteTests
{
    private static string FreshOutDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chuvadi-docs-tests", Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact] public void Suite_MinimalDocx() => MinimalDocxTest.Run(FreshOutDir());
    [Fact] public void Suite_Formatting() => FormattingTest.Run(FreshOutDir());
    [Fact] public void Suite_Tables() => TablesTest.Run(FreshOutDir());
    [Fact] public void Suite_HeaderFooterPage() => HeaderFooterPageTest.Run(FreshOutDir());
    [Fact] public void Suite_ReaderRoundTrip() => ReaderRoundTripTest.Run(FreshOutDir());
    [Fact] public void Suite_Images() => ImageTests.Run(FreshOutDir());
    [Fact] public void Suite_Template() => TemplateTest.Run(FreshOutDir());
    [Fact] public void Suite_ProtectionEncryption() => ProtectionEncryptionTest.Run(FreshOutDir());
    [Fact] public void Suite_Hardening() => HardeningTests.Run(FreshOutDir());
    [Fact] public void Suite_TextModel() => TextModelTests.Run(FreshOutDir());
    [Fact] public void Suite_ParagraphModel() => ParagraphModelTests.Run(FreshOutDir());
    [Fact] public void Suite_Styles() => StylesTests.Run(FreshOutDir());
    [Fact] public void Suite_TablesModel() => TablesModelTests.Run(FreshOutDir());
    [Fact] public void Suite_Lists() => ListsTests.Run(FreshOutDir());
    [Fact] public void Suite_Sections() => SectionsTests.Run(FreshOutDir());
    [Fact] public void Suite_ImagesModel() => ImagesModelTests.Run(FreshOutDir());
    [Fact] public void Suite_Templates() => TemplatesTests.Run(FreshOutDir());
    [Fact] public void Suite_TemplateFixes() => TemplateFixesTests.Run(FreshOutDir());
    [Fact] public void Suite_LoaderHandoff() => LoaderHandoffTests.Run(FreshOutDir());
    [Fact] public void Suite_FieldsNotes() => FieldsNotesTests.Run(FreshOutDir());
    [Fact] public void Suite_CommentsRevisions() => CommentsRevisionsTests.Run(FreshOutDir());
    [Fact] public void Suite_ErrorContract() => ErrorContractTests.Run(FreshOutDir());
    [Fact] public void Suite_EncryptedSave() => EncryptedSaveTests.Run(FreshOutDir());
    [Fact] public void Suite_EncryptedLarge() => EncryptedLargeTests.RunCi(FreshOutDir());   // 50 MB: manual tests only (D-204)
    [Fact] public void Suite_SkippedParts() => SkippedPartsTests.Run(FreshOutDir());
    [Fact] public void Suite_PathSave() => PathSaveTests.Run(FreshOutDir());
    [Fact] public void Suite_UntrustedInput() => UntrustedInputTests.Run(FreshOutDir());
    [Fact] public void Suite_Settings() => SettingsTests.Run(FreshOutDir());
    [Fact] public void Suite_Theme() => ThemeTests.Run(FreshOutDir());
    [Fact] public void Suite_DamagedEncrypted() => DamagedEncryptedTests.Run(FreshOutDir());
    [Fact] public void Suite_LoadSkippedParts() => LoadSkippedPartsTests.Run(FreshOutDir());
    [Fact] public void Suite_SubtreeReader() => SubtreeReaderTests.Run(FreshOutDir());
    [Fact] public void Suite_ComplexScriptFlag() => ComplexScriptFlagTests.Run(FreshOutDir());
    [Fact] public void Suite_DefaultSpacing() => DefaultSpacingTests.Run(FreshOutDir());
    [Fact] public void Suite_HeaderFooterStyles() => HeaderFooterStyleTests.Run(FreshOutDir());
    [Fact] public void Suite_FormattedParagraphs() => FormattedParagraphsTests.Run(FreshOutDir());
    [Fact] public void Suite_FormattedParagraphsMore() => FormattedParagraphsMoreTests.Run(FreshOutDir());
    [Fact] public void Suite_SecurityDefaults() => SecurityDefaultsTests.Run(FreshOutDir());
    [Fact] public void Suite_SmallItems250() => SmallItems250Tests.Run(FreshOutDir());
    [Fact] public void Suite_AttributeLimit() => AttributeLimitTests.Run(FreshOutDir());
    [Fact] public void Suite_SmallItems250b() => SmallItems250bTests.Run(FreshOutDir());
    [Fact] public void Suite_OdtImport() => OdtImportTests.Run(FreshOutDir());
    [Fact] public void Suite_OdtEncryption() => OdtEncryptionTests.Run(FreshOutDir());
    [Fact] public void Suite_WriteProtection() => WriteProtectionTests.Run(FreshOutDir());
    [Fact] public void Suite_DocumentProtection() => DocumentProtectionTests.Run(FreshOutDir());

    // ---- Focused tests ---------------------------------------------------------------

    [Fact]
    public void EncryptedRoundTrip_StreamsAndPaths()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "enc.docx");
        var doc = new Document();
        doc.AddParagraph("stream secret");
        doc.SaveTo(path, new EncryptionOptions { Password = "p@ss", SpinCount = 50_000 });

        // Stream-based load.
        using var fs = File.OpenRead(path);
        var loaded = Document.Load(fs, "p@ss");
        Assert.Contains("stream secret", loaded.GetText());
    }

    [Fact]
    public void TamperedEncryptedFile_FailsIntegrity()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "tamper.docx");
        var doc = new Document();
        doc.AddParagraph("integrity matters");
        doc.SaveTo(path, new EncryptionOptions { Password = "p" });

        // Corrupt a wide central region: for any CFB layout this hits the EncryptedPackage
        // ciphertext or container structures (a single byte near EOF can land in harmless
        // sector padding). HMAC verification or container parsing must reject the file.
        var bytes = File.ReadAllBytes(path);
        for (int i = (int)(bytes.Length * 0.4); i < (int)(bytes.Length * 0.6); i++)
            bytes[i] ^= 0xFF;
        var tampered = Path.Combine(dir, "tampered.docx");
        File.WriteAllBytes(tampered, bytes);

        Assert.ThrowsAny<System.Exception>(() => Document.Load(tampered, "p"));
    }

    [Fact]
    public void EmptyDocument_SavesAndLoads()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "empty.docx");
        new Document().SaveTo(path);
        var loaded = Document.Load(path);
        Assert.NotNull(loaded);
        using var r = DocxReader.Open(path);
        Assert.Equal(string.Empty, r.ExtractText().Trim());
    }

    [Fact]
    public void XmlSpecialCharacters_SurviveRoundTrip()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "special.docx");
        const string tricky = "a < b && \"c\" > 'd' — ₹ café 中文 \t tab";
        var doc = new Document();
        doc.AddParagraph(tricky);
        doc.SaveTo(path);

        using var r = DocxReader.Open(path);
        var read = r.Paragraphs().First().Text;
        Assert.Equal(tricky, read);
    }

    [Fact]
    public void LeadingTrailingWhitespace_Preserved()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "ws.docx");
        var doc = new Document();
        doc.AddParagraph()
            .Text("  leading", TextFormat.BoldText)
            .Text("trailing  ");
        doc.SaveTo(path);

        using var r = DocxReader.Open(path);
        Assert.Equal("  leadingtrailing  ", r.Paragraphs().First().Text);
    }

    [Fact]
    public void MaxPartBytes_RejectsOversizedPart()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "big.docx");
        var doc = new Document();
        for (int i = 0; i < 200; i++)
            doc.AddParagraph(new string('x', 1000));
        doc.SaveTo(path);

        var options = new DocxReaderOptions { MaxPartBytes = 10_000 };
        // Since 2.0 (D-206) Open reads the whole main part once, so the limit is reported at Open.
        Assert.Throws<DocxSecurityLimitException>(() =>
        {
            using var r = DocxReader.Open(path, options: options);
            r.ExtractText();
        });
    }

    [Fact]
    public void NotADocx_ThrowsDocxFormatException()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "fake.docx");
        File.WriteAllText(path, "this is not a zip at all, just text long enough to sniff");
        Assert.Throws<DocxFormatException>(() => DocxReader.Open(path));
    }

    /// <summary>Compile guard (D-38): a bare null binds without ambiguity on every overload set that grew in a minor version.</summary>
    [Fact]
    public void NullArguments_BindWithoutAmbiguity()
    {
        Assert.ThrowsAny<System.ArgumentException>(() => DocxTemplate.GetPlaceholders(null!));
        Assert.ThrowsAny<System.ArgumentException>(() => DocxTemplate.CheckTemplate(null!));
        Assert.ThrowsAny<System.ArgumentException>(() => DocxTemplate.Fill("in.docx", "out.docx", null!, null));
        var data = new TemplateData().Set("Key", null);
        Assert.Null(data["Key"]);
        Assert.Throws<System.ArgumentNullException>(() => data.SetItems("Items", null!));
    }

    [Fact]
    public void Template_MissingValueDictionary_Throws()
    {
        Assert.ThrowsAny<System.ArgumentException>(() =>
            DocxTemplate.Fill("in.docx", "out.docx", null!));
    }

    [Fact]
    public void ImageSpec_AutoSize_FromPngBytes()
    {
        // 80x40 @96dpi PNG -> 60x30 pt.
        var png = ImageTests.SamplePng80x40();
        var spec = Chuvadi.Docs.Model.ImageSpec.FromBytes(png);
        Assert.Equal("image/png", spec.ContentType);
        Assert.True(System.Math.Abs(spec.WidthPt - 60) < 0.5);
        Assert.True(System.Math.Abs(spec.HeightPt - 30) < 0.5);
    }

    [Fact]
    public void Image_InlineRoundTrip_PreservesBytesAndSize()
    {
        var dir = FreshOutDir();
        var path = System.IO.Path.Combine(dir, "rt.docx");
        var png = ImageTests.SamplePng80x40();
        var doc = new Chuvadi.Docs.Model.Document();
        doc.AddImage(Chuvadi.Docs.Model.ImageSpec.Inline(png, "image/png", 60, 30));
        doc.SaveTo(path);

        using var reader = Chuvadi.Docs.Model.DocxReader.Open(path);
        var imgs = reader.Images();
        Assert.Single(imgs);
        Assert.Equal(png.Length, imgs[0].Bytes.Length);
        Assert.True(System.Math.Abs(imgs[0].WidthPt - 60) < 0.5);
        Assert.Equal(Chuvadi.Docs.Model.ImagePlacement.Inline, imgs[0].Placement);
    }

    [Fact]
    public void Image_Floating_EmitsAnchor()
    {
        var dir = FreshOutDir();
        var path = System.IO.Path.Combine(dir, "float.docx");
        var png = ImageTests.SamplePng80x40();
        var pos = new Chuvadi.Docs.Model.FloatingPosition
        {
            HorizontalAnchor = Chuvadi.Docs.Model.HorizontalAnchor.Page,
            VerticalAnchor = Chuvadi.Docs.Model.VerticalAnchor.Page,
            HAlign = Chuvadi.Docs.Model.HorizontalAlignment.Center,
            VAlign = Chuvadi.Docs.Model.VerticalAlignment.Center,
            Wrap = Chuvadi.Docs.Model.TextWrap.None,
            BehindText = true,
        };
        var doc = new Chuvadi.Docs.Model.Document();
        doc.AddImage(Chuvadi.Docs.Model.ImageSpec.Float(png, "image/png", 200, 100, pos));
        doc.SaveTo(path);

        using var reader = Chuvadi.Docs.Model.DocxReader.Open(path);
        var img = Assert.Single(reader.Images());
        Assert.Equal(Chuvadi.Docs.Model.ImagePlacement.Floating, img.Placement);
        Assert.NotNull(img.Position);
        Assert.True(img.Position!.BehindText);
    }

    [Fact]
    public void ColumnSpan_ClampsToTableWidth()
    {
        var dir = FreshOutDir();
        var path = Path.Combine(dir, "span.docx");
        var doc = new Document();
        var t = doc.AddTable(2);
        var row = t.AddRow("a", "b");
        row.Cell(0).ColumnSpan = 99; // absurd span must clamp, not corrupt
        doc.SaveTo(path);

        using var r = DocxReader.Open(path);
        var grid = r.Tables().First();
        Assert.Single(grid[0]); // one spanned cell
    }

    [Fact]
    public void HeadingLevel_OutOfRange_Throws()
    {
        // Range widened from 1–3 to 1–9 in 1.2 (Word's built-in Heading 1 … Heading 9).
        var doc = new Document();
        Assert.Throws<System.ArgumentOutOfRangeException>(() => doc.AddHeading("x", 0));
        Assert.Throws<System.ArgumentOutOfRangeException>(() => doc.AddHeading("x", 10));
        for (int level = 4; level <= 9; level++)
            Assert.Equal("Heading" + level, doc.AddHeading("x", level).Style.ToString());
    }

    [Fact]
    public void Protection_RequiresPassword()
    {
        var doc = new Document();
        Assert.Throws<System.ArgumentException>(() => doc.Protect(""));
    }

    [Fact]
    public void GetText_CoversParagraphsAndTables()
    {
        var doc = new Document();
        doc.AddParagraph("para");
        var t = doc.AddTable(1);
        t.AddRow("cell");
        var text = doc.GetText();
        Assert.Contains("para", text);
        Assert.Contains("cell", text);
    }

    [Fact]
    public void Template_ValuesInHeader_AndUnsuppliedKeptVerbatim()
    {
        var dir = FreshOutDir();
        var tpl = Path.Combine(dir, "tpl.docx");
        var outPath = Path.Combine(dir, "out.docx");

        var doc = new Document();
        doc.Header.SetText("Ref: {{Ref}}");
        doc.AddParagraph("Body {{Known}} and {{Unknown}}.");
        doc.SaveTo(tpl);

        DocxTemplate.Fill(tpl, outPath, new Dictionary<string, string>
        {
            ["Ref"] = "R-7",
            ["Known"] = "K",
        });

        using var r = DocxReader.Open(outPath);
        var body = r.ExtractText();
        Assert.Contains("Body K and {{Unknown}}.", body);

        var loaded = Document.Load(outPath);
        // Header text isn't traversed by ExtractText (v1 contract) — verify via raw part.
        using var zip = System.IO.Compression.ZipFile.OpenRead(outPath);
        using var s = zip.GetEntry("word/header1.xml")!.Open();
        using var sr = new StreamReader(s);
        Assert.Contains("Ref: R-7", sr.ReadToEnd());
    }
}
