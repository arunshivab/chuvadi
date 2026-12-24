# Chuvadi.Mail.Mapi security model

Stored messages arrive from strangers. Every structure in them is checked against the bytes actually present and against the limits in `MapiReaderOptions` (safe values by default) before memory is allocated.

| Threat | Defence |
|---|---|
| Compound-file chain cycles (FAT, DIFAT, mini-FAT), out-of-range sectors | Refused when the file is opened, by the shared hardened compound-file reader |
| Sector aliasing (two streams, or a stream and the FAT or directory, claim the same sectors) | A sector-ownership map refuses it; `MaxTotalBytesReadMultiple` backs it up |
| Directory-tree loops, bad entries | Refused, walked without recursion |
| Deep storages, nested-message bombs | `MaxStorageDepth`, `MaxNestingDepth`, `MaxTotalAttachments`; nested messages are opened only when asked for |
| Count bombs (attachments, recipients, properties, named properties, values, TNEF attributes) | Counted against the limits before anything is allocated; counts checked against the bytes that can hold them |
| Lying sizes (.msg entry size against its stream, TNEF lengths, multi-value lengths) | Refused (`MapiFormatException`). One known writer form is accepted: a PtypString8 whose entry gives the stream's own size and whose stream ends in its NUL, read exactly as stored |
| Compressed-RTF bombs and lies | The declared size is capped by `MaxRtfDecompressedBytes`, and refused if larger than LZFu can produce from the data (at most 8 to 1), before the output is allocated. The output must match the declared size; the CRC is checked |
| RTF de-encapsulation (deep groups, token floods, `\bin` lies, broken escapes) | Read by the shared RTF tokenizer without recursion, under `MaxRtfGroupDepth` and `MaxRtfTokens`, its input capped by `MaxRtfDecompressedBytes`; a `\bin` length larger than the data is refused. Only the outermost group is read. The HTML recovered is as unsafe as any HTML body and gets the same treatment |
| TNEF damage | Every attribute's checksum is checked (`VerifyTnefChecksums`); message-class attributes are reported but not enforced, as [MS-OXTNEF] 2.3.3.4 says |
| Spoofed attachment names (`..\`, rooted paths, right-to-left override, device names, ':' streams, a real extension hidden behind padding, a display name showing another extension, or no extension over an executable) | Flagged in `FileNameWarnings`; never rewritten. The library never writes to disk |
| By-reference attachments (`\\server\share\x.exe`, `file://`) | Only the stored path is exposed; never opened |
| Active content in HTML bodies | Not executed, rendered or decoded here; returned as stored for the caller's sanitiser |
| Memory exhaustion from a non-seekable stream | `MaxInputBytes` bounds the buffer; never spilled to disk |
| Stalls | A `CancellationToken` on every entry point, checked inside long loops |

**No silent drops (D-505).** Whatever the reader skips or a conversion leaves out is reported (`MapiMessage.Warnings`,
the conversions' `out` warnings) and stays reachable: unnamed streams and object storages are listed, never read
implicitly; trailing TNEF bytes have an offset. Warnings are bounded: one per finding kind and location, with counts.

**Tests.** Hostile-input tests for every row above; Apache POI's published test .msg files, among them three made by POI's own fuzzer (test-only, see TRACE.md); and a seeded mutation fuzzer over .msg, TNEF, compressed-RTF and RTF de-encapsulation inputs: only the `MapiFormatException` family may escape, and the memory allocated per case must stay under a fixed ceiling. CI runs a fixed number of cases; `CHUVADI_FUZZ_SECONDS` runs longer, and `CHUVADI_FUZZ_REPLAY=<seed>` replays one case.

**Not defended here, by design.** Signed and encrypted (S/MIME) or rights-protected messages are not verified or decrypted. Their content is an ordinary attachment, and `Security` says what kind it is.
