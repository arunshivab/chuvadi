using System.Collections.Generic;

namespace Chuvadi.Markup.Sanitization
{
    /// <summary>
    /// The URLs of a <c>srcset</c> value, split as the WHATWG HTML standard's "parse a srcset attribute" algorithm does
    /// (D-1418). Only the URLs are kept; descriptors are skipped. A URL is a run of characters that are not ASCII
    /// whitespace; commas at its end end it (so a <c>data:</c> URL keeps the commas inside it); a descriptor list runs to
    /// the next comma outside parentheses.
    /// </summary>
    internal static class SrcsetUrls
    {
        private static bool IsAsciiWhitespace(char c) => c is ' ' or '\t' or '\n' or '\f' or '\r';

        public static List<string> Parse(string value)
        {
            var urls = new List<string>();
            int i = 0, n = value.Length;
            while (true)
            {
                // splitting loop: skip ASCII whitespace and commas
                while (i < n && (IsAsciiWhitespace(value[i]) || value[i] == ',')) i++;
                if (i >= n) return urls;

                // the URL: characters that are not ASCII whitespace
                int start = i;
                while (i < n && !IsAsciiWhitespace(value[i])) i++;
                int end = i;
                if (value[end - 1] == ',')
                {
                    // trailing commas end the URL, and there are no descriptors
                    while (end > start && value[end - 1] == ',') end--;
                    if (end > start) urls.Add(value.Substring(start, end - start));
                    continue;
                }
                urls.Add(value.Substring(start, end - start));

                // descriptors: up to a comma outside parentheses, or the end
                bool inParens = false;
                while (i < n)
                {
                    char c = value[i];
                    if (inParens)
                    {
                        if (c == ')') inParens = false;
                    }
                    else if (c == '(')
                    {
                        inParens = true;
                    }
                    else if (c == ',')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
            }
        }
    }
}
