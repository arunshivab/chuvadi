using System;
using System.IO;
using System.Threading;
using Chuvadi.Docs.Model;
using Chuvadi.Internal.Cfb;
using Chuvadi.Internal.Crypto.Binary;

namespace Chuvadi.Docs.Legacy.Internal;

/// <summary>An opened .doc: its streams (decrypted when the file is encrypted), FIB, text and property tables.</summary>
internal sealed class DocFile
{
    public required Fib Fib;
    public required byte[] Word;
    public required byte[] Table;
    public byte[]? Data;
    public required PieceTable Text;
    public required PropertyBin Chpx, Papx;
    public required StyleSheet Styles;
    public CfbReader? Cfb;

    public static DocFile Open(byte[] file, string? password, LegacyDocReaderOptions o, CancellationToken ct)
    {
        CfbReader cfb;
        try
        {
            cfb = CfbReader.Open(file, new CfbLimits
            {
                MaxInputBytes = o.MaxInputBytes,
                MaxDirectoryEntries = o.MaxDirectoryEntries,
                MaxStreamBytes = o.MaxInputBytes,
                MaxTotalBytesReadPerInputByte = null,
            }, ct);
        }
        catch (CfbLimitExceededException ex)
        {
            throw new DocxLimitExceededException(ex.Limit.ToString(), ex.Maximum, ex.Actual, "the compound file: " + ex.Message, ex);
        }
        catch (CfbFormatException ex) when (ex.Error == CfbError.NotCompoundFile)
        {
            throw new DocFormatException("Not a Word 97–2003 document: it is not a compound file" + (LooksLikeZip(file) ? " (it is a zip package: open it with Document.Load)." : "."));
        }
        var wordEntry = Stream(cfb, "WordDocument") ?? throw new DocFormatException("The compound file has no WordDocument stream" + Hint(cfb));
        var word = cfb.ReadAll(wordEntry, o.MaxInputBytes, ct);
        var fib = Fib.Read(word);
        // Word 6 and 95 wrote wIdent 0xA5DC and nFib 101–105 (and some converters other idents with those nFibs).
        if (fib.Ident != Fib.WordIdent && fib.NFib is >= 101 and <= 105 || fib.Ident == 0xA5DC)
            throw new DocFormatException($"This is a Word 6 or Word 95 document (nFib {fib.NFib}); only Word 97 and later are read. Save it as .docx in Word and load that.");
        if (fib.Ident != Fib.WordIdent) throw new DocFormatException("The WordDocument stream does not start with a Word FIB.");
        if (fib.NFib < 0x00C1 && fib.NFib != 0)
            throw new DocFormatException($"This is a document from a Word version before Word 97 (nFib {fib.NFib}); only Word 97 and later are read.");
        var tableEntry = Stream(cfb, fib.WhichTable1 ? "1Table" : "0Table") ?? throw new DocFormatException("The table stream (" + (fib.WhichTable1 ? "1Table" : "0Table") + ") is missing.");
        var table = cfb.ReadAll(tableEntry, o.MaxInputBytes, ct);
        var dataEntry = Stream(cfb, "Data");
        byte[]? data = dataEntry is null ? null : cfb.ReadAll(dataEntry, o.MaxInputBytes, ct);

        if (fib.Encrypted)
        {
            if (fib.Obfuscated)
                throw new DocxPasswordRequiredException("The document is protected with XOR obfuscation (Word 95 style). This is not supported; open it in Word and save it with a password again, or without one.");
            if (string.IsNullOrEmpty(password)) throw new DocxPasswordRequiredException("The document is encrypted; a password is required.");
            Decrypt(fib, word, table, data, password);
        }
        ct.ThrowIfCancellationRequested();
        fib.ReadRest(word);
        var (fcClx, lcbClx) = fib.Get(FcLcb.Clx);
        long total = fib.TotalCp();
        if (o.MaxCharacters is long mc && total > mc) throw LegacyErrors.Limit("MaxCharacters", mc, total, "characters of document text");
        var text = lcbClx > 0
            ? PieceTable.Read(table, word, fcClx, lcbClx, total, o.MaxPieces, o.MaxCharacters)
            : PieceTable.Simple(word, Le.U32(word, 24, "FIB fcMin"), total, unicode: false);
        ct.ThrowIfCancellationRequested();
        var (fcC, lcbC) = fib.Get(FcLcb.PlcfBteChpx);
        var (fcP, lcbP) = fib.Get(FcLcb.PlcfBtePapx);
        var chpx = PropertyBin.Read(table, word, fcC, lcbC, paragraphs: false);
        var papx = PropertyBin.Read(table, word, fcP, lcbP, paragraphs: true);
        var styles = StyleSheet.Read(table, fib.Get(FcLcb.Stshf), fib.Get(FcLcb.SttbfFfn));
        return new DocFile { Fib = fib, Word = word, Table = table, Data = data, Text = text, Chpx = chpx, Papx = papx, Styles = styles, Cfb = cfb };
    }

    /// <summary>A top-level stream by name; a storage of that name is no stream.</summary>
    private static CfbEntry? Stream(CfbReader cfb, string name) => cfb.Find(name) is { IsStream: true } e ? e : null;

    private static bool LooksLikeZip(byte[] b) => b.Length >= 4 && b[0] == 0x50 && b[1] == 0x4B && b[2] == 3 && b[3] == 4;

    private static string Hint(CfbReader cfb)
    {
        if (cfb.Find("Workbook") is not null || cfb.Find("Book") is not null) return " (it is an Excel workbook).";
        if (cfb.Find("PowerPoint Document") is not null) return " (it is a PowerPoint presentation).";
        if (cfb.Find("EncryptedPackage") is not null) return " (it is an encrypted .docx: open it with Document.Load and its password).";
        return ".";
    }

    /// <summary>
    /// RC4 or RC4 CryptoAPI (MS-OFFCRYPTO 2.3.6, 2.3.5): the header is at the start of the table stream (lKey bytes);
    /// every stream is decrypted in 512-byte blocks keyed by the block number, from the stream's start. The first 68
    /// bytes of WordDocument (the FIB base and a little more) and the header itself stay in clear text (MS-DOC 2.2.6.2).
    /// </summary>
    private static void Decrypt(Fib fib, byte[] word, byte[] table, byte[]? data, string password)
    {
        if (fib.LKey == 0 || fib.LKey > table.Length) throw new DocFormatException("The encryption header's size (lKey) is not in the table stream.");
        OfficeBinaryEncryptionInfo info;
        try { info = OfficeBinaryEncryptionInfo.Parse(table.AsSpan(0, (int)fib.LKey)); }
        catch (OfficeBinaryEncryptionException ex) when (ex.Error == OfficeBinaryEncryptionError.Unsupported)
        {
            throw new DocxPasswordRequiredException("The document's encryption is not supported: " + ex.Message, ex);
        }
        catch (OfficeBinaryEncryptionException ex)
        {
            throw new DocFormatException("The encryption header is damaged: " + ex.Message);
        }
        if (password.Length > 255) throw new DocxPasswordRequiredException("Incorrect password.");
        // Word 97-2003 and LibreOffice use only the first 15 UTF-16 units of the password for RC4 (not for RC4 CryptoAPI),
        // so a longer password the author typed is tried as given first, then cut to 15. The file's verifier decides
        // in both cases, so a wrong password never opens the document.
        if (!OfficeBinaryDecryptor.TryCreate(info, password, out var dec) || dec is null)
        {
            if (info.Kind != OfficeBinaryEncryptionKind.Rc4 || password.Length <= 15
                || !OfficeBinaryDecryptor.TryCreate(info, password[..15], out dec) || dec is null)
                throw new DocxPasswordRequiredException("Incorrect password.");
        }
        using (dec)
        {
            var w68 = word.AsSpan(0, Math.Min(68, word.Length)).ToArray();
            DecryptStream(dec, word);
            w68.CopyTo(word, 0);
            var header = table.AsSpan(0, (int)fib.LKey).ToArray();
            DecryptStream(dec, table);
            header.CopyTo(table, 0);
            if (data is not null) DecryptStream(dec, data);
        }
    }

    private static void DecryptStream(OfficeBinaryDecryptor dec, byte[] s)
    {
        for (int off = 0, block = 0; off < s.Length; off += 512, block++)
        {
            var rc4 = dec.CreateCipher((uint)block);
            rc4.Apply(s.AsSpan(off, Math.Min(512, s.Length - off)));
            rc4.Clear();
        }
    }
}
