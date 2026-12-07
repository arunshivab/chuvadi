using Chuvadi.Internal.Cfb;

namespace Chuvadi.Slides.Internal;

/// <summary>
/// Compound-file errors at the package boundary, for the encrypted .pptx container and the .ppt reader alike: limits
/// become <see cref="SlidesSecurityLimitException"/> (input → InputBytes, stream → PartBytes, directory entries →
/// Records, storage depth → RecordDepth), damage becomes <see cref="SlidesFormatException"/>.
/// </summary>
internal static class CfbErrors
{
    public static SlidesFormatException Map(CfbFormatException ex, ReadContext ctx)
    {
        if (ex is CfbLimitExceededException l)
        {
            SlidesLimit limit = l.Limit switch
            {
                CfbLimit.InputBytes => SlidesLimit.InputBytes,
                CfbLimit.DirectoryEntries => SlidesLimit.Records,
                CfbLimit.StorageDepth => SlidesLimit.RecordDepth,
                _ => SlidesLimit.PartBytes,
            };
            return ctx.Limit(limit, l.Actual, l.Maximum, l.Path);
        }
        return ctx.Malformed("The compound file is damaged: " + ex.Message, ex.Path, ex);
    }
}
