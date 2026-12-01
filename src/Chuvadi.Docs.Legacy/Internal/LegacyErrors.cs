using Chuvadi.Docs.Model;

namespace Chuvadi.Docs.Legacy.Internal;

internal static class LegacyErrors
{
    public const string ReadMessage = "Not a valid Word 97–2003 document:";

    public static DocxLimitExceededException Limit(string name, double limit, double actual, string what)
        => new(name, limit, actual, what + ". If the document comes from a trusted source, open it with LegacyDocReaderOptions.ForTrustedInput().");
}
