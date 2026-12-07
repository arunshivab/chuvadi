using System;
using System.Collections.Generic;
using System.Globalization;
using Chuvadi.Print.Ipp;

namespace Chuvadi.Print.ManualTests
{
    /// <summary>
    /// Checks for 1.0.0-rc.7 on a real printer (D-436, Audit B P-01 and P-02): the new defaults print an A4 page on A4 up to
    /// the printer's own edge, and turn a landscape page onto portrait paper; the old defaults, set explicitly, still give
    /// the old output. Each page is the fake document's pastel page with a black border at its edge and a red marker at its
    /// top-left corner, so the paper shows how close to the sheet edge the page was put.
    /// </summary>
    public static class Rc7Scenarios
    {
        /// <summary>The three jobs, in order: A (A4 portrait, defaults), B (A4 landscape, defaults), C (A4 portrait, old defaults).</summary>
        public static IReadOnlyList<(string Name, PrintJob Job)> DefaultsJobs()
        {
            PageDimensions a4 = PageDimensions.FromPaper(PaperSize.A4);
            return new List<(string, PrintJob)>
            {
                ("12-defaults-a4-portrait", new PrintJob(FakeDocument.Create(a4))),
                ("13-defaults-a4-landscape", new PrintJob(FakeDocument.Create(a4.Swap()))),
                ("14-old-defaults-a4-portrait", new PrintJob(FakeDocument.Create(a4)).WithMargins(Margins.Default).WithAutoRotate(false)),
            };
        }

        /// <summary>
        /// What the printer reports about its state and its margins, without printing (D-456): printer-state, its reasons and
        /// printer-is-accepting-jobs; the four media-*-margin-supported lists; media-col-default; the media-col-ready and
        /// media-col-database entries for A4; and the margins Chuvadi lays A4 out with, bordered and borderless.
        /// </summary>
        public static string PrinterReport(string printerUri, bool acceptAnyCertificate)
        {
            using var client = new IppClient(printerUri, new IppClientOptions { AcceptAnyServerCertificate = acceptAnyCertificate });
            var caps = new IppPrinterCapabilities(client.GetPrinterAttributes().Group(IppTag.PrinterAttributes)
                                                  ?? throw new IppException("The printer returned no printer attributes."));
            return Report(caps);
        }

        /// <summary>The report <see cref="PrinterReport"/> prints, from capabilities already read.</summary>
        public static string Report(IppPrinterCapabilities caps)
        {
            string Mm(IReadOnlyList<int> values)
            {
                if (values.Count == 0) return "(not reported)";
                var list = new List<string>();
                foreach (int v in values) list.Add((v / 100.0).ToString("0.##", CultureInfo.InvariantCulture));
                return string.Join(", ", list) + " mm";
            }
            var lines = new List<string>
            {
                "printer " + (caps.MakeAndModel ?? caps.PrinterName ?? "(no name)"),
                "state " + (caps.State?.ToString() ?? "(not reported)") + ", reasons " + (caps.StateReasons.Count == 0 ? "(none)" : string.Join(", ", caps.StateReasons))
                    + ", accepting jobs " + (caps.IsAcceptingJobs ? "yes" : "no") + (caps.RequiresOperator ? " (needs an operator)" : string.Empty),
                "media-left-margin-supported " + Mm(caps.MarginsLeft),
                "media-right-margin-supported " + Mm(caps.MarginsRight),
                "media-top-margin-supported " + Mm(caps.MarginsTop),
                "media-bottom-margin-supported " + Mm(caps.MarginsBottom),
                "media-col margins in a job: " + (caps.SupportsMediaColMargins ? "supported" : "not supported"),
                "media-col-default: " + (caps.MediaColDefault?.ToString() ?? "(not reported)")
            };
            PaperSize a4 = PaperSize.A4;
            void Entries(string name, IReadOnlyList<IppMediaColEntry> entries)
            {
                int shown = 0;
                foreach (IppMediaColEntry e in entries)
                {
                    bool isA4 = e.WidthMillimetres is double w && Math.Abs(w - 210) <= 1 && e.HeightMillimetres is double h && Math.Abs(h - 297) <= 1;
                    if (!isA4) continue;
                    lines.Add(name + " (A4): " + e);
                    shown++;
                }
                if (shown == 0) lines.Add(name + " (A4): " + (entries.Count == 0 ? "(not reported)" : "(no A4 entry among " + entries.Count + ")"));
            }
            Entries("media-col-ready", caps.MediaColReady);
            Entries("media-col-database", caps.MediaColDatabase);
            IppMarginChoice bordered = IppJobTicket.LayoutMargins(new PrintSettings { Paper = a4 }, caps, new IppJobOptions());
            IppMarginChoice borderless = IppJobTicket.LayoutMargins(new PrintSettings { Paper = a4 }, caps, new IppJobOptions { Borderless = true });
            lines.Add("Chuvadi lays A4 out with: " + bordered + (bordered.Note is null ? string.Empty : " - " + bordered.Note));
            lines.Add("with Borderless: " + borderless + (borderless.Note is null ? string.Empty : " - " + borderless.Note));
            lines.Add("(MinimumMargins, the smallest listed values, not used for layout: " + caps.MinimumMargins + ")");
            return string.Join(Environment.NewLine + "      ", lines);
        }

        /// <summary>
        /// Prints the printer report first (before any job), then the three jobs to an IPP printer as raster pages, one
        /// after the other: each job waits for the printer to accept it (AcceptJobsTimeout, 5 minutes) and for the
        /// printer to finish it (up to 10 minutes) before the next is sent. Says how each was placed.
        /// </summary>
        public static string DefaultsPaper(string printerUri, bool acceptAnyCertificate)
        {
            Console.WriteLine("INFO  printer report (before any job):" + Environment.NewLine + "      " + PrinterReport(printerUri, acceptAnyCertificate));
            var options = new IppClientOptions { AcceptAnyServerCertificate = acceptAnyCertificate };
            var lines = new List<string>();
            string? edge = null;
            foreach ((string name, PrintJob job) in DefaultsJobs())
            {
                using var target = new IppPrinterTarget(printerUri, options) { WaitForCompletion = TimeSpan.FromMinutes(10) };
                Console.WriteLine("INFO  sending " + name + " (waits while the printer is busy)");
                PrintResult result = job.WithRasterizer(new FakeRasterizer()).WithTitle("Chuvadi.Print rc.8 " + name).PrintTo(target);
                if (result.Status != PrintJobStatus.Printed) throw new InvalidOperationException(name + ": " + result.Error);
                PrintTargetCapabilities caps = target.GetCapabilities(job.Settings);
                edge ??= target.LastMargins + " = " + caps.HardMargins;
                PageDimensions page = name.Contains("landscape", StringComparison.Ordinal)
                    ? PageDimensions.FromPaper(PaperSize.A4).Swap()
                    : PageDimensions.FromPaper(PaperSize.A4);
                PagePlacement p = PageLayout.Compute(page, job.Settings, caps);
                lines.Add(name + ": job " + target.LastJobId + ", scale " + (p.ScaleFactor * 100).ToString("0.0", CultureInfo.InvariantCulture)
                          + " %, " + (p.Rotation == PageRotation.None ? "not turned" : "turned " + p.Rotation)
                          + (target.LastApproximations.Count == 0 ? string.Empty : ", notes: " + string.Join("; ", target.LastApproximations)));
            }
            return "printer hard margins " + edge + Environment.NewLine + "      " + string.Join(Environment.NewLine + "      ", lines);
        }
    }
}
