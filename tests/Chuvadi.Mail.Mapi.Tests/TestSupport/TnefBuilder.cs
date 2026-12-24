using System.Buffers.Binary;
using System.Text;

namespace Chuvadi.Mail.Mapi.Tests.TestSupport;

/// <summary>
/// Test-only TNEF writer built from [MS-OXTNEF] 2.1.3 (never shipped). It writes valid streams by default and can
/// write each hostile variant the tests need (bad checksums, lying lengths, wrong order, trailing bytes).
/// </summary>
internal sealed class TnefBuilder
{
    public const uint TnefVersion = 0x00089006, OemCodepage = 0x00069007, MessageClass = 0x00078008, From = 0x00008000,
        Subject = 0x00018004, DateSent = 0x00038005, DateRecd = 0x00038006, MessageStatus = 0x00068007, Body = 0x0002800C,
        Priority = 0x0004800D, DateModified = 0x00038020, MsgProps = 0x00069003, RecipTable = 0x00069004,
        AttachData = 0x0006800F, AttachTitle = 0x00018010, AttachCreateDate = 0x00038012, AttachModifyDate = 0x00038013,
        AttachRendData = 0x00069002, Attachment = 0x00069005;

    private readonly MemoryStream _out = new();

    public TnefBuilder(ushort key = 1, bool header = true, int codePage = 1252)
    {
        _out.Write(new byte[] { 0x78, 0x9F, 0x3E, 0x22 });
        Span<byte> k = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(k, key);
        _out.Write(k);
        if (header)
        {
            Attr(1, TnefVersion, U32(0x00010000));
            Attr(1, OemCodepage, U32((uint)codePage).Concat(U32(0)).ToArray());
        }
    }

    public TnefBuilder Attr(byte level, uint id, byte[] data, ushort? checksum = null, int? lengthOverride = null)
    {
        _out.WriteByte(level);
        _out.Write(U32(id));
        _out.Write(U32((uint)(lengthOverride ?? data.Length)));
        _out.Write(data);
        _out.Write(U16(checksum ?? Sum(data)));
        return this;
    }

    public TnefBuilder Raw(byte[] bytes) { _out.Write(bytes); return this; }

    public TnefBuilder Message(uint id, byte[] data) => Attr(1, id, data);
    public TnefBuilder MessageString(uint id, string s, int codePage = 1252) => Attr(1, id, Str8(s, codePage));
    public TnefBuilder MessageProps(params Prop[] props) => Attr(1, MsgProps, PropList(props));
    public TnefBuilder Recipients(params Prop[][] rows)
    {
        var ms = new MemoryStream();
        ms.Write(U32((uint)rows.Length));
        foreach (var r in rows) ms.Write(PropList(r));
        return Attr(1, RecipTable, ms.ToArray());
    }

    /// <summary>Starts an attachment with attAttachRendData (type 1 file or 2 OLE, position).</summary>
    public TnefBuilder BeginAttachment(ushort attachType = 1, int position = -1)
    {
        var rend = new byte[14];
        BinaryPrimitives.WriteUInt16LittleEndian(rend, attachType);
        BinaryPrimitives.WriteInt32LittleEndian(rend.AsSpan(2), position);
        BinaryPrimitives.WriteInt16LittleEndian(rend.AsSpan(6), -1);
        BinaryPrimitives.WriteInt16LittleEndian(rend.AsSpan(8), -1);
        return Attr(2, AttachRendData, rend);
    }

    public TnefBuilder AttachmentAttr(uint id, byte[] data) => Attr(2, id, data);
    public TnefBuilder AttachmentProps(params Prop[] props) => Attr(2, Attachment, PropList(props));

    public byte[] ToArray() => _out.ToArray();

    // ---- Encoding helpers -------------------------------------------------------------------------------------

    public static byte[] PropList(params Prop[] props)
    {
        var ms = new MemoryStream();
        ms.Write(U32((uint)props.Length));
        foreach (var p in props) ms.Write(p.Encode());
        return ms.ToArray();
    }

    public static ushort Sum(byte[] data) { uint s = 0; foreach (var b in data) s += b; return (ushort)s; }
    public static byte[] U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(b, v); return b; }
    public static byte[] U16(ushort v) { var b = new byte[2]; BinaryPrimitives.WriteUInt16LittleEndian(b, v); return b; }
    public static byte[] Str8(string s, int codePage = 1252) =>
        CodePagesEncodingProvider.Instance.GetEncoding(codePage)!.GetBytes(s + "\0");
    public static byte[] Dtr(DateTime t)
    {
        var b = new byte[14];
        int[] v = { t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second, ((int)t.DayOfWeek + 6) % 7 + 1 };
        for (int i = 0; i < 7; i++) BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2 * i), (ushort)v[i]);
        return b;
    }
    public static byte[] Trp(string name, string typeAndAddress)
    {
        byte[] n = Encoding.ASCII.GetBytes(name + "\0"), e = Encoding.ASCII.GetBytes(typeAndAddress + "\0");
        var b = new byte[8 + n.Length + e.Length + 8];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 0x0004);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)b.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), (ushort)n.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), (ushort)e.Length);
        n.CopyTo(b, 8);
        e.CopyTo(b, 8 + n.Length);
        return b;
    }
    private static int Pad(int n) => (4 - (n & 3)) & 3;
    internal static byte[] Padded(byte[] v, byte fill = 0) => v.Concat(Enumerable.Repeat(fill, Pad(v.Length))).ToArray();

    /// <summary>One encapsulated property ([MS-OXTNEF] 2.1.3.4).</summary>
    internal sealed class Prop
    {
        public ushort Id; public ushort Type; public Guid? Set; public uint? Lid; public string? Name;
        public byte[][] Values = Array.Empty<byte[]>(); public bool Fixed; public bool Multi;
        public uint? SizeOverride;
        /// <summary>The byte padding is filled with (the spec's writers use zero).</summary>
        public byte PadFill;

        public byte[] Encode()
        {
            var ms = new MemoryStream();
            ms.Write(U16(Type));
            ms.Write(U16(Id));
            if (Set is Guid g)
            {
                ms.Write(g.ToByteArray());
                if (Name is string s)
                {
                    byte[] chars = Encoding.Unicode.GetBytes(s + "\0");
                    ms.Write(U32(1)); ms.Write(U32((uint)chars.Length)); ms.Write(Padded(chars));
                }
                else { ms.Write(U32(0)); ms.Write(U32(Lid ?? 0)); }
            }
            if (Fixed)
            {
                if (Multi) ms.Write(U32((uint)Values.Length));
                foreach (var v in Values) ms.Write(Padded(v));
            }
            else
            {
                ms.Write(U32((uint)Values.Length));
                foreach (var v in Values) { ms.Write(U32(SizeOverride ?? (uint)v.Length)); ms.Write(Padded(v, PadFill)); }
            }
            return ms.ToArray();
        }

        public static Prop Unicode(ushort id, string s) => new() { Id = id, Type = 0x001F, Values = new[] { Encoding.Unicode.GetBytes(s + "\0") } };
        public static Prop String8(ushort id, string s, int cp = 1252) => new() { Id = id, Type = 0x001E, Values = new[] { Str8(s, cp) } };
        public static Prop Binary(ushort id, byte[] b) => new() { Id = id, Type = 0x0102, Values = new[] { b } };
        public static Prop Int32(ushort id, int v) => new() { Id = id, Type = 0x0003, Fixed = true, Values = new[] { BitConverter.GetBytes(v) } };
        public static Prop Int16(ushort id, short v) => new() { Id = id, Type = 0x0002, Fixed = true, Values = new[] { BitConverter.GetBytes(v) } };
        public static Prop Bool(ushort id, bool v) => new() { Id = id, Type = 0x000B, Fixed = true, Values = new[] { BitConverter.GetBytes((ushort)(v ? 1 : 0)) } };
        public static Prop Time(ushort id, DateTimeOffset t) => new() { Id = id, Type = 0x0040, Fixed = true, Values = new[] { BitConverter.GetBytes(t.UtcDateTime.ToFileTimeUtc()) } };
        public static Prop Object(ushort id, Guid iid, byte[] data) => new() { Id = id, Type = 0x000D, Values = new[] { iid.ToByteArray().Concat(data).ToArray() } };
        public static Prop MultiUnicode(ushort id, params string[] s) => new() { Id = id, Type = 0x101F, Multi = true, Values = s.Select(x => Encoding.Unicode.GetBytes(x + "\0")).ToArray() };
        public static Prop MultiInt32(ushort id, params int[] v) => new() { Id = id, Type = 0x1003, Fixed = true, Multi = true, Values = v.Select(BitConverter.GetBytes).ToArray() };
        public static Prop NamedNumber(Guid set, uint lid, Prop value) { value.Id = 0x8000; value.Set = set; value.Lid = lid; return value; }
        public static Prop NamedString(Guid set, string name, Prop value) { value.Id = 0x8001; value.Set = set; value.Name = name; return value; }
    }
}
