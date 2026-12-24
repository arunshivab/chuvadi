using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Tests;

/// <summary>
/// 0.3.0 r6 (D-635): Auditor-2's findings on r5 (pim-0.3.0-r5-auditor2-check.md), R5-1 and R5-2. Every test here fails
/// on r5 (zip 934093e1…ec73).
/// </summary>
public class OrganizerAuditR6Tests
{
    private static CalendarInviteOptions Options() => new("-//Test//Organiser//EN", new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero));

    private static InviteComponent Alarm(params InviteComponent[] inside)
    {
        var a = new InviteComponent("VALARM");
        a.Properties.Add(new InviteProperty("ACTION", "AUDIO"));
        a.Properties.Add(new InviteProperty("TRIGGER", "-PT5M"));
        foreach (InviteComponent c in inside) a.Components.Add(c);
        return a;
    }

    /// <summary>The same invite through all four writers (as in Auditor-2's PIM-3 check).</summary>
    private static IEnumerable<(string Writer, Func<CalendarMessage> Write)> AllWriters(InviteComponent component)
    {
        CalendarInvite Request() { CalendarInvite i = OrganizerWriterTests.Meeting(1); i.AdditionalComponents.Add(component); return i; }
        CalendarInvite Published() { CalendarInvite i = Request(); i.Attendees.Clear(); return i; }
        yield return ("Request", () => CalendarInviteWriter.Request(Request(), Options()));
        yield return ("Cancel", () => CalendarInviteWriter.Cancel(Request(), Options()));
        yield return ("File", () => CalendarFileWriter.Write(new[] { Request() }, Options()));
        yield return ("Publish", () => CalendarFileWriter.Publish(new[] { Published() }, Options()));
    }

    // ---------- R5-1: an alarm inside an alarm is refused, with the path, in every writer ----------

    [Fact]
    public void R5_1_an_alarm_inside_an_alarm_is_refused_by_every_writer_with_the_path_named()
    {
        foreach ((string writer, Func<CalendarMessage> write) in AllWriters(Alarm(Alarm())))
        {
            if (writer == "Cancel") continue; // a CANCEL leaves alarms out (RFC 5546), checked below
            var ex = Assert.Throws<PimWriteException>(() => write());
            Assert.True(ex.Problem == PimWriteProblem.InvalidValue, writer);
            Assert.Contains("VEVENT > VALARM > VALARM", ex.Message);
        }
        // The CANCEL checks the invite before leaving alarms out: refused there too.
        var cancel = Assert.Throws<PimWriteException>(() => AllWriters(Alarm(Alarm())).Single(w => w.Writer == "Cancel").Write());
        Assert.Contains("VEVENT > VALARM > VALARM", cancel.Message);
    }

    [Fact]
    public void R5_1_an_alarm_inside_an_x_component_is_still_written()
    {
        var wrap = new InviteComponent("X-WRAP");
        wrap.Components.Add(Alarm());
        foreach ((string writer, Func<CalendarMessage> write) in AllWriters(wrap))
            if (writer != "Cancel") Assert.Contains("BEGIN:X-WRAP\r\nBEGIN:VALARM", write().Text);
        // An X- component inside an alarm is not an alarm inside an alarm.
        var plain = new InviteComponent("X-NOTE");
        plain.Properties.Add(InviteProperty.Text("X-K", "v"));
        Assert.Contains("BEGIN:X-NOTE", AllWriters(Alarm(plain)).First().Write().Text);
    }

    // ---------- R5-2: "An" before a vowel ----------

    [Fact]
    public void R5_2_the_refusal_says_an_before_a_vowel_and_a_before_a_consonant()
    {
        CalendarInvite inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(new InviteComponent("AVAILABLE"));
        var ex = Assert.Throws<PimWriteException>(() => CalendarInviteWriter.Request(inv, Options()));
        Assert.StartsWith("An AVAILABLE cannot be inside a VEVENT", ex.Message);
        inv = OrganizerWriterTests.Meeting();
        inv.AdditionalComponents.Add(new InviteComponent("VTODO"));
        ex = Assert.Throws<PimWriteException>(() => CalendarInviteWriter.Request(inv, Options()));
        Assert.StartsWith("A VTODO cannot be inside a VEVENT", ex.Message);
    }
}
