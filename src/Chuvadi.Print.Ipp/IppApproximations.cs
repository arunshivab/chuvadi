using System;
using System.Collections.Generic;

namespace Chuvadi.Print.Ipp
{
    /// <summary>
    /// The IPP job ticket's approximations as print warnings (1.0.0, D-516), so they reach <see cref="PrintResult.WarningDetails"/>
    /// and the audit instead of staying on <c>LastApproximations</c>. Two-sided and colour notes keep the codes the job
    /// itself uses (the job leaves out a duplicate); every other note is <see cref="PrintWarningCode.SettingApproximated"/>.
    /// </summary>
    internal static class IppApproximations
    {
        /// <summary>How <see cref="IppJobTicket"/> starts its sides note ("sides two-sided-long-edge not supported; …").</summary>
        internal const string SidesNote = "sides ";

        /// <summary>How <see cref="IppJobTicket"/> starts its colour-mode note ("print-color-mode color not supported; …").</summary>
        internal const string ColorNote = "print-color-mode ";

        public static PrintWarning ToWarning(string note)
        {
            if (note is null) throw new ArgumentNullException(nameof(note));
            // Only two-sided asked of a one-sided printer, and colour asked of a grey one, keep the job's own codes.
            PrintWarningCode code = note.StartsWith(SidesNote + "two-sided", StringComparison.Ordinal) ? PrintWarningCode.DuplexNotSupported
                : note.StartsWith(ColorNote + "color ", StringComparison.Ordinal) ? PrintWarningCode.ColorNotSupported
                : PrintWarningCode.SettingApproximated;
            return new PrintWarning(code, "The IPP printer takes this differently from what was asked: " + note + ".");
        }

        public static IEnumerable<PrintWarning> ToWarnings(IEnumerable<string> notes)
        {
            foreach (string note in notes)
                if (!string.IsNullOrEmpty(note)) yield return ToWarning(note);
        }
    }
}
