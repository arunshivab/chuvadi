using Chuvadi.Markup.Html;
using Chuvadi.Markup.Markdown;
using Chuvadi.Markup.Sanitization;

namespace Chuvadi.Markup.Tests
{
    /// <summary>D-431: Audit B M-02 (no unverified output), M-03 (RewroteAttribute), and Q-A6 (Strict output limits).</summary>
    public class SanitizationD431Tests
    {
        [Fact]
        public void UnstableOutputHandling_HasOnlyPlainText()
        {
            Assert.Equal(new[] { "PlainText" }, Enum.GetNames<UnstableOutputHandling>());
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public void MaxStabilityPasses_BelowOne_Throws(int passes)
        {
            var p = new SanitizerPolicy { MaxStabilityPasses = passes };
            Assert.Throws<ArgumentOutOfRangeException>(() => HtmlSanitizer.Sanitize("<p>x</p>", p));
            Assert.Throws<ArgumentOutOfRangeException>(() => HtmlSanitizer.Sanitize(new byte[] { 0x78 }, p));
            Assert.Throws<ArgumentOutOfRangeException>(() => HtmlSanitizer.Sanitize(HtmlParser.Parse("x"), p));
        }

        [Fact]
        public void MaxStabilityPasses_One_IsVerified()
        {
            var r = HtmlSanitizer.Sanitize("<p>x</p>", new SanitizerPolicy { MaxStabilityPasses = 1 });
            Assert.True(r.IsStable);
        }

        [Fact]
        public void PrefixedIds_AreReported()
        {
            var r = HtmlSanitizer.Sanitize("<p id=a>x</p><a href=\"#a\">j</a><map name=m></map><img usemap=\"#m\" src=\"data:image/png;base64,AA==\"><span aria-describedby=\"a b\">l</span>");
            var rewrote = r.Actions.Where(a => a.Kind == SanitizerActionKind.RewroteAttribute).ToList();
            Assert.Contains(rewrote, a => a.Element == "p" && a.Attribute == "id" && a.Detail == "a");
            Assert.Contains(rewrote, a => a.Element == "a" && a.Attribute == "href" && a.Detail == "a");
            Assert.Contains(rewrote, a => a.Element == "map" && a.Attribute == "name" && a.Detail == "m");
            Assert.Contains(rewrote, a => a.Element == "img" && a.Attribute == "usemap");
            Assert.Contains(rewrote, a => a.Attribute == "aria-describedby" && a.Detail == "a b");
            Assert.Contains("user-content-a", r.Html);
        }

        [Fact]
        public void AlreadyPrefixed_IsNotReported()
        {
            var r = HtmlSanitizer.Sanitize("<p id=\"user-content-a\">x</p>");
            Assert.DoesNotContain(r.Actions, a => a.Kind == SanitizerActionKind.RewroteAttribute);
        }

        [Fact]
        public void NoPrefix_NothingReported()
        {
            var r = HtmlSanitizer.Sanitize("<p id=a>x</p>", new SanitizerPolicy { IdPrefix = null });
            Assert.DoesNotContain(r.Actions, a => a.Kind == SanitizerActionKind.RewroteAttribute);
        }

        [Fact]
        public void ForcedLinkTargetAndRel_AreReported()
        {
            var p = new SanitizerPolicy { Links = LinkHandling.Active, LinksOpenInNewWindow = true };
            var r = HtmlSanitizer.Sanitize("<a href=\"https://x.example\" target=_self rel=nofollow>x</a>", p);
            Assert.Contains("target=\"_blank\"", r.Html);
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RewroteAttribute && a.Attribute == "target" && a.Detail == "_self");
            Assert.Contains(r.Actions, a => a.Kind == SanitizerActionKind.RewroteAttribute && a.Attribute == "rel" && a.Detail == "nofollow");
        }

        [Fact]
        public void VerificationPasses_DoNotDuplicateReports()
        {
            var r = HtmlSanitizer.Sanitize("<p id=a>x</p>");
            Assert.Single(r.Actions, a => a.Kind == SanitizerActionKind.RewroteAttribute);
        }

        [Fact]
        public void OutputOptions_DefaultToStrict()
        {
            Assert.Equal(MarkupLimits.Strict().MaxOutputChars, new HtmlSerializerOptions().Limits.MaxOutputChars);
            Assert.Equal(MarkupLimits.Strict().MaxOutputChars, new MarkdownWriterOptions().Limits.MaxOutputChars);
        }

        [Fact]
        public void RemovedMembers_AreNotPublic()
        {
            Assert.Null(typeof(HtmlSerializer).GetMethod("IsVoidElement", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static));
            Assert.Null(typeof(MarkdownDocument).GetMethod("SetLinkDefinition", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance));
        }
    }
}
