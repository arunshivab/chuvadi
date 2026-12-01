using Chuvadi.Structured.Reports;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

public class ReportTests
{
    [Fact]
    public void Dmarc_rfc7489_values_are_as_written()
    {
        DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Utf8(DmarcRfc7489));
        Assert.Equal("1.0", r.Version);
        Assert.Equal("mail.example.net", r.Metadata.OrganizationName);
        Assert.Equal("0123456789 ", r.Metadata.ReportId); // trailing space kept
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764201600), r.Metadata.DateRangeBegin);
        Assert.Equal("example.com", r.PolicyPublished!.Domain);
        Assert.Equal("quarantine", r.PolicyPublished.Policy);
        Assert.Equal(100, r.PolicyPublished.Percentage);
        Assert.Equal(2, r.Records.Count);
        DmarcRecord a = r.Records[0];
        Assert.Equal("192.0.2.10", a.SourceIp);
        Assert.Equal("007", a.CountText);
        Assert.Equal(7, a.Count);
        Assert.Equal("Example.com", a.HeaderFrom); // case kept
        Assert.Equal(new DmarcPolicyOverrideReason("forwarded", "Mail list"), a.Reasons.Single());
        Assert.Equal(new DmarcDkimResult("example.com", "s1", "pass", null), a.DkimResults.Single());
        Assert.Equal("bounce.example.org", a.SpfResults.Single().Domain);
        Assert.Equal("2001:db8::5", r.Records[1].SourceIp);
        Assert.Equal("mfrom", r.Records[1].SpfResults.Single().Scope);
    }

    [Fact]
    public void Dmarc_v2_namespace_and_compressed_forms()
    {
        foreach (byte[] input in new[] { Utf8(DmarcV2), Gzip(Utf8(DmarcV2)), ZipOf(("example.com!example.org!1!2.xml", Utf8(DmarcV2))) })
        {
            DmarcAggregateReport r = MailReports.ReadDmarcAggregate(input);
            Assert.Equal("Example Mail 2.0", r.Metadata.Generator);
            Assert.Equal("reject", r.PolicyPublished!.NonexistentSubdomainPolicy);
            Assert.Equal("treewalk", r.PolicyPublished.DiscoveryMethod);
            Assert.Equal("good", r.Records.Single().DkimResults.Single().HumanResult);
            Assert.Equal("urn:ietf:params:xml:ns:dmarc-2.0", r.Document.Root!.Name.NamespaceName);
        }
    }

    [Fact]
    public void Dmarc_missing_parts_are_null_and_bad_numbers_too()
    {
        DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Utf8("<feedback><record><row><count>many</count></row></record></feedback>"));
        Assert.Null(r.Version);
        Assert.Null(r.Metadata.ReportId);
        Assert.Null(r.PolicyPublished);
        Assert.Equal("many", r.Records.Single().CountText);
        Assert.Null(r.Records.Single().Count);
    }

    [Fact]
    public void Not_a_dmarc_report()
        => Assert.Throws<StructuredFormatException>(() => MailReports.ReadDmarcAggregate(Utf8("<html/>")));

    [Fact]
    public void Tls_report_rfc8460_example()
    {
        TlsReport r = MailReports.ReadTlsReport(Gzip(Utf8(TlsRpt)));
        Assert.Equal("Company-X", r.OrganizationName);
        Assert.Equal(new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero), r.Start);
        Assert.Equal("2026-11-26T23:59:59Z", r.EndText);
        TlsReportPolicy p = r.Policies.Single();
        Assert.Equal("sts", p.PolicyType);
        Assert.Equal(4, p.PolicyStrings.Count);
        Assert.Equal("*.mail.company-y.example", p.MxHosts.Single());
        Assert.Equal(5326, p.TotalSuccessfulSessionCount);
        Assert.Equal(303, p.TotalFailureSessionCount);
        Assert.Equal(3, p.FailureDetails.Count);
        Assert.Equal("203.0.113.56", p.FailureDetails[1].ReceivingIp);
        Assert.Equal("X509_V_ERR_PROXY_PATH_LENGTH_EXCEEDED", p.FailureDetails[2].FailureReasonCode);
    }

    [Fact]
    public void Tls_report_mx_host_as_one_string()
    {
        TlsReport r = MailReports.ReadTlsReport(Utf8("{\"policies\":[{\"policy\":{\"mx-host\":\"mx.example.com\"}}]}"));
        Assert.Equal("mx.example.com", r.Policies.Single().MxHosts.Single());
        Assert.Null(r.Start);
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("{\"organization-name\":\"x\"}")]
    [InlineData("{\"policies\":{}}")]
    public void Not_a_tls_report(string json)
        => Assert.Throws<StructuredFormatException>(() => MailReports.ReadTlsReport(Utf8(json)));
}
