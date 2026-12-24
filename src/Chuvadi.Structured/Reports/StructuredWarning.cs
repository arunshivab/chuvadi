namespace Chuvadi.Structured.Reports;

/// <summary>What a <see cref="StructuredWarning"/> is about.</summary>
public enum StructuredWarningCode
{
    /// <summary>
    /// An element, attribute, text or member that the typed model does not read. Nothing is lost: it is in the whole
    /// report as read (<see cref="DmarcAggregateReport.Document"/>, <see cref="TlsReport.Json"/>).
    /// </summary>
    NotModelled,
    /// <summary>
    /// An element or member that the model reads once is given more than once. The first is used; the later ones are in
    /// the whole report as read.
    /// </summary>
    Duplicate,
    /// <summary>
    /// A value that should be a number, a time, a string, an object or a list could not be read as one. The typed value
    /// is null (or the entry is not in the typed list); the text is kept where the model offers it and in the whole
    /// report as read.
    /// </summary>
    ValueNotParsed,
}

/// <summary>
/// Something in a report that the typed model does not show as written (D-507). Reported instead of being hidden.
/// </summary>
public sealed class StructuredWarning
{
    public StructuredWarning(StructuredWarningCode code, string path, string message)
    {
        Code = code;
        Path = path;
        Message = message;
    }

    /// <summary>What kind of problem.</summary>
    public StructuredWarningCode Code { get; }

    /// <summary>
    /// Where it is. DMARC (XML): local names from the root, 1-based, with an index where an element's name occurs more
    /// than once among its siblings, e.g. <c>/feedback/record[3]/row/count</c>; an attribute ends in <c>/@name</c>,
    /// text in <c>/text()</c>. TLS-RPT (JSON): an RFC 6901 JSON Pointer, e.g. <c>/policies/0/summary</c>; a later
    /// duplicate member ends in <c>#n</c>, its 1-based occurrence (a pointer alone cannot tell duplicates apart).
    /// </summary>
    public string Path { get; }

    /// <summary>A plain-English description.</summary>
    public string Message { get; }

    public override string ToString() => $"{Path}: {Code}: {Message}";
}
