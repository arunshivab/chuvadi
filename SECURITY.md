# Security Policy

## Supported versions

| Version | Supported |
|---|---|
| The latest release of each package (each has its own tag; see RELEASING.md) | ✅ |
| Older releases of a package | ❌ — upgrade to its latest release |

## Reporting a vulnerability

Please **do not open a public issue** for security problems.

Preferred channel: **GitHub private vulnerability reporting** — on the repository page, go
to *Security → Report a vulnerability*. This creates a private advisory visible only to
the maintainer.

If that is unavailable, contact the maintainer through the profile listed on the
repository owner's GitHub account and mention "Chuvadi security" and the package name in the subject.

What to include: an affected version, a minimal reproduction (a crafted file is ideal),
and the impact you believe it has. You can expect an acknowledgment within 7 days. Please
allow up to 90 days for a coordinated fix before public disclosure.

## Security model — what the libraries do and do not promise

Each package documents its own model. Read the one for every package you use with untrusted files:

| Package | Security model |
|---|---|
| Chuvadi.Zip, Zip.SevenZip, Zip.Rar | [docs/Chuvadi.Zip/SECURITY-MODEL.md](docs/Chuvadi.Zip/SECURITY-MODEL.md) |
| Chuvadi.Markup | [docs/Chuvadi.Markup/SECURITY-MODEL.md](docs/Chuvadi.Markup/SECURITY-MODEL.md) |
| Chuvadi.Slides, Slides.Legacy | [docs/Chuvadi.Slides/SECURITY-MODEL.md](docs/Chuvadi.Slides/SECURITY-MODEL.md) |
| Chuvadi.Mail.Mapi | [docs/Chuvadi.Mail.Mapi/SECURITY-MODEL.md](docs/Chuvadi.Mail.Mapi/SECURITY-MODEL.md) |
| Chuvadi.Pim | [docs/Chuvadi.Pim/SECURITY-MODEL.md](docs/Chuvadi.Pim/SECURITY-MODEL.md) |
| Chuvadi.Structured | [docs/Chuvadi.Structured/SECURITY-MODEL.md](docs/Chuvadi.Structured/SECURITY-MODEL.md) |
| Chuvadi.Sheets | [its README, "Security notes for integrators"](src/Chuvadi.Sheets/README.md) and the notes below |
| Chuvadi.Sheets.Legacy | [its README, "Untrusted files"](src/Chuvadi.Sheets.Legacy/README.md) |
| Chuvadi.Docs | [its README, "Untrusted input"](src/Chuvadi.Docs/README.md) |
| Chuvadi.Docs.Conversion | [its README, "Import safety"](src/Chuvadi.Docs.Conversion/README.md) |
| Chuvadi.Docs.Legacy | [its README, "Errors and limits"](src/Chuvadi.Docs.Legacy/README.md) |
| Chuvadi.Layout.Markup | [its README, "Untrusted input"](src/Chuvadi.Layout.Markup/README.md) |

The notes below are Chuvadi.Sheets'.

**Workbook encryption (`EncryptionOptions`)** is real cryptography: OOXML Agile
Encryption (AES-256-CBC, iterated-SHA-512 key derivation with a 100,000-iteration
default, HMAC-SHA512 integrity verified on both write and read). The strength of the
protection is bounded by the strength of the password.

**Sheet/workbook protection (`Protect(...)`)** is *not* encryption. It is Excel's
cooperative edit-locking; the file content remains readable and the protection is
removable by a determined user. Never rely on it for confidentiality.

**Chuvadi.Sheets' zip helpers have no password protection, on purpose.** Classic ZipCrypto is
broken and AES-zip is not in the .NET BCL. Use workbook encryption. For encrypted archives,
Chuvadi.Zip (a separate package) reads and writes WinZip AES and refuses to write ZipCrypto.

**Untrusted input:** zip extraction enforces zip-slip protection always; decompression
caps are opt-in via `ZipExtractionLimits` (extraction) and
`XlsxReaderOptions.MaxPartBytes` (xlsx reading). If you process files from untrusted
sources, set these limits.

**Data at rest during writes:** the streaming writer spools sheet XML to temp files
(`chuvadi_sheets_*.tmp`, deletable directory configurable via
`XlsxWriterOptions.TempDirectory`); encrypted saves stage the plaintext package in a temp
file that is deleted after encryption. Plan for this if your threat model includes local
disk access.

## Scope

In scope: memory-safety issues, parser crashes on crafted input that bypass the
documented limits, cryptographic flaws (key derivation, IV reuse, integrity bypass),
path-traversal bypasses, and anything enabling code execution.

Out of scope: brute-forcing weak passwords, the documented non-confidentiality of
sheet protection, resource exhaustion when the caller chose not to configure limits,
and issues only reproducible with a modified copy of the library.
