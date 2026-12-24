# Chuvadi.Mail.Mapi

Pure-BCL, read-only reader for stored mail messages in .NET 10. No NuGet dependencies, no native code, no network, no temporary files.

- **Outlook item files** (.msg, .oft) and **TNEF** streams (winmail.dat, application/ms-tnef), through one API
- Subject, sender, recipients, dates, importance, flags and every other stored property, **exactly as stored**
- Bodies: plain text, HTML (bytes as stored, with the file's code-page hint) and RTF (compressed RTF decompressed, CRC checked)
- **HTML and plain text recovered from RTF bodies** ([MS-OXRTFEX]), for the many Outlook messages that keep their HTML only inside the RTF, as UTF-8 bytes
- Attachments: by value, embedded messages (nested, with a depth limit), OLE objects, references (the path only; never opened)
- Attachment file names kept as stored, with **warnings** for spoofing and unsafe names (path separators, "..", right-to-left override, Windows device names)
- Every property, named properties included, in a raw property bag
- **No silent drops:** anything a file holds that the model has no slot for, or that a conversion leaves out, is reported in `MapiMessage.Warnings` or the conversion's warnings, and stays reachable (`GetStorageEntries`, `GetObjectStorageEntries`, `TrailingDataOffset`)
- **Safe limits for untrusted input on by default**, `MapiReaderOptions.ForTrustedInput()` as the explicit opt-out
- `CancellationToken` everywhere; trimming and NativeAOT safe

```csharp
using Chuvadi.Mail.Mapi;

// Limits for untrusted input are on by default.
using var message = MapiMessage.Open(attachmentBytes);   // .msg, .oft or winmail.dat: detected from the bytes

Console.WriteLine($"{message.Subject}  from {message.From}  sent {message.SentTime:u}");
foreach (var r in message.Recipients)
    Console.WriteLine($"{r.Type}: {r.Address}");

string? text = message.GetTextBody();
MapiHtmlBody? html = message.GetHtmlBody();   // NOT sanitised: run it through an HTML sanitiser before showing it
byte[]? rtf = message.GetRtfBody();
html ??= message.GetHtmlFromRtf();           // HTML stored only inside the RTF body: UTF-8 bytes, CodePage 65001

foreach (var a in message.Attachments)
{
    if (a.FileNameWarnings != MapiFileNameWarnings.None)
        Console.WriteLine($"Careful with {a.FileName}: {a.FileNameWarnings}");
    if (a.Kind == MapiAttachmentKind.ByValue)
        File.WriteAllBytes(SafeNameOfYourChoosing(a), a.ReadAllBytes());
    else if (a.Kind == MapiAttachmentKind.EmbeddedMessage)
        Console.WriteLine("Forwarded: " + a.OpenEmbeddedMessage().Subject);
}
```

The HTML body is returned exactly as stored. It can hold scripts, event handlers and remote images: sanitise it (for example with Chuvadi.Markup's `HtmlSanitizer.Sanitize(html.Bytes.ToArray(), encoding)`) before it reaches a browser control.

See [GUIDE.md](../../docs/Chuvadi.Mail.Mapi/GUIDE.md), [SECURITY-MODEL.md](../../docs/Chuvadi.Mail.Mapi/SECURITY-MODEL.md), [PLATFORMS.md](../../docs/Chuvadi.Mail.Mapi/PLATFORMS.md) and [SOURCES.md](../../docs/Chuvadi.Mail.Mapi/SOURCES.md).
