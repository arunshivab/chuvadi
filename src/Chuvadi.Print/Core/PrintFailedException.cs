using System;

namespace Chuvadi.Print
{
    /// <summary>
    /// Thrown by <see cref="PrintResult.EnsureSuccess"/> when a job did not print. The message is the result's
    /// <see cref="PrintResult.Error"/>; <see cref="Result"/> is the whole result.
    /// </summary>
    public sealed class PrintFailedException : Exception
    {
        public PrintFailedException(PrintResult result)
            : base(Describe(result ?? throw new ArgumentNullException(nameof(result))))
        {
            Result = result;
        }

        /// <summary>The result of the job that did not print.</summary>
        public PrintResult Result { get; }

        private static string Describe(PrintResult result)
            => result.Status == PrintJobStatus.Failed
                ? result.Error ?? "The print job " + result.JobId + " failed."
                : "The print job " + result.JobId + " did not print (status " + result.Status + ").";
    }
}
