using System;
using System.IO;
using System.Text;
using Chuvadi.Mail.Mapi;

// Chuvadi.Mail.Mapi in the trim and NativeAOT smoke app: a .msg read through the shared compound-file reader (subject in
// code page 932 territory, the plain body, the compressed-RTF body and the HTML it encapsulates in code page 1251, one attachment) and a TNEF stream built here (an
// 8-bit subject in code page 932 and an attachment), plus the safe-default limits. The .msg is the unit tests' fixture,
// embedded as a resource. Nothing touches the disk or the network.
internal static class MailMapiChecks
{
    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Mail.Mapi: " + what);
    }

    public static string Run()
    {
        byte[] msgBytes;
        using (Stream s = typeof(MailMapiChecks).Assembly.GetManifestResourceStream("smoke.msg")
                          ?? throw new InvalidOperationException("Mail.Mapi: the smoke.msg resource is missing"))
        using (var ms = new MemoryStream())
        {
            s.CopyTo(ms);
            msgBytes = ms.ToArray();
        }

        Require(MapiMessage.IsMsg(msgBytes), "IsMsg");
        using (var msg = MapiMessage.Open(msgBytes))
        {
            Require(msg.Format == MapiFileFormat.Msg, "msg format");
            Require(msg.Subject == "会議の件 / சுவடி", "msg subject");
            Require(msg.GetTextBody() == "Plain body.", "msg text body");
            Require(Encoding.ASCII.GetString(msg.GetRtfBody()!) == "{\\rtf1\\ansi\\ansicpg1251\\fromhtml1 {\\*\\htmltag64 <p>}\\htmlrtf {\\b\\htmlrtf0 \\'cf\\'f0\\'e8\\'e2\\'e5\\'f2 \\u8364?\\htmlrtf }\\htmlrtf0 {\\*\\htmltag72 </p>}}", "msg RTF body");
            var html = msg.GetHtmlFromRtf();
            Require(html is not null && html.CodePage == 65001 && Encoding.UTF8.GetString(html.Bytes.Span) == "<p>Привет €</p>", "msg HTML from RTF (code page 1251 to UTF-8)");
            Require(msg.Attachments.Count == 1 && Encoding.ASCII.GetString(msg.Attachments[0].ReadAllBytes()) == "payload", "msg attachment");
        }

        byte[] tnef = Tnef();
        Require(MapiMessage.IsTnef(tnef), "IsTnef");
        using (var t = MapiMessage.Open(tnef))
        {
            Require(t.Format == MapiFileFormat.Tnef, "tnef format");
            Require(t.Subject == "会議", "tnef subject in code page 932");
            Require(t.Attachments.Count == 1 && t.Attachments[0].FileName == "a.txt", "tnef attachment name");
            Require(Encoding.ASCII.GetString(t.Attachments[0].ReadAllBytes()) == "payload", "tnef attachment data");
        }

        try
        {
            MapiMessage.Open(msgBytes, new MapiReaderOptions { MaxInputBytes = 100 });
            Require(false, "MaxInputBytes not applied");
        }
        catch (MapiLimitExceededException ex) when (ex.Limit == MapiLimit.InputBytes) { }

        return "mail msg " + msgBytes.Length + " + tnef " + tnef.Length + " bytes";
    }

    // A minimal TNEF stream ([MS-OXTNEF] 2.1.3): version, OEM code page 932, an 8-bit subject, one attachment.
    private static byte[] Tnef()
    {
        var o = new MemoryStream();
        o.Write(new byte[] { 0x78, 0x9F, 0x3E, 0x22, 0x01, 0x00 });
        Attr(o, 1, 0x00089006, new byte[] { 0, 0, 1, 0 });
        Attr(o, 1, 0x00069007, new byte[] { 0xA4, 0x03, 0, 0, 0, 0, 0, 0 });
        Attr(o, 1, 0x00018004, new byte[] { 0x89, 0xEF, 0x8B, 0x63, 0x00 }); // "会議" + NUL in code page 932
        Attr(o, 2, 0x00069002, new byte[14]);
        Attr(o, 2, 0x00018010, Encoding.ASCII.GetBytes("a.txt\0"));
        Attr(o, 2, 0x0006800F, Encoding.ASCII.GetBytes("payload"));
        return o.ToArray();
    }

    private static void Attr(MemoryStream o, byte level, uint id, byte[] data)
    {
        o.WriteByte(level);
        o.Write(BitConverter.GetBytes(id));
        o.Write(BitConverter.GetBytes(data.Length));
        o.Write(data);
        uint sum = 0;
        foreach (byte b in data) sum += b;
        o.Write(BitConverter.GetBytes((ushort)sum));
    }
}
