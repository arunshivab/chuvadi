using System;
using System.Collections.Generic;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>A STANDARD or DAYLIGHT part of a VTIMEZONE (RFC 5545 §3.6.5).</summary>
public sealed class CalendarTimeZoneObservance : CalendarComponent
{
    internal CalendarTimeZoneObservance(string name) : base(name) { }

    /// <summary>True for DAYLIGHT.</summary>
    public bool IsDaylight => string.Equals(Name, "DAYLIGHT", StringComparison.OrdinalIgnoreCase);
    /// <summary>DTSTART: the first onset, in local time before the change.</summary>
    public CalendarDateTime? Start => DateTimeValue("DTSTART");
    public TimeSpan? OffsetFrom => FindProperty("TZOFFSETFROM") is CalendarProperty p ? UtcOffsetValue.Parse(p.Value) : null;
    public TimeSpan? OffsetTo => FindProperty("TZOFFSETTO") is CalendarProperty p ? UtcOffsetValue.Parse(p.Value) : null;
    public IReadOnlyList<string> Names
    {
        get
        {
            var r = new List<string>();
            foreach (CalendarProperty p in FindProperties("TZNAME")) r.Add(p.Value);
            return r;
        }
    }
    /// <summary>RRULE of the onsets, or null.</summary>
    public RecurrenceRule? Rule { get; internal set; }
}

/// <summary>A VTIMEZONE: the zone a TZID names, with its observances, as the file defines it.</summary>
public sealed class CalendarTimeZone : CalendarComponent
{
    internal CalendarTimeZone(string name) : base(name) { }

    /// <summary>TZID as written.</summary>
    public string? TimeZoneId => Text("TZID");
    public IReadOnlyList<CalendarTimeZoneObservance> Observances => Children<CalendarTimeZoneObservance>();

    // ---- evaluation -------------------------------------------------------------------------------------------

    private readonly object _sync = new();
    private List<Transition>? _transitions;
    private int _computedToYear = int.MinValue;
    private bool _complete;
    private bool _failed; // evaluation failed once (budget, or no usable observance): every later call is answered at once

    internal readonly record struct Transition(DateTime Utc, TimeSpan From, TimeSpan To);

    /// <summary>
    /// The transitions (onsets) up to the end of <paramref name="year"/>, computed lazily from DTSTART, RRULE and
    /// RDATE of every observance. Null when the zone cannot be evaluated (no usable observance, or the budget ran out).
    /// </summary>
    internal List<Transition>? TransitionsThrough(int year, long? budgetSteps)
    {
        lock (_sync)
        {
            if (_failed) return null;
            if (_transitions is not null && (_complete || year <= _computedToYear)) return _transitions;
            int target = Math.Min(9998, Math.Max(year, _computedToYear) + 1);
            var list = new List<Transition>();
            var budget = new Budget(budgetSteps);
            bool infinite = false;
            foreach (CalendarTimeZoneObservance o in Observances)
            {
                if (o.Start is not CalendarDateTime s || o.OffsetFrom is not TimeSpan from || o.OffsetTo is not TimeSpan to) continue;
                DateTime local = s.Value;
                var onsets = new SortedSet<DateTime> { local };
                foreach (CalendarProperty rd in o.FindProperties("RDATE"))
                    foreach (CalendarDateTime d in ParseDateList(rd, out _))
                        onsets.Add(d.Kind == CalendarDateTimeKind.Utc ? d.Value + from : d.Value);
                if (o.Rule is RecurrenceRule rule && rule.IsValid && rule.IsSupported)
                {
                    int n = 0;
                    foreach (DateTime t in RecurrenceEngine.Instances(rule, local, false, null, budget, default))
                    {
                        if (t.Year > target) { infinite = true; break; }
                        if (rule.Until is CalendarDateTime u && (u.Kind == CalendarDateTimeKind.Utc ? t - from > u.Value : t > u.Value)) break;
                        n++;
                        if (rule.Count is int c && n > c) break;
                        onsets.Add(t);
                    }
                    if (budget.Exhausted) { _failed = true; return _transitions = null; }
                }
                foreach (DateTime t in onsets) list.Add(new Transition(t - from, from, to));
            }
            if (list.Count == 0) { _failed = true; return null; }
            list.Sort((a, b) => a.Utc.CompareTo(b.Utc));
            _transitions = list;
            _computedToYear = target;
            _complete = !infinite;
            return list;
        }
    }

    /// <summary>The UTC offset in force at a UTC instant, or null.</summary>
    internal TimeSpan? OffsetAtUtc(DateTime utc, long? budget)
    {
        List<Transition>? t = TransitionsThrough(utc.Year + 1, budget);
        if (t is null) return null;
        int lo = 0, hi = t.Count - 1, found = -1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (t[mid].Utc <= utc) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        return found < 0 ? t[0].From : t[found].To;
    }

    /// <summary>
    /// The UTC instant for a local time in this zone (RFC 5545 §3.3.5): a time that occurs twice is the first one; a
    /// time in a gap uses the offset before the gap. Null when the zone cannot be evaluated.
    /// </summary>
    internal DateTime? LocalToUtc(DateTime local, long? budget, out TimeSpan offset)
    {
        offset = default;
        List<Transition>? t = TransitionsThrough(local.Year + 1, budget);
        if (t is null) return null;
        var offsets = new HashSet<TimeSpan>();
        foreach (Transition x in t) { offsets.Add(x.From); offsets.Add(x.To); }
        DateTime? best = null;
        foreach (TimeSpan o in offsets)
        {
            DateTime u;
            try { u = local - o; } catch (ArgumentOutOfRangeException) { continue; }
            if (OffsetAtUtc(u, budget) == o && (best is null || u < best)) { best = u; offset = o; }
        }
        if (best is not null) return best;
        // In a gap: the transition whose local "before" and "after" times surround the time.
        foreach (Transition x in t)
        {
            if (local >= x.Utc + x.From && local < x.Utc + x.To)
            {
                offset = x.From;
                return local - x.From;
            }
        }
        return null;
    }
}
