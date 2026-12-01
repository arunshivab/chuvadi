using System;
using System.Collections.Generic;
using Chuvadi.Pim.Internal;

namespace Chuvadi.Pim.Contacts;

/// <summary>How a property carries inline binary data.</summary>
internal enum BinaryForm { None, EncodingParameter, DataUri }

/// <summary>
/// One vCard property (one content line), exactly as read. <see cref="VCard.Properties"/> is the source of truth;
/// the typed views on <see cref="VCard"/> read from it.
///
/// <para>Three forms of the value: <see cref="RawValue"/> is the text in the file (before quoted-printable,
/// charset and escapes); <see cref="EscapedValue"/> is the decoded text with its escapes still in (what is written
/// back); <see cref="Value"/> and <see cref="Components"/> have the escapes removed.</para>
/// </summary>
public sealed class VCardProperty
{
    /// <summary>A text property; <paramref name="value"/> is plain text (it is escaped when written).</summary>
    public VCardProperty(string name, string value)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Parameters = new List<VCardParameter>();
        Dialect = Dialect.VCard40;
        EscapedValue = TextCodec.Escape(value ?? throw new ArgumentNullException(nameof(value)), Dialect);
    }

    internal VCardProperty(string name, Dialect dialect)
    {
        Name = name;
        Parameters = new List<VCardParameter>();
        Dialect = dialect;
        EscapedValue = string.Empty;
    }

    /// <summary>A structured property (N, ADR, ORG …): components separated by ';', values inside one by ','.</summary>
    public static VCardProperty FromComponents(string name, IEnumerable<IEnumerable<string>> components)
    {
        var p = new VCardProperty(name, Dialect.VCard40);
        p.SetComponents(components);
        return p;
    }

    /// <summary>An inline binary property (PHOTO, LOGO, SOUND, KEY). <paramref name="mediaType"/> such as "image/jpeg".</summary>
    public static VCardProperty FromBinary(string name, ReadOnlySpan<byte> data, string mediaType)
    {
        var p = new VCardProperty(name, Dialect.VCard40)
        {
            Binary = data.ToArray(),
            MediaType = mediaType ?? throw new ArgumentNullException(nameof(mediaType)),
            Form = BinaryForm.DataUri,
        };
        p.EscapedValue = "data:" + mediaType + ";base64," + Convert.ToBase64String(data);
        return p;
    }

    internal Dialect Dialect { get; set; }
    internal BinaryForm Form { get; set; }

    /// <summary>Apple's "item1." style group, or null.</summary>
    public string? Group { get; set; }

    /// <summary>The property name as written (case kept), e.g. "EMAIL", "X-ABLabel".</summary>
    public string Name { get; set; }

    /// <summary>The parameters, in order.</summary>
    public IList<VCardParameter> Parameters { get; }

    /// <summary>
    /// The value as it was in the file, after unfolding and before any decoding (quoted-printable, charset, escapes).
    /// For a malformed line, the whole line. Null for a property not read from a file.
    /// </summary>
    public string? RawValue { get; internal set; }

    /// <summary>
    /// The value text with its escapes still in (quoted-printable and charset already decoded). This is what the writer
    /// writes back, so a property the model does not know keeps its exact form. For inline binary, the base64 text (or
    /// the whole data: URI).
    /// </summary>
    public string EscapedValue
    {
        get => _escaped;
        set
        {
            _escaped = value ?? throw new ArgumentNullException(nameof(value));
            _components = null;
        }
    }
    private string _escaped = string.Empty;
    private IReadOnlyList<IReadOnlyList<string>>? _components;

    /// <summary>The value with escapes removed (an escaped newline becomes "\n"). Setting it escapes the text.</summary>
    public string Value
    {
        get => TextCodec.Unescape(_escaped, Dialect);
        set
        {
            Dialect = Dialect == Dialect.VCard21 ? Dialect.VCard30 : Dialect;
            EscapedValue = TextCodec.Escape(value ?? throw new ArgumentNullException(nameof(value)), Dialect);
            ClearBinary();
        }
    }

    /// <summary>
    /// The value split on unescaped ';' into components and each on unescaped ',' into values (',' is not a separator
    /// in vCard 2.1), with escapes removed. A value with no separators is one component holding one value.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Components => _components ??= TextCodec.Split(_escaped, Dialect);

    /// <summary>Sets the value from components (each a list of values); separators and escapes are added.</summary>
    public void SetComponents(IEnumerable<IEnumerable<string>> components)
    {
        if (components is null) throw new ArgumentNullException(nameof(components));
        Dialect = Dialect == Dialect.VCard21 ? Dialect.VCard30 : Dialect;
        EscapedValue = TextCodec.Join(components, Dialect);
        ClearBinary();
    }

    /// <summary>Decoded inline binary data (base64 or a base64 data: URI), or null. Null too when <see cref="DataOmitted"/>.</summary>
    public ReadOnlyMemory<byte>? Binary { get; private set; }

    /// <summary>The media type of inline binary data as written ("JPEG" in 2.1/3.0 TYPE, "image/jpeg" in a data: URI), or null.</summary>
    public string? MediaType { get; private set; }

    /// <summary>True when the inline binary data was larger than <c>MaxBinaryBytes</c> and was not decoded (its text is kept).</summary>
    public bool DataOmitted { get; internal set; }

    /// <summary>True when the line had no colon (or an unterminated quote); <see cref="RawValue"/> then holds the whole line.</summary>
    public bool IsMalformed { get; internal set; }

    /// <summary>One-based line in the file, or null for a property not read from a file.</summary>
    public int? LineNumber { get; internal set; }

    /// <summary>A vCard nested inside this property (vCard 2.1 AGENT written as lines), or null.</summary>
    public VCard? EmbeddedCard { get; set; }

    /// <summary>True when the property carries inline binary data (decoded or omitted).</summary>
    public bool IsInlineBinary => Form != BinaryForm.None;

    /// <summary>
    /// Every value of the parameters named <paramref name="name"/> (case-insensitive), in order; values written as one
    /// quoted list ("work,voice") are split on ','. For TYPE, vCard 2.1 bare tokens are included (but not the
    /// transfer-encoding tokens QUOTED-PRINTABLE, BASE64, 7BIT, 8BIT).
    /// </summary>
    public IReadOnlyList<string> GetParameterValues(string name)
    {
        var result = new List<string>();
        bool isType = string.Equals(name, "TYPE", StringComparison.OrdinalIgnoreCase);
        foreach (VCardParameter p in Parameters)
        {
            if (p.IsBare)
            {
                if (isType && !IsTransferToken(p.Name)) result.Add(p.Name);
                continue;
            }
            if (!ContentLine.NameMatch(p.Name, name)) continue;
            foreach (string v in p.Values)
            {
                if (v.Contains(','))
                    foreach (string part in v.Split(',')) result.Add(part);
                else result.Add(v);
            }
        }
        return result;
    }

    /// <summary>The first value of the parameter named <paramref name="name"/>, or null.</summary>
    public string? GetParameter(string name)
    {
        IReadOnlyList<string> v = GetParameterValues(name);
        return v.Count > 0 ? v[0] : null;
    }

    /// <summary>TYPE values (see <see cref="GetParameterValues"/>), as written.</summary>
    public IReadOnlyList<string> Types => GetParameterValues("TYPE");

    internal static bool IsTransferToken(string token)
    {
        string s = token.Trim();
        return s.Equals("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase) || s.Equals("BASE64", StringComparison.OrdinalIgnoreCase)
        || s.Equals("7BIT", StringComparison.OrdinalIgnoreCase) || s.Equals("8BIT", StringComparison.OrdinalIgnoreCase);
    }

    internal void SetBinary(byte[]? data, string? mediaType, BinaryForm form)
    {
        Binary = data is null ? (ReadOnlyMemory<byte>?)null : data; // a null array would otherwise become empty memory
        MediaType = mediaType;
        Form = form;
    }

    private void ClearBinary()
    {
        Binary = null;
        MediaType = null;
        Form = BinaryForm.None;
        DataOmitted = false;
    }

    internal bool NameIs(string name) => ContentLine.NameMatch(Name, name);

    public override string ToString() => (Group is null ? "" : Group + ".") + Name + ":" + _escaped;
}
