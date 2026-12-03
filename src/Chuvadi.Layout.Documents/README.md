# Chuvadi.Layout.Documents

One call for a file of unknown kind, for [Chuvadi.Layout](https://github.com/arunshivab/chuvadi): the format is
detected from the content (and, since 0.3.2, from the file name when given) and the file goes to Chuvadi.Layout.Docs
(.docx), Chuvadi.Layout.Sheets (.xlsx), Chuvadi.Layout.Markup (HTML and Markdown) or the engine (plain text). With `LayoutOptions.Password`, an encrypted file is decrypted and laid out as a document or a
workbook, whichever it is; a missing or wrong password is `LayoutPasswordRequiredException` (`PasswordGiven` tells
which). Pure BCL; works in memory.

```csharp
using Chuvadi.Layout;
using Chuvadi.Layout.Documents;

using LaidOutDocument doc = AutoDetectLayout.Open(stream, LayoutSourceFormat.Auto, options, ct);

// Since 0.3.2: name the file (Markdown is known only by its name) and give the charset from a mail header.
using LaidOutDocument part = AutoDetectLayout.Open(bytes, new AutoDetectOptions
{
    FileName = "notes.md",
    Text = new TextImportOptions { Encoding = TextImporter.GetEncoding(mimeCharset) },
}, options, ct);
```

| Member | What it does |
|---|---|
| `AutoDetectLayout.Open(Stream / byte[], LayoutSourceFormat format = Auto, LayoutOptions?, ct)` | sniffs and lays out docx, xlsx (encrypted too), HTML (sanitized) and text; a stated `format` skips the sniffing |
| `AutoDetectLayout.Open(Stream / byte[], AutoDetectOptions?, LayoutOptions?, ct)` | the same, with `AutoDetectOptions`: `FileName` (`.md`/`.markdown` Markdown, `.html`/`.htm` HTML, `.txt`/`.text`/`.log`/`.csv`/`.tsv` text), `Text` (`TextImportOptions`: encoding, fallback, font, page), `Html` and `Markdown` (Chuvadi.Layout.Markup's options) |

HTML is recognised from its first bytes (the WHATWG sniffing signatures, such as `<!DOCTYPE html>`, `<html>` or
`<p>`) and laid out by Chuvadi.Layout.Markup's `HtmlLayout` with its safe defaults. Markdown has no signature, so it
is laid out as Markdown only when `AutoDetectOptions.FileName` says so, or when `LayoutSourceFormat.Markdown` is
given; otherwise it is plain text. A .docx, .xlsx or encrypted file is always recognised by its bytes, whatever the
name says. Text that is not UTF-8 and has no byte-order mark is read as windows-1252 (with the
`TextDecodedWithFallback` warning) unless `Text.Encoding` names the charset. The class is named `AutoDetectLayout` so that it is not confused with the engine's
`DocumentLayout`, whose `Open(Stream)` lays out text only and names the package for the other formats.
