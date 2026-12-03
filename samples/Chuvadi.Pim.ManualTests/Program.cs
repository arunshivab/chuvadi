using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Chuvadi.Pim;
using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;

namespace Chuvadi.Pim.ManualTests
{
    /// <summary>
    /// Two modes.
    /// <list type="bullet">
    /// <item>No arguments: runs the end-to-end verification groups (exit code 1 if any fails), as CI does.</item>
    /// <item>A folder, and optionally the replier's address: reads every .vcf and .ics in it (real exports and invites
    /// from Outlook, Google, Apple, phones), prints what was read, and writes into "&lt;folder&gt;\chuvadi-out" for
    /// importing by hand: each contact file as vCard 3.0 and 4.0, and for each invite (METHOD:REQUEST) a REPLY
    /// accepting it, plus, for a repeating one, a REPLY declining its second occurrence. The reply is from the address
    /// given, else from the first attendee who is not the organiser. Nothing in the folder is changed.</item>
    /// </list>
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length is 1 or 2) return Corpus(args[0], args.Length == 2 ? args[1] : null);
            int passed = 0, failed = 0;
            foreach (var test in VerificationGroups.All())
            {
                try
                {
                    test();
                    Console.WriteLine("PASS  " + test.Method.Name);
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL  " + test.Method.Name + " -> " + ex.Message);
                    failed++;
                }
            }
            Console.WriteLine();
            Console.WriteLine("Total: " + (passed + failed) + "  Passed: " + passed + "  Failed: " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static int Corpus(string folder, string? replier)
        {
            if (!Directory.Exists(folder)) { Console.WriteLine("No such folder: " + folder); return 2; }
            string outDir = Path.Combine(folder, "chuvadi-out");
            Directory.CreateDirectory(outDir);
            int problems = 0;
            foreach (string path in Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (ext != ".vcf" && ext != ".ics") continue;
                Console.WriteLine();
                Console.WriteLine("=== " + Path.GetFileName(path));
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    if (ext == ".vcf") ShowContacts(path, bytes, outDir);
                    else ShowCalendar(path, bytes, outDir, replier);
                }
                catch (PimFormatException ex)
                {
                    problems++;
                    Console.WriteLine("  NOT READ: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            Console.WriteLine();
            Console.WriteLine("Written files are in " + outDir + ". Import the contacts into Outlook, Google Contacts and Apple Contacts, and send or import the replies to the organiser's calendar, and compare by eye.");
            return problems == 0 ? 0 : 1;
        }

        private static void ShowContacts(string path, byte[] bytes, string outDir)
        {
            VCardReadResult r = VCardReader.Read(bytes);
            Console.WriteLine($"  encoding {r.DetectedEncoding?.WebName} ({r.EncodingSource}), {r.Cards.Count} card(s), {r.Warnings.Count} warning(s), {r.ReplacementCount} replaced byte(s)");
            foreach (PimWarning w in r.Warnings.Take(20)) Console.WriteLine("  warning: " + w);
            foreach (VCard c in r.Cards.Take(50))
            {
                Console.WriteLine($"  - [{c.Version}] {c.FormattedName}");
                if (c.Name is VCardName n) Console.WriteLine($"      N: family [{string.Join("|", n.Family)}] given [{string.Join("|", n.Given)}] additional [{string.Join("|", n.Additional)}]");
                foreach (VCardEmail e in c.Emails) Console.WriteLine($"      EMAIL {e.Address} [{string.Join(",", e.Types)}]{(e.IsPreferred ? " preferred" : "")}");
                foreach (VCardPhone p in c.Phones) Console.WriteLine($"      TEL {p.Number} [{string.Join(",", p.Types)}]{(p.IsPreferred ? " preferred" : "")}");
                foreach (VCardAddress a in c.Addresses) Console.WriteLine($"      ADR {string.Join(" / ", a.Street)}, {string.Join(" ", a.Locality)} {string.Join(" ", a.PostalCode)} {string.Join(" ", a.Country)} [{string.Join(",", a.Types)}]");
                if (c.Organization is VCardOrganization o) Console.WriteLine($"      ORG {o.Name} {string.Join(" / ", o.Units)}");
                if (c.Birthday is VCardDate b) Console.WriteLine($"      BDAY {b.Text} (year {b.Year?.ToString() ?? "-"}, month {b.Month?.ToString() ?? "-"}, day {b.Day?.ToString() ?? "-"})");
                if (c.Photo is VCardPhoto ph) Console.WriteLine($"      PHOTO {ph.MediaType} {(ph.Data is { } d ? d.Length + " bytes" : ph.DataOmitted ? "omitted (too large)" : "link " + ph.Uri)}");
                foreach (string note in c.Notes) Console.WriteLine("      NOTE " + note.Replace("\n", " / "));
                foreach (VCardProperty p in c.Properties.Where(x => x.Name.StartsWith("X-", StringComparison.OrdinalIgnoreCase)))
                    Console.WriteLine($"      {p.Group}{(p.Group is null ? "" : ".")}{p.Name} = {p.Value}");
            }
            string name = Path.GetFileNameWithoutExtension(path);
            foreach (VCardVersion v in new[] { VCardVersion.V30, VCardVersion.V40 })
            {
                var o = new VCardWriterOptions { Version = v };
                byte[] written;
                try { written = VCardWriter.Write(r.Cards, o); }
                catch (PimWriteException ex)
                {
                    Console.WriteLine($"  NOT WRITTEN as {v}: {ex.Problem}: {ex.Message}");
                    continue;
                }
                string target = Path.Combine(outDir, $"{name}.{(v == VCardVersion.V30 ? "v30" : "v40")}.vcf");
                File.WriteAllBytes(target, written);
                Console.WriteLine($"  wrote {Path.GetFileName(target)} ({o.ConversionNotes.Count} conversion note(s))");
                foreach (PimWarning w in o.ConversionNotes.Take(10)) Console.WriteLine("    note: " + w.Message);
            }
        }

        private static void ShowCalendar(string path, byte[] bytes, string outDir, string? replier)
        {
            CalendarReadResult r = CalendarReader.Read(bytes);
            Console.WriteLine($"  encoding {r.DetectedEncoding?.WebName} ({r.EncodingSource}), {r.Calendars.Count} calendar(s), {r.Warnings.Count} warning(s)");
            foreach (PimWarning w in r.Warnings.Take(20)) Console.WriteLine("  warning: " + w);
            foreach (CalendarObject cal in r.Calendars)
            {
                Console.WriteLine($"  METHOD {cal.Method ?? "-"}, PRODID {cal.ProductId}, {cal.TimeZones.Count} VTIMEZONE(s)");
                var res = new CalendarTimeResolver(cal);
                foreach (CalendarEvent e in cal.Events)
                {
                    Console.WriteLine($"  - {e.Summary}{(e.RecurrenceId is { } rid ? " (replaces the occurrence of " + rid.Raw + ")" : "")}");
                    if (e.Start is CalendarDateTime s)
                    {
                        ResolvedTime t = res.Resolve(s);
                        Console.WriteLine($"      start {s.Raw}{(s.TimeZoneId is null ? "" : " [" + s.TimeZoneId + "]")} -> {t.Instant?.ToString("yyyy-MM-dd HH:mm zzz") ?? "(no instant)"} via {t.Source}{(t.Problem is null ? "" : ": " + t.Problem)}");
                    }
                    if (e.Location is string loc) Console.WriteLine("      location " + loc);
                    if (e.Organizer is CalendarAddress org) Console.WriteLine($"      organizer {org.CommonName} <{org.Address}>");
                    foreach (CalendarAddress a in e.Attendees) Console.WriteLine($"      attendee {a.CommonName} <{a.Address}> {a.Role} {a.ParticipationStatus}");
                    foreach (string conf in e.Conferences) Console.WriteLine("      conference " + conf);
                    if (e.Recurrence is CalendarRecurrence rec)
                    {
                        Console.WriteLine("      repeats: " + rec.ToDisplayText());
                        var from = DateTimeOffset.UtcNow.AddDays(-1);
                        OccurrenceResult occ = rec.Expand(from, from.AddDays(60), res);
                        foreach (CalendarOccurrence o in occ.Occurrences.Take(8))
                            Console.WriteLine($"        {o.Start.Instant?.ToString("yyyy-MM-dd HH:mm zzz") ?? o.Start.Value.Raw}{(o.Override is null ? "" : " (moved)")}");
                        if (occ.Truncated) Console.WriteLine("        (stopped: " + occ.Reason + ")");
                    }
                    foreach (CalendarAlarm al in e.Alarms) Console.WriteLine($"      alarm {al.Action} {al.TriggerOffset?.Raw ?? al.TriggerTime?.Raw}");
                }
                ShowScheduling(path, cal, outDir, replier);
            }
        }

        private static void ShowScheduling(string path, CalendarObject cal, string outDir, string? replier)
        {
            if (SchedulingMessage.From(cal) is not SchedulingMessage m) return;
            Console.WriteLine($"  scheduling: {m.MethodText}, {m.Items.Count} item(s), {m.Problems.Count} problem(s)");
            foreach (PimWarning p in m.Problems.Take(10)) Console.WriteLine("    problem: " + p);
            foreach (SchedulingItem i in m.Items)
            {
                Console.WriteLine($"    UID {i.Uid}, SEQUENCE {i.SequenceText ?? "(none: 0)"}{(i.IsSingleOccurrence ? ", one occurrence " + i.RecurrenceId?.Raw : "")}{(m.Method == SchedulingMethod.Cancel ? (i.CancelsWholeSeries ? ", cancels the whole event" : ", cancels this occurrence") : "")}");
                foreach (SchedulingResponse r in i.Responses) Console.WriteLine($"      {r.ToDisplayText()}{(r.Comment is null ? "" : " - \"" + r.Comment + "\"")}");
            }
            if (m.Method != SchedulingMethod.Request) return;
            string name = Path.GetFileNameWithoutExtension(path);
            int n = 0;
            foreach (CalendarEvent e in cal.Events)
            {
                n++;
                string? who = replier ?? e.Attendees.FirstOrDefault(a => e.Organizer is null || !string.Equals(a.Address, e.Organizer.Address, StringComparison.OrdinalIgnoreCase))?.Address;
                if (who is null) { Console.WriteLine("    no attendee to reply as; pass the address as a second argument"); continue; }
                var o = new CalendarReplyOptions("-//Chuvadi//Chuvadi.Pim manual test//EN") { Comment = "Reply written by the Chuvadi.Pim manual test" };
                string suffix = cal.Events.Count == 1 ? "" : "." + n;
                Reply(Path.Combine(outDir, $"{name}{suffix}.reply-accepted.ics"), () => CalendarReplyWriter.Write(e, who, ReplyStatus.Accepted, DateTimeOffset.UtcNow, o));
                if (e.Recurrence is CalendarRecurrence rec && e.RecurrenceId is null && e.Start is CalendarDateTime s)
                {
                    var res = new CalendarTimeResolver(cal);
                    ResolvedTime first = res.Resolve(s);
                    DateTimeOffset from = first.Instant ?? new DateTimeOffset(DateTime.SpecifyKind(s.Value, DateTimeKind.Unspecified), TimeSpan.Zero);
                    CalendarOccurrence? second = rec.Expand(from, from.AddYears(2), res).Occurrences.Skip(1).FirstOrDefault(x => x.Override is null);
                    if (second is not null)
                        Reply(Path.Combine(outDir, $"{name}{suffix}.reply-declined-{second.OriginalStart:yyyyMMdd}.ics"), () => CalendarReplyWriter.Write(e, second, who, ReplyStatus.Declined, DateTimeOffset.UtcNow, o));
                }
            }
        }

        private static void Reply(string target, Func<CalendarReply> write)
        {
            CalendarReply r;
            try { r = write(); }
            catch (PimWriteException ex)
            {
                Console.WriteLine($"    REPLY NOT WRITTEN ({Path.GetFileName(target)}): {ex.Problem}: {ex.Message}");
                return;
            }
            File.WriteAllBytes(target, r.ToUtf8());
            Console.WriteLine($"    wrote {Path.GetFileName(target)} ({r.Notes.Count} note(s))");
            foreach (PimWarning w in r.Notes) Console.WriteLine("      note: " + w.Message);
        }
    }
}
