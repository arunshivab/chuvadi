using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;

namespace Chuvadi.Markup.Css
{
    /// <summary>
    /// Serializes the CSS model. Strings and URLs are always written quoted with escapes; '&lt;' and '&gt;'
    /// are escaped everywhere they can be (so serialized CSS is safe inside a <c>&lt;style&gt;</c> element),
    /// and a comment is inserted wherever two adjacent tokens would otherwise merge.
    /// </summary>
    public static class CssSerializer
    {
        /// <summary>Serializes a style sheet.</summary>
        public static string Serialize(CssStyleSheet sheet)
        {
            ArgumentNullException.ThrowIfNull(sheet);
            var sb = new StringBuilder();
            foreach (var r in sheet.Rules)
            {
                if (sb.Length > 0) sb.Append('\n');
                WriteRule(sb, r);
            }
            return sb.ToString();
        }

        /// <summary>Serializes one rule.</summary>
        public static string Serialize(CssRule rule)
        {
            var sb = new StringBuilder();
            WriteRule(sb, rule);
            return sb.ToString();
        }

        /// <summary>Serializes declarations as a declaration list (<c>a: b; c: d</c>).</summary>
        public static string Serialize(IEnumerable<CssDeclaration> declarations)
        {
            var sb = new StringBuilder();
            foreach (var d in declarations)
            {
                if (sb.Length > 0) sb.Append("; ");
                WriteDeclaration(sb, d);
            }
            return sb.ToString();
        }

        /// <summary>Serializes component values.</summary>
        public static string Serialize(IEnumerable<CssComponentValue> values)
        {
            var w = new Writer();
            foreach (var v in values) w.Write(v);
            return w.ToString();
        }

        // ------------------------------------------------------------------ D-627: the detailed forms read their output back

        /// <summary>
        /// Serializes a style sheet, then reads the text back and reports <see cref="MarkupWarningCode.ContentNotSerializable"/>
        /// when what reads back is not what was given (D-627). The text is the same as
        /// <see cref="Serialize(CssStyleSheet)"/>'s. What can differ, each by design: a '&lt;' delimiter (and '&lt;!--')
        /// is written as the escape <c>\3c</c> so a sheet can never end its &lt;style&gt; element, and reads back as a name;
        /// a lone backslash with no whitespace after it (only at the end of input) gains the newline it must be followed by;
        /// a bad url() has no value to write and reads back as <c>url("")</c>. Leading and trailing whitespace of a prelude
        /// or a declaration value doesn't count, as CSS trims it. Comments are not tokens, so they never count.
        /// </summary>
        public static MarkupTextResult SerializeDetailed(CssStyleSheet sheet)
        {
            string text = Serialize(sheet);
            var back = CssParser.ParseStyleSheet(text, ReadBackLimits(text.Length));
            return Result(text, ReadBack.SameRules(sheet.Rules, back.Rules));
        }

        /// <summary>Serializes one rule, with the read-back check described on <see cref="SerializeDetailed(CssStyleSheet)"/>.</summary>
        public static MarkupTextResult SerializeDetailed(CssRule rule)
        {
            ArgumentNullException.ThrowIfNull(rule);
            string text = Serialize(rule);
            var back = CssParser.ParseStyleSheet(text, ReadBackLimits(text.Length));
            return Result(text, back.Rules.Count == 1 && ReadBack.SameRules(new List<CssRule> { rule }, back.Rules));
        }

        /// <summary>Serializes a declaration list, with the read-back check described on <see cref="SerializeDetailed(CssStyleSheet)"/>.</summary>
        public static MarkupTextResult SerializeDetailed(IEnumerable<CssDeclaration> declarations)
        {
            ArgumentNullException.ThrowIfNull(declarations);
            var list = new List<CssDeclaration>(declarations);
            string text = Serialize(list);
            var back = CssParser.ParseDeclarations(text, ReadBackLimits(text.Length));
            return Result(text, ReadBack.SameDeclarations(list, back));
        }

        /// <summary>
        /// Serializes component values, with the read-back check described on <see cref="SerializeDetailed(CssStyleSheet)"/>;
        /// here every whitespace token counts, as nothing trims a bare list.
        /// </summary>
        public static MarkupTextResult SerializeDetailed(IEnumerable<CssComponentValue> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            var list = new List<CssComponentValue>(values);
            string text = Serialize(list);
            var back = CssParser.ParseComponentValues(text, ReadBackLimits(text.Length), CancellationToken.None, out _);
            return Result(text, ReadBack.SameValues(list, back, trim: false));
        }

        private static MarkupTextResult Result(string text, bool same)
        {
            var w = new MarkupWarningCollector();
            if (!same) w.Report(MarkupWarningCode.ContentNotSerializable);
            return new MarkupTextResult(text, w.ToList());
        }

        /// <summary>The read-back uses the largest limits, so the content's own size or depth doesn't count as a difference.</summary>
        private static MarkupLimits ReadBackLimits(int length) => new MarkupLimits
        {
            MaxInputChars = Math.Max(new MarkupLimits().MaxInputChars, length + 1),
            MaxNodes = int.MaxValue,
            MaxNestingDepth = int.MaxValue,
            MaxRecordedErrors = 0,
        };

        /// <summary>Compares what was serialized with what reads back, token by token (iteratively, for deep trees).</summary>
        private static class ReadBack
        {
            public static bool SameRules(IReadOnlyList<CssRule> a, IReadOnlyList<CssRule> b)
            {
                var stack = new Stack<(IReadOnlyList<CssRule>, IReadOnlyList<CssRule>)>();
                stack.Push((a, b));
                while (stack.Count > 0)
                {
                    var (x, y) = stack.Pop();
                    if (x.Count != y.Count) return false;
                    for (int i = 0; i < x.Count; i++)
                    {
                        var r = x[i];
                        var s = y[i];
                        if (r.GetType() != s.GetType()) return false;
                        if (r is CssAtRule ra)
                        {
                            var sa = (CssAtRule)s;
                            if (!string.Equals(ra.Name, sa.Name, StringComparison.Ordinal) || ra.HasBlock != sa.HasBlock) return false;
                        }
                        if (!SameValues(r.Prelude, s.Prelude, trim: true)) return false;
                        if (!SameDeclarations(r.Declarations, s.Declarations)) return false;
                        stack.Push((r.Rules, s.Rules));
                    }
                }
                return true;
            }

            public static bool SameDeclarations(IReadOnlyList<CssDeclaration> a, IReadOnlyList<CssDeclaration> b)
            {
                if (a.Count != b.Count) return false;
                for (int i = 0; i < a.Count; i++)
                {
                    if (!string.Equals(a[i].Name, b[i].Name, StringComparison.Ordinal) || a[i].Important != b[i].Important) return false;
                    if (!SameValues(a[i].Value, b[i].Value, trim: true)) return false;
                }
                return true;
            }

            public static bool SameValues(IReadOnlyList<CssComponentValue> a, IReadOnlyList<CssComponentValue> b, bool trim)
            {
                var stack = new Stack<(IReadOnlyList<CssComponentValue>, IReadOnlyList<CssComponentValue>, bool)>();
                stack.Push((a, b, trim));
                while (stack.Count > 0)
                {
                    var (x0, y0, t) = stack.Pop();
                    var x = t ? Trimmed(x0) : x0;
                    var y = t ? Trimmed(y0) : y0;
                    if (x.Count != y.Count) return false;
                    for (int i = 0; i < x.Count; i++)
                    {
                        // a url token is written quoted, url("..."), which reads back as a url() function holding that string:
                        // CSS Values 4 §4.5 makes the two the same <url>, so that counts as reading back the same
                        if (x[i] is CssToken { Type: CssTokenType.Url } u && y[i] is CssFunction uf
                            && string.Equals(uf.Name, "url", StringComparison.OrdinalIgnoreCase) && uf.Arguments.Count == 1
                            && uf.Arguments[0] is CssToken { Type: CssTokenType.String } us && string.Equals(us.Value, u.Value, StringComparison.Ordinal))
                            continue;
                        switch (x[i])
                        {
                            case CssToken p:
                                if (y[i] is not CssToken q || p.Type != q.Type || !string.Equals(p.Value, q.Value, StringComparison.Ordinal)
                                    || !string.Equals(p.Unit, q.Unit, StringComparison.Ordinal)
                                    || (p.Type == CssTokenType.Hash && p.IsIdHash != q.IsIdHash)) return false;
                                break;
                            case CssFunction f:
                                if (y[i] is not CssFunction g || !string.Equals(f.Name, g.Name, StringComparison.Ordinal)) return false;
                                stack.Push((f.Arguments, g.Arguments, false));
                                break;
                            case CssSimpleBlock k:
                                if (y[i] is not CssSimpleBlock m || k.Open != m.Open) return false;
                                stack.Push((k.Values, m.Values, false));
                                break;
                            default:
                                return false;
                        }
                    }
                }
                return true;
            }

            private static IReadOnlyList<CssComponentValue> Trimmed(IReadOnlyList<CssComponentValue> v)
            {
                int s = 0, e = v.Count;
                while (s < e && v[s] is CssToken { Type: CssTokenType.Whitespace }) s++;
                while (e > s && v[e - 1] is CssToken { Type: CssTokenType.Whitespace }) e--;
                if (s == 0 && e == v.Count) return v;
                var r = new List<CssComponentValue>(e - s);
                for (int i = s; i < e; i++) r.Add(v[i]);
                return r;
            }
        }

        private static void WriteRule(StringBuilder sb, CssRule rule)
        {
            if (rule is CssAtRule at)
            {
                sb.Append('@').Append(Ident(at.Name));
                string prelude = SerializeTrimmed(at.Prelude);
                if (prelude.Length > 0) sb.Append(' ').Append(prelude);
                if (!at.HasBlock)
                {
                    sb.Append(';');
                    return;
                }
            }
            else
            {
                sb.Append(SerializeTrimmed(rule.Prelude));
            }
            sb.Append(" {");
            bool first = true;
            foreach (var d in rule.Declarations)
            {
                sb.Append(first ? " " : " ");
                WriteDeclaration(sb, d);
                sb.Append(';');
                first = false;
            }
            foreach (var r in rule.Rules)
            {
                sb.Append(' ');
                WriteRule(sb, r);
            }
            sb.Append(" }");
        }

        private static void WriteDeclaration(StringBuilder sb, CssDeclaration d)
        {
            sb.Append(d.IsCustomProperty ? Ident(d.Name) : Ident(d.Name)).Append(": ").Append(SerializeTrimmed(d.Value));
            if (d.Important) sb.Append(" !important");
        }

        /// <summary>
        /// Trims surrounding whitespace, except the whitespace character right after an unpaired backslash at the end:
        /// that is an escaped space (part of an identifier) or the newline written after a lone backslash so it starts
        /// no escape, and dropping it changes what reads back (D-516 guard).
        /// </summary>
        private static string SerializeTrimmed(IEnumerable<CssComponentValue> values)
        {
            var w = new Writer();
            foreach (var v in values) w.Write(v);
            string s = w.ToString();
            // a newline that must stay (after a lone backslash or a bad string) is never trimmed (D-627)
            if (w.MandatoryNewlineEnd > 0 && s.Substring(w.MandatoryNewlineEnd).Trim().Length == 0)
                return s.Substring(0, w.MandatoryNewlineEnd).TrimStart();
            return TrimSafe(s);
        }

        private static string TrimSafe(string s)
        {
            string t = s.TrimEnd();
            int slashes = 0;
            for (int i = t.Length - 1; i >= 0 && t[i] == '\\'; i--) slashes++;
            if (slashes % 2 == 1 && t.Length < s.Length) t += s[t.Length];
            return t.TrimStart();
        }

        /// <summary>CSSOM "serialize an identifier", additionally escaping '&lt;' and '&gt;'.</summary>
        public static string Ident(string s)
        {
            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\0') { sb.Append('�'); continue; }
                if ((c >= 1 && c <= 0x1F) || c == 0x7F || (i == 0 && c >= '0' && c <= '9') || (i == 1 && c >= '0' && c <= '9' && s[0] == '-'))
                {
                    sb.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
                    continue;
                }
                if (i == 0 && c == '-' && s.Length == 1) { sb.Append("\\-"); continue; }
                if (c >= 0x80 || c == '-' || c == '_' || char.IsAsciiLetterOrDigit(c)) { sb.Append(c); continue; }
                if (c == '<' || c == '>') { sb.Append(c == '<' ? "\\3c " : "\\3e "); continue; }
                sb.Append('\\').Append(c);
            }
            return sb.ToString();
        }

        /// <summary>CSSOM "serialize a string" (double-quoted), additionally escaping '&lt;' and '&gt;'.</summary>
        public static string String(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                if (c == '\0') sb.Append('�');
                else if ((c >= 1 && c <= 0x1F) || c == 0x7F || c == '<' || c == '>')
                    sb.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
                else if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        private sealed class Writer
        {
            private readonly StringBuilder _sb = new StringBuilder();
            private CssTokenType? _last;
            private string _lastValue = string.Empty;
            // D-609 (Audit B): where the output stood right after a lone backslash's newline, and right after a
            // whitespace token, so whitespace is written in a form that reads back as the same tokens
            private int _afterBackslash = -1;

            /// <summary>Where the last newline that must stay (after a lone backslash or a bad string) ends, or -1.</summary>
            public int MandatoryNewlineEnd { get; private set; } = -1;
            private int _afterWhitespace = -1;
            // further whitespace tokens in the current run, written "/**/ " each once a token follows; a run at the
            // start of the list, or one the list ends with, is whitespace CSS trims there, so it isn't written
            private int _pendingWhitespace;
            private bool _runAtStart;

            private void FlushWhitespace()
            {
                for (; _pendingWhitespace > 0; _pendingWhitespace--) _sb.Append("/**/ ");
                if (_sb.Length > 0 && _sb[_sb.Length - 1] == ' ') _afterWhitespace = _sb.Length;
            }

            public override string ToString() => _sb.ToString();

            private void Separate(CssTokenType next, string nextValue)
            {
                if (_last is null) return;
                if (NeedsComment(_last.Value, _lastValue, next, nextValue)) _sb.Append("/**/");
            }

            private static bool NeedsComment(CssTokenType a, string av, CssTokenType b, string bv)
            {
                bool bMinus = b == CssTokenType.Delim && bv == "-";
                bool bNum = b is CssTokenType.Number or CssTokenType.Percentage or CssTokenType.Dimension;
                // '<!--' and a '<' delimiter are written starting with the escape \3c, which starts an identifier (D-516 guard)
                // D-580 (Arun, Q4 option A): '-->' is written as it is; it starts with "--", which a name, number, hash or
                // at-keyword before it would continue, so it is separated as an identifier is
                bool bIdentish = b is CssTokenType.Ident or CssTokenType.Function or CssTokenType.Url or CssTokenType.BadUrl or CssTokenType.Cdo
                    or CssTokenType.Cdc
                    || (b == CssTokenType.Delim && bv == "<");
                switch (a)
                {
                    case CssTokenType.Ident:
                        // "--" then ">" would read back as "-->" (D-516 guard)
                        return bIdentish || bMinus || bNum || b == CssTokenType.Cdc || b == CssTokenType.OpenParen
                            || (av == "--" && b == CssTokenType.Delim && bv == ">");
                    case CssTokenType.AtKeyword:
                    case CssTokenType.Hash:
                    case CssTokenType.Dimension:
                        return bIdentish || bMinus || bNum || b == CssTokenType.Cdc;
                    case CssTokenType.Number:
                        return bIdentish || bNum || (b == CssTokenType.Delim && bv == "%");
                    case CssTokenType.Delim:
                        switch (av)
                        {
                            case "#": return bIdentish || bMinus || bNum;
                            case "-": return bIdentish || bNum || bMinus; // "--" would start an identifier (D-516 guard)
                            // written as the escape "\3c ", which an identifier would continue, and which a '(' would make
                            // a function name (D-627, Audit B 3a)
                            case "<": return bIdentish || bMinus || bNum || b == CssTokenType.OpenParen;
                            case "@": return bIdentish || bMinus;
                            case ".": case "+": return bNum;
                            case "/": return b == CssTokenType.Delim && bv == "*";
                        }
                        return false;
                }
                return false;
            }

            private void Emit(CssTokenType type, string value, string text)
            {
                FlushWhitespace();
                Separate(type, value);
                _sb.Append(text);
                _last = type;
                _lastValue = value;
            }

            public void Write(CssComponentValue v)
            {
                switch (v)
                {
                    case CssFunction f:
                        Emit(CssTokenType.Function, f.Name, Ident(f.Name) + "(");
                        foreach (var a in f.Arguments) Write(a);
                        FlushWhitespace();
                        _sb.Append(')');
                        _last = CssTokenType.CloseParen;
                        _lastValue = ")";
                        break;
                    case CssSimpleBlock b:
                        Emit(b.Open == '(' ? CssTokenType.OpenParen : b.Open == '[' ? CssTokenType.OpenSquare : CssTokenType.OpenCurly, b.Open.ToString(), b.Open.ToString());
                        foreach (var a in b.Values) Write(a);
                        FlushWhitespace();
                        _sb.Append(b.Close);
                        _last = b.Open == '(' ? CssTokenType.CloseParen : b.Open == '[' ? CssTokenType.CloseSquare : CssTokenType.CloseCurly;
                        _lastValue = b.Close.ToString();
                        break;
                    case CssToken t:
                        WriteToken(t);
                        break;
                }
            }

            private void WriteToken(CssToken t)
            {
                switch (t.Type)
                {
                    case CssTokenType.Ident: Emit(t.Type, t.Value, Ident(t.Value)); break;
                    case CssTokenType.AtKeyword: Emit(t.Type, t.Value, "@" + Ident(t.Value)); break;
                    case CssTokenType.Hash: Emit(t.Type, t.Value, "#" + (t.IsIdHash ? Ident(t.Value) : HashName(t.Value))); break;
                    case CssTokenType.String: Emit(t.Type, t.Value, String(t.Value)); break;
                    case CssTokenType.BadString:
                    {
                        // D-627 (Audit B 3b): written as CSS writes a bad string, its text with no closing quote and then
                        // a newline, so it reads back as a bad string (it was written as a valid string, which made an
                        // invalid declaration read back as valid). The newline also stands for the whitespace token that
                        // always follows a bad string; trimming never removes it.
                        string quoted = String(t.Value);
                        Emit(CssTokenType.BadString, t.Value, quoted.Substring(0, quoted.Length - 1) + "\n");
                        _afterBackslash = _sb.Length;
                        MandatoryNewlineEnd = _sb.Length;
                        _last = null;
                        break;
                    }
                    case CssTokenType.Url: Emit(t.Type, t.Value, "url(" + String(t.Value) + ")"); break;
                    // a bad url() has no value (reported when read); url("") is what "url()" reads back as, so the output is a fixed point
                    case CssTokenType.BadUrl: Emit(t.Type, t.Value, "url(\"\")"); break;
                    case CssTokenType.Number: Emit(t.Type, t.Value, t.Value); break;
                    case CssTokenType.Percentage: Emit(t.Type, t.Value, t.Value + "%"); break;
                    case CssTokenType.Dimension:
                    {
                        string unit = Ident(t.Unit);
                        // a unit starting with e/E followed by digits would re-read as an exponent
                        if (unit.Length > 1 && (unit[0] == 'e' || unit[0] == 'E')
                            && (char.IsAsciiDigit(unit[1]) || ((unit[1] == '+' || unit[1] == '-') && unit.Length > 2 && char.IsAsciiDigit(unit[2]))))
                            unit = "\\" + ((int)unit[0]).ToString("x", CultureInfo.InvariantCulture) + " " + unit.Substring(1);
                        Emit(t.Type, t.Value, t.Value + unit);
                        break;
                    }
                    case CssTokenType.Whitespace:
                        // D-609 (Audit B): a lone backslash is already followed by a newline, which reads back as this
                        // whitespace token, so nothing more is written (a space as well made a second pass differ). A second
                        // whitespace token in a row (a comment stood between them) is written "/**/ ", so both read back.
                        if (_sb.Length == _afterBackslash && _sb.Length != _afterWhitespace)
                        {
                            _runAtStart = false;
                        }
                        else if (_sb.Length == _afterWhitespace)
                        {
                            if (!_runAtStart) _pendingWhitespace++;
                        }
                        else
                        {
                            _runAtStart = _sb.Length == 0;
                            _sb.Append(' ');
                        }
                        _afterWhitespace = _sb.Length;
                        _last = null;
                        break;
                    case CssTokenType.Delim:
                        // '<' cannot be escaped as a delim: write an escape (a rule using it is invalid anyway);
                        // a lone backslash is followed by a newline so it cannot start an escape
                        string d = t.Value switch { "<" => "\\3c ", "\\" => "\\\n", _ => t.Value };
                        Emit(t.Type, t.Value, d);
                        if (t.Value == "\\")
                        {
                            _afterBackslash = _sb.Length;
                            MandatoryNewlineEnd = _sb.Length;
                        }
                        break;
                    case CssTokenType.Cdo:
                        Emit(t.Type, t.Value, "\\3c !--");
                        // the written text ends with "--", which reads as an identifier: what follows is separated as after one
                        _last = CssTokenType.Ident;
                        _lastValue = "--";
                        break;
                    case CssTokenType.Cdc:
                        // D-580 (Arun, Q4 option A): written as it is, so it reads back as '-->' (before 2.1.0 r4 it was
                        // escaped as "--\\3e ", which read back as an identifier). It is inert inside <style> raw text, and
                        // '<' is still escaped, so a style sheet still can't end its element.
                        Emit(t.Type, t.Value, "-->");
                        break;
                    case CssTokenType.EndOfFile: break;
                    default: Emit(t.Type, t.Value, t.Value); break;
                }
            }

            private static string HashName(string s)
            {
                var sb = new StringBuilder();
                foreach (char c in s)
                {
                    if (c >= 0x80 || c == '-' || c == '_' || char.IsAsciiLetterOrDigit(c)) sb.Append(c);
                    else if ((c >= 1 && c <= 0x1F) || c == 0x7F || c == '<' || c == '>') sb.Append('\\').Append(((int)c).ToString("x", CultureInfo.InvariantCulture)).Append(' ');
                    else sb.Append('\\').Append(c);
                }
                return sb.ToString();
            }
        }
    }
}
