# Chuvadi.Slides.PresetGen

Generates `src/Chuvadi.Slides/Internal/Geometry/PresetShapes.g.cs` from the standard's own preset outlines,
`data/presetShapeDefinitions.xml` (ECMA-376 Part 1, 5th edition, December 2016; D-427). Tool only; nothing here ships.

**Status (27 Nov 2026):** the input is pinned in `data/` (see `data/SOURCE.md`) and the table holds 186 presets.
The published file lacks `upArrow`, which still falls back to its bounding box.

The output depends only on the input file: running it again on the same file gives the same bytes, and the generated
file's header and its `SourceSha256` constant record the input's SHA-256. `PresetTests` in `tests/Chuvadi.Slides.Tests`
compiles this tool's `PresetEncoder.cs` and `PresetFile.cs`. It checks that:
- the committed `PresetShapes.g.cs` is exactly what the pinned file generates (line endings aside, as git may change
  them for a source file; the pinned file itself is kept byte-exact by `data/.gitattributes`);
- encoding and decoding give what the custom-geometry reader gives for the same outline;
- every preset builds at any size.

## What is generated

- One compact text string per preset, decoded on first use by `PresetCodec` (its comment documents the form). Strings
  keep the DLL small, where generated object construction for every preset would add a large amount of IL.
- Handles (`ahLst`) and connection sites (`cxnLst`) are not written. The model has neither, and custom geometry skips
  them too.
- Anything unknown in the file stops the tool with an error rather than being dropped. So a different edition cannot
  change the outlines silently.

## The pinned input

`data/presetShapeDefinitions.xml` is taken unchanged from the Part 1 download:
- the zip, `ECMA-376-1_5th_edition_december_2016.zip`, from ecma-international.org;
- inside it, the nested zip that holds the DrawingML geometries.

`data/SOURCE.md` records the download's URL and the SHA-256 of both zips and of the file.

## Regenerate (PowerShell 5, from the repository root)

```powershell
cd C:\Users\aruns\Documents\chuvadi-monorepo\chuvadi
```

```powershell
dotnet run -c Release --project tools\Chuvadi.Slides.PresetGen -- tools\Chuvadi.Slides.PresetGen\data\presetShapeDefinitions.xml src\Chuvadi.Slides\Internal\Geometry\PresetShapes.g.cs
```

```powershell
git diff --stat -- src\Chuvadi.Slides\Internal\Geometry\PresetShapes.g.cs
```

`git diff` must show no change unless the input file was changed on purpose. Then run the Slides tests:

```powershell
dotnet test tests\Chuvadi.Slides.Tests -c Release
```

## Changing the input

A different edition of the standard is a behaviour change: every outline it changes draws differently. It goes to
Arun first (Rule 5).
