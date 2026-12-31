using System.Buffers.Binary;
using System.Net;
using System.Text;
using Chuvadi.Print.Ipp;
using Chuvadi.Print.ManualTests;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r10 (D-663, Audit B's re-check of r9): the gaps beside P3 and P4. The PWG Raster reader caps ReadAll's total,
/// keeps header text byte for byte and refuses header numbers that would wrap; IPP booleans and dateTimes keep their
/// bytes; DNS-SD discovery and the spool envelope never replace bytes with U+FFFD.
/// </summary>
public class V1NeverAlterR10Tests
{
    // ------------------------------------------------------------------ finding 1: ReadAll's total

    private static byte[] WhitePages(int pages, int width, int height)
    {
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        var white = new byte[width];
        Array.Fill(white, (byte)0xFF);
        for (int p = 0; p < pages; p++)
        {
            w.BeginPage(new PwgPageHeader { ColorSpace = PwgColorSpace.SGray8, Width = width, Height = height });
            for (int y = 0; y < height; y++) w.WriteLine(white);
            w.EndPage();
        }
        return ms.ToArray();
    }

    [Fact]
    public void ReadAll_stops_at_its_total_before_allocating_the_page_past_it()
    {
        byte[] stream = WhitePages(10, 1024, 1024); // ten 1 MiB pages in a few kilobytes
        Assert.InRange(stream.Length, 1, 100_000);
        var reader = new PwgRasterReader(new MemoryStream(stream)) { MaxTotalPixelBytes = 4L << 20 };
        long before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<InvalidDataException>(() => reader.ReadAll());
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("PWG Raster pages need more than 4194304 bytes together; ReadAll stops at that limit (MaxTotalPixelBytes)."
                     + " Read page by page with ReadPage to keep less.", ex.Message);
        Assert.InRange(allocated, 0, (4L << 20) + (512L << 10)); // four pages, not five, not ten
        // The page that would pass the total is the one refused: five pages under a total of four.
        Assert.Throws<InvalidDataException>(() => new PwgRasterReader(new MemoryStream(WhitePages(5, 1024, 1024))) { MaxTotalPixelBytes = 4L << 20 }.ReadAll());
        // Exactly at the total is fine, and ReadPage keeps nothing, so it reads every page.
        Assert.Equal(4, new PwgRasterReader(new MemoryStream(WhitePages(4, 1024, 1024))) { MaxTotalPixelBytes = 4L << 20 }.ReadAll().Count);
        var paged = new PwgRasterReader(new MemoryStream(stream)) { MaxTotalPixelBytes = 4L << 20 };
        int n = 0;
        while (paged.ReadPage() is not null) n++;
        Assert.Equal(10, n);
    }

    [Fact]
    public void The_total_has_a_default_and_is_checked()
    {
        var r = new PwgRasterReader(new MemoryStream("RaS2"u8.ToArray()));
        Assert.Equal(2L << 30, r.MaxTotalPixelBytes);
        Assert.Equal(2L << 30, PwgRasterReader.DefaultMaxTotalPixelBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => r.MaxTotalPixelBytes = 0);
        r.MaxTotalPixelBytes = long.MaxValue;
        Assert.Equal(long.MaxValue, r.MaxTotalPixelBytes);
    }

    // ------------------------------------------------------------------ findings 2 and 3: the PWG header

    /// <summary>One 4 x 1 grey page whose header is written by Print, then <paramref name="patch"/>ed.</summary>
    private static byte[] Patched(Action<byte[]> patch, PwgPageHeader? header = null)
    {
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        w.BeginPage(header ?? new PwgPageHeader { ColorSpace = PwgColorSpace.SGray8, Width = 4, Height = 1 });
        w.WriteLine(new byte[] { 1, 2, 3, 4 });
        w.EndPage();
        byte[] b = ms.ToArray();
        byte[] h = b.AsSpan(4, PwgPageHeader.Size).ToArray();
        patch(h);
        h.CopyTo(b, 4);
        return b;
    }

    private static PwgPageHeader ReadHeader(byte[] stream) => new PwgRasterReader(new MemoryStream(stream)).ReadPage()!.Value.Header;

    [Fact]
    public void Header_text_that_isnt_ascii_is_kept_as_bytes_named_and_written_back_exactly()
    {
        byte[] glossy = Encoding.UTF8.GetBytes("glossy-é");       // 67 6C 6F 73 73 79 2D C3 A9
        byte[] stream = Patched(h => glossy.CopyTo(h, 128));
        PwgPageHeader read = ReadHeader(stream);
        Assert.Null(read.MediaType);
        Assert.Equal(glossy, read.MediaTypeBytes.ToArray());
        Assert.Equal(new[] { "MediaType" }, read.InvalidTextFields);
        Assert.Equal(string.Empty, read.PageSizeName);           // valid fields read as before
        // A header read this way is written back with the same bytes.
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        w.BeginPage(read);
        w.WriteLine(new byte[] { 1, 2, 3, 4 });
        w.EndPage();
        Assert.Equal(stream, ms.ToArray());
        // ASCII text reads as before, with its bytes and no flag.
        PwgPageHeader plain = ReadHeader(Patched(_ => { }, new PwgPageHeader { ColorSpace = PwgColorSpace.SGray8, Width = 4, Height = 1, MediaType = "stationery", PageSizeName = "iso_a4_210x297mm" }));
        Assert.Equal(("stationery", "iso_a4_210x297mm"), (plain.MediaType, plain.PageSizeName));
        Assert.Equal(Encoding.ASCII.GetBytes("stationery"), plain.MediaTypeBytes.ToArray());
        Assert.Empty(plain.InvalidTextFields);
    }

    [Theory]
    [InlineData("glossy-é", "A PWG Raster MediaType is US-ASCII; character U+00E9 at index 7 isn't. (Parameter 'MediaType')")]
    [InlineData("a\0b", "A PWG Raster MediaType can't hold a NUL: it ends the field. (Parameter 'MediaType')")]
    public void Header_text_the_field_cant_carry_is_refused_when_written(string mediaType, string message)
    {
        var w = new PwgRasterWriter(new MemoryStream());
        var ex = Assert.Throws<ArgumentException>(() => w.BeginPage(new PwgPageHeader { Width = 4, Height = 1, MediaType = mediaType }));
        Assert.Equal(message, ex.Message);
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(new PwgPageHeader { Width = 4, Height = 1, PageSizeName = "கொம்பு" }));
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(new PwgPageHeader { Width = 4, Height = 1, PageSizeName = new string('a', 64) }));
    }

    [Theory]
    [InlineData(340, 0xFFFFFFFFu, "PWG Raster NumCopies is 4294967295; it must be 0 to 2147483647.")]
    [InlineData(452, 0x80000000u, "PWG Raster TotalPageCount is 2147483648; it must be 0 to 2147483647.")]
    [InlineData(352, 0x80000000u, "PWG Raster PageSize[0] is 2147483648; it must be 0 to 2147483647.")]
    [InlineData(356, 0xFFFFFFFEu, "PWG Raster PageSize[1] is 4294967294; it must be 0 to 2147483647.")]
    [InlineData(484, 0x80000005u, "PWG Raster PrintQuality is 2147483653; it must be 0 to 2147483647.")]
    [InlineData(272, 2u, "PWG Raster Duplex is 2; it must be 0 or 1.")]
    [InlineData(368, 0xFFFFFFFFu, "PWG Raster Tumble is 4294967295; it must be 0 or 1.")]
    public void Header_numbers_that_would_wrap_are_refused_when_read(int offset, uint value, string message)
    {
        byte[] stream = Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), value));
        Assert.Equal(message, Assert.Throws<InvalidDataException>(() => ReadHeader(stream)).Message);
        // The largest value that fits still reads.
        if (offset is not (272 or 368))
            Assert.Equal(int.MaxValue, offset switch
            {
                340 => ReadHeader(Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), int.MaxValue))).NumCopies,
                452 => ReadHeader(Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), int.MaxValue))).TotalPageCount,
                352 => ReadHeader(Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), int.MaxValue))).PageWidthPoints,
                356 => ReadHeader(Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), int.MaxValue))).PageHeightPoints,
                _ => ReadHeader(Patched(h => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), int.MaxValue))).PrintQuality
            });
    }

    [Fact]
    public void Header_numbers_that_would_wrap_are_refused_when_written()
    {
        PwgPageHeader H(int copies = 1, int total = 0, int width = 0, int quality = 0, int dpi = 300)
            => new() { Width = 4, Height = 1, NumCopies = copies, TotalPageCount = total, PageWidthPoints = width, PrintQuality = quality, DpiX = dpi };
        Assert.Equal("A PWG Raster NumCopies can't be negative (-1).", Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(H(copies: -1))).Message);
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(H(total: int.MinValue)));
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(H(width: -5)));
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(H(quality: -3)));
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(H(dpi: 0)));
        new PwgRasterWriter(new MemoryStream()).BeginPage(H(copies: 0, total: int.MaxValue, width: 595, quality: 5)); // in range
    }

    // ------------------------------------------------------------------ finding 4: IPP booleans and dateTimes

    private static byte[] Message(byte tag, string name, byte[] value)
    {
        var ms = new MemoryStream();
        void B(byte x) => ms.WriteByte(x);
        void S(int v) { var t = new byte[2]; BinaryPrimitives.WriteInt16BigEndian(t, (short)v); ms.Write(t); }
        void Attr(byte t, string n, byte[] v) { B(t); var nb = Encoding.ASCII.GetBytes(n); S(nb.Length); ms.Write(nb); S(v.Length); ms.Write(v); }
        B(2); B(0); S(0x000B); ms.Write(new byte[] { 0, 0, 0, 1 });
        B(0x01);
        Attr(0x47, "attributes-charset", Encoding.ASCII.GetBytes("utf-8"));
        Attr(0x48, "attributes-natural-language", Encoding.ASCII.GetBytes("en"));
        B(0x04);
        Attr(tag, name, value);
        B(0x03);
        return ms.ToArray();
    }

    private static IppValue Read(byte[] wire, string name) => IppMessage.Parse(wire).Group(IppTag.PrinterAttributes)![name]!.Value;

    [Theory]
    [InlineData((byte)0x02)]
    [InlineData((byte)0xFF)]
    public void A_boolean_other_than_0_or_1_is_kept_flagged_and_written_back(byte b)
    {
        byte[] wire = Message(0x22, "color-supported", new[] { b });
        IppMessage m = IppMessage.Parse(wire);
        IppValue v = m.Group(IppTag.PrinterAttributes)!["color-supported"]!.Value;
        Assert.False(v.IsWellFormed);
        Assert.True(v.IsValidText);                          // not text
        Assert.Equal(new[] { b }, Assert.IsType<byte[]>(v.Value));
        Assert.Equal(new[] { b }, v.GetBytes());
        Assert.Throws<InvalidOperationException>(() => v.AsBoolean());
        Assert.Equal(wire, m.ToArray());
        Assert.Equal(new[] { "color-supported" }, m.Group(IppTag.PrinterAttributes)!.MalformedAttributes());
        Assert.Empty(m.Group(IppTag.PrinterAttributes)!.InvalidTextAttributes());
        // Refused only when asked: RejectMalformedValues, not RejectInvalidText.
        Assert.Contains("'color-supported': the Boolean value at byte", Assert.Throws<IppFormatException>(
            () => IppMessage.Parse(wire, new IppReadOptions { RejectMalformedValues = true }, out _)).Message);
        IppMessage.Parse(wire, new IppReadOptions { RejectInvalidText = true }, out _);
        // 0 and 1 read as before.
        Assert.True(Read(Message(0x22, "color-supported", new byte[] { 1 }), "color-supported").AsBoolean());
        Assert.False(Read(Message(0x22, "color-supported", new byte[] { 0 }), "color-supported").AsBoolean());
    }

    private static byte[] Date(int year, int month, int day, int hour, int minute, int second, int deci, char direction, int oh, int om)
        => new[] { (byte)(year >> 8), (byte)year, (byte)month, (byte)day, (byte)hour, (byte)minute, (byte)second, (byte)deci, (byte)direction, (byte)oh, (byte)om };

    [Fact]
    public void A_date_time_keeps_its_bytes_so_minus_zero_stays_minus()
    {
        byte[] minusZero = Date(2026, 12, 22, 6, 5, 0, 3, '-', 0, 0);
        byte[] wire = Message(0x31, "printer-current-time", minusZero);
        IppMessage m = IppMessage.Parse(wire);
        Assert.Equal(wire, m.ToArray()); // "-" stays "-"
        IppValue v = m.Group(IppTag.PrinterAttributes)!["printer-current-time"]!.Value;
        Assert.True(v.IsWellFormed);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 6, 5, 0, 300, TimeSpan.Zero), v.AsDateTime());
        Assert.Equal(minusZero, v.GetBytes());
        // The bytes decide equality: "-00:00" and "+00:00" are different values.
        IppValue plus = Read(Message(0x31, "printer-current-time", Date(2026, 12, 22, 6, 5, 0, 3, '+', 0, 0)), "printer-current-time");
        Assert.NotEqual(v, plus);
        Assert.Equal(plus, IppValue.DateTime(new DateTimeOffset(2026, 12, 22, 6, 5, 0, 300, TimeSpan.Zero)));
        Assert.Equal(plus.GetHashCode(), IppValue.DateTime(new DateTimeOffset(2026, 12, 22, 6, 5, 0, 300, TimeSpan.Zero)).GetHashCode());
        Assert.Equal(new byte[] { 0x07, 0xEA, 12, 22, 6, 5, 0, 3, (byte)'+', 5, 30 },
                     IppValue.DateTime(new DateTimeOffset(2026, 12, 22, 6, 5, 0, 300, TimeSpan.FromMinutes(330))).GetBytes());
    }

    [Fact]
    public void A_leap_second_is_valid_and_reads_as_the_next_instant()
    {
        byte[] leap = Date(2016, 12, 31, 23, 59, 60, 0, '+', 0, 0);
        byte[] wire = Message(0x31, "printer-current-time", leap);
        IppMessage m = IppMessage.Parse(wire, new IppReadOptions { RejectMalformedValues = true }, out _);
        IppValue v = m.Group(IppTag.PrinterAttributes)!["printer-current-time"]!.Value;
        Assert.True(v.IsWellFormed);
        Assert.Equal(new DateTimeOffset(2017, 1, 1, 0, 0, 0, TimeSpan.Zero), v.AsDateTime());
        Assert.Equal(leap, v.GetBytes());
        Assert.Equal(wire, m.ToArray());
    }

    [Theory]
    [InlineData('?', 1, 1, 0)]    // no direction (a real date)
    [InlineData('-', 2, 31, 0)]   // 31 February
    [InlineData('+', 13, 1, 0)]   // month 13
    [InlineData('+', 1, 1, 15)]   // offset of 15 hours
    public void A_date_time_out_of_range_is_kept_and_flagged_not_refused(char direction, int month, int day, int offsetHours)
    {
        byte[] bad = Date(2026, month, day, 10, 0, 0, 0, direction, offsetHours, 0);
        byte[] wire = Message(0x31, "printer-current-time", bad);
        IppMessage m = IppMessage.Parse(wire);
        IppValue v = m.Group(IppTag.PrinterAttributes)!["printer-current-time"]!.Value;
        Assert.False(v.IsWellFormed);
        Assert.Equal(bad, Assert.IsType<byte[]>(v.Value));
        Assert.Equal(wire, m.ToArray());
        Assert.Throws<IppFormatException>(() => IppMessage.Parse(wire, new IppReadOptions { RejectMalformedValues = true }, out _));
    }

    [Fact]
    public void Booleans_and_date_times_can_be_built_from_exact_bytes_and_raw_is_for_uninterpreted_tags_only()
    {
        Assert.False(IppValue.FromBytes(IppTag.Boolean, new byte[] { 7 }).IsWellFormed);
        Assert.True(IppValue.FromBytes(IppTag.Boolean, new byte[] { 1 }).AsBoolean());
        Assert.Equal(IppValue.Boolean(true), IppValue.FromBytes(IppTag.Boolean, new byte[] { 1 }));
        Assert.Throws<ArgumentException>(() => IppValue.FromBytes(IppTag.Boolean, new byte[] { 1, 0 }));
        Assert.Throws<ArgumentException>(() => IppValue.FromBytes(IppTag.DateTime, new byte[10]));
        Assert.Equal(new byte[] { 0 }, IppValue.Boolean(false).GetBytes());
        Assert.Throws<InvalidOperationException>(() => IppValue.Integer(1).GetBytes());
        var raw = Assert.Throws<ArgumentException>(() => IppValue.Raw(IppTag.Keyword, new byte[] { 0x61 }));
        Assert.Contains("FromBytes", raw.Message);
        Assert.Throws<ArgumentException>(() => IppValue.Raw(IppTag.Boolean, new byte[] { 1 }));
        Assert.Throws<ArgumentException>(() => IppValue.Raw(IppTag.NoValue, Array.Empty<byte>()));
        Assert.Equal(new byte[] { 9 }, IppValue.Raw((IppTag)0x4B, new byte[] { 9 }).AsBytes());
        // A stray endCollection outside a collection is still read raw, as before (no crash).
        byte[] stray = Message(0x37, "odd", Array.Empty<byte>());
        Assert.Equal(stray, IppMessage.Parse(stray).ToArray());
    }

    [Fact]
    public void Printer_capabilities_name_malformed_values_and_leave_them_out()
    {
        var g = new IppAttributeGroup(IppTag.PrinterAttributes);
        g.Add("printer-is-accepting-jobs", IppValue.FromBytes(IppTag.Boolean, new byte[] { 0 }));
        var caps = new IppPrinterCapabilities(g);
        Assert.False(caps.IsAcceptingJobs);
        Assert.Empty(caps.MalformedAttributes);
        var bad = new IppAttributeGroup(IppTag.PrinterAttributes);
        bad.Add("printer-is-accepting-jobs", IppValue.FromBytes(IppTag.Boolean, new byte[] { 2 }));
        bad.Add("printer-info", IppValue.FromBytes(IppTag.TextWithoutLanguage, new byte[] { 0xFF }));
        var badCaps = new IppPrinterCapabilities(bad);
        Assert.True(badCaps.IsAcceptingJobs); // as if not sent: the default
        Assert.Equal(new[] { "printer-is-accepting-jobs", "printer-info" }, badCaps.MalformedAttributes);
        Assert.Equal(new[] { "printer-info" }, badCaps.InvalidTextAttributes);
    }

    [Fact]
    public void A_job_name_with_a_lone_surrogate_fails_the_job_rather_than_sending_U_FFFD()
    {
        using var printer = new FakeIppPrinter(a => a.Set("document-format-supported", IppValue.MimeMediaType("application/pdf")));
        using var target = new IppDocumentTarget(printer.Uri);
        PrintResult r = new PrintJob(Encoding.ASCII.GetBytes("%PDF-1.7\n%%EOF\n")).WithTitle("Report \uD800 3").SubmitTo(target);
        Assert.Equal(PrintJobStatus.Failed, r.Status);
        Assert.Contains("lone surrogate", r.Error);
        Assert.Empty(printer.PrintJobs);
    }

    // ------------------------------------------------------------------ DNS-SD discovery

    private static byte[] RawName(params byte[][] labels)
    {
        var b = new List<byte>();
        foreach (byte[] l in labels) { b.Add((byte)l.Length); b.AddRange(l); }
        b.Add(0);
        return b.ToArray();
    }

    private static byte[] A(string s) => Encoding.UTF8.GetBytes(s);

    private static byte[] TxtRaw(params byte[][] items)
    {
        var b = new List<byte>();
        foreach (byte[] i in items) { b.Add((byte)i.Length); b.AddRange(i); }
        return b.ToArray();
    }

    [Fact]
    public void An_instance_name_that_isnt_utf8_is_kept_in_presentation_form_and_two_such_names_stay_two()
    {
        byte[] e9 = RawName(new byte[] { 0x57, 0x61, 0x72, 0x64, 0xE9 }, A("_ipp"), A("_tcp"), A("local"));
        byte[] e8 = RawName(new byte[] { 0x57, 0x61, 0x72, 0x64, 0xE8 }, A("_ipp"), A("_tcp"), A("local"));
        byte[] answer = new DnsResponseBuilder()
            .Record(RawName(A("_ipp"), A("_tcp"), A("local")), DnsMessage.TypePtr, e9)
            .Record(RawName(A("_ipp"), A("_tcp"), A("local")), DnsMessage.TypePtr, e8)
            .Record(e9, DnsMessage.TypeSrv, DnsResponseBuilder.Srv(631, DnsResponseBuilder.Name("ward.local")))
            .Build();
        var (printers, followUp) = NetworkPrinterDiscovery.FromAnswers(new[] { answer }, IPAddress.Loopback, new[] { "_ipp._tcp" });
        Assert.Equal(new[] { "Ward\\232", "Ward\\233" }, printers.Select(p => p.InstanceName).ToArray());
        Assert.All(printers, p => Assert.Equal(new[] { "instance name" }, p.InvalidTextFields));
        // The follow-up question for the second printer names its exact bytes.
        (string name, ushort type) = Assert.Single(followUp, q => q.Type == DnsMessage.TypeSrv);
        byte[] query = DnsMessage.Query(new[] { (name, type) });
        Assert.Equal(e8, query.AsSpan(12, e8.Length).ToArray());
    }

    [Fact]
    public void A_txt_value_that_isnt_utf8_is_left_out_of_the_text_kept_as_bytes_and_named()
    {
        byte[] instance = DnsResponseBuilder.Name("Ward 3._ipp._tcp.local");
        byte[] note = { (byte)'n', (byte)'o', (byte)'t', (byte)'e', (byte)'=', 0x57, 0xFF };
        byte[] answer = new DnsResponseBuilder()
            .Record(DnsResponseBuilder.Name("_ipp._tcp.local"), DnsMessage.TypePtr, instance)
            .Record(instance, DnsMessage.TypeTxt, TxtRaw(A("rp=ipp/print"), note, A("ty=கொம்பு Laser")))
            .Build();
        DiscoveredPrinter p = Assert.Single(NetworkPrinterDiscovery.FromAnswers(new[] { answer }, IPAddress.Loopback, new[] { "_ipp._tcp" }).Printers);
        Assert.Equal("Ward 3", p.InstanceName);
        Assert.False(p.Txt.ContainsKey("note"));
        Assert.Null(p.Location);
        Assert.Equal(new byte[] { 0x57, 0xFF }, p.TxtBytes["note"].ToArray());
        Assert.Equal("கொம்பு Laser", p.MakeAndModel);
        Assert.Equal(A("கொம்பு Laser"), p.TxtBytes["ty"].ToArray());
        Assert.Equal(new[] { "TXT note" }, p.InvalidTextFields);
    }

    [Fact]
    public void Presentation_form_names_write_back_to_their_bytes_and_a_lone_surrogate_is_refused()
    {
        byte[] q = DnsMessage.Query(new[] { ("a\\.b\\\\c\\233._ipp._tcp.local", DnsMessage.TypeSrv) });
        Assert.Equal(RawName(new byte[] { (byte)'a', (byte)'.', (byte)'b', (byte)'\\', (byte)'c', 233 }, A("_ipp"), A("_tcp"), A("local")),
                     q.AsSpan(12, q.Length - 16).ToArray());
        Assert.Throws<ArgumentException>(() => DnsMessage.Query(new[] { ("x\uD800._ipp._tcp.local", DnsMessage.TypeSrv) }));
        Assert.Throws<ArgumentException>(() => DnsMessage.Query(new[] { ("x\\256._ipp._tcp.local", DnsMessage.TypeSrv) }));
    }

    // ------------------------------------------------------------------ the spool envelope

    [Fact]
    public void A_spool_envelope_with_a_lone_surrogate_is_refused_not_written_with_U_FFFD()
    {
        var envelope = new SpoolEnvelope(new byte[] { 1, 2, 3 }, new PrintSettings()) { DocumentTitle = "Report \uD800" };
        var ex = Assert.Throws<InvalidOperationException>(() => envelope.ToArray());
        Assert.Equal("The spool envelope's DocumentTitle holds a lone surrogate (U+D800 at index 7); UTF-8 can't carry it, so it is"
                     + " refused rather than written as U+FFFD.", ex.Message);
        Assert.Throws<InvalidOperationException>(() => new SpoolEnvelope(new byte[] { 1 }, new PrintSettings()) { UserName = "\uDC00x" }.ToArray());
        // A valid surrogate pair and Tamil travel as before.
        var ok = new SpoolEnvelope(new byte[] { 1 }, new PrintSettings()) { DocumentTitle = "கொம்பு \U0001F5A8", UserName = "அருண்" };
        SpoolEnvelope back = SpoolEnvelope.FromArray(ok.ToArray());
        Assert.Equal(("கொம்பு \U0001F5A8", "அருண்"), (back.DocumentTitle, back.UserName));
    }

    [Fact]
    public void A_spool_envelope_whose_text_isnt_utf8_is_corrupt_not_read_with_U_FFFD()
    {
        byte[] bytes = new SpoolEnvelope(new byte[] { 1, 2, 3 }, new PrintSettings()) { DocumentTitle = "TitleQ" }.ToArray();
        int at = bytes.AsSpan().IndexOf("TitleQ"u8);
        Assert.True(at > 14);
        bytes[at + 5] = 0xFF;                                              // the title's last byte: not UTF-8
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(6), Crc32.Compute(bytes.AsSpan(14))); // a valid checksum
        var ex = Assert.Throws<InvalidDataException>(() => SpoolEnvelope.FromArray(bytes));
        Assert.Equal("Corrupt spool envelope body.", ex.Message);
    }
}
