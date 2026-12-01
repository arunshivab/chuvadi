# Changelog — Chuvadi.Docs.Legacy

## 0.1.0 (2026-12-01)

First release (D-429 T4). Reads Word 97–2003 documents (`.doc`, `.dot`) into a Chuvadi.Docs 2.5.0 `Document`, read-only. See the README for what is and isn't read.

- **API:**
  - `LegacyDocument.Load` and `LoadDetailed` (stream or path, optional password, `LegacyDocReaderOptions`, `CancellationToken`);
  - `LegacyLoadResult` (`Document`, `Warnings`);
  - `LegacyDocument.IsLegacyDocument` (a signature sniff).
- **Errors:** `DocxFormatException`, `DocxPasswordRequiredException`, `DocxLimitExceededException` and `OperationCanceledException`, the Chuvadi.Docs types.
- **Limits on by default:** input bytes, characters, paragraphs, runs, pieces, table nesting, picture bytes, directory entries. `ForTrustedInput()` raises them.
- **Password-protected files:** RC4 and RC4 CryptoAPI. An RC4 password longer than 15 characters is tried in full and then cut to 15, as Word 97–2003 and LibreOffice use it. XOR obfuscation is refused by name.
- **Tracked changes** are added with `Paragraph.Add(Run)` (Docs 2.5.0, D-434 Q-L1). They keep their character style, an undated revision stays undated, and a deletion of an insertion keeps both marks.
- **Document properties** come from `\u0005SummaryInformation` and `\u0005DocumentSummaryInformation`, decoded with each file's code page. A damaged property stream is left out with a warning.
- **Shared code:** the compound file is read with the shared hardened CFB reader, the decryption with the shared Office binary RC4 code, and pictures with the shared OfficeArt BLIP reader. All three are source-linked, so the DLL stays one assembly with one dependency.
- **Numbering switched off on a paragraph or style is honoured** (found on real Word files, 30 Nov). When a paragraph or style says "no numbering" (sprmPIlfo 0), its style's numbering is now switched off, and the .docx says so (`w:numId="0"`).
  - **Before:** such paragraphs took their style's numbering. Titles and "Contents" in a numbered heading style showed numbers Word does not show, and every later heading was off by as many.
  - **Checked on five Word 2007–2019 files:** AERB RPP and SAR forms, an MLC QA and a TPS QA form. Read back through LibreOffice, every line of RPP_RT and SAR_NM now matches LibreOffice's own reading.
  - **The one remaining difference** is SAR-RT. There Docs.Legacy keeps the file's "start at 4" override, which Word's own table of contents also shows, while LibreOffice drops it.
- **Tests:** `tests/Chuvadi.Docs.Legacy.Tests`, 14 tests. Fixtures saved by LibreOffice 24.2 from a source made by Chuvadi.Docs: a plain and a password-protected `.doc`, with SHA-256s. The fuzz test runs 3,000 mutations by default, or for `CHUVADI_FUZZ_SECONDS` seconds.
- **Measured:**
  - 339 `.doc` files from LibreOffice's and Apache POI's test data: 310 load and save, and the 29 refused are listed in the README;
  - text identical to LibreOffice's reading in 234 of 309;
  - formatting at 97–100%;
  - about 1.1 million mutated files, with only the documented exceptions.
