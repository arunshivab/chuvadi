using System.IO.Compression;
using System.Text;
using Chuvadi.Zip;

namespace Chuvadi.Structured.Tests;

/// <summary>Test inputs. Domains and organisations are fictional (RFC 2606 example names).</summary>
internal static class TestData
{
    internal static byte[] Utf8(string s) => new UTF8Encoding(false).GetBytes(s);

    /// <summary>
    /// LF line ends (D-462). Every multi-line sample text in these tests goes through this once, so the tests read the
    /// same text whether the checkout gave the source file LF or CRLF (GitHub's Windows runner gives CRLF).
    /// SourceLineEndingTests checks that no multi-line literal skips it.
    /// </summary>
    internal static string Lf(string s) => s.ReplaceLineEndings("\n");

    internal static byte[] Gzip(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true)) gz.Write(data);
        return ms.ToArray();
    }

    internal static byte[] ZipOf(params (string Name, byte[] Data)[] files) => ZipWith(null, files);

    internal static byte[] ZipWith(string? password, params (string Name, byte[] Data)[] files)
    {
        using var ms = new MemoryStream();
        using (var w = ZipWriter.Create(ms, new ZipWriterOptions { LeaveOpen = true, Password = password }))
            foreach (var (name, data) in files) w.AddBytes(name, data);
        return ms.ToArray();
    }

    internal static readonly string DmarcRfc7489 = TestData.Lf("""
        <?xml version="1.0" encoding="UTF-8" ?>
        <feedback>
          <version>1.0</version>
          <report_metadata>
            <org_name>mail.example.net</org_name>
            <email>noreply-dmarc@example.net</email>
            <extra_contact_info>https://example.net/dmarc</extra_contact_info>
            <report_id>0123456789 </report_id>
            <date_range>
              <begin>1764201600</begin>
              <end>1764287999</end>
            </date_range>
          </report_metadata>
          <policy_published>
            <domain>example.com</domain>
            <adkim>r</adkim>
            <aspf>r</aspf>
            <p>quarantine</p>
            <sp>none</sp>
            <pct>100</pct>
          </policy_published>
          <record>
            <row>
              <source_ip>192.0.2.10</source_ip>
              <count>007</count>
              <policy_evaluated>
                <disposition>none</disposition>
                <dkim>pass</dkim>
                <spf>fail</spf>
                <reason><type>forwarded</type><comment>Mail list</comment></reason>
              </policy_evaluated>
            </row>
            <identifiers>
              <header_from>Example.com</header_from>
            </identifiers>
            <auth_results>
              <dkim><domain>example.com</domain><selector>s1</selector><result>pass</result></dkim>
              <spf><domain>bounce.example.org</domain><result>fail</result></spf>
            </auth_results>
          </record>
          <record>
            <row><source_ip>2001:db8::5</source_ip><count>2</count>
              <policy_evaluated><disposition>reject</disposition><dkim>fail</dkim><spf>fail</spf></policy_evaluated></row>
            <identifiers><header_from>example.com</header_from></identifiers>
            <auth_results><spf><domain>example.com</domain><scope>mfrom</scope><result>softfail</result></spf></auth_results>
          </record>
        </feedback>
        """);

    internal static readonly string DmarcV2 = TestData.Lf("""
        <?xml version="1.0" encoding="UTF-8"?>
        <feedback xmlns="urn:ietf:params:xml:ns:dmarc-2.0">
          <version>1.0</version>
          <report_metadata>
            <org_name>Example Receiver</org_name><email>dmarc@example.org</email><report_id>r-1</report_id>
            <date_range><begin>1764201600</begin><end>1764287999</end></date_range>
            <generator>Example Mail 2.0</generator>
          </report_metadata>
          <policy_published><domain>example.com</domain><p>reject</p><np>reject</np><testing>n</testing><discovery_method>treewalk</discovery_method></policy_published>
          <record>
            <row><source_ip>198.51.100.7</source_ip><count>12</count>
              <policy_evaluated><disposition>none</disposition><dkim>pass</dkim><spf>pass</spf></policy_evaluated></row>
            <identifiers><envelope_from>example.com</envelope_from><header_from>example.com</header_from></identifiers>
            <auth_results><dkim><domain>example.com</domain><selector>k2</selector><result>pass</result><human_result>good</human_result></dkim>
              <spf><domain>example.com</domain><scope>mfrom</scope><result>pass</result></spf></auth_results>
          </record>
        </feedback>
        """);

    internal static readonly string TlsRpt = TestData.Lf("""
        {
          "organization-name": "Company-X",
          "date-range": { "start-datetime": "2026-11-26T00:00:00Z", "end-datetime": "2026-11-26T23:59:59Z" },
          "contact-info": "sts-reporting@company-x.example",
          "report-id": "5065427c-23d3-47ca-b6e0-946ea0e8c4be",
          "policies": [{
            "policy": {
              "policy-type": "sts",
              "policy-string": ["version: STSv1", "mode: testing", "mx: *.mail.company-y.example", "max_age: 86400"],
              "policy-domain": "company-y.example",
              "mx-host": ["*.mail.company-y.example"]
            },
            "summary": { "total-successful-session-count": 5326, "total-failure-session-count": 303 },
            "failure-details": [{
              "result-type": "certificate-expired",
              "sending-mta-ip": "2001:db8:abcd:0012::1",
              "receiving-mx-hostname": "mx1.mail.company-y.example",
              "failed-session-count": 100
            }, {
              "result-type": "starttls-not-supported",
              "sending-mta-ip": "2001:db8:abcd:0013::1",
              "receiving-mx-hostname": "mx2.mail.company-y.example",
              "receiving-ip": "203.0.113.56",
              "failed-session-count": 200,
              "additional-information": "https://reports.company-x.example/report_info?id=5065427c-23d3#StarttlsNotSupported"
            }, {
              "result-type": "validation-failure",
              "sending-mta-ip": "198.51.100.62",
              "receiving-ip": "203.0.113.58",
              "receiving-mx-hostname": "mx-backup.mail.company-y.example",
              "failed-session-count": 3,
              "failure-reason-code": "X509_V_ERR_PROXY_PATH_LENGTH_EXCEEDED"
            }]
          }]
        }
        """);
}
