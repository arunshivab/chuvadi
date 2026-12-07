using System;
using System.IO;
using System.Text;
using Chuvadi.Mail.Mapi;

namespace Chuvadi.AndroidSmoke;

/// <summary>
/// Uses Chuvadi.Mail.Mapi so that compiling this assembly proves the Android target can reference it. Like the rest of
/// this project, nothing runs.
/// </summary>
public static class MailMapiSmoke
{
    /// <summary>Opens a stored message (.msg or TNEF) with the default limits and returns its subject and attachment count.</summary>
    public static string Describe(byte[] message)
    {
        if (!MapiMessage.IsTnef(message) && !MapiMessage.IsMsg(message))
            return "not a stored message";
        using var m = MapiMessage.Open(message, new MapiReaderOptions { FallbackCodePage = 1252 });
        var sb = new StringBuilder(m.Subject ?? "");
        foreach (var a in m.Attachments)
            sb.Append(" | ").Append(a.FileName).Append(' ').Append(a.FileNameWarnings);
        using var s = new MemoryStream();
        if (m.Attachments.Count > 0 && m.Attachments[0].Kind == MapiAttachmentKind.ByValue)
            m.Attachments[0].CopyTo(s);
        return sb.Append(" (").Append(s.Length).Append(" bytes)").ToString();
    }
}
