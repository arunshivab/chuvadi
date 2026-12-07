using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Chuvadi.Slides;
using Chuvadi.Slides.Legacy;

// Chuvadi.Slides and Chuvadi.Slides.Legacy as a consumer uses them, for the trim and NativeAOT smoke app: a small .pptx
// built in memory, a small PowerPoint 97-2003 file and a password-protected one (embedded below, fictional content)
// are loaded, their text, shapes and pictures' bytes are checked, and the default limits are shown refusing a
// decompression bomb.
internal static class SlidesChecks
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Rt = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    /// <summary>A one-slide PowerPoint 97-2003 file with one text box ("Trimmed slide").</summary>
    private const string Ppt = "" 
        + "0M8R4KGxGuEAAAAAAAAAAAAAAAAAAAAAPgADAP7/CQAGAAAAAAAAAAAAAAABAAAAAwAAAAAAAAAAEAAAAgAAAAEAAAD+////AAAA"
        + "AAQAAAD/////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "//////////////////////////////////////////////////////////////////////////////////8AAPYPGAAAABQAAABf"
        + "wJHj3gEAAAAA9AMDAAAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADwDuA74AAAACAO8DGAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAABwAAAA8ADASWAAAADwAC8I4AAAAAAAjwCAAAAAIAAAABBAAADwAD8HYAAAAPAATwEAAAAAIACvAIAAAAAAQA"
        + "AAUAAAAPAATwVgAAAKIMCvAIAAAAAQQAAAAKAAAAABDwCAAAAAAAAABAAiABDwAN8C4AAAAAAJ8PBAAAAAQAAAAAAKAPGgAAAFQA"
        + "cgBpAG0AbQBlAGQAIABzAGwAaQBkAGUADwDoA/wAAAABAOkDKAAAAIAWAADgEAAA4BAAAIAWAAABAAAAAgAAAAAAAAAAAAAAAQAA"
        + "AAAAAAAPAPIDoAAAAA8A1QeYAAAAAAC3D0QAAABFAHgAYQBtAHAAbABlACAAUwBhAG4AcwAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAtw9EAAAARQB4AGEAbQBwAGwAZQAgAFMAZQByAGkAZgAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAPAPAPHAAAAAAA8wMUAAAAAgAAAAAAAAAAAAAAAAEAAAAAAAAAAHIXDAAAAAEAIADGAAAA"
        + "AAAAAAAA9Q8cAAAAAAEAAAAAAAMAAAAAygEAAAEAAAADAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/v///wIAAAADAAAABAAAAAUAAAAGAAAABwAAAAgAAAAJAAAA/v//"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "//////////////////////////////9SAG8AbwB0ACAARQBuAHQAcgB5AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAFgAFAP//////////AQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAAgAAAAAA"
        + "AEMAdQByAHIAZQBuAHQAIABVAHMAZQByAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAaAAIA/////wIA"
        + "AAD/////AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAAAAAAUABvAHcAZQByAFAAbwBpAG4AdAAg"
        + "AEQAbwBjAHUAbQBlAG4AdAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACgAAgD///////////////8AAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAgIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP///////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAP7/"
        + "//8AAAAAAAAAAAEAAAD+/////v////7////9////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////";

    /// <summary>The same kind of file, password-protected (RC4 CryptoAPI, password "trim-pw"), with a text box
    /// ("Trimmed secret") and a PNG picture in its Pictures stream (fictional content).</summary>
    private const string EncryptedPpt = ""
        + "0M8R4KGxGuEAAAAAAAAAAAAAAAAAAAAAPgADAP7/CQAGAAAAAAAAAAAAAAABAAAAAwAAAAAAAAAAEAAAAgAAAAEAAAD+////AAAA"
        + "AAQAAAD/////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "//////////////////////////////////////////////////////////////////////////////////8AAPYPGAAAABQAAADf"
        + "xNHzDAMAAAAA9AMDAAAACAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA5wWIYc61CiLXdYClimrC8DjfWXo3SoO8"
        + "HK2ofZuK+r5JH3uQB+KuSt1Sqh1kucuhCx/fjz/banXyw6StRtEHZM7oYk6e7rTGf54GehT3lnlrOLfHORy4wQKn28jm1/qVh8QH"
        + "/NEHCMPtTVl/K02pgFVO8mjy9ASZfswwFHWYfjsq1RvBtvJee5TdehYSMCLksj68XyM5yNJ/mPfTc+m738Z8rlUk+IAQyo/1OqGC"
        + "u9ZLiNohHOgWRKVyFe0ZwkEkopOH9X7rtl35QCHlEEuEOD+eecqJXwsxtm+y7NhuVct2QmhA+bjJVocikGd43bz6mVa78gmLkFHX"
        + "bAXB4ruqgrKb3YrJ+IshNq9UkuEgc91yTE+o9NtzPuF0vAXEh/V1MUsno1zAxM6t20BsWtHWqV7XvTA1Xl7ywyOG1Zf7SEHK65iY"
        + "XO4EDP2tKUaJ7YD+PNA/6Ks4RQeYjO8R/2vx2BtDjB6RxeZv/Bo54FZ7mxE8UrGMckuksJ+89iTuNyQQjVIkqcHWl8+6ck85zAUm"
        + "msE9m277/ETqWUPYhwAC6Yh4NhVO8abOB4jzfSFNIJWxSX+l1UUWa4tf32TI1Jgc5dxiwEy+gtZ/AkD7i/hSEqZrUFBx+L6TYuSN"
        + "+7qIOcuFVDEjvc6Ji3Asvsrt7muucmckEbXSCaoXKTEZZwONmRSm+o8ljdUgPkCNfykBOPZqUE7qjrzlttxH8mlP2qac6d6utJwC"
        + "nHsR+oDyqivP51YeWSuzfLyyYINpoj7N4WPL3dUByesnDwAUL6YAAAAEAAIABAAAAF4AAAAEAAAAAAAAAAFoAAAEgAAAgAAAAAEA"
        + "AAAAAAAAAAAAAEUAeABhAG0AcABsAGUAIABDAHIAeQBwAHQAbwBnAHIAYQBwAGgAaQBjACAAUAByAG8AdgBpAGQAZQByAAAAEAAA"
        + "AAc4aZrL/C1ej8DxIlOEtebpdUkMMxPaeqlqFn5ijWQXFAAAAH36zhkK7MNNtVE1F7eoevV+avTeAAByFxAAAAABADAA/gAAAAAA"
        + "AABGAgAAAAD1DyAAAAAAAQAAAAAAAwAAAAD0AgAAAQAAAAQAAAABAAAAAwAAAAAAAAAAAAAAAAAAAEy99FDNuW3KTdHppJ+/asId"
        + "3qb27gHkj7PFg6Tnl7N3wBTUrfeqR6/NwbIV4Kkz197tqw/+3Z0yuKC21d6ynu9dHWyqbI0i34L6pDujaLxFbaU/ga1cUxG7eMr4"
        + "ZwfAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/v///wIAAAADAAAABAAAAAUAAAAGAAAABwAAAAgAAAAJAAAACgAA"
        + "AAsAAAAMAAAADQAAAP7///8PAAAA/v//////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "//////////////////////////////9SAG8AbwB0ACAARQBuAHQAcgB5AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAFgAFAP//////////AQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAA"
        + "AEMAdQByAHIAZQBuAHQAIABVAHMAZQByAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAaAAIAAwAAAAIA"
        + "AAD/////AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAAAAAAAAAAUABvAHcAZQByAFAAbwBpAG4AdAAg"
        + "AEQAbwBjAHUAbQBlAG4AdAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACgAAgD///////////////8AAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAABAAAANAMAAAAAAABQAGkAYwB0AHUAcgBlAHMAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAEgACAP///////////////wAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA4A"
        + "AABfAAAAAAAAAAEAAAD+/////v////7////9////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////////"
        + "////////////////////////////////////////////////////////////////////////////////////////////////";

    public static string Run()
    {
        using Presentation pptx = Presentation.Load(new MemoryStream(Pptx()));
        Require(pptx.Format == SlidesFormat.Pptx && pptx.Slides.Count == 1, "pptx: one slide");
        var box = (AutoShape)pptx.Slides[0].Shapes[0];
        Require(box.Text!.Text == "  Trimmed  தமிழ் ", "pptx: text exactly as stored");
        var pic = (PictureShape)pptx.Slides[0].Shapes[1];
        Require(pic.Image!.Type == ImageType.Png && pic.Image.ReadAllBytes().Length == Png.Length, "pptx: picture bytes");
        Require(pptx.ExtractText().Contains("Trimmed", StringComparison.Ordinal), "pptx: extracted text");

        using Presentation ppt = LegacySlides.Load(new MemoryStream(Convert.FromBase64String(Ppt)));
        Require(ppt.Format == SlidesFormat.Ppt && ((AutoShape)ppt.Slides[0].Shapes[0]).Text!.Text == "Trimmed slide", "ppt: text");

        try
        {
            LegacySlides.Load(new MemoryStream(Convert.FromBase64String(EncryptedPpt)));
            Require(false, "ppt: the password-protected file opened without a password");
        }
        catch (SlidesPasswordRequiredException ex)
        {
            Require(!ex.WrongPassword, "ppt: no password is not a wrong password");
        }
        using Presentation enc = LegacySlides.Load(new MemoryStream(Convert.FromBase64String(EncryptedPpt)), "trim-pw");
        Require(enc.WasEncrypted && enc.ExtractText().Contains("Trimmed secret", StringComparison.Ordinal), "ppt: decrypted text");
        var encPic = (PictureShape)enc.Slides[0].Shapes[1];
        Require(encPic.Image!.Type == ImageType.Png && encPic.Image.ReadAllBytes().AsSpan().SequenceEqual(Png), "ppt: decrypted picture");

        try
        {
            Presentation.Load(new MemoryStream(Bomb()));
            Require(false, "the decompression bomb was not refused");
        }
        catch (SlidesSecurityLimitException ex)
        {
            Require(ex.Limit == SlidesLimit.CompressionRatio, "bomb refused by the ratio limit");
        }
        return "slides pptx+ppt+encrypted ppt " + (pptx.Slides.Count + ppt.Slides.Count + enc.Slides.Count) + " slides";
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Slides: " + what);
    }

    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg==");

    private static byte[] Pptx()
    {
        string ns = "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";
        string slide = "<p:sld " + ns + "><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Box\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>"
            + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:p><a:r><a:t>  Trimmed  தமிழ் </a:t></a:r></a:p></p:txBody></p:sp>"
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"3\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rI\"/><a:stretch/></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"10\" cy=\"10\"/></a:xfrm></p:spPr></p:pic></p:spTree></p:cSld></p:sld>";
        string Rels(string body) => "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + body + "</Relationships>";
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text) { using var s = zip.CreateEntry(name).Open(); byte[] b = new UTF8Encoding(false).GetBytes(text); s.Write(b, 0, b.Length); }
            Add("[Content_Types].xml", "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>");
            Add("_rels/.rels", Rels("<Relationship Id=\"r1\" Type=\"" + Rt + "officeDocument\" Target=\"ppt/presentation.xml\"/>"));
            Add("ppt/presentation.xml", "<p:presentation " + ns + "><p:sldIdLst><p:sldId id=\"256\" r:id=\"rS\"/></p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"5143500\"/></p:presentation>");
            Add("ppt/_rels/presentation.xml.rels", Rels("<Relationship Id=\"rS\" Type=\"" + Rt + "slide\" Target=\"slides/slide1.xml\"/>"));
            Add("ppt/slides/slide1.xml", slide);
            Add("ppt/slides/_rels/slide1.xml.rels", Rels("<Relationship Id=\"rI\" Type=\"" + Rt + "image\" Target=\"../media/a.png\"/>"));
            using (var s = zip.CreateEntry("ppt/media/a.png").Open()) s.Write(Png, 0, Png.Length);
        }
        return ms.ToArray();
    }

    private static byte[] Bomb()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var s = zip.CreateEntry("ppt/presentation.xml", CompressionLevel.SmallestSize).Open();
            s.Write(new byte[8 << 20], 0, 8 << 20);
        }
        return ms.ToArray();
    }
}
