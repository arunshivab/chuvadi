using System;

namespace Chuvadi.Print
{
    /// <summary>
    /// Media types (RFC 6838) as Chuvadi.Print uses them for a job's document (1.0.0, G1). A media type is kept exactly
    /// as the caller gave it; comparisons ignore case and any parameters (<c>text/plain; charset=utf-8</c> is
    /// <c>text/plain</c>). Nothing is guessed from the document's bytes.
    /// </summary>
    public static class MediaTypes
    {
        /// <summary><c>application/pdf</c>: what every job built from PDF bytes is.</summary>
        public const string Pdf = "application/pdf";

        /// <summary>True when <paramref name="mediaType"/> has the form <c>type/subtype</c>, optionally with parameters.</summary>
        public static bool IsValid(string? mediaType)
        {
            if (string.IsNullOrWhiteSpace(mediaType)) return false;
            string essence = Essence(mediaType);
            int slash = essence.IndexOf('/');
            if (slash <= 0 || slash == essence.Length - 1 || essence.IndexOf('/', slash + 1) >= 0) return false;
            foreach (char c in essence)
                if (c <= ' ' || c >= 0x7F || c == '(' || c == ')' || c == '<' || c == '>' || c == '@' || c == ','
                    || c == ';' || c == ':' || c == '\\' || c == '"' || c == '[' || c == ']' || c == '?' || c == '=')
                    return false;
            return true;
        }

        /// <summary>The type and subtype without parameters or surrounding spaces, as given (case kept).</summary>
        public static string Essence(string mediaType)
        {
            if (mediaType is null) throw new ArgumentNullException(nameof(mediaType));
            int semicolon = mediaType.IndexOf(';');
            return (semicolon >= 0 ? mediaType.Substring(0, semicolon) : mediaType).Trim();
        }

        /// <summary>True when the two media types name the same type and subtype (case and parameters ignored).</summary>
        public static bool Same(string? a, string? b)
            => a is not null && b is not null && string.Equals(Essence(a), Essence(b), StringComparison.OrdinalIgnoreCase);

        /// <summary>True when <paramref name="mediaType"/> is <c>application/pdf</c>.</summary>
        public static bool IsPdf(string? mediaType) => Same(mediaType, Pdf);

        internal static string Require(string mediaType, string parameterName)
        {
            if (mediaType is null) throw new ArgumentNullException(parameterName);
            if (!IsValid(mediaType)) throw new ArgumentException("Not a media type (type/subtype): '" + mediaType + "'.", parameterName);
            return mediaType;
        }
    }
}
