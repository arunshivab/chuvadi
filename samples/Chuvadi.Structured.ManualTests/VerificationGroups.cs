using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Chuvadi.Structured;
using Chuvadi.Structured.Reports;

namespace Chuvadi.Structured.ManualTests
{
    /// <summary>End-to-end checks of the public API. Fictional domains only.</summary>
    public static class VerificationGroups
    {
        public static IEnumerable<Action> All() => new Action[]
        {
            DmarcGzip, DmarcZipV2Namespace, TlsReportJson, DtdAndEntitiesRefused, BadBytesRefused, BombsStopped, LegacyDeclaredEncoding,
        };

        private static void Check(bool ok, string what) { if (!ok) throw new InvalidOperationException(what); }
        private static byte[] U8(string s) => new UTF8Encoding(false).GetBytes(s);

        private static byte[] Gz(byte[] b)
        {
            var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, true)) gz.Write(b);
            return ms.ToArray();
        }

        private const string Dmarc = "<?xml version=\"1.0\"?><feedback><report_metadata><org_name>example.net</org_name><report_id>7 </report_id><date_range><begin>1764201600</begin><end>1764287999</end></date_range></report_metadata><policy_published><domain>example.com</domain><p>none</p></policy_published><record><row><source_ip>198.51.100.4</source_ip><count>007</count><policy_evaluated><disposition>none</disposition><dkim>fail</dkim><spf>pass</spf></policy_evaluated></row><identifiers><header_from>Example.COM</header_from></identifiers><auth_results><spf><domain>example.com</domain><result>pass</result></spf></auth_results></record></feedback>";

        private static void DmarcGzip()
        {
            DmarcAggregateReport r = MailReports.ReadDmarcAggregate(Gz(U8(Dmarc)));
            Check(r.Metadata.ReportId == "7 " && r.Records.Single().CountText == "007" && r.Records.Single().Count == 7 && r.Records.Single().HeaderFrom == "Example.COM", "values as written");
        }

        private static void DmarcZipV2Namespace()
        {
            var ms = new MemoryStream();
            using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
            using (var s = z.CreateEntry("example.com!example.net!1764201600!1764287999.xml").Open())
                s.Write(U8(Dmarc.Replace("<feedback>", "<feedback xmlns=\"urn:ietf:params:xml:ns:dmarc-2.0\">")));
            Check(MailReports.ReadDmarcAggregate(ms.ToArray()).PolicyPublished!.Domain == "example.com", "zip and dmarc-2.0 namespace");
        }

        private static void TlsReportJson()
        {
            TlsReport t = MailReports.ReadTlsReport(Gz(U8("{\"organization-name\":\"Company-X\",\"date-range\":{\"start-datetime\":\"2026-11-26T00:00:00Z\",\"end-datetime\":\"2026-11-26T23:59:59Z\"},\"report-id\":\"r\",\"policies\":[{\"policy\":{\"policy-type\":\"sts\",\"policy-domain\":\"example.com\",\"mx-host\":\"mx.example.com\"},\"summary\":{\"total-successful-session-count\":10,\"total-failure-session-count\":2},\"failure-details\":[{\"result-type\":\"certificate-expired\",\"failed-session-count\":2}]}]}")));
            Check(t.Policies.Single().MxHosts.Single() == "mx.example.com" && t.Policies.Single().FailureDetails.Single().FailedSessionCount == 2, "TLS report");
        }

        private static void DtdAndEntitiesRefused()
        {
            foreach (string x in new[] { "<!DOCTYPE a><a/>", "<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><a>&e;</a>" })
            {
                try { StructuredReader.ReadXml(U8(x)); throw new InvalidOperationException("DTD accepted"); }
                catch (StructuredFormatException) { }
            }
        }

        private static void BadBytesRefused()
        {
            byte[] b = U8("{\"a\":\"xx\"}");
            b[6] = 0xFF;
            try { StructuredReader.ReadJson(b).Dispose(); throw new InvalidOperationException("bad byte accepted"); }
            catch (StructuredFormatException ex) { Check(ex.Message.Contains("offset 6"), "offset in message"); }
        }

        private static void BombsStopped()
        {
            try { StructuredReader.ReadXml(Gz(new byte[64 * 1024 * 1024])); throw new InvalidOperationException("bomb accepted"); }
            catch (StructuredLimitExceededException ex) { Check(ex.LimitName == "MaxCompressionRatio", "ratio limit"); }
        }

        private static void LegacyDeclaredEncoding()
        {
            byte[] b = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>café</a>");
            Check(StructuredReader.ReadXml(b).Root!.Value == "café", "windows-1252");
        }
    }
}
