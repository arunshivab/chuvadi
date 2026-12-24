namespace Chuvadi.Slides.Internal;

/// <summary>
/// Writes a count with its noun in the right number ("1 shape", "2 shapes") for warning and exception messages. r6
/// (D-662): the count is written in the invariant culture ("1,001"), so a message reads the same on every machine.
/// </summary>
internal static class Plural
{
    public static string Count(long n, string singular, string plural) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " " + (n == 1 ? singular : plural);

    public static string Noun(long n, string singular, string plural) => n == 1 ? singular : plural;
}
