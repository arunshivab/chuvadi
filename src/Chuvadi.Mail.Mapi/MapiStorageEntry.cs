using System;
using System.Collections.Generic;
using System.Threading;
using Chuvadi.Internal.Cfb;
using Chuvadi.Mail.Mapi.Internal.Msg;

namespace Chuvadi.Mail.Mapi;

/// <summary>
/// One storage or stream inside an OLE object attachment (an attachment of kind
/// <see cref="MapiAttachmentKind.OleStorage"/>), as listed by <see cref="MapiAttachment.GetOleStorageEntries"/>.
/// Names are exactly as stored; data is read only when asked for, within
/// <see cref="MapiReaderOptions.MaxAttachmentBytes"/>.
/// </summary>
public sealed class MapiStorageEntry
{
    private readonly CfbReader _reader;
    private readonly CfbEntry _entry;
    private readonly MapiReaderOptions _options;

    private MapiStorageEntry(CfbReader reader, CfbEntry entry, string path, MapiReaderOptions options)
    {
        _reader = reader;
        _entry = entry;
        _options = options;
        Path = path;
    }

    /// <summary>The names from the object's top down, joined with '/', exactly as stored (a name may itself hold '/').</summary>
    public string Path { get; }
    /// <summary>The entry's own name, exactly as stored (control characters such as \u0001 included).</summary>
    public string Name => _entry.Name;
    public bool IsStorage => _entry.IsStorage;
    /// <summary>A stream's size in bytes; 0 for a storage.</summary>
    public long Size => _entry.IsStream ? _entry.Size : 0;
    /// <summary>The storage's class id as stored.</summary>
    public Guid ClassId => _entry.Clsid;

    /// <summary>A stream's bytes, exactly as stored.</summary>
    public byte[] ReadAllBytes(CancellationToken cancellationToken = default)
    {
        if (!_entry.IsStream)
            throw new InvalidOperationException("This entry is a storage, not a stream.");
        return MsgStreamSource.Read(_reader, _entry, _options.MaxAttachmentBytes, MapiLimit.AttachmentBytes, cancellationToken);
    }

    public override string ToString() => (IsStorage ? "storage " : "stream ") + Path;

    /// <summary>Every entry below <paramref name="top"/>, depth first, without recursion.</summary>
    internal static IReadOnlyList<MapiStorageEntry> List(CfbReader reader, CfbEntry top, MapiReaderOptions options, CancellationToken ct)
    {
        var result = new List<MapiStorageEntry>();
        var stack = new Stack<(CfbEntry Entry, string Path)>();
        for (int i = top.Children.Count - 1; i >= 0; i--)
            stack.Push((top.Children[i], top.Children[i].Name));
        while (stack.Count > 0)
        {
            if ((result.Count & 0xFF) == 0)
                ct.ThrowIfCancellationRequested();
            var (e, path) = stack.Pop();
            result.Add(new MapiStorageEntry(reader, e, path, options));
            for (int i = e.Children.Count - 1; i >= 0; i--)
                stack.Push((e.Children[i], path + "/" + e.Children[i].Name));
        }
        return result;
    }
}
