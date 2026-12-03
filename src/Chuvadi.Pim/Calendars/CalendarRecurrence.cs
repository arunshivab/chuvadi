using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>One occurrence of a repeating item.</summary>
public sealed class CalendarOccurrence
{
    internal CalendarOccurrence(DateTime originalStart, ResolvedTime start, ResolvedTime? end, CalendarItem? overrideItem)
    {
        OriginalStart = originalStart;
        Start = start;
        End = end;
        Override = overrideItem;
    }

    /// <summary>The start the rule gives (wall clock, in DTSTART's zone), which a RECURRENCE-ID refers to.</summary>
    public DateTime OriginalStart { get; }
    /// <summary>The start: the rule's, or the overriding item's.</summary>
    public ResolvedTime Start { get; }
    /// <summary>The end, or null when the item has neither DTEND/DUE nor DURATION.</summary>
    public ResolvedTime? End { get; }
    /// <summary>The item (same UID, with RECURRENCE-ID) that replaces this occurrence, or null.</summary>
    public CalendarItem? Override { get; }
}

/// <summary>The result of <see cref="CalendarRecurrence.Expand"/>.</summary>
public sealed class OccurrenceResult
{
    internal OccurrenceResult(IReadOnlyList<CalendarOccurrence> occurrences, bool truncated, string? reason)
    {
        Occurrences = occurrences;
        Truncated = truncated;
        Reason = reason;
    }

    /// <summary>The occurrences that overlap the window, in order.</summary>
    public IReadOnlyList<CalendarOccurrence> Occurrences { get; }
    /// <summary>True when MaxOccurrences or MaxRecurrenceIterations stopped the expansion before the window ended.</summary>
    public bool Truncated { get; }
    /// <summary>Why the expansion stopped early or could not run, or null.</summary>
    public string? Reason { get; }
}

/// <summary>
/// The repetition of a VEVENT, VTODO or VJOURNAL: its RRULEs, RDATEs, EXDATEs (and the old EXRULEs), parsed.
/// The recurrence set is DTSTART plus the rules' instances (COUNT includes DTSTART) plus RDATE, minus EXDATE and EXRULE
/// instances (RFC 5545 §3.8.5).
/// </summary>
public sealed class CalendarRecurrence
{
    internal CalendarRecurrence(CalendarItem owner) { Owner = owner; }

    /// <summary>The item that repeats.</summary>
    public CalendarItem Owner { get; }
    public IReadOnlyList<RecurrenceRule> Rules => RuleList;
    /// <summary>EXRULE (RFC 2445; removed in RFC 5545 but still written by some tools).</summary>
    public IReadOnlyList<RecurrenceRule> ExceptionRules => ExRuleList;
    /// <summary>RDATE values (a PERIOD gives its start).</summary>
    public IReadOnlyList<CalendarDateTime> ExtraDates => RDateList;
    /// <summary>EXDATE values.</summary>
    public IReadOnlyList<CalendarDateTime> ExceptionDates => ExDateList;

    internal List<RecurrenceRule> RuleList { get; } = new();
    internal List<RecurrenceRule> ExRuleList { get; } = new();
    internal List<CalendarDateTime> RDateList { get; } = new();
    internal List<CalendarDateTime> ExDateList { get; } = new();

    /// <summary>
    /// The repetition in plain English (D-427 Q13), e.g. "Every week on Monday and Wednesday, until 31 Dec 2026; also
    /// 2 more dates; except 1 date". English only; the parsed rules are public for other languages.
    /// </summary>
    public string ToDisplayText()
    {
        var sb = new StringBuilder();
        foreach (RecurrenceRule r in RuleList)
        {
            if (sb.Length > 0) sb.Append("; and ");
            sb.Append(r.ToDisplayText());
        }
        if (sb.Length == 0) sb.Append(RDateList.Count == 1 ? "On 1 more date" : $"On {RDateList.Count} more dates");
        else if (RDateList.Count > 0) sb.Append(RDateList.Count == 1 ? "; also 1 more date" : $"; also {RDateList.Count} more dates");
        if (ExDateList.Count > 0) sb.Append(ExDateList.Count == 1 ? "; except 1 date" : $"; except {ExDateList.Count} dates");
        if (ExRuleList.Count > 0) sb.Append("; except where another rule says");
        return sb.ToString();
    }

    /// <summary>
    /// The occurrences that overlap [<paramref name="from"/>, <paramref name="to"/>), with overrides applied, bounded by
    /// <see cref="CalendarTimeOptions.MaxOccurrences"/> and <see cref="CalendarTimeOptions.MaxRecurrenceIterations"/>.
    /// All-day and floating items (without a <see cref="CalendarTimeOptions.FloatingTimeZone"/>) are compared by their
    /// wall-clock values against the window's UTC values.
    /// </summary>
    public OccurrenceResult Expand(DateTimeOffset from, DateTimeOffset to, CalendarTimeResolver resolver, CancellationToken cancellationToken = default)
    {
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));
        if (Owner.Start is not CalendarDateTime start) return new OccurrenceResult(Array.Empty<CalendarOccurrence>(), false, "The item has no DTSTART.");
        CalendarTimeOptions o = resolver.Options;
        var budget = new Budget(o.MaxRecurrenceIterations);

        // Each instance is placed on one time line: the UTC instant when the start resolves, else its wall-clock value.
        ResolvedTime startResolved = resolver.Resolve(start);
        bool instantMode = startResolved.Instant is not null;
        DateTime Key(CalendarDateTime v)
        {
            if (!instantMode) return v.Value;
            ResolvedTime r = resolver.Resolve(v);
            return r.Instant is DateTimeOffset i ? i.UtcDateTime : v.Value;
        }
        CalendarDateTime AsStartKind(DateTime local) => new(start.Kind, local, start.TimeZoneId, Format(local, start));
        DateTime LocalKey(DateTime local) => Key(AsStartKind(local));

        DateTime windowFrom = instantMode ? from.UtcDateTime : from.DateTime;
        DateTime windowTo = instantMode ? to.UtcDateTime : to.DateTime;

        // Length of one occurrence.
        TimeSpan? exact = null;
        long nominalDays = 0;
        if (Owner.EndValue is CalendarDateTime end)
        {
            if (instantMode && resolver.Resolve(end).Instant is DateTimeOffset ei) exact = ei.UtcDateTime - startResolved.Instant!.Value.UtcDateTime;
            else if (start.IsDate && end.IsDate) nominalDays = (end.Value - start.Value).Days;
            else exact = end.Value - start.Value;
        }
        else if (Owner.FindProperty("DURATION") is CalendarProperty dp && CalendarDuration.Parse(dp.Value) is CalendarDuration dur)
        {
            int sign = dur.IsNegative ? -1 : 1;
            nominalDays = sign * Math.Min(dur.TotalDays, 3_700_000);
            exact = dur.ExactPart is TimeSpan ex ? (sign < 0 ? -ex : ex) : null;
        }
        bool hasLength = Owner.EndValue is not null || Owner.FindProperty("DURATION") is not null;

        DateTime? notBefore = null;
        try
        {
            TimeSpan back = TimeSpan.FromDays(Math.Min(Math.Abs(nominalDays) + 3, 3_000_000)) + (exact is TimeSpan e2 ? e2.Duration() : TimeSpan.Zero);
            notBefore = from.DateTime - back;
        }
        catch (ArgumentOutOfRangeException) { notBefore = null; }

        // Streams: DTSTART, each rule, RDATEs. EXDATEs and EXRULE instances are removed.
        var streams = new List<IEnumerator<DateTime>>();
        streams.Add(new List<DateTime> { start.Value }.GetEnumerator());
        string? reason = null;
        foreach (RecurrenceRule r in RuleList)
        {
            if (!r.IsValid) { reason ??= "A rule cannot be read: " + r.Problem; continue; }
            if (!r.IsSupported) { reason ??= "A rule uses a calendar scale that is not expanded (" + r.Scale + ")."; continue; }
            streams.Add(Bounded(r, start, notBefore, budget, LocalKey, cancellationToken).GetEnumerator());
        }
        var rdates = new List<DateTime>();
        foreach (CalendarDateTime d in RDateList)
            rdates.Add(d.Kind == start.Kind && d.TimeZoneId == start.TimeZoneId ? d.Value : FromKey(Key(d), resolver, start, instantMode));
        rdates.Sort();
        streams.Add(rdates.GetEnumerator());

        var excluded = new HashSet<DateTime>();
        var excludedDays = new HashSet<DateTime>(); // EXDATE;VALUE=DATE on a date-time item: the whole day
        foreach (CalendarDateTime d in ExDateList)
        {
            if (start.IsDate) excluded.Add(d.Value.Date);
            else if (d.IsDate) excludedDays.Add(d.Value.Date);
            else excluded.Add(Key(d));
        }
        var exRuleSets = new List<HashSet<DateTime>>();
        foreach (RecurrenceRule r in ExRuleList)
        {
            if (!r.IsValid || !r.IsSupported) continue;
            var set = new HashSet<DateTime>();
            foreach (DateTime t in Bounded(r, start, notBefore, budget, LocalKey, cancellationToken))
            {
                DateTime k = LocalKey(t);
                if (k >= windowTo) break;
                set.Add(k);
            }
            exRuleSets.Add(set);
        }

        // Overrides by the instant (or wall clock) of their RECURRENCE-ID.
        var overrides = new Dictionary<DateTime, CalendarItem>();
        foreach (CalendarItem ov in Owner.Overrides)
            if (ov.RecurrenceId is CalendarDateTime rid) overrides[start.IsDate ? rid.Value.Date : Key(rid)] = ov;
        var usedOverrides = new HashSet<CalendarItem>();

        var heads = new List<(DateTime Key, DateTime Local, int Stream)>();
        for (int i = 0; i < streams.Count; i++)
            if (streams[i].MoveNext()) heads.Add((LocalKey(streams[i].Current), streams[i].Current, i));

        var result = new List<CalendarOccurrence>();
        bool truncated = false;
        DateTime? last = null;
        while (heads.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int best = 0;
            for (int i = 1; i < heads.Count; i++) if (heads[i].Key < heads[best].Key) best = i;
            var (key, local, stream) = heads[best];
            if (streams[stream].MoveNext()) heads[best] = (LocalKey(streams[stream].Current), streams[stream].Current, stream);
            else heads.RemoveAt(best);

            if (key >= windowTo) break;
            if (last == key) continue;
            last = key;
            DateTime exKey = start.IsDate ? local.Date : key;
            if (excluded.Contains(exKey) || excludedDays.Contains(local.Date)) continue;
            bool inExRule = false;
            foreach (HashSet<DateTime> s in exRuleSets) if (s.Contains(key)) { inExRule = true; break; }
            if (inExRule) continue;

            overrides.TryGetValue(exKey, out CalendarItem? ov);
            CalendarOccurrence occ = Occurrence(local, ov, start, resolver, exact, nominalDays, hasLength);
            if (ov is not null) usedOverrides.Add(ov);
            if (!Overlaps(occ, instantMode, windowFrom, windowTo)) continue;
            if (o.MaxOccurrences is int max && result.Count >= max) { truncated = true; reason ??= $"MaxOccurrences ({max}) reached."; break; }
            result.Add(occ);
        }
        if (budget.Exhausted) { truncated = true; reason ??= "MaxRecurrenceIterations reached: the rule was stopped."; }

        // Overrides moved into the window from an occurrence that was not reached.
        foreach (CalendarItem ov in Owner.Overrides)
        {
            if (usedOverrides.Contains(ov) || ov.RecurrenceId is not CalendarDateTime rid) continue;
            DateTime exKey = start.IsDate ? rid.Value.Date : Key(rid);
            if (excluded.Contains(exKey)) continue;
            CalendarOccurrence occ = Occurrence(rid.Value, ov, start, resolver, exact, nominalDays, hasLength);
            if (Overlaps(occ, instantMode, windowFrom, windowTo) && (o.MaxOccurrences is not int m || result.Count < m)) result.Add(occ);
        }
        result.Sort((a, b) => SortKey(a, instantMode).CompareTo(SortKey(b, instantMode)));
        return new OccurrenceResult(result, truncated, reason);
    }

    /// <summary>One rule's instances with COUNT (DTSTART counted as the first) and UNTIL applied.</summary>
    private static IEnumerable<DateTime> Bounded(RecurrenceRule r, CalendarDateTime start, DateTime? notBefore, Budget budget,
        Func<DateTime, DateTime> key, CancellationToken ct)
    {
        int count = 0;
        bool first = true;
        DateTime? untilKey = null;
        if (r.Until is CalendarDateTime u)
            untilKey = u.Kind == CalendarDateTimeKind.Utc && start.Kind is CalendarDateTimeKind.Zoned or CalendarDateTimeKind.Utc
                ? u.Value : (DateTime?)null;
        foreach (DateTime t in RecurrenceEngine.Instances(r, start.Value, start.IsDate, notBefore, budget, ct))
        {
            if (first && t != start.Value) count++; // DTSTART always counts as the first occurrence (RFC 5545 §3.8.5.3)
            first = false;
            if (r.Until is CalendarDateTime until)
            {
                if (untilKey is DateTime uk ? key(t) > uk : (until.IsDate ? t.Date > until.Value.Date : t > until.Value)) yield break;
            }
            count++;
            if (r.Count is int c && count > c) yield break;
            yield return t;
        }
    }

    private static CalendarOccurrence Occurrence(DateTime local, CalendarItem? ov, CalendarDateTime start, CalendarTimeResolver resolver,
        TimeSpan? exact, long nominalDays, bool hasLength)
    {
        if (ov is not null && ov.Start is CalendarDateTime os)
        {
            ResolvedTime s2 = resolver.Resolve(os);
            ResolvedTime? e2 = ov.EndValue is CalendarDateTime oe ? resolver.Resolve(oe) : null;
            if (e2 is null && ov.FindProperty("DURATION") is not null && s2.Instant is DateTimeOffset si
                && CalendarDuration.Parse(ov.FindProperty("DURATION")!.Value) is CalendarDuration od && od.ExactPart is TimeSpan ox)
            {
                DateTimeOffset ei = si.AddDays(od.IsNegative ? -od.TotalDays : od.TotalDays) + (od.IsNegative ? -ox : ox);
                e2 = new ResolvedTime(new CalendarDateTime(CalendarDateTimeKind.Utc, ei.UtcDateTime, null, ei.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture)), ei, TimeSource.Utc, null);
            }
            return new CalendarOccurrence(local, s2, e2, ov);
        }
        var sv = new CalendarDateTime(start.Kind, local, start.TimeZoneId, Format(local, start));
        ResolvedTime sr = resolver.Resolve(sv);
        if (!hasLength) return new CalendarOccurrence(local, sr, null, null);
        ResolvedTime er;
        try
        {
            if (sr.Instant is DateTimeOffset i)
            {
                // Nominal days on the wall clock, then the exact part.
                DateTime endLocal = local.AddDays(nominalDays);
                ResolvedTime mid = resolver.Resolve(new CalendarDateTime(start.Kind, endLocal, start.TimeZoneId, Format(endLocal, start)));
                DateTimeOffset ei = (mid.Instant ?? i.AddDays(nominalDays)) + (exact ?? TimeSpan.Zero);
                er = new ResolvedTime(new CalendarDateTime(CalendarDateTimeKind.Utc, ei.UtcDateTime, null, ei.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture)), ei, TimeSource.Utc, null);
            }
            else
            {
                DateTime endLocal = local.AddDays(nominalDays) + (exact ?? TimeSpan.Zero);
                var ev = new CalendarDateTime(start.IsDate && exact is null ? CalendarDateTimeKind.Date : start.Kind == CalendarDateTimeKind.Date ? CalendarDateTimeKind.Floating : start.Kind,
                    endLocal, start.TimeZoneId, Format(endLocal, start));
                er = resolver.Resolve(ev);
            }
        }
        catch (ArgumentOutOfRangeException) { return new CalendarOccurrence(local, sr, null, null); }
        return new CalendarOccurrence(local, sr, er, null);
    }

    private static bool Overlaps(CalendarOccurrence occ, bool instantMode, DateTime from, DateTime to)
    {
        DateTime s = SortKey(occ, instantMode);
        DateTime e = occ.End is ResolvedTime er ? (instantMode && er.Instant is DateTimeOffset i ? i.UtcDateTime : er.Value.Value) : s;
        if (s >= to) return false;
        return e > from || s >= from;
    }

    private static DateTime SortKey(CalendarOccurrence occ, bool instantMode)
        => instantMode && occ.Start.Instant is DateTimeOffset i ? i.UtcDateTime : occ.Start.Value.Value;

    private static DateTime FromKey(DateTime key, CalendarTimeResolver resolver, CalendarDateTime start, bool instantMode)
    {
        if (!instantMode) return key;
        // An RDATE in another zone (or UTC): find the wall-clock value in DTSTART's zone with the same instant.
        ResolvedTime sr = resolver.Resolve(start);
        TimeSpan offset = sr.Instant?.Offset ?? TimeSpan.Zero;
        DateTime guess = key + offset;
        for (int i = 0; i < 3; i++)
        {
            ResolvedTime r = resolver.Resolve(new CalendarDateTime(start.Kind, guess, start.TimeZoneId, Format(guess, start)));
            if (r.Instant is not DateTimeOffset ri) break;
            TimeSpan diff = key - ri.UtcDateTime;
            if (diff == TimeSpan.Zero) break;
            guess += diff;
        }
        return guess;
    }

    internal static string Format(DateTime local, CalendarDateTime like)
        => like.IsDate ? local.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture)
            : local.ToString("yyyyMMdd'T'HHmmss", System.Globalization.CultureInfo.InvariantCulture) + (like.Kind == CalendarDateTimeKind.Utc ? "Z" : "");
}
