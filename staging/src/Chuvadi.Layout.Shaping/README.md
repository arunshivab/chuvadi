# Chuvadi.Layout.Shaping (staged)

Complex-script shaping for [Chuvadi.Layout](https://github.com/arunshivab/chuvadi) through Chuvadi.Text.Shaping, the
family's own OpenType shaper. Pure BCL.

```csharp
using Chuvadi.Layout;
using Chuvadi.Layout.Shaping;

LayoutOptions options = new LayoutOptions { Shaper = TextShapingShaper.Default };
```

- **Scripts:** by default Devanagari, Bengali, Gurmukhi, Gujarati and Odia, the scripts Chuvadi.Text.Shaping shapes
  completely in its phase 2. Tamil, Telugu, Kannada and Malayalam are its phase 3: `new TextShapingShaper(scripts)`
  switches them on to try its progress, but they are not correct before that phase. Other runs keep Layout's simple
  shaper.
- **Not released.** It lives in `staging/` until Chuvadi.Text.Shaping has its first release (`text-shaping-v0.1.0`,
  after its phase 5). Until then, Chuvadi.Layout.Pdf's `PdfShaper` is the released shaper for all nine Indic scripts.
