using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Chuvadi.Structured.Reports;

/// <summary>
/// A DMARC aggregate (rua) report: RFC 7489 appendix C, and the later "dmarc-2.0" namespace with its extra policy
/// fields. Elements are matched by local name, so both namespaces (and none) read the same way.
///
/// <para><b>Values are exactly as written</b> (no trimming, no case change). Where a value is a number or a time, a
/// parsed form is offered next to it and is null when the text does not parse. Elements the model does not name are
/// still in <see cref="Document"/>, the whole report as read, and each is listed in <see cref="Warnings"/>.</para>
/// </summary>
public sealed class DmarcAggregateReport
{
    internal DmarcAggregateReport(XDocument document)
    {
        Document = document;
        XElement root = document.Root!;
        Version = Text(root, "version");
        Metadata = new DmarcReportMetadata(Child(root, "report_metadata"));
        XElement? pp = Child(root, "policy_published");
        PolicyPublished = pp is null ? null : new DmarcPolicyPublished(pp);
        Records = Children(root, "record").Select(r => new DmarcRecord(r)).ToArray();
        var sink = new Internal.ReportAudit.Sink();
        Internal.ReportAudit.AuditXml(root, Internal.ReportAudit.Dmarc, sink);
        Warnings = sink.List;
        WarningsNotRecorded = sink.NotRecorded;
    }

    /// <summary>The whole report as read, for anything the typed model does not name.</summary>
    public XDocument Document { get; }

    /// <summary>
    /// Everything in the report the typed model does not show as written (D-507), in document order: elements,
    /// attributes and text it does not read (dmarc-2.0's <c>extensions</c> among them), elements given more than once
    /// where it reads one (the first is used), and numbers and times that do not parse. Each has its path. Nothing is
    /// lost: all of it is in <see cref="Document"/>. At most 1,000 are listed; see <see cref="WarningsNotRecorded"/>.
    /// </summary>
    public IReadOnlyList<StructuredWarning> Warnings { get; }

    /// <summary>How many warnings were not listed because <see cref="Warnings"/> holds 1,000.</summary>
    public long WarningsNotRecorded { get; }

    /// <summary><c>version</c>, or null when absent.</summary>
    public string? Version { get; }

    /// <summary><c>report_metadata</c>. Its properties are null when the element is absent.</summary>
    public DmarcReportMetadata Metadata { get; }

    /// <summary><c>policy_published</c>, or null when absent.</summary>
    public DmarcPolicyPublished? PolicyPublished { get; }

    /// <summary>Every <c>record</c>, in document order.</summary>
    public IReadOnlyList<DmarcRecord> Records { get; }

    internal static XElement? Child(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    internal static IEnumerable<XElement> Children(XElement? parent, string localName)
        => parent is null ? Enumerable.Empty<XElement>() : parent.Elements().Where(e => e.Name.LocalName == localName);

    internal static string? Text(XElement? parent, string localName) => Child(parent, localName)?.Value;

    internal static long? ParseInteger(string? s)
        => long.TryParse(s, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out long v) ? v : null;

    internal static DateTimeOffset? ParseUnixSeconds(string? s)
    {
        long? v = ParseInteger(s);
        if (v is not long secs) return null;
        try { return DateTimeOffset.FromUnixTimeSeconds(secs); }
        catch (ArgumentOutOfRangeException) { return null; }
    }
}

/// <summary><c>report_metadata</c> of a DMARC aggregate report.</summary>
public sealed class DmarcReportMetadata
{
    internal DmarcReportMetadata(XElement? e)
    {
        OrganizationName = DmarcAggregateReport.Text(e, "org_name");
        Email = DmarcAggregateReport.Text(e, "email");
        ExtraContactInfo = DmarcAggregateReport.Text(e, "extra_contact_info");
        ReportId = DmarcAggregateReport.Text(e, "report_id");
        XElement? range = DmarcAggregateReport.Child(e, "date_range");
        DateRangeBeginText = DmarcAggregateReport.Text(range, "begin");
        DateRangeEndText = DmarcAggregateReport.Text(range, "end");
        Errors = DmarcAggregateReport.Children(e, "error").Select(x => x.Value).ToArray();
        Generator = DmarcAggregateReport.Text(e, "generator");
    }

    /// <summary><c>org_name</c>.</summary>
    public string? OrganizationName { get; }
    /// <summary><c>email</c>.</summary>
    public string? Email { get; }
    /// <summary><c>extra_contact_info</c>.</summary>
    public string? ExtraContactInfo { get; }
    /// <summary><c>report_id</c>.</summary>
    public string? ReportId { get; }
    /// <summary><c>date_range/begin</c> as written (seconds since 1970-01-01 UTC).</summary>
    public string? DateRangeBeginText { get; }
    /// <summary><c>date_range/end</c> as written.</summary>
    public string? DateRangeEndText { get; }
    /// <summary><see cref="DateRangeBeginText"/> as a UTC time, or null when it is not an integer in range.</summary>
    public DateTimeOffset? DateRangeBegin => DmarcAggregateReport.ParseUnixSeconds(DateRangeBeginText);
    /// <summary><see cref="DateRangeEndText"/> as a UTC time, or null when it is not an integer in range.</summary>
    public DateTimeOffset? DateRangeEnd => DmarcAggregateReport.ParseUnixSeconds(DateRangeEndText);
    /// <summary>Every <c>error</c>, as written.</summary>
    public IReadOnlyList<string> Errors { get; }
    /// <summary><c>generator</c> (dmarc-2.0), or null.</summary>
    public string? Generator { get; }
}

/// <summary><c>policy_published</c>: the DMARC record the reporter found for the domain.</summary>
public sealed class DmarcPolicyPublished
{
    internal DmarcPolicyPublished(XElement e)
    {
        Domain = DmarcAggregateReport.Text(e, "domain");
        Adkim = DmarcAggregateReport.Text(e, "adkim");
        Aspf = DmarcAggregateReport.Text(e, "aspf");
        Policy = DmarcAggregateReport.Text(e, "p");
        SubdomainPolicy = DmarcAggregateReport.Text(e, "sp");
        PercentageText = DmarcAggregateReport.Text(e, "pct");
        FailureReportingOptions = DmarcAggregateReport.Text(e, "fo");
        NonexistentSubdomainPolicy = DmarcAggregateReport.Text(e, "np");
        Testing = DmarcAggregateReport.Text(e, "testing");
        DiscoveryMethod = DmarcAggregateReport.Text(e, "discovery_method");
    }

    /// <summary><c>domain</c>.</summary>
    public string? Domain { get; }
    /// <summary><c>adkim</c> (r or s).</summary>
    public string? Adkim { get; }
    /// <summary><c>aspf</c> (r or s).</summary>
    public string? Aspf { get; }
    /// <summary><c>p</c> (none, quarantine or reject).</summary>
    public string? Policy { get; }
    /// <summary><c>sp</c>.</summary>
    public string? SubdomainPolicy { get; }
    /// <summary><c>pct</c> as written.</summary>
    public string? PercentageText { get; }
    /// <summary><see cref="PercentageText"/> as an integer, or null.</summary>
    public long? Percentage => DmarcAggregateReport.ParseInteger(PercentageText);
    /// <summary><c>fo</c>.</summary>
    public string? FailureReportingOptions { get; }
    /// <summary><c>np</c> (dmarc-2.0).</summary>
    public string? NonexistentSubdomainPolicy { get; }
    /// <summary><c>testing</c> (dmarc-2.0).</summary>
    public string? Testing { get; }
    /// <summary><c>discovery_method</c> (dmarc-2.0).</summary>
    public string? DiscoveryMethod { get; }
}

/// <summary>One <c>record</c>: the messages from one source IP with one set of results.</summary>
public sealed class DmarcRecord
{
    internal DmarcRecord(XElement e)
    {
        XElement? row = DmarcAggregateReport.Child(e, "row");
        SourceIp = DmarcAggregateReport.Text(row, "source_ip");
        CountText = DmarcAggregateReport.Text(row, "count");
        XElement? pe = DmarcAggregateReport.Child(row, "policy_evaluated");
        Disposition = DmarcAggregateReport.Text(pe, "disposition");
        DkimAligned = DmarcAggregateReport.Text(pe, "dkim");
        SpfAligned = DmarcAggregateReport.Text(pe, "spf");
        Reasons = DmarcAggregateReport.Children(pe, "reason")
            .Select(r => new DmarcPolicyOverrideReason(DmarcAggregateReport.Text(r, "type"), DmarcAggregateReport.Text(r, "comment")))
            .ToArray();
        XElement? ids = DmarcAggregateReport.Child(e, "identifiers");
        EnvelopeTo = DmarcAggregateReport.Text(ids, "envelope_to");
        EnvelopeFrom = DmarcAggregateReport.Text(ids, "envelope_from");
        HeaderFrom = DmarcAggregateReport.Text(ids, "header_from");
        XElement? auth = DmarcAggregateReport.Child(e, "auth_results");
        DkimResults = DmarcAggregateReport.Children(auth, "dkim")
            .Select(d => new DmarcDkimResult(DmarcAggregateReport.Text(d, "domain"), DmarcAggregateReport.Text(d, "selector"),
                DmarcAggregateReport.Text(d, "result"), DmarcAggregateReport.Text(d, "human_result")))
            .ToArray();
        SpfResults = DmarcAggregateReport.Children(auth, "spf")
            .Select(s => new DmarcSpfResult(DmarcAggregateReport.Text(s, "domain"), DmarcAggregateReport.Text(s, "scope"),
                DmarcAggregateReport.Text(s, "result"), DmarcAggregateReport.Text(s, "human_result")))
            .ToArray();
    }

    /// <summary><c>row/source_ip</c>, as written (not parsed, so nothing is changed).</summary>
    public string? SourceIp { get; }
    /// <summary><c>row/count</c> as written.</summary>
    public string? CountText { get; }
    /// <summary><see cref="CountText"/> as an integer, or null.</summary>
    public long? Count => DmarcAggregateReport.ParseInteger(CountText);
    /// <summary><c>policy_evaluated/disposition</c> (none, quarantine, reject).</summary>
    public string? Disposition { get; }
    /// <summary><c>policy_evaluated/dkim</c>: the DMARC-aligned DKIM result (pass or fail).</summary>
    public string? DkimAligned { get; }
    /// <summary><c>policy_evaluated/spf</c>: the DMARC-aligned SPF result (pass or fail).</summary>
    public string? SpfAligned { get; }
    /// <summary>Every <c>policy_evaluated/reason</c>.</summary>
    public IReadOnlyList<DmarcPolicyOverrideReason> Reasons { get; }
    /// <summary><c>identifiers/envelope_to</c>.</summary>
    public string? EnvelopeTo { get; }
    /// <summary><c>identifiers/envelope_from</c>.</summary>
    public string? EnvelopeFrom { get; }
    /// <summary><c>identifiers/header_from</c>.</summary>
    public string? HeaderFrom { get; }
    /// <summary>Every <c>auth_results/dkim</c>.</summary>
    public IReadOnlyList<DmarcDkimResult> DkimResults { get; }
    /// <summary>Every <c>auth_results/spf</c>.</summary>
    public IReadOnlyList<DmarcSpfResult> SpfResults { get; }
}

/// <summary>A <c>reason</c> for a policy override.</summary>
public sealed record DmarcPolicyOverrideReason(string? Type, string? Comment);

/// <summary>An <c>auth_results/dkim</c> entry.</summary>
public sealed record DmarcDkimResult(string? Domain, string? Selector, string? Result, string? HumanResult);

/// <summary>An <c>auth_results/spf</c> entry.</summary>
public sealed record DmarcSpfResult(string? Domain, string? Scope, string? Result, string? HumanResult);
