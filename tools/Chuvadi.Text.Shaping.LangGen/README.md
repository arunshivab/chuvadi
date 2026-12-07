# Chuvadi.Text.Shaping.LangGen

Generates `src/Chuvadi.Text.Shaping/Layout/LanguageTags.g.cs`, the table behind `Language.FromBcp47` (R-TS-0059),
from two pinned inputs. Tool only; nothing here ships.

Inputs (SHA-256 in `docs/Chuvadi.OpenType/trace/sources.md`, kept outside the repository like the specs):
- the OpenType "Language System Tags" registry page, saved as `languagetags.html`
  (https://learn.microsoft.com/en-us/typography/opentype/spec/languagetags);
- the ISO 639-2 code list, `ISO-639-2_utf-8.txt` (https://www.loc.gov/standards/iso639-2/ISO-639-2_utf-8.txt), for the
  ISO 639-1 (two-letter) to ISO 639-2/T correspondence.

What it writes: every ISO 639-3 code that the registry lists under exactly one current tag (deprecated rows left out),
with that tag, and every ISO 639-1 code with its ISO 639-2/T code. Codes the registry lists under several tags are left
out, so they give the default language system (rule 6, R6-2). About 9 KB of table data in the DLL. The output depends
only on the inputs, and its header carries their SHA-256.

## Regenerate (PowerShell 5, from the worktree root)

Save the two inputs into a folder outside the repository first, for example `C:\Users\aruns\Documents\langtags`, and
check their SHA-256 against `sources.md`:

```powershell
Get-FileHash C:\Users\aruns\Documents\langtags\languagetags.html -Algorithm SHA256
Get-FileHash C:\Users\aruns\Documents\langtags\ISO-639-2_utf-8.txt -Algorithm SHA256
```

Then:

```powershell
dotnet run -c Release --project tools\Chuvadi.Text.Shaping.LangGen -- C:\Users\aruns\Documents\langtags\languagetags.html C:\Users\aruns\Documents\langtags\ISO-639-2_utf-8.txt src\Chuvadi.Text.Shaping\Layout\LanguageTags.g.cs
git diff --stat -- src\Chuvadi.Text.Shaping\Layout\LanguageTags.g.cs
```

`git diff` must show no change unless an input was changed on purpose. A new registry or code list is a behaviour change
and goes to Arun first (rule 5).
