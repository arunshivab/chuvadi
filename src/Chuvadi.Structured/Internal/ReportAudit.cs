using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Chuvadi.Structured.Reports;

namespace Chuvadi.Structured.Internal;

/// <summary>
/// Compares a report as read with what the typed model reads (D-507), so that everything the model does not show is
/// reported as a <see cref="StructuredWarning"/>: unknown elements, attributes and members, duplicates, values that
/// do not parse. The model's shape is written once below as a small schema. No recursion: the walk uses a stack.
/// </summary>
internal static class ReportAudit
{
    /// <summary>The most warnings one report lists; the rest are counted.</summary>
    internal const int MaxWarnings = 1000;

    internal enum Kind { Group, Text, Integer, UnixTime, Rfc3339Time, StringList, ObjectList }

    internal sealed class Node
    {
        public Node(string name, Kind kind, bool many = false, params Node[] children)
        {
            Name = name; Kind = kind; Many = many; Children = children;
        }
        public string Name { get; }
        public Kind Kind { get; }
        /// <summary>The model reads every occurrence (a list), not just the first.</summary>
        public bool Many { get; }
        public Node[] Children { get; }

        public Node? Find(string name)
        {
            foreach (Node c in Children) if (c.Name == name) return c;
            return null;
        }
    }

    internal sealed class Sink
    {
        private readonly List<StructuredWarning> _list = new();
        public long NotRecorded { get; private set; }
        public IReadOnlyList<StructuredWarning> List => _list;

        public void Add(StructuredWarningCode code, string path, string message)
        {
            if (_list.Count < MaxWarnings) _list.Add(new StructuredWarning(code, path, message));
            else NotRecorded++;
        }
    }

    // ---- DMARC (RFC 7489 appendix C, and dmarc-2.0's extra fields): what DmarcAggregateReport reads -------------

    private static Node T(string n) => new(n, Kind.Text);
    private static Node TM(string n) => new(n, Kind.Text, true);
    private static Node G(string n, params Node[] c) => new(n, Kind.Group, false, c);
    private static Node GM(string n, params Node[] c) => new(n, Kind.Group, true, c);

    internal static readonly Node Dmarc = G("feedback",
        T("version"),
        G("report_metadata", T("org_name"), T("email"), T("extra_contact_info"), T("report_id"),
            G("date_range", new Node("begin", Kind.UnixTime), new Node("end", Kind.UnixTime)), TM("error"), T("generator")),
        G("policy_published", T("domain"), T("adkim"), T("aspf"), T("p"), T("sp"), new Node("pct", Kind.Integer), T("fo"), T("np"),
            T("testing"), T("discovery_method")),
        GM("record",
            G("row", T("source_ip"), new Node("count", Kind.Integer),
                G("policy_evaluated", T("disposition"), T("dkim"), T("spf"), GM("reason", T("type"), T("comment")))),
            G("identifiers", T("envelope_to"), T("envelope_from"), T("header_from")),
            G("auth_results",
                GM("dkim", T("domain"), T("selector"), T("result"), T("human_result")),
                GM("spf", T("domain"), T("scope"), T("result"), T("human_result")))));

    internal static void AuditXml(XElement root, Node schema, Sink sink)
    {
        // Each entry is an element to look at, or a warning held back so that the list stays in document order.
        var todo = new Stack<(XElement? Element, Node? Node, string Path, StructuredWarningCode Code, string? Message)>();
        todo.Push((root, schema, "/" + root.Name.LocalName, default, null));
        while (todo.Count > 0)
        {
            var (e0, node0, path, heldCode, held) = todo.Pop();
            if (held is not null) { sink.Add(heldCode, path, held); continue; }
            XElement e = e0!;
            Node node = node0!;
            foreach (XAttribute a in e.Attributes())
                if (!a.IsNamespaceDeclaration)
                    sink.Add(StructuredWarningCode.NotModelled, $"{path}/@{a.Name.LocalName}",
                        $"The attribute {a.Name.LocalName}=\"{Short(a.Value)}\" is not read by the model; it is in Document.");

            if (node.Kind != Kind.Group)
            {
                bool hasChild = false;
                foreach (XElement _ in e.Elements()) { hasChild = true; break; }
                if (hasChild)
                    sink.Add(StructuredWarningCode.NotModelled, path,
                        $"<{e.Name.LocalName}> holds elements; the model reads only its text (all of it, run together). The elements are in Document.");
                CheckXmlValue(e.Value, node, path, sink);
                continue;
            }

            foreach (XNode n in e.Nodes())
                if (n is XText t && t.Value.Trim().Length > 0)
                {
                    sink.Add(StructuredWarningCode.NotModelled, path + "/text()",
                        $"Text \"{Short(t.Value)}\" inside <{e.Name.LocalName}> is not read by the model; it is in Document.");
                    break; // one per element
                }

            var total = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (XElement c in e.Elements()) total[c.Name.LocalName] = total.TryGetValue(c.Name.LocalName, out int k) ? k + 1 : 1;
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var children = new List<(XElement?, Node?, string, StructuredWarningCode, string?)>();
            foreach (XElement c in e.Elements())
            {
                string name = c.Name.LocalName;
                int index = seen.TryGetValue(name, out int s) ? s + 1 : 1;
                seen[name] = index;
                string childPath = total[name] > 1 ? $"{path}/{name}[{index}]" : $"{path}/{name}";
                Node? cn = node.Find(name);
                if (cn is null)
                    children.Add((null, null, childPath, StructuredWarningCode.NotModelled,
                        $"<{name}> is not read by the model; it is in Document."));
                else if (!cn.Many && index > 1)
                    children.Add((null, null, childPath, StructuredWarningCode.Duplicate,
                        $"<{name}> is given {total[name]} times in <{e.Name.LocalName}>; the first is used. This one is in Document."));
                else children.Add((c, cn, childPath, default, null));
            }
            for (int i = children.Count - 1; i >= 0; i--) todo.Push(children[i]); // document order
        }
    }

    private static void CheckXmlValue(string text, Node node, string path, Sink sink)
    {
        switch (node.Kind)
        {
            case Kind.Integer when DmarcAggregateReport.ParseInteger(text) is null:
                sink.Add(StructuredWarningCode.ValueNotParsed, path, $"\"{Short(text)}\" is not an integer; the number is null and the text is kept.");
                break;
            case Kind.UnixTime when DmarcAggregateReport.ParseUnixSeconds(text) is null:
                sink.Add(StructuredWarningCode.ValueNotParsed, path, $"\"{Short(text)}\" is not a time in seconds since 1970; the time is null and the text is kept.");
                break;
        }
    }

    // ---- TLS-RPT (RFC 8460 section 4.4): what TlsReport reads -------------------------------------------------

    private static Node S(string n) => new(n, Kind.Text);
    private static Node N(string n) => new(n, Kind.Integer);

    internal static readonly Node Tls = G("",
        S("organization-name"),
        G("date-range", new Node("start-datetime", Kind.Rfc3339Time), new Node("end-datetime", Kind.Rfc3339Time)),
        S("contact-info"),
        S("report-id"),
        new Node("policies", Kind.ObjectList, false,
            G("policy", S("policy-type"), new Node("policy-string", Kind.StringList), S("policy-domain"), new Node("mx-host", Kind.StringList)),
            G("summary", N("total-successful-session-count"), N("total-failure-session-count")),
            new Node("failure-details", Kind.ObjectList, false,
                S("result-type"), S("sending-mta-ip"), S("receiving-mx-hostname"), S("receiving-mx-helo"), S("receiving-ip"),
                N("failed-session-count"), S("additional-information"), S("failure-reason-code"))));

    internal static void AuditJson(JsonElement root, Node schema, Sink sink)
    {
        // Each entry is an object to look at, or a warning held back so that the list stays in document order.
        var todo = new Stack<(JsonElement Obj, Node? Node, string Pointer, StructuredWarningCode Code, string? Message)>();
        todo.Push((root, schema, "", default, null));
        while (todo.Count > 0)
        {
            var (obj, node0, ptr, heldCode, held) = todo.Pop();
            if (held is not null) { sink.Add(heldCode, ptr, held); continue; }
            Node node = node0!;
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            var next = new List<(JsonElement, Node?, string, StructuredWarningCode, string?)>();
            void Hold(StructuredWarningCode code, string at, string message) => next.Add((default, null, at, code, message));
            void NotA(string at, JsonElement v, string what)
                => Hold(StructuredWarningCode.ValueNotParsed, at, $"{Short(v.GetRawText())} is not {what}; the model has no value for it. It is in Json.");
            foreach (JsonProperty p in obj.EnumerateObject())
            {
                string name = p.Name;
                int occurrence = seen.TryGetValue(name, out int s) ? s + 1 : 1;
                seen[name] = occurrence;
                string path = ptr + "/" + Escape(name);
                Node? cn = node.Find(name);
                if (cn is null)
                {
                    Hold(StructuredWarningCode.NotModelled, occurrence > 1 ? $"{path}#{occurrence}" : path,
                        $"The member \"{Short(name)}\" is not read by the model; it is in Json.");
                    continue;
                }
                if (occurrence > 1)
                {
                    Hold(StructuredWarningCode.Duplicate, $"{path}#{occurrence}",
                        $"The member \"{name}\" is given more than once; the first is used. This one is in Json.");
                    continue;
                }
                JsonElement v = p.Value;
                switch (cn.Kind)
                {
                    case Kind.Group:
                        if (v.ValueKind == JsonValueKind.Object) next.Add((v, cn, path, default, null));
                        else NotA(path, v, "an object");
                        break;
                    case Kind.ObjectList:
                        if (v.ValueKind != JsonValueKind.Array) { NotA(path, v, "a list"); break; }
                        int i = 0;
                        foreach (JsonElement item in v.EnumerateArray())
                        {
                            string ip = path + "/" + i.ToString(CultureInfo.InvariantCulture);
                            if (item.ValueKind == JsonValueKind.Object) next.Add((item, cn, ip, default, null));
                            else NotA(ip, item, "an object");
                            i++;
                        }
                        break;
                    case Kind.StringList:
                        if (v.ValueKind == JsonValueKind.String) break;
                        if (v.ValueKind != JsonValueKind.Array) { NotA(path, v, "a string or a list of strings"); break; }
                        int j = 0;
                        foreach (JsonElement item in v.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String) NotA(path + "/" + j.ToString(CultureInfo.InvariantCulture), item, "a string");
                            j++;
                        }
                        break;
                    case Kind.Text:
                        if (v.ValueKind != JsonValueKind.String) NotA(path, v, "a string");
                        break;
                    case Kind.Rfc3339Time:
                        if (v.ValueKind != JsonValueKind.String) NotA(path, v, "a string");
                        else if (TlsReport.ParseTime(v.GetString()) is null)
                            Hold(StructuredWarningCode.ValueNotParsed, path,
                                $"\"{Short(v.GetString()!)}\" is not a date-time; the time is null and the text is kept.");
                        break;
                    case Kind.Integer:
                        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out _)) NotA(path, v, "a whole number");
                        break;
                }
            }
            for (int k = next.Count - 1; k >= 0; k--) todo.Push(next[k]);
        }
    }

    /// <summary>RFC 6901: "~" as "~0", "/" as "~1".</summary>
    internal static string Escape(string name) => name.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);

    private static string Short(string s)
    {
        var sb = new StringBuilder();
        foreach (char ch in s)
        {
            if (sb.Length >= 60) { sb.Append('…'); break; }
            sb.Append(char.IsControl(ch) ? ' ' : ch);
        }
        return sb.ToString();
    }
}
