using System.Buffers.Binary;
using System.Net;
using System.Text;
using Chuvadi.Print.Ipp;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r12 (D-691, Audit B's re-check of r10): out-of-band values that carry data are kept and flagged; a dateTime
/// finer than a tenth of a second is refused; discovery shows every name in one form, keeps a queue path's exact bytes
/// and matches names without case for A-Z only; a 64-byte PWG text field with no NUL is flagged and written back.
/// </summary>
public class V1NeverAlterR12Tests
{
    // ------------------------------------------------------------------ finding 2: out-of-band values with data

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

    [Theory]
    [InlineData((byte)0x13, new byte[] { 1, 2, 3 })]   // no-value
    [InlineData((byte)0x12, new byte[] { 9, 9 })]      // unknown
    [InlineData((byte)0x10, new byte[] { 0x7F })]      // unsupported
    public void An_out_of_band_value_carrying_data_keeps_it_and_is_flagged(byte tag, byte[] data)
    {
        byte[] wire = Message(tag, "printer-info", data);
        IppMessage m = IppMessage.Parse(wire);
        IppValue v = m.Group(IppTag.PrinterAttributes)!["printer-info"]!.Value;
        Assert.True(v.IsOutOfBand);
        Assert.False(v.IsWellFormed);
        Assert.Equal(data, Assert.IsType<byte[]>(v.Value));
        Assert.Equal(wire, m.ToArray());                                     // the data goes back, not 0 bytes
        Assert.Equal(new[] { "printer-info" }, m.Group(IppTag.PrinterAttributes)!.MalformedAttributes());
        Assert.Throws<IppFormatException>(() => IppMessage.Parse(wire, new IppReadOptions { RejectMalformedValues = true }, out _));
        IppMessage.Parse(wire, new IppReadOptions { RejectInvalidText = true }, out _);
        // An empty out-of-band value reads as before.
        IppValue empty = Read(Message(tag, "printer-info", Array.Empty<byte>()));
        Assert.True(empty.IsWellFormed);
        Assert.Null(empty.Value);
    }

    private static IppValue Read(byte[] wire) => IppMessage.Parse(wire).Group(IppTag.PrinterAttributes)!["printer-info"]!.Value;

    // ------------------------------------------------------------------ finding 3: dateTime precision

    [Fact]
    public void A_date_time_finer_than_a_tenth_of_a_second_is_refused_not_cut()
    {
        var ex = Assert.Throws<ArgumentException>(() => IppValue.DateTime(new DateTimeOffset(2026, 12, 22, 10, 0, 0, 123, TimeSpan.Zero)));
        Assert.StartsWith("An IPP dateTime carries tenths of a second; 10:00:00.1230000 has 230000 ticks below that. Round it first.", ex.Message);
        Assert.Throws<ArgumentException>(() => IppValue.DateTime(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero).AddTicks(1)));
        var tenth = new DateTimeOffset(2026, 12, 22, 10, 0, 0, 100, TimeSpan.Zero);
        IppValue v = IppValue.DateTime(tenth);
        var m = new IppMessage(0x000B, 1);
        m.AddGroup(IppTag.PrinterAttributes).Add("printer-current-time", v);
        Assert.Equal(tenth, IppMessage.Parse(m.ToArray()).Group(IppTag.PrinterAttributes)!["printer-current-time"]!.Value.AsDateTime());
    }

    // ------------------------------------------------------------------ findings 4, 5 and 6: discovery

    private static byte[] RawName(params byte[][] labels)
    {
        var b = new List<byte>();
        foreach (byte[] l in labels) { b.Add((byte)l.Length); b.AddRange(l); }
        b.Add(0);
        return b.ToArray();
    }

    private static byte[] A(string s) => Encoding.UTF8.GetBytes(s);

    private static IReadOnlyList<DiscoveredPrinter> Browse(params (byte[] Instance, byte[]? Txt)[] printers)
    {
        var b = new DnsResponseBuilder();
        foreach ((byte[] instance, byte[]? txt) in printers)
        {
            b.Record(RawName(A("_ipp"), A("_tcp"), A("local")), DnsMessage.TypePtr, instance);
            b.Record(instance, DnsMessage.TypeSrv, DnsResponseBuilder.Srv(631, DnsResponseBuilder.Name("lab.local")));
            if (txt is not null) b.Record(instance, DnsMessage.TypeTxt, txt);
        }
        b.Record(DnsResponseBuilder.Name("lab.local"), DnsMessage.TypeA, new byte[] { 10, 0, 0, 8 });
        return NetworkPrinterDiscovery.FromAnswers(new[] { b.Build() }, IPAddress.Loopback, new[] { "_ipp._tcp" }).Printers;
    }

    private static byte[] Instance(byte[] label) => RawName(label, A("_ipp"), A("_tcp"), A("local"));

    [Fact]
    public void A_name_holding_the_text_of_an_escape_never_looks_like_one_holding_the_byte()
    {
        IReadOnlyList<DiscoveredPrinter> found = Browse((Instance(A("\\255X")), null), (Instance(new byte[] { 0xFF, (byte)'X' }), null));
        Assert.Equal(2, found.Count);
        DiscoveredPrinter text = found.Single(p => p.InvalidTextFields.Count == 0);
        DiscoveredPrinter bytes = found.Single(p => p.InvalidTextFields.Count == 1);
        Assert.Equal("\\\\255X", text.InstanceName);    // the backslash, doubled: one form for every name
        Assert.Equal("\\255X", bytes.InstanceName);     // the byte 255
        Assert.NotEqual(text.InstanceName, bytes.InstanceName);
        // A name with no backslash and valid UTF-8 shows as it is.
        Assert.Equal("Ward 3 கொம்பு", Assert.Single(Browse((Instance(A("Ward 3 கொம்பு")), null))).InstanceName);
    }

    [Fact]
    public void A_queue_path_that_isnt_utf8_keeps_its_bytes_in_the_uri()
    {
        byte[] txt = new byte[] { 6, (byte)'r', (byte)'p', (byte)'=', (byte)'q', 0xFF, (byte)'/' };
        DiscoveredPrinter p = Assert.Single(Browse((Instance(A("Lab")), txt)));
        Assert.Equal(new[] { "TXT rp" }, p.InvalidTextFields);
        Assert.Equal("ipp://10.0.0.8:631/q%FF/", p.Uri);   // the advertised queue, not "/"
        Assert.Equal(p.Uri, p.ToSavedPrinter().Address);
        // A text rp is as before.
        byte[] plain = new byte[] { 12 }.Concat(A("rp=ipp/print")).ToArray();
        Assert.Equal("ipp://10.0.0.8:631/ipp/print", Assert.Single(Browse((Instance(A("Lab")), plain))).Uri);
    }

    [Fact]
    public void Names_differing_only_in_non_ascii_case_stay_two_printers()
    {
        Assert.Equal(new[] { "CAFÉ", "Café" }, Browse((Instance(A("Café")), null), (Instance(A("CAFÉ")), null)).Select(p => p.InstanceName).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Single(Browse((Instance(A("Lab")), null), (Instance(A("LAB")), null)));   // A-Z case is one name, as DNS says
        // TXT keys too: "TY" is "ty", and in "ÉTAT" only the A-Z letters are lowered.
        byte[] txt = new byte[] { 8 }.Concat(A("TY=Laser")).Concat(new byte[] { 7 }).Concat(A("ÉTAT=1")).ToArray();
        DiscoveredPrinter p = Assert.Single(Browse((Instance(A("Lab")), txt)));
        Assert.Equal("Laser", p.MakeAndModel);
        Assert.True(p.Txt.ContainsKey("État"));      // only A-Z are lowered: the É keeps its case
        Assert.False(p.Txt.ContainsKey("état"));
    }

    // ------------------------------------------------------------------ finding 7: a 64-byte PWG text field

    private static byte[] Patched(Action<byte[]> patch)
    {
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        w.BeginPage(new PwgPageHeader { ColorSpace = PwgColorSpace.SGray8, Width = 4, Height = 1 });
        w.WriteLine(new byte[] { 1, 2, 3, 4 });
        w.EndPage();
        byte[] b = ms.ToArray();
        byte[] h = b.AsSpan(4, PwgPageHeader.Size).ToArray();
        patch(h);
        h.CopyTo(b, 4);
        return b;
    }

    [Theory]
    [InlineData((byte)'a')]
    [InlineData((byte)0xE9)]
    public void A_64_byte_text_field_with_no_nul_is_flagged_and_written_back_exactly(byte fill)
    {
        byte[] stream = Patched(h => h.AsSpan(128, 64).Fill(fill));
        PwgPageHeader read = new PwgRasterReader(new MemoryStream(stream)).ReadPage()!.Value.Header;
        Assert.Null(read.MediaType);
        Assert.Equal(64, read.MediaTypeBytes.Length);
        Assert.Equal(new[] { "MediaType" }, read.InvalidTextFields);
        var ms = new MemoryStream();
        var w = new PwgRasterWriter(ms);
        w.BeginPage(read);
        w.WriteLine(new byte[] { 1, 2, 3, 4 });
        w.EndPage();
        Assert.Equal(stream, ms.ToArray());
        // Built in code, a string still has room for its NUL: 63 characters at most.
        Assert.Throws<ArgumentException>(() => new PwgRasterWriter(new MemoryStream()).BeginPage(new PwgPageHeader { Width = 4, Height = 1, MediaType = new string('a', 64) }));
    }
}
