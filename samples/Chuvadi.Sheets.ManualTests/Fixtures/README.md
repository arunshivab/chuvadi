# Sheets test fixtures (2.3.0)

Files written by other programs, read by the `csv`, `ods` (and, with Chuvadi.Sheets.Legacy, `xls`) test groups. All
data is fictional (D-60). `SHA256.tsv` lists every file's hash.

| File | Made by | How |
|---|---|---|
| `sheets-fixture-source.xlsx` | Chuvadi.Sheets 2.2.1 (released code) | `sheets-fixture-generator.cs.txt` (the program, kept as text so it is not compiled here) |
| `ods/libre-saved.ods` | LibreOffice 24.2.7.2, Linux | `soffice --headless --convert-to ods sheets-fixture-source.xlsx` (filter calc8) |
| `ods/libre-saved-password.ods` | LibreOffice 24.2.7.2, Linux | the same document stored through UNO with `FilterName=calc8`, `Password=Demo-2026` |

Excel-saved files (`ods/excel-saved.ods`, `ods/excel-saved-password.ods`, the CSV and text files, and the .xls files
for Chuvadi.Sheets.Legacy) are added from Arun's saves, made with the steps in the project doc
`claude/sheets-test-files-steps-2026-11-27.md`. Until they are here, the tests that use them print SKIP.

The source workbook's sheets: Values (numbers, percent, ₹, dates, a time, booleans, an empty cell, leading zeros,
spaces, Tamil, emoji, a line break, comma, quote, semicolon, tab, text starting with = + - @, 300 characters),
Formulas (results including #DIV/0! and #N/A), Layout (merges, widths, a tall and a hidden row, gaps), Hidden sheet,
and a sheet named தரவு 2026.
