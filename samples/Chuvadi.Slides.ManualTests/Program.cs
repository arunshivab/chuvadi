using System;
using System.IO;

namespace Chuvadi.Slides.ManualTests
{
    /// <summary>
    /// End-to-end checks of Chuvadi.Slides and Chuvadi.Slides.Legacy through their public API only.
    /// <list type="bullet">
    /// <item><c>dotnet run</c>: runs every verification group; exit code 1 if any fails.</item>
    /// <item><c>dotnet run -- dump &lt;file&gt; [--trusted] [--password &lt;pw&gt;]</c>: prints what the library reads from a
    /// real deck (slides, shapes, text, tables, pictures, warnings), for checking files from PowerPoint or LibreOffice by eye.</item>
    /// </list>
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "dump") return Dump.Run(args);
            int passed = 0, failed = 0;
            foreach (Action test in VerificationGroups.All())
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
            return failed == 0 ? 0 : 1;
        }
    }
}
