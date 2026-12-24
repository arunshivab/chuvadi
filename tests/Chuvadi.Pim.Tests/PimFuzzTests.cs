using System.Diagnostics;
using System.Text;
using Chuvadi.Pim.Calendars;
using Chuvadi.Pim.Contacts;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// Seeded mutation fuzzing: reading (bytes and text), writing what was read, and expanding every recurrence may only
/// give results or the documented exceptions (<see cref="PimFormatException"/> and its subclass), quickly.
/// </summary>
public class PimFuzzTests
{
    private static readonly string[] VCardSeeds =
    {
        VCardReadTests.V40,
        "BEGIN:VCARD\r\nVERSION:2.1\r\nN;CHARSET=UTF-8;ENCODING=QUOTED-PRINTABLE:=E0=AE=95;;;;\r\nFN;ENCODING=QUOTED-PRINTABLE:a=\r\nb\r\nTEL;CELL;PREF:1\r\nPHOTO;ENCODING=BASE64;JPEG:/9j/4AAQ\r\n SkZJRgAB\r\n\r\nAGENT:\r\nBEGIN:VCARD\r\nFN:x\r\nEND:VCARD\r\nEND:VCARD\r\n",
        "BEGIN:VCARD\r\nVERSION:3.0\r\nitem1.EMAIL;type=INTERNET;type=pref:a@example.com\r\nADR;TYPE=HOME:;;7 Hill;C;TN;6;IN\r\nLABEL;TYPE=HOME:7\\nHill\r\nPHOTO;ENCODING=b;TYPE=JPEG:/9j/4AAQ\r\nEND:VCARD\r\n",
    };

    private static readonly string[] CalendarSeeds =
    {
        CalendarTestData.OutlookInvite.Replace("\n", "\r\n"),
        CalendarTestData.GoogleInvite.Replace("\n", "\r\n"),
        SchedulingTests.GroupRequest.Replace("\n", "\r\n"),
        "BEGIN:VCALENDAR\r\nBEGIN:VEVENT\r\nUID:x\r\nDTSTART:20260105T090000Z\r\nDURATION:PT30M\r\nRRULE:FREQ=MONTHLY;BYDAY=1MO,-1FR;BYSETPOS=1,-1;COUNT=20\r\nEXDATE:20260302T090000Z\r\nRDATE;VALUE=PERIOD:20260120T140000Z/PT1H\r\nATTACH;ENCODING=BASE64;VALUE=BINARY:aGVsbG8=\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n",
    };

    [Theory]
    [InlineData(1, 2500)]
    [InlineData(2, 2500)]
    public void Mutated_inputs_only_throw_documented_exceptions(int seed, int count)
    {
        var rnd = new Random(seed);
        var vo = new VCardReaderOptions { MaxInputBytes = 1 << 20 };
        var co = new CalendarReaderOptions { MaxInputBytes = 1 << 20 };
        var to = new CalendarTimeOptions { MaxRecurrenceIterations = 200_000, MaxOccurrences = 200 };
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var until = new DateTimeOffset(2028, 1, 1, 0, 0, 0, TimeSpan.Zero);
        TimeSpan slowest = TimeSpan.Zero;
        byte[] slowestInput = Array.Empty<byte>();
        for (int i = 0; i < count; i++)
        {
            bool vcard = rnd.Next(2) == 0;
            string seedText = vcard ? VCardSeeds[rnd.Next(VCardSeeds.Length)] : CalendarSeeds[rnd.Next(CalendarSeeds.Length)];
            byte[] input = Mutate(Encoding.UTF8.GetBytes(seedText), rnd);
            var sw = Stopwatch.StartNew();
            try
            {
                if (vcard)
                {
                    foreach (VCardReadResult? r in new[] { Try(() => VCardReader.Read(input, vo)), Try(() => VCardReader.Read(Encoding.Latin1.GetString(input), vo)) })
                    {
                        if (r is null) continue;
                        // The writer refuses (PimWriteException) rather than drop data: a documented outcome too (D-431).
                        TryWrite(() => VCardWriter.WriteToString(r.Cards, new VCardWriterOptions()));
                        TryWrite(() => VCardWriter.WriteToString(r.Cards, new VCardWriterOptions { Version = VCardVersion.V40 }));
                        foreach (VCard c in r.Cards) { _ = c.Name; _ = c.Addresses; _ = c.Birthday; _ = c.Photo; _ = c.Organization; _ = c.Categories; }
                    }
                }
                else
                {
                    CalendarReadResult? r = Try(() => CalendarReader.Read(input, co));
                    if (r is not null)
                        foreach (CalendarObject cal in r.Calendars)
                        {
                            var res = new CalendarTimeResolver(cal, to);
                            foreach (CalendarEvent e in cal.Events)
                            {
                                _ = e.Summary; _ = e.Attendees; _ = e.Alarms; _ = e.Attachments; _ = e.Duration; _ = e.End;
                                if (e.Start is CalendarDateTime s) res.Resolve(s);
                                if (e.Recurrence is CalendarRecurrence rec)
                                {
                                    OccurrenceResult or = rec.Expand(from, until, res);
                                    foreach (PimWarning w in or.Warnings) _ = w.ToString(); // D-507
                                    _ = rec.ExtraPeriods.Count;
                                    rec.ToDisplayText();
                                }
                                // iTIP: a REPLY for the first attendee (or someone not listed), and for one occurrence.
                                string who = e.Attendees.Count > 0 && !string.IsNullOrWhiteSpace(e.Attendees[0].Uri) ? e.Attendees[0].Uri : "someone@example.com";
                                var ro = new CalendarReplyOptions("-//Fuzz//EN") { Comment = "note", TimeOptions = to };
                                TryWrite(() => CalendarReplyWriter.Write(e, who, ReplyStatus.Accepted, from, ro).Text);
                                if (e.Start is CalendarDateTime s2 && s2.Value.Year < 9990)
                                    TryWrite(() => CalendarReplyWriter.Write(e, s2.Value.AddDays(7), who, ReplyStatus.Declined, from, ro).Text);
                            }
                            if (SchedulingMessage.From(cal) is SchedulingMessage sm)
                                foreach (SchedulingItem si in sm.Items)
                                {
                                    SchedulingItem.Compare(si, 1, from);
                                    foreach (SchedulingResponse sr in si.Responses) sr.ToDisplayText();
                                }
                        }
                }
            }
            catch (Exception ex)
            {
                Assert.Fail($"Input {i} (seed {seed}) threw {ex.GetType()}: {ex.Message}\n{ex.StackTrace}\n{Convert.ToBase64String(input)}");
            }
            // wall-clock: reports the slowest input, no pass or fail
            if (sw.Elapsed > slowest) { slowest = sw.Elapsed; slowestInput = input; }
        }
        Assert.True(slowest < TimeSpan.FromSeconds(5), $"slowest input took {slowest}: {Convert.ToBase64String(slowestInput)}");
    }

    /// <summary>Long run on demand (CHUVADI_FUZZ_LONG=1): 8 seeds × 40,000 inputs. Not part of the normal run.</summary>
    [Fact]
    public void Long_run_on_demand()
    {
        if (Environment.GetEnvironmentVariable("CHUVADI_FUZZ_LONG") != "1") return;
        for (int seed = 100; seed < 108; seed++) Mutated_inputs_only_throw_documented_exceptions(seed, 40_000);
    }

    private static void TryWrite(Func<string> f)
    {
        try { f(); }
        catch (PimWriteException) { }
    }

    private static T? Try<T>(Func<T> f) where T : class
    {
        try { return f(); }
        catch (PimFormatException) { return null; }
    }

    private static byte[] Mutate(byte[] seed, Random rnd)
    {
        var b = new List<byte>(seed);
        int edits = 1 + rnd.Next(8);
        for (int e = 0; e < edits && b.Count > 0; e++)
        {
            int at = rnd.Next(b.Count);
            switch (rnd.Next(7))
            {
                case 0: b[at] = (byte)rnd.Next(256); break;
                case 1: b.RemoveAt(at); break;
                case 2: b.Insert(at, (byte)"\r\n;:,=\\\"^ \t"[rnd.Next(11)]); break;
                case 3: b.InsertRange(at, Enumerable.Repeat(b[at], rnd.Next(1, 64))); break;
                case 4: { int len = Math.Min(b.Count - at, rnd.Next(1, 40)); b.InsertRange(rnd.Next(b.Count), b.GetRange(at, len)); break; }
                case 5: b.RemoveRange(at, Math.Min(b.Count - at, rnd.Next(1, 32))); break;
                case 6: b.InsertRange(at, Encoding.ASCII.GetBytes(new[] { "BEGIN:VCARD\r\n", "END:VEVENT\r\n", "RRULE:FREQ=SECONDLY;BYSETPOS=-1\r\n", ";TZID=Nowhere", "=\r\n", "\r\n ", "BEGIN:VALARM\r\n" }[rnd.Next(7)])); break;
            }
        }
        return b.ToArray();
    }
}
