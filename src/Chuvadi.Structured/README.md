# Chuvadi.Structured

Pure-BCL safe readers for untrusted XML and JSON, plus typed DMARC aggregate and SMTP TLS (TLS-RPT) reports.
No NuGet dependencies (it uses Chuvadi.Zip for zip input).

```csharp
using Chuvadi.Structured;
using Chuvadi.Structured.Reports;

XDocument xml = StructuredReader.ReadXml(bytes);            // limits on by default
using JsonDocument json = StructuredReader.ReadJson(bytes);

DmarcAggregateReport dmarc = MailReports.ReadDmarcAggregate(attachmentBytes);   // .xml, .xml.gz or .zip
TlsReport tls = MailReports.ReadTlsReport(attachmentBytes);                    // .json or .json.gz
```

- **Always on:** no DTD, no entities, nothing fetched, strict encodings (bad bytes are refused), nothing written to disk.
- **Limits on by default** (`StructuredReadLimits`): input 16 MiB, decompressed 64 MiB, ratio 200:1, depth 64,
  1,000,000 nodes, 4 Mi characters per string. `StructuredReadLimits.ForTrustedInput()` turns them off.
- **Errors:** `StructuredFormatException`, and `StructuredLimitExceededException` for a limit.
- Trimmable and NativeAOT-safe; `CancellationToken` on every call.

See `docs/Chuvadi.Structured/GUIDE.md`.
