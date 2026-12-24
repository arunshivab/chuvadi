using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Chuvadi.Slides.Internal;

namespace Chuvadi.Slides.Legacy.Internal;

/// <summary>A record ([MS-PPT] §2.3.1 RecordHeader): version, instance, type, and its body's place in the stream.</summary>
internal readonly record struct Rec(int Version, int Instance, int Type, int Offset, int Length)
{
    public bool IsContainer => Version == 0xF;
    public int End => Offset + Length;
}

/// <summary>
/// Bounded reading of the record trees of the PowerPoint Document stream ([MS-PPT] §2.3) and OfficeArt drawings
/// ([MS-ODRAW] §2.2). Every record's length is checked against its parent's end and the stream's end before it is
/// used, nesting against <see cref="SlidesReadOptions.MaxRecordDepth"/>, and the record count against
/// <see cref="SlidesReadOptions.MaxRecords"/>. Children are walked without recursion except where a container is
/// opened by the caller.
/// </summary>
internal sealed class RecordReader
{
    private readonly byte[] _data;
    private readonly ReadContext _ctx;
    private readonly string _stream;
    private long _records;

    public RecordReader(byte[] data, ReadContext ctx, string stream)
    {
        _data = data;
        _ctx = ctx;
        _stream = stream;
    }

    public byte[] Data => _data;

    /// <summary>The record whose header starts at <paramref name="offset"/>, within <paramref name="limit"/>.</summary>
    public Rec? At(int offset, int limit)
    {
        if (offset < 0 || offset > limit - 8 || limit > _data.Length) return null;
        ushort verInst = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(offset));
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(offset + 2));
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(offset + 4));
        if (len > (uint)(limit - offset - 8)) return null;
        if (_ctx.Options.MaxRecords is int max && ++_records > max) throw _ctx.Limit(SlidesLimit.Records, _records, max, _stream);
        if ((_records & 1023) == 0) _ctx.ThrowIfCancelled();
        return new Rec(verInst & 0xF, verInst >> 4, type, offset + 8, (int)len);
    }

    /// <summary>The children of a container. A child that does not fit ends the list (the rest is damage).</summary>
    public List<Rec> Children(Rec parent, int depth)
    {
        if (_ctx.Options.MaxRecordDepth is int maxDepth && depth > maxDepth)
            throw _ctx.Limit(SlidesLimit.RecordDepth, depth, maxDepth, _stream);
        var list = new List<Rec>();
        int p = parent.Offset;
        while (p <= parent.End - 8)
        {
            Rec? r = At(p, parent.End);
            if (r is null) break;
            list.Add(r.Value);
            p = r.Value.End;
        }
        return list;
    }

    public Rec? Child(Rec parent, int type, int depth)
    {
        foreach (Rec r in Children(parent, depth)) if (r.Type == type) return r;
        return null;
    }

    public ReadOnlySpan<byte> Body(Rec r) => _data.AsSpan(r.Offset, r.Length);

    public uint U32(Rec r, int at) => at + 4 <= r.Length ? BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(r.Offset + at)) : 0;
    public int I32(Rec r, int at) => at + 4 <= r.Length ? BinaryPrimitives.ReadInt32LittleEndian(_data.AsSpan(r.Offset + at)) : 0;
    public ushort U16(Rec r, int at) => at + 2 <= r.Length ? BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(r.Offset + at)) : (ushort)0;
    public short I16(Rec r, int at) => at + 2 <= r.Length ? BinaryPrimitives.ReadInt16LittleEndian(_data.AsSpan(r.Offset + at)) : (short)0;
}

/// <summary>Record types used here ([MS-PPT] §2.13.24 RecordType; [MS-ODRAW] §2.2).</summary>
internal static class RT
{
    public const int Document = 0x03E8, DocumentAtom = 0x03E9, Slide = 0x03EE, SlideAtom = 0x03EF, Notes = 0x03F0,
        NotesAtom = 0x03F1, Environment = 0x03F2, SlidePersistAtom = 0x03F3, MainMaster = 0x03F8, SlideShowSlideInfoAtom = 0x03F9,
        ColorSchemeAtom = 0x07F0, FontCollection = 0x07D5, PPDrawingGroup = 0x040B, PPDrawing = 0x040C,
        OEPlaceholderAtom = 0x0BC3, OutlineTextRefAtom = 0x0F9E, TextHeaderAtom = 0x0F9F, TextCharsAtom = 0x0FA0,
        StyleTextPropAtom = 0x0FA1, TextMasterStyleAtom = 0x0FA3, TextBytesAtom = 0x0FA8, FontEntityAtom = 0x0FB7,
        SlideListWithText = 0x0FF0, UserEditAtom = 0x0FF5, CurrentUserAtom = 0x0FF6, PersistDirectoryAtom = 0x1772,
        CryptSession10Container = 0x2F14, Interactive = 0x0FF2, InteractiveInfoAtom = 0x0FF3, TxInteractiveInfoAtom = 0x0FDF,
        ExHyperlink = 0x0FD7, ExHyperlinkAtom = 0x0FD3, CString = 0x0FBA, ExObjList = 0x0409,
        ProgTags = 0x1388, BlipCollection9 = 0x07F8, BlipEntity9Atom = 0x07F9, DggContainer = 0xF000, BStoreContainer = 0xF001, StyleTextProp9Atom = 0x0FAC, TextMasterStyle9Atom = 0x0FAD, OutlineTextProps9 = 0x0FAE, OutlineTextPropsHeader9Atom = 0x0FAF, ProgBinaryTag = 0x138A, BinaryTagDataBlob = 0x138B, Comment10 = 0x2EE0, Comment10Atom = 0x2EE1,
        AnimationInfo = 0x1014, RoundTripAnimationAtom12 = 0x2B0B, FontEmbedDataBlob = 0x0FB8, List = 0x07D0, FontCollection10 = 0x07D6, NamedShows = 0x0410, NamedShow = 0x0411, NamedShowSlidesAtom = 0x0412, Handout = 0x0FC9;

    public const int DgContainer = 0xF002, SpgrContainer = 0xF003, SpContainer = 0xF004, FSPGR = 0xF009, FSP = 0xF00A,
        FOPT = 0xF00B, ClientTextbox = 0xF00D, ChildAnchor = 0xF00F, ClientAnchor = 0xF010, ClientData = 0xF011,
        SecondaryFOPT = 0xF121, TertiaryFOPT = 0xF122;
}
