# Chuvadi.Slides

Pure-BCL presentation reader for .NET 10: `.pptx` and `.odp` into one read-only slide model, for viewing, searching
and printing files from anywhere. No NuGet dependencies, no native code, no network, nothing written to disk.

- **Formats:** PresentationML (`.pptx`, `.pptm`, `.ppsx`, `.potx`, Transitional and Strict) and OpenDocument
  (`.odp`, `.otp`). Password-protected `.pptx` (Agile encryption). For PowerPoint 97-2003 `.ppt`, add the opt-in
  package **Chuvadi.Slides.Legacy**.
- **One model:** slides with their final drawing list (master and layout shapes included, each marked with where
  it came from), shapes with evaluated outlines, resolved fills, lines, colours and fonts, text with paragraphs and
  runs exactly as stored, tables with their style applied, groups, pictures (bytes on demand), notes, comments,
  hyperlinks, document properties.
- **Safe by default:** every resource limit is on (input size, zip bombs, XML depth and element count, slides,
  shapes, groups, table cells, text, geometry, style chains, key-derivation cost). `SlidesReadOptions.ForTrustedInput()`
  is the explicit opt-out. DTDs are refused, external targets are reported and never fetched, macros, ActiveX and
  embedded objects are reported and never run.
- **One exception family** (`SlidesFormatException` and its subclasses) plus `OperationCanceledException`, and
  warnings for damage that can be read around.
- Trimmable and NativeAOT-compatible; `CancellationToken` throughout.

```csharp
using Chuvadi.Slides;

using Presentation deck = Presentation.Load(File.OpenRead("talk.pptx"));
foreach (Slide slide in deck.Slides)
{
    foreach (SlideShape shape in slide.Shapes)
    {
        if (shape is AutoShape { Text: { IsEmpty: false } text })
            Console.WriteLine($"Slide {slide.Number}: {text.Text}");
    }
}

string all = deck.ExtractText(new TextExtractOptions { IncludeNotes = true });
```

A password-protected file throws `SlidesPasswordRequiredException`; call `Load(stream, password)` again with the
password. A limit that is hit throws `SlidesSecurityLimitException`, naming the limit.

Documentation: `docs/Chuvadi.Slides/GUIDE.md`, `SECURITY-MODEL.md`, `FORMAT-NOTES.md` and `PLATFORMS.md` in the
repository (https://github.com/arunshivab/chuvadi).
