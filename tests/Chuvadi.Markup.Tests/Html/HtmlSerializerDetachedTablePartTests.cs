using System.IO;
using System.Linq;
using System.Xml.Linq;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Html
{
    /// <summary>
    /// D-609 (Auditor-2's r3 check, O-1): a table part built with no parent is read back in body, where the parser ignores
    /// its tag, so SerializeDetailed reports it; the XML documentation says so, and how to avoid it.
    /// </summary>
    public class HtmlSerializerDetachedTablePartTests
    {
        [Theory]
        [InlineData("tr")]
        [InlineData("td")]
        [InlineData("th")]
        [InlineData("tbody")]
        [InlineData("caption")]
        [InlineData("col")]
        public void A_detached_table_part_is_reported_and_reads_back_in_its_table(string name)
        {
            var part = new HtmlElement(name);
            if (name != "col") part.AppendChild(new HtmlText("x"));
            Assert.Contains(HtmlSerializer.SerializeDetailed(part).Warnings, w => w.Code == MarkupWarningCode.ContentNotSerializable);

            // the same element in its table reads back the same
            var doc = HtmlParser.Parse("<!DOCTYPE html><table><caption>c</caption><colgroup><col></colgroup><tbody><tr><th>h</th><td>d</td></tr></tbody></table>");
            var inTable = doc.Descendants().OfType<HtmlElement>().First(e => e.LocalName == name);
            Assert.Empty(HtmlSerializer.SerializeDetailed(inTable).Warnings);
        }

        [Fact]
        public void The_documentation_says_how_to_serialize_a_table_part()
        {
            string xmlPath = Path.ChangeExtension(typeof(HtmlSerializer).Assembly.Location, ".xml");
            Assert.True(File.Exists(xmlPath), xmlPath);
            var doc = XDocument.Load(xmlPath);
            var member = doc.Descendants("member").First(m => ((string?)m.Attribute("name"))!.StartsWith("M:Chuvadi.Markup.Html.HtmlSerializer.SerializeDetailed(Chuvadi.Markup.Html.HtmlNode,Chuvadi.Markup.Html.HtmlSerializerOptions,", System.StringComparison.Ordinal));
            string text = member.Value;
            Assert.Contains("A table part built with no parent", text);
            Assert.Contains("serialize it once it is in its table", text);
        }
    }
}
