using System.Linq;
using Chuvadi.Markup.Markdown;

namespace Chuvadi.Markup.Tests.Markdown
{
    /// <summary>
    /// D-609 (Audit B on r4; Auditor-2's M-02): a table body row whose cells are all empty is written as a line of pipes,
    /// which doesn't read back as a row: the table ends there, and that row and every row after it read as a paragraph.
    /// The writer reports it with its own code (TableRowsLeaveTable, ContentLoss, D-627), whose message says the rows fall
    /// out of the table, and keeps the text. This stands whatever Arun rules on the parser.
    /// </summary>
    public class WriterEmptyTableRowTests
    {
        private static MarkdownDocument Table(string md) => MarkdownParser.Parse(md, new MarkdownOptions { Tables = true });

        private static void EmptyRow(MarkdownDocument doc, int row)
        {
            var table = doc.Children.OfType<Table>().Single();
            foreach (var cell in table.Children[row].Children)
                foreach (var inline in cell.Children.ToList()) inline.Remove();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void An_all_empty_body_row_is_reported(bool align)
        {
            var doc = Table("| a | b |\n| - | - |\n| c | d |\n| e | f |\n");
            EmptyRow(doc, 1);
            var r = MarkdownWriter.WriteDetailed(doc, new MarkdownWriterOptions { AlignTableColumns = align });
            Assert.Contains(r.Warnings, w => w.Code == MarkupWarningCode.TableRowsLeaveTable);
            // the text is kept: "e" and "f" are still in the written Markdown
            Assert.Contains("e", r.Text);
            Assert.Contains("f", r.Text);
        }

        [Fact]
        public void A_row_with_no_cells_is_reported_and_a_row_of_spaces_reads_back()
        {
            var doc = Table("| a | b |\n| - | - |\n| c | d |\n| e | f |\n");
            var table = doc.Children.OfType<Table>().Single();
            foreach (var inline in table.Children[1].Children[0].Children.ToList()) inline.Remove();
            table.Children[1].Children[0].AppendChild(new TextInline("   "));
            foreach (var inline in table.Children[1].Children[1].Children.ToList()) inline.Remove();
            foreach (var cell in table.Children[2].Children.ToList()) cell.Remove();
            var r = MarkdownWriter.WriteDetailed(doc);
            // the row with no cells is reported; the row whose cell holds spaces is written with &#32; references,
            // which read back as a row, so it is not
            var w = Assert.Single(r.Warnings, x => x.Code == MarkupWarningCode.TableRowsLeaveTable);
            Assert.Equal(1, w.Count);
            var back = MarkdownParser.Parse(r.Text).Children.OfType<Table>().Single();
            Assert.Equal(2, back.Children.Count);
            Assert.Equal("   ", ((TextInline)back.Children[1].Children[0].Children.Single()).Text);
        }

        [Fact]
        public void Rows_with_content_and_an_empty_header_are_not_reported()
        {
            var doc = Table("| a | b |\n| - | - |\n| c |   |\n|   | d |\n");
            EmptyRow(doc, 0);
            var r = MarkdownWriter.WriteDetailed(doc);
            Assert.DoesNotContain(r.Warnings, w => w.Code == MarkupWarningCode.TableRowsLeaveTable);
            // and it reads back as the same table: an empty header with two body rows
            var back = Table(r.Text).Children.OfType<Table>().Single();
            Assert.Equal(3, back.Children.Count);
        }

        [Fact]
        public void The_warning_says_the_rows_fall_out_of_the_table()
        {
            var doc = Table("| a | b |\n| - | - |\n| c | d |\n| e | f |\n");
            EmptyRow(doc, 1);
            var r = MarkdownWriter.WriteDetailed(doc);
            var w = Assert.Single(r.Warnings, x => x.Code == MarkupWarningCode.TableRowsLeaveTable);
            Assert.Equal(MarkupWarningSeverity.ContentLoss, w.Severity);
            Assert.Contains("ends the table", w.Message);
            Assert.Contains("every row after it", w.Message);
            Assert.DoesNotContain(r.Warnings, x => x.Code == MarkupWarningCode.FormattingNotExpressible);
        }
    }
}
