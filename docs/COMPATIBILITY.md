# Compatibility: what is released, and what depends on what

For consumers of the Chuvadi packages (the Chuvadi Reader, other apps). **Updated at every release**, in a docs-only PR after the release is checked. Every size and SHA-256 below was computed from the downloaded release asset (each file downloaded from its release page and hashed again; nothing was copied from a note). The rows for the 30 releases from 2026-11-17 to 2026-12-08 (train D-428 and the 12 releases before it) were downloaded and hashed on 2026-12-08, and every one agrees with its release's `SHA256SUMS.txt`; the earlier rows were computed on 2026-11-15 and 2026-11-16 and are carried over unchanged. The Chuvadi.Print 1.0.0, Chuvadi.Print.Pdf.Vector 0.2.0 and Chuvadi.Print.Pdf.Vector 0.1.1 rows were downloaded and hashed on 2026-12-31, and each agrees with its release's `SHA256SUMS.txt`. Last updated 2026-12-31, main `7cf70eb`.

- **How packages are delivered:** a `.nupkg` attached to the GitHub release of its tag. Nothing is on nuget.org (D-46). Use the package from a local feed. Recent release tags are signed; the packages themselves are not signed (no certificate).
- **Checksums:** releases cut after the checksum step merged (see RELEASING.md) also carry `SHA256SUMS.txt` next to the nupkgs (`sha256sum -c SHA256SUMS.txt`). Earlier releases have no such file; their digests are in this document.
- **Tags:** one tag per package, `<name>-vX.Y.Z`. Three tags release more than one package: `docs-v*` releases Chuvadi.Docs and Chuvadi.Docs.Conversion, `slides-v*` releases Chuvadi.Slides and Chuvadi.Slides.Legacy, and `print-v*` releases the four Print packages.
- **Release page:** `https://github.com/arunshivab/chuvadi/releases/tag/<tag>`.
- **Frameworks:** every package targets plain `net10.0`.
- **Third-party dependencies:** none, in any package. The only dependencies are the Chuvadi packages named in the tables. Chuvadi.Layout.Pdf, Chuvadi.Print.Pdf.Raster and Chuvadi.Print.Pdf.Vector depend on packages of Chuvadi.Pdf, which is our own, separate repository (arunshivab/chuvadi-pdf).
- **Licences:** proprietary (Sthraas Intelligence Pvt Ltd) from each package's first release after the licence change: every nuspec has `<license type="file">LICENSE</license>`, with `LICENSE` at the package root. Releases before it are MIT (the three font packs `MIT AND OFL-1.1`, Text.Shaping `MIT AND Unicode-3.0`); the fonts and the Unicode data keep their own licences.

## Latest release of each package

| Package | Version | Tag | Asset | Size (bytes) | SHA-256 | Depends on |
|---|---|---|---|---|---|---|
| Chuvadi.Sheets | 2.3.0 | `sheets-v2.3.0` | `Chuvadi.Sheets.2.3.0.nupkg` | 482,031 | `da84416bb778c19d92a23e8241e58042ec04efc958897d15dad20dba557ee25c` | nothing |
| Chuvadi.Sheets.Legacy | 0.1.0 | `sheets-legacy-v0.1.0` | `Chuvadi.Sheets.Legacy.0.1.0.nupkg` | 43,608 | `a062e3b0ec32eb9fef5478b2baa98f2e6d27b1cb423694a37c836d2e6cadc447` | Chuvadi.Sheets 2.3.0 or later |
| Chuvadi.Docs | 2.5.0 | `docs-v2.5.0` | `Chuvadi.Docs.2.5.0.nupkg` | 562,837 | `2402a28b4d4a948776b9f61c3f4bcaccf6edd20030ddf553a2088afc1a9fc723` | nothing |
| Chuvadi.Docs.Conversion | 2.5.0 | `docs-v2.5.0` | `Chuvadi.Docs.Conversion.2.5.0.nupkg` | 116,777 | `8f83b070fb0d1f8c8cd5ba2446d050a65952c80f76d8ff28ccf392085aa4f649` | Chuvadi.Docs 2.5.0 or later, Chuvadi.Markup 2.0.0 or later |
| Chuvadi.Docs.Legacy | 0.1.0 | `docs-legacy-v0.1.0` | `Chuvadi.Docs.Legacy.0.1.0.nupkg` | 93,485 | `2dc2019e085d1ed266cba154bc6fe57051882f120d6885d53ae28c5c419141b6` | Chuvadi.Docs 2.5.0 or later |
| Chuvadi.Slides | 1.0.0 | `slides-v1.0.0` | `Chuvadi.Slides.1.0.0.nupkg` | 268,119 | `f2c5c86806e379e703f8ed4046aeb2384f861f57d46a4b237b5aaade048cdb2e` | nothing |
| Chuvadi.Slides.Legacy | 1.0.0 | `slides-v1.0.0` | `Chuvadi.Slides.Legacy.1.0.0.nupkg` | 54,728 | `832c34b1b38fdc32a5914a3dcfa563e173ba1d5680719d67472b98e8541861ff` | exactly Chuvadi.Slides 1.0.0 |
| Chuvadi.Markup | 2.0.0 | `markup-v2.0.0` | `Chuvadi.Markup.2.0.0.nupkg` | 222,257 | `171a82d578032c8e645375f24dcfeb94a3cba61d70e170de6852bb815c87a73e` | nothing |
| Chuvadi.Zip | 1.1.0 | `zip-v1.1.0` | `Chuvadi.Zip.1.1.0.nupkg` | 83,866 | `a2544017bcd1a60f1f8210c91c7ee0f331475f4d6e7ab2ed617bd7686c4a5f4f` | nothing |
| Chuvadi.Zip.SevenZip | 0.1.0 | `zip-sevenzip-v0.1.0` | `Chuvadi.Zip.SevenZip.0.1.0.nupkg` | 18,901 | `69d43180f002bd91f45fe7dbcb5917017b8ffaa8ea4e3b9b0a13a7dae4185d8b` | Chuvadi.Zip 1.1.0 or later |
| Chuvadi.Zip.Rar | 0.1.0 | `zip-rar-v0.1.0` | `Chuvadi.Zip.Rar.0.1.0.nupkg` | 15,984 | `9c1880a91d505df7e604103c415892189a06ef61ba7042b6b0973088801bc12c` | Chuvadi.Zip 1.1.0 or later |
| Chuvadi.Mail.Mapi | 0.1.0 | `mail-mapi-v0.1.0` | `Chuvadi.Mail.Mapi.0.1.0.nupkg` | 83,864 | `01be0ffc51adf1257432661c765fb0c5c83f4c052a1ecf664a6263fdf23a39af` | nothing |
| Chuvadi.Pim | 0.1.0 | `pim-v0.1.0` | `Chuvadi.Pim.0.1.0.nupkg` | 107,281 | `a0a26f690f97fcb94af0f6e7417bd8208b11c1586f95bd41c64de75f8ec3fcf0` | nothing |
| Chuvadi.Structured | 0.1.0 | `structured-v0.1.0` | `Chuvadi.Structured.0.1.0.nupkg` | 37,030 | `ac4c76adb37439550c5e7254626848c242e8e716e335325806aba180032ec8c5` | Chuvadi.Zip 1.1.0 or later |
| Chuvadi.Fonts | 1.2.0 | `fonts-v1.2.0` | `Chuvadi.Fonts.1.2.0.nupkg` | 2,500,982 | `9effde2fe5a14236d5224a379d21a451ed6c059804cc680e6d4ff843a2068c56` | nothing |
| Chuvadi.Fonts.Liberation | 1.0.0 | `fonts-liberation-v1.0.0` | `Chuvadi.Fonts.Liberation.1.0.0.nupkg` | 2,434,535 | `6f4eb33e671dd8d9d5a2c2b4c238f333ac6b1216a8de3b8ad868a2a1d6540ba2` | Chuvadi.Fonts 1.1.0 or later |
| Chuvadi.OpenType | 0.1.0 | `opentype-v0.1.0` | `Chuvadi.OpenType.0.1.0.nupkg` | 73,387 | `f7664fdbe54e5f7122f53eb7807cc16f755e59a47221f49e9736788349b010b3` | nothing |
| Chuvadi.Layout | 0.3.2 | `layout-v0.3.2` | `Chuvadi.Layout.0.3.2.nupkg` | 262,353 | `6a50b8f5b0ebf1aec7f0353002f431e991daed92be8ffc9478407954e28960e4` | Chuvadi.Fonts.Liberation 1.0.0 or later, Chuvadi.Fonts 1.2.0 or later |
| Chuvadi.Layout.Docs | 0.3.1 | `layout-docs-v0.3.1` | `Chuvadi.Layout.Docs.0.3.1.nupkg` | 39,678 | `6ca0d0a542a7c1d5f15674295c1b824a00d8d77f11a759ca9cd18ad181769396` | Chuvadi.Docs 2.4.1 or later, Chuvadi.Layout 0.3.1 or later |
| Chuvadi.Layout.Sheets | 0.3.2 | `layout-sheets-v0.3.2` | `Chuvadi.Layout.Sheets.0.3.2.nupkg` | 29,816 | `445475e66b629c4c218a5f01956548ac6e0234d5d4a6584d1b49f8cd4892f079` | Chuvadi.Layout 0.3.2 or later, Chuvadi.Sheets 2.3.0 or later |
| Chuvadi.Layout.Documents | 0.3.2 | `layout-documents-v0.3.2` | `Chuvadi.Layout.Documents.0.3.2.nupkg` | 10,654 | `a909ba7c197cab48194384f005ca5aa01eb47350adf6e6b937d1a221293f4823` | Chuvadi.Layout.Docs 0.3.1 or later, Chuvadi.Layout.Markup 0.1.1 or later, Chuvadi.Layout.Sheets 0.3.2 or later, Chuvadi.Layout 0.3.2 or later |
| Chuvadi.Layout.Fonts | 0.2.0 | `layout-fonts-v0.2.0` | `Chuvadi.Layout.Fonts.0.2.0.nupkg` | 1,795,571 | `d07bca5b7084e3c47923af7bc54286fd73cb31eaf1d9a6753b3c4e5c1068e327` | Chuvadi.Fonts 1.1.0 or later, Chuvadi.Fonts.Liberation 1.0.0 or later |
| Chuvadi.Layout.Markup | 0.1.1 | `layout-markup-v0.1.1` | `Chuvadi.Layout.Markup.0.1.1.nupkg` | 66,719 | `2d9026260560d3a6aac1f4ffe3a3381c4f8b2b9a2b7a9ab5a1d3b64e8b38e7e6` | Chuvadi.Layout 0.3.1 or later, Chuvadi.Markup 1.2.0 or later |
| Chuvadi.Layout.Pdf | 0.1.1 | `layout-pdf-v0.1.1` | `Chuvadi.Layout.Pdf.0.1.1.nupkg` | 20,325 | `01aaeb5ec088d12caacad519c92f7a5f96d0576b073f0e23010ec15b30c299e1` | Chuvadi.Layout 0.3.1 or later; Chuvadi.Pdf.Authoring, Chuvadi.Pdf.Documents, Chuvadi.Pdf.Graphics, Chuvadi.Pdf.Rendering, Chuvadi.Pdf.Svg and Chuvadi.Pdf.Text.Shaping 3.31.2 or later, below 4.0.0 |
| Chuvadi.Print | 1.0.0 | `print-v1.0.0` | `Chuvadi.Print.1.0.0.nupkg` | 107,873 | `ac52c0f9850b6077efc7ee88d85c72df7f7845f9fc8c9c0f2e83a28a59b67de5` | nothing |
| Chuvadi.Print.Ipp | 1.0.0 | `print-v1.0.0` | `Chuvadi.Print.Ipp.1.0.0.nupkg` | 104,736 | `1dc4a3ae2cc1c707527879838e73ce7a7921feb9d391cf2afa3ffdfd2470990d` | Chuvadi.Print 1.0.0 or later |
| Chuvadi.Print.Remote | 1.0.0 | `print-v1.0.0` | `Chuvadi.Print.Remote.1.0.0.nupkg` | 87,451 | `f24674b0f0e9c0a39d7a6830707068b2e8ffe7f86db135759c1e8cad9427c98d` | Chuvadi.Print 1.0.0 or later |
| Chuvadi.Print.Windows | 1.0.0 | `print-v1.0.0` | `Chuvadi.Print.Windows.1.0.0.nupkg` | 89,582 | `346f6327177995e5e20954d009579f3f0e11ca11f2901104df644ec40cd8a1ff` | Chuvadi.Print 1.0.0 or later |
| Chuvadi.Print.Pdf.Raster | 0.2.2 | `print-pdf-raster-v0.2.2` | `Chuvadi.Print.Pdf.Raster.0.2.2.nupkg` | 19,526 | `48a7b1fc47c3f49fc0db1fd6708efd0643bd669fc85eddea2ee253ced738c356` | Chuvadi.Print 1.0.0-rc.8 or later; Chuvadi.Pdf.Operations and Chuvadi.Pdf.Rendering 3.32.0 or later, below 4.0.0 |
| Chuvadi.Print.Pdf.Vector | 0.2.0 | `print-pdf-vector-v0.2.0` | `Chuvadi.Print.Pdf.Vector.0.2.0.nupkg` | 38,738 | `1b7354f1702968e5144249f5f1ae3267b853704807eaf3f889e3eabbadde57ae` | Chuvadi.Print 1.0.0 or later; Chuvadi.Pdf.Operations, Chuvadi.Pdf.Rendering and Chuvadi.Pdf.Rendering.DisplayList 3.35.0 or later, below 4.0.0 |

The four Print packages are released together under one tag and one version; so are Chuvadi.Slides and Chuvadi.Slides.Legacy, and Chuvadi.Docs and Chuvadi.Docs.Conversion. Chuvadi.Print.Windows loads on every platform but works only on Windows. "Depends on" is read from each package's nuspec; a version is the lowest that works, except where it says "exactly".

Chuvadi.Pdf: the latest release is 3.36.0 (repository chuvadi-pdf, tag `v3.36.0`). The packages above use 3.31.2 (Layout.Pdf), 3.32.0 (Print.Pdf.Raster) and 3.35.0 (Print.Pdf.Vector) as their lowest versions, and nothing here has been built against 3.36.0 yet. The 34 packages of releases 3.32.0, 3.32.1, 3.33.0 and 3.34.0 were downloaded and hashed again; each hash agrees with that release's `SHA256SUMS.txt`. For 3.35.0, the hashes pinned in `tools/chuvadi-pdf/hashes/3.35.0.sha256` agree line for line with that release's `SHA256SUMS.txt` (checked 2026-12-08), and the release workflow checks every downloaded package against the pinned hashes before it builds.

## Not released yet

Versions are what `main` carries. A package listed here has no release page and no asset.

| Package | Version on main | Waiting for | Depends on |
|---|---|---|---|
| Chuvadi.Text.Shaping | 0.1.0 | `text-shaping-v0.1.0` (on hold; no tag exists) | Chuvadi.OpenType |

## Older releases

Each is a single `.nupkg` on its release page. Use the latest row above unless you need a specific older version.

| Tag | Asset | Size (bytes) | SHA-256 |
|---|---|---|---|
| `sheets-v2.2.1` | `Chuvadi.Sheets.2.2.1.nupkg` | 380,242 | `c512a99566e4a3adc59d0e805ad87a53bd54e9044bad9720c74cbc04b23cb2a2` |
| `sheets-v2.2.0` | `Chuvadi.Sheets.2.2.0.nupkg` | 367,408 | `94f295ca6fa23ecfa503c8d4d1d3018dfd0359c60f1b50be9aaa4c5e954f1e81` |
| `sheets-v2.1.0` | `Chuvadi.Sheets.2.1.0.nupkg` | 365,386 | `59b25072363b9928163918e6e2b0121258bbd92959de61b3da698b5b90d94c84` |
| `sheets-v2.0.5` | `Chuvadi.Sheets.2.0.5.nupkg` | 357,311 | `338cfdafdcf79fb8247a73c6d2ef2732b01f17e06a6e38817a22dc39f7fd6ad2` |
| `sheets-v2.0.4` | `Chuvadi.Sheets.2.0.4.nupkg` | 354,835 | `9b777e9518494a0531e25742c1f3fb7f8633dd9dabf44fa083cc44d0dd345d90` |
| `sheets-v2.0.3` | `Chuvadi.Sheets.2.0.3.nupkg` | 354,435 | `d881103552906ec30b1a0eada45f81b580c880dc568626c127ee2cab50589a3c` |
| `sheets-v2.0.2` | `Chuvadi.Sheets.2.0.2.nupkg` | 353,606 | `a137b5c84c431afdc6e872768fb4d79211e0fca9b0e8ee28f35c976db5944f99` |
| `sheets-v2.0.1` | `Chuvadi.Sheets.2.0.1.nupkg` | 352,515 | `417f537f74826deeb8cd14492441800243b45df9e714cd9ce6daf9138571c253` |
| `sheets-v2.0.0` | `Chuvadi.Sheets.2.0.0.nupkg` | 346,714 | `17d0d0beefc09b60da9c2a472a1a42ac5040579aebb28ac7a95926a9e2db137a` |
| `sheets-v1.8.0` | `Chuvadi.Sheets.1.8.0.nupkg` | 344,173 | `0afe6f38d7e40c7fc91606103e84ebd802021d696c3df145eeb72edd831a270a` |
| `sheets-v1.7.0` | `Chuvadi.Sheets.1.7.0.nupkg` | 343,716 | `30f260c9c72e263ebcae5f465631a154f11dc6745eefa25d5a930aedb460040e` |
| `sheets-v1.2.0` | `Chuvadi.Sheets.1.2.0.nupkg` | 158,293 | `e07b053180d3549c484ded85fa8786b246abcdbdca1502b0df2acf56f59d45bd` |
| `sheets-v1.1.2` | `Chuvadi.Sheets.1.1.2.nupkg` | 124,433 | `daaebe4702139fdd6b74ee97e225094e10f8762861a54fd6949ac43a618dc8d4` |
| `sheets-v1.1.1` | `Chuvadi.Sheets.1.1.1.nupkg` | 123,944 | `d51bb7850bb68b53a08bd1d4629d61eeb9bbd3848bd7db76f5985d199a1ad42a` |
| `docs-v2.4.1` | `Chuvadi.Docs.2.4.1.nupkg` | 419,655 | `a1aa294235694e33a6910d4fb3c526406569d06e1a07446feaaa775b5f4b91ab` |
| `docs-v2.4.0` | `Chuvadi.Docs.2.4.0.nupkg` | 415,069 | `a3fd9fe3443f993dc09ae388bfc690b719a2f69ffa77408b0b64612ba191fa8c` |
| `docs-v2.3.0` | `Chuvadi.Docs.2.3.0.nupkg` | 409,286 | `a72323c036c09f16bd4c0ba55dd68ef472ce5897ab5320a61091ff3564a6eb92` |
| `docs-v2.2.0` | `Chuvadi.Docs.2.2.0.nupkg` | 403,868 | `69c6451c188a169adf2fbfcf694a760204800699e2bee6227b3a7a329a0ee47d` |
| `docs-v2.1.0` | `Chuvadi.Docs.2.1.0.nupkg` | 391,512 | `687703a2605f3cf2ea5eab4ac12d3efde40d85c6873a2848f72ce0d556fff67f` |
| `docs-v2.0.0` | `Chuvadi.Docs.2.0.0.nupkg` | 362,339 | `35e4ddb3d7bac2cd5d78ac90ab437e2a92038a97777f506870b12a4891e1d087` |
| `docs-v1.5.1` | `Chuvadi.Docs.1.5.1.nupkg` | 273,471 | `102b682a5820110cd547ea648db6d87dedbf57906ef33d2a1a26730c4df1c265` |
| `docs-v1.4.0` | `Chuvadi.Docs.1.4.0.nupkg` | 232,723 | `cd933e8bde259ac00f0b363898deaa4b2f105433dad9461cb272903553bc37ab` |
| `docs-v1.3.0` | `Chuvadi.Docs.1.3.0.nupkg` | 179,141 | `dc8d1c6143c6970baed8ecb02e95eb0d55d90996a3e02cef9b026e4e0fd818f9` |
| `docs-v1.2.0` | `Chuvadi.Docs.1.2.0.nupkg` | 137,599 | `e5e4d5d4471ac639bcd51dd767c98f7e2a6012cd16524a6bc794547dbad7b6f5` |
| `docs-v1.1.0` | `Chuvadi.Docs.1.1.0.nupkg` | 85,203 | `a90463271109004816167f256d24db2059fcb431653a3b5158dd9e45120ad2b9` |
| `docs-v1.0.0` | `Chuvadi.Docs.1.0.0.nupkg` | 59,146 | `9537b471c4f2ea7f203a8ad40237a301a0119934206beea5e65841dd32128f90` |
| `docs-v2.4.1` | `Chuvadi.Docs.Conversion.2.4.1.nupkg` | 70,044 | `7e4467c7f02d6639f491b47c0b05b499866b1566166f3b963e6e696f1e8e3aec` |
| `docs-v2.4.0` | `Chuvadi.Docs.Conversion.2.4.0.nupkg` | 70,031 | `5b09a5d20ce9d9f5bf602b1f1deee057b32ef2d37848eb10948fc979903e756b` |
| `docs-v2.3.0` | `Chuvadi.Docs.Conversion.2.3.0.nupkg` | 70,032 | `c843612ec2c776c512f8d6fe4f40bbd6f08ff0db642beb874d8b26a4111ad3ad` |
| `docs-v2.2.0` | `Chuvadi.Docs.Conversion.2.2.0.nupkg` | 70,042 | `6c2bfcaf0e7acdf114af083169af50653b37b2c995f5ef525dc18acfa2cceb27` |
| `docs-v2.1.0` | `Chuvadi.Docs.Conversion.2.1.0.nupkg` | 70,264 | `04229f91b21c40bc54877b27d9f82247078bcd96efd900ae62c4daae1bc4372a` |
| `docs-v2.0.0` | `Chuvadi.Docs.Conversion.2.0.0.nupkg` | 70,265 | `5a4d530af2fa67264eeb2f83cb2b376222d3948199b1de800f25873efad2f1c7` |
| `markup-v1.2.0` | `Chuvadi.Markup.1.2.0.nupkg` | 210,834 | `4679c4b88f3d55698a64805a40b61d9f57219ba2adbc229916d006bbf69632c7` |
| `markup-v1.1.0` | `Chuvadi.Markup.1.1.0.nupkg` | 207,954 | `b5abe40df907715d333eca216b26bd89f2e8688d6ff87390cb86df8cbe26950e` |
| `markup-v1.0.0` | `Chuvadi.Markup.1.0.0.nupkg` | 197,659 | `3257478005d2a159e8cf9d88899876dd75a419b8d2cd7d7d6b6754f9213a4192` |
| `zip-v1.0.2` | `Chuvadi.Zip.1.0.2.nupkg` | 53,032 | `de04136613f26bda3fa2ccf45e1a55ddd0f38fa488d831d088a0e0ccbb8fcc10` |
| `zip-v1.0.1` | `Chuvadi.Zip.1.0.1.nupkg` | 51,702 | `c9dc8b358fdd57597b22c123de504c52dbd51e07bdfaacc08be81d6678c0a7b0` |
| `zip-v1.0.0` | `Chuvadi.Zip.1.0.0.nupkg` | 51,674 | `e019f9b61d48d705e9b8e81e3ca8bcbb3114056b2127f4e9ea2af0aa51110104` |
| `fonts-v1.1.0` | `Chuvadi.Fonts.1.1.0.nupkg` | 1,910,511 | `e6f5ffa6061dbab3d472c100e1e91846b33af485d2d2cb7a956902834d1f742c` |
| `fonts-v1.0.0` | `Chuvadi.Fonts.1.0.0.nupkg` | 1,908,123 | `c15a82d1caa3d70f3e2abe16dd94201ea1d3dae91764735a19ffa7398c37f5fe` |
| `layout-v0.3.1` | `Chuvadi.Layout.0.3.1.nupkg` | 250,308 | `b76fdd8166a26ca0731b0807317b97a90b6e907bd2d0dd4afd47d2f1a9dbf113` |
| `layout-v0.3.0` | `Chuvadi.Layout.0.3.0.nupkg` | 247,865 | `fc2fd8691dccff89006f96f741c1d3ae089978557e02cd99855a8b45563146bf` |
| `layout-v0.2.0` | `Chuvadi.Layout.0.2.0.nupkg` | 248,125 | `6b763363818008a8754230fa283cc3b7e3cefa16a5283eaea3cb1d5ab717c159` |
| `layout-v0.1.0` | `Chuvadi.Layout.0.1.0.nupkg` | 243,576 | `60986a652e66e25911ec1b37cd1cc227c028fa54c678177cc204566ec0b38fb9` |
| `layout-docs-v0.3.0` | `Chuvadi.Layout.Docs.0.3.0.nupkg` | 39,466 | `3e88a6c8dd7ab01868c70d64ab43ef1a7b63ba5439bd8210db87690ce89d4372` |
| `layout-docs-v0.2.0` | `Chuvadi.Layout.Docs.0.2.0.nupkg` | 39,526 | `8441f9bbde19f1255b0467626ade50fb13e98ab42a8113ebc48097648f766d25` |
| `layout-docs-v0.1.0` | `Chuvadi.Layout.Docs.0.1.0.nupkg` | 40,094 | `08ca2440fdc9e7250ce12aebd877c6207737eb78a15d5749c4bb185008fe3138` |
| `layout-sheets-v0.3.1` | `Chuvadi.Layout.Sheets.0.3.1.nupkg` | 29,553 | `a62a167b661c20e11c3b1bc486cdfbbc8d0aa020b5448594bf06f1022ced0866` |
| `layout-sheets-v0.3.0` | `Chuvadi.Layout.Sheets.0.3.0.nupkg` | 29,097 | `29de5193c54a8943149c64efa56fb24821187b37dbdbc007881e32ed05e9e365` |
| `layout-sheets-v0.2.0` | `Chuvadi.Layout.Sheets.0.2.0.nupkg` | 29,124 | `2de81ccc8969966fedf1a8ae7143adadf8bb795463a4c7138061a7c85a488c21` |
| `layout-sheets-v0.1.0` | `Chuvadi.Layout.Sheets.0.1.0.nupkg` | 28,718 | `4f83d4e68f0c28955987de2729c5677868b176765841b0d863bbe47a3ee27497` |
| `layout-documents-v0.3.1` | `Chuvadi.Layout.Documents.0.3.1.nupkg` | 8,013 | `3570377d684119d11cf9e858d8c9da38da8ae13a4e9a5a371b80fed7a363ec37` |
| `layout-documents-v0.3.0` | `Chuvadi.Layout.Documents.0.3.0.nupkg` | 8,001 | `9eaaf1b50ab921746dc6cf3e301e47ec0415362d6b6639089f0794cbd43509a2` |
| `layout-documents-v0.2.0` | `Chuvadi.Layout.Documents.0.2.0.nupkg` | 8,000 | `27d1a33639c17ed6cf7864407287af7e00c31006acaf19c27cc0f0d29cd3d400` |
| `layout-documents-v0.1.0` | `Chuvadi.Layout.Documents.0.1.0.nupkg` | 7,704 | `a0a70b5c6cb87dff7453d7a1dcc7749196e035fb58bbcaf1c499760b21f5a6da` |
| `layout-fonts-v0.1.0` | `Chuvadi.Layout.Fonts.0.1.0.nupkg` | 4,213,184 | `6634b45667083354a7505da3d2ade4c8bcde951ff26b1e2f530ebd015ac03cc4` |
| `layout-markup-v0.1.0` | `Chuvadi.Layout.Markup.0.1.0.nupkg` | 66,751 | `374ac6c0fb8da9a717c2dba58140790fbddd7c284ca8c60477a438b23f9eccf3` |
| `layout-pdf-v0.1.0` | `Chuvadi.Layout.Pdf.0.1.0.nupkg` | 20,315 | `f20601c8df31c30126f3700da076586be7321f571de8046fbec2ff5ec0e59333` |
| `print-v1.0.0-rc.8` | `Chuvadi.Print.1.0.0-rc.8.nupkg` | 87,530 | `22f5aa08a21e8a1b8d939cca600e7568e789506286fbad7ee337c96b437e80d2` |
| `print-v1.0.0-rc.6` | `Chuvadi.Print.1.0.0-rc.6.nupkg` | 83,857 | `4d14b1fddf1725185ec10ea9d494cecfbbdaeafcfc4c1fb3dbb61bbf1c43dd99` |
| `print-v1.0.0-rc.5` | `Chuvadi.Print.1.0.0-rc.5.nupkg` | 83,187 | `6f27b84efd4e2d5e99186c6b1c9d4c16d83c058752aca5ae308dc4200a3529e6` |
| `print-v1.0.0-rc.4` | `Chuvadi.Print.1.0.0-rc.4.nupkg` | 81,305 | `97e2db629d68163887d30cde47c0ee154638720bc96d59b8d78f4ce442ba422d` |
| `print-v1.0.0-rc.3` | `Chuvadi.Print.1.0.0-rc.3.nupkg` | 78,489 | `9fb374bc2186d2cefcbd0430844270865f17faf6daec5333127b4f75fdcac039` |
| `print-v1.0.0-rc.2` | `Chuvadi.Print.1.0.0-rc.2.nupkg` | 58,543 | `252b6d10204d37069a35040ea89d58e1662a452c4e05fd90a0d8b90cd1049cbf` |
| `print-v1.0.0-rc.1` | `Chuvadi.Print.1.0.0-rc.1.nupkg` | 46,825 | `b04b706032d3d3de20afd9fbfa6a14a60846fb410aa237ba5e2c628d2dc2a321` |
| `print-v1.0.0-rc.8` | `Chuvadi.Print.Ipp.1.0.0-rc.8.nupkg` | 86,051 | `e648e2edf7655d6ff841b308ff23438c2327c222713fb5c45e95a74c9f60c6f6` |
| `print-v1.0.0-rc.6` | `Chuvadi.Print.Ipp.1.0.0-rc.6.nupkg` | 77,285 | `1b7203534078e0a73c6552166a429cd9b601516ae378160d65d57b0ba482bfbe` |
| `print-v1.0.0-rc.5` | `Chuvadi.Print.Ipp.1.0.0-rc.5.nupkg` | 75,633 | `21b304d2ecb00f551776c9e3703d56c49feb2db99ca53991bebcaf9056ae105d` |
| `print-v1.0.0-rc.4` | `Chuvadi.Print.Ipp.1.0.0-rc.4.nupkg` | 75,627 | `1f31f46a31b1bd06394a534d362dd7217ab8050c676e79d1e7aec080f4caf79b` |
| `print-v1.0.0-rc.3` | `Chuvadi.Print.Ipp.1.0.0-rc.3.nupkg` | 67,188 | `196df05f3babfbbcaa11da8f22ab59b34e25a32967e5ca46ceaac8edf11173db` |
| `print-v1.0.0-rc.2` | `Chuvadi.Print.Ipp.1.0.0-rc.2.nupkg` | 65,855 | `82304b782ce23ac5dcb3895e1fee31898abf3c22222f9f9c65c423fba68aa562` |
| `print-v1.0.0-rc.1` | `Chuvadi.Print.Ipp.1.0.0-rc.1.nupkg` | 46,199 | `ebbf36f247e57fd58fb23f3603bbce9ab9752594f24c5385f5eb2cb9f8931f65` |
| `print-v1.0.0-rc.8` | `Chuvadi.Print.Remote.1.0.0-rc.8.nupkg` | 82,868 | `b591dcc6450cc8026299946a985c7c9bfa8d4927fd0349fbed85c6ab707b3b68` |
| `print-v1.0.0-rc.6` | `Chuvadi.Print.Remote.1.0.0-rc.6.nupkg` | 81,635 | `b501196faf355e267000bc99b62fd68eda12e3c19c9fa856b127677ad7c55b81` |
| `print-v1.0.0-rc.5` | `Chuvadi.Print.Remote.1.0.0-rc.5.nupkg` | 81,636 | `a71736110e171595927913347c9b85cc22d704589275677e19c9fa45c7c9cf57` |
| `print-v1.0.0-rc.4` | `Chuvadi.Print.Remote.1.0.0-rc.4.nupkg` | 77,577 | `a2984be603e6a5cf948e8d803287603156266fa2572fcf7ab81b1a62f9ec60b3` |
| `print-v1.0.0-rc.3` | `Chuvadi.Print.Remote.1.0.0-rc.3.nupkg` | 77,310 | `894255e354efb3d00fc40c200f240f3ab3bce8e8cf44e4570fa3031d6c5d711b` |
| `print-v1.0.0-rc.2` | `Chuvadi.Print.Remote.1.0.0-rc.2.nupkg` | 55,302 | `973885310888f3ec683633e1e94db1950d30ab0a7c0c2a07df11678794e7ebbf` |
| `print-v1.0.0-rc.1` | `Chuvadi.Print.Remote.1.0.0-rc.1.nupkg` | 55,185 | `873544780f51b49f05083b140d1ff83af65f6b96ac5209db11fd1f5cf451c8fb` |
| `print-v1.0.0-rc.8` | `Chuvadi.Print.Windows.1.0.0-rc.8.nupkg` | 85,417 | `27f8098cfc2bfb2ab572eaa16a3c58c72e1d0245752d6a0c4c7f4da3bad09df3` |
| `print-v1.0.0-rc.6` | `Chuvadi.Print.Windows.1.0.0-rc.6.nupkg` | 84,689 | `e573bea2a82a3da8f7bcf12af0eb035044d82aaf9dca7fe01c6d7cc4cf3f3f75` |
| `print-v1.0.0-rc.5` | `Chuvadi.Print.Windows.1.0.0-rc.5.nupkg` | 84,690 | `a0612d3af3f1fc009ce44b80952a7ca8e95fd379fb9c0d9ea9decedb0605866c` |
| `print-v1.0.0-rc.4` | `Chuvadi.Print.Windows.1.0.0-rc.4.nupkg` | 84,667 | `19eacd1334a575ecddbffaa769a543f8f4fa873466fd80485a4e157cc4ecc5da` |
| `print-v1.0.0-rc.3` | `Chuvadi.Print.Windows.1.0.0-rc.3.nupkg` | 82,604 | `98234eee541a31cf7fb9ab457569689cbfb58cc37c673e5bd92586e4470104a7` |
| `print-v1.0.0-rc.2` | `Chuvadi.Print.Windows.1.0.0-rc.2.nupkg` | 31,231 | `df1ab37a48786ca5f1822e033b2f0fd45ba7339d9850140365360defb527b375` |
| `print-v1.0.0-rc.1` | `Chuvadi.Print.Windows.1.0.0-rc.1.nupkg` | 29,072 | `d1ca4b997fa18774c9db92f0a3710dce21ed451afaa93364071c054e08c7a3a9` |
| `print-pdf-raster-v0.2.1` | `Chuvadi.Print.Pdf.Raster.0.2.1.nupkg` | 18,438 | `2f8be9e59695ca3964ea6db57ebd0e969677ab677133aba8f621035abda20802` |
| `print-pdf-raster-v0.2.0` | `Chuvadi.Print.Pdf.Raster.0.2.0.nupkg` | 18,310 | `1df9993bb08fad002ee65ab39ec8118cc5b7eb79ed10731145f82a52357df5dd` |
| `print-pdf-raster-v0.1.0` | `Chuvadi.Print.Pdf.Raster.0.1.0.nupkg` | 17,848 | `b67b533afe3b108dfd1e32b44a2b71bdf86223ad13851f6799a43685c7e4cec0` |
| `print-pdf-vector-v0.1.1` | `Chuvadi.Print.Pdf.Vector.0.1.1.nupkg` | 37,803 | `eda0f339167892f6e8739c11c83eda52369c9d55170102852fe34fb7229e6b64` |
| `print-pdf-vector-v0.1.0` | `Chuvadi.Print.Pdf.Vector.0.1.0.nupkg` | 37,766 | `f957269202a34df73a462cc01f88b42431476af6af7fcb94ab9e5744c28738b9` |

Notes:

- `docs-v1.1.0` is a lightweight tag, not a signed one; its release and asset are as listed.
- `docs-v1.5.1` is the last Docs release before 2.0.0 (`docs-v1.6.0` was never tagged; its content ships in 2.0.0). Chuvadi.Docs.Conversion has no release before `docs-v2.0.0`.
- `print-v1.0.0-rc.7` was never tagged; its content ships in `print-v1.0.0-rc.8`.
- `sheets-v1.1.1`, `sheets-v1.1.2` and `docs-v1.0.0`/`docs-v1.1.0` date from June 2026; the rest from late October to December 2026.
- The `layout-pdf-v*`, `print-pdf-raster-v*` and `print-pdf-vector-v*` releases attach one nupkg each; the Chuvadi.Pdf packages they need come from the chuvadi-pdf release named in the release notes.

## Platforms

- **Windows and Linux:** built and tested in CI on every change (`ubuntu-latest`, `windows-latest`). Windows-only code (Chuvadi.Print.Windows, the Xps tests) runs on Windows only.
- **macOS:** CI runs the same build, unit tests and verification suites on `macos-latest`. They passed in full for the first time on 2026-12-08 (PR #151, run 47903720282), and since D-482 a macOS failure fails the workflow, as a Windows or Ubuntu failure does.
- **Real third-party files:** the CI job `third-party-corpus` runs the reader tests against pinned public corpora (Apache POI, msoffcrypto-tool, rarfile, commons-compress; test-only, never committed). Since D-484 a failure there also fails the workflow.
- **Android:** CI builds a smoke library for the Android target framework that calls the public API of the packages; its build fails the workflow when it fails. Nothing has run on a device or emulator.
- **Required checks:** whether GitHub requires a check before a merge is a branch-protection setting, which is not part of this repository.
- **Browser WebAssembly:** out of scope.
- **Trimming and NativeAOT:**
  - The DLLs of every release in "Latest release" carry the `IsTrimmable` and `IsAotCompatible` metadata (checked in the released DLLs on 2026-12-08, and earlier for Fonts.Liberation 1.0.0, OpenType 0.1.0 and Layout.Fonts 0.2.0; the four Print 1.0.0 DLLs and Pdf.Vector 0.2.0 on 2026-12-31). Chuvadi.Print.Pdf.Vector 0.1.0 carried neither; 0.2.0 sets both (D-484).
  - CI publishes a small app with `TrimMode=full` and as NativeAOT (linux-x64), warnings as errors, and runs it. It uses Zip, Zip.SevenZip, Zip.Rar, Fonts, Fonts.Liberation, the four Print packages, Sheets, Sheets.Legacy, Docs, Docs.Legacy, Slides, Slides.Legacy, Markup, Mail.Mapi, Pim, Structured and Layout.Documents (and through it Layout, Layout.Docs, Layout.Sheets and Layout.Markup). Docs.Conversion, OpenType, Layout.Fonts, Layout.Pdf, Print.Pdf.Raster and Print.Pdf.Vector are not covered that way in CI.
  - **ReadyToRun: verified on `linux-x64` only.** The non-gating CI job `r2r-smoke` publishes the same app with `PublishReadyToRun=true` (warnings are errors) and runs it. It was green on the main branch (run 43760060337, 16 November 2026) and in PR #151's final run (47903720282, 8 December 2026). Other platforms are not run.
- What is verified for one package is in its own `PLATFORMS.md`, where it has one: `docs/Chuvadi.Zip`, `docs/Chuvadi.Fonts`, `docs/Chuvadi.Fonts.Liberation`, `docs/Chuvadi.Mail.Mapi`, `docs/Chuvadi.Pim`, `docs/Chuvadi.Slides` and `docs/Chuvadi.Structured`.

## Keeping this file correct

At every release, after the release run and asset check:

1. Move the package from "Not released yet" to "Latest release", with its tag, asset name, size and SHA-256. Download the asset and hash it yourself; where the release has a `SHA256SUMS.txt`, check that they agree.
2. Move the previous latest row of that package to "Older releases".
3. Update "Depends on" (read it from the nuspec) and the date line at the top.
