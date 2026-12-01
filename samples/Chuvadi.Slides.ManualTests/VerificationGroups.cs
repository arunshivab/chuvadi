using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using Chuvadi.Slides.Legacy;

namespace Chuvadi.Slides.ManualTests
{
    /// <summary>The verification groups: each builds a small file in memory (fictional content), loads it through the
    /// public API only, and checks what comes back.</summary>
    internal static class VerificationGroups
    {
        public static IEnumerable<Action> All() => new Action[]
        {
            PptxTextAndPlaceholders,
            PptxTextKeptExactly,
            PptxPictureOnDemand,
            OdpTextAndShapes,
            PptTextAndShapes,
            LegacyOpensAllThreeFormats,
            SniffTellsFormatsApart,
            DefaultsRefuseADecompressionBomb,
            TrustedPresetRaisesLimits,
            CancellationIsObserved,
            WrongFilesAreNamed,
        };

        private static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
        }

        private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        private const string Ns = "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";

        private static byte[] Zip(params (string Name, string Text)[] entries) => ZipBytes(entries, Array.Empty<(string, byte[])>());

        private static byte[] ZipBytes((string Name, string Text)[] entries, (string Name, byte[] Data)[] binary)
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (name, text) in entries)
                {
                    using Stream s = zip.CreateEntry(name, name == "mimetype" ? CompressionLevel.NoCompression : CompressionLevel.Optimal).Open();
                    byte[] b = new UTF8Encoding(false).GetBytes(text);
                    s.Write(b, 0, b.Length);
                }
                foreach (var (name, data) in binary)
                {
                    using Stream s = zip.CreateEntry(name).Open();
                    s.Write(data, 0, data.Length);
                }
            }
            return ms.ToArray();
        }

        private static string Rels(string body) => "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + body + "</Relationships>";

        private static byte[] Pptx(string slideShapes, string slideRels = "", (string, byte[])[]? media = null)
        {
            string master = $"<p:sldMaster {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
                + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"300\" cy=\"400\"/></a:xfrm></p:spPr></p:sp>"
                + "</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
                + "<p:txStyles><p:titleStyle><a:lvl1pPr><a:defRPr sz=\"4000\"/></a:lvl1pPr></p:titleStyle></p:txStyles></p:sldMaster>";
            string layout = $"<p:sldLayout {Ns}><p:cSld name=\"Title only\"><p:spTree/></p:cSld></p:sldLayout>";
            string slide = $"<p:sld {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{slideShapes}</p:spTree></p:cSld></p:sld>";
            const string Rt = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
            return ZipBytes(new[]
            {
                ("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>"),
                ("_rels/.rels", Rels($"<Relationship Id=\"r1\" Type=\"{Rt}officeDocument\" Target=\"ppt/presentation.xml\"/>")),
                ("ppt/presentation.xml", $"<p:presentation {Ns}><p:sldIdLst><p:sldId id=\"256\" r:id=\"rS\"/></p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"5143500\"/></p:presentation>"),
                ("ppt/_rels/presentation.xml.rels", Rels($"<Relationship Id=\"rS\" Type=\"{Rt}slide\" Target=\"slides/slide1.xml\"/>")),
                ("ppt/slides/slide1.xml", slide),
                ("ppt/slides/_rels/slide1.xml.rels", Rels($"<Relationship Id=\"rL\" Type=\"{Rt}slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/>" + slideRels)),
                ("ppt/slideLayouts/slideLayout1.xml", layout),
                ("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Rels($"<Relationship Id=\"rM\" Type=\"{Rt}slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/>")),
                ("ppt/slideMasters/slideMaster1.xml", master),
            }, media ?? Array.Empty<(string, byte[])>());
        }

        private static string Box(string text) => "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Box\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + "<p:txBody><a:bodyPr/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></p:txBody></p:sp>";

        private static Presentation Open(byte[] b, SlidesReadOptions? o = null) => Presentation.Load(new MemoryStream(b), o);

        private static void PptxTextAndPlaceholders()
        {
            string title = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr><p:spPr/>"
                + "<p:txBody><a:bodyPr/><a:p><a:r><a:t>Quarterly review</a:t></a:r></a:p></p:txBody></p:sp>";
            using Presentation p = Open(Pptx(title + Box("Point one")));
            Check(p.Slides.Count == 1 && p.Slides[0].Shapes.Count == 2, "two shapes on one slide");
            var t = (AutoShape)p.Slides[0].Shapes[0];
            Check(t.Bounds == new EmuRect(100, 200, 300, 400), "the title inherits the master's position");
            Check(t.Text!.Paragraphs[0].Runs[0].Font.Size == 40, "the title inherits the master's 40 pt");
            Check(p.Slides[0].LayoutName == "Title only", "the layout name");
            Check(p.ExtractText() == "Slide 1\nQuarterly review\nPoint one\n", "the extracted text: " + p.ExtractText());
        }

        private static void PptxTextKeptExactly()
        {
            string text = "  two  spaces and தமிழ் ";
            using Presentation p = Open(Pptx(Box(System.Security.SecurityElement.Escape(text)!)));
            Check(((AutoShape)p.Slides[0].Shapes[0]).Text!.Text == text, "text exactly as stored");
        }

        private static void PptxPictureOnDemand()
        {
            byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");
            string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rI\"/><a:stretch/></p:blipFill>"
                + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm></p:spPr></p:pic>";
            Presentation p = Open(Pptx(pic, "<Relationship Id=\"rI\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/a.png\"/>",
                new[] { ("ppt/media/a.png", png) }));
            SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
            Check(img.Type == ImageType.Png && img.ReadAllBytes().AsSpan().SequenceEqual(png), "the picture's bytes, exactly");
            p.Dispose();
            try
            {
                img.ReadAllBytes();
                Check(false, "a picture cannot be read after dispose");
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private static void OdpTextAndShapes()
        {
            const string O = "xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\" "
                + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
                + "xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\" xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" "
                + "xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\"";
            byte[] odp = Zip(
                ("mimetype", "application/vnd.oasis.opendocument.presentation"),
                ("content.xml", $"<office:document-content {O}><office:body><office:presentation><draw:page draw:name=\"One\">"
                    + "<draw:frame svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"5cm\" svg:height=\"2cm\"><draw:text-box><text:p>Hello <text:s text:c=\"2\"/>there</text:p></draw:text-box></draw:frame>"
                    + "<draw:ellipse svg:width=\"2cm\" svg:height=\"2cm\"/></draw:page></office:presentation></office:body></office:document-content>"),
                ("styles.xml", $"<office:document-styles {O}/>"));
            using Presentation p = Open(odp);
            Check(p.Format == SlidesFormat.Odp && p.Slides[0].Name == "One", "an OpenDocument page");
            Check(((AutoShape)p.Slides[0].Shapes[0]).Text!.Text == "Hello   there", "ODF spaces");
            Check(((AutoShape)p.Slides[0].Shapes[1]).Geometry.Paths[0].Commands.Count > 4, "the ellipse's outline");
        }

        private static byte[] Ppt()
        {
            // A minimal PowerPoint 97-2003 file, record by record ([MS-PPT]), in a compound file.
            static byte[] Rec(int type, int inst, byte[] body, int ver = 0)
            {
                var b = new byte[8 + body.Length];
                BitConverter.GetBytes((ushort)((ver & 0xF) | (inst << 4))).CopyTo(b, 0);
                BitConverter.GetBytes((ushort)type).CopyTo(b, 2);
                BitConverter.GetBytes((uint)body.Length).CopyTo(b, 4);
                body.CopyTo(b, 8);
                return b;
            }
            static byte[] Cat(params byte[][] p) { var ms = new MemoryStream(); foreach (var x in p) ms.Write(x, 0, x.Length); return ms.ToArray(); }
            static byte[] U(params uint[] v) { var ms = new MemoryStream(); foreach (uint x in v) ms.Write(BitConverter.GetBytes(x), 0, 4); return ms.ToArray(); }
            static byte[] C(int type, params byte[][] k) => Rec(type, 0, Cat(k), 0xF);
            byte[] text = Encoding.Unicode.GetBytes("Hello from 2003");
            byte[] shape = C(0xF004, Rec(0xF00A, 202, U(1025, 0xA00), 2), Rec(0xF010, 0, new byte[] { 0, 0, 0, 0, 64, 2, 32, 1 }),
                C(0xF00D, Rec(0x0F9F, 0, U(4)), Rec(0x0FA0, 0, text)));
            byte[] spgr = C(0xF003, C(0xF004, Rec(0xF00A, 0, U(1024, 5), 2)), shape);
            var doc = new MemoryStream();
            byte[] slide = C(0x03EE, Rec(0x03EF, 0, new byte[24], 2), C(0x040C, C(0xF002, spgr)));
            doc.Write(slide, 0, slide.Length);
            uint docAt = (uint)doc.Length;
            byte[] document = C(0x03E8, Rec(0x03E9, 0, new byte[40], 1), C(0x0FF0, Rec(0x03F3, 0, U(2, 0, 0, 256, 0))));
            doc.Write(document, 0, document.Length);
            uint pdAt = (uint)doc.Length;
            byte[] pd = Rec(0x1772, 0, U(1u | (2u << 20), docAt, 0));
            doc.Write(pd, 0, pd.Length);
            uint ueAt = (uint)doc.Length;
            byte[] ue = Rec(0x0FF5, 0, U(256, 0x03000000, 0, pdAt, 1, 3, 1));
            doc.Write(ue, 0, ue.Length);
            byte[] cu = Rec(0x0FF6, 0, Cat(U(20, 0xE391C05F, ueAt), new byte[] { 0, 0, 0xF4, 0x03, 3, 0, 0, 0 }, U(8)));
            var root = new List<Chuvadi.Internal.Crypto.CfbContainer.Node>
            {
                new() { Name = "Current User", Type = Chuvadi.Internal.Crypto.CfbContainer.TypeStream, Data = cu },
                new() { Name = "PowerPoint Document", Type = Chuvadi.Internal.Crypto.CfbContainer.TypeStream, Data = doc.ToArray() },
            };
            using var outMs = new MemoryStream();
            Chuvadi.Internal.Crypto.CfbContainer.Write(outMs, root);
            return outMs.ToArray();
        }

        private static void PptTextAndShapes()
        {
            using Presentation p = LegacySlides.Load(new MemoryStream(Ppt()));
            Check(p.Format == SlidesFormat.Ppt && p.Slides.Count == 1, "one .ppt slide");
            Check(((AutoShape)p.Slides[0].Shapes[0]).Text!.Text == "Hello from 2003", ".ppt text");
        }

        private static void LegacyOpensAllThreeFormats()
        {
            using Presentation a = LegacySlides.Load(new MemoryStream(Pptx(Box("x"))));
            Check(a.Format == SlidesFormat.Pptx, ".pptx through LegacySlides.Load");
            try
            {
                Presentation.Load(new MemoryStream(Ppt()));
                Check(false, "the core package refuses .ppt");
            }
            catch (SlidesUnsupportedException ex)
            {
                Check(ex.Message.Contains("Chuvadi.Slides.Legacy", StringComparison.Ordinal), "the message names the Legacy package");
            }
        }

        private static void SniffTellsFormatsApart()
        {
            Check(Presentation.Sniff(Pptx(Box("x"))) == SlidesFormat.Pptx, "pptx");
            Check(Presentation.Sniff(Ppt()) == SlidesFormat.Ppt, "ppt");
            Check(Presentation.Sniff(new byte[] { 1, 2, 3 }) == SlidesFormat.Unknown, "unknown");
        }

        private static void DefaultsRefuseADecompressionBomb()
        {
            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                using Stream s = zip.CreateEntry("ppt/presentation.xml", CompressionLevel.SmallestSize).Open();
                s.Write(new byte[16 << 20], 0, 16 << 20);
            }
            try
            {
                Open(ms.ToArray());
                Check(false, "a 16 MiB entry of zeros is refused by default");
            }
            catch (SlidesSecurityLimitException ex)
            {
                Check(ex.Limit == SlidesLimit.CompressionRatio, "refused by the ratio limit");
            }
        }

        private static void TrustedPresetRaisesLimits()
        {
            SlidesReadOptions t = SlidesReadOptions.ForTrustedInput();
            Check(t.MaxInputBytes == 1L << 30 && t.MaxSlides == 20_000, "the trusted preset");
            using Presentation p = Open(Pptx(Box("x")), t);
            Check(p.Slides.Count == 1, "loads with the trusted preset");
        }

        private static void CancellationIsObserved()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            try
            {
                Presentation.Load(new MemoryStream(Pptx(Box("x"))), null, cts.Token);
                Check(false, "a cancelled load throws");
            }
            catch (OperationCanceledException)
            {
            }
        }

        private static void WrongFilesAreNamed()
        {
            try
            {
                Open(Zip(("word/document.xml", "<w/>")));
                Check(false, "a .docx is refused");
            }
            catch (SlidesUnsupportedException ex)
            {
                Check(ex.Message.Contains(".docx", StringComparison.Ordinal), "the message names .docx");
            }
        }
    }
}
