using System.Buffers.Binary;
using System.Text;

namespace Chuvadi.Internal.Tests;

/// <summary>
/// Test-side compound-file builder (v3 and v4), laid out simply and predictably so tests can patch single fields
/// to make hostile files. Independent of the shared writer (D-428 Q3a): the shared writer stays untouched.
/// </summary>
internal sealed class CfbTestBuilder
{
    public const uint Free = 0xFFFFFFFF, EndOfChain = 0xFFFFFFFE, FatSect = 0xFFFFFFFD, DifSect = 0xFFFFFFFC, NoStream = 0xFFFFFFFF;

    public sealed class Node
    {
        public required string Name;
        public bool IsStorage;
        public byte[] Data = Array.Empty<byte>();
        public List<Node> Children = new();
        public Guid Clsid;
        public uint State;
        public long Created, Modified;
    }

    public int Version { get; init; } = 3;
    public int SectorSize => Version == 3 ? 512 : 4096;
    public int MinFatSectors { get; init; }
    public bool ReverseStreamSectors { get; init; }
    public Node Root { get; } = new() { Name = "Root Entry", IsStorage = true };

    public Node Storage(string path) => GetOrAdd(path, storage: true);

    public Node Stream(string path, byte[] data)
    {
        var n = GetOrAdd(path, storage: false);
        n.Data = data;
        return n;
    }

    private Node GetOrAdd(string path, bool storage)
    {
        var parts = path.Split('/');
        var cur = Root;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            var next = cur.Children.FirstOrDefault(c => c.Name == parts[i] && (!last || c.IsStorage == storage));
            if (next is null || (last && !storage))
            {
                next = new Node { Name = parts[i], IsStorage = !last || storage };
                cur.Children.Add(next);
            }
            cur = next;
        }
        return cur;
    }

    public sealed class Built
    {
        public required byte[] Bytes;
        public required int SectorSize;
        public required List<uint> FatSectors;
        public required List<uint> DifatSectors;
        public required List<uint> DirSectors;
        public required List<uint> MiniFatSectors;
        public required List<uint> MiniStreamSectors;
        public required Dictionary<string, List<uint>> StreamSectors; // regular sectors, or mini sectors for mini streams
        public required Dictionary<string, int> EntryIndex;

        public long SectorOffset(uint s) => ((long)s + 1) * SectorSize;

        public uint GetFat(uint entry)
        {
            int per = SectorSize / 4;
            return BinaryPrimitives.ReadUInt32LittleEndian(Bytes.AsSpan((int)(SectorOffset(FatSectors[(int)(entry / per)]) + (entry % per) * 4)));
        }

        public void SetFat(uint entry, uint value)
        {
            int per = SectorSize / 4;
            BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan((int)(SectorOffset(FatSectors[(int)(entry / per)]) + (entry % per) * 4)), value);
        }

        public void SetMiniFat(uint entry, uint value)
        {
            int per = SectorSize / 4;
            BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan((int)(SectorOffset(MiniFatSectors[(int)(entry / per)]) + (entry % per) * 4)), value);
        }

        public int DirOffset(int index)
        {
            int per = SectorSize / 128;
            return (int)SectorOffset(DirSectors[index / per]) + (index % per) * 128;
        }

        public void SetDir32(string path, int field, uint value) =>
            BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan(DirOffset(EntryIndex[path]) + field), value);

        public void SetDir64(string path, int field, ulong value) =>
            BinaryPrimitives.WriteUInt64LittleEndian(Bytes.AsSpan(DirOffset(EntryIndex[path]) + field), value);

        public void SetDir16(string path, int field, ushort value) =>
            BinaryPrimitives.WriteUInt16LittleEndian(Bytes.AsSpan(DirOffset(EntryIndex[path]) + field), value);

        public void SetDir8(string path, int field, byte value) => Bytes[DirOffset(EntryIndex[path]) + field] = value;

        public void SetHeader16(int offset, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(Bytes.AsSpan(offset), v);
        public void SetHeader32(int offset, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(Bytes.AsSpan(offset), v);
    }

    public Built Build()
    {
        int ss = SectorSize;
        int per = ss / 4;
        // Flatten breadth-first: index 0 is the root.
        var entries = new List<(Node node, string path)> { (Root, "") };
        for (int i = 0; i < entries.Count; i++)
            foreach (var c in entries[i].node.Children)
                entries.Add((c, entries[i].path.Length == 0 ? c.Name : entries[i].path + "/" + c.Name));
        var index = new Dictionary<Node, int>();
        for (int i = 0; i < entries.Count; i++) index[entries[i].node] = i;

        int dirSectors = (entries.Count * 128 + ss - 1) / ss;
        var mini = entries.Where(e => !e.node.IsStorage && e.node.Data.Length > 0 && e.node.Data.Length < 4096).ToList();
        var regular = entries.Where(e => !e.node.IsStorage && e.node.Data.Length >= 4096).ToList();
        int miniSectors = mini.Sum(e => (e.node.Data.Length + 63) / 64);
        int miniFatSectors = (miniSectors * 4 + ss - 1) / ss;
        int miniStreamSectors = (miniSectors * 64 + ss - 1) / ss;
        int regularSectors = regular.Sum(e => (e.node.Data.Length + ss - 1) / ss);
        int t = dirSectors + miniFatSectors + miniStreamSectors + regularSectors;
        int fat = Math.Max(1, MinFatSectors), difat = 0;
        while (true)
        {
            int needFat = Math.Max(Math.Max(1, MinFatSectors), (t + fat + difat + per - 1) / per);
            int needDifat = needFat > 109 ? (needFat - 109 + per - 2) / (per - 1) : 0;
            if (needFat == fat && needDifat == difat) break;
            fat = needFat; difat = needDifat;
        }
        int total = fat + difat + t;
        var bytes = new byte[(long)(total + 1) * ss];
        var fatTable = Enumerable.Repeat(Free, fat * per).ToArray();

        uint next = 0;
        List<uint> Take(int n) { var l = new List<uint>(); for (int i = 0; i < n; i++) l.Add(next++); return l; }
        void Chain(List<uint> l) { for (int i = 0; i < l.Count; i++) fatTable[l[i]] = i + 1 < l.Count ? l[i + 1] : EndOfChain; }

        var fatS = Take(fat); foreach (var s in fatS) fatTable[s] = FatSect;
        var difS = Take(difat); foreach (var s in difS) fatTable[s] = DifSect;
        var dirS = Take(dirSectors); Chain(dirS);
        var mfS = Take(miniFatSectors); Chain(mfS);
        var msS = Take(miniStreamSectors); Chain(msS);
        var streamSectors = new Dictionary<string, List<uint>>();
        foreach (var e in regular)
        {
            var l = Take((e.node.Data.Length + ss - 1) / ss);
            if (ReverseStreamSectors) l.Reverse();
            Chain(l);
            streamSectors[e.path] = l;
            for (int i = 0; i < l.Count; i++)
            {
                int n = Math.Min(ss, e.node.Data.Length - i * ss);
                e.node.Data.AsSpan(i * ss, n).CopyTo(bytes.AsSpan((int)((l[i] + 1) * (long)ss)));
            }
        }

        // Mini stream.
        var miniStream = new byte[miniSectors * 64];
        var miniFat = Enumerable.Repeat(Free, Math.Max(miniFatSectors * per, 0)).ToArray();
        uint mnext = 0;
        foreach (var e in mini)
        {
            int n = (e.node.Data.Length + 63) / 64;
            var l = new List<uint>();
            for (int i = 0; i < n; i++) l.Add(mnext++);
            for (int i = 0; i < n; i++) miniFat[l[i]] = i + 1 < n ? l[i + 1] : EndOfChain;
            e.node.Data.CopyTo(miniStream, l[0] * 64);
            streamSectors[e.path] = l;
        }
        for (int i = 0; i < msS.Count; i++)
        {
            int n = Math.Min(ss, miniStream.Length - i * ss);
            miniStream.AsSpan(i * ss, n).CopyTo(bytes.AsSpan((int)((msS[i] + 1) * (long)ss)));
        }
        for (int i = 0; i < mfS.Count; i++)
            for (int j = 0; j < per; j++)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)((mfS[i] + 1) * (long)ss) + j * 4), miniFat[i * per + j]);

        // Directory.
        var dir = new byte[dirSectors * ss];
        for (int i = 0; i < entries.Count; i++)
        {
            var (node, _) = entries[i];
            var d = dir.AsSpan(i * 128, 128);
            var nameBytes = Encoding.Unicode.GetBytes(node.Name);
            nameBytes.CopyTo(d);
            BinaryPrimitives.WriteUInt16LittleEndian(d.Slice(64), (ushort)(nameBytes.Length + 2));
            d[66] = (byte)(i == 0 ? 5 : node.IsStorage ? 1 : 2);
            d[67] = 1;
            BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(68), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(72), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(76), node.Children.Count > 0 ? (uint)index[node.Children[0]] : NoStream);
            node.Clsid.TryWriteBytes(d.Slice(80, 16));
            BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(96), node.State);
            BinaryPrimitives.WriteInt64LittleEndian(d.Slice(100), node.Created);
            BinaryPrimitives.WriteInt64LittleEndian(d.Slice(108), node.Modified);
            uint start = EndOfChain; ulong size = 0;
            if (i == 0) { start = msS.Count > 0 ? msS[0] : EndOfChain; size = (ulong)miniStream.Length; }
            else if (!node.IsStorage && node.Data.Length > 0)
            {
                start = streamSectors[entries[i].path][0];
                size = (ulong)node.Data.Length;
            }
            BinaryPrimitives.WriteUInt32LittleEndian(d.Slice(116), start);
            BinaryPrimitives.WriteUInt64LittleEndian(d.Slice(120), size);
        }
        // Siblings: a right-leaning chain in name order (valid as a tree; the reader does not check colours).
        foreach (var (node, _) in entries)
            for (int c = 0; c + 1 < node.Children.Count; c++)
                BinaryPrimitives.WriteUInt32LittleEndian(dir.AsSpan(index[node.Children[c]] * 128 + 72), (uint)index[node.Children[c + 1]]);
        for (int i = dirSectors * ss / 128 - 1; i >= entries.Count; i--)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dir.AsSpan(i * 128 + 68), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(dir.AsSpan(i * 128 + 72), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(dir.AsSpan(i * 128 + 76), NoStream);
        }
        for (int i = 0; i < dirS.Count; i++)
            dir.AsSpan(i * ss, ss).CopyTo(bytes.AsSpan((int)((dirS[i] + 1) * (long)ss)));

        // FAT and DIFAT.
        for (int i = 0; i < fatS.Count; i++)
            for (int j = 0; j < per; j++)
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan((int)((fatS[i] + 1) * (long)ss) + j * 4), fatTable[i * per + j]);
        var h = bytes.AsSpan(0, 512);
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(h);
        BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(24), 0x3E);
        BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(26), (ushort)Version);
        BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(28), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(30), (ushort)(Version == 3 ? 9 : 12));
        BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(32), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(40), Version == 3 ? 0u : (uint)dirSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(44), (uint)fat);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(48), dirS[0]);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(56), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(60), mfS.Count > 0 ? mfS[0] : EndOfChain);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(64), (uint)mfS.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(68), difS.Count > 0 ? difS[0] : EndOfChain);
        BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(72), (uint)difS.Count);
        for (int i = 0; i < 109; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(76 + i * 4), i < fatS.Count ? fatS[i] : Free);
        int k = 109;
        for (int d = 0; d < difS.Count; d++)
        {
            var sp = bytes.AsSpan((int)((difS[d] + 1) * (long)ss), ss);
            for (int j = 0; j < per - 1; j++)
                BinaryPrimitives.WriteUInt32LittleEndian(sp.Slice(j * 4), k < fatS.Count ? fatS[k++] : Free);
            BinaryPrimitives.WriteUInt32LittleEndian(sp.Slice(ss - 4), d + 1 < difS.Count ? difS[d + 1] : EndOfChain);
        }

        return new Built
        {
            Bytes = bytes, SectorSize = ss, FatSectors = fatS, DifatSectors = difS, DirSectors = dirS,
            MiniFatSectors = mfS, MiniStreamSectors = msS, StreamSectors = streamSectors,
            EntryIndex = entries.Select((e, i) => (e.path, i)).ToDictionary(x => x.path, x => x.i),
        };
    }

    public static byte[] Pattern(int length, int seed)
    {
        var b = new byte[length];
        new Random(seed).NextBytes(b);
        return b;
    }
}
