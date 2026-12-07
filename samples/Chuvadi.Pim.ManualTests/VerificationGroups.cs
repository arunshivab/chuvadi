using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Chuvadi.Pim;
using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;

namespace Chuvadi.Pim.ManualTests
{
    /// <summary>End-to-end checks of the public API, the way an app uses it. Fictional people and domains only.</summary>
    public static class VerificationGroups
    {
        public static IEnumerable<Action> All() => new Action[]
        {
            PhoneExport21, OutlookAnsiExport, Utf16WithBom, AppleGroupsAndGoogleEscape, WriteAndReadBack, LimitsOnByDefault,
            InviteWithFileTimeZone, NoSystemTimeZones, RecurrenceText, ExpansionCaps, AcceptAnInvite, DeclineOneOccurrence,
        };

        private static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        private static string Crlf(string s) => s.Replace("\n", "\r\n");

        private static void PhoneExport21()
        {
            var r = VCardReader.Read(Encoding.ASCII.GetBytes(Crlf("BEGIN:VCARD\nVERSION:2.1\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=85=E0=AE=A9=E0=AF=8D=E0=AE=AA=E0=AF=81;;;;\nFN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=85=E0=AE=A9=\n=E0=AF=8D=E0=AE=AA=E0=AF=81\nTEL;CELL;PREF:+91 90000 00000\nEND:VCARD\n")));
            Check(r.Cards.Single().FormattedName == "அன்பு", "QP across a soft break, CHARSET=UTF-8");
            Check(r.Cards.Single().Phones.Single().Types.SequenceEqual(new[] { "CELL", "PREF" }), "bare 2.1 parameters");
        }

        private static void OutlookAnsiExport()
        {
            var w1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
            var r = VCardReader.Read(w1252.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nN:Müller;Jürgen;;;\nFN:Jürgen Müller\nNOTE:Price € 10\nEND:VCARD\n")));
            Check(r.EncodingSource == EncodingSource.Fallback && r.Cards.Single().Notes.Single() == "Price € 10", "Windows-1252 fallback");
        }

        private static void Utf16WithBom()
        {
            byte[] b = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:李 明\nEND:VCARD\n"))).ToArray();
            Check(VCardReader.Read(b).Cards.Single().FormattedName == "李 明", "UTF-16 with BOM");
        }

        private static void AppleGroupsAndGoogleEscape()
        {
            VCard c = VCardReader.Read(Crlf("BEGIN:VCARD\nVERSION:3.0\nFN:R\nitem1.URL;type=pref:http\\://example.com\nitem1.X-ABLabel:_$!<HomePage>!$_\nEND:VCARD\n")).Cards.Single();
            Check(c.Urls.Single().Url == "http://example.com" && c.Urls.Single().Property.Group == "item1", "group and \\: in a URL");
        }

        private static void WriteAndReadBack()
        {
            var card = new VCard { FormattedName = "Asha Menon" };
            card.SetName("Menon", "Asha");
            card.AddEmail("asha@example.com", "work");
            card.AddPhone("+91 20 5550 1234", "work", "voice");
            card.Properties.Add(VCardProperty.FromBinary("PHOTO", new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg"));
            foreach (VCardVersion v in new[] { VCardVersion.V30, VCardVersion.V40 })
            {
                VCard back = VCardReader.Read(VCardWriter.Write(new[] { card }, new VCardWriterOptions { Version = v })).Cards.Single();
                Check(back.FormattedName == "Asha Menon" && back.Phones.Single().Types.Count == 2 && back.Photo!.Data!.Value.Length == 3, "round trip " + v);
            }
        }

        private static void LimitsOnByDefault()
        {
            try
            {
                VCardReader.Read(Crlf("BEGIN:VCARD\n" + string.Concat(Enumerable.Repeat("BEGIN:VCARD\n", 10))));
                throw new InvalidOperationException("nesting limit not applied");
            }
            catch (PimLimitExceededException ex) { Check(ex.LimitName == "MaxNestingDepth", "limit name"); }
        }

        private const string Invite = "BEGIN:VCALENDAR\nMETHOD:REQUEST\nVERSION:2.0\nBEGIN:VTIMEZONE\nTZID:India\nBEGIN:STANDARD\nDTSTART:19700101T000000\nTZOFFSETFROM:+0530\nTZOFFSETTO:+0530\nEND:STANDARD\nEND:VTIMEZONE\nBEGIN:VEVENT\nUID:1\nSUMMARY:Review\nDTSTART;TZID=India:20261201T150000\nDTEND;TZID=India:20261201T160000\nRRULE:FREQ=MONTHLY;BYDAY=1TU;COUNT=3\nEND:VEVENT\nEND:VCALENDAR\n";

        private static void InviteWithFileTimeZone()
        {
            CalendarObject cal = CalendarReader.Read(Encoding.UTF8.GetBytes(Crlf(Invite))).Calendars.Single();
            var res = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false });
            var occ = cal.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, res).Occurrences;
            Check(occ.Count == 3 && occ[1].Start.Instant == new DateTimeOffset(2027, 1, 5, 15, 0, 0, TimeSpan.FromMinutes(330)), "first Tuesdays in IST");
            Check(occ[0].Start.Source == TimeSource.FileTimeZone, "file time zone used");
        }

        private static void NoSystemTimeZones()
        {
            CalendarObject cal = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:1\nDTSTART;TZID=Asia/Kolkata:20261201T150000\nEND:VEVENT\nEND:VCALENDAR\n")).Calendars.Single();
            ResolvedTime t = new CalendarTimeResolver(cal, new CalendarTimeOptions { UseSystemTimeZones = false }).Resolve(cal.Events.Single().Start!.Value);
            Check(t.Source == TimeSource.Unresolved && t.Instant is null && t.Value.Raw == "20261201T150000", "shown as written, never guessed");
        }

        private static void RecurrenceText()
        {
            CalendarObject cal = CalendarReader.Read(Crlf(Invite)).Calendars.Single();
            Check(cal.Events.Single().Recurrence!.ToDisplayText() == "Every month on the first Tuesday, 3 times", "display text");
        }

        private static void ExpansionCaps()
        {
            CalendarObject cal = CalendarReader.Read(Crlf("BEGIN:VCALENDAR\nBEGIN:VEVENT\nUID:1\nDTSTART:20260101T000000Z\nRRULE:FREQ=SECONDLY;BYMONTH=2;BYMONTHDAY=31\nEND:VEVENT\nEND:VCALENDAR\n")).Calendars.Single();
            var r = cal.Events.Single().Recurrence!.Expand(DateTimeOffset.MinValue, DateTimeOffset.MaxValue, new CalendarTimeResolver(cal));
            Check(r.Truncated && r.Occurrences.Count == 1, "a rule that never matches is stopped");
        }

        private const string Request = "BEGIN:VCALENDAR\nPRODID:-//Example//Mail//EN\nMETHOD:REQUEST\nVERSION:2.0\nBEGIN:VTIMEZONE\nTZID:India\nBEGIN:STANDARD\nDTSTART:19700101T000000\nTZOFFSETFROM:+0530\nTZOFFSETTO:+0530\nEND:STANDARD\nEND:VTIMEZONE\nBEGIN:VEVENT\nUID:review-42@example.com\nSEQUENCE:3\nDTSTAMP:20261127T080000Z\nORGANIZER;CN=\"Nair, Priya\":mailto:Priya.Nair@example.com\nATTENDEE;CN=Arjun Rao;ROLE=REQ-PARTICIPANT;PARTSTAT=NEEDS-ACTION;RSVP=TRUE:mailto:arjun.rao@example.org\nSUMMARY:Review\nDTSTART;TZID=India:20261201T150000\nDTEND;TZID=India:20261201T160000\nRRULE:FREQ=MONTHLY;BYDAY=1TU;COUNT=3\nEND:VEVENT\nEND:VCALENDAR\n";

        private static void AcceptAnInvite()
        {
            CalendarObject cal = CalendarReader.Read(Crlf(Request)).Calendars.Single();
            SchedulingMessage m = SchedulingMessage.From(cal)!;
            Check(m.Method == SchedulingMethod.Request && m.Problems.Count == 0 && m.Items.Single().Sequence == 3, "a REQUEST, SEQUENCE 3, no problems");
            Check(SchedulingItem.Compare(m.Items.Single(), 2, null) == SchedulingOrder.Newer, "newer than SEQUENCE 2");
            CalendarReply r = CalendarReplyWriter.Write(cal.Events.Single(), "Arjun.Rao@example.org", ReplyStatus.Accepted,
                new DateTimeOffset(2026, 11, 28, 10, 0, 0, TimeSpan.FromMinutes(330)), new CalendarReplyOptions("-//Example//Mail//EN") { Comment = "Thanks, see you" });
            string t = r.Text.Replace("\r\n ", "");
            Check(t.Contains("\r\nATTENDEE;CN=Arjun Rao;ROLE=REQ-PARTICIPANT;PARTSTAT=ACCEPTED;RSVP=TRUE:mailto:arjun.rao@example.org\r\n"), "only PARTSTAT changed");
            Check(t.Contains("\r\nORGANIZER;CN=\"Nair, Priya\":mailto:Priya.Nair@example.com\r\n") && t.Contains("\r\nSEQUENCE:3\r\n"), "ORGANIZER and SEQUENCE echoed");
            Check(t.Contains("\r\nDTSTAMP:20261128T043000Z\r\n") && !t.Contains("20261127T080000Z"), "DTSTAMP is the reply time");
            Check(t.Contains("\r\nTZID:India\r\n") && t.Contains("\r\nCOMMENT:Thanks\\, see you\r\n"), "VTIMEZONE and the note");
            SchedulingResponse back = SchedulingMessage.From(CalendarReader.Read(r.ToUtf8()).Calendars.Single())!.Items.Single().Responses.Single();
            Check(back.ToDisplayText() == "Arjun Rao accepted" && back.Comment == "Thanks, see you", "the organiser sees \"Arjun Rao accepted\"");
        }

        private static void DeclineOneOccurrence()
        {
            CalendarObject cal = CalendarReader.Read(Crlf(Request)).Calendars.Single();
            CalendarEvent e = cal.Events.Single();
            var o = new CalendarReplyOptions("-//Example//Mail//EN");
            CalendarReply r = CalendarReplyWriter.Write(e, new DateTime(2027, 1, 5, 15, 0, 0), "arjun.rao@example.org", ReplyStatus.Declined, DateTimeOffset.UnixEpoch, o);
            Check(r.Text.Contains("\r\nRECURRENCE-ID;TZID=India:20270105T150000\r\n"), "RECURRENCE-ID from the rule, in DTSTART's form");
            Check(r.Text.Contains("\r\nDTSTART;TZID=India:20270105T150000\r\n") && r.Text.Contains("\r\nDTEND;TZID=India:20270105T160000\r\n"), "DTSTART and DTEND of that occurrence (D-438)");
            try
            {
                CalendarReplyWriter.Write(e, new DateTime(2027, 1, 12, 15, 0, 0), "arjun.rao@example.org", ReplyStatus.Declined, DateTimeOffset.UnixEpoch, o);
                Check(false, "a date that is not an occurrence must be refused");
            }
            catch (PimWriteException ex) { Check(ex.Problem == PimWriteProblem.NotAnOccurrence, "NotAnOccurrence"); }
        }
    }
}
