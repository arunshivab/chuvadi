# Chuvadi.Structured guide (0.2.0)

Safe one-call readers for untrusted XML and JSON, and typed readers for the two machine reports mail domains receive.
Pure BCL. It uses Chuvadi.Zip for zip input.

```csharp
using Chuvadi.Structured;
using Chuvadi.Structured.Reports;

XDocument xml = StructuredReader.ReadXml(bytes);                 // plain, .gz or single-file .zip
using JsonDocument json = StructuredReader.ReadJson(bytes);

DmarcAggregateReport dmarc = MailReports.ReadDmarcAggregate(attachment);
foreach (DmarcRecord r in dmarc.Records)
    Console.WriteLine($"{r.SourceIp} x{r.Count}: {r.Disposition} dkim={r.DkimAligned} spf={r.SpfAligned}");

TlsReport tls = MailReports.ReadTlsReport(attachment);
```

## What always applies
- **XML:**
  - No DTD: a DOCTYPE is refused. No entities beyond the five predefined ones and character references. No resolver,
    so nothing is fetched.
  - The library decodes the bytes itself, strictly: the BOM, then the UTF-16/UTF-32 byte pattern, then the
    declaration (WHATWG labels through the shared detector), then UTF-8. A BOM that disagrees with the declaration is
    refused.
- **JSON:**
  - UTF-8 only: a UTF-8 BOM is skipped, and UTF-16 or UTF-32 is refused (RFC 8259 §8.1).
  - No comments and no trailing commas.
  - Duplicate names are kept, and numbers keep their exact text.
- **Bad bytes** are refused with their byte offset, never replaced (D-427 Q19).
- **Compressed input:** gzip (concatenated members too) and zip are recognised by their first bytes and decompressed
  in memory. A zip must hold exactly one file, and an encrypted one is refused.
- **Data:** the `XDocument` keeps everything as written (whitespace, comments, CDATA, processing instructions,
  namespace declarations). The report models give values exactly as written, with parsed numbers and times next to
  them.

## What the report models do not show (0.2.0, D-507)
- `DmarcAggregateReport.Warnings` and `TlsReport.Warnings` list, in document order, everything the typed model does not
  show as written, each with a path:
  - `NotModelled`: an element, attribute, text or member the model does not read (DMARC 2.0's `extensions` among them);
  - `Duplicate`: an element or member the model reads once, given again. The first is used, for both reports;
  - `ValueNotParsed`: a number or time that does not parse, or a JSON value of the wrong kind. The typed value is null.
- Paths: DMARC uses local names from the root, with `[n]` where a name occurs more than once among siblings
  (`/feedback/record[3]/row/count`), `/@name` for an attribute and `/text()` for text. TLS-RPT uses RFC 6901 JSON
  Pointers (`/policies/0/summary`), with `#n` for the n-th occurrence of a duplicate member.
- At most 1,000 warnings are listed; `WarningsNotRecorded` counts the rest.
- Nothing is lost: `DmarcAggregateReport.Document` and `TlsReport.Json` (new in 0.2.0; a cloned element that needs no
  disposing) hold the whole report as read.
- `StructuredReader.ReadXml` returns an `XDocument`, which keeps the XML's content but not its byte form: the order of
  attributes and the content of comments, CDATA and processing instructions are kept, but quote characters, the
  spacing inside tags and the choice of `&lt;` or a character reference are not (that is how XDocument works).

## Limits (`StructuredReadLimits`, on by default)

| Limit | Default |
|---|---|
| `MaxInputBytes` | 16 MiB |
| `MaxDecompressedBytes` | 64 MiB |
| `MaxCompressionRatio` | 200 : 1, from 1 MiB produced |
| `MaxDepth` | 64 |
| `MaxNodes` | 1,000,000 |
| `MaxStringChars` | 4 Mi characters |

`StructuredReadLimits.ForTrustedInput()` turns them all off; the always-on rules still apply.

## Errors
- `StructuredFormatException` (an `IOException`) carries `LineNumber` and `LinePosition` when they are known, and the
  lower-level exception as `InnerException`.
- `StructuredLimitExceededException` (`LimitName`, `Limit`, `Actual`) derives from it.
- `OperationCanceledException` when the token is cancelled.
- Nothing else is thrown, for any input.

## Speed (one machine)
A 20,000-record DMARC report (6.4 MiB) reads in 0.26 s. 100,000-deep XML reads in about 50 ms with
`ForTrustedInput()`.
