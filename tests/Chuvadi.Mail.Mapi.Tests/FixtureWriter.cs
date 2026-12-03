using System.Text;
using Chuvadi.Mail.Mapi.Tests.TestSupport;

namespace Chuvadi.Mail.Mapi.Tests;

/// <summary>
/// Writes the small fixture files other test projects use (the trim and NativeAOT smoke test, the manual tests) when
/// CHUVADI_WRITE_FIXTURES names a folder; otherwise checks that the committed copies are what the builders make.
/// Fictional content only (D-60).
/// </summary>
public class FixtureWriter
{
    /// <summary>
    /// The smoke fixture's RTF body: HTML encapsulated in code page 1251, "&lt;p&gt;Привет €&lt;/p&gt;" once de-encapsulated
    /// (the bold group is RTF-only formatting between \htmlrtf and \htmlrtf0, its text is not).
    /// </summary>
    internal const string SmokeRtf =
        "{\\rtf1\\ansi\\ansicpg1251\\fromhtml1 {\\*\\htmltag64 <p>}\\htmlrtf {\\b\\htmlrtf0 \\'cf\\'f0\\'e8\\'e2\\'e5\\'f2 \\u8364?\\htmlrtf }\\htmlrtf0 {\\*\\htmltag72 </p>}}";

    /// <summary>The [MS-OXRTFEX] 3.1 example RTF as the compressed RTF body of a .msg, for the manual tests.</summary>
    internal static byte[] SpecRtfMsg() =>
        new MsgBuilder()
            .Unicode(0x001A, "IPM.Note").Unicode(0x0037, "[MS-OXRTFEX] 3.1 example")
            .Binary(0x1009, LzfuEncoder.Compress(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "spec-oxrtfex-3.1.rtf"))))
            .ToArray();

    [Fact]
    public void Spec_rtf_fixture_matches_the_builder()
    {
        byte[] made = SpecRtfMsg();
        string? dir = Environment.GetEnvironmentVariable("CHUVADI_WRITE_FIXTURES");
        if (dir is not null)
            File.WriteAllBytes(Path.Combine(dir, "spec-oxrtfex-3.1.msg"), made);
        byte[] committed = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "spec-oxrtfex-3.1.msg"));
        Assert.Equal(made, committed);
    }

    internal static byte[] SmokeMsg()
    {
        var b = new MsgBuilder()
            .Unicode(0x001A, "IPM.Note").Int32(0x3FFD, 932).Unicode(0x0037, "会議の件 / சுவடி")
            .Unicode(0x0C1A, "Asha Example").Unicode(0x0C1F, "asha@example.org").Unicode(0x0C1E, "SMTP")
            .Unicode(0x1000, "Plain body.")
            .Binary(0x1009, LzfuEncoder.Compress(Encoding.ASCII.GetBytes(SmokeRtf)));
        var a = new MsgBuilder.Attachment();
        a.Props.Int32(0x3705, 1).Unicode(0x3707, "note.txt").Binary(0x3701, Encoding.ASCII.GetBytes("payload"));
        b.Attachments.Add(a);
        return b.ToArray();
    }

    [Fact]
    public void Smoke_fixture_matches_the_builder()
    {
        byte[] made = SmokeMsg();
        string? dir = Environment.GetEnvironmentVariable("CHUVADI_WRITE_FIXTURES");
        if (dir is not null)
            File.WriteAllBytes(Path.Combine(dir, "smoke.msg"), made);
        byte[] committed = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "smoke.msg"));
        Assert.Equal(made, committed);
    }
}
