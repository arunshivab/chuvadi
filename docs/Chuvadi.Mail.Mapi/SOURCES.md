# Chuvadi.Mail.Mapi: sources (clean room)

Implemented from Microsoft's published Open Specifications only. No other implementation's source code was read. Test oracles came from the specifications themselves (their worked examples and sample streams).

| Specification | Used for | Release | SHA-256 of the PDF |
|---|---|---|---|
| [MS-OXMSG] Outlook Item (.msg) File Format | the .msg storages, property streams, named-property map | 20 May 2025 | `a461c95ea1317f7193d8ce205970d7a427412ba97f7c70f511719f8350cf585f` |
| [MS-OXTNEF] Transport Neutral Encapsulation Format | TNEF attributes, encapsulated properties, legacy mappings | 20 May 2025 | `acabf539e8e95cebc30bd51f5162405bebc9a9449f808d59a106724e6e296a4a` |
| [MS-OXRTFCP] RTF Compression Algorithm | compressed RTF (LZFu, MELA, CRC) | 20 May 2025 | `cf7287b82e512e8408ac349a79c3484e3c521f4a369cb43e2ed57fac67d40ea8` |
| [MS-OXRTFEX] RTF Extensions Algorithm | HTML and text encapsulated in RTF | 20 May 2025 | `73768d8f16e629fe75027b73fc39da325f40e6d0939a3b03884aca5de872b529` |
| [MS-OXCDATA] Data Structures | property types and value encodings | 20 May 2025 | `a49fba35dbfef6d4cb02584610c4c4326c029a573b6f4c2ad84820c13df50e69` |
| [MS-OXCMSG] Message and Attachment Object Protocol | attach methods, attachment and body properties | 20 May 2025 | `4822471210f7f71c731469d3bae60f2c95332dad8b2c3c577589af53ced88da0` |
| [MS-OXOMSG] Email Object Protocol | sender, recipients, recipient types | 20 May 2025 | `30b42f33ee5e6c8650b1a7e772ec3be37881ff5262990c8038852ee57bcbab78` |
| [MS-OXPROPS] Exchange Server Protocols Master Property List | property ids and types | 20 May 2025 | `a41aaceb071e409859faa975b28f02a628c6f337074bd13e6e5198c601896d85` |
| [MS-CFB] Compound File Binary File Format | read through the shared compound-file reader (owned by the Docs chat) | — | — |
| RTF syntax | read through the shared RTF tokenizer (owned by the Docs chat); the de-encapsulation on top of it follows [MS-OXRTFEX] 2.2.3 | — | — |
| Microsoft "Code Page Identifiers" | code-page numbers; decoding by .NET's in-box `CodePagesEncodingProvider` | — | — |

**Where the specifications were silent or inconsistent:**
- [MS-OXRTFEX] 3.1's example RTF is a test fixture. The HTML recovered from it differs from the spec's source HTML only where the example RTF itself does: two wording differences, and no spaces between `&nbsp;`, `&lt;` and `&uml;` (in the RTF each of those spaces is the delimiter of `\htmlrtf0`, not text).
- [MS-OXRTFEX] 2.2.3.2 names no code page for text outside `\htmltag` groups; it is decoded with the current font's code page, else the default, as RTF itself does. `\plain` resets the font to `\deff`.
- [MS-OXTNEF] old-style dates (2.1.3.3.4) have no time zone; they are read as UTC.
- [MS-OXMSG] 2.4.2.2 says a PtypString8 entry's size is the stream size plus 1. Two writers in the test-only corpus below record the stream's own size and store the NUL in the stream; that form is accepted (D-437), read exactly as stored and flagged `TrailingNull`.
- [MS-OXMSG] 2.4.2.2 says a single-valued string stream holds no terminator. Most real files store PidTagDisplayTo and PidTagDisplayCc with one; the value is kept and flagged (B5). From 0.2.0 the typed `DisplayTo`, `DisplayCc` and every other typed text member keep it too, and `Warnings` reports it (D-518, replacing D-437's drop).
- [MS-OXTNEF] 3.1's sample message is inconsistent: its attMsgProps attribute doesn't match its own declared length or checksum. The test fixtures use only the parts that verify: the first eight attributes, and the first 38 encapsulated properties byte for byte.

## Test-only data

Used by the tests only. It is not committed to the repository, not shipped, and no code was taken from it. File-by-file provenance and hashes are in [TRACE.md](TRACE.md).

| Data | Licence | Source | Used for |
|---|---|---|---|
| Apache POI `test-data/hsmf`, 41 .msg files | Apache-2.0 | github.com/apache/poi, commit `71f6ef22eee40fa27666165e43d410983cf6100e` | `PoiCorpusTests`: every file read completely, results pinned per file; B5, B6 and D-437 (R1, R2) confirmed on real writers' output. Runs when `CHUVADI_POI_TEST_DATA` names POI's `test-data` folder |
| A real winmail.dat from Arun's mail | private | not published | B11 confirmed by hand: the old-style dates equal the UTC MAPI times in the same file. Not used by any test |

The [MS-OXMSG] documentation gives worked examples in its text but no downloadable sample .msg file.

