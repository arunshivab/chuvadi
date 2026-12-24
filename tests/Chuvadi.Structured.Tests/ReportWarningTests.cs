using System.Text;
using System.Text.Json;
using Chuvadi.Structured.Reports;
using static Chuvadi.Structured.Tests.TestData;

namespace Chuvadi.Structured.Tests;

/// <summary>
/// D-507: the typed reports say what they do not show (Warnings, with paths) and TlsReport keeps the whole report
/// (Json). Each test fails on 9d6bafd (0.1.0): it reads a member 0.2.0 adds, and the duplicate test also asserts the
/// first-occurrence rule, where 0.1.0's TLS report used the last.
/// </summary>
public class ReportWarningTests
{
    private static string Codes(IEnumerable<StructuredWarning> w) => string.Join("; ", w.Select(x => $"{x.Code} {x.Path}"));

    [Fact]
    public void The_sample_reports_give_no_warnings()
    {
        Assert.Empty(MailReports.ReadDmarcAggregate(Utf8(DmarcRfc7489)).Warnings);
        Assert.Empty(MailReports.ReadDmarcAggregate(Utf8(DmarcV2)).Warnings);
        TlsReport t = MailReports.ReadTlsReport(Gzip(Utf8(TlsRpt)));
        Assert.Empty(t.Warnings);
        Assert.Equal(0, t.WarningsNotRecorded);
    }

    // ---- TLS-RPT ----------------------------------------------------------------------------------------------

    private const string Tls = "{\"organization-name\":\"First\",\"organization-name\":\"Second\",\"x-vendor\":{\"a\":1},"
        + "\"date-range\":{\"start-datetime\":\"yesterday\",\"end-datetime\":\"2026-11-26T23:59:59Z\"},"
        + "\"policies\":[{\"policy\":{\"policy-type\":\"sts\",\"x-extra\":true,\"mx-host\":[\"mx.example\",7]},"
        + "\"summary\":{\"total-successful-session-count\":\"many\",\"total-failure-session-count\":2},"
        + "\"failure-details\":[\"oops\",{\"result-type\":\"certificate-expired\",\"failed-session-count\":2}]}]}";

    [Fact]
    public void Tls_report_keeps_the_whole_report_as_read()
    {
        TlsReport r = MailReports.ReadTlsReport(Utf8(Tls));
        Assert.Equal(1, r.Json.GetProperty("x-vendor").GetProperty("a").GetInt32());
        Assert.True(r.Json.GetProperty("policies")[0].GetProperty("policy").GetProperty("x-extra").GetBoolean());
        Assert.Equal("\"many\"", r.Json.GetProperty("policies")[0].GetProperty("summary").GetProperty("total-successful-session-count").GetRawText());
        Assert.Contains("\"Second\"", r.Json.GetRawText()); // the later duplicate too
    }

    [Fact]
    public void Tls_report_warnings_have_json_pointers()
    {
        TlsReport r = MailReports.ReadTlsReport(Utf8(Tls));
        Assert.Equal("First", r.OrganizationName); // a duplicate is read from its first occurrence, as DMARC's are
        Assert.Null(r.Policies[0].TotalSuccessfulSessionCount);
        Assert.Equal(new[] { "mx.example" }, r.Policies[0].MxHosts);
        Assert.Single(r.Policies[0].FailureDetails);
        Assert.Equal(
            "Duplicate /organization-name#2; NotModelled /x-vendor; ValueNotParsed /date-range/start-datetime; "
            + "NotModelled /policies/0/policy/x-extra; ValueNotParsed /policies/0/policy/mx-host/1; "
            + "ValueNotParsed /policies/0/summary/total-successful-session-count; ValueNotParsed /policies/0/failure-details/0",
            Codes(r.Warnings));
        Assert.Contains("yesterday", r.Warnings[2].Message);
    }

    [Fact]
    public void Json_pointer_escapes_tilde_and_slash()
    {
        TlsReport r = MailReports.ReadTlsReport(Utf8("{\"a/b~c\":1,\"policies\":[]}"));
        Assert.Equal("/a~1b~0c", Assert.Single(r.Warnings).Path);
    }

    [Fact]
    public void Warnings_stop_at_1000_and_the_rest_are_counted()
    {
        var sb = new StringBuilder("{\"policies\":[]");
        for (int i = 0; i < 1005; i++) sb.Append(",\"x").Append(i).Append("\":0");
        sb.Append('}');
        TlsReport r = MailReports.ReadTlsReport(Utf8(sb.ToString()));
        Assert.Equal(1000, r.Warnings.Count);
        Assert.Equal(5, r.WarningsNotRecorded);
    }

    // ---- DMARC ------------------------------------------------------------------------------------------------

    private const string Dmarc = "<feedback xmlns=\"urn:ietf:params:xml:ns:dmarc-2.0\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" note=\"x\">"
        + "<report_metadata><org_name>First</org_name><org_name>Second</org_name><date_range><begin>soon</begin><end>1764287999</end></date_range></report_metadata>"
        + "<record><row><source_ip>192.0.2.1</source_ip><count>1</count></row></record>"
        + "<record><row><source_ip>192.0.2.2</source_ip><count>2</count></row></record>"
        + "<record><row><source_ip>192.0.2.3</source_ip><count>many</count><x-vendor>v</x-vendor></row></record>"
        + "<extensions><ext>1</ext></extensions></feedback>";

    [Fact]
    public void Dmarc_warnings_have_paths()
    {
        DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Utf8(Dmarc));
        Assert.Equal("First", r.Metadata.OrganizationName);
        Assert.Null(r.Records[2].Count);
        Assert.Equal(
            "NotModelled /feedback/@note; Duplicate /feedback/report_metadata/org_name[2]; "
            + "ValueNotParsed /feedback/report_metadata/date_range/begin; ValueNotParsed /feedback/record[3]/row/count; "
            + "NotModelled /feedback/record[3]/row/x-vendor; NotModelled /feedback/extensions",
            Codes(r.Warnings));
        Assert.Equal(0, r.WarningsNotRecorded);
    }

    [Fact]
    public void Dmarc_text_inside_a_group_and_elements_inside_a_value_are_warned()
    {
        DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Utf8("<feedback><record>stray<row><source_ip>192.0.2.1<b>x</b></source_ip></row></record></feedback>"));
        Assert.Equal("192.0.2.1x", r.Records[0].SourceIp); // as 0.1.0: the text, run together
        Assert.Equal("NotModelled /feedback/record/text(); NotModelled /feedback/record/row/source_ip", Codes(r.Warnings));
    }

    [Fact]
    public void Dmarc_bad_numbers_now_say_so()
    {
        // ReportTests.Dmarc_missing_parts_are_null_and_bad_numbers_too reads the same text; 0.2.0 adds the warning.
        DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Utf8("<feedback><record><row><count>many</count></row></record></feedback>"));
        StructuredWarning w = Assert.Single(r.Warnings);
        Assert.Equal(StructuredWarningCode.ValueNotParsed, w.Code);
        Assert.Equal("/feedback/record/row/count", w.Path);
    }
}
