using System;
using System.IO;
using System.Linq;
using System.Threading;
using Chuvadi.Docs.Conversion;
using Chuvadi.Docs.Model;
using static Chuvadi.Docs.Conversion.ManualTests.Program;

namespace Chuvadi.Docs.Conversion.ManualTests;

/// <summary>
/// Conversion 2.5.0 (D-429 Q14): text import's paragraph and run caps. Before, 4 MB of line feeds made 4 million
/// paragraphs (a 2.6 GB peak), and one paragraph of millions of lines or tabs had no bound at all.
/// </summary>
public static class TextLimits250Tests
{
    private static DocxLimitExceededException Limit(Action a)
    {
        try { a(); }
        catch (DocxLimitExceededException ex) { return ex; }
        throw new InvalidOperationException("expected DocxLimitExceededException");
    }

    public static void Run(string outDir)
    {
        Check("Text import defaults: MaxParagraphs 1,000,000 and MaxRuns 2,000,000", () =>
        {
            var o = new TextImportOptions();
            AssertEqual<int?>(1_000_000, o.MaxParagraphs, "MaxParagraphs");
            AssertEqual<int?>(2_000_000, o.MaxRuns, "MaxRuns");
        });

        Check("MaxParagraphs: one over is refused (LimitName, limit, actual); exactly at it is accepted", () =>
        {
            var ex = Limit(() => TextConversion.Import("a\nb\nc\nd", new TextImportOptions { MaxParagraphs = 3 }));
            AssertEqual("MaxParagraphs", ex.LimitName, "name");
            AssertEqual(3d, ex.Limit, "limit");
            AssertEqual(4d, ex.Actual, "actual");
            var d = TextConversion.Import("a\nb\nc", new TextImportOptions { MaxParagraphs = 3 });
            AssertEqual(3, d.Blocks.Count, "three paragraphs");
            AssertEqual(3, TextConversion.Import("a\nb\nc\n", new TextImportOptions { MaxParagraphs = 3 }).Blocks.Count, "a final line break adds no paragraph");
        });

        Check("MaxParagraphs counts paragraphs in every mode: blank-line separated and reflow", () =>
        {
            var text = "a\nb\n\nc\n\n\nd";
            foreach (var mode in new[] { TextParagraphMode.BlankLineSeparated, TextParagraphMode.BlankLineSeparatedReflow })
            {
                AssertEqual(3, TextConversion.Import(text, new TextImportOptions { ParagraphMode = mode, MaxParagraphs = 3 }).Blocks.Count, mode + " fits");
                Limit(() => TextConversion.Import(text, new TextImportOptions { ParagraphMode = mode, MaxParagraphs = 2 }));
            }
        });

        Check("MaxRuns: text runs, tabs, line and page breaks all count; one paragraph of many lines or tabs is refused", () =>
        {
            // "a\tb" = text, tab, text: 3 runs.
            AssertEqual(1, TextConversion.Import("a\tb", new TextImportOptions { MaxRuns = 3 }).Blocks.Count, "3 runs fit");
            AssertEqual("MaxRuns", Limit(() => TextConversion.Import("a\tb\tc", new TextImportOptions { MaxRuns = 4 })).LimitName, "5 runs");
            Limit(() => TextConversion.Import(new string('\t', 100), new TextImportOptions { MaxRuns = 99 }));
            Limit(() => TextConversion.Import(string.Concat(Enumerable.Repeat("x\n", 100)), new TextImportOptions { ParagraphMode = TextParagraphMode.BlankLineSeparated, MaxRuns = 150 }));
            Limit(() => TextConversion.Import("a\fb", new TextImportOptions { MaxRuns = 2 }));
        });

        Check("A refused import leaves the target document as it was", () =>
        {
            var target = new Document();
            target.AddParagraph("existing");
            int before = target.Blocks.Count;
            Limit(() => TextConversion.Import("1\n2\n3\n4\n5", target, new TextImportOptions { MaxParagraphs = 4 }));
            AssertEqual(before, target.Blocks.Count, "nothing added");
            Limit(() => TextConversion.ImportDetailed("1\n2\n3", target, new TextImportOptions { MaxRuns = 2 }));
            AssertEqual(before, target.Blocks.Count, "nothing added (ImportDetailed)");
            TextConversion.Import("1\n2", target, new TextImportOptions { MaxParagraphs = 2 });
            AssertEqual(before + 2, target.Blocks.Count, "a fitting import still appends");
        });

        Check("null turns each cap off; a negative value is refused as an argument error", () =>
        {
            AssertEqual(5, TextConversion.Import("1\n2\n3\n4\n5", new TextImportOptions { MaxParagraphs = null, MaxRuns = null }).Blocks.Count, "no caps");
            try { TextConversion.Import("x", new TextImportOptions { MaxParagraphs = -1 }); throw new InvalidOperationException("no throw"); }
            catch (ArgumentOutOfRangeException) { }
            try { TextConversion.Import("x", new TextImportOptions { MaxRuns = -1 }); throw new InvalidOperationException("no throw"); }
            catch (ArgumentOutOfRangeException) { }
        });

        Check("Every text import entry point reports the caps as DocxLimitExceededException", () =>
        {
            var o = new TextImportOptions { MaxParagraphs = 1 };
            Limit(() => TextConversion.Import("a\nb", o));
            Limit(() => TextConversion.Import("a\nb", new Document(), o));
            Limit(() => TextConversion.ImportDetailed("a\nb", null, o));
            Limit(() => TextConversion.Import(new StringReader("a\nb"), o));
        });

        Check("Measured (D-429): 4 million line feeds are refused at the cap, quickly, instead of building 4 million paragraphs", () =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var ex = Limit(() => TextConversion.Import(new string('\n', 4_000_000)));
            AssertEqual(1_000_001d, ex.Actual, "stopped one past the cap");
            AssertTrue(sw.Elapsed.TotalSeconds < 30, "refused in " + sw.Elapsed.TotalSeconds + " s");
        });

        Check("Cancellation still works, and the output of a normal import is unchanged", () =>
        {
            var cts = new CancellationTokenSource();
            cts.Cancel();
            try { TextConversion.Import(new string('\n', 10_000), null, cts.Token); throw new InvalidOperationException("no throw"); }
            catch (OperationCanceledException) { }
            var d = TextConversion.Import("Title\n\tIndented\fNext page\n\nLast");
            var text = TextConversion.Export(d);
            AssertEqual("Title\n\tIndented\fNext page\n\nLast\n", text, "export of the import");
        });
    }
}
