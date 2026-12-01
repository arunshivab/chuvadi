using System;
using System.Collections.Generic;

namespace Chuvadi.Pim.Calendars;

/// <summary>Options for <see cref="CalendarTimeResolver"/> and for expanding recurrences.</summary>
public sealed class CalendarTimeOptions
{
    public const int DefaultMaxOccurrences = 1_000;
    public const long DefaultMaxRecurrenceIterations = 1_000_000;

    /// <summary>
    /// When true (default), a TZID that has no VTIMEZONE in the file (or one that cannot be evaluated) is looked up in
    /// the operating system's time-zone database, by IANA or Windows name. That reads the OS time-zone data (never a
    /// path taken from the file). Set false for a sandbox with no disk access: such times are then
    /// <see cref="TimeSource.Unresolved"/> (D-427 Q12).
    /// </summary>
    public bool UseSystemTimeZones { get; set; } = true;

    /// <summary>
    /// The zone floating times (no TZID, no "Z") are read in, usually the user's zone. Null (default): floating times
    /// stay floating and have no instant. The library never uses the machine's local zone by itself.
    /// </summary>
    public TimeZoneInfo? FloatingTimeZone { get; set; }

    /// <summary>Most occurrences one expansion returns; it then stops with <see cref="OccurrenceResult.Truncated"/>. Default 1,000.</summary>
    public int? MaxOccurrences { get; set; } = DefaultMaxOccurrences;

    /// <summary>
    /// Work budget of one expansion (and of evaluating one VTIMEZONE): every period and candidate the rule steps
    /// through counts. It stops rules that never match (BYMONTH=2;BYMONTHDAY=30) or that step by the second. Default
    /// 1,000,000.
    /// </summary>
    public long? MaxRecurrenceIterations { get; set; } = DefaultMaxRecurrenceIterations;
}

/// <summary>Where a <see cref="ResolvedTime"/> came from.</summary>
public enum TimeSource
{
    /// <summary>The value was in UTC.</summary>
    Utc,
    /// <summary>Resolved with the VTIMEZONE in the file (the specification's authority).</summary>
    FileTimeZone,
    /// <summary>Resolved with the operating system's zone of that name (no usable VTIMEZONE in the file).</summary>
    SystemTimeZone,
    /// <summary>A floating time, read in <see cref="CalendarTimeOptions.FloatingTimeZone"/> (or with no instant when that is null).</summary>
    Floating,
    /// <summary>An all-day date: it has no instant.</summary>
    Date,
    /// <summary>The TZID could not be resolved: show the time as written, with its zone name. Never guessed.</summary>
    Unresolved,
}

/// <summary>A date or time resolved to an instant, when that is possible.</summary>
public readonly struct ResolvedTime
{
    internal ResolvedTime(CalendarDateTime value, DateTimeOffset? instant, TimeSource source, string? problem)
    {
        Value = value;
        Instant = instant;
        Source = source;
        Problem = problem;
    }

    /// <summary>The value as written.</summary>
    public CalendarDateTime Value { get; }
    /// <summary>
    /// The instant with the UTC offset in force there, or null (all-day, floating without a zone, unresolved). When the
    /// file's VTIMEZONE gives an offset that <see cref="DateTimeOffset"/> cannot carry (seconds, or beyond ±14 hours, both
    /// allowed by RFC 5545), the same instant is given in UTC.
    /// </summary>
    public DateTimeOffset? Instant { get; }
    public TimeSource Source { get; }
    /// <summary>Why the time is <see cref="TimeSource.Unresolved"/>, or null.</summary>
    public string? Problem { get; }
    public override string ToString() => Instant?.ToString("o") ?? Value.Raw;
}

/// <summary>
/// Turns calendar times into instants: the file's VTIMEZONE first, then (if allowed) the OS database by TZID, else
/// "unresolved" (D-427 Q12). Thread-safe; one per calendar.
/// </summary>
public sealed class CalendarTimeResolver
{
    private readonly CalendarObject _calendar;
    private readonly Dictionary<string, TimeZoneInfo?> _system = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public CalendarTimeResolver(CalendarObject calendar, CalendarTimeOptions? options = null)
    {
        _calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
        Options = options ?? new CalendarTimeOptions();
    }

    public CalendarTimeOptions Options { get; }

    public ResolvedTime Resolve(CalendarDateTime value)
    {
        switch (value.Kind)
        {
            case CalendarDateTimeKind.Utc:
                return new ResolvedTime(value, new DateTimeOffset(value.Value, TimeSpan.Zero), TimeSource.Utc, null);
            case CalendarDateTimeKind.Date:
                return new ResolvedTime(value, null, TimeSource.Date, null);
            case CalendarDateTimeKind.Floating:
                if (Options.FloatingTimeZone is TimeZoneInfo fz)
                    return new ResolvedTime(value, FromSystem(fz, value.Value), TimeSource.Floating, null);
                return new ResolvedTime(value, null, TimeSource.Floating, null);
        }
        string tzid = value.TimeZoneId!;
        CalendarTimeZone? zone = _calendar.FindTimeZone(tzid);
        string? why = null;
        if (zone is not null)
        {
            DateTime? utc = zone.LocalToUtc(value.Value, Options.MaxRecurrenceIterations, out TimeSpan offset);
            if (utc is DateTime u)
                return new ResolvedTime(value, WithOffset(u, offset), TimeSource.FileTimeZone, null);
            why = $"The VTIMEZONE \"{tzid}\" cannot be evaluated.";
        }
        if (Options.UseSystemTimeZones && System(tzid) is TimeZoneInfo tz)
            return new ResolvedTime(value, FromSystem(tz, value.Value), TimeSource.SystemTimeZone, null);
        why ??= Options.UseSystemTimeZones
            ? $"No VTIMEZONE \"{tzid}\" in the file, and the system has no zone of that name."
            : $"No VTIMEZONE \"{tzid}\" in the file (system time zones are switched off).";
        return new ResolvedTime(value, null, TimeSource.Unresolved, why);
    }

    /// <summary>
    /// The instant <paramref name="utc"/> with the zone's offset. RFC 5545 allows offsets with seconds (TZOFFSETTO:+053012)
    /// and beyond ±14 hours, which <see cref="DateTimeOffset"/> cannot carry: the same instant is then given in UTC.
    /// </summary>
    internal static DateTimeOffset WithOffset(DateTime utc, TimeSpan offset)
    {
        utc = DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);
        if (offset.Ticks % TimeSpan.TicksPerMinute == 0 && offset.Duration() <= TimeSpan.FromHours(14))
        {
            try { return new DateTimeOffset(utc + offset, offset); }
            catch (ArgumentOutOfRangeException) { } // within an offset of 1 Jan 0001 or 31 Dec 9999
        }
        return new DateTimeOffset(utc, TimeSpan.Zero);
    }

    /// <summary>A wall-clock time in a system zone: twice-occurring times are the first, times in a gap use the offset before it.</summary>
    private static DateTimeOffset FromSystem(TimeZoneInfo tz, DateTime local)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        TimeSpan offset;
        if (tz.IsInvalidTime(local))
        {
            offset = tz.GetUtcOffset(local.AddHours(-6));
            DateTime utc = local - offset;
            return TimeZoneInfo.ConvertTime(new DateTimeOffset(utc, TimeSpan.Zero), tz);
        }
        if (tz.IsAmbiguousTime(local))
        {
            TimeSpan[] options = tz.GetAmbiguousTimeOffsets(local);
            offset = options[0];
            foreach (TimeSpan o in options) if (o > offset) offset = o;
        }
        else offset = tz.GetUtcOffset(local);
        return new DateTimeOffset(local, offset);
    }

    private TimeZoneInfo? System(string tzid)
    {
        lock (_sync)
        {
            if (_system.TryGetValue(tzid, out TimeZoneInfo? cached)) return cached;
            TimeZoneInfo? tz = Find(tzid);
            if (tz is null && tzid.StartsWith('/'))
            {
                // "/mozilla.org/20050126_1/America/New_York" and similar: try the trailing "Area/Location".
                string[] parts = tzid.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2) tz = Find(parts[^2] + "/" + parts[^1]);
            }
            _system[tzid] = tz;
            return tz;
        }
    }

    private static TimeZoneInfo? Find(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id.Trim()); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
        catch (ArgumentException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }
}
