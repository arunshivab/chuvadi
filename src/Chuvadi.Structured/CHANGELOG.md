# Changelog: Chuvadi.Structured

## 0.2.0 (2026-12-24)

The report models say what they do not show (D-505 self-inventory, D-507). New public members only.

- `DmarcAggregateReport.Warnings` and `TlsReport.Warnings`: `StructuredWarning` (`Code`, `Path`, `Message`) for every
  element, attribute, text or member the model does not read, every duplicate it reads once, and every number or time
  that does not parse; at most 1,000, then counted in `WarningsNotRecorded`. New: `StructuredWarning`,
  `StructuredWarningCode` (`NotModelled`, `Duplicate`, `ValueNotParsed`).
- `TlsReport.Json`: the whole report as read (a cloned `JsonElement`); 0.1.0 kept only the members it modelled.
- **Changed output:** a TLS-RPT member given more than once is now read from its first occurrence, as DMARC elements
  are; 0.1.0's TLS model took the last (System.Text.Json's lookup). The later one is warned and is in `Json`.

## 0.1.0 (2026-12-08)

First release (D-427, D-428).

- `StructuredReader.ReadXml` and `ReadJson` (span or stream): one-call safe readers for untrusted XML and JSON.
  - XML: no DTD (refused), no entities, no resolver; the bytes are decoded strictly by the library (BOM, the
    UTF-16/UTF-32 byte pattern, the declaration, then UTF-8) and given to XmlReader as text, so no process-wide
    encoding provider is registered; a byte-order mark that disagrees with the declaration is refused. The
    result is an `XDocument` that keeps everything as written (whitespace, comments, CDATA, processing
    instructions, namespace declarations).
  - JSON: UTF-8 only (a UTF-8 BOM is skipped, UTF-16/UTF-32 refused, RFC 8259 section 8.1), no comments, no
    trailing commas, duplicate names kept; the result is a `JsonDocument` whose numbers keep their exact text.
  - Invalid bytes are refused with their byte offset, never replaced (D-427 Q19).
  - gzip (concatenated members too) and single-file zip input are recognised by their first bytes and
    decompressed in memory under the limits (zip through Chuvadi.Zip).
- `StructuredReadLimits`, on by default: `MaxInputBytes` 16 MiB, `MaxDecompressedBytes` 64 MiB,
  `MaxCompressionRatio` 200 (from 1 MiB produced), `MaxDepth` 64, `MaxNodes` 1,000,000,
  `MaxStringChars` 4 Mi; `ForTrustedInput()` turns them all off.
- `MailReports.ReadDmarcAggregate` (RFC 7489 appendix C and the dmarc-2.0 namespace) and `ReadTlsReport`
  (RFC 8460): typed models whose values are exactly as written, with parsed numbers and times next to them.
- Errors: `StructuredFormatException` (an `IOException`, with line and position when known, the lower-level
  exception as `InnerException`) and its subclass `StructuredLimitExceededException` (`LimitName`, `Limit`,
  `Actual`). Nothing else is thrown for any input (mutation-fuzz tested).
- No recursion: 100,000-deep XML or JSON reads on a 256 KB thread with `ForTrustedInput()`.
