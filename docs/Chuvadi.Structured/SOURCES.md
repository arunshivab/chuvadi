# Chuvadi.Structured: clean-room sources

- **XML:** XML 1.0 (Fifth Edition), including appendix F (encoding detection).
- **JSON:** RFC 8259.
- **gzip:** RFC 1952, through the BCL's `GZipStream`. Zip goes through Chuvadi.Zip.
- **DMARC aggregate reports:** RFC 7489 appendix C, and the dmarc-2.0 aggregate schema of the DMARCbis drafts.
- **SMTP TLS reports:** RFC 8460 section 4.
- **Warning paths (0.2.0):** RFC 6901 (JSON Pointer) for TLS-RPT; the XPath 1.0 abbreviated location-path form for
  DMARC.
- **Encoding labels:** the WHATWG Encoding Standard, through the shared detector (owner: the Markup chat).

No other implementation's source code was read.
