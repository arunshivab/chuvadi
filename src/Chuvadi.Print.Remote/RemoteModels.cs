using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Chuvadi.Print.Remote
{
    /// <summary>Protocol constants shared by <see cref="PrintHub"/> and <see cref="PrintAgent"/>.</summary>
    public static class RemoteProtocol
    {
        /// <summary>Wire protocol version (header X-Chuvadi-Protocol).</summary>
        public const int Version = 1;

        public const string AgentHeader = "X-Chuvadi-Agent";
        public const string ProtocolHeader = "X-Chuvadi-Protocol";

        /// <summary>Sent by the hub when the agent should switch to a new token.</summary>
        public const string NewTokenHeader = "X-Chuvadi-New-Token";

        public const string JsonContentType = "application/json";
        public const string PayloadContentType = "application/vnd.chuvadi.spool";

        /// <summary>The source-generated serializer for every hub and agent message and file (D-217).</summary>
        internal static RemoteJson Json => RemoteJson.Default;
    }

    /// <summary>
    /// Source-generated serializer for the hub/agent protocol, the agent journal, the token file and the file job store
    /// (D-217): camelCase, case-insensitive reading, nulls left out, enums as names (numbers also read). Trimming- and
    /// NativeAOT-safe; writes the same bytes as the reflection serializer it replaced.
    /// </summary>
    [JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
                                 DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, UseStringEnumConverter = true,
                                 Converters = new[] { typeof(StrictStringConverter) })]
    [JsonSerializable(typeof(HelloRequest))]
    [JsonSerializable(typeof(HelloResponse))]
    [JsonSerializable(typeof(PollRequest))]
    [JsonSerializable(typeof(JobLease))]
    [JsonSerializable(typeof(StatusReport))]
    [JsonSerializable(typeof(StatusResponse))]
    [JsonSerializable(typeof(ErrorResponse))]
    [JsonSerializable(typeof(StoredJob))]
    [JsonSerializable(typeof(AgentJournalEntry))]
    [JsonSerializable(typeof(List<AgentTokenRecord>))]
    internal sealed partial class RemoteJson : JsonSerializerContext
    {
    }

    /// <summary>
    /// Every string the hub and agent write as JSON (job titles, users, audit records, the token records, the job store):
    /// a string holding a lone surrogate is refused with <see cref="JsonException"/>, instead of being written as U+FFFD
    /// (1.0.0, D-680). JSON could escape it as \uD800, but no strict reader (System.Text.Json included) reads that back,
    /// so it is refused when written. Reading is unchanged: System.Text.Json already refuses bytes that aren't UTF-8.
    /// Every other string is written exactly as before.
    /// </summary>
    internal sealed class StrictStringConverter : JsonConverter<string>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.GetString();

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; continue; }
                if (char.IsSurrogate(c))
                    throw new JsonException("A text value holds a lone surrogate (U+" + ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture)
                        + " at index " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "); UTF-8 can't carry it, so it is refused rather than written as U+FFFD.");
            }
            writer.WriteStringValue(value);
        }
    }

    /// <summary>Lifecycle of a job on the hub.</summary>
    public enum HubJobState
    {
        /// <summary>Waiting for its agent.</summary>
        Queued,
        /// <summary>Handed to the agent; the lease runs.</summary>
        Leased,
        /// <summary>The agent has the payload and has accepted the job.</summary>
        Accepted,
        /// <summary>The agent is printing (lease renewed by its reports).</summary>
        Printing,
        /// <summary>Final: printed.</summary>
        Printed,
        /// <summary>Final: failed.</summary>
        Failed,
        /// <summary>Final: cancelled.</summary>
        Cancelled
    }

    /// <summary>A job as the hub stores it.</summary>
    public sealed class StoredJob
    {
        public Guid JobId { get; set; }
        public string AgentId { get; set; } = string.Empty;

        /// <summary>The agent's local printer to print on.</summary>
        public string Printer { get; set; } = string.Empty;

        public HubJobState State { get; set; } = HubJobState.Queued;
        public DateTimeOffset SubmittedAt { get; set; }
        public string? Title { get; set; }
        public string? UserName { get; set; }
        public string? TenantId { get; set; }
        public int Copies { get; set; } = 1;

        public long PayloadBytes { get; set; }

        /// <summary>SHA-256 of the payload, lowercase hex.</summary>
        public string PayloadSha256 { get; set; } = string.Empty;

        public Guid? LeaseId { get; set; }
        public DateTimeOffset? LeaseExpiresAt { get; set; }

        /// <summary>How many times the job has been leased.</summary>
        public int Attempts { get; set; }

        public bool CancelRequested { get; set; }
        public int? PagesPrinted { get; set; }
        public int? ImpressionsPrinted { get; set; }
        public int? SheetsPrinted { get; set; }
        public string? Error { get; set; }

        /// <summary>
        /// The job's warnings as the agent reported them (1.0.0, D-520): for example "printed one-sided". Null when there
        /// are none, from agents older than 1.0.0-rc.7, and while the job isn't finished. Page numbers and settings only,
        /// never document text, so private jobs keep them too.
        /// </summary>
        public string[]? Warnings { get; set; }

        /// <summary>The <see cref="PrintWarning.Code"/> names of <see cref="Warnings"/>, in the same order (1.0.0, D-520); null from older agents.</summary>
        public string[]? WarningCodes { get; set; }

        public DateTimeOffset? CompletedAt { get; set; }

        /// <summary>True once the job's single audit event has been recorded.</summary>
        public bool Audited { get; set; }

        [JsonIgnore]
        public bool IsFinal => State is HubJobState.Printed or HubJobState.Failed or HubJobState.Cancelled;

        public StoredJob Clone()
        {
            var copy = (StoredJob)MemberwiseClone();
            copy.Warnings = Warnings is null ? null : (string[])Warnings.Clone();
            copy.WarningCodes = WarningCodes is null ? null : (string[])WarningCodes.Clone();
            return copy;
        }
    }

    /// <summary>What the hub knows about an agent.</summary>
    public sealed class AgentInfo
    {
        public string AgentId { get; set; } = string.Empty;
        public string? MachineName { get; set; }
        public string? AgentVersion { get; set; }
        public IReadOnlyList<string> Printers { get; set; } = Array.Empty<string>();
        public DateTimeOffset LastSeen { get; set; }
        public DateTimeOffset? FirstSeen { get; set; }
    }

    // ------------------------------------------------------------------ wire messages

    /// <summary>agents/hello request.</summary>
    public sealed class HelloRequest
    {
        public string? MachineName { get; set; }
        public string? AgentVersion { get; set; }
        public List<string> Printers { get; set; } = new();
    }

    /// <summary>agents/hello response.</summary>
    public sealed class HelloResponse
    {
        public int ProtocolVersion { get; set; } = RemoteProtocol.Version;
        public int PollWaitSeconds { get; set; }
        public int LeaseSeconds { get; set; }
        public DateTimeOffset ServerTime { get; set; }
    }

    /// <summary>agents/poll request.</summary>
    public sealed class PollRequest
    {
        /// <summary>How long the agent is willing to wait for a job (the hub may wait less).</summary>
        public int WaitSeconds { get; set; } = 25;
    }

    /// <summary>A job handed to an agent (agents/poll response).</summary>
    public sealed class JobLease
    {
        public Guid JobId { get; set; }
        public Guid LeaseId { get; set; }
        public int LeaseSeconds { get; set; }
        public string Printer { get; set; } = string.Empty;
        public long PayloadBytes { get; set; }
        public string PayloadSha256 { get; set; } = string.Empty;
        public string? Title { get; set; }
        public int Attempt { get; set; }
    }

    /// <summary>jobs/{id}/status request: the agent's progress or final outcome.</summary>
    public sealed class StatusReport
    {
        public Guid LeaseId { get; set; }

        /// <summary>Accepted, Printing, Printed, Failed or Cancelled.</summary>
        public HubJobState State { get; set; }

        public int? PagesPrinted { get; set; }
        public int? ImpressionsPrinted { get; set; }
        public int? SheetsPrinted { get; set; }
        public string? Error { get; set; }

        /// <summary>The job's audit event, with the final state.</summary>
        public AuditRecord? Audit { get; set; }
    }

    /// <summary>jobs/{id}/status response.</summary>
    public sealed class StatusResponse
    {
        /// <summary>The host asked to cancel the job; the agent should stop and report Cancelled.</summary>
        public bool CancelRequested { get; set; }

        /// <summary>The hub already holds a final outcome for the job; further reports are ignored.</summary>
        public bool Final { get; set; }

        public int LeaseSeconds { get; set; }
    }

    /// <summary>Serializable form of <see cref="PrintAuditEvent"/>.</summary>
    public sealed class AuditRecord
    {
        public Guid JobId { get; set; }
        public string? DocumentTitle { get; set; }
        public int? PageCount { get; set; }
        public int Copies { get; set; } = 1;
        public string PrinterName { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public string? UserName { get; set; }
        public PrintJobStatus Status { get; set; }
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? CompletedAt { get; set; }
        public string? TenantId { get; set; }
        public string? Error { get; set; }

        /// <summary>See <see cref="PrintAuditEvent.Route"/>. Null from agents older than 1.0.0-rc.2.</summary>
        public string? Route { get; set; }

        /// <summary>
        /// See <see cref="PrintAuditEvent.PrinterDefaults"/>. Null when no setting was left to the printer, and from
        /// agents older than 1.0.0-rc.4 (not written when null).
        /// </summary>
        public string? PrinterDefaults { get; set; }

        /// <summary>See <see cref="PrintAuditEvent.Warnings"/>. Null when there are none, and from agents older than 1.0.0-rc.7 (not written when null).</summary>
        public string[]? Warnings { get; set; }

        /// <summary>
        /// The <see cref="PrintWarning.Code"/> names of <see cref="PrintAuditEvent.WarningDetails"/>, in the order of
        /// <see cref="Warnings"/> (1.0.0, D-514). Null when there are none, and from older agents.
        /// </summary>
        public string[]? WarningCodes { get; set; }

        /// <summary>The <see cref="PrintWarning.Pages"/> of each entry of <see cref="WarningCodes"/> (1.0.0, D-514).</summary>
        public int[][]? WarningPages { get; set; }

        public static AuditRecord From(PrintAuditEvent e) => new()
        {
            JobId = e.JobId,
            DocumentTitle = e.DocumentTitle,
            PageCount = e.PageCount,
            Copies = e.Copies,
            PrinterName = e.PrinterName,
            MachineName = e.MachineName,
            UserName = e.UserName,
            Status = e.Status,
            StartedAt = e.StartedAt,
            CompletedAt = e.CompletedAt,
            TenantId = e.TenantId,
            Error = e.Error,
            Route = e.Route,
            PrinterDefaults = e.PrinterDefaults,
            Warnings = e.Warnings.Count == 0 ? null : new List<string>(e.Warnings).ToArray(),
            WarningCodes = e.WarningDetails.Count == 0 ? null : CodesOf(e.WarningDetails),
            WarningPages = e.WarningDetails.Count == 0 ? null : PagesOf(e.WarningDetails)
        };

        private static string[] CodesOf(IReadOnlyList<PrintWarning> details)
        {
            var codes = new string[details.Count];
            for (int i = 0; i < codes.Length; i++) codes[i] = details[i].Code.ToString();
            return codes;
        }

        private static int[][] PagesOf(IReadOnlyList<PrintWarning> details)
        {
            var pages = new int[details.Count][];
            for (int i = 0; i < pages.Length; i++) pages[i] = new List<int>(details[i].Pages).ToArray();
            return pages;
        }

        /// <summary>
        /// The typed warnings, when the codes line up with the messages and every code is known to this version; otherwise
        /// none (the messages are still in <see cref="Warnings"/>).
        /// </summary>
        private PrintWarning[] Details()
        {
            if (Warnings is null || WarningCodes is null || WarningCodes.Length != Warnings.Length) return Array.Empty<PrintWarning>();
            if (WarningPages is not null && WarningPages.Length != WarningCodes.Length) return Array.Empty<PrintWarning>();
            var details = new PrintWarning[WarningCodes.Length];
            for (int i = 0; i < details.Length; i++)
            {
                if (!Enum.TryParse(WarningCodes[i], ignoreCase: false, out PrintWarningCode code) || !Enum.IsDefined(code)
                    || string.IsNullOrEmpty(Warnings[i]))
                    return Array.Empty<PrintWarning>();
                int[]? pages = WarningPages?[i];
                if (pages is not null) foreach (int p in pages) if (p < 1) return Array.Empty<PrintWarning>();
                details[i] = new PrintWarning(code, Warnings[i], pages);
            }
            return details;
        }

        public PrintAuditEvent ToEvent() => new()
        {
            JobId = JobId,
            DocumentTitle = DocumentTitle,
            PageCount = PageCount,
            Copies = Copies,
            PrinterName = PrinterName,
            MachineName = MachineName,
            UserName = UserName,
            Status = Status,
            StartedAt = StartedAt,
            CompletedAt = CompletedAt,
            TenantId = TenantId,
            Error = Error,
            Route = Route,
            PrinterDefaults = PrinterDefaults,
            Warnings = Warnings is null ? Array.Empty<string>() : (string[])Warnings.Clone(),
            WarningDetails = Details()
        };
    }

    /// <summary>Error body returned with 4xx/5xx responses.</summary>
    public sealed class ErrorResponse
    {
        public string Error { get; set; } = string.Empty;
    }
}
