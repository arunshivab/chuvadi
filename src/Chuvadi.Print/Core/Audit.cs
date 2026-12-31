using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Chuvadi.Print
{
    /// <summary>A single auditable print event (one per job; supports regulatory audit trails, for example AERB and NABH in India).</summary>
    public sealed class PrintAuditEvent
    {
        public Guid JobId { get; init; } = Guid.NewGuid();
        public string? DocumentTitle { get; init; }
        /// <summary>
        /// The document pages the job sent (the selected pages), or <c>null</c> when not known, for example a document
        /// handed as-is to a printer that lays it out itself, with no page count (D-451). Never a guess: 0 means none.
        /// <see cref="FileAuditSink"/> writes an empty column for null.
        /// </summary>
        public int? PageCount { get; init; }
        public int Copies { get; init; } = 1;
        public string PrinterName { get; init; } = string.Empty;
        public string MachineName { get; init; } = string.Empty;
        public string? UserName { get; init; }
        public PrintJobStatus Status { get; init; } = PrintJobStatus.Created;
        public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
        public DateTimeOffset? CompletedAt { get; init; }
        public string? TenantId { get; init; }
        /// <summary>
        /// Why the job failed: the error message, or, for a <see cref="PrintSettings.Private"/> job, only the error's
        /// type and code (<see cref="ErrorCode"/>, for example "IOException (0x80131620)"), so nothing identifying such
        /// as a file path is recorded (D-375). Null when the job did not fail.
        /// </summary>
        public string? Error { get; init; }

        /// <summary>
        /// How the job was printed (D-96): <c>Raster</c> for <see cref="PrintJob.PrintTo"/>, <c>Document</c> for
        /// <see cref="PrintJob.SubmitTo"/>, or the route a <see cref="PrintRouter"/> chose (<c>PdfAsIs</c>,
        /// <c>PageDescription</c>, <c>Cups</c>, <c>WindowsQueue</c>, <c>Raster</c>), followed by
        /// <c> (fallback: ...)</c> listing the routes skipped before it. <c>None</c> when no route could print the job.
        /// Null for events recorded by older versions.
        /// </summary>
        public string? Route { get; init; }

        /// <summary>
        /// What was used for each setting left to the printer (<see cref="PrintSettings.PrinterDefaults"/>), separated by
        /// "; ": for example "paper: printer default (A4); copies: printer default (not reported)". Null when no
        /// setting was left to the printer, and for events recorded by older versions.
        /// </summary>
        public string? PrinterDefaults { get; init; }

        /// <summary>The job's <see cref="PrintResult.Warnings"/>. Empty when there are none, and for events recorded by older versions.</summary>
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

        /// <summary>
        /// The job's <see cref="PrintResult.WarningDetails"/>, in the same order as <see cref="Warnings"/> (1.0.0, D-514).
        /// Empty when there are none, and for events recorded by older versions or read from the audit text file, which
        /// keeps the messages only.
        /// </summary>
        public IReadOnlyList<PrintWarning> WarningDetails { get; init; } = Array.Empty<PrintWarning>();

        /// <summary>
        /// The error text recorded for a private job: the exception's type name and its HRESULT, without its message,
        /// for example "IOException (0x80131620)" (since 1.0.0-rc.5).
        /// </summary>
        public static string ErrorCode(Exception error)
        {
            if (error is null) throw new ArgumentNullException(nameof(error));
            return error.GetType().Name + " (0x" + error.HResult.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>The error text recorded for a private job that failed without an exception.</summary>
        public const string PrivateErrorText = "Failed (details withheld for a private job)";
    }

    /// <summary>Receives audit events. Phase 1 uses local sinks; Phase 2 supplies a coordinator sink.</summary>
    public interface IPrintAuditSink
    {
        void Record(PrintAuditEvent auditEvent);
    }

    /// <summary>An audit sink that discards events.</summary>
    public sealed class NullAuditSink : IPrintAuditSink
    {
        public static readonly NullAuditSink Instance = new();
        private NullAuditSink() { }
        public void Record(PrintAuditEvent auditEvent) { }
    }

    /// <summary>
    /// Appends one tab-delimited line per event to a local file. Thread-safe. Columns: job id, title, pages,
    /// copies, printer, machine, user, status, started, completed, tenant, error, route (added in 1.0.0-rc.2), then,
    /// only for a job that left settings to the printer, printer defaults (added in 1.0.0-rc.4). New columns go at
    /// the end, so older columns keep their positions.
    /// </summary>
    /// <remarks>
    /// <para><b>Text is never altered (1.0.0, D-680).</b> Each text column is escaped so the line can be read back to
    /// exactly what the job held: a backslash is written <c>\\</c>, a tab <c>\t</c>, a carriage return <c>\r</c>, a
    /// line feed <c>\n</c>, and a lone surrogate (which UTF-8 can't carry) <c>\uD800</c> (its code, four hex digits).
    /// Everything else is written as it is, in UTF-8. Before, tab, CR and LF became spaces and a lone surrogate became
    /// U+FFFD, so the line couldn't be read back. A value without these characters is written exactly as before
    /// (a Windows user "DOMAIN\user" is now "DOMAIN\\user").</para>
    /// </remarks>
    public sealed class FileAuditSink : IPrintAuditSink
    {
        private readonly string _path;
        private readonly object _gate = new();

        public FileAuditSink(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
        }

        public void Record(PrintAuditEvent e)
        {
            if (e is null) throw new ArgumentNullException(nameof(e));
            var sb = new StringBuilder();
            sb.Append(e.JobId).Append('\t')
              .Append(Escape(e.DocumentTitle)).Append('\t')
              .Append(e.PageCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty).Append('\t')
              .Append(e.Copies.ToString(CultureInfo.InvariantCulture)).Append('\t')
              .Append(Escape(e.PrinterName)).Append('\t')
              .Append(Escape(e.MachineName)).Append('\t')
              .Append(Escape(e.UserName)).Append('\t')
              .Append(e.Status).Append('\t')
              .Append(e.StartedAt.ToString("o", CultureInfo.InvariantCulture)).Append('\t')
              .Append(e.CompletedAt?.ToString("o", CultureInfo.InvariantCulture) ?? string.Empty).Append('\t')
              .Append(Escape(e.TenantId)).Append('\t')
              .Append(Escape(e.Error)).Append('\t')
              .Append(Escape(e.Route));
            // The printer defaults column is written only when a setting was left to the printer, so lines for
            // other jobs stay exactly as earlier versions wrote them.
            if (e.PrinterDefaults is not null || e.Warnings.Count > 0) sb.Append('\t').Append(Escape(e.PrinterDefaults));
            // The warnings column follows, written only when there are warnings (the printer defaults column is then
            // written too, empty if need be, so the columns keep their places).
            // Each warning is escaped on its own, a ";" in one as \u003B (1.0.0, D-697), so the "; " between them is the
            // only one in the column and the list can be split back (UnescapeWarnings).
            if (e.Warnings.Count > 0)
            {
                sb.Append('\t');
                for (int i = 0; i < e.Warnings.Count; i++)
                {
                    if (i > 0) sb.Append("; ");
                    sb.Append(Escape(e.Warnings[i]).Replace(";", "\\u003B"));
                }
            }
            lock (_gate)
            {
                File.AppendAllText(_path, sb.ToString() + Environment.NewLine, StrictUtf8);
            }
        }

        /// <summary>UTF-8 with the same byte order mark as before (on a new file), which can never replace: every lone surrogate is escaped first.</summary>
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);

        /// <summary>
        /// A column's text, escaped reversibly (D-680): \\ \t \r \n, and \uXXXX for a lone surrogate; nothing is replaced.
        /// <see cref="Unescape"/> gives back the exact text.
        /// </summary>
        internal static string Escape(string? value)
        {
            if (value is null) return string.Empty;
            StringBuilder? sb = null;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                string? escaped = c switch
                {
                    '\\' => "\\\\",
                    '\t' => "\\t",
                    '\r' => "\\r",
                    '\n' => "\\n",
                    _ when char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]) => null,
                    _ when char.IsLowSurrogate(c) && i > 0 && char.IsHighSurrogate(value[i - 1]) => null,
                    _ when char.IsSurrogate(c) => "\\u" + ((int)c).ToString("X4", CultureInfo.InvariantCulture),
                    _ => null
                };
                if (escaped is null)
                {
                    sb?.Append(c);
                    continue;
                }
                sb ??= new StringBuilder(value, 0, i, value.Length + 8);
                sb.Append(escaped);
            }
            return sb?.ToString() ?? value;
        }

        /// <summary>
        /// The warnings a warnings column (the 15th) was written from, exactly and in order (1.0.0, D-697): the column is
        /// split on "; " and each part unescaped as <see cref="Unescape"/> does. A ";" inside a warning is written
        /// \u003B, so it never splits one. The column is written only when there are warnings, so an empty one holds one
        /// empty warning.
        /// </summary>
        /// <exception cref="FormatException">A part holds a backslash that doesn't start one of the escapes.</exception>
        public static IReadOnlyList<string> UnescapeWarnings(string column)
        {
            if (column is null) throw new ArgumentNullException(nameof(column));
            string[] parts = column.Split("; ");
            var warnings = new string[parts.Length];
            for (int i = 0; i < parts.Length; i++) warnings[i] = Unescape(parts[i]);
            return warnings;
        }

        /// <summary>The text a column was escaped from by <see cref="Escape"/>.</summary>
        /// <exception cref="FormatException">The column holds a backslash that doesn't start one of the escapes.</exception>
        public static string Unescape(string column)
        {
            if (column is null) throw new ArgumentNullException(nameof(column));
            if (column.IndexOf('\\') < 0) return column;
            var sb = new StringBuilder(column.Length);
            for (int i = 0; i < column.Length; i++)
            {
                char c = column[i];
                if (c != '\\') { sb.Append(c); continue; }
                if (i + 1 >= column.Length) throw new FormatException("An audit column ends with a lone backslash.");
                char n = column[++i];
                switch (n)
                {
                    case '\\': sb.Append('\\'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'u' when i + 4 < column.Length
                                  && ushort.TryParse(column.AsSpan(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ushort code):
                        sb.Append((char)code);
                        i += 4;
                        break;
                    default:
                        throw new FormatException("An audit column holds an unknown escape \\" + n + ".");
                }
            }
            return sb.ToString();
        }
    }
}
