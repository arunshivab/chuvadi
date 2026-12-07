using System;

namespace Chuvadi.Markup.ManualTests
{
    public static class Program
    {
        /// <summary>
        /// Runs every verification group. With <c>--preview &lt;folder&gt;</c>, also writes HTML pages
        /// (Markdown, sanitized mail under both policies, plain text) for visual verification in a browser.
        /// <c>--compare-export|--compare-check|--compare-update &lt;folder&gt;</c> runs the M-06 reference comparison instead
        /// (see <see cref="ReferenceComparison"/>).
        /// </summary>
        public static int Main(string[] args)
        {
            // M-06 (D-429 T7): the reference comparison has its own modes and does not run the verification groups.
            if (args.Length == 2 && args[0].StartsWith("--compare-", StringComparison.Ordinal))
                return ReferenceComparison.Run(args[0], args[1]);

            int passed = 0, failed = 0;
            foreach (var test in VerificationGroups.All())
            {
                try
                {
                    test();
                    Console.WriteLine("PASS  " + test.Method.Name);
                    passed++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL  " + test.Method.Name + " -> " + ex.Message);
                    failed++;
                }
            }
            Console.WriteLine();
            Console.WriteLine("Total: " + (passed + failed) + "  Passed: " + passed + "  Failed: " + failed);

            string? previewFolder = PreviewFolder(args);
            if (previewFolder is not null)
            {
                try
                {
                    int files = PreviewScenarios.WriteAll(previewFolder);
                    Console.WriteLine("Preview: " + files + " HTML files written under " + System.IO.Path.GetFullPath(previewFolder));
                }
                catch (Exception ex)
                {
                    Console.WriteLine("FAIL  Preview -> " + ex.Message);
                    failed++;
                }
            }

            return failed == 0 ? 0 : 1;
        }

        private static string? PreviewFolder(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--preview")
                    return i + 1 < args.Length ? args[i + 1] : "markup-preview";
            }
            return null;
        }
    }
}
