using System.Buffers.Binary;
using System.Diagnostics;
using System.Text;
using Chuvadi.Internal.Crypto;
using Chuvadi.Slides.Internal;
using static Chuvadi.Slides.Tests.DeckBuilder;

namespace Chuvadi.Slides.Tests;

/// <summary>
/// Regression tests for the findings of the independent security review (27 Nov 2026): each builds the hostile input
/// the review demonstrated and checks that it now fails fast with the documented exception, or loads within bounds.
/// </summary>
public class SecurityReviewTests
{
    // ---- Password-protected .pptx: the container and EncryptionInfo are checked before the shared decryptor ----

    /// <summary>A password-protected .pptx: (EncryptionInfo, EncryptedPackage) in a compound file.</summary>
    private static byte[] Encrypted(Func<string, string>? editXml = null, Action<byte[]>? editPackage = null, string password = "pw",
        AgileAlgorithm? keyData = null, AgileAlgorithm? passwordKey = null)
    {
        byte[] plain = new DeckBuilder().Slide(TextBox(2, Para("Secret"))).Build();
        var enc = new MemoryStream();
        AgileEncryption.Params prm = AgileEncryption.Encrypt(new MemoryStream(plain), plain.Length, password, enc, 1000,
            keyData ?? AgileAlgorithm.Default, passwordKey ?? AgileAlgorithm.Default, CancellationToken.None);
        byte[] package = enc.ToArray();
        editPackage?.Invoke(package);
        var info = new MemoryStream();
        EncryptionInfoXml.Write(info, prm);
        byte[] infoBytes = info.ToArray();
        if (editXml is not null)
        {
            string xml = Encoding.UTF8.GetString(infoBytes, 8, infoBytes.Length - 8);
            infoBytes = infoBytes.Take(8).Concat(Encoding.UTF8.GetBytes(editXml(xml))).ToArray();
        }
        var cfb = new MemoryStream();
        CfbContainer.Write(cfb, new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = infoBytes },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = package },
        });
        return cfb.ToArray();
    }

    [Fact]
    public void A_declared_plaintext_length_larger_than_the_data_is_refused_before_any_allocation()
    {
        byte[] file = Encrypted(editPackage: p => BinaryPrimitives.WriteUInt64LittleEndian(p, 0x7FFF_FFF0UL));
        long before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<SlidesFormatException>(() => Presentation.Load(new MemoryStream(file), "pw"));
        Assert.Contains("declares", ex.Message);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 64L << 20, "no allocation of the declared size");
    }

    [Fact]
    public void A_self_pointing_DIFAT_sector_cannot_stall_the_load()
    {
        // The review's input: one extra sector that names itself as the next DIFAT sector, and a DIFAT count near 2^32.
        // The hardened compound-file reader reads the streams without following it; any password reaches the check.
        byte[] file = Encrypted();
        uint s = (uint)(file.Length / 512 - 1);
        byte[] extra = Enumerable.Repeat((byte)0xFF, 512).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(extra.AsSpan(508), s);
        file = file.Concat(extra).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(68), s);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(72), 0xFFFFFFEF);
        var sw = Stopwatch.StartNew();
        Assert.ThrowsAny<SlidesFormatException>(() => Presentation.Load(new MemoryStream(file), "any password"));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), "took " + sw.Elapsed);
    }

    // Since train-base 5 (shared S1–S3 r2), the shared decryptor follows the algorithms the file declares. These files
    // are really encrypted that way, so they must open, and a wrong password must still be reported as wrong.
    public static TheoryData<string, int, bool, string, int> SupportedAlgorithms => new()
    {
        { "SHA1", 128, false, "SHA1", 128 },      // Office 2010
        { "SHA1", 256, false, "SHA1", 256 },
        { "SHA256", 192, true, "SHA256", 192 },   // CFB chaining
        { "SHA384", 256, false, "SHA512", 256 },  // keyData and the password key declare different hashes
        { "MD5", 128, false, "MD5", 128 },
    };

    [Theory]
    [MemberData(nameof(SupportedAlgorithms))]
    public void A_file_encrypted_with_any_algorithm_the_shared_decryptor_implements_opens(string hash, int bits, bool cfb, string pwHash, int pwBits)
    {
        var kd = new AgileAlgorithm(hash, bits, 16, cfb);
        var pk = new AgileAlgorithm(pwHash, pwBits, 16, cfb);
        using (Presentation p = Presentation.Load(new MemoryStream(Encrypted(keyData: kd, passwordKey: pk)), "pw"))
            Assert.Equal("Secret", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);
        var wrong = Assert.Throws<SlidesPasswordRequiredException>(() => Presentation.Load(new MemoryStream(Encrypted(keyData: kd, passwordKey: pk)), "nope"));
        Assert.True(wrong.WrongPassword);
    }

    [Fact]
    public void A_salt_size_other_than_16_opens()
    {
        var a = new AgileAlgorithm("SHA512", 256, 32);
        using Presentation p = Presentation.Load(new MemoryStream(Encrypted(keyData: a, passwordKey: a)), "pw");
        Assert.Single(p.Slides);
    }

    [Theory]
    [InlineData("cipherAlgorithm=\"AES\"", "cipherAlgorithm=\"DES\"")]
    [InlineData("hashAlgorithm=\"SHA512\" ", "hashAlgorithm=\"RIPEMD160\" ")]
    public void An_algorithm_the_decryptor_does_not_implement_is_unsupported_even_without_a_password(string from, string to)
    {
        byte[] file = Encrypted(xml => xml.Replace(from, to));
        var withPw = Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(file), "pw"));
        Assert.Contains("not supported", withPw.Message);
        Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(file)));
    }

    [Fact]
    public void A_declaration_that_contradicts_itself_is_damage_not_a_wrong_password()
    {
        // SHA-1 makes 20-byte hashes, but the file still says hashSize 64.
        byte[] file = Encrypted(xml => xml.Replace("hashAlgorithm=\"SHA512\"", "hashAlgorithm=\"SHA1\""));
        Assert.Throws<SlidesFormatException>(() => Presentation.Load(new MemoryStream(file), "pw"));
    }

    [Fact]
    public void Standard_encryption_is_unsupported()
    {
        byte[] file = Encrypted();
        // EncryptionInfo version 3.2: Standard encryption, as Office 2007 writes it.
        byte[] patched = PatchInfoHeader(file, 3, 2, 0x24);
        Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(patched), "pw"));
    }

    private static byte[] PatchInfoHeader(byte[] cfb, ushort major, ushort minor, uint flags)
    {
        Dictionary<string, byte[]> streams = CfbContainer.Read(new MemoryStream(cfb));
        byte[] info = streams["EncryptionInfo"];
        BinaryPrimitives.WriteUInt16LittleEndian(info, major);
        BinaryPrimitives.WriteUInt16LittleEndian(info.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(4), flags);
        var ms = new MemoryStream();
        CfbContainer.Write(ms, new List<CfbContainer.Node>
        {
            new() { Name = "EncryptionInfo", Type = CfbContainer.TypeStream, Data = info },
            new() { Name = "EncryptedPackage", Type = CfbContainer.TypeStream, Data = streams["EncryptedPackage"] },
        });
        return ms.ToArray();
    }

    private const string Cert = "<keyEncryptor uri=\"http://schemas.microsoft.com/office/2006/keyEncryptor/certificate\"><c:encryptedKey /></keyEncryptor>";

    [Fact]
    public void A_key_encrypted_only_for_a_certificate_is_unsupported()
    {
        byte[] file = Encrypted(xml =>
        {
            int a = xml.IndexOf("<keyEncryptors>", StringComparison.Ordinal), b = xml.IndexOf("</keyEncryptors>", StringComparison.Ordinal);
            return xml[..a] + "<keyEncryptors>" + Cert + xml[b..];
        });
        var ex = Assert.Throws<SlidesUnsupportedException>(() => Presentation.Load(new MemoryStream(file), "pw"));
        Assert.Contains("certificate", ex.Message);
    }

    [Fact]
    public void A_certificate_encryptor_beside_the_password_one_is_skipped_before_or_after_it()
    {
        foreach (byte[] file in new[]
        {
            Encrypted(xml => xml.Replace("<keyEncryptors>", "<keyEncryptors>" + Cert)),
            Encrypted(xml => xml.Replace("</keyEncryptors>", Cert + "</keyEncryptors>")),
        })
        {
            using Presentation p = Presentation.Load(new MemoryStream(file), "pw");
            Assert.Equal("Secret", ((AutoShape)p.Slides[0].Shapes[0]).Text!.Text);
        }
    }

    [Fact]
    public void The_EncryptionInfo_XML_is_read_under_the_load_limits()
    {
        byte[] deep = Encrypted(xml => xml.Replace("<keyEncryptors>", string.Concat(Enumerable.Repeat("<x>", 300)) + string.Concat(Enumerable.Repeat("</x>", 300)) + "<keyEncryptors>"));
        Assert.ThrowsAny<SlidesFormatException>(() => Presentation.Load(new MemoryStream(deep), "pw"));
        byte[] dtd = Encrypted(xml => xml.Replace("<encryption", "<!DOCTYPE encryption [<!ENTITY e 'x'>]><encryption"));
        Assert.Throws<SlidesFormatException>(() => Presentation.Load(new MemoryStream(dtd), "pw"));
    }

    [Fact]
    public void An_unencrypted_deck_still_opens_with_the_right_password_after_the_checks()
    {
        using Presentation p = Presentation.Load(new MemoryStream(Encrypted()), "pw");
        Assert.True(p.WasEncrypted);
        var wrong = Assert.Throws<SlidesPasswordRequiredException>(() => Presentation.Load(new MemoryStream(Encrypted()), "nope"));
        Assert.True(wrong.WrongPassword);
        var none = Assert.Throws<SlidesPasswordRequiredException>(() => Presentation.Load(new MemoryStream(Encrypted())));
        Assert.False(none.WrongPassword);
    }

    // ---- .pptx: a master's and layout's shapes are built once and shared by the slides ---------------------------

    private static string MasterWith(string shapes) => DefaultMaster.Replace("<p:grpSpPr/>", "<p:grpSpPr/>" + shapes);

    private static string CustomShape(int id, int commands)
    {
        var sb = new StringBuilder($"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100000\" cy=\"100000\"/></a:xfrm>");
        sb.Append("<a:custGeom><a:pathLst><a:path w=\"1000\" h=\"1000\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>");
        for (int i = 1; i < commands; i++) sb.Append($"<a:lnTo><a:pt x=\"{i % 1000}\" y=\"{(i * 7) % 1000}\"/></a:lnTo>");
        sb.Append("</a:path></a:pathLst></a:custGeom></p:spPr></p:sp>");
        return sb.ToString();
    }

    private static string SlideWithMap(string bg1)
        => $"<p:sld {Ns}><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:spTree></p:cSld>"
           + $"<p:clrMapOvr><a:overrideClrMapping bg1=\"{bg1}\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/></p:clrMapOvr></p:sld>";

    [Fact]
    public void A_masters_shapes_are_shared_by_the_slides_that_use_it_not_rebuilt_for_each()
    {
        var d = new DeckBuilder { MasterXml = MasterWith(CustomShape(10, 9_000)) };
        for (int i = 0; i < 500; i++) d.Slide("");
        var sw = Stopwatch.StartNew();
        using Presentation p = d.Load();
        Assert.Equal(500, p.Slides.Count);
        Assert.Same(p.Slides[0].Shapes[0], p.Slides[499].Shapes[0]);
        Assert.Equal(ShapeOrigin.Master, p.Slides[0].Shapes[0].Origin);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), "took " + sw.Elapsed);
    }

    [Fact]
    public void Each_slide_still_counts_shared_shapes_against_its_own_shape_limit()
    {
        string many = string.Concat(Enumerable.Range(10, 20).Select(i => TextBox(i, Para("m"))));
        var d = new DeckBuilder { MasterXml = MasterWith(many) };
        d.Slide(TextBox(2, Para("own")));
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => d.Load(new SlidesReadOptions { MaxShapesPerSlide = 20 }));
        Assert.Equal(SlidesLimit.ShapesPerSlide, ex.Limit);
    }

    [Fact]
    public void Rebuilding_a_masters_shapes_for_another_colour_map_counts_its_elements_again()
    {
        // Every slide has its own colour map, so the master's shapes are built again for each: each rebuild counts the
        // master's and layout's elements again, so the load stops at the element budget instead of rebuilding forever.
        var d = new DeckBuilder { MasterXml = MasterWith(CustomShape(10, 2_000)) };
        string[] names = { "lt1", "dk1", "lt2", "dk2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6" };
        for (int i = 0; i < 60; i++) d.RawSlide(SlideWithMap(names[i % names.Length]));
        using (Presentation ok = d.Load()) Assert.Equal(60, ok.Slides.Count);   // ten distinct maps: ten builds

        var ex = Assert.Throws<SlidesSecurityLimitException>(() => d.Load(new SlidesReadOptions { MaxElements = 30_000 }));
        Assert.Equal(SlidesLimit.Elements, ex.Limit);
    }

    [Fact]
    public void Warnings_from_a_shared_master_shape_name_the_master_and_no_slide()
    {
        string bad = "<p:sp><p:nvSpPr><p:cNvPr id=\"10\" name=\"\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:prstGeom prst=\"noSuchShape\"/></p:spPr></p:sp>";
        var d = new DeckBuilder { MasterXml = MasterWith(bad) };
        for (int i = 0; i < 3; i++) d.Slide("");
        using Presentation p = d.Load();
        SlidesWarning w = Assert.Single(p.Warnings, w => w.Message.Contains("noSuchShape"));
        Assert.Null(w.SlideIndex);
        Assert.Equal("ppt/slideMasters/slideMaster1.xml", w.PartName);
    }

    // ---- Whole-load budgets: path commands and attributes ---------------------------------------------------------

    [Fact]
    public void Path_commands_are_bounded_for_the_whole_load()
    {
        var d = new DeckBuilder();
        for (int i = 0; i < 10; i++) d.Slide(CustomShape(2, 500));
        using (Presentation ok = d.Load(new SlidesReadOptions { MaxTotalGeometryCommands = 5_100 })) Assert.Equal(10, ok.Slides.Count);
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => d.Load(new SlidesReadOptions { MaxTotalGeometryCommands = 4_000 }));
        Assert.Equal(SlidesLimit.TotalGeometryCommands, ex.Limit);
    }

    [Fact]
    public void Attributes_are_bounded_for_the_whole_load()
    {
        // 2,000 attributes spread over 200 tags of 10: under the per-tag cap, over a total of 1,000.
        string tags = string.Concat(Enumerable.Range(0, 200).Select(t => "<p:extLst" + string.Concat(Enumerable.Range(0, 10).Select(i => $" x{i}=\"v\"")) + "/>"));
        var d = new DeckBuilder().Slide(tags);
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => d.Load(new SlidesReadOptions { MaxAttributes = 1_000 }));
        Assert.Equal(SlidesLimit.Attributes, ex.Limit);
        Assert.Equal(4_000_000, new SlidesReadOptions().MaxAttributes);
        Assert.Equal(2_000_000, new SlidesReadOptions().MaxTotalGeometryCommands);
    }

    [Fact]
    public void One_start_tag_with_too_many_attributes_is_refused_before_it_is_read()
    {
        // 200,000 attributes on one tag (about 2.6 MB of XML): refused at the default cap of 1,000 per element, with
        // little memory, because the count runs on the raw text before the XML reader holds the tag.
        var sb = new StringBuilder("<p:extLst");
        for (int i = 0; i < 200_000; i++) sb.Append(" a").Append(i).Append("=\"1\"");
        sb.Append("/>");
        var d = new DeckBuilder().Slide(sb.ToString());
        long before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => d.Load());
        Assert.Equal(SlidesLimit.AttributesPerElement, ex.Limit);
        Assert.Equal(1_000, ex.Allowed);
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 256L << 20, "the tag was not materialised");
        using (Presentation ok = d.Load(new SlidesReadOptions { MaxAttributesPerElement = null, MaxAttributes = null }))
            Assert.Single(ok.Slides);
        Assert.Equal(1_000, new SlidesReadOptions().MaxAttributesPerElement);
    }

    [Fact]
    public void The_trusted_options_raise_the_new_budgets()
    {
        SlidesReadOptions t = SlidesReadOptions.ForTrustedInput();
        Assert.Equal(40_000_000, t.MaxAttributes);
        Assert.Equal(50_000_000, t.MaxTotalGeometryCommands);
        Assert.Equal(10_000, t.MaxAttributesPerElement);
    }

    // ---- Warnings are capped ----------------------------------------------------------------------------------------

    [Fact]
    public void Warnings_are_capped_with_one_last_warning_saying_so()
    {
        var ctx = new ReadContext(new SlidesReadOptions(), CancellationToken.None, SlidesFormat.Pptx);
        for (int i = 0; i < ReadContext.MaxWarnings + 50; i++) ctx.Warn(SlidesWarningCode.DamagedContent, "w" + i, i, "p");
        Assert.Equal(ReadContext.MaxWarnings + 1, ctx.Warnings.Count);
        Assert.Equal("w9999", ctx.Warnings[ReadContext.MaxWarnings - 1].Message);
        Assert.StartsWith("Further warnings are not listed: the first 10,000 are kept. The next one was: w10000", ctx.Warnings[^1].Message);
    }

    // ---- .odp: a master page read for each page counts its elements again -----------------------------------------

    [Fact]
    public void An_odp_master_page_read_for_every_page_counts_its_elements_again()
    {
        string frame = "<draw:rect svg:x=\"0cm\" svg:y=\"0cm\" svg:width=\"1cm\" svg:height=\"1cm\"/>";
        var b = new OdpBuilder { MasterShapes = string.Concat(Enumerable.Repeat(frame, 500)) };
        for (int i = 0; i < 40; i++) b.Page("");
        using (Presentation ok = b.Load()) Assert.Equal(40, ok.Slides.Count);
        var ex = Assert.Throws<SlidesSecurityLimitException>(() => b.Load(new SlidesReadOptions { MaxElements = 10_000 }));
        Assert.Equal(SlidesLimit.Elements, ex.Limit);
    }

    // ---- Picture reads observe cancellation --------------------------------------------------------------------------

    [Fact]
    public void A_picture_read_observes_a_cancelled_token()
    {
        byte[] png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rIdI\"/></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></a:xfrm></p:spPr></p:pic>";
        var d = new DeckBuilder().Media("ppt/media/image1.png", png)
            .Slide(pic, null, null, ("rIdI", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image", "../media/image1.png", false));
        using Presentation p = d.Load();
        SlideImage img = ((PictureShape)p.Slides[0].Shapes[0]).Image!;
        Assert.Equal(png, img.ReadAllBytes(CancellationToken.None));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => img.ReadAllBytes(cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => img.OpenRead(cts.Token));
    }
}
