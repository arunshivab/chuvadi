using Chuvadi.Pim.Calendars;

namespace Chuvadi.Pim.Tests;

/// <summary>0.3.0 (D-529): the value factories and the recurrence-rule builder the organiser model uses.</summary>
public class OrganizerValueTests
{
    [Fact]
    public void Date_time_factories_write_the_RFC_forms_and_refuse_what_cannot_be_written()
    {
        Assert.Equal("20270105T090000Z", CalendarDateTime.Utc(new DateTime(2027, 1, 5, 9, 0, 0, DateTimeKind.Utc)).Raw);
        Assert.Equal("20270105T090000", CalendarDateTime.Zoned(new DateTime(2027, 1, 5, 9, 0, 0), "Asia/Kolkata").Raw);
        Assert.Equal(CalendarDateTimeKind.Floating, CalendarDateTime.Floating(new DateTime(2027, 1, 5, 9, 0, 0)).Kind);
        Assert.Equal("20270105", CalendarDateTime.Date(new DateOnly(2027, 1, 5)).Raw);
        Assert.Throws<ArgumentException>(() => CalendarDateTime.Utc(new DateTime(2027, 1, 5, 9, 0, 0, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>(() => CalendarDateTime.Floating(new DateTime(2027, 1, 5, 9, 0, 0).AddMilliseconds(1)));
    }

    [Fact]
    public void Durations_are_built_in_RFC_form()
    {
        Assert.Equal("P1DT2H3M4S", CalendarDuration.Create(1, 2, 3, 4).Raw);
        Assert.Equal("PT0S", CalendarDuration.Create(0).Raw);
        Assert.Equal("-PT15M", CalendarDuration.FromTimeSpan(TimeSpan.FromMinutes(-15)).Raw);
        Assert.Throws<ArgumentException>(() => CalendarDuration.FromTimeSpan(TimeSpan.FromMilliseconds(5)));
    }

    [Fact]
    public void The_rule_builder_writes_parts_in_RFC_order_and_refuses_bad_values()
    {
        var b = new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Monthly) { Interval = 2, Count = 6, WeekStart = DayOfWeek.Monday };
        b.ByDay.Add((-1, DayOfWeek.Friday));
        b.ByMonth.Add(3);
        RecurrenceRule r = b.Build();
        Assert.True(r.IsValid);
        Assert.Equal(b.ToText(), r.Raw);
        Assert.Contains("FREQ=MONTHLY", r.Raw);
        Assert.Contains("BYDAY=-1FR", r.Raw);

        var bad = new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Daily);
        bad.ByMonthDay.Add(32);
        Assert.ThrowsAny<ArgumentException>(() => bad.Build());
        var both = new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Daily) { Count = 2, Until = CalendarDateTime.Date(new DateOnly(2027, 2, 1)) };
        Assert.Throws<ArgumentException>(() => both.Build());
        var zoned = new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Daily) { Until = CalendarDateTime.Zoned(new DateTime(2027, 2, 1, 9, 0, 0), "Asia/Kolkata") };
        Assert.Throws<ArgumentException>(() => zoned.Build());

        var skip = new RecurrenceRuleBuilder(RecurrenceFrequencyValue.Monthly) { Skip = RecurrenceSkipValue.Forward };
        skip.ByMonthDay.Add(31);
        Assert.Contains("RSCALE=GREGORIAN", skip.Build().Raw);
        Assert.Contains("SKIP=FORWARD", skip.Build().Raw);
    }

    [Fact]
    public void Rule_text_is_refused_when_it_is_not_a_rule_this_library_writes_as_given()
    {
        Assert.Equal("FREQ=WEEKLY;COUNT=3", RecurrenceRule.FromText("FREQ=WEEKLY;COUNT=3").Raw);
        Assert.Throws<ArgumentException>(() => RecurrenceRule.FromText("COUNT=3"));
        Assert.Throws<ArgumentException>(() => RecurrenceRule.FromText("FREQ=DAILY;X-NAME=1"));
        Assert.Throws<ArgumentException>(() => RecurrenceRule.FromText("FREQ=DAILY\r\nX:1"));
    }
}
