# Docs.Legacy test fixtures

All five files are ours; no third-party test data is committed.

| File | What |
|---|---|
| `legacy-source.docx` | Built by Chuvadi.Docs from `make-source.cs.txt`: a heading, character formatting, Tamil and Hindi text, a footnote, bullets and numbers, a 3 × 3 table, a comment, a bookmark and a REF field, tracked changes (a dated deletion and insertion, and an insertion in the character style `Emph`), a header and footer, title and author. |
| `legacy-plain.doc` | `legacy-source.docx` opened in LibreOffice 24.2.7.2 and saved as "Word 97–2003" (filter `MS Word 97`). |
| `legacy-lists-source.docx` | Built by Chuvadi.Docs from `make-lists-source.cs.txt`: a numbered Heading 1/2 style, a title and "Contents" in it with numbering switched off, three numbered headings, and a second list of the same definition starting at 4. Fictional text. |
| `legacy-lists.doc` | `legacy-lists-source.docx` saved by LibreOffice 24.2 as "Word 97–2003". LibreOffice writes the start at 4 as a list whose first level starts at 4, not as an override. |
| `legacy-password.doc` | The same, saved with the password `Chuvadi-Fixture-1`. LibreOffice encrypts it with RC4 (header version 1.1) from the first 15 characters, `Chuvadi-Fixture`. |

`SHA256.tsv` holds their hashes, and a test checks them. `.gitattributes` (`* -text`) keeps the bytes as they are on every OS.

To rebuild them:
- run `make-source.cs.txt` as a console program (it references Chuvadi.Docs) with the output path `legacy-source.docx`;
- start LibreOffice listening: `soffice --headless --invisible --accept="socket,host=localhost,port=2002;urp;" --norestore`;
- run `make-doc.py.txt` with LibreOffice's Python (paths inside it are /tmp/legfix; change them to this folder);
- update `SHA256.tsv`.

LibreOffice writes the creation and save dates, so rebuilt files have different bytes and hashes. The tests compare content, not bytes.
