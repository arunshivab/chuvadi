using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// Tells the formats apart from the bytes alone. A zip package is identified by its part names, read from the central
/// directory (bounded), and an OpenDocument package by its stored "mimetype" entry (ODF 1.3 Part 2 §3.3). A compound
/// file is identified by its stream names, read from the directory only. Nothing is decompressed.
/// </summary>
internal static class FormatSniffer
{
    private const int MaxNamesScanned = 20_000;

    /// <summary>The format, and in <paramref name="other"/> a description of a recognised non-presentation file
    /// (for messages), or null.</summary>
    public static SlidesFormat Sniff(ReadOnlySpan<byte> b, out string? other)
    {
        other = null;
        if (b.Length >= 4 && b[0] == 0x50 && b[1] == 0x4B && (b[2] == 3 || b[2] == 5) && (b[3] == 4 || b[3] == 6))
            return SniffZip(b, out other);
        if (b.Length >= 8 && b[0] == 0xD0 && b[1] == 0xCF && b[2] == 0x11 && b[3] == 0xE0
            && b[4] == 0xA1 && b[5] == 0xB1 && b[6] == 0x1A && b[7] == 0xE1)
            return SniffCompound(b, out other);
        return SlidesFormat.Unknown;
    }

    private static SlidesFormat SniffZip(ReadOnlySpan<byte> b, out string? other)
    {
        other = null;
        // ODF: the first entry is "mimetype", stored uncompressed (ODF 1.3 Part 2 §3.3).
        string? mime = ReadOdfMimetype(b);
        if (mime is not null) return ClassifyOdf(mime, out other);

        bool ppt = false, word = false, xl = false, odfContent = false;
        foreach (string name in CentralDirectoryNames(b))
        {
            if (name.Equals("ppt/presentation.xml", StringComparison.OrdinalIgnoreCase)) return SlidesFormat.Pptx;
            if (name.StartsWith("ppt/", StringComparison.OrdinalIgnoreCase)) ppt = true;
            else if (name.StartsWith("word/", StringComparison.OrdinalIgnoreCase)) word = true;
            else if (name.StartsWith("xl/", StringComparison.OrdinalIgnoreCase)) xl = true;
            else if (name.Equals("content.xml", StringComparison.OrdinalIgnoreCase)) odfContent = true;
            else if (name.Equals("mimetype", StringComparison.OrdinalIgnoreCase)) odfContent = true;
        }
        if (ppt) return SlidesFormat.Pptx;
        if (word) { other = "a Word document (.docx)"; return SlidesFormat.Unknown; }
        if (xl) { other = "an Excel workbook (.xlsx)"; return SlidesFormat.Unknown; }
        if (odfContent) { other = "an OpenDocument file whose type is not stored first, as the standard requires"; return SlidesFormat.Unknown; }
        other = "a zip archive that is not an Office or OpenDocument file";
        return SlidesFormat.Unknown;
    }

    private static SlidesFormat ClassifyOdf(string mime, out string? other)
    {
        other = null;
        switch (mime)
        {
            case "application/vnd.oasis.opendocument.presentation":
            case "application/vnd.oasis.opendocument.presentation-template":
                return SlidesFormat.Odp;
            case "application/vnd.oasis.opendocument.text":
            case "application/vnd.oasis.opendocument.text-template":
                other = "an OpenDocument text document (.odt)"; break;
            case "application/vnd.oasis.opendocument.spreadsheet":
            case "application/vnd.oasis.opendocument.spreadsheet-template":
                other = "an OpenDocument spreadsheet (.ods)"; break;
            case "application/vnd.oasis.opendocument.graphics":
            case "application/vnd.oasis.opendocument.graphics-template":
                other = "an OpenDocument drawing (.odg)"; break;
            default:
                other = "an OpenDocument file of type '" + mime + "'"; break;
        }
        return SlidesFormat.Unknown;
    }

    /// <summary>The stored text of a first entry named "mimetype", or null.</summary>
    private static string? ReadOdfMimetype(ReadOnlySpan<byte> b)
    {
        if (b.Length < 30 || BinaryPrimitives.ReadUInt32LittleEndian(b) != 0x04034b50) return null;
        int method = BinaryPrimitives.ReadUInt16LittleEndian(b[8..]);
        int csize = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(b[18..]), 256u);
        int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(b[26..]);
        int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(b[28..]);
        if (nameLen != 8 || method != 0 || b.Length < 30 + nameLen) return null;
        if (!b.Slice(30, 8).SequenceEqual("mimetype"u8)) return null;
        int start = 30 + nameLen + extraLen;
        if (start + csize > b.Length || csize == 0) return null;
        return Encoding.ASCII.GetString(b.Slice(start, csize)).Trim();
    }

    /// <summary>Entry names from the central directory, bounded; empty when the directory cannot be found.</summary>
    internal static List<string> CentralDirectoryNames(ReadOnlySpan<byte> b)
    {
        var names = new List<string>();
        int tail = Math.Min(b.Length, 22 + 65535);
        int eocd = -1;
        for (int i = b.Length - 22; i >= b.Length - tail && i >= 0; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(b[i..]) == 0x06054b50) { eocd = i; break; }
        }
        if (eocd < 0) return names;
        long cdOffset = BinaryPrimitives.ReadUInt32LittleEndian(b[(eocd + 16)..]);
        if (cdOffset == 0xFFFFFFFF && eocd >= 20 && BinaryPrimitives.ReadUInt32LittleEndian(b[(eocd - 20)..]) == 0x07064b50)
        {
            long z64 = (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(b[(eocd - 12)..]), (ulong)long.MaxValue);
            if (z64 >= 0 && z64 + 56 <= b.Length && BinaryPrimitives.ReadUInt32LittleEndian(b[(int)z64..]) == 0x06064b50)
                cdOffset = (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(b[((int)z64 + 48)..]), (ulong)long.MaxValue);
        }
        long p = cdOffset;
        while (p >= 0 && p + 46 <= b.Length && names.Count < MaxNamesScanned)
        {
            int at = (int)p;
            if (BinaryPrimitives.ReadUInt32LittleEndian(b[at..]) != 0x02014b50) break;
            int nameLen = BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 28)..]);
            int extraLen = BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 30)..]);
            int commentLen = BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 32)..]);
            if (at + 46 + nameLen > b.Length) break;
            ReadOnlySpan<byte> raw = b.Slice(at + 46, nameLen);
            bool utf8 = (BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 8)..]) & 0x0800) != 0;
            string name = utf8 ? Encoding.UTF8.GetString(raw) : Encoding.Latin1.GetString(raw);
            names.Add(PackageFiles.Normalize(name));
            p = at + 46L + nameLen + extraLen + commentLen;
        }
        return names;
    }

    /// <summary>
    /// A compound file is told apart by the streams in its root storage, read through the shared hardened reader
    /// (directory and header only; no stream data is read).
    /// </summary>
    private static SlidesFormat SniffCompound(ReadOnlySpan<byte> b, out string? other)
    {
        other = null;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using CfbReader cfb = CfbReader.Open(b.ToArray(), new CfbLimits { MaxInputBytes = null, MaxStreamBytes = null });
            foreach (CfbEntry e in cfb.Root.Children) names.Add(e.Name);
        }
        catch (CfbFormatException)
        {
            other = "a damaged compound file";
            return SlidesFormat.Unknown;
        }
        if (names.Contains("EncryptionInfo") && names.Contains("EncryptedPackage")) return SlidesFormat.EncryptedPackage;
        if (names.Contains("PowerPoint Document")) return SlidesFormat.Ppt;
        if (names.Contains("WordDocument")) other = "a Word 97-2003 document (.doc)";
        else if (names.Contains("Workbook") || names.Contains("Book")) other = "an Excel 97-2003 workbook (.xls)";
        else if (names.Contains("__properties_version1.0")) other = "an Outlook message (.msg)";
        else other = "an OLE compound file that is not a presentation";
        return SlidesFormat.Unknown;
    }
}
