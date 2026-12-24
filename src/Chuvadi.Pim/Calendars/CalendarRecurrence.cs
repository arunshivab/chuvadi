using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>One occurrence of a repeating item.</summary>
public sealed class CalendarOccurrence
{
    internal CalendarOccurrence(DateTime originalStart, ResolvedTime start, ResolvedTime? end, CalendarItem? overrideItem, CalendarItem? range = null)
    {
        OriginalStart = originalStart;
        Start = start;
        End = end;
        Override = overrideItem;
        Range = range;
    }

    /// <summary>
    /// The earlier override with RANGE=THISANDFUTURE whose change this occurrence follows, or null.
    /// Its <see cref="Start"/> and <see cref="End"/> are moved by that override's change of time and take its length
    /// (RFC 5545 §3.8.4.4); its other properties (SUMMARY, LOCATION …) are the range override's. <see cref="OriginalStart"/>
    /// is still the rule's start, which a RECURRENCE-ID refers to. New in 0.3.0.
    /// </summary>
    public CalendarItem? Range { get; }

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
    internal OccurrenceResult(IReadOnlyList<CalendarOccurrence> occurrences, bool truncated, string? reason, IReadOnlyList<PimWarning> warnings,
        long warningsNotRecorded)
    {
        WarningsNotRecorded = warningsNotRecorded;
        Occurrences = occurrences;
        Truncated = truncated;
        Reason = reason;
        Warnings = warnings;
    }

    /// <summary>The occurrences that overlap the window, in order.</summary>
    public IReadOnlyList<CalendarOccurrence> Occurrences { get; }
    /// <summary>True when MaxOccurrences or MaxRecurrenceIterations stopped the expansion before the window ended.</summary>
    public bool Truncated { get; }
    /// <summary>Why the expansion stopped early or could not run, or null. The first of the <see cref="PimWarningCode.ExpansionIncomplete"/> warnings.</summary>
    public string? Reason { get; }
    /// <summary>
    /// Everything the expansion could not do as the file asks, in the order met (D-507): every reason it stopped or could
    /// not run (<see cref="PimWarningCode.ExpansionIncomplete"/>, the first of them also in <see cref="Reason"/>), and
    /// overrides, rule parts and ends it could not apply. At most <see cref="CalendarRecurrence.MaxExpandWarnings"/>
    /// are listed; see <see cref="WarningsNotRecorded"/>.
    /// </summary>
    public IReadOnlyList<PimWarning> Warnings { get; }
    /// <summary>How many warnings were not listed because <see cref="Warnings"/> was full.</summary>
    public long WarningsNotRecorded { get; }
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
    /// <summary>RDATE values (a PERIOD gives its start; the whole period is in <see cref="ExtraPeriods"/>).</summary>
    public IReadOnlyList<CalendarDateTime> ExtraDates => RDateList;
    /// <summary>
    /// The RDATE values written as periods (RDATE;VALUE=PERIOD), in file order. Their starts are also in
    /// <see cref="ExtraDates"/>. An occurrence that comes from a period ends at the period's end, or its start plus its
    /// duration (RFC 5545 §3.8.5.2).
    /// </summary>
    public IReadOnlyList<CalendarPeriod> ExtraPeriods => RPeriodList;
    /// <summary>EXDATE values.</summary>
    public IReadOnlyList<CalendarDateTime> ExceptionDates => ExDateList;

    internal List<RecurrenceRule> RuleList { get; } = new();
    internal List<RecurrenceRule> ExRuleList { get; } = new();
    internal List<CalendarDateTime> RDateList { get; } = new();
    internal List<CalendarPeriod> RPeriodList { get; } = new();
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

    /// <summary>The most warnings one <see cref="Expand"/> lists; the rest are counted in <see cref="OccurrenceResult.WarningsNotRecorded"/>.</summary>
    public const int MaxExpandWarnings = 1000;

    /// <summary>
    /// The occurrences that overlap [<paramref name="from"/>, <paramref name="to"/>), with overrides applied, bounded by
    /// <see cref="CalendarTimeOptions.MaxOccurrences"/> and <see cref="CalendarTimeOptions.MaxRecurrenceIterations"/>.
    /// All-day and floating items (without a <see cref="CalendarTimeOptions.FloatingTimeZone"/>) are compared by their
    /// wall-clock values against the window's UTC values. What could not be applied is in <see cref="OccurrenceResult.Warnings"/>.
    /// </summary>
    public OccurrenceResult Expand(DateTimeOffset from, DateTimeOffset to, CalendarTimeResolver resolver, CancellationToken cancellationToken = default)
        => ExpandCore(from, to, resolver, renderRange: true, cancellationToken);

    /// <summary>A RANGE=THISANDFUTURE override, ready to apply to the later instances (0.3.0): its wall-clock move and its length.</summary>
    private sealed record RangeRule(DateTime Key, CalendarItem Item, TimeSpan Shift, Length Length);

    /// <summary><paramref name="renderRange"/> false reads THISANDFUTURE overrides as 0.2.0 did (own instance only): the REPLY writer finds an occurrence by its rule start that way.</summary>
    internal OccurrenceResult ExpandCore(DateTimeOffset from, DateTimeOffset to, CalendarTimeResolver resolver, bool renderRange,
        CancellationToken cancellationToken = default)
    {
        if (resolver is null) throw new ArgumentNullException(nameof(resolver));
        var warnings = new List<PimWarning>();
        long notListed = 0;
        string? reason = null;
        void Warn(PimWarningCode code, int? line, string message)
        {
            if (warnings.Count < MaxExpandWarnings) warnings.Add(new PimWarning(code, line, message));
            else notListed++;
        }
        void Stop(string why)
        {
            reason ??= why;
            Warn(PimWarningCode.ExpansionIncomplete, null, why);
        }

        if (Owner.Start is not CalendarDateTime start)
        {
            Stop("The item has no DTSTART.");
            return new OccurrenceResult(Array.Empty<CalendarOccurrence>(), false, reason, warnings, notListed);
        }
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
        var length = Length.Of(Owner, start, startResolved, resolver, instantMode);

        DateTime? notBefore = null;
        try
        {
            TimeSpan back = TimeSpan.FromDays(Math.Min(Math.Abs(length.NominalDays) + 3, 3_000_000)) + (length.Exact is TimeSpan e2 ? e2.Duration() : TimeSpan.Zero);
            foreach (CalendarPeriod pr in RPeriodList) // a long period that starts before the window can still overlap it
                if (pr.End is CalendarDateTime pe && pe.Value - pr.Start.Value is TimeSpan pl && pl > back) back = pl + TimeSpan.FromDays(3);
                else if (pr.Duration is CalendarDuration pd && TimeSpan.FromDays(Math.Min(pd.TotalDays + 3, 3_000_000)) + (pd.ExactPart ?? TimeSpan.Zero) is TimeSpan dl && dl > back) back = dl;
            notBefore = from.DateTime - back;
        }
        catch (ArgumentOutOfRangeException) { notBefore = null; }
        catch (OverflowException) { notBefore = null; }

        // Streams: DTSTART, each rule, RDATEs. EXDATEs and EXRULE instances are removed.
        var streams = new List<IEnumerator<DateTime>>();
        streams.Add(new List<DateTime> { start.Value }.GetEnumerator());
        bool leapSecond = false;
        foreach (RecurrenceRule r in RuleList)
        {
            if (!r.IsValid) { Stop("A rule cannot be read: " + r.Problem); continue; }
            if (!r.IsSupported) { Stop("A rule uses a calendar scale that is not expanded (" + r.Scale + ")."); continue; }
            if (!start.IsDate) foreach (int sec in r.BySecond) if (sec == 60) leapSecond = true;
            streams.Add(Bounded(r, start, notBefore, budget, LocalKey, cancellationToken).GetEnumerator());
        }
        if (leapSecond) Warn(PimWarningCode.LeapSecondSkipped, null, "BYSECOND=60 (a leap second) cannot be represented; those instances are left out.");
        var rdates = new List<DateTime>();
        foreach (CalendarDateTime d in RDateList)
            rdates.Add(d.Kind == start.Kind && d.TimeZoneId == start.TimeZoneId ? d.Value : FromKey(Key(d), resolver, start, instantMode));
        rdates.Sort();
        streams.Add(rdates.GetEnumerator());

        // RDATE periods by the instant (or wall clock) of their start: those occurrences end at the period's end.
        var periods = new Dictionary<DateTime, CalendarPeriod>();
        foreach (CalendarPeriod pr in RPeriodList) periods.TryAdd(start.IsDate ? pr.Start.Value.Date : Key(pr.Start), pr);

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

        // Overrides by the instant (or wall clock) of their RECURRENCE-ID. Two for one occurrence: the later is used.
        var overrides = new Dictionary<DateTime, CalendarItem>();
        foreach (CalendarItem ov in Owner.Overrides)
            if (ov.RecurrenceId is CalendarDateTime rid)
            {
                DateTime k = start.IsDate ? rid.Value.Date : Key(rid);
                if (overrides.TryGetValue(k, out CalendarItem? earlier) && earlier.RecurrenceId is CalendarDateTime er && er != rid)
                    Warn(PimWarningCode.DuplicateOverride, ov.LineNumber,
                        $"RECURRENCE-ID {rid.Raw} names the same occurrence as {er.Raw} at line {earlier.LineNumber}; the later one is used.");
                overrides[k] = ov;
                if (ov.FindProperty("RECURRENCE-ID")?.GetParameter("RANGE") is string range
                    && !range.Trim().Equals("THISANDFUTURE", StringComparison.OrdinalIgnoreCase))
                    Warn(PimWarningCode.RangeNotSupported, ov.LineNumber,
                        $"The override for {rid.Raw} has RANGE={range}, which RFC 5545 does not define (THISANDPRIOR was in RFC 2445); it is read as a change to that one occurrence only.");
            }
        // RANGE=THISANDFUTURE overrides, in RECURRENCE-ID order: each moves the later instances (RFC 5545 §3.8.4.4).
        List<RangeRule> ranges = renderRange ? Ranges(start, resolver, instantMode, Key) : new List<RangeRule>();
        RangeRule? RangeFor(DateTime exKey) => Governing(ranges, exKey);
        // An instance moved earlier from after the window, or later from before it, can still land in it.
        TimeSpan earliest = TimeSpan.Zero, latest = TimeSpan.Zero;
        foreach (RangeRule r in ranges)
        {
            TimeSpan sh = r.Shift;
            if (sh < earliest) earliest = sh;
            if (sh > latest) latest = sh;
        }
        DateTime windowLimit = windowTo;
        try { windowLimit = windowTo - earliest; } catch (ArgumentOutOfRangeException) { windowLimit = DateTime.MaxValue; }

        var usedOverrides = new HashSet<CalendarItem>();
        var warnedOverrides = new HashSet<CalendarItem>();
        void OverrideUsed(CalendarItem ov)
        {
            usedOverrides.Add(ov);
            if (!renderRange && warnedOverrides.Add(ov) && ov.FindProperty("RECURRENCE-ID") is CalendarProperty rp
                && string.Equals(rp.GetParameter("RANGE"), "THISANDFUTURE", StringComparison.OrdinalIgnoreCase))
                Warn(PimWarningCode.RangeNotApplied, ov.LineNumber,
                    $"The override for {rp.Value} has RANGE=THISANDFUTURE; it replaces that occurrence only, the later occurrences are not changed by it.");
        }
        void OverrideExcluded(CalendarItem ov)
        {
            if (warnedOverrides.Add(ov))
                Warn(PimWarningCode.OverrideExcluded, ov.LineNumber,
                    $"The override for {ov.RecurrenceId?.Raw} is also an EXDATE; that occurrence and its override are left out.");
        }
        bool endWarned = false;
        void EndOutOfRange(DateTime local)
        {
            if (endWarned) return;
            endWarned = true;
            Warn(PimWarningCode.OccurrenceEndOutOfRange, null, $"The occurrence at {local:yyyy-MM-dd HH:mm:ss} would end past year 9999; it has no end.");
        }

        var heads = new List<(DateTime Key, DateTime Local, int Stream)>();
        for (int i = 0; i < streams.Count; i++)
            if (streams[i].MoveNext()) heads.Add((LocalKey(streams[i].Current), streams[i].Current, i));

        var result = new List<CalendarOccurrence>();
        bool truncated = false;
        DateTime? last = null;
        // Which overrides' RECURRENCE-IDs the rule reaches (P-5): one it passes without reaching is not an occurrence.
        var unseen = new HashSet<DateTime>(overrides.Keys);
        DateTime? lastSeen = null;
        while (heads.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int best = 0;
            for (int i = 1; i < heads.Count; i++) if (heads[i].Key < heads[best].Key) best = i;
            var (key, local, stream) = heads[best];
            if (streams[stream].MoveNext()) heads[best] = (LocalKey(streams[stream].Current), streams[stream].Current, stream);
            else heads.RemoveAt(best);
            unseen.Remove(start.IsDate ? local.Date : key);
            lastSeen = key;

            if (key >= windowLimit) break;
            if (last == key) continue;
            last = key;
            DateTime exKey = start.IsDate ? local.Date : key;
            if (excluded.Contains(exKey) || excludedDays.Contains(local.Date))
            {
                if (overrides.TryGetValue(exKey, out CalendarItem? xo)) OverrideExcluded(xo);
                continue;
            }
            bool inExRule = false;
            foreach (HashSet<DateTime> s in exRuleSets) if (s.Contains(key)) { inExRule = true; break; }
            if (inExRule) continue;

            overrides.TryGetValue(exKey, out CalendarItem? ov);
            periods.TryGetValue(exKey, out CalendarPeriod? period);
            CalendarOccurrence occ;
            bool endOverflow;
            if (ov is null && RangeFor(exKey) is RangeRule range)
                occ = Moved(local, range, start, resolver, out endOverflow);
            else
            {
                if (key >= windowTo) continue; // only moved instances may come from beyond the window
                occ = Occurrence(local, ov, start, resolver, length, period, out endOverflow);
            }
            if (endOverflow) EndOutOfRange(local);
            if (ov is not null) OverrideUsed(ov);
            if (!Overlaps(occ, instantMode, windowFrom, windowTo)) continue;
            if (o.MaxOccurrences is int max && result.Count >= max) { truncated = true; Stop($"MaxOccurrences ({max}) reached."); break; }
            result.Add(occ);
        }
        if (budget.Exhausted) { truncated = true; Stop("MaxRecurrenceIterations reached: the rule was stopped."); }
        bool allSeen = heads.Count == 0 && !budget.Exhausted;
        var unseenSorted = new List<DateTime>(unseen);
        unseenSorted.Sort();
        foreach (DateTime k in unseenSorted)
        {
            if (!allSeen && !(lastSeen is DateTime ls && k < ls)) continue; // not reached: cannot tell
            CalendarItem ov = overrides[k];
            bool isRange = IsThisAndFuture(ov);
            Warn(PimWarningCode.OverrideNotAnOccurrence, ov.LineNumber,
                $"The override's RECURRENCE-ID {ov.RecurrenceId?.Raw} is not an occurrence of the series (RFC 5545 §3.8.4.4 requires one); it is shown as written"
                + (isRange && renderRange ? ", and its RANGE=THISANDFUTURE change is still applied to the later occurrences." : "."));
        }

        // Overrides moved into the window from an occurrence that was not reached.
        foreach (CalendarItem ov in Owner.Overrides)
        {
            if (usedOverrides.Contains(ov) || ov.RecurrenceId is not CalendarDateTime rid) continue;
            if (overrides.TryGetValue(start.IsDate ? rid.Value.Date : Key(rid), out CalendarItem? winner) && winner != ov) continue; // a duplicate: the later one is used
            DateTime exKey = start.IsDate ? rid.Value.Date : Key(rid);
            // An EXDATE;VALUE=DATE on a date-time item excludes the whole day, here as in the main pass (D-511).
            if (excluded.Contains(exKey) || (!start.IsDate && excludedDays.Contains(rid.Value.Date))) { OverrideExcluded(ov); continue; }
            CalendarOccurrence occ = Occurrence(rid.Value, ov, start, resolver, length, null, out _);
            if (!Overlaps(occ, instantMode, windowFrom, windowTo)) continue;
            OverrideUsed(ov);
            if (o.MaxOccurrences is int m && result.Count >= m)
            {
                truncated = true;
                Stop($"MaxOccurrences ({m}) reached.");
                continue;
            }
            result.Add(occ);
        }
        result.Sort((a, b) => SortKey(a, instantMode).CompareTo(SortKey(b, instantMode)));
        return new OccurrenceResult(result, truncated, reason, warnings, notListed);
    }

    private static bool IsThisAndFuture(CalendarItem ov)
        => ov.FindProperty("RECURRENCE-ID") is CalendarProperty rp
            && string.Equals(rp.GetParameter("RANGE")?.Trim(), "THISANDFUTURE", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A later instance moved by a THISANDFUTURE override: its start moved by the override's wall-clock change of time
    /// (a 09:00 meeting stays at 09:00 across a clock change, D-518 Q-C3), its length the override's.
    /// </summary>
    private static CalendarOccurrence Moved(DateTime local, RangeRule range, CalendarDateTime start, CalendarTimeResolver resolver, out bool endOverflow)
    {
        DateTime movedLocal;
        try { movedLocal = local + range.Shift; }
        catch (ArgumentOutOfRangeException) { endOverflow = true; return new CalendarOccurrence(local, resolver.Resolve(new CalendarDateTime(start.Kind, local, start.TimeZoneId, Format(local, start))), null, null, range.Item); }
        CalendarOccurrence m = Occurrence(movedLocal, null, start, resolver, range.Length, null, out endOverflow);
        return new CalendarOccurrence(local, m.Start, m.End, null, range.Item);
    }

    /// <summary>
    /// The moved start and end of the occurrence whose rule start is <paramref name="originalStart"/> when a
    /// THISANDFUTURE override governs it, else null. For the REPLY writer, which finds the occurrence first (D-518 Q-C2).
    /// </summary>
    internal CalendarOccurrence? MovedByRange(DateTime originalStart, CalendarTimeResolver resolver)
    {
        if (Owner.Start is not CalendarDateTime start) return null;
        bool instantMode = resolver.Resolve(start).Instant is not null;
        DateTime Key(CalendarDateTime v) => !instantMode ? v.Value : resolver.Resolve(v).Instant is DateTimeOffset i ? i.UtcDateTime : v.Value;
        var here = new CalendarDateTime(start.Kind, originalStart, start.TimeZoneId, Format(originalStart, start));
        DateTime exKey = start.IsDate ? originalStart.Date : Key(here);
        if (Governing(Ranges(start, resolver, instantMode, Key), exKey) is not RangeRule range) return null;
        return Moved(originalStart, range, start, resolver, out _);
    }

    /// <summary>The THISANDFUTURE overrides of this item, ready to apply, in RECURRENCE-ID order (a duplicate: the later one).</summary>
    private List<RangeRule> Ranges(CalendarDateTime start, CalendarTimeResolver resolver, bool instantMode, Func<CalendarDateTime, DateTime> key)
    {
        var byKey = new Dictionary<DateTime, RangeRule>();
        foreach (CalendarItem ov in Owner.Overrides)
        {
            if (ov.RecurrenceId is not CalendarDateTime rid) continue;
            DateTime k = start.IsDate ? rid.Value.Date : key(rid);
            if (!IsThisAndFuture(ov) || ov.Start is not CalendarDateTime os) { byKey.Remove(k); continue; } // a later plain override replaces it
            ResolvedTime osr = resolver.Resolve(os);
            byKey[k] = new RangeRule(k, ov, os.Value - rid.Value, Length.Of(ov, os, osr, resolver, instantMode && osr.Instant is not null));
        }
        var list = new List<RangeRule>(byKey.Values);
        list.Sort((a, b) => a.Key.CompareTo(b.Key));
        return list;
    }

    /// <summary>The range that governs an instance: the one with the latest RECURRENCE-ID before it, or null.</summary>
    private static RangeRule? Governing(List<RangeRule> ranges, DateTime exKey)
    {
        RangeRule? found = null;
        foreach (RangeRule r in ranges) { if (r.Key < exKey) found = r; else break; }
        return found;
    }

    /// <summary>The length of one occurrence: nominal days plus an exact part, from DTEND/DUE or DURATION.</summary>
    private readonly record struct Length(TimeSpan? Exact, long NominalDays, bool HasLength)
    {
        internal static Length Of(CalendarItem owner, CalendarDateTime start, ResolvedTime startResolved, CalendarTimeResolver resolver, bool instantMode)
        {
            TimeSpan? exact = null;
            long nominalDays = 0;
            if (owner.EndValue is CalendarDateTime end)
            {
                if (instantMode && resolver.Resolve(end).Instant is DateTimeOffset ei) exact = ei.UtcDateTime - startResolved.Instant!.Value.UtcDateTime;
                else if (start.IsDate && end.IsDate) nominalDays = (end.Value - start.Value).Days;
                else exact = end.Value - start.Value;
            }
            else if (owner.FindProperty("DURATION") is CalendarProperty dp && CalendarDuration.Parse(dp.Value) is CalendarDuration dur)
                return FromDuration(dur);
            return new Length(exact, nominalDays, owner.EndValue is not null || owner.FindProperty("DURATION") is not null);
        }

        internal static Length FromDuration(CalendarDuration dur)
        {
            int sign = dur.IsNegative ? -1 : 1;
            TimeSpan? exact = dur.ExactPart is TimeSpan ex ? (sign < 0 ? -ex : ex) : null;
            return new Length(exact, sign * Math.Min(dur.TotalDays, 3_700_000), true);
        }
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
        Length length, CalendarPeriod? period, out bool endOverflow)
    {
        endOverflow = false;
        if (ov is not null && ov.Start is CalendarDateTime os)
        {
            ResolvedTime s2 = resolver.Resolve(os);
            ResolvedTime? e2 = ov.EndValue is CalendarDateTime oe ? resolver.Resolve(oe) : null;
            if (e2 is null && ov.FindProperty("DURATION") is not null && s2.Instant is DateTimeOffset si
                && CalendarDuration.Parse(ov.FindProperty("DURATION")!.Value) is CalendarDuration od && od.ExactPart is TimeSpan ox)
            {
                try
                {
                    DateTimeOffset ei = si.AddDays(od.IsNegative ? -od.TotalDays : od.TotalDays) + (od.IsNegative ? -ox : ox);
                    e2 = new ResolvedTime(new CalendarDateTime(CalendarDateTimeKind.Utc, ei.UtcDateTime, null, ei.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture)), ei, TimeSource.Utc, null);
                }
                catch (ArgumentOutOfRangeException) { endOverflow = true; }
            }
            return new CalendarOccurrence(local, s2, e2, ov);
        }
        var sv = new CalendarDateTime(start.Kind, local, start.TimeZoneId, Format(local, start));
        ResolvedTime sr = resolver.Resolve(sv);
        // An RDATE period gives this occurrence its own end (RFC 5545 §3.8.5.2), else its own duration.
        if (period?.End is CalendarDateTime pe) return new CalendarOccurrence(local, sr, resolver.Resolve(pe), null);
        if (period?.Duration is CalendarDuration pd) length = Length.FromDuration(pd);
        if (!length.HasLength) return new CalendarOccurrence(local, sr, null, null);
        TimeSpan? exact = length.Exact;
        long nominalDays = length.NominalDays;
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
        catch (ArgumentOutOfRangeException) { endOverflow = true; return new CalendarOccurrence(local, sr, null, null); }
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
