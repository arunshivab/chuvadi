using System;
using System.Linq;
using System.Text;
using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;

// Chuvadi.Pim in the trim and NativeAOT smoke app: vCard read/write round trip (UTF-8, Windows-1252 fallback,
// quoted-printable, photo), iCalendar read with a VTIMEZONE and a recurrence expanded through it, and iTIP: a REQUEST
// described and a REPLY written for the series and for one occurrence.
internal static class PimChecks
{
    internal static string Run()
    {
        string vcf = "BEGIN:VCARD\r\nVERSION:2.1\r\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95=E0=AE=AE=E0=AE=B2=E0=AF=8D;;;;\r\n"
            + "FN:Kamal\r\nTEL;CELL;PREF:+91 98450 00000\r\nPHOTO;ENCODING=BASE64;JPEG:/9j/4AAQ\r\n\r\nEND:VCARD\r\n";
        VCard card = VCardReader.Read(Encoding.ASCII.GetBytes(vcf)).Cards.Single();
        Require(card.Name!.Family[0] == "கமல்", "vCard quoted-printable UTF-8");
        Require(card.Phones[0].IsPreferred, "vCard bare PREF");
        Require(card.Photo!.Data!.Value.Length == 6, "vCard photo");
        string written = VCardWriter.WriteToString(new[] { card }, new VCardWriterOptions { Version = VCardVersion.V40 });
        VCard back = VCardReader.Read(written).Cards.Single();
        Require(back.Name!.Family[0] == "கமல்" && back.Photo!.Data!.Value.Length == 6, "vCard 4.0 round trip");
        byte[] ansi = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:José €\r\nEND:VCARD\r\n");
        Require(VCardReader.Read(ansi).Cards.Single().FormattedName == "José €", "vCard Windows-1252 fallback");

        string ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VTIMEZONE\r\nTZID:Eastern\r\nBEGIN:STANDARD\r\nDTSTART:16011104T020000\r\n"
            + "TZOFFSETFROM:-0400\r\nTZOFFSETTO:-0500\r\nRRULE:FREQ=YEARLY;BYDAY=1SU;BYMONTH=11\r\nEND:STANDARD\r\nBEGIN:DAYLIGHT\r\n"
            + "DTSTART:16010311T020000\r\nTZOFFSETFROM:-0500\r\nTZOFFSETTO:-0400\r\nRRULE:FREQ=YEARLY;BYDAY=2SU;BYMONTH=3\r\nEND:DAYLIGHT\r\n"
            + "END:VTIMEZONE\r\nBEGIN:VEVENT\r\nUID:s\r\nSUMMARY:Review\r\nDTSTART;TZID=Eastern:20261027T100000\r\n"
            + "DTEND;TZID=Eastern:20261027T110000\r\nRRULE:FREQ=WEEKLY;COUNT=3\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
        CalendarObject cal = CalendarReader.Read(Encoding.UTF8.GetBytes(ics)).Calendars.Single();
        var resolver = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false });
        OccurrenceResult r = cal.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, resolver);
        Require(r.Occurrences.Count == 3, "iCalendar occurrences");
        Require(r.Occurrences[0].Start.Instant!.Value.Offset == TimeSpan.FromHours(-4), "daylight offset");
        Require(r.Occurrences[1].Start.Instant!.Value.Offset == TimeSpan.FromHours(-5), "standard offset after 1 Nov");
        Require(cal.Events[0].Recurrence!.ToDisplayText() == "Every week, 3 times", "display text");

        string request = ics.Replace("VERSION:2.0\r\n", "VERSION:2.0\r\nPRODID:-//Smoke//EN\r\nMETHOD:REQUEST\r\n")
            .Replace("UID:s\r\n", "UID:s\r\nSEQUENCE:1\r\nDTSTAMP:20261001T000000Z\r\nORGANIZER;CN=\"Org, A\":mailto:org@example.com\r\nATTENDEE;RSVP=TRUE:mailto:me@example.org\r\n");
        CalendarObject invite = CalendarReader.Read(Encoding.UTF8.GetBytes(request)).Calendars.Single();
        SchedulingMessage m = SchedulingMessage.From(invite)!;
        Require(m.Method == SchedulingMethod.Request && m.Items.Single().Sequence == 1, "iTIP REQUEST read");
        var options = new CalendarReplyOptions("-//Smoke//EN") { Comment = "ok" };
        CalendarReply reply = CalendarReplyWriter.Write(invite.Events.Single(), "me@example.org", ReplyStatus.Accepted, DateTimeOffset.UnixEpoch, options);
        Require(reply.Text.Contains("\r\nATTENDEE;RSVP=TRUE;PARTSTAT=ACCEPTED:mailto:me@example.org\r\n")
            && reply.Text.Contains("\r\nORGANIZER;CN=\"Org, A\":mailto:org@example.com\r\n") && reply.Text.Contains("\r\nTZID:Eastern\r\n"), "iTIP REPLY echo");
        CalendarReply one = CalendarReplyWriter.Write(invite.Events.Single(), new DateTime(2026, 11, 3, 10, 0, 0), "me@example.org", ReplyStatus.Declined, DateTimeOffset.UnixEpoch, options);
        Require(one.Text.Contains("\r\nRECURRENCE-ID;TZID=Eastern:20261103T100000\r\n"), "iTIP REPLY for one occurrence");
        SchedulingResponse answer = SchedulingMessage.From(CalendarReader.Read(reply.ToUtf8()).Calendars.Single())!.Items.Single().Responses.Single();
        Require(answer.ToDisplayText() == "me@example.org accepted", "iTIP REPLY read back");
        return "pim vCard+iCalendar+iTIP";
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Pim: " + what);
    }
}
