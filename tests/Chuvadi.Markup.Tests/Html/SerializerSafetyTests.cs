using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Html
{
    /// <summary>
    /// D-509 and D-513 (G4, G19): the DOCTYPE keeps its identifiers; content a built tree holds that HTML can't carry as it
    /// is (comment data that ends the comment, raw text that ends its element, children of a void element) is written so
    /// that nothing becomes markup, and SerializeDetailed reports it.
    /// </summary>
    public class SerializerSafetyTests
    {
        private static HtmlDocument DocWithDoctype(string name, string publicId, string systemId)
        {
            var d = HtmlParser.Parse("<p>x");
            // D-555: "<p>x" has no DOCTYPE, so there is nothing to replace; the html element stays (removing it left a tree
            // that reads back with a new html element, which SerializeDetailed now reports)
            if (d.FirstChild is HtmlDocumentType) d.RemoveChild(d.FirstChild);
            d.InsertBefore(new HtmlDocumentType(name, publicId, systemId), d.FirstChild);
            return d;
        }

        // The html5lib serializer suite's DOCTYPE expectations (Conformance/html5lib/serializer/core.test). The rest of that
        // suite tests options this WHATWG serializer doesn't have (optional tags, quote styles), so only these are run.
        [Theory]
        [InlineData("foo", "", "", "<!DOCTYPE foo>")]
        [InlineData("HTML", "", "", "<!DOCTYPE HTML>")]
        [InlineData("HTML", "-//W3C//DTD HTML 4.01//EN", "http://www.w3.org/TR/html4/strict.dtd", "<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01//EN\" \"http://www.w3.org/TR/html4/strict.dtd\">")]
        [InlineData("HTML", "-//W3C//DTD HTML 4.01//EN", "", "<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01//EN\">")]
        [InlineData("html", "", "http://www.ibm.com/data/dtd/v11/ibmxhtml1-transitional.dtd", "<!DOCTYPE html SYSTEM \"http://www.ibm.com/data/dtd/v11/ibmxhtml1-transitional.dtd\">")]
        public void Doctype_is_written_as_html5lib_expects(string name, string publicId, string systemId, string expected)
        {
            string html = HtmlSerializer.Serialize(DocWithDoctype(name, publicId, systemId));
            Assert.StartsWith(expected, html);
        }

        [Theory]
        [InlineData("<!DOCTYPE html PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\"><p>x")]
        [InlineData("<!DOCTYPE html PUBLIC \"-//W3C//DTD HTML 4.01 Transitional//EN\" \"http://www.w3.org/TR/html4/loose.dtd\"><p>x")]
        [InlineData("<!DOCTYPE html SYSTEM \"about:legacy-compat\"><p>x")]
        [InlineData("<!DOCTYPE html><p>x")]
        public void Quirks_mode_survives_a_round_trip(string input)
        {
            var d = HtmlParser.Parse(input);
            var again = HtmlParser.Parse(HtmlSerializer.Serialize(d));
            Assert.Equal(d.QuirksMode, again.QuirksMode);
            var dt = (HtmlDocumentType)again.FirstChild!;
            var orig = (HtmlDocumentType)d.FirstChild!;
            Assert.Equal(orig.PublicId, dt.PublicId);
            Assert.Equal(orig.SystemId, dt.SystemId);
        }

        [Fact]
        public void A_doctype_identifier_in_single_quotes_when_it_holds_a_double_quote()
        {
            var r = HtmlSerializer.SerializeDetailed(DocWithDoctype("html", "a\"b", ""));
            Assert.StartsWith("<!DOCTYPE html PUBLIC 'a\"b'>", r.Text);
            Assert.Empty(r.Warnings);
        }

        [Theory]
        [InlineData("x-->y<b>bold</b>")]
        [InlineData("x--!>y<b>bold</b>")]
        [InlineData(">y<b>bold</b>")]
        [InlineData("->y<b>bold</b>")]
        public void Comment_data_cannot_end_the_comment_early(string data)
        {
            var frag = HtmlParser.ParseFragment("<p>a</p>");
            frag.AppendChild(new HtmlComment(data));
            var r = HtmlSerializer.SerializeDetailed(frag);
            Assert.Equal(HtmlSerializer.Serialize(frag), r.Text);
            var again = HtmlParser.ParseFragment(r.Text);
            Assert.DoesNotContain(again.Descendants(), n => n is HtmlElement { LocalName: "b" });
            var c = Assert.Single(again.Descendants().OfType<HtmlComment>());
            Assert.Equal(data.Replace("<b>bold</b>", "<b>bold</b>"), c.Data.Replace(" >", ">")); // one space inserted, nothing else changed
            Assert.Equal(MarkupWarningCode.ContentNotSerializable, Assert.Single(r.Warnings).Code);
        }

        [Fact]
        public void Ordinary_comment_data_is_written_exactly_and_not_reported()
        {
            var frag = HtmlParser.ParseFragment("<!-- a > b -- c -->");
            var r = HtmlSerializer.SerializeDetailed(frag);
            Assert.Equal("<!-- a > b -- c -->", r.Text);
            Assert.Empty(r.Warnings);
        }

        [Theory]
        [InlineData("script", "a</script><b>x</b>")]
        [InlineData("script", "a</SCRIPT ><b>x</b>")]
        [InlineData("style", "a</style/><b>x</b>")]
        [InlineData("xmp", "a</xmp><b>x</b>")]
        public void Raw_text_cannot_end_its_element_early(string element, string text)
        {
            var frag = HtmlParser.ParseFragment("<" + element + "></" + element + ">");
            ((HtmlElement)frag.FirstChild!).AppendChild(new HtmlText(text));
            var r = HtmlSerializer.SerializeDetailed(frag);
            var again = HtmlParser.ParseFragment(r.Text);
            Assert.DoesNotContain(again.Descendants(), n => n is HtmlElement { LocalName: "b" });
            Assert.Contains("<\\/", r.Text);
            Assert.Equal(MarkupWarningCode.ContentNotSerializable, Assert.Single(r.Warnings).Code);
        }

        [Fact]
        public void Raw_text_with_other_end_tags_is_written_exactly()
        {
            var frag = HtmlParser.ParseFragment("<script>if (a</b) x = '</div>';</script>");
            var r = HtmlSerializer.SerializeDetailed(frag);
            Assert.Equal("<script>if (a</b) x = '</div>';</script>", r.Text);
            Assert.Empty(r.Warnings);
        }

        [Fact]
        public void Children_of_a_void_element_are_reported()
        {
            var frag = HtmlParser.ParseFragment("<br>");
            ((HtmlElement)frag.FirstChild!).AppendChild(new HtmlText("lost"));
            var r = HtmlSerializer.SerializeDetailed(frag);
            Assert.Equal("<br>", r.Text);
            Assert.Equal(MarkupWarningCode.ContentNotSerializable, Assert.Single(r.Warnings).Code);
        }
    }
}
