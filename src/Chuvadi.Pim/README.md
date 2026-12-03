# Chuvadi.Pim

Pure-BCL vCard (2.1, 3.0, 4.0) reader and writer, iCalendar reader, and iTIP REPLY writer for .NET. No NuGet
dependencies.

```csharp
using Chuvadi.Pim.Contacts;
using Chuvadi.Pim.Calendars;

VCardReadResult contacts = VCardReader.Read(vcfBytes);            // Outlook, Google, Apple and phone exports
byte[] vcf = VCardWriter.Write(contacts.Cards);                   // vCard 3.0 by default, or 4.0

CalendarObject invite = CalendarReader.Read(icsBytes).Calendars[0];
var resolver = new CalendarTimeResolver(invite);                  // the file's VTIMEZONE, then the OS database
var e = invite.Events[0];
Console.WriteLine(resolver.Resolve(e.Start!.Value).Instant);
Console.WriteLine(e.Recurrence?.ToDisplayText());                 // "Every 2 weeks on Monday and Wednesday"
var next = e.Recurrence?.Expand(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), resolver);

SchedulingMessage? m = SchedulingMessage.From(invite);            // REQUEST, CANCEL, REPLY: what it means
CalendarReply reply = CalendarReplyWriter.Write(e, "me@example.org", ReplyStatus.Accepted, DateTimeOffset.UtcNow,
    new CalendarReplyOptions("-//Example Corp//Mail 2.0//EN"));   // METHOD:REPLY, echoing the invite exactly
```

- Every property is kept as written; problems are warnings, never silent.
- Limits on by default (`ForTrustedInput()` turns them off). Expansion is bounded.
- No network, no disk (except the OS time-zone database, which can be switched off). Trimmable and NativeAOT-safe.
- Errors: `PimFormatException` and `PimLimitExceededException` when reading; `PimWriteException` when a card cannot be
  written without losing data, or a reply cannot be written without making up a value it must echo (the writers never
  blank, drop or invent anything).

See `docs/Chuvadi.Pim/GUIDE.md`.
