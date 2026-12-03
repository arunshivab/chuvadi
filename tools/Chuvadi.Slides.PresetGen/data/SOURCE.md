# Source of presetShapeDefinitions.xml

Taken unchanged from ECMA-376 Part 1, 5th edition (December 2016), as published by Ecma International.

| File | SHA-256 |
|---|---|
| `ECMA-376-1_5th_edition_december_2016.zip` (the Part 1 download from ecma-international.org) | `9d0bcad9cf06054785b03762fcfadbf6bab7e54a5f9d69434e34b7fd464d4129` |
| `OfficeOpenXML-DrawingMLGeometries.zip` (inside it) | `a8517838a3a60492d267d1ff92e1ebd831adc04584de79a38a5532a68902abf6` |
| `presetShapeDefinitions.xml` (inside that; pinned here) | `2f7c868d857c1e3c4b5a6068759fe0e07d77ad58377a6618d1b02ba3507b6939` |

Notes on the file as published:
- It is UTF-8 with a byte-order mark and CRLF line endings; `.gitattributes` here keeps it byte-exact on every
  platform.
- The root element is spelled `presetShapeDefinitons`. The generator does not depend on the root's name.
- `upDownArrow` is defined twice, identically (entries 179 and 180). The generator keeps it once, and would stop if
  the two differed. So the table has 186 presets from the file's 187 entries.
- **`upArrow` is missing.** The schema's ST_ShapeType (`dml-main.xsd` in `OfficeOpenXML-XMLSchema-Strict.zip`) has 187
  names, and every other one is in the file. It looks as if the second `upDownArrow` entry was meant to be `upArrow`.
  An `upArrow` shape therefore still draws as its bounding box, with a `GeometryFallback` warning. No outline is made
  up for it (Slides build notes, point 26).

`presetTextWarpDefinitions.xml` (SHA-256 `89640bd4aeedfa2c578d1d1acc50d569865ebdef315fd4b468087c25e36acada`, in
the same zip) is not pinned: text warps are reported, not drawn, in 1.0.0 (D-436, point 20 (b)).
