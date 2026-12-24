using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace Chuvadi.Structured.Reports;

/// <summary>
/// An SMTP TLS report (TLS-RPT, RFC 8460 section 4). Strings are exactly as written. Counts are read as 64-bit
/// integers and are null when absent or not an integer; times are offered as written and parsed (null when the text
/// is not an RFC 3339 date-time). A member given more than once is read from its first occurrence. Everything as read,
/// including members the model does not name, is in <see cref="Json"/>, and each such member is listed in
/// <see cref="Warnings"/> (D-507).
/// </summary>
public sealed class TlsReport
{
    /// <param name="root">An element that outlives its document (from <see cref="JsonElement.Clone"/>).</param>
    internal TlsReport(JsonElement root)
    {
        Json = root;
        var sink = new Internal.ReportAudit.Sink();
        Internal.ReportAudit.AuditJson(root, Internal.ReportAudit.Tls, sink);
        Warnings = sink.List;
        WarningsNotRecorded = sink.NotRecorded;
        OrganizationName = Str(root, "organization-name");
        if (First(root, "date-range", out JsonElement range) && range.ValueKind == JsonValueKind.Object)
        {
            StartText = Str(range, "start-datetime");
            EndText = Str(range, "end-datetime");
        }
        ContactInfo = Str(root, "contact-info");
        ReportId = Str(root, "report-id");
        var policies = new List<TlsReportPolicy>();
        if (First(root, "policies", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            foreach (JsonElement p in list.EnumerateArray())
                if (p.ValueKind == JsonValueKind.Object) policies.Add(new TlsReportPolicy(p));
        Policies = policies;
    }

    /// <summary>The whole report as read (duplicates, numbers' exact text and members the model does not name included). It does not need disposing.</summary>
    public JsonElement Json { get; }

    /// <summary>
    /// Everything in the report the typed model does not show as written (D-507), in order: members it does not read,
    /// members given more than once (the first is used), and values of the wrong kind or that do not parse. Each has an
    /// RFC 6901 JSON Pointer. Nothing is lost: all of it is in <see cref="Json"/>. At most 1,000 are listed; see
    /// <see cref="WarningsNotRecorded"/>.
    /// </summary>
    public IReadOnlyList<StructuredWarning> Warnings { get; }

    /// <summary>How many warnings were not listed because <see cref="Warnings"/> holds 1,000.</summary>
    public long WarningsNotRecorded { get; }

    /// <summary><c>organization-name</c>.</summary>
    public string? OrganizationName { get; }
    /// <summary><c>date-range/start-datetime</c> as written.</summary>
    public string? StartText { get; }
    /// <summary><c>date-range/end-datetime</c> as written.</summary>
    public string? EndText { get; }
    /// <summary><see cref="StartText"/> parsed, or null.</summary>
    public DateTimeOffset? Start => ParseTime(StartText);
    /// <summary><see cref="EndText"/> parsed, or null.</summary>
    public DateTimeOffset? End => ParseTime(EndText);
    /// <summary><c>contact-info</c>.</summary>
    public string? ContactInfo { get; }
    /// <summary><c>report-id</c>.</summary>
    public string? ReportId { get; }
    /// <summary>Every object in <c>policies</c>, in order.</summary>
    public IReadOnlyList<TlsReportPolicy> Policies { get; }

    /// <summary>
    /// The first member named <paramref name="name"/> (a duplicate is read from its first occurrence, as DMARC is;
    /// <see cref="JsonElement.TryGetProperty(string, out JsonElement)"/> would give the last).
    /// </summary>
    internal static bool First(JsonElement obj, string name, out JsonElement value)
    {
        foreach (JsonProperty p in obj.EnumerateObject())
            if (p.NameEquals(name)) { value = p.Value; return true; }
        value = default;
        return false;
    }

    internal static string? Str(JsonElement obj, string name)
        => First(obj, name, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    internal static long? Int(JsonElement obj, string name)
        => First(obj, name, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) ? n : null;

    /// <summary>A list of strings; a single string is read as a list of one (some reporters write mx-host that way).</summary>
    internal static IReadOnlyList<string> StrList(JsonElement obj, string name)
    {
        if (!First(obj, name, out JsonElement v)) return Array.Empty<string>();
        if (v.ValueKind == JsonValueKind.String) return new[] { v.GetString()! };
        if (v.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
        var r = new List<string>();
        foreach (JsonElement s in v.EnumerateArray())
            if (s.ValueKind == JsonValueKind.String) r.Add(s.GetString()!);
        return r;
    }

    internal static DateTimeOffset? ParseTime(string? s)
        => s is not null && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset t) ? t : null;
}

/// <summary>One entry of <c>policies</c>.</summary>
public sealed class TlsReportPolicy
{
    internal TlsReportPolicy(JsonElement e)
    {
        if (TlsReport.First(e, "policy", out JsonElement p) && p.ValueKind == JsonValueKind.Object)
        {
            PolicyType = TlsReport.Str(p, "policy-type");
            PolicyStrings = TlsReport.StrList(p, "policy-string");
            PolicyDomain = TlsReport.Str(p, "policy-domain");
            MxHosts = TlsReport.StrList(p, "mx-host");
        }
        else
        {
            PolicyStrings = Array.Empty<string>();
            MxHosts = Array.Empty<string>();
        }
        if (TlsReport.First(e, "summary", out JsonElement s) && s.ValueKind == JsonValueKind.Object)
        {
            TotalSuccessfulSessionCount = TlsReport.Int(s, "total-successful-session-count");
            TotalFailureSessionCount = TlsReport.Int(s, "total-failure-session-count");
        }
        var details = new List<TlsReportFailureDetail>();
        if (TlsReport.First(e, "failure-details", out JsonElement fd) && fd.ValueKind == JsonValueKind.Array)
            foreach (JsonElement d in fd.EnumerateArray())
                if (d.ValueKind == JsonValueKind.Object) details.Add(new TlsReportFailureDetail(d));
        FailureDetails = details;
    }

    /// <summary><c>policy/policy-type</c> (tlsa, sts, no-policy-found).</summary>
    public string? PolicyType { get; }
    /// <summary><c>policy/policy-string</c>.</summary>
    public IReadOnlyList<string> PolicyStrings { get; }
    /// <summary><c>policy/policy-domain</c>.</summary>
    public string? PolicyDomain { get; }
    /// <summary><c>policy/mx-host</c>.</summary>
    public IReadOnlyList<string> MxHosts { get; }
    /// <summary><c>summary/total-successful-session-count</c>.</summary>
    public long? TotalSuccessfulSessionCount { get; }
    /// <summary><c>summary/total-failure-session-count</c>.</summary>
    public long? TotalFailureSessionCount { get; }
    /// <summary>Every object in <c>failure-details</c>.</summary>
    public IReadOnlyList<TlsReportFailureDetail> FailureDetails { get; }
}

/// <summary>One entry of <c>failure-details</c>.</summary>
public sealed class TlsReportFailureDetail
{
    internal TlsReportFailureDetail(JsonElement d)
    {
        ResultType = TlsReport.Str(d, "result-type");
        SendingMtaIp = TlsReport.Str(d, "sending-mta-ip");
        ReceivingMxHostname = TlsReport.Str(d, "receiving-mx-hostname");
        ReceivingMxHelo = TlsReport.Str(d, "receiving-mx-helo");
        ReceivingIp = TlsReport.Str(d, "receiving-ip");
        FailedSessionCount = TlsReport.Int(d, "failed-session-count");
        AdditionalInformation = TlsReport.Str(d, "additional-information");
        FailureReasonCode = TlsReport.Str(d, "failure-reason-code");
    }

    /// <summary><c>result-type</c>.</summary>
    public string? ResultType { get; }
    /// <summary><c>sending-mta-ip</c>.</summary>
    public string? SendingMtaIp { get; }
    /// <summary><c>receiving-mx-hostname</c>.</summary>
    public string? ReceivingMxHostname { get; }
    /// <summary><c>receiving-mx-helo</c>.</summary>
    public string? ReceivingMxHelo { get; }
    /// <summary><c>receiving-ip</c>.</summary>
    public string? ReceivingIp { get; }
    /// <summary><c>failed-session-count</c>.</summary>
    public long? FailedSessionCount { get; }
    /// <summary><c>additional-information</c>.</summary>
    public string? AdditionalInformation { get; }
    /// <summary><c>failure-reason-code</c>.</summary>
    public string? FailureReasonCode { get; }
}
