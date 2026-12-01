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

        /// <summary>Prints the three jobs to an IPP printer as raster pages and says how each was placed.</summary>
        public static string DefaultsPaper(string printerUri, bool acceptAnyCertificate)
        {
            var options = new IppClientOptions { AcceptAnyServerCertificate = acceptAnyCertificate };
            var lines = new List<string>();
            string? edge = null;
            foreach ((string name, PrintJob job) in DefaultsJobs())
            {
                using var target = new IppPrinterTarget(printerUri, options);
                PrintResult result = job.WithRasterizer(new FakeRasterizer()).WithTitle("Chuvadi.Print rc.7 " + name).PrintTo(target);
                if (result.Status != PrintJobStatus.Printed) throw new InvalidOperationException(name + ": " + result.Error);
                PrintTargetCapabilities caps = target.GetCapabilities(job.Settings);
                edge ??= caps.HardMargins.ToString();
                PageDimensions page = name.Contains("landscape", StringComparison.Ordinal)
                    ? PageDimensions.FromPaper(PaperSize.A4).Swap()
                    : PageDimensions.FromPaper(PaperSize.A4);
                PagePlacement p = PageLayout.Compute(page, job.Settings, caps);
                lines.Add(name + ": job " + target.LastJobId + ", scale " + (p.ScaleFactor * 100).ToString("0.0", CultureInfo.InvariantCulture)
                          + " %, " + (p.Rotation == PageRotation.None ? "not turned" : "turned " + p.Rotation));
            }
            return "printer hard margins " + edge + Environment.NewLine + "      " + string.Join(Environment.NewLine + "      ", lines);
        }
    }
}
