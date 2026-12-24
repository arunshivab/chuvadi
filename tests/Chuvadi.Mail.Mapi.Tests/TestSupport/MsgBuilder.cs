using System.Buffers.Binary;
using System.Text;
using Chuvadi.Internal.Crypto;

namespace Chuvadi.Mail.Mapi.Tests.TestSupport;

/// <summary>
/// Test-only .msg writer built from [MS-OXMSG] (never shipped), on top of the shared compound-file writer. Writes
/// valid files by default; each part can be bent to make the hostile variants the tests need.
/// </summary>
internal sealed class MsgBuilder
{
    public static readonly Guid PsMapi = new("00020328-0000-0000-C000-000000000046");
    public static readonly Guid PsPublicStrings = new("00020329-0000-0000-C000-000000000046");

    private readonly List<(uint Tag, uint Flags, byte[] Value)> _entries = new();
    private readonly List<CfbContainer.Node> _streams = new();
    public List<MsgBuilder> Recipients { get; } = new();
    public List<Attachment> Attachments { get; } = new();
    public List<(Guid Set, uint? Lid, string? Name)> Named { get; } = new();
    public int? HeaderSizeOverride { get; set; }
    public bool OmitPropertiesStream { get; set; }
    public List<CfbContainer.Node> ExtraNodes { get; } = new();
    /// <summary>Changes the property stream's header after it is filled (counts, reserved bytes).</summary>
    public Action<byte[]>? PatchHeader { get; set; }

    internal sealed class Attachment
    {
        public MsgBuilder Props { get; } = new();
        public MsgBuilder? Embedded { get; set; }
        public List<CfbContainer.Node>? CustomStorage { get; set; }
    }

    // ---- Properties --------------------------------------------------------------------------------------------

    public MsgBuilder Fixed(ushort id, ushort type, byte[] value, uint flags = 6)
    {
        var v = new byte[8];
        value.CopyTo(v, 0);
        _entries.Add(((uint)id << 16 | type, flags, v));
        return this;
    }

    public MsgBuilder Int32(ushort id, int v) => Fixed(id, 0x0003, BitConverter.GetBytes(v));
    public MsgBuilder Bool(ushort id, bool v) => Fixed(id, 0x000B, new[] { (byte)(v ? 1 : 0) });
    public MsgBuilder Time(ushort id, DateTimeOffset t) => Fixed(id, 0x0040, BitConverter.GetBytes(t.UtcDateTime.ToFileTimeUtc()));

    /// <summary>A variable-length property: its entry (with <paramref name="declaredSize"/>) and its stream.</summary>
    public MsgBuilder Stream(ushort id, ushort type, byte[] data, uint? declaredSize = null, bool omitStream = false)
    {
        uint tag = (uint)id << 16 | type;
        uint size = declaredSize ?? (uint)data.Length + type switch { 0x001F => 2u, 0x001E => 1u, _ => 0u };
        var v = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(v, size);
        _entries.Add((tag, 6, v));
        if (!omitStream)
            _streams.Add(Node($"__substg1.0_{tag:X8}", data));
        return this;
    }

    public MsgBuilder Unicode(ushort id, string s) => Stream(id, 0x001F, Encoding.Unicode.GetBytes(s));
    public MsgBuilder String8(ushort id, string s, int codePage = 1252) => Stream(id, 0x001E, CodePagesEncodingProvider.Instance.GetEncoding(codePage)!.GetBytes(s));
    public MsgBuilder Binary(ushort id, byte[] b) => Stream(id, 0x0102, b);

    public MsgBuilder MultiUnicode(ushort id, params string[] values)
    {
        uint tag = (uint)id << 16 | 0x101F;
        var lengths = new MemoryStream();
        for (int i = 0; i < values.Length; i++)
        {
            byte[] b = Encoding.Unicode.GetBytes(values[i] + "\0");
            lengths.Write(BitConverter.GetBytes(b.Length));
            _streams.Add(Node($"__substg1.0_{tag:X8}-{i:X8}", b));
        }
        return AddLengthStream(tag, lengths.ToArray());
    }

    public MsgBuilder MultiBinary(ushort id, params byte[][] values)
    {
        uint tag = (uint)id << 16 | 0x1102;
        var lengths = new MemoryStream();
        for (int i = 0; i < values.Length; i++)
        {
            lengths.Write(BitConverter.GetBytes(values[i].Length));
            lengths.Write(new byte[4]);
            _streams.Add(Node($"__substg1.0_{tag:X8}-{i:X8}", values[i]));
        }
        return AddLengthStream(tag, lengths.ToArray());
    }

    public MsgBuilder MultiInt32(ushort id, params int[] values)
    {
        uint tag = (uint)id << 16 | 0x1003;
        byte[] data = values.SelectMany(BitConverter.GetBytes).ToArray();
        return AddLengthStream(tag, data);
    }

    private MsgBuilder AddLengthStream(uint tag, byte[] data)
    {
        var v = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(v, (uint)data.Length);
        _entries.Add((tag, 6, v));
        _streams.Add(Node($"__substg1.0_{tag:X8}", data));
        return this;
    }

    /// <summary>Registers a named property (top level only) and returns its property id.</summary>
    public ushort Name(Guid set, uint? lid = null, string? name = null)
    {
        Named.Add((set, lid, name));
        return (ushort)(0x8000 + Named.Count - 1);
    }

    // ---- Writing -----------------------------------------------------------------------------------------------

    public byte[] ToArray()
    {
        var ms = new MemoryStream();
        CfbContainer.Write(ms, Nodes(HeaderSizeOverride ?? 32, top: true));
        return ms.ToArray();
    }

    private List<CfbContainer.Node> Nodes(int headerSize, bool top)
    {
        var nodes = new List<CfbContainer.Node>();
        if (!OmitPropertiesStream)
        {
            var props = new MemoryStream();
            var header = new byte[headerSize];
            if (headerSize >= 24)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), (uint)Recipients.Count);
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)Attachments.Count);
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)Recipients.Count);
                BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), (uint)Attachments.Count);
            }
            PatchHeader?.Invoke(header);
            props.Write(header);
            foreach (var (tag, flags, value) in _entries)
            {
                props.Write(BitConverter.GetBytes(tag));
                props.Write(BitConverter.GetBytes(flags));
                props.Write(value);
            }
            nodes.Add(Node("__properties_version1.0", props.ToArray()));
        }
        nodes.AddRange(_streams);
        for (int i = 0; i < Recipients.Count; i++)
            nodes.Add(Storage($"__recip_version1.0_#{i:X8}", Recipients[i].Nodes(Recipients[i].HeaderSizeOverride ?? 8, false)));
        for (int i = 0; i < Attachments.Count; i++)
        {
            var a = Attachments[i];
            var children = a.Props.Nodes(a.Props.HeaderSizeOverride ?? 8, false);
            if (a.Embedded is not null)
                children.Add(Storage("__substg1.0_3701000D", a.Embedded.Nodes(a.Embedded.HeaderSizeOverride ?? 24, false)));
            if (a.CustomStorage is not null)
                children.Add(Storage("__substg1.0_3701000D", a.CustomStorage));
            nodes.Add(Storage($"__attach_version1.0_#{i:X8}", children));
        }
        if (top && Named.Count > 0)
            nodes.Add(Storage("__nameid_version1.0", NameMapStreams()));
        nodes.AddRange(ExtraNodes);
        return nodes;
    }

    private List<CfbContainer.Node> NameMapStreams()
    {
        var guids = new List<Guid>();
        var entries = new MemoryStream();
        var strings = new MemoryStream();
        for (int i = 0; i < Named.Count; i++)
        {
            var (set, lid, name) = Named[i];
            int guidIndex;
            if (set == PsMapi) guidIndex = 1;
            else if (set == PsPublicStrings) guidIndex = 2;
            else
            {
                int at = guids.IndexOf(set);
                if (at < 0) { guids.Add(set); at = guids.Count - 1; }
                guidIndex = at + 3;
            }
            uint first;
            if (name is not null)
            {
                first = (uint)strings.Length;
                byte[] chars = Encoding.Unicode.GetBytes(name);
                strings.Write(BitConverter.GetBytes(chars.Length));
                strings.Write(chars);
                while (strings.Length % 4 != 0) strings.WriteByte(0);
            }
            else first = lid ?? 0;
            uint info = (uint)i << 16 | (uint)guidIndex << 1 | (name is not null ? 1u : 0u);
            entries.Write(BitConverter.GetBytes(first));
            entries.Write(BitConverter.GetBytes(info));
        }
        return new List<CfbContainer.Node>
        {
            Node("__substg1.0_00020102", guids.SelectMany(g => g.ToByteArray()).ToArray()),
            Node("__substg1.0_00030102", entries.ToArray()),
            Node("__substg1.0_00040102", strings.ToArray()),
        };
    }

    public static CfbContainer.Node Node(string name, byte[] data) =>
        new() { Name = name, Type = CfbContainer.TypeStream, Data = data };

    public static CfbContainer.Node Storage(string name, List<CfbContainer.Node> children) =>
        new() { Name = name, Type = CfbContainer.TypeStorage, Children = children };
}
