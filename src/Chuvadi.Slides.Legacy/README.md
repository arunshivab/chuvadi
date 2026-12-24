# Chuvadi.Slides.Legacy

Opt-in reader for PowerPoint 97-2003 binary presentations (`.ppt`, `.pps`, `.pot`) into the
[Chuvadi.Slides](https://www.nuget.org/packages/Chuvadi.Slides) model. Pure BCL, no NuGet dependencies besides
Chuvadi.Slides itself (the exact same version), no native code.

`LegacySlides.Load` reads `.ppt`, and also `.pptx` and `.odp` through Chuvadi.Slides, so one call opens all three:

```csharp
using Chuvadi.Slides;
using Chuvadi.Slides.Legacy;

using Presentation deck = LegacySlides.Load(File.OpenRead(path));
Console.WriteLine($"{deck.Format}: {deck.Slides.Count} slides");
```

What it reads: the saved-edit chain and persist directories, slides, masters and notes, the shape tree (groups,
anchors, preset shapes, fills, lines, rotation, placeholders), text with its paragraph and character runs and the
master's text styles, automatic numbering and picture bullets, colour schemes and colour references, hyperlinks,
fields, tables, comments, pictures, hidden slides and document properties.

It is hardened for untrusted files with the same `SlidesReadOptions` as Chuvadi.Slides, plus limits of its own
(records, record nesting, persist objects, the edit chain, picture size); the compound-file container is read by a
hardened reader with its own limits mapped onto those.

Password-protected `.ppt` files open with the password overloads:

```csharp
using Presentation deck = LegacySlides.Load(File.OpenRead(path), password);
```

Pictures come from the file's Pictures stream (PNG, JPEG and TIFF as stored, metafiles inflated when stored
compressed, DIB as a BMP file); a picture linked by file name or URL is reported in `ActiveContent.ExternalReferences`
and never read.

Not read yet, each with a warning: the document properties of a password-protected file that keeps them encrypted,
colours of the viewer's system theme (shown as black), and embedded fonts. Nothing the reader sees is dropped
silently: what the model does not carry is reported in `Presentation.Warnings`.

Documentation: `docs/Chuvadi.Slides/` in the repository (https://github.com/arunshivab/chuvadi).
