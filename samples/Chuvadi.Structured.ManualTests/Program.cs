using System;
using System.IO;
using System.Linq;
using Chuvadi.Structured;
using Chuvadi.Structured.Reports;

namespace Chuvadi.Structured.ManualTests
{
    /// <summary>
    /// No arguments: the verification groups (exit code 1 if any fails). A folder: reads every .xml, .gz, .zip and .json
    /// in it as a DMARC aggregate or TLS report (as real report attachments arrive) and prints what was read.
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length == 1) return Corpus(args[0]);
            int passed = 0, failed = 0;
            foreach (var test in VerificationGroups.All())
            {
                try
                {
                    test();
                    Console.WriteLine("PASS  " + test.Method.Name);
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL  " + test.Method.Name + " -> " + ex.Message);
                    failed++;
                }
            }
            Console.WriteLine();
            Console.WriteLine("Total: " + (passed + failed) + "  Passed: " + passed + "  Failed: " + failed);
            return failed == 0 ? 0 : 1;
        }

        private static int Corpus(string folder)
        {
            if (!Directory.Exists(folder)) { Console.WriteLine("No such folder: " + folder); return 2; }
            int problems = 0;
            foreach (string path in Directory.GetFiles(folder).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(path).ToLowerInvariant();
                if (!(name.EndsWith(".xml") || name.EndsWith(".gz") || name.EndsWith(".zip") || name.EndsWith(".json"))) continue;
                Console.WriteLine();
                Console.WriteLine("=== " + Path.GetFileName(path));
                byte[] bytes = File.ReadAllBytes(path);
                bool json = name.Contains(".json");
                try
                {
                    if (json)
                    {
                        TlsReport t = MailReports.ReadTlsReport(bytes);
                        Console.WriteLine($"  TLS report from {t.OrganizationName}, {t.StartText} to {t.EndText}, id {t.ReportId}");
                        foreach (TlsReportPolicy p in t.Policies)
                        {
                            Console.WriteLine($"  - {p.PolicyType} {p.PolicyDomain}: {p.TotalSuccessfulSessionCount} ok, {p.TotalFailureSessionCount} failed");
                            foreach (TlsReportFailureDetail d in p.FailureDetails.Take(10))
                                Console.WriteLine($"      {d.ResultType} from {d.SendingMtaIp} to {d.ReceivingMxHostname} ({d.FailedSessionCount})");
                        }
                    }
                    else
                    {
                        DmarcAggregateReport d = MailReports.ReadDmarcAggregate(bytes);
                        Console.WriteLine($"  DMARC report from {d.Metadata.OrganizationName}, id {d.Metadata.ReportId}, {d.Metadata.DateRangeBegin:yyyy-MM-dd} to {d.Metadata.DateRangeEnd:yyyy-MM-dd}");
                        Console.WriteLine($"  policy for {d.PolicyPublished?.Domain}: p={d.PolicyPublished?.Policy} sp={d.PolicyPublished?.SubdomainPolicy} pct={d.PolicyPublished?.PercentageText}");
                        foreach (DmarcRecord r in d.Records.Take(30))
                            Console.WriteLine($"  - {r.SourceIp} x{r.CountText}: {r.Disposition}, dkim {r.DkimAligned}, spf {r.SpfAligned}, from {r.HeaderFrom}");
                        if (d.Records.Count > 30) Console.WriteLine($"  … {d.Records.Count - 30} more records");
                    }
                }
                catch (StructuredFormatException ex)
                {
                    problems++;
                    Console.WriteLine("  NOT READ: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
            return problems == 0 ? 0 : 1;
        }
    }
}
