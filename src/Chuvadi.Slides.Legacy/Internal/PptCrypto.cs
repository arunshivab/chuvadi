using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Chuvadi.Internal.Crypto.Binary;
using Chuvadi.Slides.Internal;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>
/// Password-protected .ppt ([MS-PPT] §2.3.7 CryptSession10Container; [MS-OFFCRYPTO] §2.3.5 RC4 CryptoAPI), through the
/// shared Office binary decryptor:
/// <list type="bullet">
/// <item>the UserEditAtom, the persist directory and the CryptSession10Container are in the clear; the container's data is
/// the EncryptionHeader;</item>
/// <item>every other persist object is decrypted with the key for block number = its persist id, over 8 + recLen bytes
/// from its offset (the record header included, so the header is decrypted first to learn recLen);</item>
/// <item>in the Pictures stream every field of every OfficeArtBStoreContainerFileBlock (MS-ODRAW §2.2.22) is decrypted
/// with a fresh key for block 0.</item>
/// </list>
/// Lengths never change, so every offset stays valid. The decryptor's key material is cleared on dispose.
/// </summary>
internal sealed class PptCrypto : IDisposable
{
    private readonly OfficeBinaryDecryptor _decryptor;

    private PptCrypto(OfficeBinaryDecryptor decryptor, OfficeBinaryEncryptionInfo info)
    {
        _decryptor = decryptor;
        Info = info;
    }

    public OfficeBinaryEncryptionInfo Info { get; }

    /// <summary>
    /// Reads the CryptSession10Container's EncryptionHeader and checks <paramref name="password"/>. Throws
    /// <see cref="SlidesPasswordRequiredException"/> for a missing or wrong password, and
    /// <see cref="SlidesUnsupportedException"/> for an encryption [MS-PPT] does not define.
    /// </summary>
    public static PptCrypto Open(ReadOnlySpan<byte> header, string? password, ReadContext ctx)
    {
        OfficeBinaryEncryptionInfo info;
        try
        {
            info = OfficeBinaryEncryptionInfo.Parse(header);
        }
        catch (OfficeBinaryEncryptionException ex) when (ex.Error == OfficeBinaryEncryptionError.Unsupported)
        {
            throw new SlidesUnsupportedException("This password-protected .ppt uses an encryption that is not read: " + ex.Message, SlidesFormat.Ppt);
        }
        catch (OfficeBinaryEncryptionException ex)
        {
            throw ctx.Malformed("The encryption header is damaged: " + ex.Message, "PowerPoint Document", ex);
        }
        if (info.Kind != OfficeBinaryEncryptionKind.Rc4CryptoApi)
            throw new SlidesUnsupportedException("This password-protected .ppt does not use RC4 CryptoAPI encryption, the only one [MS-PPT] defines.", SlidesFormat.Ppt);
        if (password is null)
            throw new SlidesPasswordRequiredException("This PowerPoint 97-2003 file is password-protected; a password is needed.", wrongPassword: false);
        if (password.Length > OfficeBinaryDecryptor.MaxPasswordLength)
            throw new SlidesPasswordRequiredException("The password is not correct (it is longer than 255 characters).", wrongPassword: true);
        if (!OfficeBinaryDecryptor.TryCreate(info, password, out OfficeBinaryDecryptor? d) || d is null)
            throw new SlidesPasswordRequiredException("The password is not correct.", wrongPassword: true);
        return new PptCrypto(d, info);
    }

    /// <summary>
    /// Decrypts the persist objects of the PowerPoint Document stream in place. <paramref name="clearId"/> (the
    /// CryptSession10Container's persist id) is left as it is. The objects are taken in offset order, and each one's
    /// header is decrypted into a copy first, so an object that runs past the stream, or that overlaps the one before it,
    /// is refused before its body is decrypted (decrypting a byte twice would garble it). So the work is at most one pass
    /// over the stream, whatever the number of objects.
    /// </summary>
    public void DecryptDocument(byte[] data, IReadOnlyDictionary<uint, int> persist, uint clearId, ReadContext ctx)
    {
        var order = new List<(int At, uint Id)>(persist.Count);
        foreach (var (id, at) in persist)
        {
            if (id == clearId) continue;
            if (at < 0 || (long)at + 8 > data.Length) throw ctx.Malformed("A persist object lies outside the PowerPoint Document stream.", "PowerPoint Document");
            order.Add((at, id));
        }
        order.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Id.CompareTo(b.Id));

        Span<byte> head = stackalloc byte[8];
        long previousEnd = 0;
        foreach ((int at, uint id) in order)
        {
            ctx.ThrowIfCancelled();
            if (at < previousEnd) throw ctx.Malformed("Two persist objects overlap in a password-protected file.", "PowerPoint Document");
            Rc4 rc4 = _decryptor.CreateCipher(id);
            try
            {
                data.AsSpan(at, 8).CopyTo(head);
                rc4.Apply(head);
                long end = (long)at + 8 + BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
                if (end > data.Length) throw ctx.Malformed("A persist object runs past the PowerPoint Document stream (or the password-protected data is damaged).", "PowerPoint Document");
                head.CopyTo(data.AsSpan(at, 8));
                rc4.Apply(data.AsSpan(at + 8, (int)end - at - 8));
                previousEnd = end;
            }
            finally
            {
                rc4.Clear();
            }
        }
    }

    /// <summary>
    /// Decrypts the Pictures stream in place, record by record, each field with a fresh block-0 key: for a BLIP
    /// (MS-ODRAW §2.2.23 to §2.2.30) the header, rgbUid1, rgbUid2 when the record has two, the metafile header or the tag
    /// byte, then BLIPFileData; for an FBSE (§2.2.32) the header, then each of its fixed fields, the name and the
    /// embedded BLIP. Decryption stops at the first record whose type is not a BLIP or an FBSE, or that does not fit;
    /// what follows is left as it is and the BLIP reader reports it.
    /// </summary>
    public void DecryptPictures(byte[] data, ReadContext ctx)
    {
        int p = 0;
        while (p + 8 <= data.Length)
        {
            ctx.ThrowIfCancelled();
            int consumed = DecryptBlock(data, p, data.Length);
            if (consumed <= 0) return;
            p += consumed;
        }
    }

    /// <summary>
    /// One OfficeArtBStoreContainerFileBlock at <paramref name="p"/>; returns its length, or 0 to stop. Inside an FBSE
    /// (<paramref name="inFbse"/>) only a BLIP may follow: an FBSE's embedded record is an OfficeArtBlip ([MS-ODRAW]
    /// §2.2.32), so another FBSE stops decryption there, and nesting is at most one level.
    /// </summary>
    private int DecryptBlock(byte[] data, int p, int limit, bool inFbse = false)
    {
        Field(data, p, 8);
        ushort verInst = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p));
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(p + 2));
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(p + 4));
        if (len > (uint)(limit - p - 8)) return 0;
        int body = p + 8, end = body + (int)len;
        int inst = verInst >> 4;
        if (type == 0xF007)
        {
            if (inFbse) return 0;
            // FBSE: btWin32, btMacOS, rgbUid[16], tag (2), size (4), cRef (4), foDelay (4), unused1, cbName, unused2, unused3.
            int[] sizes = { 1, 1, 16, 2, 4, 4, 4, 1, 1, 1, 1 };
            int q = body;
            int cbName = 0;
            for (int i = 0; i < sizes.Length; i++)
            {
                if (q + sizes[i] > end) return 0;
                Field(data, q, sizes[i]);
                if (i == 8) cbName = data[q];
                q += sizes[i];
            }
            if (cbName > 0)
            {
                if (q + cbName > end) return 0;
                Field(data, q, cbName);
                q += cbName;
            }
            if (q + 8 <= end) DecryptBlock(data, q, end, inFbse: true);
            return 8 + (int)len;
        }
        int oneUid = OneUidInstance(type, inst);
        if (oneUid < 0) return 0;
        bool metafile = type is 0xF01A or 0xF01B or 0xF01C;
        int[] fields = { 16, inst == oneUid + 1 ? 16 : 0, metafile ? 34 : 1 };
        int at = body;
        foreach (int size in fields)
        {
            if (size == 0) continue;
            if (at + size > end) return 0;
            Field(data, at, size);
            at += size;
        }
        if (end > at) Field(data, at, end - at);
        return 8 + (int)len;
    }

    /// <summary>The recInstance of the one-UID form of a BLIP type (the two-UID form is one more), or -1.</summary>
    private static int OneUidInstance(ushort type, int inst) => type switch
    {
        0xF01A => 0x3D4,
        0xF01B => 0x216,
        0xF01C => 0x542,
        0xF01D => inst is 0x6E2 or 0x6E3 ? 0x6E2 : 0x46A,
        0xF01E => 0x6E0,
        0xF01F => 0x7A8,
        0xF029 => 0x6E4,
        _ => -1,
    };

    /// <summary>One field: a fresh key for block 0 over exactly these bytes.</summary>
    private void Field(byte[] data, int at, int count)
    {
        Rc4 rc4 = _decryptor.CreateCipher(0);
        try
        {
            rc4.Apply(data.AsSpan(at, count));
        }
        finally
        {
            rc4.Clear();
        }
    }

    public void Dispose() => _decryptor.Dispose();
}
