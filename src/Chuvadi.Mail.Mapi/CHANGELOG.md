# Chuvadi.Mail.Mapi - Changelog

## 0.2.0 (2026-12-24)

No silent drops (D-505, approved D-507): whatever a file holds that the model has no slot for is now reported, and stays
reachable. No value changes, except the six character control words in D4 below. Every addition is new API; nothing in
0.1.0's API changes.

- **A warnings channel.** `MapiWarning` (`Code`, `Path`, `Offset`, `Detail`) and `MapiWarningCode`.
  - `MapiMessage.Warnings`: what the container held but the model doesn't, found while opening, for the message, its
    recipients and its attachments (a nested message has its own list).
  - New overloads `GetRtfBody(out warnings)`, `GetHtmlFromRtf(out warnings)` and `GetTextFromRtf(out warnings)`: what the
    RTF held that the result doesn't. The existing signatures are unchanged.
  - Warnings never throw and never change a value.
- **.msg structure.**
  - Streams and storages no property entry names are reported (`UnreferencedEntry`) and listed by the new
    `MapiMessage.GetStorageEntries()`. In the test corpus this finds Outlook's own `Olk10SideProps_0001` stream.
  - The property-stream header's counts and next ids are exposed (`StoredRecipientCount`, `StoredAttachmentCount`,
    `StoredNextRecipientId`, `StoredNextAttachmentId`); a count that differs from the storages found is reported
    (`CountMismatch`).
  - PtypObject properties other than an attachment's data are reported (`ObjectStorageProperty`) and listed by the new
    `MapiProperty.GetObjectStorageEntries()`.
  - Non-zero reserved bytes are counted in the new `MapiMessage.NonZeroReservedCount` (headers plus property
    entries; null for TNEF). Real writers fill them routinely, so it's a count, not a warning (D-518).
  - A property id that appears more than once in one object is reported (`DuplicateProperty`), for TNEF too.
- **TNEF.** `MapiMessage.TrailingDataOffset` says where unread trailing bytes start (`TnefTrailingData`); non-zero
  padding (`NonZeroPadding`), an old-style date or attFrom that can't be read (`LegacyValueUnreadable`) and the approved
  old-style class mapping (`LegacyClassMapped`) are reported. The old-style "on behalf of" attributes attOwner and
  attSentFor stay raw (Arun's decision, D-529: [MS-OXTNEF] defines them as meeting attributes); when one is present and
  `SentRepresenting` is null, `LegacyAttributeNotMapped` says so.
- **RTF.**
  - Bytes after the compressed RTF's COMPSIZE are reported (`CompressedRtfTrailingBytes`).
  - From the HTML and text conversion: pictures, objects and `\bin` data outside `\htmlrtf`; field instructions, with
    their exact text (a hyperlink's target); destinations holding readable text (annotations, headers and footers,
    index and table-of-contents entries, list-number text); page, section, column, cell and row breaks; skipped
    `\*\mhtmltag` groups; bytes that became U+FFFD; lone surrogates that became U+FFFD in UTF-8; text in a font whose
    `\fcharset` names no code page; a truncated RTF; bytes after the outermost group.
  - **D4, a value change:** `\zwj`, `\zwnj`, `\zwbo`, `\zwnbo`, `\ltrmark` and `\rtlmark` now become U+200D,
    U+200C, U+200B, U+FEFF, U+200E and U+200F (RTF 1.9.1). They were dropped; the joiners matter for Malayalam, Tamil and
    other Indic text.
- **From Auditor 2's stage-5 audit (D-511):**
  - `MapiFileNameWarnings.PaddedName`: a run of 8 or more blanks (spaces, other Unicode spaces, zero-width characters)
    right before the last dot, as in "invoice.pdf" + 60 spaces + ".exe". From D-523 also a run further left when the
    text before it already ends in an extension ("invoice.pdf" + 60 spaces + "a.exe"), and the Braille blank, the soft
    hyphen and the other invisible characters count as blanks.
  - `MapiFileNameWarnings.DisplayNameDiffers`: PidTagDisplayName ends in a different real extension than the file name.
    A display name with no extension is flagged only when the file is one Windows runs or installs ("invoice" over
    "invoice.exe", D-518), so the subject Outlook shows for an attached message is not flagged.
  - `TypedValueOutOfRange`: a stored Importance, Sensitivity, NativeBody, recipient type or attachment method that the
    typed member can't represent.
  - Old-style TNEF attPriority outside 1-3 (or shorter than 2 bytes) and an empty attMessageStatus are reported
    (`LegacyValueUnreadable`), like the other old-style values (D-514; found by an invariant test: a typed value that
    reads null or Unknown always comes with a warning).
  - `DisplayBcc` is exactly as stored, as `DisplayTo` and `DisplayCc` now are (below).
  - `MapiAddress.ToString()` prefers the SMTP address also when there's no display name. An Exchange sender's
    EmailAddress is an X.500 DN; `EmailAddress` itself is unchanged.
- **Behaviour change (D-518, Q3; Arun's never-alter rule):** typed text members are exactly as stored. In 0.1.0
  `DisplayTo` and `DisplayCc` dropped one trailing NUL (D-437); they now keep it, as every typed text member does
  (MessageClass, Subject, addresses, attachment names and so on), and each one that ends in U+0000 gives a
  `TypedValueTrailingNul` warning naming the member. Code that compares `DisplayTo` or `MessageClass` with a literal
  should allow for the NUL: in the test corpus most Outlook files store DisplayTo with one.
- **From the independent r4 check (D-523):** text in an ignorable RTF destination the reader doesn't know, `\*\ud`
  (the Unicode copy of `\upr` text) included, is reported as `TextDestinationOmitted`; `\chdate`, `\chtime`,
  `\chpgn`, `\sectnum` and the like are reported as the new `DynamicValueOmitted`. The output text is unchanged.
- **Tests:** the six tests that asserted a drop as correct now assert that it is kept or warned. Every new or changed
  test fails on 0.1.0 with the new API stubbed to do nothing. The POI corpus test pins each real file's
  warnings and header counts.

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
