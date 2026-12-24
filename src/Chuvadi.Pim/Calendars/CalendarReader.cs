using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Contacts;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Calendars;

/// <summary>
/// Options for <see cref="CalendarReader"/>. Every limit is a nullable property; <c>null</c> turns that check off. The
/// defaults are safe for files from anywhere (D-427); <see cref="ForTrustedInput"/> turns every one off. A limit throws
/// <see cref="PimLimitExceededException"/>, except <see cref="MaxBinaryBytes"/> (that attachment's data is left out
/// with a warning) and <see cref="MaxWarnings"/>. The expansion limits are on <see cref="CalendarTimeOptions"/>.
/// </summary>
public sealed class CalendarReaderOptions
{
    public const long DefaultMaxInputBytes = 32L * 1024 * 1024;
    public const int DefaultMaxComponents = 100_000;
    public const int DefaultMaxPropertiesPerComponent = 5_000;
    public const long DefaultMaxUnfoldedLineBytes = 8L * 1024 * 1024;
    public const int DefaultMaxParametersPerProperty = 64;
    public const int DefaultMaxParameterValues = 64;
    public const int DefaultMaxNestingDepth = 8;
    public const long DefaultMaxBinaryBytes = 4L * 1024 * 1024;
    public const int DefaultMaxRuleListValues = 512;
    public const int DefaultMaxWarnings = 1_000;

    /// <summary>The file's encoding when the caller knows it (the MIME charset). A byte-order mark still wins. Null: UTF-8 (RFC 5545 §3.1.4).</summary>
    public Encoding? Encoding { get; set; }
    /// <summary>For vCalendar 1.0 files only (iCalendar is always UTF-8): the encoding of bytes that are not valid UTF-8. Null means Windows-1252.</summary>
    public Encoding? FallbackEncoding { get; set; }
    /// <summary>When true, every problem that would be a <see cref="PimWarning"/> throws <see cref="PimFormatException"/>.</summary>
    public bool Strict { get; set; }

    public long? MaxInputBytes { get; set; } = DefaultMaxInputBytes;
    /// <summary>All components, VCALENDAR included. Default 100,000.</summary>
    public int? MaxComponents { get; set; } = DefaultMaxComponents;
    public int? MaxPropertiesPerComponent { get; set; } = DefaultMaxPropertiesPerComponent;
    public long? MaxUnfoldedLineBytes { get; set; } = DefaultMaxUnfoldedLineBytes;
    public int? MaxParametersPerProperty { get; set; } = DefaultMaxParametersPerProperty;
    public int? MaxParameterValues { get; set; } = DefaultMaxParameterValues;
    /// <summary>VCALENDAR is depth 1; VCALENDAR &gt; VEVENT &gt; VALARM is 3. Default 8.</summary>
    public int? MaxNestingDepth { get; set; } = DefaultMaxNestingDepth;
    /// <summary>Largest decoded inline attachment; larger ones are left out with a warning. Default 4 MiB.</summary>
    public long? MaxBinaryBytes { get; set; } = DefaultMaxBinaryBytes;
    /// <summary>Most values in one BYxxx part of a rule. Default 512.</summary>
    public int? MaxRuleListValues { get; set; } = DefaultMaxRuleListValues;
    public int? MaxWarnings { get; set; } = DefaultMaxWarnings;

    /// <summary>No limits at all; only for files you trust.</summary>
    public static CalendarReaderOptions ForTrustedInput() => new()
    {
        MaxInputBytes = null, MaxComponents = null, MaxPropertiesPerComponent = null, MaxUnfoldedLineBytes = null,
        MaxParametersPerProperty = null, MaxParameterValues = null, MaxNestingDepth = null, MaxBinaryBytes = null,
        MaxRuleListValues = null, MaxWarnings = null,
    };
}

/// <summary>What <see cref="CalendarReader"/> read.</summary>
public sealed class CalendarReadResult
{
    internal CalendarReadResult(IReadOnlyList<CalendarObject> calendars, IReadOnlyList<PimWarning> warnings, long notRecorded,
        IReadOnlyList<string> outside, Encoding? encoding, EncodingSource source, long replacements)
    {
        Calendars = calendars; Warnings = warnings; WarningsNotRecorded = notRecorded; LinesOutsideCalendars = outside;
        DetectedEncoding = encoding; EncodingSource = source; ReplacementCount = replacements;
    }

    public IReadOnlyList<CalendarObject> Calendars { get; }
    public IReadOnlyList<PimWarning> Warnings { get; }
    public long WarningsNotRecorded { get; }
    /// <summary>Non-blank lines outside any component, as written.</summary>
    public IReadOnlyList<string> LinesOutsideCalendars { get; }
    public Encoding? DetectedEncoding { get; }
    public EncodingSource EncodingSource { get; }
    public long ReplacementCount { get; }
}

/// <summary>
/// Reads iCalendar files (RFC 5545; METHOD per RFC 5546; RFC 7986 properties; vCalendar 1.0 forms) for showing
/// invites and calendars. Every component and property is kept as written; problems are warnings. Nothing is fetched,
/// scheduled or written.
/// </summary>
public static class CalendarReader
{
    public static CalendarReadResult Read(ReadOnlySpan<byte> data, CalendarReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new CalendarReaderOptions();
        if (options.MaxInputBytes is long max && data.Length > max)
            throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxInputBytes), max, data.Length);
        cancellationToken.ThrowIfCancellationRequested();
        bool vcal10 = TextEncodings.FirstVersion(data) is "1.0";
        var (encoding, source, bom) = TextEncodings.DetectFile(data, options.Encoding, options.FallbackEncoding, utf8BySpecification: !vcal10);
        byte[] bytes = VCardReader.PrepareBytes(data[bom..], encoding, out Encoding header);
        return ReadCore(bytes, header, encoding, source, false, options, cancellationToken);
    }

    public static CalendarReadResult Read(Stream input, CalendarReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new CalendarReaderOptions();
        return Read(StreamInput.ReadAll(input, options.MaxInputBytes, cancellationToken), options, cancellationToken);
    }

    /// <summary>Reads text the caller has already decoded.</summary>
    public static CalendarReadResult Read(string text, CalendarReaderOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        options ??= new CalendarReaderOptions();
        if (options.MaxInputBytes is long max)
        {
            long n = TextEncodings.Utf8.GetByteCount(text);
            if (n > max) throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxInputBytes), max, n);
        }
        cancellationToken.ThrowIfCancellationRequested();
        string body = text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
        return ReadCore(TextEncodings.Utf8.GetBytes(body), TextEncodings.Utf8, null, EncodingSource.Text, true, options, cancellationToken);
    }

    private static readonly string[] NotText =
    {
        "DTSTART", "DTEND", "DUE", "DTSTAMP", "CREATED", "LAST-MODIFIED", "RECURRENCE-ID", "EXDATE", "RDATE", "RRULE",
        "EXRULE", "DURATION", "TRIGGER", "FREEBUSY", "TZOFFSETFROM", "TZOFFSETTO", "TZURL", "URL", "ATTACH", "ORGANIZER",
        "ATTENDEE", "GEO", "PERCENT-COMPLETE", "PRIORITY", "SEQUENCE", "REPEAT", "COMPLETED", "CONFERENCE", "IMAGE",
        "SOURCE", "REFRESH-INTERVAL",
    };

    private static readonly string[] DateProperties = { "DTSTART", "DTEND", "DUE", "DTSTAMP", "CREATED", "LAST-MODIFIED", "RECURRENCE-ID", "COMPLETED" };

    private sealed class Frame
    {
        public Frame(CalendarComponent c, int depth) { Component = c; Depth = depth; }
        public CalendarComponent Component { get; }
        public int Depth { get; }
    }

    internal static CalendarReadResult ReadCore(byte[] bytes, Encoding fileEncoding, Encoding? reported, EncodingSource source,
        bool fromString, CalendarReaderOptions o, CancellationToken ct)
    {
        var ctx = new ReadContext(o.Strict, o.MaxWarnings, fileEncoding, fromString);
        var reader = new LineReader(bytes, o.MaxUnfoldedLineBytes, ct);
        var limits = new LineLimits(o.MaxParametersPerProperty, o.MaxParameterValues);
        var stack = new List<Frame>();
        var calendars = new List<CalendarObject>();
        var outside = new List<string>();
        CalendarObject? implicitCalendar = null;
        int components = 0;
        // D-518 (R-1): each top-level VCALENDAR's VERSION, read from the whole calendar before any value is decoded, so a
        // VERSION line after the events still decides how their folds unfold (vCalendar 1.0: RFC 822; 2.0: RFC 5545).
        List<string?> versions = CalendarVersions(bytes, fileEncoding, o, limits, ct);
        int explicitCalendars = 0;
        string? currentVersion = null;

        while (reader.Read(out LogicalLine logical))
        {
            if (IsBlank(logical.Bytes)) continue;
            ContentLine line = ContentLineParser.Parse(logical, fileEncoding, limits);
            string rawValue = line.Malformed ? string.Empty : fileEncoding.GetString(line.ValueBytes);
            string value = rawValue.Trim(); // for matching only; the component keeps its name as written (D-431 H6)

            if (!line.Malformed && line.NameIs("BEGIN") && value.Length > 0)
            {
                components++;
                if (o.MaxComponents is int mc && components > mc)
                    throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxComponents), mc, components, line.LineNumber);
                int depth = stack.Count + 1;
                if (o.MaxNestingDepth is int md && depth > md)
                    throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxNestingDepth), md, depth, line.LineNumber);
                CalendarComponent parent = stack.Count > 0 ? stack[^1].Component : null!;
                CalendarComponent c = Create(rawValue, parent);
                c.LineNumber = line.LineNumber;
                if (stack.Count == 0)
                {
                    currentVersion = c is CalendarObject && explicitCalendars < versions.Count ? versions[explicitCalendars] : null;
                    if (c is CalendarObject) explicitCalendars++;
                    if (c is CalendarObject cal) calendars.Add(cal);
                    else
                    {
                        ctx.Warn(PimWarningCode.LineOutsideComponent, line.LineNumber, $"BEGIN:{value} outside VCALENDAR; it is read into a calendar of its own.");
                        if (implicitCalendar is null) { implicitCalendar = new CalendarObject("VCALENDAR") { LineNumber = line.LineNumber }; calendars.Add(implicitCalendar); }
                        implicitCalendar.ComponentList.Add(c);
                    }
                }
                else parent.ComponentList.Add(c);
                stack.Add(new Frame(c, depth));
                continue;
            }
            if (!line.Malformed && line.NameIs("END") && value.Length > 0)
            {
                int at = stack.FindLastIndex(f => ContentLine.NameMatch(f.Component.Name, value));
                if (at < 0)
                {
                    ctx.Warn(PimWarningCode.UnmatchedEnd, line.LineNumber, $"END:{value} without BEGIN:{value}.");
                    outside.Add(fileEncoding.GetString(logical.Bytes));
                    continue;
                }
                for (int i = stack.Count - 1; i > at; i--)
                    ctx.Warn(PimWarningCode.MissingEnd, stack[i].Component.LineNumber, $"BEGIN:{stack[i].Component.Name} is not closed before END:{value}.");
                stack.RemoveRange(at, stack.Count - at);
                continue;
            }
            if (stack.Count == 0)
            {
                ctx.Warn(PimWarningCode.LineOutsideComponent, line.LineNumber, "Text outside BEGIN:VCALENDAR … END:VCALENDAR.");
                outside.Add(fileEncoding.GetString(logical.Bytes));
                continue;
            }
            CalendarComponent current = stack[^1].Component;
            if (o.MaxPropertiesPerComponent is int mp && current.PropertyList.Count + 1 > mp)
                throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxPropertiesPerComponent), mp, current.PropertyList.Count + 1, line.LineNumber);
            if (logical.Folds is List<FoldPoint> folds && !line.Malformed)
                line = Refold(line, folds, stack[0].Component is CalendarObject ? currentVersion : null, ctx, o, fileEncoding, limits);
            current.PropertyList.Add(BuildProperty(line, ctx, o));
        }
        foreach (Frame f in stack) ctx.Warn(PimWarningCode.MissingEnd, f.Component.LineNumber, $"BEGIN:{f.Component.Name} is not closed before the end of the input.");
        if (calendars.Count == 0) throw new PimFormatException("Not an iCalendar file: there is no BEGIN:VCALENDAR.");

        foreach (CalendarObject cal in calendars) { cal.LineEncoding = fileEncoding; Link(cal, ctx, o); }
        return new CalendarReadResult(calendars, ctx.Warnings, ctx.NotRecorded, outside, reported, source, ctx.Decoding.Replacements);
    }

    /// <summary>
    /// D-516 (F-2), as for vCard 2.1 (D-511): vCalendar 1.0 is a versit format that folds by RFC 822, which keeps the
    /// whitespace, so for a VERSION:1.0 calendar the folds removed from a value are put back, and a quoted-printable
    /// soft break followed by a folded line reads as RFC 2045 says ("Ward=" / " 41" is "Ward 41", not "WardA"). In
    /// iCalendar 2.0 RFC 5545 §3.1 unfolding (the space removed) is right; a soft break followed by a fold is warned
    /// there, because RFC 2045 would read it differently. The calendar's VERSION decides, wherever it is in the calendar
    /// (D-518, R-1: found by <see cref="CalendarVersions"/> before decoding); with none, the 2.0 rule applies, and the
    /// warning says so.
    /// </summary>
    private static ContentLine Refold(ContentLine line, List<FoldPoint> folds, string? version, ReadContext ctx,
        CalendarReaderOptions o, Encoding fileEncoding, LineLimits limits)
    {
        if (version != "1.0")
        {
            foreach (FoldPoint f in folds)
                if (f.AfterQuotedPrintableEquals)
                {
                    ctx.Warn(PimWarningCode.QuotedPrintableFolded, f.LineNumber,
                        $"A quoted-printable soft break (\"=\") is followed by a folded line. It is unfolded as {(version is null ? "iCalendar 2.0 (the calendar has no VERSION)" : "VERSION:" + version)} says (RFC 5545: the space is removed and \"=\" joins the next characters); quoted-printable (RFC 2045) alone would keep the space as text.");
                    break;
                }
            return line;
        }
        byte[] old = line.Line;
        if (Rfc822Fold.Unusual(old, line.ValueStart, folds) is FoldPoint u)
            ctx.Warn(PimWarningCode.FoldWhitespaceKept, u.LineNumber, Rfc822Fold.UnusualMessage(old, line.ValueStart, u, "vCalendar 1.0"));
        long size = Rfc822Fold.RestoredLength(old, folds);
        if (o.MaxUnfoldedLineBytes is long max && size > max)
            throw new PimLimitExceededException(nameof(CalendarReaderOptions.MaxUnfoldedLineBytes), max, size, line.LineNumber);
        return ContentLineParser.Parse(new LogicalLine(Rfc822Fold.Restore(old, folds), line.LineNumber), fileEncoding, limits);
    }

    /// <summary>
    /// D-518 (R-1): the VERSION of each top-level BEGIN:VCALENDAR … END:VCALENDAR, in order (null when it has none; the
    /// first VERSION directly inside it is used, as the model's <c>Version</c> does). One linear pass over the lines,
    /// under the same limits and cancellation as the read; nothing is decoded.
    /// </summary>
    private static List<string?> CalendarVersions(byte[] bytes, Encoding fileEncoding, CalendarReaderOptions o, LineLimits limits, CancellationToken ct)
    {
        var versions = new List<string?>();
        var reader = new LineReader(bytes, o.MaxUnfoldedLineBytes, ct);
        var open = new List<string>(); // component names, as the main pass's stack closes them (END pops to its BEGIN)
        bool found = false;
        while (reader.Read(out LogicalLine logical))
        {
            if (IsBlank(logical.Bytes)) continue;
            ContentLine line = ContentLineParser.Parse(logical, fileEncoding, limits);
            if (line.Malformed) continue;
            string value = fileEncoding.GetString(line.ValueBytes).Trim();
            if (line.NameIs("BEGIN") && value.Length > 0)
            {
                if (open.Count == 0 && ContentLine.NameMatch(value, "VCALENDAR")) { versions.Add(null); found = false; }
                open.Add(value);
            }
            else if (line.NameIs("END") && value.Length > 0)
            {
                int at = open.FindLastIndex(n => ContentLine.NameMatch(n, value));
                if (at >= 0) open.RemoveRange(at, open.Count - at);
            }
            else if (open.Count == 1 && !found && versions.Count > 0 && ContentLine.NameMatch(open[0], "VCALENDAR") && line.NameIs("VERSION"))
            {
                versions[^1] = value;
                found = true;
            }
        }
        return versions;
    }

    private static CalendarComponent Create(string name, CalendarComponent? parent)
    {
        switch (name.Trim().ToUpperInvariant())
        {
            case "VCALENDAR": return new CalendarObject(name);
            case "VEVENT": return new CalendarEvent(name);
            case "VTODO": return new CalendarToDo(name);
            case "VJOURNAL": return new CalendarJournal(name);
            case "VFREEBUSY": return new CalendarFreeBusy(name);
            case "VTIMEZONE": return new CalendarTimeZone(name);
            case "VALARM": return new CalendarAlarm(name);
            case "STANDARD":
            case "DAYLIGHT":
                return parent is CalendarTimeZone ? new CalendarTimeZoneObservance(name) : new CalendarComponent(name);
            default: return new CalendarComponent(name);
        }
    }

    private static CalendarProperty BuildProperty(ContentLine line, ReadContext ctx, CalendarReaderOptions o)
    {
        Encoding fileEnc = ctx.FileEncoding;
        var p = new CalendarProperty(line.Name) { LineNumber = line.LineNumber };
        if (line.Malformed)
        {
            p.IsMalformed = true;
            p.Line = line.WholeLine;
            p.RawValue = fileEnc.GetString(line.WholeLine);
            ctx.Warn(PimWarningCode.MalformedLine, line.LineNumber, "The line has no colon; it is kept as a malformed property.");
            return p;
        }
        var ps = new List<CalendarParameter>(line.Parameters.Count);
        foreach (RawParameter rp in line.Parameters)
        {
            var values = new List<string>(rp.Values.Count);
            foreach (string v in rp.Values) values.Add(TextCodec.CaretDecode(v));
            ps.Add(new CalendarParameter(rp.Name, values));
        }
        p.Parameters = ps;
        p.RawValue = fileEnc.GetString(line.ValueBytes);
        p.Line = line.Line;
        p.ValueStart = line.ValueStart;
        var spans = new ParameterSpan[line.Parameters.Count];
        for (int k = 0; k < spans.Length; k++)
        {
            RawParameter rp = line.Parameters[k];
            spans[k] = new ParameterSpan(rp.Name, rp.Bare, rp.Start, rp.End);
        }
        p.Spans = spans;
        p.QuotedPrintable = line.Transfer == TransferEncoding.QuotedPrintable;

        Encoding valueEnc = fileEnc;
        RawParameter? cs = line.Find("CHARSET");
        if (cs is not null && cs.Values.Count > 0)
        {
            Encoding? e = TextEncodings.FromLabel(cs.Values[0]);
            if (e is null) ctx.Warn(PimWarningCode.UnknownCharset, line.LineNumber, $"CHARSET=\"{cs.Values[0]}\" is not known; the file's encoding is used.");
            else valueEnc = e;
        }
        int replaced;
        switch (line.Transfer)
        {
            case TransferEncoding.QuotedPrintable:
            {
                byte[] decoded = TextCodec.QuotedPrintableDecode(line.ValueBytes, out bool bad);
                if (bad) ctx.Warn(PimWarningCode.InvalidQuotedPrintable, line.LineNumber, "A bad \"=\" sequence in a quoted-printable value is kept as written.");
                p.EscapedValue = ctx.Decoding.Decode(valueEnc, decoded, out replaced);
                break;
            }
            case TransferEncoding.Base64:
            {
                p.EscapedValue = ctx.Decoding.Decode(fileEnc, line.ValueBytes, out replaced);
                long size = TextCodec.Base64DecodedLength(p.EscapedValue);
                if (o.MaxBinaryBytes is long max && size > max)
                {
                    p.DataOmitted = true;
                    ctx.Warn(PimWarningCode.BinaryOmitted, line.LineNumber, $"Inline data of about {size} bytes is larger than MaxBinaryBytes ({max}); it was not decoded.");
                }
                else
                {
                    byte[]? data = TextCodec.Base64Decode(p.EscapedValue);
                    if (data is null) ctx.Warn(PimWarningCode.InvalidBase64, line.LineNumber, "The base64 value cannot be decoded; its text is kept.");
                    else p.Binary = data;
                }
                break;
            }
            default:
                p.EscapedValue = ctx.Decoding.Decode(ctx.FromString ? fileEnc : valueEnc, line.ValueBytes, out replaced);
                break;
        }
        if (replaced > 0) ctx.Warn(PimWarningCode.ReplacementCharacters, line.LineNumber, $"{replaced} invalid byte(s) were read as U+FFFD.");

        string? valueType = p.GetParameter("VALUE");
        p.IsText = p.Binary is null && !p.DataOmitted
            && (valueType is null ? Array.IndexOf(NotText, p.Name.Trim().ToUpperInvariant()) < 0 : valueType.Equals("TEXT", StringComparison.OrdinalIgnoreCase));
        Validate(p, ctx);
        return p;
    }

    private static void Validate(CalendarProperty p, ReadContext ctx)
    {
        string name = p.Name.Trim().ToUpperInvariant();
        if (Array.IndexOf(DateProperties, name) >= 0 && CalendarComponent.ParseDateTime(p) is null)
            ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber, $"{p.Name} \"{p.Value}\" is not a date or date-time; its text is kept.");
        else if (name is "EXDATE" or "RDATE")
        {
            CalendarComponent.ParseDateList(p, out int bad);
            if (bad > 0) ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber, $"{bad} value(s) of {p.Name} are not dates; they are skipped.");
        }
        else if (name == "DURATION" && CalendarDuration.Parse(p.Value) is null)
            ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber, $"DURATION \"{p.Value}\" cannot be read.");
        else if (name is "TZOFFSETFROM" or "TZOFFSETTO" && UtcOffsetValue.Parse(p.Value) is null)
            ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber, $"{p.Name} \"{p.Value}\" is not a UTC offset.");
    }

    /// <summary>Owners, recurrences, observance rules and overrides, without recursion.</summary>
    private static void Link(CalendarObject cal, ReadContext ctx, CalendarReaderOptions o)
    {
        var items = new List<CalendarItem>();
        var todo = new Stack<CalendarComponent>();
        todo.Push(cal);
        while (todo.Count > 0)
        {
            CalendarComponent c = todo.Pop();
            if (c != cal) c.Owner = cal;
            foreach (CalendarComponent child in c.ComponentList) todo.Push(child);
            if (c is CalendarItem item)
            {
                items.Add(item);
                CalendarRecurrence? rec = null;
                foreach (CalendarProperty p in c.PropertyList)
                {
                    if (p.IsMalformed) continue;
                    if (p.NameIs("RRULE") || p.NameIs("EXRULE"))
                    {
                        rec ??= new CalendarRecurrence(item);
                        RecurrenceRule rule = RecurrenceRule.Parse(p.Value, o.MaxRuleListValues);
                        if (!rule.IsValid) ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber, $"{p.Name} cannot be read ({rule.Problem}); it is not expanded.");
                        foreach (string note in rule.IgnoredList) ctx.Warn(PimWarningCode.RecurrencePartIgnored, p.LineNumber, $"{p.Name}: {note}");
                        (p.NameIs("RRULE") ? rec.RuleList : rec.ExRuleList).Add(rule);
                    }
                    else if (p.NameIs("RDATE") || p.NameIs("EXDATE"))
                    {
                        rec ??= new CalendarRecurrence(item);
                        (p.NameIs("RDATE") ? rec.RDateList : rec.ExDateList).AddRange(CalendarComponent.ParseDateList(p, out _));
                        if (p.NameIs("RDATE"))
                        {
                            rec.RPeriodList.AddRange(CalendarComponent.ParsePeriods(p, out int badEnds));
                            if (badEnds > 0)
                                ctx.Warn(PimWarningCode.InvalidValue, p.LineNumber,
                                    $"{badEnds} period(s) of RDATE have an end or duration that cannot be read; those occurrences use the item's own length.");
                        }
                    }
                }
                if (rec is not null && (rec.RuleList.Count > 0 || rec.RDateList.Count > 0)) item.Recurrence = rec;
            }
            else if (c is CalendarTimeZoneObservance obs)
            {
                if (obs.Start is null || obs.OffsetFrom is null || obs.OffsetTo is null)
                {
                    var missing = new List<string>(3);
                    if (obs.Start is null) missing.Add("DTSTART");
                    if (obs.OffsetFrom is null) missing.Add("TZOFFSETFROM");
                    if (obs.OffsetTo is null) missing.Add("TZOFFSETTO");
                    ctx.Warn(PimWarningCode.TimeZoneObservanceIncomplete, obs.LineNumber,
                        $"{obs.Name} has no usable {string.Join(", ", missing)}; it is kept but not used to work out times.");
                }
                if (obs.FindProperty("RRULE") is CalendarProperty rr)
                {
                    RecurrenceRule rule = RecurrenceRule.Parse(rr.Value, o.MaxRuleListValues);
                    if (!rule.IsValid) ctx.Warn(PimWarningCode.InvalidValue, rr.LineNumber, $"RRULE cannot be read ({rule.Problem}).");
                    if (!rule.IsValid || !rule.IsSupported)
                        ctx.Warn(PimWarningCode.TimeZoneRuleIgnored, rr.LineNumber,
                            $"The {obs.Name} RRULE is {(rule.IsValid ? "not supported" : "not readable")}; only the observance's DTSTART and RDATEs are used.");
                    foreach (string note in rule.IgnoredList) ctx.Warn(PimWarningCode.RecurrencePartIgnored, rr.LineNumber, $"RRULE: {note}");
                    obs.Rule = rule;
                }
            }
        }
        items.Sort((a, b) => a.LineNumber.CompareTo(b.LineNumber));
        var masters = new Dictionary<string, CalendarItem>(StringComparer.Ordinal);
        foreach (CalendarItem i in items)
            if (i.Uid is string uid && i.RecurrenceId is null && !masters.ContainsKey(uid)) masters[uid] = i;
        foreach (CalendarItem i in items)
            if (i.Uid is string uid && i.RecurrenceId is CalendarDateTime rid && masters.TryGetValue(uid, out CalendarItem? m) && m.GetType() == i.GetType())
            {
                foreach (CalendarItem earlier in m.OverrideList)
                    if (earlier.RecurrenceId is CalendarDateTime er && er == rid)
                    {
                        ctx.Warn(PimWarningCode.DuplicateOverride, i.LineNumber,
                            $"RECURRENCE-ID {rid.Raw} of UID {uid} is also given at line {earlier.LineNumber}; the later one is used for that occurrence.");
                        break;
                    }
                m.OverrideList.Add(i);
            }
    }

    private static bool IsBlank(byte[] b)
    {
        foreach (byte x in b) if (x != ' ' && x != '\t') return false;
        return true;
    }
}
