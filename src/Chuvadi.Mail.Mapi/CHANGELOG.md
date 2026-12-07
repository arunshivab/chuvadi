# Chuvadi.Mail.Mapi - Changelog

## 0.1.0 (2026-12-08)

First release. A read-only reader for stored mail messages, written for this library from the published specifications ([SOURCES.md](../../docs/Chuvadi.Mail.Mapi/SOURCES.md)), pure BCL.

- **Formats:** Outlook item files (.msg, .oft; [MS-OXMSG]) and TNEF streams (winmail.dat; [MS-OXTNEF]), detected from the bytes. `MapiMessage.Open(byte[] | ReadOnlyMemory<byte> | Stream | path)`, `IsMsg`, `IsTnef`.
- **Message:** class, subject (with prefix and normalised subject), sender and sent-on-behalf-of, To/Cc/Bcc display strings and the recipient table, sent/received/created/modified times, Internet message id, In-Reply-To, transport headers, importance, sensitivity, flags, security kind (S/MIME signed or encrypted, rights-protected).
- **Bodies:** plain text; HTML exactly as stored with a code-page hint (never sanitised: the caller sanitises); RTF from compressed RTF ([MS-OXRTFCP]: LZFu and MELA, CRC checked).
- **HTML and text from RTF** ([MS-OXRTFEX]): `GetHtmlFromRtf()` recovers the HTML an RTF body encapsulates (`\fromhtml1`) as UTF-8 bytes with `CodePage` 65001; `GetTextFromRtf()` recovers the plain text of an RTF body made from text (`\fromtext`). Characters are decoded with the code pages the RTF names (`\ansicpg`, the font table's `\fcharset` and `\cpg`, `\uN`); text inside `\htmltag` uses the default code page as the spec says. Read with the shared RTF tokenizer, under `MaxRtfGroupDepth` and `MaxRtfTokens`.
- **Attachments:** by value, embedded messages (nested, opened on request, depth-limited), OLE objects (their storages and streams), references (path only, never opened); data read only when asked for; file names exactly as stored, with `MapiFileNameWarnings`.
- **Properties:** every stored property, named properties included, with exact raw bytes and typed values (`MapiValueWarnings` reports code-page fallbacks, replaced bytes, odd lengths, stored NULs and out-of-range times).
- **TNEF:** every attribute exactly as stored (`TnefAttributes`, `TnefKey`, `HasTrailingData`); encapsulated properties take precedence over old-style attributes for typed members; `MapiReaderOptions.TnefMimeCodePage` passes the outer MIME part's charset, which [MS-OXTNEF] 2.3.3.2 puts first for 8-bit strings.
- **Real writers' .msg quirks** (D-437, found with Apache POI's test files): an 8-bit string whose entry gives the stream's own size and whose stream stores the NUL is read exactly as stored and flagged `TrailingNull` (any other size disagreement is still refused, now with a message giving the expected size); the typed `DisplayTo` and `DisplayCc` drop one trailing NUL, which most writers store, while their properties keep it, flagged.
- **Safety:** limits for untrusted input on by default (`MapiReaderOptions`), `ForTrustedInput()` to opt out; `MapiFormatException`, `MapiLimitExceededException`, `MapiIntegrityException`, `MapiUnsupportedException`; cancellation everywhere; no network, no disk writes.
- **Platforms:** trimming and NativeAOT safe (`IsTrimmable`, `IsAotCompatible`).
- **Tests:** unit and hostile-input tests, spec-derived fixtures, Apache POI's 41 test .msg files when present (`CHUVADI_POI_TEST_DATA`; test-only, never committed), and a seeded mutation fuzzer over .msg, TNEF, compressed RTF and RTF de-encapsulation. The [MS-OXRTFEX] 3.1 example is a fixture.
