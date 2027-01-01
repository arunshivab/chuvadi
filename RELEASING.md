# Releasing Chuvadi packages

> **Monorepo releases.** Each package releases independently via a tag prefix. The release
> workflow builds and tests the WHOLE solution (shared internals!) but packs only the
> package(s) named by the tag prefix, and attaches them to a GitHub release.

## Tag prefixes

| Tag prefix | Releases | Version is read from |
|---|---|---|
| `sheets-v*` | Chuvadi.Sheets | `src/Chuvadi.Sheets/Chuvadi.Sheets.csproj` |
| `sheets-legacy-v*` | Chuvadi.Sheets.Legacy | `src/Chuvadi.Sheets.Legacy/Chuvadi.Sheets.Legacy.csproj` |
| `docs-v*` | Chuvadi.Docs **and** Chuvadi.Docs.Conversion, at the same version | `src/Chuvadi.Docs/Chuvadi.Docs.csproj` and `src/Chuvadi.Docs.Conversion/Chuvadi.Docs.Conversion.csproj` |
| `docs-legacy-v*` | Chuvadi.Docs.Legacy | `src/Chuvadi.Docs.Legacy/Chuvadi.Docs.Legacy.csproj` |
| `slides-v*` | Chuvadi.Slides **and** Chuvadi.Slides.Legacy, at the same version | `src/Chuvadi.Slides/Chuvadi.Slides.csproj` and `src/Chuvadi.Slides.Legacy/Chuvadi.Slides.Legacy.csproj` |
| `print-v*` | Chuvadi.Print **and** Chuvadi.Print.Windows, Chuvadi.Print.Ipp and Chuvadi.Print.Remote, at the same version | the four `.csproj` files under `src/Chuvadi.Print*/` |
| `zip-v*` | Chuvadi.Zip | `src/Chuvadi.Zip/Chuvadi.Zip.csproj` |
| `zip-sevenzip-v*` | Chuvadi.Zip.SevenZip | `src/Chuvadi.Zip.SevenZip/Chuvadi.Zip.SevenZip.csproj` |
| `zip-rar-v*` | Chuvadi.Zip.Rar | `src/Chuvadi.Zip.Rar/Chuvadi.Zip.Rar.csproj` |
| `markup-v*` | Chuvadi.Markup | `src/Chuvadi.Markup/Chuvadi.Markup.csproj` |
| `mail-mapi-v*` | Chuvadi.Mail.Mapi | `src/Chuvadi.Mail.Mapi/Chuvadi.Mail.Mapi.csproj` |
| `structured-v*` | Chuvadi.Structured | `src/Chuvadi.Structured/Chuvadi.Structured.csproj` |
| `pim-v*` | Chuvadi.Pim | `src/Chuvadi.Pim/Chuvadi.Pim.csproj` |
| `fonts-v*` | Chuvadi.Fonts | `src/Chuvadi.Fonts/Chuvadi.Fonts.csproj` |
| `fonts-liberation-v*` | Chuvadi.Fonts.Liberation | `src/Chuvadi.Fonts.Liberation/Chuvadi.Fonts.Liberation.csproj` |
| `layout-v*` | Chuvadi.Layout | `src/Chuvadi.Layout/Chuvadi.Layout.csproj` |
| `layout-docs-v*` | Chuvadi.Layout.Docs | `src/Chuvadi.Layout.Docs/Chuvadi.Layout.Docs.csproj` |
| `layout-sheets-v*` | Chuvadi.Layout.Sheets | `src/Chuvadi.Layout.Sheets/Chuvadi.Layout.Sheets.csproj` |
| `layout-documents-v*` | Chuvadi.Layout.Documents | `src/Chuvadi.Layout.Documents/Chuvadi.Layout.Documents.csproj` |
| `layout-fonts-v*` | Chuvadi.Layout.Fonts | `src/Chuvadi.Layout.Fonts/Chuvadi.Layout.Fonts.csproj` |
| `layout-markup-v*` | Chuvadi.Layout.Markup | `src/Chuvadi.Layout.Markup/Chuvadi.Layout.Markup.csproj` |
| `opentype-v*` | Chuvadi.OpenType | `src/Chuvadi.OpenType/Chuvadi.OpenType.csproj` |
| `text-shaping-v*` | Chuvadi.Text.Shaping | `src/Chuvadi.Text.Shaping/Chuvadi.Text.Shaping.csproj` |
| `layout-pdf-v*` | Chuvadi.Layout.Pdf (staged, see below) | `staging/src/Chuvadi.Layout.Pdf/Chuvadi.Layout.Pdf.csproj` |
| `print-pdf-raster-v*` | Chuvadi.Print.Pdf.Raster (staged, see below) | `staging/Chuvadi.Print.Pdf.Raster/Chuvadi.Print.Pdf.Raster.csproj` |
| `print-pdf-vector-v*` | Chuvadi.Print.Pdf.Vector (staged, see below) | `staging/Chuvadi.Print.Pdf.Vector/Chuvadi.Print.Pdf.Vector.csproj` |

Chuvadi.Docs.Conversion has no tag of its own: it rides on `docs-v*`. Chuvadi.Slides.Legacy rides on `slides-v*`.
Chuvadi.Print.Windows, .Ipp and .Remote ride on `print-v*`. Chuvadi.Sheets.Legacy and Chuvadi.Docs.Legacy have their
own tags (D-437). For every prefix (IQ8, D-429) the workflow refuses the tag when any `<Version>` of the packages it
releases differs from the tag version. An unknown prefix stops with "Unrecognized tag prefix".

**Release notes.** The GitHub release body is the `## <version>` section of each released package's
`src/<package>/CHANGELOG.md` (the heading must start with the exact tag version, for example `## 1.0.0 (date)`),
not the generated list of every pull request since the previous tag. If no section is found, the body is a one-line
pointer to the changelog. Write the section before you tag.

**Staged packages** (`layout-pdf-v*`, `print-pdf-raster-v*`, `print-pdf-vector-v*`). Chuvadi.Layout.Pdf, Chuvadi.Print.Pdf.Raster and Chuvadi.Print.Pdf.Vector live in
`staging/`, outside `Chuvadi.slnx`, because they need the Chuvadi.Pdf packages, which come from the separate
chuvadi-pdf repository. For these three tags the workflow, after building and testing the whole solution:

1. reads `ChuvadiPdfVersion` from the project (Layout.Pdf: `staging/src/Chuvadi.Layout.Pdf/ChuvadiPdf.props`;
   Raster and Vector: `staging/<package>/ChuvadiPdf.props`, which the `.csproj` imports);
2. runs `tools/chuvadi-pdf/fetch.sh <version> <folder>`, which downloads the 34 Chuvadi.Pdf packages of the
   chuvadi-pdf GitHub release `v<version>` and the font packages that release needs (Chuvadi.Fonts 1.0.0 by default; the
   list is `hashes/<version>.fonts` when it exists) from our own `fonts-v*` and `fonts-liberation-v*` releases, and checks every
   file against the hashes pinned in `tools/chuvadi-pdf/hashes/` (`<version>.sha256` and one `<font name>.sha256` per font package).
   A missing hash file, a missing asset or a different hash stops the release. With the repository secret
   `CHUVADI_PDF_READ_TOKEN` set (a read-only token, needed once chuvadi-pdf is private), the downloads use `gh` with it;
   without it they are anonymous. Chuvadi.* never comes from nuget.org;
3. builds and tests the staged project with `-p:RestoreConfigFile=<folder>/nuget.ci.config`, which replaces the
   per-project `nuget.config` files, so a developer's local feed is not used;
4. checks that the `<Version>` matches the tag, packs it, and attaches only that nupkg. The release notes name the
   chuvadi-pdf version it was built against. The Chuvadi.Pdf packages are not repackaged: consumers take them
   from the chuvadi-pdf release.

**Moving to a new chuvadi-pdf release.** In one pull request: add `tools/chuvadi-pdf/hashes/<version>.sha256`
(the release's `SHA256SUMS.txt`, with every package downloaded and checked against it first), then change
`ChuvadiPdfVersion`. If that release needs other font packages than Chuvadi.Fonts 1.0.0 (3.33.0 and later need
Chuvadi.Fonts 1.1.0 and Chuvadi.Fonts.Liberation 1.0.0), also add `hashes/<version>.fonts` naming them, and one
`hashes/<name>.sha256` for each font package not yet pinned (read the needed versions from the nuspec of the
Chuvadi.Pdf.Authoring, .Forms and .Rendering.Raster packages). Keep the older hash files; a staged project can still be rebuilt against them. A staged package
whose version is stable (no hyphen) and depends on a pre-release Chuvadi.Print gets NuGet warning NU5104, an error under
TreatWarningsAsErrors. NuGet allows the dependency; Raster and Vector turn the warning off on purpose (their `.csproj`
says why), and each new Print release candidate needs a new Raster and Vector release built against it.
Chuvadi.Print 1.0.0 is stable, so a staged package built against it gets no NU5104. Chuvadi.Print.Pdf.Raster 0.2.2,
built against 1.0.0-rc.8, needs no new release: its dependency is "1.0.0-rc.8 or later", which 1.0.0 meets.

A longer prefix is listed before a shorter one that it starts with (`layout-documents-v*`,
`layout-docs-v*`, `layout-sheets-v*`, `layout-fonts-v*` and `layout-markup-v*` before `layout-v*`), so each tag
resolves to exactly one package set. (`layout-docs-v*` cannot match `layout-documents-v…`, and `fonts-v*` cannot
match `layout-fonts-v…`: a case pattern matches from the start.)

## Release order

A package must be released after the packages it depends on (read from the `.csproj` files):

| Package | Depends on |
|---|---|
| Zip, Markup, Sheets, Docs, Print, Slides, Mail.Mapi, Pim, Fonts, OpenType | nothing in this repo |
| Print.Windows, Print.Ipp, Print.Remote | Print (released with it) |
| Slides.Legacy | Slides (released with it) |
| Fonts.Liberation | Fonts |
| Structured, Zip.SevenZip, Zip.Rar | Zip |
| Sheets.Legacy | Sheets |
| Docs.Conversion | Docs, Markup (released with Docs, so `docs-v*` goes after `markup-v*`) |
| Docs.Legacy | Docs |
| Text.Shaping | OpenType |
| Layout | Fonts, Fonts.Liberation |
| Layout.Docs | Layout, Docs |
| Layout.Sheets | Layout, Sheets |
| Layout.Fonts | Fonts, Fonts.Liberation |
| Layout.Markup | Layout, Markup |
| Layout.Documents | Layout, Layout.Docs, Layout.Sheets, Layout.Markup |
| Layout.Pdf (staged) | Layout, and the pinned Chuvadi.Pdf release (its hashes in `tools/chuvadi-pdf/hashes/`) |
| Print.Pdf.Raster, Print.Pdf.Vector (staged) | the `print-v*` release they are built against, and the pinned Chuvadi.Pdf release |

Tags go out in waves of at most three (IQ9, D-431): four or more tags in one push start no workflow runs at all.
Create the wave's signed tags on the merge commit (by its SHA), push them together in one push, watch each tag's
Release run to the end, check each release's assets, and start the next wave only when the whole wave is green. The D-428 train used six waves:

1. `zip-v1.1.0`, `markup-v2.0.0`, `layout-v0.3.2`
2. `sheets-v2.3.0`, `print-v1.0.0-rc.8`, `structured-v0.1.0`
3. `docs-v2.5.0`, `sheets-legacy-v0.1.0`, `zip-sevenzip-v0.1.0`
4. `docs-legacy-v0.1.0`, `layout-sheets-v0.3.2`, `zip-rar-v0.1.0`
5. `layout-documents-v0.3.2`, `print-pdf-vector-v0.1.0`, `print-pdf-raster-v0.2.2`
6. `slides-v1.0.0`, `mail-mapi-v0.1.0`, `pim-v0.1.0`

After the train: `print-pdf-vector-v0.1.1` (the trim and AOT metadata), then Print 1.0.0 in two waves of one tag
each, both on the merge commit of PR #156: `print-v1.0.0`, then `print-pdf-vector-v0.2.0` (2026-12-31).

(Already released before the train, latest first: `docs-v2.4.1`, `sheets-v2.2.1`, `zip-v1.0.2`, `print-v1.0.0-rc.6`,
`fonts-v1.2.0`, `layout-v0.3.1` with `layout-docs-v0.3.1`, `layout-sheets-v0.3.1`, `layout-documents-v0.3.1`,
`layout-markup-v0.1.1` and `layout-pdf-v0.1.1`, `print-pdf-raster-v0.2.1`, `layout-fonts-v0.2.0`, `markup-v1.2.0`,
`fonts-liberation-v1.0.0`, `opentype-v0.1.0`; the list with sizes and digests is docs/COMPATIBILITY.md. Not tagged yet:
`text-shaping-v0.1.0`. Print was in release-candidate state until `print-v1.0.0`.)
Create each tag
on a commit whose `release.yml` already knows the prefix: a tag runs the workflow file that exists
AT the tagged commit.

## One-time setup

1. **GPG key for signed tags** (proves releases came from you):
   ```
   gpg --full-generate-key                  # if you don't have one
   git config user.signingkey <KEY_ID>
   ```
   Upload the public key to GitHub (Settings → SSH and GPG keys) so tags show "Verified".

2. **Code-signing certificate for the NuGet package** (optional). Obtain a code-signing
   certificate (PFX) from a CA trusted by NuGet.org, then add two repository secrets:
   - `SIGNING_CERT_PFX_BASE64` — `base64 -w0 your-cert.pfx`
   - `SIGNING_CERT_PASSWORD`

   Without these secrets the signing step is skipped; the release does not fail.

3. **No nuget.org, ever (D-726).** Chuvadi is commercial: releases are GitHub release attachments and the owner's
   local feed only. The workflow has no nuget.org push step and needs no `NUGET_API_KEY`.

## Cutting a release

1. Update `<Version>` in the package's `.csproj` (for `docs-v*`: in BOTH Docs and
   Docs.Conversion) and add a `CHANGELOG.md` entry.
2. Commit and merge through a pull request, then create a **signed** tag on main and push it:
   ```
   git tag -s <prefix>-vX.Y.Z -m "<prefix>-vX.Y.Z"
   git push origin <prefix>-vX.Y.Z
   ```
   Then wait for its run (two separate steps):
   ```
   gh run list --workflow release.yml --branch <prefix>-vX.Y.Z --limit 1
   gh run watch <run id> --exit-status
   ```
3. The `Release` workflow builds, runs the full test suite, packs, signs the package(s)
   (when the certificate secrets are configured), writes `SHA256SUMS.txt` and attaches the `.nupkg` file(s)
   and `SHA256SUMS.txt` to a GitHub release.
4. Check the release: download each asset, hash it yourself, and compare with `SHA256SUMS.txt` (on releases cut after
   the checksum step merged) and with the row you add to docs/COMPATIBILITY.md.

**`SHA256SUMS.txt`.** The release workflow writes one line per attached nupkg, `<lowercase sha256>  <file name>`
(two spaces), after signing, and checks the file with `sha256sum --check --strict` before the release is created. A
consumer verifies a download with `sha256sum -c SHA256SUMS.txt` in the folder that holds the nupkg(s). Releases cut before this
step existed have no such file; their digests are in docs/COMPATIBILITY.md. The file is the same for every release
of a tag, so a tag that releases several packages (`docs-v*`, `print-v*`) lists all of them.

## Verifying a release (consumers)

```
git verify-tag sheets-v1.7.0                       # tag signature
dotnet nuget verify Chuvadi.Sheets.1.7.0.nupkg     # package signature (when signed)
```
