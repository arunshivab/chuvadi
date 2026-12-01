using System.Buffers.Binary;
using System.Text;

namespace Chuvadi.Sheets.Legacy.Tests;

/// <summary>
/// Builds small compound files and BIFF8 workbook streams in memory, so hostile and edge-case .xls files can be made
/// without any other program. A version-3 compound file: header, one FAT sector, one directory sector, then each
/// stream padded to at least 4,096 bytes (so it lives in regular sectors).
/// </summary>
internal static class TestFiles
{
    public static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    public static byte[] Compound(params (string Name, byte[]? Data)[] entries)
    {
        const int S = 512;
        if (entries.Length > 3) throw new ArgumentException("At most three entries.");
        var streams = new List<(string Name, byte[]? Data, int Start, int Sectors)>();
        int next = 2;
        foreach (var (name, data) in entries)
        {
            if (data is null) { streams.Add((name, null, 0, 0)); continue; }
            var padded = data.Length >= 4096 ? data : data.Concat(new byte[4096 - data.Length]).ToArray();
            int sectors = (padded.Length + S - 1) / S;
            streams.Add((name, padded, next, sectors));
            next += sectors;
        }
        if (next > 128) throw new ArgumentException("Too much data for one FAT sector.");
        var file = new byte[S * (1 + next)];
        var h = file.AsSpan(0, S);
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(h);
        W16(h, 24, 0x003E); W16(h, 26, 3); W16(h, 28, 0xFFFE); W16(h, 30, 9); W16(h, 32, 6);
        W32(h, 44, 1); W32(h, 48, 1); W32(h, 56, 4096); W32(h, 60, 0xFFFFFFFE); W32(h, 68, 0xFFFFFFFE);
        W32(h, 76, 0);
        for (int i = 1; i < 109; i++) W32(h, 76 + 4 * i, 0xFFFFFFFF);

        var fat = file.AsSpan(S, S);
        for (int i = 0; i < 128; i++) W32(fat, 4 * i, 0xFFFFFFFF);
        W32(fat, 0, 0xFFFFFFFD);
        W32(fat, 4, 0xFFFFFFFE);
        foreach (var st in streams.Where(x => x.Data is not null))
        {
            for (int k = 0; k < st.Sectors; k++) W32(fat, 4 * (st.Start + k), k == st.Sectors - 1 ? 0xFFFFFFFE : (uint)(st.Start + k + 1));
            st.Data!.CopyTo(file.AsSpan(S * (1 + st.Start)));
        }

        var dir = file.AsSpan(2 * S, S);
        Entry(dir, 0, "Root Entry", 5, right: 0xFFFFFFFF, child: streams.Count > 0 ? 1u : 0xFFFFFFFF, start: 0xFFFFFFFE, size: 0);
        for (int i = 0; i < streams.Count; i++)
        {
            var st = streams[i];
            uint right = i + 1 < streams.Count ? (uint)(i + 2) : 0xFFFFFFFF;
            if (st.Data is null) Entry(dir, i + 1, st.Name, 1, right, 0xFFFFFFFF, 0, 0);
            else Entry(dir, i + 1, st.Name, 2, right, 0xFFFFFFFF, (uint)st.Start, st.Data.Length);
        }
        for (int i = streams.Count + 1; i < 4; i++)
        {
            var e = dir.Slice(128 * i, 128);
            W32(e, 68, 0xFFFFFFFF); W32(e, 72, 0xFFFFFFFF); W32(e, 76, 0xFFFFFFFF);
        }
        return file;
    }

    private static void Entry(Span<byte> dir, int index, string name, byte type, uint right, uint child, uint start, long size)
    {
        var e = dir.Slice(128 * index, 128);
        var n = Encoding.Unicode.GetBytes(name);
        n.CopyTo(e);
        W16(e, 64, (ushort)(n.Length + 2));
        e[66] = type;
        e[67] = 1;
        W32(e, 68, 0xFFFFFFFF);
        W32(e, 72, right);
        W32(e, 76, child);
        W32(e, 116, start);
        W32(e, 120, (uint)size);
    }

    private static void W16(Span<byte> b, int at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b.Slice(at), v);
    private static void W32(Span<byte> b, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b.Slice(at), v);

    // ---- BIFF8 ----------------------------------------------------------------------------------------------------

    public static byte[] Rec(ushort type, params byte[][] parts)
    {
        var body = parts.SelectMany(p => p).ToArray();
        var r = new byte[4 + body.Length];
        W16(r, 0, type);
        W16(r, 2, (ushort)body.Length);
        body.CopyTo(r, 4);
        return r;
    }

    /// <summary>A record header with any length (for damaged files).</summary>
    public static byte[] RawHeader(ushort type, ushort length)
    {
        var r = new byte[4];
        W16(r, 0, type);
        W16(r, 2, length);
        return r;
    }

    public static byte[] U16(int v) { var b = new byte[2]; W16(b, 0, (ushort)v); return b; }
    public static byte[] U32(uint v) { var b = new byte[4]; W32(b, 0, v); return b; }
    public static byte[] F64(double v) { var b = new byte[8]; BinaryPrimitives.WriteDoubleLittleEndian(b, v); return b; }
    public static byte[] B(params int[] v) => v.Select(x => (byte)x).ToArray();

    /// <summary>An 8-bit (compressed) or 16-bit XLUnicodeString.</summary>
    public static byte[] XlString(string s, bool wide) => wide
        ? U16(s.Length).Concat(B(1)).Concat(Encoding.Unicode.GetBytes(s)).ToArray()
        : U16(s.Length).Concat(B(0)).Concat(s.Select(c => (byte)c)).ToArray();

    public static byte[] Bof(int dt) => Rec(0x0809, U16(0x0600), U16(dt), U16(0), U16(0), U32(0), U32(0));
    public static byte[] Eof() => Rec(0x000A);

    /// <summary>
    /// A workbook stream: globals (BOF, <paramref name="globals"/>, one BOUNDSHEET per sheet, EOF) then each sheet's
    /// substream (BOF, its records, EOF). <paramref name="offsetOverride"/> replaces a sheet's offset (for damaged files).
    /// </summary>
    public static byte[] WorkbookStream(byte[][] globals, (string Name, byte State, byte Type, byte[][] Records)[] sheets, Func<int, int, int>? offsetOverride = null)
    {
        byte[] Sheet(int i, int offset) => Rec(0x0085, U32((uint)offset), B(sheets[i].State, sheets[i].Type),
            B(sheets[i].Name.Length, 1), Encoding.Unicode.GetBytes(sheets[i].Name));
        var head = Bof(5).Concat(globals.SelectMany(g => g)).ToArray();
        int boundLen = sheets.Select((s, i) => Sheet(i, 0).Length).Sum();
        int globalsLen = head.Length + boundLen + Eof().Length;
        var bodies = sheets.Select(s => Bof(0x10).Concat(s.Records.SelectMany(r => r)).Concat(Eof()).ToArray()).ToList();
        var offsets = new List<int>();
        int at = globalsLen;
        foreach (var b in bodies) { offsets.Add(at); at += b.Length; }
        var ms = new MemoryStream();
        ms.Write(head);
        for (int i = 0; i < sheets.Length; i++) ms.Write(Sheet(i, offsetOverride?.Invoke(i, offsets[i]) ?? offsets[i]));
        ms.Write(Eof());
        foreach (var b in bodies) ms.Write(b);
        return ms.ToArray();
    }

    public static byte[] Xls(byte[] workbookStream, bool vba = false)
        => vba ? Compound(("Workbook", workbookStream), ("_VBA_PROJECT_CUR", null)) : Compound(("Workbook", workbookStream));

    // Cell records.
    public static byte[] Number(int row, int col, double v, int xf = 0) => Rec(0x0203, U16(row), U16(col), U16(xf), F64(v));
    public static byte[] Rk(int row, int col, uint rk, int xf = 0) => Rec(0x027E, U16(row), U16(col), U16(xf), U32(rk));
    public static byte[] Label(int row, int col, string s, bool wide = true) => Rec(0x0204, U16(row), U16(col), U16(0), XlString(s, wide));
    public static byte[] LabelSst(int row, int col, uint index, int xf = 0) => Rec(0x00FD, U16(row), U16(col), U16(xf), U32(index));
    public static byte[] BoolErr(int row, int col, int value, bool error) => Rec(0x0205, U16(row), U16(col), U16(0), B(value, error ? 1 : 0));
}
