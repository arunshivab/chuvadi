using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Xml.Linq;
using Chuvadi.Structured.Internal;

namespace Chuvadi.Structured;

/// <summary>
/// One-call safe readers for untrusted XML and JSON.
///
/// <para><b>Always on:</b> no DTD (a document type declaration is refused), no entity expansion, no external
/// resources (no resolver, nothing is fetched), strict encodings (an invalid byte is refused, never replaced), no
/// comments or trailing commas in JSON, and nothing is written to disk.</para>
///
/// <para><b>Limits</b> (<see cref="StructuredReadLimits"/>, on by default): input and decompressed size, compression
/// ratio, depth, nodes and string length. Pass <see cref="StructuredReadLimits.ForTrustedInput"/> only for trusted
/// input.</para>
///
/// <para><b>Compressed input:</b> gzip (.gz) and zip archives that hold exactly one file are recognised by their
/// first bytes and decompressed in memory under the limits. Plain XML or JSON is read as it is.</para>
///
/// <para><b>Errors:</b> <see cref="StructuredFormatException"/> for anything malformed or not allowed,
/// <see cref="StructuredLimitExceededException"/> (a subclass) for a limit, <see cref="OperationCanceledException"/>
/// when the token is cancelled. Nothing else is thrown for any input.</para>
/// </summary>
public static class StructuredReader
{
    /// <summary>Reads XML into an <see cref="XDocument"/> that keeps everything as written (whitespace, comments, CDATA).</summary>
    public static XDocument ReadXml(ReadOnlySpan<byte> data, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new StructuredReadLimits();
        Payload.CheckInputSize(data.Length, limits);
        return ReadXmlCore(data.ToArray(), limits, cancellationToken);
    }

    /// <summary>Reads XML from a stream (read to its end, under <see cref="StructuredReadLimits.MaxInputBytes"/>). The stream is left open.</summary>
    public static XDocument ReadXml(Stream input, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new StructuredReadLimits();
        return ReadXmlCore(Payload.ReadStream(input, limits, cancellationToken), limits, cancellationToken);
    }

    /// <summary>
    /// Reads JSON into a <see cref="JsonDocument"/> (the caller disposes it). Duplicate property names are kept as
    /// written; numbers keep their exact text (<see cref="JsonElement.GetRawText"/>).
    /// </summary>
    public static JsonDocument ReadJson(ReadOnlySpan<byte> data, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new StructuredReadLimits();
        Payload.CheckInputSize(data.Length, limits);
        return ReadJsonCore(data.ToArray(), limits, cancellationToken);
    }

    /// <summary>Reads JSON from a stream (read to its end, under <see cref="StructuredReadLimits.MaxInputBytes"/>). The stream is left open.</summary>
    public static JsonDocument ReadJson(Stream input, StructuredReadLimits? limits = null, CancellationToken cancellationToken = default)
    {
        limits ??= new StructuredReadLimits();
        return ReadJsonCore(Payload.ReadStream(input, limits, cancellationToken), limits, cancellationToken);
    }

    internal static XDocument ReadXmlCore(byte[] input, StructuredReadLimits limits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        byte[] payload = Payload.Unwrap(input, limits, ct, out _);
        string text = XmlTextDecoding.Decode(payload);
        return XmlTreeBuilder.Build(text, limits, ct);
    }

    internal static JsonDocument ReadJsonCore(byte[] input, StructuredReadLimits limits, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        byte[] payload = Payload.Unwrap(input, limits, ct, out _);
        ReadOnlyMemory<byte> json = JsonCheck.Prepare(payload);
        JsonCheck.Precheck(json.Span, limits, ct);
        try
        {
            return JsonDocument.Parse(json, JsonCheck.DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new StructuredFormatException("The JSON is not well-formed: " + ex.Message, ex);
        }
    }
}
