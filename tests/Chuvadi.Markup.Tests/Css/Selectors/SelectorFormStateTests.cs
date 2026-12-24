using System.Linq;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;

namespace Chuvadi.Markup.Tests.Css.Selectors
{
    /// <summary>
    /// G-CSS (Markup 2.2.0, D-580: Arun chose full static form validation). Rows written from HTML §4.10 (value
    /// sanitization, constraint validation, selectedness, radio groups, the default button) and §4.16.3, for a page as it
    /// first loads: the ids in each row are the elements, among those with an id, the selector must match.
    /// </summary>
    public class SelectorFormStateTests
    {
        private static string Match(string body, string selector)
        {
            var doc = HtmlParser.Parse("<!DOCTYPE html><body>" + body);
            var list = CssSelectorList.Parse(selector)!;
            return string.Join(" ", SelectorMatchTests.WithIds(doc).Where(e => list.Matches(e)).Select(e => e.Id));
        }

        [Theory]
        // valueMissing
        [InlineData("<input id=a required><input id=b required value=x><input id=c>", ":invalid", "a")]
        [InlineData("<input id=a required><input id=b required value=x><input id=c>", ":valid", "b c")]
        [InlineData("<textarea id=a required></textarea><textarea id=b required>x</textarea>", ":invalid", "a")]
        [InlineData("<input id=a type=checkbox required><input id=b type=checkbox required checked>", ":invalid", "a")]
        [InlineData("<input id=a type=file required><input id=b type=file>", ":invalid", "a")]
        // radio groups: a required radio is missing only when no radio in its group is checked
        [InlineData("<form><input id=a type=radio name=g required><input id=b type=radio name=g checked></form>", ":invalid", "")]
        [InlineData("<form><input id=a type=radio name=g required><input id=b type=radio name=g></form>", ":invalid", "a b")]
        // barred from constraint validation: disabled, readonly, hidden, reset/button, inside datalist
        [InlineData("<input id=a required disabled><input id=b required readonly><input id=c type=hidden required><datalist><input id=d required></datalist>", ":invalid", "")]
        [InlineData("<input id=a required disabled><input id=b required readonly>", ":valid", "")]
        [InlineData("<button id=a>x</button><button id=b type=reset>x</button><input id=c type=reset>", ":valid", "a")]
        // type mismatch: email and url keep what was typed; other types sanitize a bad value to empty
        [InlineData("<input id=a type=email value=x@y.z><input id=b type=email value=nope><input id=c type=email value=' x@y.z '>", ":invalid", "b")]
        [InlineData("<input id=a type=email multiple value='x@y.z, w@v.u'><input id=b type=email multiple value='x@y.z,bad'>", ":invalid", "b")]
        [InlineData("<input id=a type=url value=https://e.org/><input id=b type=url value=e.org>", ":invalid", "b")]
        [InlineData("<input id=a type=number value=abc required><input id=b type=number value=abc>", ":invalid", "a")]
        [InlineData("<input id=a type=date value=2026-02-30 required><input id=b type=date value=2024-02-29 required>", ":invalid", "a")]
        // pattern: anchored to the whole value; an empty value doesn't suffer; a pattern that doesn't compile is ignored
        [InlineData("<input id=a pattern='[0-9]{3}' value=123><input id=b pattern='[0-9]{3}' value=1234><input id=c pattern='[0-9]{3}'><input id=d pattern='(' value=x>", ":invalid", "b")]
        // range and step
        [InlineData("<input id=a type=number min=1 max=5 value=3><input id=b type=number min=1 max=5 value=0><input id=c type=number min=1 max=5 value=9><input id=d type=number min=0 step=2 value=3><input id=e type=number step=any value=3.3><input id=f type=number step=2 value=3>", ":invalid", "b c d")]
        // with no min, the step base is the value attribute itself (HTML §4.10.5.4), so f is on a step
        [InlineData("<input id=a type=number min=1 max=5 value=3><input id=b type=number min=1 max=5 value=0><input id=c type=number value=9><input id=d type=number min=1 max=5>", ":in-range", "a d")]
        [InlineData("<input id=a type=number min=1 max=5 value=3><input id=b type=number min=1 max=5 value=0><input id=c type=number value=9>", ":out-of-range", "b")]
        [InlineData("<input id=a type=date min=2026-01-01 value=2025-12-31><input id=b type=date min=2026-01-01 value=2026-06-01>", ":out-of-range", "a")]
        [InlineData("<input id=a type=time min=22:00 max=02:00 value=23:30><input id=b type=time min=22:00 max=02:00 value=12:00>", ":out-of-range", "b")]
        [InlineData("<input id=a type=month min=2026-03 value=2026-01><input id=b type=week min=2026-W10 value=2026-W11>", ":out-of-range", "a")]
        [InlineData("<input id=a type=range min=0 max=10 value=50><input id=b type=range>", ":in-range", "a b")]
        [InlineData("<input id=a type=time value=10:30 step=3600 min=10:00><input id=b type=time value=11:00 step=3600 min=10:00>", ":invalid", "a")]
        // select: required with only the placeholder label option selected
        [InlineData("<select id=a required><option value=''>Pick</option><option>x</option></select><select id=b required><option value=''>Pick</option><option selected>x</option></select>", ":invalid", "a")]
        // form and fieldset carry their controls' validity
        [InlineData("<form id=f><fieldset id=s><input required></fieldset></form><form id=g><input></form>", ":invalid", "f s")]
        [InlineData("<form id=f><fieldset id=s><input required></fieldset></form><form id=g><input></form>", ":valid", "g")]
        [InlineData("<form id=f></form><input form=f required id=x>", ":invalid", "f x")]
        // never: the user hasn't touched anything
        [InlineData("<input id=a required>", ":user-invalid", "")]
        [InlineData("<input id=a value=x>", ":user-valid", "")]
        public void Validity_follows_html_constraint_validation(string body, string selector, string ids)
            => Assert.Equal(ids, Match(body, selector));

        [Theory]
        // radio: of the checked radios in a group, the last in tree order is checked
        [InlineData("<input id=a type=radio name=g checked><input id=b type=radio name=g checked><input id=c type=radio name=h checked>", ":checked", "b c")]
        [InlineData("<form><input id=a type=radio name=g checked></form><form><input id=b type=radio name=g checked></form>", ":checked", "a b")]
        [InlineData("<input id=a type=radio name=g><input id=b type=radio name=g><input id=c type=radio name=h checked><input id=d type=radio>", ":indeterminate", "a b d")]
        // option selectedness: the last selected option wins in a single select; with none, the first enabled option
        [InlineData("<select><option id=a selected>1</option><option id=b selected>2</option></select>", ":checked", "b")]
        [InlineData("<select><option id=a disabled>1</option><option id=b>2</option></select>", ":checked", "b")]
        [InlineData("<select size=3><option id=a>1</option><option id=b>2</option></select>", ":checked", "")]
        [InlineData("<select multiple><option id=a selected>1</option><option id=b selected>2</option></select>", ":checked", "a b")]
        [InlineData("<select><optgroup disabled><option id=a>1</option></optgroup><option id=b>2</option></select>", ":checked", "b")]
        [InlineData("<select><optgroup disabled><option id=a>1</option></optgroup><option id=b>2</option></select>", ":disabled", "a")]
        // the default button: the first submit button of its form
        [InlineData("<form><button id=a type=button>x</button><button id=b>x</button><input id=c type=submit></form>", ":default", "b")]
        [InlineData("<button id=a>outside any form</button><form><input id=b type=image></form>", ":default", "b")]
        // progress without a value is indeterminate
        [InlineData("<progress id=a></progress><progress id=b value=1></progress>", ":indeterminate", "a")]
        // read-write: textarea and contenteditable; readonly doesn't apply to a checkbox
        [InlineData("<textarea id=a></textarea><textarea id=b readonly></textarea><div id=c contenteditable><p id=d>x</p><span id=e contenteditable=false>y</span></div>", ":read-write", "a c d")]
        [InlineData("<input id=a type=checkbox><input id=b type=number><input id=c type=range>", ":read-write", "b")]
        // placeholder-shown applies to text-like inputs and textarea
        [InlineData("<input id=a placeholder=p type=number><input id=b placeholder=p type=date><textarea id=c placeholder=p></textarea><textarea id=d placeholder=p>x</textarea>", ":placeholder-shown", "a c")]
        // required: not for hidden, range, color or buttons
        [InlineData("<input id=a required type=range><input id=b required type=color><input id=c required type=hidden><select id=d required></select>", ":required", "d")]
        // element state
        [InlineData("<details id=a open></details><details id=b></details><dialog id=c open></dialog>", ":open", "a c")]
        [InlineData("<video id=a></video><audio id=b muted></audio><div id=c></div>", ":paused", "a b")]
        [InlineData("<video id=a></video><audio id=b muted></audio>", ":muted", "b")]
        [InlineData("<my-widget id=a></my-widget><div id=b></div>", ":defined", "b")]
        [InlineData("<video id=a></video>", ":playing", "")]
        public void Form_and_element_states_follow_html(string body, string selector, string ids)
            => Assert.Equal(ids, Match(body, selector));

        [Theory]
        // dir=auto takes the first strong character, skipping elements that set their own direction
        [InlineData("<div id=a dir=auto>123 \u0645\u0631\u062D\u0628\u0627</div><div id=b dir=auto><span dir=rtl>\u05E9</span>abc</div><bdi id=c>\u05E9</bdi>", ":dir(rtl)", "a c")]
        [InlineData("<div id=a dir=auto>   </div><input id=b dir=auto value='\u05E9'><input id=c type=tel><textarea id=d dir=auto>\u05E9</textarea>", ":dir(rtl)", "b d")]
        [InlineData("<div dir=rtl><p id=a dir=foo>x</p><p id=b>y</p></div>", ":dir(rtl)", "a b")]
        public void Directionality_follows_html(string body, string selector, string ids)
            => Assert.Equal(ids, Match(body, selector));

        [Fact]
        public void A_webkit_pseudo_element_never_matches()
        {
            var doc = HtmlParser.Parse("<!DOCTYPE html><div id=a></div>");
            var div = SelectorMatchTests.WithIds(doc).Single();
            Assert.False(CssSelectorList.Parse("div::-webkit-scrollbar")!.Matches(div));
            Assert.True(CssSelectorList.Parse("div::before")!.Matches(div));
        }

        [Fact]
        public void Matching_can_be_cancelled()
        {
            var sb = new System.Text.StringBuilder("<!DOCTYPE html><div id=top>");
            for (int i = 0; i < 50000; i++) sb.Append("<p>x</p>");
            var doc = HtmlParser.Parse(sb.ToString(), new HtmlParserOptions { Limits = new MarkupLimits() });
            var top = SelectorMatchTests.WithIds(doc).Single();
            using var cts = new System.Threading.CancellationTokenSource();
            cts.Cancel();
            Assert.Throws<System.OperationCanceledException>(() =>
                CssSelectorList.Parse("div:has(b)")!.Matches(top, new CssMatchOptions { CancellationToken = cts.Token }));
        }
    }
}
