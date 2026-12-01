using System;
using System.IO;
using System.Linq;
using Chuvadi.Docs.Conversion;
using Chuvadi.Docs.Model;
using Chuvadi.Markup;
using static Chuvadi.Docs.Conversion.ManualTests.Program;

namespace Chuvadi.Docs.Conversion.ManualTests;

/// <summary>
/// Q-M1 (Conversion 2.5.0 on Chuvadi.Markup 2.0.0): Markdown is parsed and written under Markup's Strict limits, its
/// new default. Where the parser keeps going at a limit instead of throwing, the import says so in its warnings, so
/// nothing changes silently; a limit that throws is a DocxLimitExceededException, on export too.
/// </summary>
public static class MarkupStrictTests
{
    private static string Table(int cols, int rows)
        => "|" + string.Concat(Enumerable.Repeat(" h |", cols)) + "\n|" + string.Concat(Enumerable.Repeat("---|", cols)) + "\n"
           + string.Concat(Enumerable.Repeat("|" + string.Concat(Enumerable.Repeat(" x |", cols)) + "\n", rows));

    private static ConversionResult Both(string md, MarkdownImportOptions? o = null)
    {
        var a = MarkdownConversion.ImportDetailed(md, null, o);
        var b = MarkdownConversion.ImportDetailed(new StringReader(md), null, o);
        AssertTrue(a.Warnings.SequenceEqual(b.Warnings), "the reader overload gives the same warnings");
        AssertEqual(a.Document.GetText(), b.Document.GetText(), "the reader overload gives the same text");
        return a;
    }

    public static void Run(string outDir)
    {
        Check("Q-M1: Markdown import and export use Markup's Strict limits by default", () =>
        {
            var s = MarkupLimits.Strict();
            var i = new MarkdownImportOptions().Parser.Limits;
            AssertTrue(i.MaxTableColumns == s.MaxTableColumns && i.MaxTableCells == s.MaxTableCells && i.MaxNestingDepth == s.MaxNestingDepth
                && i.MaxLinkReferenceDefinitions == s.MaxLinkReferenceDefinitions && i.MaxInputChars == s.MaxInputChars, "import: Strict");
            AssertTrue(new MarkdownExportOptions().Writer.Limits.MaxOutputChars == s.MaxOutputChars, "export: Strict");
        });

        Check("Q-M1: a table wider than MaxTableColumns is read as text with a warning; at the limit it is a table, with no such warning", () =>
        {
            var at = Both(Table(256, 1));
            AssertTrue(at.Document.Blocks.OfType<DocTable>().Count() == 1 && !at.Warnings.Any(w => w.Contains("MaxTableColumns", StringComparison.Ordinal)), "256 columns: a table");
            var over = Both(Table(257, 1));
            AssertTrue(!over.Document.Blocks.OfType<DocTable>().Any(), "257 columns: text");
            AssertTrue(over.Warnings.Any(w => w.Contains("257 columns", StringComparison.Ordinal) && w.Contains("MaxTableColumns (256)", StringComparison.Ordinal)), string.Join(" | ", over.Warnings));
            var quoted = Both("> " + Table(300, 1).TrimEnd('\n').Replace("\n", "\n> "));
            AssertTrue(quoted.Warnings.Any(w => w.Contains("300 columns", StringComparison.Ordinal)), "inside a block quote too");
            var raised = new MarkdownImportOptions();
            raised.Parser.Limits.MaxTableColumns = 300;
            AssertTrue(Both(Table(257, 1), raised).Document.Blocks.OfType<DocTable>().Count() == 1, "raising the limit makes it a table");
        });

        Check("Q-M1: rows past MaxTableCells are read as text with a warning (besides Conversion's own MaxTableCells budget)", () =>
        {
            var r = Both(Table(5, 50_000));
            AssertTrue(r.Warnings.Any(w => w.Contains("MaxTableCells (200000)", StringComparison.Ordinal) && w.Contains("read as text", StringComparison.Ordinal)), string.Join(" | ", r.Warnings));
            AssertTrue(r.Warnings.Any(w => w.Contains("More than 100000 table cells", StringComparison.Ordinal)), "Conversion's own budget still warns");
            var under = Both(Table(5, 1000));
            AssertTrue(under.Warnings.Count == 0, "a table under both limits: no warning");
        });

        Check("Q-M1: link definitions at MaxLinkReferenceDefinitions and nesting at MaxNestingDepth warn; under them, nothing", () =>
        {
            var defs = Both(string.Concat(Enumerable.Range(0, 10_001).Select(i => $"[l{i}]: http://x/{i}\n")) + "\n[l10000]");
            AssertTrue(defs.Warnings.Any(w => w.Contains("MaxLinkReferenceDefinitions", StringComparison.Ordinal)), string.Join(" | ", defs.Warnings));
            AssertTrue(Both(string.Concat(Enumerable.Range(0, 100).Select(i => $"[l{i}]: http://x/{i}\n")) + "\n[l1]").Warnings.Count == 0, "100 definitions: none");
            var deep = Both(new string('>', 300) + " deep");
            AssertTrue(deep.Warnings.Any(w => w.Contains("MaxNestingDepth (256)", StringComparison.Ordinal)), string.Join(" | ", deep.Warnings));
            AssertTrue(deep.Document.GetText().Contains("deep", StringComparison.Ordinal), "the text is kept");
            var em = Both(string.Concat(Enumerable.Repeat("*a ", 300)) + "x" + string.Concat(Enumerable.Repeat(" a*", 300)));
            AssertTrue(em.Warnings.Any(w => w.Contains("MaxNestingDepth", StringComparison.Ordinal)), "emphasis too");
            AssertTrue(Both(new string('>', 100) + " ok").Warnings.Count == 0, "100 levels: none");
        });

        Check("Q-M1: ordinary Markdown gives no limit warnings (tables, pipes in text, setext headings, quotes, lists)", () =>
        {
            var r = Both("# T\n\n| a | b |\n|---|:-:|\n| 1 | 2 |\n\nText with a | pipe.\n\nTitle\n---\n\n> quote\n> - item\n\n- a\n  - b\n\n[x]: http://e.com\n\n[x]\n");
            AssertTrue(r.Warnings.Count == 0, string.Join(" | ", r.Warnings));
            AssertTrue(r.Document.Blocks.OfType<DocTable>().Count() == 1, "the table");
        });

        Check("Q-M1: the reader overload refuses input past MaxInputChars like the string overload", () =>
        {
            var o = new MarkdownImportOptions();
            o.Parser.Limits.MaxInputChars = 100;
            var md = new string('a', 101);
            DocxLimitExceededException? a = null, b = null;
            try { MarkdownConversion.Import(md, o); } catch (DocxLimitExceededException e) { a = e; }
            try { MarkdownConversion.Import(new StringReader(md + new string('b', 100_000)), o); } catch (DocxLimitExceededException e) { b = e; }
            AssertTrue(a is not null && b is not null && a.LimitName == "MaxInputChars" && b.LimitName == "MaxInputChars", "both refused");
            AssertEqual(100.0, b!.Limit, "limit");
            AssertTrue(MarkdownConversion.Import(new StringReader(new string('a', 100)), o).GetText().TrimEnd() == new string('a', 100), "exactly at the limit: read");
        });

        Check("Q-M1: Markdown export past the writer's MaxOutputChars is a DocxLimitExceededException; the larger limits write it", () =>
        {
            var d = new Document();
            var s = new string('y', 1_000_000);
            for (int i = 0; i < 40; i++) d.AddParagraph(s);
            DocxLimitExceededException? ex = null;
            try { MarkdownConversion.Export(d); } catch (DocxLimitExceededException e) { ex = e; }
            AssertTrue(ex is { LimitName: "MaxOutputChars" } && ex.InnerException is MarkupLimitExceededException, "the Conversion limit type, with Markup's inside");
            AssertTrue(ex!.Message.Contains("MarkdownExportOptions.Writer.Limits", StringComparison.Ordinal), "says what to raise");
            var o = new MarkdownExportOptions();
            o.Writer.Limits = new MarkupLimits();
            AssertTrue(MarkdownConversion.Export(d, o).Length > 40_000_000, "written with the larger limits");
        });
    }
}
