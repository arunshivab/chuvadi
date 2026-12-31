using System.Net;
using System.Text;
using Chuvadi.Print.Ipp;

namespace Chuvadi.Print.Tests;

/// <summary>
/// 1.0.0 r14 (D-711, Audit B's re-check of r12): a printer's queue path goes into its URI in one form, its exact bytes
/// percent-encoded whether or not they are UTF-8, so a text path and a byte path never give the same URI.
/// </summary>
public class V1NeverAlterR14Tests
{
    private static byte[] A(string s) => Encoding.UTF8.GetBytes(s);

    private static byte[] RawName(params byte[][] labels)
    {
        var b = new List<byte>();
        foreach (byte[] l in labels) { b.Add((byte)l.Length); b.AddRange(l); }
        b.Add(0);
        return b.ToArray();
    }

    /// <summary>The URI of one printer whose TXT record holds "rp=" and then <paramref name="rp"/>'s bytes.</summary>
    private static DiscoveredPrinter WithQueue(byte[] rp)
    {
        byte[] entry = A("rp=").Concat(rp).ToArray();
        byte[] txt = new[] { (byte)entry.Length }.Concat(entry).ToArray();
        byte[] instance = RawName(A("Lab"), A("_ipp"), A("_tcp"), A("local"));
        var b = new DnsResponseBuilder();
        b.Record(RawName(A("_ipp"), A("_tcp"), A("local")), DnsMessage.TypePtr, instance);
        b.Record(instance, DnsMessage.TypeSrv, DnsResponseBuilder.Srv(631, DnsResponseBuilder.Name("lab.local")));
        b.Record(instance, DnsMessage.TypeTxt, txt);
        b.Record(DnsResponseBuilder.Name("lab.local"), DnsMessage.TypeA, new byte[] { 10, 0, 0, 8 });
        return Assert.Single(NetworkPrinterDiscovery.FromAnswers(new[] { b.Build() }, IPAddress.Loopback, new[] { "_ipp._tcp" }).Printers);
    }

    [Fact]
    public void The_text_q_percent_ff_and_the_bytes_q_ff_give_different_uris()
    {
        DiscoveredPrinter text = WithQueue(A("q%FF")), bytes = WithQueue(new byte[] { (byte)'q', 0xFF });
        Assert.Equal("q%FF", text.Txt["rp"]);                      // valid text: read as it is
        Assert.Empty(text.InvalidTextFields);
        Assert.Equal("ipp://10.0.0.8:631/q%25FF", text.Uri);      // r12 gave ipp://10.0.0.8:631/q%FF, the same as the bytes
        Assert.Equal("ipp://10.0.0.8:631/q%FF", bytes.Uri);
        Assert.NotEqual(text.Uri, bytes.Uri);
        Assert.Equal(text.Uri, text.ToSavedPrinter().Address);
    }

    [Theory]
    [InlineData("ipp/print", "/ipp/print")]                     // an ordinary queue: as before
    [InlineData("/printers/Lab_3", "/printers/Lab_3")]          // a leading "/" is not doubled
    [InlineData("a b", "/a%20b")]                               // r12 put the space in raw, which isn't a valid URI
    [InlineData("q?x#y", "/q%3Fx%23y")]                         // "?" and "#" would end the path
    [InlineData("Büro", "/B%C3%BCro")]                          // UTF-8 bytes, as RFC 3986 says
    public void A_text_queue_path_is_percent_encoded_the_same_way_as_bytes(string rp, string path)
    {
        DiscoveredPrinter p = WithQueue(A(rp));
        Assert.Equal("ipp://10.0.0.8:631" + path, p.Uri);
        Assert.True(Uri.TryCreate(p.Uri, UriKind.Absolute, out Uri? parsed));
        Assert.Equal("/" + rp.TrimStart('/'), Uri.UnescapeDataString(parsed!.AbsolutePath + parsed.Query + parsed.Fragment));
    }
}
