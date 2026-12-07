# Chuvadi.Zip.Rar: clean-room record

Source of the format knowledge: the RARLAB document "RAR 5.0 archive format" (https://www.rarlab.com/technote.htm), and nothing else.

## Caveats (stated plainly)
- The note text reached this session through a fetch tool that returned a paraphrase, not a verbatim copy. Field order and values were taken from that paraphrase.
- No RAR source code (unrar or any other implementation) was opened in this session.
- Memory of other implementations from model training cannot be excluded. Hence every parsed field below is tied to a note section, and anything the note does not describe is refused, not guessed.
- Interpretation is to be verified against real WinRAR archives (rar-fixtures.zip, 13 cases). Until then the tests prove "follows the note", not "matches WinRAR".

## Per-field citations (marked in RarLister.cs as [technote: ...])
| Field | Note section |
|---|---|
| 8-byte signature; RAR 4 signature refused | General archive structure |
| vint (7 bits per byte, max 10 bytes) | Data types |
| Header CRC32, header size (max 3 bytes), type, flags, extra size, data size | Archive blocks, General |
| Block types 1 main, 2 file, 3 service, 4 encryption, 5 end | Archive blocks, General |
| Archive flags: volume, volume number, solid, recovery, locked | Main archive header |
| File flags, unpacked size, attributes, mtime, data CRC32 | File header and service header |
| Compression information masks (version, solid, method, dictionary power) | File header and service header |
| Host OS, name length, UTF-8 name | File header and service header |
| Extra records: encryption 0x01, hash 0x02, time 0x03, redirection 0x05 | File header extra area |

## Refused, not guessed
RAR 4 and older (UnsupportedVersion); encrypted headers (EncryptedHeaders); unknown block types and extra records are skipped; a time record that does not fit the note is ignored.

## Public test corpus (D-443)
The tests may also run against the public rarfile test files (see `tests/Chuvadi.Zip.Rar.Tests/CORPUS.md`). Only the archives and their `.exp` text files were used, as expected values for names, sizes, CRCs, flags and redirections. The rarfile source code (including `dumprar.py`, which writes the `.exp` files) was not read, and no code was taken from it. The `.exp` text is another program's output, used as an oracle only. The archives are never committed.
