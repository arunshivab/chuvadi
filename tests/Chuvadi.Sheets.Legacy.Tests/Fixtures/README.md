# Sheets.Legacy test fixtures

All data is fictional (D-60). `SHA256.tsv` lists every file's hash; `.gitattributes` keeps them byte-exact.

| File | Made by | How |
|---|---|---|
| `sheets-fixture-source.xlsx` | Chuvadi.Sheets 2.2.1 (released code) | The oracle; the same file as `samples/Chuvadi.Sheets.ManualTests/Fixtures/` (its generator is there) |
| `libre-saved.xls` | LibreOffice 24.2.7.2, Linux | The source stored through UNO with `FilterName=MS Excel 97` |
| `libre-saved-password.xls` | LibreOffice 24.2.7.2, Linux | The same, with `Password=Demo-2026` |
| `libre-saved-password-long.xls` | LibreOffice 24.2.7.2, Linux | The same, with the 26-character `Password=Demo-2026-Long-Password-27`. LibreOffice keys it from the first 15 characters only (`Demo-2026-Long-`) |
| `libre-saved-readonly.xls` | LibreOffice 24.2.7.2, Linux | A one-cell Chuvadi.Sheets xlsx with `<fileSharing readOnlyRecommended="1" userName="Asha" reservationPassword="83AF"/>`, converted with `soffice --convert-to xls:"MS Excel 97"`. LibreOffice writes FILESHARING with read-only recommended and the name "Calc", and drops the hash (D-437) |

`excel-saved.xls` and `excel-saved-password.xls` are added from Arun's Excel saves (steps in the project doc
`claude/sheets-test-files-steps-2026-11-27.md`); the tests that use them do nothing until they are here.
