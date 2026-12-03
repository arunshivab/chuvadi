namespace Chuvadi.Mail.Mapi.Tests;

public class OptionsTests
{
    [Fact]
    public void Defaults_are_the_approved_untrusted_values()
    {
        var o = new MapiReaderOptions();
        Assert.Equal(100L * 1024 * 1024, o.MaxInputBytes);
        Assert.Equal(65_536, o.MaxDirectoryEntries);
        Assert.Equal(32, o.MaxStorageDepth);
        Assert.Equal(8, o.MaxNestingDepth);
        Assert.Equal(1_000, o.MaxAttachments);
        Assert.Equal(5_000, o.MaxTotalAttachments);
        Assert.Equal(10_000, o.MaxRecipients);
        Assert.Equal(10_000, o.MaxPropertiesPerObject);
        Assert.Equal(32_767, o.MaxNamedProperties);
        Assert.Equal(65_536, o.MaxMultiValueElements);
        Assert.Equal(64L * 1024 * 1024, o.MaxPropertyBytes);
        Assert.Equal(100L * 1024 * 1024, o.MaxAttachmentBytes);
        Assert.Equal(4, o.MaxTotalBytesReadMultiple);
        Assert.Equal(64L * 1024 * 1024, o.MaxRtfDecompressedBytes);
        Assert.Equal(256, o.MaxRtfGroupDepth);
        Assert.Equal(16 * 1024 * 1024, o.MaxRtfTokens);
        Assert.True(o.VerifyRtfCrc);
        Assert.Equal(1252, o.FallbackCodePage);
        Assert.Null(o.TnefMimeCodePage);
        Assert.Equal(100_000, o.MaxTnefAttributes);
        Assert.Equal(64L * 1024 * 1024, o.MaxTnefAttributeBytes);
        Assert.True(o.VerifyTnefChecksums);
        Assert.False(o.IsTrustedPreset);
    }

    [Fact]
    public void Trusted_preset_is_the_approved_values()
    {
        var o = MapiReaderOptions.ForTrustedInput();
        Assert.Equal(2L * 1024 * 1024 * 1024, o.MaxInputBytes);
        Assert.Equal(1_048_576, o.MaxDirectoryEntries);
        Assert.Equal(128, o.MaxStorageDepth);
        Assert.Equal(32, o.MaxNestingDepth);
        Assert.Equal(10_000, o.MaxAttachments);
        Assert.Equal(100_000, o.MaxTotalAttachments);
        Assert.Equal(100_000, o.MaxRecipients);
        Assert.Equal(100_000, o.MaxPropertiesPerObject);
        Assert.Equal(32_767, o.MaxNamedProperties);
        Assert.Equal(1_048_576, o.MaxMultiValueElements);
        Assert.Equal(1L * 1024 * 1024 * 1024, o.MaxPropertyBytes);
        Assert.Equal(2L * 1024 * 1024 * 1024, o.MaxAttachmentBytes);
        Assert.Null(o.MaxTotalBytesReadMultiple);
        Assert.Equal(1L * 1024 * 1024 * 1024, o.MaxRtfDecompressedBytes);
        Assert.Equal(1_024, o.MaxRtfGroupDepth);
        Assert.Null(o.MaxRtfTokens);
        Assert.True(o.VerifyRtfCrc);
        Assert.Null(o.TnefMimeCodePage);
        Assert.Null(o.MaxTnefAttributes);
        Assert.Equal(1L * 1024 * 1024 * 1024, o.MaxTnefAttributeBytes);
        Assert.True(o.VerifyTnefChecksums);
        Assert.True(o.IsTrustedPreset);
    }

    [Fact]
    public void Fallback_code_page_must_be_decodable()
    {
        var o = new MapiReaderOptions();
        Assert.Throws<ArgumentOutOfRangeException>(() => o.FallbackCodePage = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => o.FallbackCodePage = 99999);
        o.FallbackCodePage = 932;
        Assert.Equal(932, o.FallbackCodePage);
    }

    [Fact]
    public void Tnef_mime_code_page_must_be_decodable_or_null()
    {
        var o = new MapiReaderOptions();
        Assert.Throws<ArgumentOutOfRangeException>(() => o.TnefMimeCodePage = 99999);
        o.TnefMimeCodePage = 932;
        Assert.Equal(932, o.TnefMimeCodePage);
        o.TnefMimeCodePage = null;
        Assert.Null(o.TnefMimeCodePage);
    }

    [Fact]
    public void Clone_is_independent_and_keeps_the_preset_mark()
    {
        var o = MapiReaderOptions.ForTrustedInput();
        var c = o.Clone();
        c.MaxAttachments = 5;
        Assert.Equal(10_000, o.MaxAttachments);
        Assert.True(c.IsTrustedPreset);
    }
}
