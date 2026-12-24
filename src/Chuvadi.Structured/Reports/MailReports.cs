using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Xml.Linq;

namespace Chuvadi.Structured.Reports;

/// <summary>
/// Typed readers for the two machine reports mail domains receive: DMARC aggregate reports (XML, usually .xml.gz or
/// .zip) and SMTP TLS reports (JSON, usually .json.gz). Both go through <see cref="StructuredReader"/>, so every safety
/// rule and every <see cref="StructuredReadLimits"/> limit applies. Input that is valid XML or JSON but not a report
/// of the expected kind throws <see cref="StructuredFormatException"/>.
/// </summary>
public static class MailReports
{
    /// <summary>Reads a DMARC aggregate report (root element <c>feedback</c>).</summary>
    public static DmarcAggregateReport ReadDmarcAggregate(ReadOnlySpan<byte> data, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
        => Dmarc(StructuredReader.ReadXml(data, limits, cancellationToken));

    /// <summary>Reads a DMARC aggregate report from a stream (left open).</summary>
    public static DmarcAggregateReport ReadDmarcAggregate(Stream input, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
        => Dmarc(StructuredReader.ReadXml(input, limits, cancellationToken));

    /// <summary>Reads an SMTP TLS report (a JSON object with a <c>policies</c> array).</summary>
    public static TlsReport ReadTlsReport(ReadOnlySpan<byte> data, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        using JsonDocument doc = StructuredReader.ReadJson(data, limits, cancellationToken);
        return Tls(doc);
    }

    /// <summary>Reads an SMTP TLS report from a stream (left open).</summary>
    public static TlsReport ReadTlsReport(Stream input, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        using JsonDocument doc = StructuredReader.ReadJson(input, limits, cancellationToken);
        return Tls(doc);
    }

    private static DmarcAggregateReport Dmarc(XDocument doc)
    {
        if (doc.Root is null || doc.Root.Name.LocalName != "feedback")
            throw new StructuredFormatException(
                $"Not a DMARC aggregate report: the root element is <{doc.Root?.Name.LocalName}>, not <feedback>.");
        return new DmarcAggregateReport(doc);
    }

    private static TlsReport Tls(JsonDocument doc)
    {
        JsonElement root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new StructuredFormatException("Not an SMTP TLS report: the JSON is not an object.");
        if (!TlsReport.First(root, "policies", out JsonElement p) || p.ValueKind != JsonValueKind.Array)
            throw new StructuredFormatException("Not an SMTP TLS report: there is no \"policies\" array.");
        return new TlsReport(root.Clone()); // D-507: the report keeps everything as read, after the document is disposed
    }
}
