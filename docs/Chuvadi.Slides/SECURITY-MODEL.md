# Chuvadi.Slides and Chuvadi.Slides.Legacy: security model

Status as of 1.0.0. This describes what the two packages defend against, how, and what they leave to the app.

## The assumption

Every file is hostile until the app says otherwise. A presentation may come as a mail attachment or an upload from
anyone, so it may be malformed by accident or crafted to exhaust memory, CPU or stack, to make the reader reach
outside the file, or to make the viewer run something. The defaults of `SlidesReadOptions` are set for that case.
Relaxing them is always an explicit call (`SlidesReadOptions.ForTrustedInput()`, or setting a limit yourself).

## What the library never does

- **No network.** Hyperlinks, linked pictures, linked objects and media, and every other external target are
  reported (`Presentation.ActiveContent.ExternalReferences`, `SlideImage.LinkedTarget`) but never fetched or opened.
- **No disk**, except reading the file you name with `Load(string path, …)`. Nothing is extracted or cached.
- **No code runs.** VBA projects, ActiveX controls, OLE objects and embedded packages are reported and never run,
  loaded or decompressed. A click action is kept as the hyperlink's `Action` text and never performed.
- **No XML external resources.** Every XML part is read with DTDs prohibited, no resolver and no entity expansion,
  so external entities and entity-expansion bombs cannot be expressed.
- **No reaching outside the package.** A relationship or link target that climbs above the package root is not
  followed. Part names are compared case-insensitively, and two entries that differ only in case make the file
  invalid, so the reader and an editor cannot be made to see different parts.
- **No platform code.** No P/Invoke, no native library, no `unsafe`, no reflection over input, no third-party
  package. Cryptography is the BCL's (`System.Security.Cryptography`: SHA-1, SHA-256, SHA-384, SHA-512, MD5, HMAC, AES), through the shared
  decryptors; RC4, which the BCL does not have, is the shared decryptor's managed implementation, used only to read.

## The limits

Each one throws `SlidesSecurityLimitException` (`Limit`, `Actual`, `Allowed`, `PartName`) and nothing is returned.

| Limit | Default | Trusted | Guards against |
|---|---|---|---|
| `MaxInputBytes` | 50 MiB | 1 GiB | A huge input; checked before buffering or decryption. |
| `MaxEntries` | 10,000 | 50,000 | A zip with millions of entries; read from the end record before the runtime lists the entries. |
| `MaxTotalUncompressedBytes` | 256 MiB | 2 GiB | A zip whose declared contents are huge; checked at open, before anything is decompressed. |
| `MaxCompressionRatio` | 200 | 1,000 | A decompression bomb; entries under 1 MiB are exempt. |
| `MaxPartBytes` | 64 MiB | 512 MiB | One XML part (or `.ppt` stream) too large; enforced while reading, not only from the declared size. |
| `MaxImageBytes` | 64 MiB | 512 MiB | One picture or media part too large; enforced when its bytes are read. |
| `MaxXmlDepth` | 128 | 256 | Deep nesting that exhausts the stack. |
| `MaxElements` | 2,000,000 | 20,000,000 | Too many XML elements over the whole load (CPU and memory). A master's or layout's elements count again each time they are read again (see below). |
| `MaxAttributes` | 4,000,000 | 40,000,000 | Too many XML attributes over the whole load. An attribute costs about as much memory as an element, and the element count does not see them. Real decks have about two an element, so this is reached after `MaxElements`. |
| `MaxAttributesPerElement` | 1,000 | 10,000 | Too many attributes on one start tag. The runtime XML reader holds all of a tag's attributes at once, so this is counted on the raw text before the reader sees the tag; one tag with millions of attributes is refused with little memory. The largest real element has a few dozen. |
| `MaxSlides` | 2,000 | 20,000 | Too many slides. |
| `MaxShapesPerSlide` | 10,000 | 100,000 | Too many shapes on one slide, inherited and grouped shapes counted. |
| `MaxGroupDepth` | 32 | 64 | Groups nested to exhaust the stack (32 is measured to fit a 256 KB thread stack). |
| `MaxTableCells` | 10,000 | 250,000 | A table whose spans or repeats expand to a huge grid; the full grid is checked before it is built. |
| `MaxTextChars` | 16 Mi | 256 Mi | Too much text over the deck, notes and comments included. |
| `MaxGeometryCommands` | 10,000 | 100,000 | A shape outline with too many path commands. |
| `MaxTotalGeometryCommands` | 2,000,000 | 50,000,000 | Too many path commands in all outlines together (about 56 bytes each). A small file can name thousands of preset shapes of many commands each. Outlines shared by several slides count once. |
| `MaxFormulaSteps` | 5,000 | 50,000 | Geometry formulas (guides, ODF equations) that take too long; a formula that refers to itself is always refused. |
| `MaxStyleChainDepth` | 32 | 64 | Long style chains, including a .ppt chain of title masters. An ODF chain that loops is cut with a warning; a title-master chain that loops ends at the loop. |
| `MaxSpinCount` | 500,000 | 500,000 | A password-protected file whose key derivation would take minutes; checked before derivation starts, because derivation cannot be cancelled. |
| `MaxCustomProperties` (1.2.0) | 1,000 | 100,000 | Too many user-defined document properties. Over it, the first are kept and the rest reported (no exception). |
| `MaxCustomShows` (1.2.0) | 1,000 | 100,000 | Too many custom shows; kept and reported as above. |
| `MaxSections` (1.2.0) | 1,000 | 100,000 | Too many sections; kept and reported as above. |
| `MaxRecords` (.ppt) | 2,000,000 | 20,000,000 | Too many binary records. |
| `MaxRecordDepth` (.ppt) | 32 | 64 | Records nested to exhaust the stack. |
| `MaxPersistObjects` (.ppt) | 200,000 | 2,000,000 | A huge persist directory. |
| `MaxEditChain` (.ppt) | 1,000 | 10,000 | A long chain of saved edits; a chain that loops is always refused. |
| `MaxBlipBytes` (.ppt) | 64 MiB | 512 MiB | One picture too large after decompression. |

For `.ppt`, the shared compound-file reader's own limits are mapped onto these: input size → `MaxInputBytes`,
stream size → `MaxPartBytes`, directory entries → `MaxRecords`, storage depth → `MaxRecordDepth`.

## Other defences

- **One package path.** Zip containers, [Content_Types].xml, relationships and every XML part are read through the
  shared hardened package code (`BoundedZip`, `BoundedXml`, the hardened `OoxmlPackage` open; D-431), with this
  package's limits passed in and the shared exceptions translated into this package's.

- **Arithmetic.** Coordinates are clamped to a documented range before they are combined, and geometry angles are
  clamped to one turn, so overflow and endless loops cannot be driven by large numbers (two such cases found by the
  fuzzer are kept as regression tests).
- **Cycles.** Placeholder inheritance and ODF style parents are bounded by `MaxStyleChainDepth` and cut on a loop;
  geometry formulas that refer to themselves are refused; a `.ppt` edit chain that loops is refused. The
  slide-to-layout-to-master chain has a fixed depth of three. A `.ppt` chain of title masters is walked as a loop,
  not by recursion, so no length of chain can exhaust the stack.
- **Shared master shapes.** A master's and layout's shapes (`.pptx`), and a master's shapes (`.ppt`), are built once
  per colour map or scheme and shared by every slide that uses them: the model holds one copy, so many slides cannot
  multiply them. Each slide still counts them against `MaxShapesPerSlide`. Building them again for a slide's own
  colours re-reads them, and that counts too: their elements against `MaxElements` (`.pptx`) or their records against
  `MaxRecords` (`.ppt`). An `.odp` master page is read for each page, because its page-number fields show each page's
  number; after the first page, each reading counts the master's elements against `MaxElements` again. Warnings from
  building shared shapes name the master or layout part and no slide.
- **Warnings are capped.** One load keeps the first 10,000 warnings, then one last warning saying that further ones are
  not listed (with the next one's text), so a file of damaged shapes cannot fill memory with warnings. The D-505
  "not in the model" warnings are reported once per feature, slide and part, so they cannot multiply per shape.
- **Embedded fonts** (1.1.0; `.ppt` from 1.2.0) are read like pictures: only when asked for, within
  `MaxImageBytes`, never parsed, installed or checked here. A `.ppt` font's offset and length come from its record,
  which the record reader has already bounded by the stream. A custom property's binary value is bounded by
  `MaxImageBytes` too. An `.odp` font address outside the package is reported and never fetched.
- **Cancellation.** The token is checked on every XML node, in every long loop and between records, so a load can
  be stopped at any point. Reading a picture after the load takes a token too (`SlideImage.ReadAllBytes(CancellationToken)`,
  `OpenRead(CancellationToken)`); the inflating of a compressed `.ppt` metafile is checked before and after, not during.
- **One exception contract.** Apart from `OperationCanceledException`, every failure from a hostile file is a
  `SlidesFormatException` or a subclass. An unexpected runtime exception inside the reader (for example an index
  out of range from damage that was not foreseen) is wrapped as `SlidesFormatException`, so an app catching that type
  sees every failure. `OutOfMemoryException` and stack overflow are not caught: the limits above are designed to bound
  a load's memory and stack instead. Every crashing or exhausting input found by the independent review is kept as a
  regression test (see Tests). An app that must survive any input should still run loads where an out-of-memory
  condition cannot take the process down with it.
- **Encryption.** A password-protected `.pptx` is opened with the shared Agile decryptor, under this load's limits:
  - the container is read with the hardened compound-file reader (these limits and the token), so a hostile container
    cannot loop;
  - the EncryptionInfo XML is read by the shared reader, which bounds it (no DTD, depth 32, 10,000 elements, 1 MiB),
    takes the key from the password key encryptor (a certificate one beside it is skipped), and checks the declared
    algorithms. AES-128, -192 and -256 in CBC or CFB mode, with SHA-1, SHA-256, SHA-384, SHA-512 or MD5, are
    decrypted (Office 2010 writes AES-128 with SHA-1). Anything else, Standard or extensible encryption, and a key
    encrypted only for a certificate are `SlidesUnsupportedException`, not a wrong password; a declaration that
    contradicts itself is damage. This is checked before a password is asked for;
  - the plaintext length the package declares must fit the encrypted data and `MaxInputBytes` before anything of that
    size is allocated.

  The decryptor then checks the password verifier and, when the file carries one (every current editor writes it),
  the HMAC data-integrity check before the package is opened. Older OOXML encryption and ODF encryption are refused,
  not guessed at.
- **Password-protected .ppt.** The password is checked against the EncryptionHeader's verifier before anything is
  decrypted. Persist objects are decrypted in offset order, and each one's header is decrypted into a copy first, so
  an object that runs past the stream or overlaps the one before it is refused before its body is decrypted
  (decrypting a byte twice would garble it). So the work is one pass over the stream, whatever the number of objects.
  In the Pictures stream, an FBSE may embed only a BLIP ([MS-ODRAW] §2.2.32), so nesting is one level. The key material is cleared when
  the load ends. A wrong password and damage are told apart only as far as the verifier allows: a right password with
  damaged data surfaces as a damaged file, never as a wrong password.
- **.ppt pictures.** Every BStore entry and BLIP record is checked by the shared OfficeArt reader against MS-ODRAW and
  `MaxBlipBytes`; a compressed metafile is inflated only when its bytes are asked for, against its declared size and
  `MaxImageBytes`. A picture named only by file name or URL (`pibName`) is reported in `ExternalReferences` and never
  read.

## Tests

- **Hostile-input tests** (`HostileInputTests`, plus cases in `OdpTests` and `PptxFeatureTests`): input size,
  decompression bombs, entry floods, total size, DTDs, deep XML, element and text floods, nested groups, shape and
  slide floods, huge table spans, relationships climbing out of the package, case-duplicate entries, formula storms
  and cycles, ODF style-parent cycles, huge arc sweeps and column repeats, wrong encodings, truncated files,
  cancellation, missing and wrong passwords and huge spin counts, each asserting the exact limit or exception.
- **Mutation fuzzing** (`FuzzTests`): our own mutator over seed decks of all three formats asserts the exception
  contract on every mutant. It runs for a short fixed time in CI; set `CHUVADI_FUZZ_SECONDS` for longer runs.
  Every crash found is kept as a regression test.
- **The independent security review** (27 Nov 2026, before 1.0.0) found two stack overflows, a stall that cancellation
  could not stop, memory blow-ups from a small deck and from unchecked declared lengths, and uncounted attributes. Each
  input is a regression test (`SecurityReviewTests`, `PptSecurityReviewTests`). The review's own probes were run again
  on the fixed code, and where a fix can be undone without crashing the test run, its test was checked to fail with
  the fix undone.
- The `.ppt` reader has its own hostile tests in `Chuvadi.Slides.Legacy.Tests`: record count and depth limits,
  an edit chain that loops, missing, wrong and over-long passwords, picture size limits, truncations and bit flips of
  a full deck, 400 damaged password-protected decks with pictures, and two time-boxed mutation fuzzers (a full deck,
  and one carrying comments, numbering, colour references and pictures), all inside the exception contract.

## What the app still owns

- **Rendering.** The model gives geometry, colours, fonts and picture bytes; the renderer decides what to draw.
  Picture bytes are the file's own bytes and must be decoded by a hardened decoder. EMF and WMF are records that
  can drive a GDI-style renderer, so treat them as untrusted input to whatever draws them.
- **Links.** Before opening any `ExternalReference` or hyperlink, show the user the target.
- **Memory per app.** The limits bound one load. An app that loads many files at once should bound how many.
- **Passwords.** The library does not keep the password after `Load` returns, but the app's own copy is the
  app's to clear.
