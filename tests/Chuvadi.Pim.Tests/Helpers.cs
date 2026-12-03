using System.Text;
using Chuvadi.Pim.Contacts;

namespace Chuvadi.Pim.Tests;

internal static class Helpers
{
    /// <summary>
    /// LF line ends (D-462). Every multi-line sample text in these tests goes through this once, so the tests read the
    /// same text whether the checkout gave the source file LF or CRLF (GitHub's Windows runner gives CRLF).
    /// SourceLineEndingTests checks that no multi-line literal skips it.
    /// </summary>
    internal static string Lf(string s) => s.ReplaceLineEndings("\n");

    /// <summary>CRLF line ends, as real files have.</summary>
    internal static string Crlf(string s) => s.Replace("\r\n", "\n").Replace("\n", "\r\n");

    /// <summary>Reads bytes with a given file encoding through the internal core (skips detection).</summary>
    internal static VCardReadResult ReadBytes(byte[] bytes, Encoding fileEncoding, VCardReaderOptions? options = null)
    {
        byte[] prepared = VCardReader.PrepareBytes(bytes, fileEncoding, out Encoding header);
        return VCardReader.ReadCore(prepared, header, fileEncoding, EncodingSource.Caller, fromString: false,
            options ?? new VCardReaderOptions(), CancellationToken.None);
    }

    internal static VCard One(string text, VCardReaderOptions? o = null) => VCardReader.Read(Crlf(text), o).Cards.Single();
}
