using System;
using System.IO;

namespace Chuvadi.Sheets.ManualTests;

/// <summary>
/// Entry point for manual tests. Dispatches to individual test classes based on command-line
/// arguments. With no arguments, runs all tests in sequence.
///
/// Usage:
///   dotnet run                          # run all tests
///   dotnet run -- minimal               # run only MinimalXlsxTest
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        var outputDir = Path.Combine(AppContext.BaseDirectory, "output");
        Directory.CreateDirectory(outputDir);

        Console.WriteLine($"Chuvadi.Sheets manual tests");
        Console.WriteLine($"Output directory: {outputDir}");
        Console.WriteLine(new string('-', 70));
        Console.WriteLine();

        var testName = args.Length > 0 ? args[0].ToLowerInvariant() : "all";

        try
        {
            if (testName is "all" or "minimal")
                MinimalXlsxTest.Run(outputDir);

            if (testName is "all" or "styled")
                StyledXlsxTest.Run(outputDir);

            if (testName is "all" or "streaming")
                StreamingWriterTest.Run(outputDir);

            if (testName is "all" or "polish")
                FeaturesPolishTest.Run(outputDir);

            if (testName is "all" or "ergonomic")
                ErgonomicExportTest.Run(outputDir);

            if (testName is "all" or "reader")
                ReaderTest.Run(outputDir);

            if (testName is "all" or "zip")
                ZipExtensionTest.Run(outputDir);

            if (testName is "all" or "protection")
                ProtectionTest.Run(outputDir);

            if (testName is "all" or "hardening")
                HardeningTest.Run(outputDir);

            if (testName is "all" or "styleapi")
                StyleApiTest.Run(outputDir);

            if (testName is "all" or "numfmt")
                NumberFormatTest.Run(outputDir);

            if (testName is "all" or "autofit")
                AutoFitTest.Run(outputDir);

            if (testName is "all" or "readsafety")
                ReadSafetyTest.Run(outputDir);

            if (testName is "all" or "formulaprint")
                FormulaPrintTest.Run(outputDir);

            if (testName is "all" or "fidelity")
                LayoutFidelityTest.Run(outputDir);

            if (testName is "all" or "charts")
                ChartMetadataTest.Run(outputDir);

            if (testName is "all" or "layout17")
                Layout17Test.Run(outputDir);

            if (testName is "all" or "errors")
                ErrorsTest.Run(outputDir);

            if (testName is "all" or "savesafety")
                SaveSafetyTest.Run(outputDir);

            if (testName is "all" or "partrefs")
                PartReferenceTest.Run(outputDir);

            if (testName is "all" or "datatables")
                DataTablesTest.Run(outputDir);

            if (testName is "all" or "dates1900")
                Dates1900Test.Run(outputDir);

            // 2.1.0 groups (D-298, D-306, D-329).
            if (testName is "all" or "saves")
                SavesTest.Run(outputDir);
            if (testName is "all" or "headers")
                HeadersTest.Run(outputDir);
            if (testName is "all" or "streamreads")
                StreamReadsTest.Run(outputDir);
            if (testName is "all" or "widths")
                Items210Test.RunWidths(outputDir);
            if (testName is "all" or "cellref")
                Items210Test.RunCellRef(outputDir);
            if (testName is "all" or "displaytext")
                Items210Test.RunDisplayText(outputDir);
            if (testName is "all" or "limits")
                Items210Test.RunLimits(outputDir);
            if (testName is "all" or "regional")
                RegionalTest.Run(outputDir);

            // 2.2.1, the security patch (D-410).
            if (testName is "all" or "security")
                SecurityTest.Run(outputDir);

            // 2.3.0 (D-424, D-425, D-427).
            if (testName is "all" or "newlines")
                NewLineTest.Run(outputDir);
            if (testName is "all" or "fixes230")
                Fixes230Test.Run(outputDir);
            if (testName is "all" or "csv")
                CsvTest.Run(outputDir);
            if (testName is "all" or "ods")
                OdsTest.Run(outputDir);
            if (testName is "all" or "styles")
                StyleRoundTripTest.Run(outputDir);

            if (testName is "all" or "perf")
                LoadBenchmarkTest.Run(outputDir);

            Console.WriteLine();
            Console.WriteLine(new string('-', 70));
            Console.WriteLine("All tests completed successfully.");
            Console.WriteLine($"Inspect generated files in: {outputDir}");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine();
            Console.WriteLine(new string('-', 70));
            Console.WriteLine($"TEST FAILED: {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            return 1;
        }
    }
}
