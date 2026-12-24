using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Contacts;

/// <summary>
/// Writes vCard 3.0 or 4.0. A card read in the same version is written back property for property with its exact
/// escaped values. A card read in another version is converted where RFC 6350 defines a mapping (TYPE=pref and
/// PREF=1, ENCODING=b and data: URIs, LABEL and the ADR LABEL parameter, 2.1 bare parameters and quoted-printable or
/// charset forms); anything without a counterpart is kept as written. Every such change is listed in
/// <see cref="VCardWriterOptions.ConversionNotes"/>. Values are never changed, blanked or dropped: when a card cannot be
/// written in full (a malformed property, a character the version cannot carry, a nested card too deep or in a loop),
/// the writer throws <see cref="PimWriteException"/> and writes nothing (D-431).
/// </summary>
public static class VCardWriter
{
    private static readonly UTF8Encoding Utf8 = new(false, false);

    /// <summary>The cards as UTF-8 bytes.</summary>
    public static byte[] Write(IEnumerable<VCard> cards, VCardWriterOptions? options = null, CancellationToken cancellationToken = default)
    {
        options ??= new VCardWriterOptions();
        string text = WriteToString(cards, options, cancellationToken);
        byte[] body = Utf8.GetBytes(text);
        if (!options.WriteByteOrderMark) return body;
        var r = new byte[body.Length + 3];
        r[0] = 0xEF; r[1] = 0xBB; r[2] = 0xBF;
        body.CopyTo(r, 3);
        return r;
    }

    /// <summary>Writes the cards as UTF-8 to <paramref name="output"/> (left open).</summary>
    public static void Write(Stream output, IEnumerable<VCard> cards, VCardWriterOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (output is null) throw new ArgumentNullException(nameof(output));
        byte[] b = Write(cards, options, cancellationToken);
        output.Write(b, 0, b.Length);
    }

    /// <summary>The cards as text (CRLF line ends, folded at 75 UTF-8 octets).</summary>
    public static string WriteToString(IEnumerable<VCard> cards, VCardWriterOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (cards is null) throw new ArgumentNullException(nameof(cards));
        options ??= new VCardWriterOptions();
        options.ConversionNotes.Clear();
        var sb = new StringBuilder();
        int index = 0;
        foreach (VCard card in cards)
        {
            cancellationToken.ThrowIfCancellationRequested();
            index++;
            Dictionary<VCard, string> nested = NestedTexts(card, options, index, cancellationToken);
            WriteCard(sb, card, options, $"card {index}", index, cancellationToken, nested, fold: true);
        }
        return sb.ToString();
    }

    private static readonly string[] Only40 = { "KIND", "GENDER", "ANNIVERSARY", "LANG", "MEMBER", "RELATED", "XML", "CLIENTPIDMAP", "CALADRURI", "CALURI", "FBURL" };
    private static readonly string[] Only30 = { "NAME", "MAILER", "LABEL", "AGENT", "CLASS", "PROFILE", "SORT-STRING" };

    /// <summary>
    /// The unfolded text of every card nested in <paramref name="root"/> (2.1 AGENT), deepest first, without recursion,
    /// so any depth is safe. A card nested inside itself, or deeper than MaxNestingDepth, throws PimWriteException.
    /// </summary>
    private static Dictionary<VCard, string> NestedTexts(VCard root, VCardWriterOptions o, int cardNumber, CancellationToken ct)
    {
        var texts = new Dictionary<VCard, string>(ReferenceEqualityComparer.Instance);
        var order = new List<VCard>();
        var onPath = new HashSet<VCard>(ReferenceEqualityComparer.Instance);
        var seen = new HashSet<VCard>(ReferenceEqualityComparer.Instance);
        var stack = new Stack<(VCard Card, bool Exit, int Depth)>();
        stack.Push((root, false, 1));
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (card, exit, depth) = stack.Pop();
            if (exit) { onPath.Remove(card); order.Add(card); continue; }
            if (!seen.Add(card)) continue;
            onPath.Add(card);
            stack.Push((card, true, depth));
            foreach (VCardProperty p in card.Properties)
            {
                if (p.EmbeddedCard is not VCard child) continue;
                if (onPath.Contains(child))
                    throw new PimWriteException(PimWriteProblem.NestingLoop,
                        $"Card {cardNumber}: {p.Name}{LineText(p)} nests a card inside itself; a loop can never be written.",
                        cardNumber, p.Name, p.LineNumber, depth + 1);
                if (o.MaxNestingDepth is int max && depth + 1 > max)
                    throw new PimWriteException(PimWriteProblem.NestingTooDeep,
                        $"Card {cardNumber}: {p.Name}{LineText(p)} holds a card at depth {depth + 1}, deeper than MaxNestingDepth ({max}). Raise VCardWriterOptions.MaxNestingDepth to write it (each level doubles the escaping).",
                        cardNumber, p.Name, p.LineNumber, depth + 1);
                stack.Push((child, false, depth + 1));
            }
        }
        foreach (VCard c in order)
        {
            if (ReferenceEquals(c, root)) continue;
            var sb = new StringBuilder();
            WriteCard(sb, c, o, $"card {cardNumber} (embedded)", cardNumber, ct, texts, fold: false);
            texts[c] = sb.ToString().TrimEnd('\r', '\n');
        }
        return texts;
    }

    private static void WriteCard(StringBuilder sb, VCard card, VCardWriterOptions o, string where, int cardNumber, CancellationToken ct,
        Dictionary<VCard, string> nested, bool fold)
    {
        bool v4 = o.Version == VCardVersion.V40;
        Dialect target = v4 ? Dialect.VCard40 : Dialect.VCard30;
        var notes = o.ConversionNotes;

        AppendLine(sb, fold, "BEGIN:VCARD");
        AppendLine(sb, fold, v4 ? "VERSION:4.0" : "VERSION:3.0");
        string? sourceVersion = card.Version;
        if (sourceVersion is not null && sourceVersion.Trim() != (v4 ? "4.0" : "3.0"))
            Note(notes, PimWarningCode.FormChanged, $"{where}: written as vCard {(v4 ? "4.0" : "3.0")} (read as {sourceVersion}).");

        // LABEL -> ADR LABEL parameter (4.0)
        var labelTargets = new Dictionary<VCardProperty, string>();
        var labelsMapped = new HashSet<VCardProperty>();
        if (v4) MapLabels(card, labelTargets, labelsMapped, notes, where);

        if (card.Find("FN") is null) Note(notes, PimWarningCode.RequiredPropertyMissing, $"{where}: FN is required and missing; nothing was added.");
        if (!v4 && card.Find("N") is null) Note(notes, PimWarningCode.RequiredPropertyMissing, $"{where}: N is required in 3.0 and missing; nothing was added.");

        bool seenVersion = false;
        foreach (VCardProperty p in card.Properties)
        {
            ct.ThrowIfCancellationRequested();
            if (p.NameIs("VERSION"))
            {
                // One VERSION is written (the target). A second one in the card is reported, not written (D-507).
                if (!p.IsMalformed && seenVersion)
                    Note(notes, PimWarningCode.DuplicateProperty,
                        $"{where}: VERSION is given more than once{LineText(p)} (\"{Short(p.RawValue)}\"); one VERSION line is written.");
                seenVersion = true;
                continue;
            }
            if ((p.NameIs("BEGIN") || p.NameIs("END")) && !p.IsMalformed && p.Value.Trim().Equals("VCARD", StringComparison.OrdinalIgnoreCase))
            {
                // Cannot come from the reader (it nests cards instead); a program-made one would break the card's structure.
                Note(notes, PimWarningCode.DuplicateProperty,
                    $"{where}: a {p.Name}:VCARD property{LineText(p)} is not written; the writer writes the card's own BEGIN and END lines.");
                continue;
            }
            // Other BEGIN:x / END:x lines inside a card (an application's own block) are written as read (D-507).
            if (labelsMapped.Contains(p)) continue;
            if (p.IsMalformed)
                throw new PimWriteException(PimWriteProblem.MalformedProperty,
                    $"Card {cardNumber}: the property{LineText(p)} was read from a malformed line (\"{Short(p.RawValue)}\") and cannot be written as a valid line. Fix it or remove it from Properties.",
                    cardNumber, p.Name, p.LineNumber);
            if (Contains(v4 ? Only30 : Only40, p.Name))
                Note(notes, PimWarningCode.NotInTargetVersion, $"{where}: {p.Name} has no counterpart in {(v4 ? "4.0" : "3.0")}; kept as written.");

            var parameters = new List<(string Name, List<string> Values)>();
            string value = ConvertValue(p, target, parameters, notes, where);
            if (p.EmbeddedCard is not null && value.Trim().Length > 0)
                throw new PimWriteException(PimWriteProblem.EmbeddedCardWithValue,
                    $"Card {cardNumber}: {p.Name}{LineText(p)} has both a nested card and a value; one property cannot carry both.",
                    cardNumber, p.Name, p.LineNumber);
            if (p.EmbeddedCard is VCard child && nested.TryGetValue(child, out string? inner))
            {
                // A nested card (2.1 AGENT written as lines) is written as an escaped text value (RFC 2426 §3.5.4).
                value = TextCodec.Escape(inner, target);
                Note(notes, PimWarningCode.FormChanged, $"{where}: the card nested in {p.Name} was written as an escaped value.");
            }
            if (labelTargets.TryGetValue(p, out string? label)) parameters.Add(("LABEL", new List<string> { label }));
            AppendLine(sb, fold, Line(p, parameters, value, target, cardNumber));
        }
        AppendLine(sb, fold, "END:VCARD");
    }

    private static void MapLabels(VCard card, Dictionary<VCardProperty, string> targets, HashSet<VCardProperty> mapped,
        IList<PimWarning> notes, string where)
    {
        var adrs = new List<VCardProperty>();
        foreach (VCardProperty p in card.Properties)
            if (!p.IsMalformed && p.NameIs("ADR") && p.GetParameter("LABEL") is null) adrs.Add(p);
        foreach (VCardProperty label in card.Properties)
        {
            if (label.IsMalformed || !label.NameIs("LABEL")) continue;
            VCardProperty? match = null;
            var lt = TypeSet(label);
            foreach (VCardProperty a in adrs)
                if (!targets.ContainsKey(a) && lt.SetEquals(TypeSet(a))) { match = a; break; }
            if (match is null && adrs.Count == 1 && !targets.ContainsKey(adrs[0])) match = adrs[0];
            if (match is null) continue; // reported as "no counterpart" when written
            targets[match] = label.Value;
            mapped.Add(label);
            Note(notes, PimWarningCode.FormChanged, $"{where}: LABEL became the LABEL parameter of the matching ADR (4.0).");
        }
    }

    private static HashSet<string> TypeSet(VCardProperty p)
    {
        var s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string t in p.Types) if (!t.Equals("pref", StringComparison.OrdinalIgnoreCase)) s.Add(t);
        return s;
    }

    /// <summary>Works out the value text and the parameters to write for <paramref name="p"/>.</summary>
    private static string ConvertValue(VCardProperty p, Dialect target, List<(string Name, List<string> Values)> parameters,
        IList<PimWarning> notes, string where)
    {
        bool v4 = target == Dialect.VCard40;
        if (p.Dialect == target && (!p.IsInlineBinary || FormMatches(p, target)))
        {
            // Same version, nothing to convert: the parameters and the escaped value are written exactly as read.
            foreach (VCardParameter param in p.Parameters)
                parameters.Add((param.Name, param.IsBare ? new List<string>() : new List<string>(param.Values)));
            return p.EscapedValue;
        }
        bool changedForm = false;
        var types = new List<string>();
        bool typesTouched = false;
        string? prefValue = null;
        int typeAt = -1; // where TYPE goes: where the first TYPE (or 2.1 bare type) was

        foreach (VCardParameter param in p.Parameters)
        {
            if (param.IsBare)
            {
                if (VCardProperty.IsTransferToken(param.Name)) { changedForm = true; continue; }
                if (typeAt < 0) typeAt = parameters.Count;
                types.Add(param.Name);
                typesTouched = true;
                changedForm = true;
                continue;
            }
            if (param.Name.Trim().Equals("ENCODING", StringComparison.OrdinalIgnoreCase) || param.Name.Trim().Equals("CHARSET", StringComparison.OrdinalIgnoreCase))
            {
                changedForm |= !(param.Name.Trim().Equals("ENCODING", StringComparison.OrdinalIgnoreCase) && !v4 && p.Form == BinaryForm.EncodingParameter
                                 && param.Values.Count == 1 && param.Values[0].Equals("b", StringComparison.OrdinalIgnoreCase));
                continue;
            }
            if (param.Name.Trim().Equals("TYPE", StringComparison.OrdinalIgnoreCase))
            {
                if (typeAt < 0) typeAt = parameters.Count;
                foreach (string v in param.Values) types.AddRange(v.Split(','));
                continue;
            }
            if (param.Name.Trim().Equals("PREF", StringComparison.OrdinalIgnoreCase) && !v4)
            {
                prefValue = param.Values.Count > 0 ? param.Values[0] : string.Empty;
                continue;
            }
            parameters.Add((param.Name, new List<string>(param.Values)));
        }

        // TYPE=pref <-> PREF=1
        if (v4)
        {
            int i = types.FindIndex(t => t.Equals("pref", StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                types.RemoveAt(i);
                typesTouched = true;
                if (!parameters.Exists(x => x.Name.Equals("PREF", StringComparison.OrdinalIgnoreCase))) parameters.Add(("PREF", new List<string> { "1" }));
                Note(notes, PimWarningCode.FormChanged, $"{where}: {p.Name} TYPE=pref written as PREF=1.");
            }
        }
        else if (prefValue is not null)
        {
            if (prefValue.Trim() == "1")
            {
                if (!types.Exists(t => t.Equals("pref", StringComparison.OrdinalIgnoreCase))) types.Add("pref");
                typesTouched = true;
                Note(notes, PimWarningCode.FormChanged, $"{where}: {p.Name} PREF=1 written as TYPE=pref.");
            }
            else
            {
                parameters.Add(("PREF", new List<string> { prefValue }));
                Note(notes, PimWarningCode.NotInTargetVersion, $"{where}: {p.Name} PREF={prefValue} has no 3.0 counterpart; kept as written.");
            }
        }

        string value;
        if (p.IsInlineBinary)
        {
            int before = parameters.Count;
            value = BinaryValue(p, target, types, ref typesTouched, parameters, notes, where);
            if (parameters.Count > before && typeAt >= 0) typeAt++; // ENCODING was inserted in front
        }
        else if (p.Dialect == Dialect.VCard21 && target != Dialect.VCard21)
        {
            value = TextCodec.Join(p.Components, target);
            if (value != p.EscapedValue) changedForm = true;
        }
        else
        {
            value = p.EscapedValue;
        }

        if (types.Count > 0)
        {
            int at = typeAt < 0 ? parameters.Count : typeAt;
            if (parameters.Count > 0 && parameters[0].Name == "ENCODING" && at == 0) at = 1; // ENCODING=b;TYPE=JPEG
            parameters.Insert(Math.Min(at, parameters.Count), ("TYPE", types));
        }
        if (changedForm || (typesTouched && p.Parameters.Count > 0 && HasBare(p)))
            Note(notes, PimWarningCode.FormChanged, $"{where}: {p.Name} line {p.LineNumber?.ToString() ?? "-"}: encoding, charset or 2.1 parameter form written in the target form.");
        return value;
    }

    private static bool FormMatches(VCardProperty p, Dialect target)
    {
        if (target == Dialect.VCard40) return p.Form == BinaryForm.DataUri;
        if (p.Form != BinaryForm.EncodingParameter) return false;
        foreach (VCardParameter x in p.Parameters)
            if (!x.IsBare && x.Name.Trim().Equals("ENCODING", StringComparison.OrdinalIgnoreCase))
                return x.Values.Count == 1 && x.Values[0].Equals("b", StringComparison.OrdinalIgnoreCase);
        return false;
    }

    private static bool HasBare(VCardProperty p)
    {
        foreach (VCardParameter x in p.Parameters) if (x.IsBare) return true;
        return false;
    }

    private static string BinaryValue(VCardProperty p, Dialect target, List<string> types, ref bool typesTouched,
        List<(string Name, List<string> Values)> parameters, IList<PimWarning> notes, string where)
    {
        bool v4 = target == Dialect.VCard40;
        string base64;
        string? mediaType = p.MediaType;
        if (p.Form == BinaryForm.DataUri)
        {
            string v = p.EscapedValue;
            int comma = v.IndexOf(',');
            base64 = comma >= 0 ? v[(comma + 1)..] : string.Empty;
        }
        else
        {
            base64 = StripWhitespace(p.EscapedValue);
        }

        if (v4)
        {
            if (p.Form == BinaryForm.DataUri) return p.EscapedValue;
            // TYPE=JPEG (a media subtype) -> data:image/jpeg
            string? subtype = null;
            int i = types.FindIndex(t => IsMediaSubtype(t));
            if (i >= 0) { subtype = types[i]; types.RemoveAt(i); typesTouched = true; }
            string mt = mediaType is not null && mediaType.Contains('/') ? mediaType : MediaTypeFor(p.Name, subtype ?? mediaType);
            Note(notes, PimWarningCode.FormChanged, $"{where}: {p.Name} ENCODING=b written as a data: URI.");
            return "data:" + mt + ";base64," + base64;
        }

        // 3.0: ENCODING=b;TYPE=JPEG
        parameters.Insert(0, ("ENCODING", new List<string> { "b" }));
        if (p.Form == BinaryForm.DataUri)
        {
            string? sub = mediaType is not null && mediaType.Contains('/') ? mediaType[(mediaType.IndexOf('/') + 1)..].ToUpperInvariant() : null;
            if (sub is not null && !types.Exists(t => t.Equals(sub, StringComparison.OrdinalIgnoreCase))) { types.Add(sub); typesTouched = true; }
            Note(notes, PimWarningCode.FormChanged, $"{where}: {p.Name} data: URI written as ENCODING=b.");
        }
        return base64;
    }

    private static bool IsMediaSubtype(string t)
        => t.Equals("JPEG", StringComparison.OrdinalIgnoreCase) || t.Equals("JPG", StringComparison.OrdinalIgnoreCase)
        || t.Equals("PNG", StringComparison.OrdinalIgnoreCase) || t.Equals("GIF", StringComparison.OrdinalIgnoreCase)
        || t.Equals("BMP", StringComparison.OrdinalIgnoreCase) || t.Equals("TIFF", StringComparison.OrdinalIgnoreCase)
        || t.Equals("WEBP", StringComparison.OrdinalIgnoreCase) || t.Equals("HEIC", StringComparison.OrdinalIgnoreCase)
        || t.Equals("WAVE", StringComparison.OrdinalIgnoreCase) || t.Equals("PGP", StringComparison.OrdinalIgnoreCase)
        || t.Equals("X509", StringComparison.OrdinalIgnoreCase);

    private static string MediaTypeFor(string propertyName, string? subtype)
    {
        string sub = (subtype ?? "octet-stream").ToLowerInvariant();
        if (sub == "jpg") sub = "jpeg";
        if (propertyName.Equals("SOUND", StringComparison.OrdinalIgnoreCase)) return "audio/" + (sub == "wave" ? "wav" : sub);
        if (propertyName.Equals("KEY", StringComparison.OrdinalIgnoreCase))
            return sub switch { "pgp" => "application/pgp-keys", "x509" => "application/pkix-cert", _ => "application/" + sub };
        return sub == "octet-stream" ? "application/octet-stream" : "image/" + sub;
    }

    private static string StripWhitespace(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s) if (c is not (' ' or '\t' or '\r' or '\n')) sb.Append(c);
        return sb.ToString();
    }

    private static string Line(VCardProperty p, List<(string Name, List<string> Values)> parameters, string value, Dialect target,
        int cardNumber)
    {
        var sb = new StringBuilder();
        if (p.Group is not null) sb.Append(p.Group).Append('.');
        sb.Append(p.Name);
        foreach (var (name, values) in parameters)
        {
            sb.Append(';').Append(name);
            if (values.Count == 0) continue;
            sb.Append('=');
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(ParamValue(values[i], target, cardNumber, p, name));
            }
        }
        sb.Append(':').Append(value);
        return sb.ToString();
    }

    private static string ParamValue(string v, Dialect target, int cardNumber, VCardProperty p, string parameter)
    {
        if (target == Dialect.VCard40) v = TextCodec.CaretEncode(v);
        else
        {
            int bad = v.IndexOfAny(new[] { '"', '\r', '\n' });
            if (bad >= 0)
            {
                string what = v[bad] == '"' ? "\"" : "line break";
                throw new PimWriteException(PimWriteProblem.CharacterNotWritable,
                    $"Card {cardNumber}: {p.Name}{LineText(p)} parameter {parameter} holds a {(what == "\"" ? "double quote" : "line break")}, which vCard 3.0 cannot carry in a parameter value. Write vCard 4.0 (RFC 6868 encodes it), or change the value.",
                    cardNumber, p.Name, p.LineNumber, parameterName: parameter, character: what);
            }
        }
        bool quote = v.IndexOfAny(new[] { ':', ';', ',' }) >= 0 || (v.Length > 0 && (v[0] == ' ' || v[^1] == ' '));
        return quote ? "\"" + v + "\"" : v;
    }

    private static void AppendLine(StringBuilder sb, bool fold, string line) => LineFolder.AppendLine(sb, fold, line);

    private static bool Contains(string[] names, string name)
    {
        foreach (string n in names) if (n.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string LineText(VCardProperty p) => p.LineNumber is int l ? $" (line {l})" : "";

    private static string Short(string? s) => s is null ? "" : s.Length <= 40 ? s : s[..40] + "…";

    private static void Note(IList<PimWarning> notes, PimWarningCode code, string message) => notes.Add(new PimWarning(code, null, message));
}
