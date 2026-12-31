using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Chuvadi.Markup.Css;
using Chuvadi.Markup.Html;
using Chuvadi.Markup.Internal;

namespace Chuvadi.Markup.Sanitization
{
    /// <summary>One sanitize pass over a DOM.</summary>
    internal sealed class SanitizerEngine
    {
        private readonly SanitizerPolicy _p;
        private readonly bool _verification;
        private readonly HashSet<string> _trustedUrls;
        private CancellationPoll _poll;
        private readonly CssSanitizer _css;
        private readonly List<SanitizerAction> _actions;
        private readonly List<BlockedResource> _blocked;
        private readonly HashSet<(string, ResourceKind)> _blockedSeen = new HashSet<(string, ResourceKind)>();
        private int _actionCount;
        private readonly CancellationToken _ct;

        public SanitizerEngine(SanitizerPolicy policy, bool verification, HashSet<string> trustedUrls, CancellationToken ct,
            List<SanitizerAction> actions, List<BlockedResource> blocked)
        {
            _p = policy;
            _verification = verification;
            _trustedUrls = trustedUrls;
            _ct = ct;
            _poll = new CancellationPoll(ct);
            _css = new CssSanitizer(this, policy);
            _actions = actions;
            _blocked = blocked;

            // the switches widen the policy's own sets for this run (the policy object is never modified)
            _allowed = new HashSet<string>(policy.AllowedElements, StringComparer.Ordinal);
            _dropped = new HashSet<string>(policy.DroppedElements, StringComparer.Ordinal);
            _elementAttributes = policy.ElementAttributes;
            if (policy.AllowFormControls || policy.AllowMedia)
            {
                _elementAttributes = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                foreach (var kv in policy.ElementAttributes) _elementAttributes[kv.Key] = new HashSet<string>(kv.Value, StringComparer.Ordinal);
                if (policy.AllowFormControls) Enable(SanitizerPolicy.FormControlElements, SanitizerPolicy.FormControlAttributes);
                if (policy.AllowMedia) Enable(SanitizerPolicy.MediaElements, SanitizerPolicy.MediaAttributes);
            }
            _imageTypes = policy.AllowedDataImageTypes;
            if (policy.AllowSvgDataImages && !_imageTypes.Contains("image/svg+xml"))
                _imageTypes = new HashSet<string>(_imageTypes, StringComparer.Ordinal) { "image/svg+xml" };
            _mediaTypes = policy.AllowMedia ? policy.AllowedDataMediaTypes : s_none;
        }

        private static readonly HashSet<string> s_none = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _allowed;
        private readonly HashSet<string> _dropped;
        private readonly Dictionary<string, HashSet<string>> _elementAttributes;
        private readonly HashSet<string> _imageTypes;
        private readonly HashSet<string> _mediaTypes;

        private void Enable(string[] elements, (string Element, string[] Attributes)[] attributes)
        {
            foreach (var e in elements)
            {
                _allowed.Add(e);
                _dropped.Remove(e);
            }
            foreach (var (e, attrs) in attributes)
            {
                if (!_elementAttributes.TryGetValue(e, out var set))
                    _elementAttributes[e] = set = new HashSet<string>(StringComparer.Ordinal);
                set.UnionWith(attrs);
            }
        }

        public int ActionCount => _actionCount;

        /// <summary>
        /// D-509 (G15): what the CSS reader dropped before the sanitizer saw it is recorded like the sanitizer's own removals
        /// (invalid declarations and rules, bad url() values, blocks past the nesting limit). Warnings about kept text
        /// (an escape kept as written, a NUL read as U+FFFD) remove nothing and are not actions.
        /// </summary>
        private void RecordCssWarnings(IReadOnlyList<MarkupWarning> warnings, string element = "style")
        {
            foreach (var w in warnings)
            {
                var kind = w.Code switch
                {
                    MarkupWarningCode.InvalidCssDeclaration or MarkupWarningCode.CssBadUrl => SanitizerActionKind.RemovedCssDeclaration,
                    MarkupWarningCode.CssNestingLimitReached => SanitizerActionKind.RemovedCssRule,
                    _ => (SanitizerActionKind?)null,
                };
                if (kind is SanitizerActionKind k) Record(k, element, null, "unreadable CSS: " + w.Message);
            }
        }

        public void Record(SanitizerActionKind kind, string element, string? attribute, string? detail)
        {
            if (_verification) return;
            _actionCount++;
            if (_actions.Count < _p.Limits.MaxRecordedErrors) _actions.Add(new SanitizerAction(kind, element, attribute, detail));
        }

        private string? ScopeClass => _p.StyleSheets == StyleSheetHandling.SanitizeScoped && IsValidClass(_p.ScopeClass) ? _p.ScopeClass : null;

        internal static bool IsValidClass(string? c)
        {
            if (string.IsNullOrEmpty(c) || char.IsAsciiDigit(c[0])) return false;
            foreach (char ch in c)
                if (!(char.IsAsciiLetterOrDigit(ch) || ch == '-' || ch == '_')) return false;
            return true;
        }

        // ---------------- entry ----------------

        /// <summary>Sanitizes a parsed document into a fragment (wrapper, scoped styles, body content).</summary>
        public HtmlDocumentFragment RunDocument(HtmlDocument doc)
        {
            var output = new HtmlDocumentFragment();
            var sheets = new List<string>();
            CollectStyleSheets(doc, sheets);
            if (doc.Head is { } head)
            {
                // D-1437: head's own attributes never reach the output; list any address they carry (profile)
                foreach (var a in head.Attributes) ReportDroppedUrls(head, a);
                // the document's title (its first title element) is carried as SanitizeResult.Title; any other is not
                HtmlElement? firstTitle = null;
                foreach (var n in doc.Descendants())
                    if (n is HtmlElement t && t.IsHtml("title")) { firstTitle = t; break; }
                foreach (var hn in head.ChildNodes)
                    if (hn is HtmlElement he && !ReferenceEquals(he, firstTitle))
                    {
                        Record(SanitizerActionKind.RemovedElement, he.LocalName, null, "head");
                        ReportRemovedSubtree(he); // D-1423
                    }
            }
            var body = doc.Body;
            HtmlElement? bodyEl = body is not null && body.IsHtml("body") ? body : null;
            // D-516 guard: a frameset document has no body content to keep; its frameset is removed, and recorded; so is
            // any other element the document holds outside head and body (noframes after a frameset)
            if (body is not null && bodyEl is null)
            {
                Record(SanitizerActionKind.RemovedElement, body.LocalName, null, "frameset document");
                ReportRemovedSubtree(body); // D-1423
            }
            if (doc.DocumentElement is { } root)
                foreach (var rn in root.ChildNodes)
                    if (rn is HtmlElement re && !ReferenceEquals(re, doc.Head) && !ReferenceEquals(re, body))
                    {
                        Record(SanitizerActionKind.RemovedElement, re.LocalName, null, "outside head and body");
                        ReportRemovedSubtree(re); // D-1423
                    }
            if (bodyEl is not null)
            {
                while (bodyEl.FirstChild is { } c)
                {
                    bodyEl.RemoveChild(c);
                    output.AppendChild(c);
                }
            }
            SanitizeChildren(output);
            return Wrap(output, sheets, bodyEl, doc.DocumentElement);
        }

        /// <summary>Sanitizes a fragment in place. In verification passes the existing wrapper and style elements are kept.</summary>
        public HtmlDocumentFragment RunFragment(HtmlDocumentFragment fragment)
        {
            if (_verification)
            {
                foreach (var n in fragment.Descendants())
                    if (n is HtmlElement st && st.IsHtml("style")) _css.CollectDeclaredNames(st.TextContent);
                SanitizeChildren(fragment);
                return fragment;
            }
            var sheets = new List<string>();
            CollectStyleSheets(fragment, sheets);
            SanitizeChildren(fragment);
            return Wrap(fragment, sheets, null, null);
        }

        private void CollectStyleSheets(HtmlNode root, List<string> sheets)
        {
            var styles = new List<HtmlElement>();
            foreach (var n in root.Descendants())
                if (n is HtmlElement e && e.IsHtml("style")) styles.Add(e);
            foreach (var s in styles)
            {
                if (_p.StyleSheets != StyleSheetHandling.Drop)
                {
                    sheets.Add(s.TextContent);
                    _css.CollectDeclaredNames(s.TextContent);
                }
                else Record(SanitizerActionKind.RemovedElement, "style", null, "StyleSheets = Drop"); // D-509 (G6)
                // D-516 guard: the sheet's text moves to the wrapper's style element; its attributes (media, among them)
                // do not, so each is recorded
                if (_p.StyleSheets != StyleSheetHandling.Drop)
                    foreach (var a in s.Attributes) Record(SanitizerActionKind.RemovedAttribute, "style", a.Name, "style sheet attribute");
                s.Remove();
            }
        }

        private HtmlDocumentFragment Wrap(HtmlDocumentFragment content, List<string> sheets, HtmlElement? body, HtmlElement? html)
        {
            string? css = null;
            if (sheets.Count > 0 && _p.StyleSheets != StyleSheetHandling.Drop)
            {
                string? scope = ScopeClass;
                if (_p.StyleSheets == StyleSheetHandling.SanitizeScoped && scope is null)
                {
                    Record(SanitizerActionKind.RemovedElement, "style", null, "scoped style sheets need a valid ScopeClass");
                }
                else
                {
                    var sb = new StringBuilder();
                    foreach (var text in sheets)
                    {
                        _poll.Check();
                        var sheet = CssParser.ParseStyleSheet(text, _p.Limits, _ct);
                        RecordCssWarnings(sheet.Warnings);
                        _css.SanitizeSheet(sheet, scope, verification: false);
                        string s = CssSerializer.Serialize(sheet);
                        if (s.Length > 0)
                        {
                            if (sb.Length > 0) sb.Append('\n');
                            sb.Append(s);
                        }
                    }
                    if (sb.Length > 0) css = sb.ToString();
                }
            }

            bool wrapper = IsValidClass(_p.ScopeClass) && !string.IsNullOrEmpty(_p.WrapperElement) && IsValidClass(_p.WrapperElement);
            HtmlNode target = content;
            HtmlElement? wrap = null;
            if (wrapper)
            {
                wrap = new HtmlElement(_p.WrapperElement.ToLowerInvariant());
                wrap.SetAttribute("class", _p.ScopeClass!);
                if (body is not null && _p.TransferBodyStyle)
                {
                    string style = BodyStyle(body);
                    if (style.Length > 0) wrap.SetAttribute("style", style);
                }
                // D-509 (G5): the document's language and direction (dir="rtl" decides how Arabic and Hebrew read) move to
                // the wrapper, from <body> or else <html>, when the policy allows the attribute
                foreach (var name in s_documentAttributes)
                {
                    string? value = body?.GetAttribute(name) ?? html?.GetAttribute(name);
                    if (value is not null && _p.GlobalAttributes.Contains(name)) wrap.SetAttribute(name, value);
                }
                while (content.FirstChild is { } c)
                {
                    content.RemoveChild(c);
                    wrap.AppendChild(c);
                }
                content.AppendChild(wrap);
                target = wrap;
            }
            RecordDocumentAttributes(body, html, wrap);
            if (css is not null)
            {
                var style = new HtmlElement("style");
                style.AppendChild(new HtmlText(css));
                target.InsertBefore(style, target.FirstChild);
            }
            return content;
        }

        private static readonly string[] s_documentAttributes = { "lang", "dir" };
        private static readonly string[] s_bodyStyleAttributes = { "bgcolor", "text", "background", "style" };

        /// <summary>
        /// D-509 (G5): every attribute of &lt;html&gt; and &lt;body&gt; that did not reach the output (on the wrapper, or as the
        /// wrapper's style) is recorded as removed.
        /// </summary>
        private void RecordDocumentAttributes(HtmlElement? body, HtmlElement? html, HtmlElement? wrap)
        {
            foreach (var (el, name) in new[] { (body, "body"), (html, "html") })
            {
                if (el is null) continue;
                foreach (var a in el.Attributes)
                {
                    bool carried = wrap is not null
                        && ((Array.IndexOf(s_documentAttributes, a.Name) >= 0 && wrap.GetAttribute(a.Name) == a.Value
                                && (el == body || body?.GetAttribute(a.Name) is null))
                            || (el == body && _p.TransferBodyStyle && Array.IndexOf(s_bodyStyleAttributes, a.Name) >= 0));
                    if (!carried)
                    {
                        Record(SanitizerActionKind.RemovedAttribute, name, a.Name, "document element");
                        ReportDroppedUrls(el, a); // D-1437: manifest on html; background on body when not carried
                    }
                }
            }
        }

        private string BodyStyle(HtmlElement body)
        {
            var parts = new List<CssDeclaration>();
            void AddFrom(string property, string attribute)
            {
                string? value = body.GetAttribute(attribute);
                if (string.IsNullOrWhiteSpace(value)) return;
                var decls = CssParser.ParseDeclarations(property + ": " + value, _p.Limits, _ct);
                if (decls.Count > 0 && decls[0].Name == property)
                {
                    parts.Add(decls[0]);
                    // D-509 (G5): anything after the first value is not carried, so recorded
                    if (decls.Count > 1) Record(SanitizerActionKind.RemovedCssDeclaration, "body", attribute, "after the first value");
                }
                else Record(SanitizerActionKind.RemovedAttribute, "body", attribute, "unreadable value"); // D-509 (G5): not carried, so recorded
            }
            AddFrom("background-color", "bgcolor");
            AddFrom("color", "text");
            var bg = body.GetAttribute("background");
            if (!string.IsNullOrWhiteSpace(bg))
            {
                var d = new CssDeclaration("background-image");
                d.Value.Add(new CssToken(CssTokenType.Url, bg));
                parts.Add(d);
            }
            var styleAttr = body.GetAttribute("style");
            if (_p.AllowStyleAttribute && !string.IsNullOrWhiteSpace(styleAttr))
            {
                var parsed = CssParser.ParseDeclarationsDetailed(styleAttr, _p.Limits, _ct);
                RecordCssWarnings(parsed.Warnings, "body");
                parts.AddRange(parsed.Declarations);
            }
            var clean = _css.SanitizeDeclarations(parts, "body");
            // D-516 guard: a body attribute whose CSS the sanitizer dropped (an unsafe background URL) was not carried
            foreach (var (attr, prop) in new[] { ("bgcolor", "background-color"), ("text", "color"), ("background", "background-image") })
                if (!string.IsNullOrWhiteSpace(body.GetAttribute(attr)) && parts.Exists(d => d.Name == prop) && !clean.Exists(d => d.Name == prop))
                    Record(SanitizerActionKind.RemovedAttribute, "body", attr, "not safe as CSS");
            return CssSerializer.Serialize(clean);
        }

        // ---------------- tree walk ----------------

        private void SanitizeChildren(HtmlNode root)
        {
            var stack = new Stack<HtmlNode>();
            PushChildren(stack, root);
            while (stack.Count > 0)
            {
                _poll.Tick();
                var n = stack.Pop();
                if (n.Parent is null) continue;
                switch (n)
                {
                    case HtmlText:
                        break;
                    case HtmlComment c:
                    {
                        bool keep = _p.AllowComments && c.Data.IndexOfAny(new[] { '[', '<', '>' }) < 0 && !c.Data.Contains("--", StringComparison.Ordinal);
                        if (!keep)
                        {
                            Record(SanitizerActionKind.RemovedComment, "#comment", null, null);
                            c.Remove();
                        }
                        break;
                    }
                    case HtmlDocumentType:
                        Record(SanitizerActionKind.RemovedComment, "#doctype", null, null);
                        n.Remove();
                        break;
                    case HtmlElement e:
                    {
                        if (_p.FormValuesAsText && !_p.AllowFormControls && e.Namespace == HtmlNamespace.Html && FormValueText(e) is string formText)
                        {
                            // D-509 (MK-01): the value a filled-in form shows, as inert text
                            Record(SanitizerActionKind.UnwrappedElement, e.LocalName, null, "form value as text");
                            RecordFormInnards(e, formText);
                            ReportRemovedSubtree(e); // D-1423
                            if (formText.Length > 0) e.Parent!.InsertBefore(new HtmlText(formText), e);
                            e.Remove();
                            break;
                        }
                        var action = Decide(e);
                        if (action == ElementAction.Drop)
                        {
                            Record(SanitizerActionKind.RemovedElement, e.LocalName, null, null);
                            ReportRemovedSubtree(e); // D-1423
                            e.Remove();
                        }
                        else if (action == ElementAction.Unwrap)
                        {
                            Record(SanitizerActionKind.UnwrappedElement, e.LocalName, null, null);
                            if (e.Namespace == HtmlNamespace.Html)
                                foreach (var ua in e.Attributes) ReportDroppedUrls(e, ua); // D-1418
                            var kids = new List<HtmlNode>();
                            var container = e.Content ?? (HtmlNode)e;
                            for (var c = container.FirstChild; c is not null; c = c.NextSibling) kids.Add(c);
                            var parent = e.Parent!;
                            foreach (var k in kids)
                            {
                                container.RemoveChild(k);
                                parent.InsertBefore(k, e);
                            }
                            e.Remove();
                            for (int i = kids.Count - 1; i >= 0; i--) stack.Push(kids[i]);
                        }
                        else
                        {
                            SanitizeAttributes(e);
                            PushChildren(stack, e);
                        }
                        break;
                    }
                }
            }
        }

        private static void PushChildren(Stack<HtmlNode> stack, HtmlNode node)
        {
            for (var c = node.LastChild; c is not null; c = c.PreviousSibling) stack.Push(c);
        }

        private ElementAction Decide(HtmlElement e)
        {
            switch (e.Namespace)
            {
                case HtmlNamespace.Svg:
                    if (!_p.AllowSvg) return ElementAction.Drop;
                    return _p.AllowedSvgElements.Contains(e.LocalName) ? ElementAction.Keep : ElementAction.Drop;
                case HtmlNamespace.MathML:
                    if (!_p.AllowMathML) return ElementAction.Drop;
                    return _p.AllowedMathMLElements.Contains(e.LocalName) ? ElementAction.Keep : ElementAction.Drop;
            }
            string name = e.LocalName;
            if (name == "form") return ElementAction.Unwrap; // forms can never submit
            if (_verification && name == "style" && _p.StyleSheets != StyleSheetHandling.Drop) return ElementAction.Keep;
            if (_verification && IsValidClass(_p.ScopeClass) && name == _p.WrapperElement && HasClass(e, _p.ScopeClass!)) return ElementAction.Keep;
            if (_allowed.Contains(name))
            {
                if (!_p.AllowFormControls && name is "input" or "select" or "option" or "optgroup" or "textarea" or "button" or "datalist" or "output")
                    return ElementAction.Drop;
                return ElementAction.Keep;
            }
            if (_dropped.Contains(name)) return ElementAction.Drop;
            // D-509 (MK-02): a closed dialog is not shown, so its content is dropped (and recorded); an open one is unwrapped
            if (name == "dialog" && e.GetAttribute("open") is null) return ElementAction.Drop;
            if (name is "object" or "dialog") return ElementAction.Unwrap;
            if (_p.FormValuesAsText && !_p.AllowFormControls && name is "button" or "output") return ElementAction.Unwrap;
            return _p.DefaultElementAction == ElementAction.Keep ? ElementAction.Unwrap : _p.DefaultElementAction;
        }

        /// <summary>
        /// D-509 (MK-01): the text a form control shows, for <see cref="SanitizerPolicy.FormValuesAsText"/>; null when the
        /// control is not one that shows a value (it is then decided as before).
        /// </summary>
        private static string? FormValueText(HtmlElement e)
        {
            switch (e.LocalName)
            {
                case "textarea":
                    return e.TextContent;
                case "input":
                {
                    string type = (e.GetAttribute("type") ?? "text").Trim().ToLowerInvariant();
                    bool on = e.GetAttribute("checked") is not null;
                    return type switch
                    {
                        "hidden" or "password" or "file" or "image" => null,
                        "checkbox" => on ? "\u2611" : "\u2610",
                        "radio" => on ? "\u25C9" : "\u25CB",
                        _ => e.GetAttribute("value") ?? string.Empty,
                    };
                }
                case "select":
                {
                    var options = new List<HtmlElement>();
                    foreach (var n in e.Descendants())
                        if (n is HtmlElement o && o.Namespace == HtmlNamespace.Html && o.LocalName == "option") options.Add(o);
                    var chosen = options.FindAll(o => o.GetAttribute("selected") is not null);
                    if (chosen.Count == 0 && options.Count > 0 && e.GetAttribute("multiple") is null) chosen.Add(options[0]);
                    if (chosen.Count > 1 && e.GetAttribute("multiple") is null) chosen.RemoveRange(0, chosen.Count - 1); // the last selected wins
                    return string.Join(", ", chosen.ConvertAll(o => o.GetAttribute("label") ?? CollapseWhitespace(o.TextContent)));
                }
                default:
                    return null;
            }
        }

        /// <summary>
        /// D-516 guard: what a form control written as text leaves out is recorded: a select's options that are not
        /// shown, and any other element inside the control.
        /// </summary>
        private void RecordFormInnards(HtmlElement control, string shown)
        {
            foreach (var n in control.Descendants())
            {
                if (n is not HtmlElement d) continue;
                if (d.IsHtml("option"))
                {
                    if (d.GetAttribute("selected") is null && !(shown.Length > 0 && FirstOption(control) == d && control.GetAttribute("multiple") is null))
                        Record(SanitizerActionKind.RemovedElement, "option", null, "not selected");
                }
                else if (!d.IsHtml("optgroup")) Record(SanitizerActionKind.RemovedElement, d.LocalName, null, "inside a form control written as text");
            }
            // text a select holds outside its options is not shown
            if (control.IsHtml("select"))
            {
                foreach (var n in control.Descendants())
                {
                    if (n is not HtmlText tx || tx.Data.Trim().Length == 0) continue;
                    bool inOption = false;
                    for (var p = tx.Parent; p is not null && !ReferenceEquals(p, control); p = p.Parent)
                        if (p is HtmlElement pe && pe.IsHtml("option")) { inOption = true; break; }
                    if (!inOption)
                    {
                        Record(SanitizerActionKind.RemovedElement, "select", null, "text outside its options");
                        break;
                    }
                }
            }

            static HtmlElement? FirstOption(HtmlElement select)
            {
                foreach (var n in select.Descendants())
                    if (n is HtmlElement o && o.IsHtml("option")) return o;
                return null;
            }
        }

        private static string CollapseWhitespace(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool space = false;
            foreach (char c in s)
            {
                if (c is ' ' or '\t' or '\n' or '\f' or '\r') { space = sb.Length > 0; continue; }
                if (space) { sb.Append(' '); space = false; }
                sb.Append(c);
            }
            return sb.ToString();
        }

        private static bool HasClass(HtmlElement e, string cls)
        {
            foreach (var c in e.ClassList)
                if (c == cls) return true;
            return false;
        }

        // ---------------- attributes ----------------

        private static readonly HashSet<string> s_idRefAttributes = new HashSet<string>(StringComparer.Ordinal)
        {
            "for", "headers", "aria-labelledby", "aria-describedby", "aria-controls", "aria-owns", "aria-activedescendant",
            "aria-flowto", "aria-details", "aria-errormessage", "list",
        };

        private static readonly HashSet<string> s_svgUrlAttributes = new HashSet<string>(StringComparer.Ordinal)
        {
            "fill", "stroke", "filter", "clip-path", "mask", "marker-start", "marker-mid", "marker-end", "cursor",
        };

        private void SanitizeAttributes(HtmlElement e)
        {
            if (e.Namespace != HtmlNamespace.Html)
            {
                SanitizeForeignAttributes(e);
                return;
            }
            string el = e.LocalName;
            _elementAttributes.TryGetValue(el, out var specific);
            var attrs = e.Attributes;
            // the reserved attribute is only ever written by the sanitizer itself (never accepted from input,
            // except on links in verification passes where it is this sanitizer's own output)
            string? reservedName = _p.InertLinkAttribute;
            if (reservedName is not null && !(_verification && el is "a" or "area") && attrs.Remove(reservedName))
                Record(SanitizerActionKind.RemovedAttribute, el, reservedName, null);
            int originalCount = attrs.Count;
            for (int i = 0; i < attrs.Count && i < originalCount; i++)
            {
                var a = attrs[i];
                string name = a.Name;
                if (reservedName is not null && name == reservedName) continue;
                bool listed = a.Namespace == HtmlAttributeNamespace.None && !name.StartsWith("on", StringComparison.Ordinal)
                    && (_p.GlobalAttributes.Contains(name) || (specific is not null && specific.Contains(name))
                        || (_p.AllowDataAttributes && name.StartsWith("data-", StringComparison.Ordinal) && name.Length > 5)
                        || (_p.AllowAriaAttributes && name.StartsWith("aria-", StringComparison.Ordinal) && name.Length > 5));
                bool allowed = listed && SanitizeAttributeValue(e, a);
                if (!allowed)
                {
                    if (!listed) ReportDroppedUrls(e, a); // D-1418: its addresses are listed in BlockedResources
                    Record(SanitizerActionKind.RemovedAttribute, el, name, null);
                    attrs.RemoveAt(i);
                    i--;
                    originalCount--;
                }
            }
            PostProcessElement(e);
        }

        /// <summary>Validates or rewrites an allowed attribute's value; false removes the attribute.</summary>
        private bool SanitizeAttributeValue(HtmlElement e, HtmlAttribute a)
        {
            string el = e.LocalName;
            switch (a.Name)
            {
                case "style":
                {
                    if (!_p.AllowStyleAttribute) return false;
                    var parsed = CssParser.ParseDeclarationsDetailed(a.Value, _p.Limits, _ct);
                    RecordCssWarnings(parsed.Warnings, el);
                    var clean = _css.SanitizeDeclarations(parsed.Declarations, el);
                    if (clean.Count == 0) return false;
                    a.Value = CssSerializer.Serialize(clean);
                    return true;
                }
                case "id":
                    a.Value = PrefixId(a.Value, el, "id");
                    return a.Value.Length > 0;
                case "name" when el is "a" or "map" or "img":
                    a.Value = PrefixId(a.Value, el, "name");
                    return true;
                case "usemap":
                    if (!a.Value.StartsWith('#')) return false;
                    a.Value = "#" + PrefixId(a.Value.Substring(1), el, "usemap");
                    return true;
                case "href" when el is "a" or "area":
                    return SanitizeLink(e, a);
                case "src" when el is "img":
                case "background":
                    return ReplaceResource(a, ResourceKind.Image, el);
                case "src" when el is "audio" or "video" or "source" or "track":
                case "poster":
                    return ReplaceResource(a, ResourceKind.Media, el);
                case "src" when el is "input":
                    return ReplaceResource(a, ResourceKind.Image, el);
                case "src":
                    ReportDroppedUrls(e, a); // D-1418
                    return false;
                case "cite":
                {
                    string u = UrlUtil.Normalize(a.Value);
                    string? scheme = UrlUtil.Scheme(u);
                    if (scheme is "http" or "https") return true;
                    ReportDroppedUrls(e, a); // D-1418
                    return false;
                }
                case "target":
                case "rel":
                    return true; // normalized in PostProcessElement
                case "type" when el is "button":
                    return true;
                case "loading":
                    return a.Value.Equals("lazy", StringComparison.OrdinalIgnoreCase) || a.Value.Equals("eager", StringComparison.OrdinalIgnoreCase);
            }
            if (s_idRefAttributes.Contains(a.Name))
            {
                a.Value = PrefixIdList(a.Value, el, a.Name);
                return true;
            }
            return true;
        }

        private void PostProcessElement(HtmlElement e)
        {
            string el = e.LocalName;
            if (el is "a" or "area")
            {
                bool hasHref = e.HasAttribute("href");
                bool navigable = hasHref && !(e.GetAttribute("href") ?? string.Empty).StartsWith('#');
                if (navigable && _p.LinksOpenInNewWindow && _p.Links != LinkHandling.Rewrite)
                {
                    Force(e, "target", "_blank");
                    Force(e, "rel", "noopener noreferrer");
                }
                else
                {
                    // D-516 guard: a target that is dropped is recorded
                    if (e.GetAttribute("target") is { } nt && !navigable)
                    {
                        e.RemoveAttribute("target");
                        Record(SanitizerActionKind.RemovedAttribute, el, "target", Short(nt));
                    }
                    if (navigable && e.GetAttribute("target") is { } t && !t.Equals("_blank", StringComparison.OrdinalIgnoreCase) && !t.Equals("_self", StringComparison.OrdinalIgnoreCase))
                    {
                        e.RemoveAttribute("target");
                        Record(SanitizerActionKind.RemovedAttribute, el, "target", Short(t));
                    }
                    if (e.GetAttribute("target") is not null) Force(e, "rel", "noopener noreferrer");
                }
            }
            else if (el == "img" && e.Attributes.Find("srcset") is { } srcset)
            {
                // a policy may list srcset, but its candidates are never kept: D-1418, they are reported
                ReportDroppedUrls(e, srcset);
                e.RemoveAttribute("srcset");
                Record(SanitizerActionKind.RemovedAttribute, el, "srcset", null);
            }
        }

        private bool SanitizeLink(HtmlElement e, HtmlAttribute a)
        {
            string u = UrlUtil.Normalize(a.Value);
            if (u.StartsWith('#'))
            {
                a.Value = "#" + PrefixId(u.Substring(1), e.LocalName, "href");
                return true;
            }
            if (_verification && _p.Links == LinkHandling.Rewrite && _p.InertLinkAttribute is not null && e.HasAttribute(_p.InertLinkAttribute))
                return true;
            string? scheme = UrlUtil.Scheme(u);
            bool ok;
            if (scheme is null)
            {
                ok = _p.AllowRelativeLinks && u.Length > 0 && !u.StartsWith("//", StringComparison.Ordinal) && !u.StartsWith("\\\\", StringComparison.Ordinal) && !u.StartsWith("/\\", StringComparison.Ordinal)
                    && !UrlUtil.LenientNetworkPath(u)
                    && (UrlUtil.LenientScheme(u) is not { } hidden || _p.AllowedLinkSchemes.Contains(hidden));
                if (ok && _p.ResourceResolver is not null && !_trustedUrls.Contains(u))
                {
                    var r = _p.ResourceResolver.Resolve(new ResourceRequest(u, ResourceKind.Link, e.LocalName, "href"));
                    if (r is not null && r != u)
                    {
                        _trustedUrls.Add(r);
                        u = r;
                    }
                }
            }
            else
            {
                ok = _p.AllowedLinkSchemes.Contains(scheme);
            }
            if (!ok)
            {
                Record(SanitizerActionKind.RemovedAttribute, e.LocalName, "href", Short(u));
                if (u.Length > 0) Block(u, ResourceKind.Link, e.LocalName, "href"); // D-1418
                return false;
            }
            switch (_p.Links)
            {
                case LinkHandling.Inert:
                    if (_p.InertLinkAttribute is not null) e.SetAttribute(_p.InertLinkAttribute, u);
                    if (!e.HasAttribute("title")) e.SetAttribute("title", u);
                    Record(SanitizerActionKind.NeutralizedLink, e.LocalName, "href", Short(u));
                    return false;
                case LinkHandling.Rewrite:
                    a.Value = _p.LinkRewriteTemplate.Replace("{url}", Uri.EscapeDataString(u), StringComparison.Ordinal);
                    if (_p.InertLinkAttribute is not null) e.SetAttribute(_p.InertLinkAttribute, u);
                    Record(SanitizerActionKind.NeutralizedLink, e.LocalName, "href", Short(u));
                    return true;
                default:
                    a.Value = u;
                    return true;
            }
        }

        private static string Short(string s) => s.Length <= 200 ? s : s.Substring(0, 200);

        private bool ReplaceResource(HtmlAttribute a, ResourceKind kind, string element)
        {
            string? r = CheckResource(a.Value, kind, element, a.Name);
            if (r is null) return false;
            a.Value = r;
            return true;
        }

        /// <summary>Returns the URL to emit for a resource, or null when it is blocked (recorded).</summary>
        public string? CheckResource(string url, ResourceKind kind, string element, string? attribute)
        {
            string u = UrlUtil.Normalize(url);
            if (u.Length == 0) return null;
            if (_trustedUrls.Contains(u) || _trustedUrls.Contains(url)) return url;
            if (u.StartsWith('#'))
            {
                // local fragment reference (SVG paint servers, filters)
                return element is "style" or "svg-attr" ? "#" + PrefixId(u.Substring(1), element, attribute) : null;
            }
            if (UrlUtil.TryParseData(u, out string mime, out long size))
            {
                var allowed = kind switch
                {
                    ResourceKind.Image => _imageTypes,
                    ResourceKind.Font => _p.AllowedDataFontTypes,
                    ResourceKind.Media => _mediaTypes,
                    _ => null,
                };
                if (allowed is not null && allowed.Contains(mime) && size <= _p.Limits.MaxDataUriBytes) return u;
                Block(u.Length > 64 ? u.Substring(0, 64) + "..." : u, kind, element, attribute);
                return null;
            }
            if (_p.ResourceResolver is not null)
            {
                var r = _p.ResourceResolver.Resolve(new ResourceRequest(u, kind, element, attribute));
                if (r is not null && !IsScriptCapable(r, kind))
                {
                    _trustedUrls.Add(r);
                    Record(SanitizerActionKind.ResolvedResource, element, attribute, Short(u));
                    return r;
                }
            }
            Block(u, kind, element, attribute);
            return null;
        }

        // Resolver output is trusted (it is host code mapping cid:/relative URLs to host-served URLs),
        // but never as a script-capable URL or a data: URL the policy would not accept.
        private bool IsScriptCapable(string resolved, ResourceKind kind)
        {
            string n = UrlUtil.Normalize(resolved);
            string? scheme = UrlUtil.Scheme(n);
            if (scheme is null) return n.Length == 0;
            if (scheme is "javascript" or "vbscript" or "livescript" or "mocha" or "jscript" or "file" or "blob") return true;
            if (scheme == "data")
            {
                if (!UrlUtil.TryParseData(n, out string mime, out long size)) return true;
                var allowed = kind switch
                {
                    ResourceKind.Image => _imageTypes,
                    ResourceKind.Font => _p.AllowedDataFontTypes,
                    ResourceKind.Media => _mediaTypes,
                    _ => null,
                };
                return allowed is null || !allowed.Contains(mime) || size > _p.Limits.MaxDataUriBytes;
            }
            return false;
        }

        // D-1418: the HTML attributes whose value is one URL or a list of URLs (WHATWG HTML, plus the obsolete ones
        // mail still carries), and the kind each address is listed as when the attribute is dropped
        private static readonly Dictionary<string, ResourceKind> s_urlAttributes = new(StringComparer.Ordinal)
        {
            ["src"] = ResourceKind.Other, ["srcset"] = ResourceKind.Image, ["imagesrcset"] = ResourceKind.Image,
            ["lowsrc"] = ResourceKind.Image, ["background"] = ResourceKind.Image, ["dynsrc"] = ResourceKind.Media,
            ["poster"] = ResourceKind.Media, ["href"] = ResourceKind.Link, ["longdesc"] = ResourceKind.Other,
            ["cite"] = ResourceKind.Other, ["ping"] = ResourceKind.Other, ["action"] = ResourceKind.Other,
            ["formaction"] = ResourceKind.Other, ["data"] = ResourceKind.Other, ["codebase"] = ResourceKind.Other,
            ["classid"] = ResourceKind.Other, ["archive"] = ResourceKind.Other, ["manifest"] = ResourceKind.Other,
            ["icon"] = ResourceKind.Other, ["profile"] = ResourceKind.Other,
        };

        /// <summary>
        /// D-1418: lists in <see cref="SanitizeResult.BlockedResources"/> every address of an attribute the output doesn't
        /// keep (the attribute is dropped, or its element is unwrapped), the way a blocked <c>img src</c> is. A data: URL is
        /// shortened as in <see cref="CheckResource"/>. Other attributes report nothing.
        /// </summary>
        private void ReportDroppedUrls(HtmlElement e, HtmlAttribute a)
        {
            if (_verification || a.Namespace != HtmlAttributeNamespace.None || !s_urlAttributes.TryGetValue(a.Name, out var kind)) return;
            string el = e.LocalName;
            if (a.Name == "src")
                kind = el is "img" or "input" ? ResourceKind.Image : el is "audio" or "video" or "source" or "track" ? ResourceKind.Media : ResourceKind.Other;
            else if (a.Name == "href" && el is "link" or "base")
                kind = ResourceKind.Other; // a style sheet, icon or base address, not a link a reader follows
            IEnumerable<string> urls = a.Name switch
            {
                "srcset" or "imagesrcset" => SrcsetUrls.Parse(a.Value),
                "ping" or "archive" or "profile" => a.Value.Split(new[] { ' ', '\t', '\n', '\f', '\r' }, StringSplitOptions.RemoveEmptyEntries),
                _ => new[] { a.Value },
            };
            foreach (string url in urls)
            {
                string u = UrlUtil.Normalize(url);
                if (u.Length == 0 || u.StartsWith('#')) continue; // D-1447 F-1: a fragment isn't an address to list, as in SVG and MathML
                if (u.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && u.Length > 64) u = u.Substring(0, 64) + "...";
                Block(u, kind, el, a.Name);
            }
        }

        /// <summary>
        /// D-1423: an element removed whole lists the addresses that it and everything inside it carried (template content
        /// included), as <see cref="ReportDroppedUrls"/> does for one attribute. In SVG and MathML, an <c>href</c> or
        /// <c>xlink:href</c> that isn't a fragment is listed (SVG <c>image</c> as <see cref="ResourceKind.Image"/>).
        /// </summary>
        private void ReportRemovedSubtree(HtmlNode root)
        {
            if (_verification) return;
            var stack = new Stack<HtmlNode>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                if (n is HtmlElement x)
                {
                    if (x.Namespace == HtmlNamespace.Html)
                    {
                        foreach (var a in x.Attributes) ReportDroppedUrls(x, a);
                    }
                    else
                    {
                        foreach (var a in x.Attributes)
                        {
                            bool href = (a.Namespace == HtmlAttributeNamespace.None && a.Name == "href")
                                || (a.Namespace == HtmlAttributeNamespace.XLink && a.LocalName == "href");
                            if (!href) continue;
                            string u = UrlUtil.Normalize(a.Value);
                            if (u.Length == 0 || u.StartsWith('#')) continue;
                            if (u.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && u.Length > 64) u = u.Substring(0, 64) + "...";
                            // SVG 2 "image" loads a picture; SVG "a" and a MathML element with href are hyperlinks.
                            ResourceKind kind = x.Namespace == HtmlNamespace.Svg && x.LocalName == "image" ? ResourceKind.Image
                                : (x.Namespace == HtmlNamespace.Svg && x.LocalName == "a") || x.Namespace == HtmlNamespace.MathML ? ResourceKind.Link
                                : ResourceKind.Other;
                            Block(u, kind, x.LocalName, a.Name);
                        }
                    }
                    if (x.Content is { } content) stack.Push(content);
                }
                var kids = new List<HtmlNode>();
                for (var c = n.FirstChild; c is not null; c = c.NextSibling) kids.Add(c);
                for (int i = kids.Count - 1; i >= 0; i--) stack.Push(kids[i]);
            }
        }

        private void Block(string url, ResourceKind kind, string element, string? attribute)
        {
            if (_verification) return;
            // D-1447 F-2: one action per listed entry, not per occurrence, so a repeated address can't push other actions
            // off the MaxRecordedErrors cap; a repeat of an entry already listed adds nothing
            if (!_blockedSeen.Add((url, kind))) return;
            Record(SanitizerActionKind.BlockedResource, element, attribute, Short(url));
            if (_blocked.Count < Math.Max(1, _p.Limits.MaxRecordedErrors))
                _blocked.Add(new BlockedResource(Short(url), kind, element, attribute));
        }

        // Audit B M-03 (D-431): every prefixed id is reported as RewroteAttribute (element, attribute, original value).
        private string PrefixId(string id, string element, string? attribute)
        {
            string? prefix = _p.IdPrefix;
            if (string.IsNullOrEmpty(prefix) || id.Length == 0 || id.StartsWith(prefix, StringComparison.Ordinal)) return id;
            Record(SanitizerActionKind.RewroteAttribute, element, attribute, Short(id));
            return prefix + id;
        }

        private string PrefixIdList(string list, string element, string attribute)
        {
            if (string.IsNullOrEmpty(_p.IdPrefix)) return list;
            var parts = list.Split(new[] { ' ', '\t', '\n', '\f', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            bool changed = false;
            for (int i = 0; i < parts.Length; i++)
            {
                string p = PrefixIdQuiet(parts[i]);
                if (!ReferenceEquals(p, parts[i])) changed = true;
                parts[i] = p;
            }
            string result = string.Join(" ", parts);
            if (changed) Record(SanitizerActionKind.RewroteAttribute, element, attribute, Short(list));
            return result;
        }

        private string PrefixIdQuiet(string id)
        {
            string? prefix = _p.IdPrefix;
            if (string.IsNullOrEmpty(prefix) || id.Length == 0 || id.StartsWith(prefix, StringComparison.Ordinal)) return id;
            return prefix + id;
        }

        /// <summary>Sets an attribute the policy forces (link target and rel), reporting it when the value changes.</summary>
        private void Force(HtmlElement e, string attribute, string value)
        {
            string? old = e.GetAttribute(attribute);
            if (string.Equals(old, value, StringComparison.Ordinal)) return;
            e.SetAttribute(attribute, value);
            Record(SanitizerActionKind.RewroteAttribute, e.LocalName, attribute, old is null ? null : Short(old));
        }

        // ---------------- SVG / MathML ----------------

        private void SanitizeForeignAttributes(HtmlElement e)
        {
            bool svg = e.Namespace == HtmlNamespace.Svg;
            var allowedSet = svg ? _p.AllowedSvgAttributes : _p.AllowedMathMLAttributes;
            var attrs = e.Attributes;
            for (int i = 0; i < attrs.Count; i++)
            {
                var a = attrs[i];
                string name = a.Name;
                bool keep;
                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                {
                    keep = false;
                }
                else if (svg && (name == "href" || name == "xlink:href"))
                {
                    string u = UrlUtil.Normalize(a.Value);
                    if (u.StartsWith('#'))
                    {
                        a.Value = "#" + PrefixId(u.Substring(1), e.LocalName, name);
                        keep = e.LocalName is "use" or "textPath" or "linearGradient" or "radialGradient" or "pattern" or "filter" or "feImage";
                    }
                    else if (e.LocalName == "image")
                    {
                        keep = ReplaceResource(a, ResourceKind.Image, "image");
                    }
                    else
                    {
                        if (u.Length > 0) Block(u, ResourceKind.Other, e.LocalName, name);
                        keep = false;
                    }
                }
                else if (!allowedSet.Contains(name) && !(a.Namespace == HtmlAttributeNamespace.Xml && allowedSet.Contains("xml:" + a.LocalName)))
                {
                    keep = false;
                }
                else if (name == "style")
                {
                    var parsed = CssParser.ParseDeclarationsDetailed(a.Value, _p.Limits, _ct);
                    RecordCssWarnings(parsed.Warnings, e.LocalName);
                    var clean = _css.SanitizeDeclarations(parsed.Declarations, e.LocalName);
                    keep = clean.Count > 0;
                    if (keep) a.Value = CssSerializer.Serialize(clean);
                }
                else if (name == "id")
                {
                    a.Value = PrefixId(a.Value, e.LocalName, "id");
                    keep = a.Value.Length > 0;
                }
                else if (svg && name == "font-family")
                {
                    var decls = CssParser.ParseDeclarations("font-family: " + a.Value, _p.Limits, _ct);
                    keep = decls.Count == 1;
                    if (keep)
                    {
                        _css.RenameReferences(decls[0]);
                        a.Value = decls[0].ValueText;
                    }
                }
                else if (svg && s_svgUrlAttributes.Contains(name) && a.Value.Contains('('))
                {
                    var decls = CssParser.ParseDeclarations("x: " + a.Value, _p.Limits, _ct);
                    keep = decls.Count == 1 && _css.SanitizeValues(decls[0].Value, "svg-attr", ResourceKind.Image, 0) && OnlyFragmentUrls(decls[0].Value);
                    if (keep) a.Value = decls[0].ValueText;
                }
                else
                {
                    keep = true;
                }
                if (!keep)
                {
                    Record(SanitizerActionKind.RemovedAttribute, e.LocalName, name, null);
                    attrs.RemoveAt(i);
                    i--;
                }
            }
        }

        private static bool OnlyFragmentUrls(List<CssComponentValue> values)
        {
            foreach (var v in values)
            {
                if (v is CssToken { Type: CssTokenType.Url } u && !u.Value.StartsWith('#')) return false;
                if (v is CssFunction f && (f.Name.Equals("url", StringComparison.OrdinalIgnoreCase) || !OnlyFragmentUrls(f.Arguments))) return false;
                if (v is CssSimpleBlock b && !OnlyFragmentUrls(b.Values)) return false;
            }
            return true;
        }

        // ---------------- verification: in-place style elements ----------------

        public void SanitizeStyleElementsInPlace(HtmlNode root)
        {
            foreach (var n in new List<HtmlNode>(root.Descendants()))
            {
                if (n is not HtmlElement { LocalName: "style", Namespace: HtmlNamespace.Html } s || s.Parent is null) continue;
                var sheet = CssParser.ParseStyleSheet(s.TextContent, _p.Limits, _ct);
                _css.SanitizeSheet(sheet, ScopeClass, verification: true);
                s.RemoveAllChildren();
                s.Attributes.Clear();
                string css = CssSerializer.Serialize(sheet);
                if (css.Length > 0) s.AppendChild(new HtmlText(css));
                else s.Remove();
            }
        }
    }
}
