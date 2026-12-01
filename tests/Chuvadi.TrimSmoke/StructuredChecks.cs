using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Structured;
using Chuvadi.Structured.Reports;

// Chuvadi.Structured in the trim and NativeAOT smoke app: a gzipped DMARC report, a TLS report, a DTD refused,
// a depth limit hit, a windows-1252 XML declaration.
internal static class StructuredChecks
{
    internal static string Run()
    {
        string dmarc = "<?xml version=\"1.0\"?><feedback><report_metadata><org_name>example.net</org_name><report_id>1</report_id>"
            + "<date_range><begin>1764201600</begin><end>1764287999</end></date_range></report_metadata>"
            + "<policy_published><domain>example.com</domain><p>reject</p></policy_published>"
            + "<record><row><source_ip>192.0.2.1</source_ip><count>3</count><policy_evaluated><disposition>none</disposition>"
            + "<dkim>pass</dkim><spf>pass</spf></policy_evaluated></row><identifiers><header_from>example.com</header_from></identifiers>"
            + "<auth_results><spf><domain>example.com</domain><result>pass</result></spf></auth_results></record></feedback>";
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(Encoding.UTF8.GetBytes(dmarc));
        DmarcAggregateReport report = MailReports.ReadDmarcAggregate(ms.ToArray());
        Require(report.Records.Single().Count == 3 && report.PolicyPublished!.Policy == "reject", "DMARC report");
        TlsReport tls = MailReports.ReadTlsReport(Encoding.UTF8.GetBytes(
            "{\"organization-name\":\"x\",\"policies\":[{\"policy\":{\"policy-type\":\"sts\",\"mx-host\":[\"mx.example.com\"]},\"summary\":{\"total-successful-session-count\":5,\"total-failure-session-count\":1}}]}"));
        Require(tls.Policies.Single().TotalSuccessfulSessionCount == 5, "TLS report");
        Require(Throws(() => StructuredReader.ReadXml(Encoding.UTF8.GetBytes("<!DOCTYPE a><a/>"))), "DTD refused");
        Require(Throws(() => StructuredReader.ReadJson(Encoding.UTF8.GetBytes(new string('[', 65) + new string(']', 65)))), "depth limit");
        byte[] legacy = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>€</a>");
        Require(StructuredReader.ReadXml(legacy).Root!.Value == "€", "windows-1252 declaration");
        return "structured xml+json";
    }

    private static bool Throws(Action a)
    {
        try { a(); return false; }
        catch (StructuredFormatException) { return true; }
    }

    private static void Require(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Structured: " + what);
    }
}
