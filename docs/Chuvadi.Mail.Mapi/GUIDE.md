# Chuvadi.Mail.Mapi guide

Namespace `Chuvadi.Mail.Mapi`. Everything below is public API. The library only reads; it never writes a message, opens a link, follows a reference or touches the disk (except to read a path you pass to `Open`).

## Opening

| Input | Call | Notes |
|---|---|---|
| Bytes | `MapiMessage.Open(byte[] or ReadOnlyMemory<byte>, MapiReaderOptions?, ct)` | Read in place; don't change the bytes while the message is open |
| Stream | `MapiMessage.Open(Stream, MapiReaderOptions?, ct)` | Read from the current position. A seekable stream holding a .msg is read in place as values are asked for: keep it open and unchanged until the message is disposed (the message does not dispose it). TNEF, and any non-seekable stream, is read into memory once, up to `MaxInputBytes` |
| File | `MapiMessage.Open(string path, MapiReaderOptions?, ct)` | Opened read-only, shared for reading; a .msg stays open until the message is disposed |
| Sniff | `MapiMessage.IsTnef(firstBytes)`, `MapiMessage.IsMsg(data)` | `IsMsg` reads the compound-file structure (with the default limits) to check for `__properties_version1.0` |

The format is detected from the bytes (`Format` says which: `MapiFileFormat.Msg` or `Tnef`). A compound file that isn't a message (a .doc or .xls) throws `MapiFormatException` saying so.

Dispose the message when done; that also disposes every message opened from its attachments.

## The message

| Member | Source |
|---|---|
| `MessageClass`, `Subject`, `SubjectPrefix`, `NormalizedSubject` | PidTagMessageClass, PidTagSubject, ... |
| `From`, `SentRepresenting` (`MapiAddress`: `DisplayName`, `AddressType`, `EmailAddress`, `SmtpAddress`) | PidTagSender*, PidTagSentRepresenting* |
| `DisplayTo`, `DisplayCc`, `DisplayBcc` | the stored display strings, exactly as stored. Most .msg writers store them with their terminating NUL; it is kept, and `Warnings` reports it (`TypedValueTrailingNul`) |
| `Recipients` (`Type` To / Cc / Bcc / Originator / Unknown, `Address`, `Properties`) | the recipient table |
| `SentTime`, `ReceivedTime`, `CreationTime`, `LastModificationTime` | PtypTime values as UTC `DateTimeOffset` |
| `InternetMessageId`, `InReplyTo`, `TransportMessageHeaders` | as stored; the headers are the raw RFC 5322 block |
| `Importance`, `Sensitivity`, `Flags` | an unknown stored number reads as null; it stays in `Properties` |
| `Security` | `SmimeSigned`, `SmimeEncrypted` or `RightsManaged`, from the message class. Such content is an ordinary attachment (smime.p7m, message.rpmsg); it is not decoded or verified |
| `Body` | which bodies exist (`HasText`, `HasHtml`, `HasRtf`, `NativeBody`, `RtfInSync`), without reading them |
| `Properties` | every stored property |
| `TnefAttributes`, `TnefKey`, `HasTrailingData` | TNEF only: every attribute exactly as stored |

**Exactly as stored.** Strings keep every character: double and trailing spaces, embedded NULs, even lone surrogates. Nothing is trimmed, normalised or corrected, and that includes a writer's trailing NUL: a typed text member that ends in one keeps it, and `Warnings` says so (`TypedValueTrailingNul`), so compare `MessageClass` and the like with that in mind. Only a terminator the format itself defines (TNEF's, and the extra byte of a .msg PtypString8 entry's size) is not part of a value. Times are converted exactly; Outlook's "no date" value (4501-01-01) is returned as it is, so show it as "none" yourself.

**Where a TNEF stream has both** an old-style attribute (attSubject) and a property (PidTagSubject), the property wins for the typed member; the attribute stays readable in `TnefAttributes`. For old-style class names ([MS-OXTNEF] 2.3.3.4), `MessageClass` gives the newer name the spec requires ("IPM.Microsoft Mail.Note" reads as "IPM.Note"); the attribute keeps the stored text. TNEF's old-style dates carry no time zone and are read as UTC.

## Bodies

| Call | Returns |
|---|---|
| `GetTextBody(ct)` | the plain-text body, or null |
| `GetHtmlBody(ct)` | `MapiHtmlBody` (`Bytes` exactly as stored, `CodePage` hint from PidTagInternetCodepage, 1200 for an HTML body stored as a Unicode string), or null |
| `GetRtfBody(ct)` | the RTF bytes (PidTagRtfCompressed decompressed), or null |
| `GetHtmlFromRtf(ct)` | the HTML encapsulated in the RTF body ([MS-OXRTFEX], an RTF body marked `\fromhtml1`) as `MapiHtmlBody` with UTF-8 `Bytes` (no byte-order mark) and `CodePage` 65001; null if there is no RTF body or it doesn't encapsulate HTML |
| `GetTextFromRtf(ct)` | the original plain text of an RTF body made from text (`\fromtext`), or null |
| `FindAttachmentByContentId(cid)` | the attachment a "cid:" reference in the HTML points to |

**When there is no HTML body,** Outlook has often kept the HTML only inside the RTF body: `GetHtmlBody() ?? GetHtmlFromRtf()` covers both. The HTML from RTF is decoded with the code pages the RTF itself names (`\ansicpg`, the font table's `\fcharset` and `\cpg`, `\uN` escapes; HTML tag text in the default code page, as [MS-OXRTFEX] 2.2.3.2 says) and returned as UTF-8, so a `<meta charset>` left inside it may now be wrong: decode it as UTF-8 (code page 65001), not by the meta tag. Nothing is cleaned up or reformatted; a lone surrogate from a `\uN` escape, which UTF-8 can't hold, becomes U+FFFD. Bytes the RTF's code page can't decode also become U+FFFD.

**Sanitise the HTML body before showing it.** It can hold scripts, event handlers, forms and remote images. With Chuvadi.Markup: `HtmlSanitizer.Sanitize(body.Bytes.ToArray(), encodingFromCodePage)`; Markup then also honours the document's own `<meta charset>`.

## Attachments

| Member | Meaning |
|---|---|
| `Kind` | `ByValue`, `EmbeddedMessage`, `OleStorage`, `ByReference`, `None`, `Unknown` |
| `FileName`, `ShortFileName`, `DisplayName`, `Extension`, `MimeType`, `ContentId`, `ContentLocation` | as stored; the MIME type is never guessed |
| `FileNameWarnings` | flags: `PathSeparator`, `DotDotSegment`, `Rooted`, `ControlCharacter`, `BidiControl`, `WindowsDeviceName`, `TrailingDotOrSpace`, `WindowsInvalidCharacter`, `PaddedName` (8 or more blanks hiding the real extension), `DisplayNameDiffers` (the display name ends in another real extension, or has none while the file is one Windows runs or installs, such as .exe, .scr, .msi, .js or .lnk), `LongAndShortNameDiffer`, `ExtensionDiffersFromMimeType`, `Empty` |
| `ReferencePath` | a by-reference attachment's stored path or URL; never opened |
| `DeclaredSize`, `DataLength` | what the file declares, and the length really stored |
| `ReadAllBytes(ct)`, `OpenRead(ct)`, `CopyTo(stream, ct)` | the data, exactly as stored |
| `OpenEmbeddedMessage(ct)` | an attached message, as a `MapiMessage` one level deeper |
| `GetOleStorageEntries(ct)` | an OLE object's storages and streams (`Path`, `Name`, `IsStorage`, `Size`, `ClassId`, `ReadAllBytes`) |
| `Properties`, `TnefAttributes` | every stored property; for TNEF every attribute |

**File names are never rewritten.** If you save an attachment, choose the file name yourself; use `FileNameWarnings` to tell the user what looks wrong. A name such as "report‮fdp.exe" displays as "reportexe.pdf": `BidiControl` flags it.

## Properties

`MapiPropertyBag` lists every property in stored order. `Find(id, type?)`, `FindNamed(propertySet, lid)`, `FindNamed(propertySet, name)` (exact, ordinal).

`MapiProperty`: `Tag`, `Id`, `Type` (an unknown type keeps its number), `Name` (named properties: `PropertySet` + `Lid` or `Name`), `Flags` (.msg), `IsMultiValued`, `GetRawBytes(ct)`, `GetRawElements(ct)`, `GetValue(ct)` and `GetValue(out MapiValueWarnings, ct)`.

`GetValue` gives `short`, `int`, `float`, `double` (also PtypFloatingTime, as stored), `decimal` (PtypCurrency), `uint` (PtypErrorCode), `bool`, `long`, `DateTimeOffset?` (PtypTime, UTC), `Guid`, `string`, `byte[]` (binary, object and unknown types), or an array of these.

`MapiValueWarnings` says what had to be decided: `CodePageFallback` (an 8-bit string decoded with `FallbackCodePage`), `InvalidBytesReplaced` (bytes that didn't decode show as U+FFFD), `OddByteCount`, `TrailingNull` (a NUL the format doesn't define as a terminator, kept), `TimeOutOfRange`. The exact bytes are always in `GetRawBytes`.

**A second size form for .msg 8-bit strings.** [MS-OXMSG] 2.4.2.2 gives a PtypString8 entry the stream's size plus 1 and puts no NUL in the stream. Some writers instead record the stream's own size and store the NUL in the stream. That form is accepted and read exactly as stored: the NUL stays in the value (and so in typed members such as `MessageClass` and `Subject`) and is flagged `TrailingNull`. Any other disagreement between an entry and its stream is still refused.

8-bit strings (PtypString8) use:
- **.msg:** PidTagMessageCodepage, then PidTagInternetCodepage, then `MapiReaderOptions.FallbackCodePage` (default 1252).
- **TNEF** ([MS-OXTNEF] 2.3.3.2): the outer MIME part's charset if you pass it as `MapiReaderOptions.TnefMimeCodePage` (a winmail.dat usually arrives as a MIME part with a charset), then attOemCodepage, then PidTagInternetCodepage, then `FallbackCodePage`.

A zero-length string stream in a .msg file reads as an empty string.

## Warnings: nothing is dropped silently

Everything a file holds is either in the model or reported, and what the model has no slot for stays reachable.

- **`MapiMessage.Warnings`** lists, for the message, its recipients and its attachments (a nested message has its own
  list), what was found while opening:

| Code | Meaning | Where the data is |
|---|---|---|
| `UnreferencedEntry` | .msg: a stream or storage no property entry names | `GetStorageEntries()` |
| `CountMismatch` | .msg: the header's recipient or attachment count differs from the storages found | `StoredRecipientCount`, `StoredAttachmentCount`; the storages found are the message's |
| `ObjectStorageProperty` | .msg: a PtypObject property that isn't an attachment's data | `MapiProperty.GetObjectStorageEntries()` |
| `DuplicateProperty` | a property id appears more than once in one object; typed members use the first | `Properties` |
| `TnefTrailingData` | bytes after the last complete TNEF attribute | `TrailingDataOffset` |
| `NonZeroPadding` | TNEF padding isn't zero | the file |
| `LegacyValueUnreadable` | an old-style TNEF date, attFrom, attPriority (outside 1 to 3, or shorter than 2 bytes) or an empty attMessageStatus can't be read, so its typed value is null | `TnefAttributes` |
| `TypedValueOutOfRange` | a stored Importance, Sensitivity or NativeBody outside its enum (the member is null), or a recipient type or attachment method the spec doesn't define (the member is Unknown) | `Properties`; Detail gives the number |
| `LegacyClassMapped` | `MessageClass` is the newer name for a stored old-style class name | `TnefAttributes` |
| `LegacyAttributeNotMapped` | an old-style attOwner or attSentFor is present but `SentRepresenting` is null: [MS-OXTNEF] defines them as meeting attributes, so they aren't mapped to a typed member | `TnefAttributes` |
| `TypedValueTrailingNul` | a typed text member ends in U+0000, kept exactly as stored (most .msg writers store DisplayTo with its terminator); Detail names the member | the member itself |

- **`NonZeroReservedCount`** (.msg; null for TNEF) counts the places, headers and property entries, whose reserved
  bytes aren't zero. [MS-OXMSG] 2.4 says a reader ignores them, and most real writers fill them, so this is a count,
  not a warning.

- **The RTF conversions** report through their `out` overloads: `GetRtfBody(out w)`, `GetHtmlFromRtf(out w)` and
  `GetTextFromRtf(out w)`. They report:
  - bytes after the compressed RTF (`CompressedRtfTrailingBytes`);
  - pictures, objects and `\bin` data outside `\htmlrtf` (`PictureOmitted`, `ObjectOmitted`, `BinaryOmitted`);
  - field instructions, with their exact text, such as a hyperlink's target (`FieldInstructionOmitted`);
  - annotations, headers, footers and similar (`TextDestinationOmitted`, by name); also an ignorable `\*`
    destination the reader doesn't know when it holds text, such as `\*\ud`, the Unicode copy of `\upr` text (RTF
    says a reader skips such a destination; the ANSI copy before it is in the output);
  - page and table breaks (`StructureOmitted`);
  - `\chdate`, `\chtime`, `\chpgn`, `\sectnum` and the like, which stand for a value worked out when a document is
    shown and store none (`DynamicValueOmitted`, by name with counts);
  - skipped `\*\mhtmltag` groups (`MhtmlTagSkipped`);
  - bytes or lone surrogates that became U+FFFD (`InvalidBytesReplaced`, `LoneSurrogateReplaced`);
  - text in a font whose `\fcharset` names no code page (`RtfCharsetWithoutCodePage`);
  - a truncated or over-long RTF (`RtfTruncated`, `RtfTrailingBytes`).

  Under `\htmlrtf` nothing is reported: that content is RTF-only formatting by [MS-OXRTFEX] 2.2.3.2.
- **Warnings never throw and never change a value.** `Code` is for programs; `Detail` is plain text with counts and
  names; `Path` and `Offset` say where.

## Limits

`new MapiReaderOptions()` holds limits for mail from anywhere. For larger files you trust, use `MapiReaderOptions.ForTrustedInput()`. Any single limit can be set, or set to null to turn it off.

| Limit | Default | ForTrustedInput |
|---|---|---|
| `MaxInputBytes` | 100 MiB | 2 GiB |
| `MaxDirectoryEntries` (.msg) | 65,536 | 1,048,576 |
| `MaxStorageDepth` (.msg) | 32 | 128 |
| `MaxNestingDepth` (embedded messages) | 8 | 32 |
| `MaxAttachments` (one message) | 1,000 | 10,000 |
| `MaxTotalAttachments` (whole tree) | 5,000 | 100,000 |
| `MaxRecipients` | 10,000 | 100,000 |
| `MaxPropertiesPerObject` | 10,000 | 100,000 |
| `MaxNamedProperties` | 32,767 | 32,767 |
| `MaxMultiValueElements` | 65,536 | 1,048,576 |
| `MaxPropertyBytes` (one property, a body included) | 64 MiB | 1 GiB |
| `MaxAttachmentBytes` | 100 MiB | 2 GiB |
| `MaxTotalBytesReadMultiple` (.msg; bytes read per input byte) | 4 | none |
| `MaxRtfDecompressedBytes` | 64 MiB | 1 GiB |
| `MaxRtfGroupDepth`, `MaxRtfTokens` (RTF processing) | 256, 16 Mi | 1,024, none |
| `MaxTnefAttributes` | 100,000 | none |
| `MaxTnefAttributeBytes` | 64 MiB | 1 GiB |
| `VerifyRtfCrc`, `VerifyTnefChecksums` | true | true |
| `FallbackCodePage` | 1252 | 1252 |
| `TnefMimeCodePage` (the TNEF part's MIME charset, if known) | null | null |

The options are copied when a message is opened; later changes don't affect it.

## Exceptions

| Exception | Meaning |
|---|---|
| `MapiFormatException` | Not a stored message, or a damaged one. `StoragePath` says where. The base of the three below |
| `MapiLimitExceededException` | A limit tripped: `Limit`, `Maximum`, `Actual` |
| `MapiIntegrityException` | A compressed-RTF CRC, a declared size or a TNEF checksum didn't match the data |
| `MapiUnsupportedException` | A valid feature this version doesn't read (an unknown compressed-RTF type, a compound-file version other than 3 or 4, a TNEF version other than 1.0) |

Also `OperationCanceledException`, `ObjectDisposedException`, `InvalidOperationException` (for example `ReadAllBytes` on an embedded message) and the input stream's own `IOException`.

## Threads

One message can be shared between threads; reads of the underlying file are serialised. Separate messages are independent.
