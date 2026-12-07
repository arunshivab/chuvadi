using System;
using Chuvadi.Internal.Cfb;

namespace Chuvadi.Mail.Mapi.Internal.Msg;

/// <summary>
/// The package boundary for the shared compound-file reader: its options come from <see cref="MapiReaderOptions"/>,
/// and its internal exceptions become this package's public ones. Nothing from <c>Chuvadi.Internal.Cfb</c> escapes.
/// </summary>
internal static class CfbBoundary
{
    public static CfbLimits Limits(MapiReaderOptions o)
    {
        // One stream may hold a property value or attachment data; the per-read caps below are the precise ones.
        long? maxStream = o.MaxPropertyBytes is long p && o.MaxAttachmentBytes is long a ? Math.Max(p, a) : null;
        return new CfbLimits
        {
            MaxInputBytes = o.MaxInputBytes,
            MaxDirectoryEntries = o.MaxDirectoryEntries,
            MaxStorageDepth = o.MaxStorageDepth,
            MaxStreamBytes = maxStream,
            MaxTotalBytesRead = null,
            MaxTotalBytesReadPerInputByte = o.MaxTotalBytesReadMultiple,
        };
    }

    public static T Call<T>(Func<T> action, MapiLimit streamLimit = MapiLimit.PropertyBytes)
    {
        try
        {
            return action();
        }
        catch (CfbLimitExceededException ex)
        {
            MapiLimit limit = ex.Limit switch
            {
                CfbLimit.InputBytes => MapiLimit.InputBytes,
                CfbLimit.DirectoryEntries => MapiLimit.DirectoryEntries,
                CfbLimit.StorageDepth => MapiLimit.StorageDepth,
                CfbLimit.TotalBytesRead => MapiLimit.TotalBytesRead,
                _ => streamLimit,
            };
            throw new MapiLimitExceededException(limit, ex.Maximum, ex.Actual, ex.Message, StoragePath(ex.Path));
        }
        catch (CfbFormatException ex) when (ex.Error == CfbError.UnsupportedVersion)
        {
            throw new MapiUnsupportedException(ex.Message, StoragePath(ex.Path));
        }
        catch (CfbFormatException ex)
        {
            throw new MapiFormatException(ex.Message, StoragePath(ex.Path), ex);
        }
    }

    public static void Call(Action action)
    {
        Call<object?>(() => { action(); return null; });
    }

    public static string? StoragePath(string? cfbPath) => cfbPath is null ? null : "/" + cfbPath;
}
