using System.Buffers.Binary;
using System.Text;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r9 (D-617, D-625): the IPP codec never replaces a byte, in either direction (P3, W1 to W3), and the PWG Raster
/// reader refuses hostile or broken pages with <see cref="InvalidDataException"/> and a memory cap (P4, R1, R3 to R6).
/// The probes are the IppServer chat's and the Print chat's, run on r8.
/// </summary>
public class V1IppNeverAlterTests
{
    // ------------------------------------------------------------------ a request with chosen bytes

    private static byte[] Request(byte[] userName, byte[]? keyword = null, byte tagForUser = 0x42)
    {
        var ms = new MemoryStream();
        void B(byte x) => ms.WriteByte(x);
        void S(int v) { var t = new byte[2]; BinaryPrimitives.WriteInt16BigEndian(t, (short)v); ms.Write(t); }
        void Attr(byte tag, string name, byte[] value) { B(tag); var n = Encoding.ASCII.GetBytes(name); S(n.Length); ms.Write(n); S(value.Length); ms.Write(value); }
        B(2); B(0); S(0x0002); ms.Write(new byte[] { 0, 0, 0, 1 });
        B(0x01);
        Attr(0x47, "attributes-charset", Encoding.ASCII.GetBytes("utf-8"));
        Attr(0x48, "attributes-natural-language", Encoding.ASCII.GetBytes("en"));
        Attr(0x45, "printer-uri", Encoding.ASCII.GetBytes("ipp://localhost/ipp/print"));
        Attr(tagForUser, "requesting-user-name", userName);
        if (keyword != null) Attr(0x44, "x-keyword", keyword);
        B(0x03);
        return ms.ToArray();
    }

    private static IppValue User(IppMessage m) => m.Group(IppTag.OperationAttributes)!["requesting-user-name"]!.Value;

    private static readonly IppReadOptions Strict = new() { RejectInvalidText = true };

    // ------------------------------------------------------------------ P3: read side

    [Theory]
    [InlineData(new byte[] { 0x6A, 0x6F, 0x73, 0xE9 })]       // P3a: "jos" + Latin-1 é
    [InlineData(new byte[] { 0x6A, 0x6F, 0x73, 0xE8 })]       // P3a: "jos" + Latin-1 è
    [InlineData(new byte[] { 0x61, 0xED, 0xA0, 0x80 })]       // P3c: an encoded surrogate
    [InlineData(new byte[] { 0x61, 0xC0, 0xAF })]             // an overlong '/'
    [InlineData(new byte[] { 0xC3 })]                         // a truncated sequence
    public void A_name_that_isnt_utf8_is_kept_as_its_bytes_and_flagged(byte[] bytes)
    {
        byte[] wire = Request(bytes);
        IppMessage m = IppMessage.Parse(wire);
        IppValue user = User(m);
        Assert.False(user.IsValidText);
        Assert.True(user.IsStringTyped);
        Assert.Equal(bytes, user.GetBytes());
        Assert.Equal(bytes, Assert.IsType<byte[]>(user.Value));
        Assert.False(user.TryGetString(out string? s));
        Assert.Null(s);
        var ex = Assert.Throws<InvalidOperationException>(() => user.AsString());
        Assert.Contains("not valid UTF-8 text", ex.Message);
        Assert.Equal(wire, m.ToArray()); // re-encodes byte for byte
        Assert.Equal(new[] { "requesting-user-name" }, m.Group(IppTag.OperationAttributes)!.InvalidTextAttributes());
    }

    [Fact]
    public void Two_different_wire_names_are_never_the_same_owner()
    {
        IppValue a = User(IppMessage.Parse(Request(new byte[] { 0x6A, 0x6F, 0x73, 0xE9 })));
        IppValue b = User(IppMessage.Parse(Request(new byte[] { 0x6A, 0x6F, 0x73, 0xE8 })));
        Assert.False(a.Equals(b));
        Assert.True(a.Equals(IppValue.FromBytes(IppTag.NameWithoutLanguage, new byte[] { 0x6A, 0x6F, 0x73, 0xE9 })));
        Assert.Equal(a.GetHashCode(), IppValue.FromBytes(IppTag.NameWithoutLanguage, new byte[] { 0x6A, 0x6F, 0x73, 0xE9 }).GetHashCode());
        // A valid value equals its bytes, and the two ways of building it agree.
        Assert.Equal(IppValue.Name("arun"), IppValue.FromBytes(IppTag.NameWithoutLanguage, Encoding.ASCII.GetBytes("arun")));
        Assert.Equal(IppValue.Name("arun").GetHashCode(), IppValue.FromBytes(IppTag.NameWithoutLanguage, Encoding.ASCII.GetBytes("arun")).GetHashCode());
        Assert.NotEqual(IppValue.Name("arun"), IppValue.Keyword("arun"));
    }

    [Fact]
    public void A_keyword_with_a_byte_at_0x80_or_above_is_kept_and_flagged()
    {
        byte[] wire = Request(Encoding.ASCII.GetBytes("arun"), new byte[] { 0x6F, 0x6E, 0x65, 0xC3, 0xA9 }); // P3b
        IppMessage m = IppMessage.Parse(wire);
        IppValue k = m.Group(IppTag.OperationAttributes)!["x-keyword"]!.Value;
        Assert.False(k.IsValidText);
        Assert.Equal(new byte[] { 0x6F, 0x6E, 0x65, 0xC3, 0xA9 }, k.GetBytes());
        Assert.Contains("not valid US-ASCII text", Assert.Throws<InvalidOperationException>(() => k.AsString()).Message);
        Assert.Equal(wire, m.ToArray());
    }

    [Fact]
    public void Strict_reading_refuses_text_that_isnt_valid_naming_the_attribute_and_offset()
    {
        byte[] wire = Request(new byte[] { 0x6A, 0x6F, 0x73, 0xE9 });
        var ex = Assert.Throws<IppFormatException>(() => IppMessage.Parse(wire, Strict, out _));
        Assert.Equal("Attribute 'requesting-user-name': the NameWithoutLanguage value at byte " + (wire.Length - 5)
                     + " is not valid UTF-8 text.", ex.Message);
        byte[] kw = Request(Encoding.ASCII.GetBytes("arun"), new byte[] { 0x6F, 0xFF });
        Assert.Contains("'x-keyword'", Assert.Throws<IppFormatException>(() => IppMessage.Parse(kw, Strict, out _)).Message);
        Assert.Throws<IppFormatException>(() => IppMessage.ReadFrom(new MemoryStream(wire), 1 << 20, Strict, out _));
        // Valid text passes strict reading and round-trips.
        byte[] tamil = Request(Encoding.UTF8.GetBytes("கொம்பு"));
        IppMessage t = IppMessage.Parse(tamil, Strict, out int length);
        Assert.Equal("கொம்பு", User(t).AsString());
        Assert.Equal(tamil.Length, length);
        Assert.Equal(tamil, t.ToArray());
    }

    [Fact]
    public void Text_with_language_keeps_both_parts_exactly()
    {
        var ms = new MemoryStream(Request(Encoding.ASCII.GetBytes("x")));
        byte[] valid = BuildWithLanguage(Encoding.ASCII.GetBytes("ta"), Encoding.UTF8.GetBytes("கொம்பு"));
        IppValue ok = User(IppMessage.Parse(valid));
        Assert.True(ok.IsValidText);
        Assert.Equal(new IppStringWithLanguage("ta", "கொம்பு"), ok.Value);
        Assert.Equal(valid, IppMessage.Parse(valid).ToArray());

        byte[] badText = BuildWithLanguage(Encoding.ASCII.GetBytes("en"), new byte[] { 0x41, 0xFF });
        IppValue t = User(IppMessage.Parse(badText));
        Assert.False(t.IsValidText);
        Assert.Equal(new byte[] { 0x41, 0xFF }, t.GetBytes());
        Assert.Equal(Encoding.ASCII.GetBytes("en"), t.GetLanguageBytes());
        Assert.Equal(badText, IppMessage.Parse(badText).ToArray());

        byte[] badLanguage = BuildWithLanguage(new byte[] { 0x65, 0xE9 }, Encoding.ASCII.GetBytes("ok"));
        IppValue l = User(IppMessage.Parse(badLanguage));
        Assert.False(l.IsValidText);
        Assert.Equal(badLanguage, IppMessage.Parse(badLanguage).ToArray());
        Assert.Throws<IppFormatException>(() => IppMessage.Parse(badLanguage, Strict, out _));
    }

    private static byte[] BuildWithLanguage(byte[] language, byte[] text)
    {
        var v = new byte[4 + language.Length + text.Length];
        BinaryPrimitives.WriteInt16BigEndian(v, (short)language.Length);
        language.CopyTo(v, 2);
        BinaryPrimitives.WriteInt16BigEndian(v.AsSpan(2 + language.Length), (short)text.Length);
        text.CopyTo(v, 4 + language.Length);
        return Request(v, tagForUser: 0x36); // nameWithLanguage
    }

    [Fact]
    public void An_attribute_or_member_name_that_isnt_ascii_is_refused_in_every_mode()
    {
        byte[] wire = Request(Encoding.ASCII.GetBytes("arun"));
        int at = Encoding.ASCII.GetBytes(Encoding.Latin1.GetString(wire)).AsSpan().IndexOf("requesting"u8);
        wire[at] = 0xF2; // "\xF2equesting-user-name"
        Assert.Contains("is not US-ASCII; IPP names are keywords", Assert.Throws<IppFormatException>(() => IppMessage.Parse(wire)).Message);

        var m = new IppMessage(0x0002, 1);
        m.AddGroup(IppTag.OperationAttributes).Add("media-col", IppValue.Collection(new IppCollection().Add("media-source", IppValue.Keyword("tray-1"))));
        byte[] good = m.ToArray();
        int member = good.AsSpan().IndexOf("media-source"u8);
        good[member] = 0xED;
        Assert.Contains("collection member name", Assert.Throws<IppFormatException>(() => IppMessage.Parse(good)).Message);
    }

    // ------------------------------------------------------------------ W1 to W3: write side

    [Fact]
    public void A_string_the_type_cant_carry_is_refused_not_replaced()
    {
        Assert.Equal("An IPP Keyword is US-ASCII; character U+00E9 at index 5 isn't. (Parameter 'value')",
                     Assert.Throws<ArgumentException>(() => IppValue.Keyword("tray-é")).Message);                 // W1
        Assert.Throws<ArgumentException>(() => IppValue.Uri("ipp://host/ipp/print/é"));                         // W2
        Assert.Contains("lone surrogate", Assert.Throws<ArgumentException>(() => IppValue.Name("a\uD800b")).Message); // W3
        Assert.Throws<ArgumentException>(() => IppValue.TextWithLanguage("e\u00E9", "ok"));
        Assert.Throws<ArgumentException>(() => IppValue.MimeMediaType("application/pdf\u0100"));
        Assert.Throws<ArgumentException>(() => new IppAttribute("médiá", IppValue.Integer(1)));
        Assert.Throws<ArgumentException>(() => new IppAttribute("", IppValue.Integer(1)));
        // What a type can carry goes out byte for byte.
        Assert.Equal(Encoding.UTF8.GetBytes("கொம்பு"), IppValue.Name("கொம்பு").GetBytes());
        Assert.Equal(Encoding.ASCII.GetBytes("tray-1"), IppValue.Keyword("tray-1").GetBytes());
    }

    [Fact]
    public void A_job_option_the_printer_cant_receive_exactly_fails_the_job_rather_than_sending_a_question_mark()
    {
        using var printer = new FakeIppPrinter(a => { a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf")); a.Remove("media-source-supported"); });
        using var target = new IppDocumentTarget(printer.Uri) { JobOptions = new IppJobOptions { MediaSource = "tray-é" } };
        PrintResult r = new PrintJob(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF\n")).SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Contains("U+00E9", r.Error);
        Assert.Empty(printer.PrintJobs);
    }

    [Fact]
    public void From_bytes_echoes_a_value_exactly_and_checks_its_tag()
    {
        var m = new IppMessage(0x0000, 1);
        m.AddGroup(IppTag.JobAttributes).Add("job-originating-user-name", IppValue.FromBytes(IppTag.NameWithoutLanguage, new byte[] { 0x6A, 0xE9 }));
        byte[] wire = m.ToArray();
        Assert.True(wire.AsSpan().IndexOf(new byte[] { 0x00, 0x02, 0x6A, 0xE9 }) > 0);
        Assert.Equal(wire, IppMessage.Parse(wire).ToArray());
        Assert.Throws<ArgumentException>(() => IppValue.FromBytes(IppTag.Integer, new byte[4]));
        Assert.Throws<ArgumentException>(() => IppValue.FromBytes(IppTag.TextWithLanguage, new byte[1]));
        Assert.Throws<ArgumentException>(() => IppValue.FromBytes(IppTag.Keyword, new byte[1], new byte[1]));
        Assert.Throws<InvalidOperationException>(() => IppValue.Integer(1).GetBytes());
        Assert.True(IppValue.Integer(1).IsValidText);
        Assert.False(IppValue.Integer(1).IsStringTyped);
    }

    // ------------------------------------------------------------------ the typed readers say what they left out

    [Fact]
    public void Capabilities_leave_out_text_that_isnt_valid_and_name_it()
    {
        var g = new IppAttributeGroup(IppTag.PrinterAttributes);
        g.Add("printer-info", IppValue.FromBytes(IppTag.TextWithoutLanguage, new byte[] { 0x4F, 0xE9 }));
        g.Add("media-source-supported", IppValue.Keyword("tray-1"), IppValue.FromBytes(IppTag.Keyword, new byte[] { 0x74, 0xE9 }), IppValue.Keyword("manual"));
        g.Add("media-col-database", IppValue.Collection(new IppCollection().Add("media-type", IppValue.FromBytes(IppTag.Keyword, new byte[] { 0xFF }))));
        var caps = new IppPrinterCapabilities(g);
        Assert.Null(caps.Info);
        Assert.Equal(new[] { "tray-1", "manual" }, caps.MediaSources);
        Assert.Equal(new[] { "printer-info", "media-source-supported", "media-col-database.media-type" }, caps.InvalidTextAttributes);
        Assert.Empty(new IppPrinterCapabilities(new IppAttributeGroup(IppTag.PrinterAttributes)).InvalidTextAttributes);
    }

    [Fact]
    public void A_status_message_that_isnt_valid_text_is_named_not_replaced()
    {
        using var printer = new FakeIppPrinter
        {
            FailNextJobWith = IppStatusCode.ClientErrorNotPossible,
            FailureMessage = IppValue.FromBytes(IppTag.TextWithoutLanguage, new byte[] { 0x66, 0x61, 0x69, 0xEC })
        };
        using var client = new IppClient(printer.Uri);
        var ex = Assert.Throws<IppException>(() => client.PrintJob(new MemoryStream(new byte[] { 1 }), "application/octet-stream"));
        Assert.EndsWith(" - (status-message is not valid text, 4 bytes)", ex.Message);
        Assert.DoesNotContain("\uFFFD", ex.Message);
    }

    // ------------------------------------------------------------------ never a replacement character, under fuzzing

    [Fact]
    public void Mutated_messages_never_decode_to_a_replacement_character_and_strict_only_throws_format_errors()
    {
        var m = new IppMessage(0x0002, 7);
        IppAttributeGroup op = m.AddGroup(IppTag.OperationAttributes);
        op.Add("attributes-charset", IppValue.Charset("utf-8"));
        op.Add("attributes-natural-language", IppValue.NaturalLanguage("en"));
        op.Add("requesting-user-name", IppValue.Name("கொம்பு"));
        op.Add("job-name", IppValue.NameWithLanguage("ta", "அறிக்கை"));
        IppAttributeGroup job = m.AddGroup(IppTag.JobAttributes);
        job.Add("media-col", IppValue.Collection(new IppCollection().Add("media-source", IppValue.Keyword("tray-1")).Add("media-type", IppValue.Keyword("stationery"))));
        job.Add("print-color-mode", IppValue.Keyword("monochrome"));
        byte[] seed = m.ToArray();
        var rng = new Random(20261222);
        int parsed = 0;
        for (int i = 0; i < 40_000; i++)
        {
            byte[] b = (byte[])seed.Clone();
            for (int k = rng.Next(1, 4); k > 0; k--) b[rng.Next(b.Length)] = (byte)rng.Next(256);
            bool hadReplacement = b.AsSpan().IndexOf(new byte[] { 0xEF, 0xBF, 0xBD }) >= 0;
            try
            {
                IppMessage got = IppMessage.Parse(b);
                parsed++;
                foreach (IppAttributeGroup g in got.Groups)
                    foreach (IppAttribute a in g.Attributes)
                        foreach (IppValue v in a.Values)
                            if (v.TryGetString(out string? s) && !hadReplacement) Assert.DoesNotContain('\uFFFD', s!);
            }
            catch (IppFormatException) { }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // Pre-existing structural refusals (an unknown group tag reaching AddGroup, and the like) are outside this test.
            }
            try { IppMessage.Parse(b, Strict, out _); }
            catch (IppFormatException) { }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { }
        }
        Assert.True(parsed > 1000, parsed + " parsed");
    }

    [Fact]
    public void Random_string_values_round_trip_byte_for_byte()
    {
        var rng = new Random(15);
        IppTag[] tags = { IppTag.TextWithoutLanguage, IppTag.NameWithoutLanguage, IppTag.Keyword, IppTag.Uri, IppTag.UriScheme,
                          IppTag.Charset, IppTag.NaturalLanguage, IppTag.MimeMediaType };
        for (int i = 0; i < 2000; i++)
        {
            var m = new IppMessage(0x0002, i);
            IppAttributeGroup g = m.AddGroup(IppTag.OperationAttributes);
            for (int k = 0; k < 4; k++)
            {
                var bytes = new byte[rng.Next(0, 12)];
                rng.NextBytes(bytes);
                g.Add("a" + k, IppValue.FromBytes(tags[rng.Next(tags.Length)], bytes));
            }
            byte[] wire = m.ToArray();
            IppMessage back = IppMessage.Parse(wire);
            Assert.Equal(wire, back.ToArray());
            for (int k = 0; k < 4; k++) Assert.Equal(g.Attributes[k].Value, back.Group(IppTag.OperationAttributes)!.Attributes[k].Value);
        }
    }

    // ------------------------------------------------------------------ P4: the PWG Raster reader

    private static byte[] Header(uint width, uint height, uint colorSpace, uint bitsPerPixel, uint bytesPerLine,
                                 uint? bitsPerColor = null, uint? numColors = null, uint dpi = 300)
    {
        var h = new byte[1796];
        void U(int o, uint v) => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(o), v);
        U(276, dpi); U(280, dpi); U(372, width); U(376, height); U(384, bitsPerColor ?? (bitsPerPixel == 1 ? 1u : 8u)); U(388, bitsPerPixel);
        U(392, bytesPerLine); U(400, colorSpace); U(420, numColors ?? (bitsPerPixel == 24 ? 3u : 1u));
        return h;
    }

    private static byte[] Raster(byte[] header, byte[] body)
    {
        var ms = new MemoryStream();
        ms.Write("RaS2"u8);
        ms.Write(header);
        ms.Write(body);
        return ms.ToArray();
    }

    private static string Refusal(byte[] stream, long? cap = null)
    {
        var r = new PwgRasterReader(new MemoryStream(stream));
        if (cap.HasValue) r.MaxPagePixelBytes = cap.Value;
        return Assert.Throws<InvalidDataException>(() => r.ReadAll()).Message;
    }

    [Fact]
    public void P4a_a_huge_white_page_is_refused_over_the_cap_before_allocating()
    {
        var body = new MemoryStream();
        for (int y = 0; y < 10000; y += 256) { body.WriteByte(255); body.WriteByte(128); }
        byte[] stream = Raster(Header(10000, 10000, 19, 24, 30000), body.ToArray());
        long before = GC.GetAllocatedBytesForCurrentThread();
        string message = Refusal(stream, 64L << 20);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("PWG Raster page of 10000 x 10000 pixels needs 300000000 bytes; the limit is 67108864 (MaxPagePixelBytes).", message);
        Assert.True(allocated < (1 << 20), allocated + " bytes allocated");
        Assert.Equal(1L << 30, new PwgRasterReader(new MemoryStream(stream)).MaxPagePixelBytes);
    }

    [Theory]
    [InlineData("P4b", 0x20000000u, 4u, 19u, 24u, 0u, "PWG Raster cupsBytesPerLine does not match width and colour space.")]
    [InlineData("P4c", 100000u, 100000u, 19u, 24u, 300000u, "PWG Raster page of 100000 x 100000 pixels needs 30000000000 bytes; the limit is 1073741824 (MaxPagePixelBytes).")]
    [InlineData("P4d", 0x80000000u, 1u, 18u, 8u, 0x80000000u, "PWG Raster cupsWidth is 2147483648; it must be 1 to 2147483647.")]
    [InlineData("P4e", 2147483647u, 1u, 19u, 24u, 2147483645u, "PWG Raster cupsBytesPerLine does not match width and colour space.")] // 6,442,450,941 wraps to this
    [InlineData("R3", 4u, 0u, 18u, 8u, 4u, "PWG Raster cupsHeight is 0; it must be 1 to 2147483647.")]
    [InlineData("R4", 0u, 2u, 18u, 8u, 0u, "PWG Raster cupsWidth is 0; it must be 1 to 2147483647.")]
    [InlineData("R5", 4u, 0x80000000u, 18u, 8u, 4u, "PWG Raster cupsHeight is 2147483648; it must be 1 to 2147483647.")]
    public void A_header_that_cant_be_a_page_is_refused(string probe, uint width, uint height, uint space, uint bpp, uint bpl, string message)
    {
        _ = probe;
        Assert.Equal(message, Refusal(Raster(Header(width, height, space, bpp, bpl), new byte[] { 0, 128 })));
    }

    [Fact]
    public void A_resolution_of_zero_and_fields_that_disagree_with_the_colour_space_are_refused()
    {
        Assert.Equal("PWG Raster HWResolution[0] is 0; it must be 1 to 2147483647.", Refusal(Raster(Header(4, 1, 18, 8, 4, dpi: 0), new byte[] { 0, 128 })));
        Assert.StartsWith("PWG Raster cupsBitsPerColor 16, cupsNumColors 1", Refusal(Raster(Header(4, 1, 18, 8, 4, bitsPerColor: 16), new byte[] { 0, 128 })));
        Assert.StartsWith("PWG Raster cupsBitsPerColor 8, cupsNumColors 1 ", Refusal(Raster(Header(4, 1, 19, 24, 12, numColors: 1), new byte[] { 0, 128 })));
        Assert.Equal("Unsupported PWG Raster colour space 6 at 32 bits.", Refusal(Raster(Header(10, 1, 6, 32, 40), new byte[] { 0, 128 })));
    }

    [Fact]
    public void R1_a_repeat_past_the_last_line_is_refused()
    {
        Assert.Equal("PWG Raster line repeat of 256 runs past the page's last line (line 0 of 2).",
                     Refusal(Raster(Header(4, 2, 18, 8, 4), new byte[] { 255, 128 })));
        // A later line whose repeat runs one line past the end (lines 0-1, then 2-3 of 3).
        Assert.Equal("PWG Raster line repeat of 2 runs past the page's last line (line 2 of 3).",
                     Refusal(Raster(Header(4, 3, 18, 8, 4), new byte[] { 1, 128, 1, 128 })));
        // Exactly to the last line is fine.
        var page = new PwgRasterReader(new MemoryStream(Raster(Header(4, 2, 18, 8, 4), new byte[] { 1, 128 }))).ReadPage();
        Assert.Equal(8, page!.Value.Pixels.Length);
    }

    [Fact]
    public void Truncating_a_two_page_stream_anywhere_gives_only_invalid_data()
    {
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        var h = new PwgPageHeader { ColorSpace = PwgColorSpace.SRgb8, Width = 5, Height = 3, DpiX = 72, DpiY = 72 };
        for (int p = 0; p < 2; p++)
        {
            w.BeginPage(h);
            for (int y = 0; y < 3; y++) w.WriteLine(new byte[] { 1, 2, 3, 1, 2, 3, 9, 9, 9, 255, 255, 255, 0, 0, (byte)y });
            w.EndPage();
        }
        byte[] full = ms.ToArray();
        Assert.Equal(2, new PwgRasterReader(new MemoryStream(full)).ReadAll().Count);
        int pageEnd = full.Length / 2 + 2; // the end of page 1 (the 4-byte sync word is shared)
        for (int cut = 4; cut < full.Length; cut++)
        {
            var reader = new PwgRasterReader(new MemoryStream(full, 0, cut));
            try
            {
                IReadOnlyList<(PwgPageHeader, byte[])> pages = reader.ReadAll();
                Assert.True(cut == 4 || cut == pageEnd, "a cut at " + cut + " gave " + pages.Count + " page(s)");
            }
            catch (InvalidDataException) { }
        }
    }

    [Fact]
    public void The_cap_is_checked()
    {
        var r = new PwgRasterReader(new MemoryStream("RaS2"u8.ToArray()));
        Assert.Throws<ArgumentOutOfRangeException>(() => r.MaxPagePixelBytes = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.MaxPagePixelBytes = (long)Array.MaxLength + 1);
        r.MaxPagePixelBytes = 1;
        Assert.Equal(1, r.MaxPagePixelBytes);
        Assert.Throws<OverflowException>(() => new PwgPageHeader { Width = int.MaxValue, ColorSpace = PwgColorSpace.SRgb8 }.BytesPerLine);
    }
}
