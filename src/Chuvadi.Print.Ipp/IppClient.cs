using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>Thrown when an IPP request fails (transport error or a non-successful status).</summary>
    public sealed class IppException : Exception
    {
        public IppException(string message, short statusCode = -1, IppMessage? response = null, Exception? innerException = null)
            : base(message, innerException)
        {
            StatusCode = statusCode;
            Response = response;
        }

        /// <summary>The IPP status code, or -1 when no IPP response was received.</summary>
        public short StatusCode { get; }

        /// <summary>The printer's response, when there was one.</summary>
        public IppMessage? Response { get; }
    }

    /// <summary>Connection options for <see cref="IppClient"/>.</summary>
    public sealed class IppClientOptions
    {
        /// <summary>
        /// requesting-user-name sent with every request. Default: the OS user name. A print target sends the job's own
        /// <c>PrintJob.UserName</c> instead when the job names one (1.0.0, D-525), and none at all for a private job
        /// (D-529); set this to null to send no user name for jobs that name none.
        /// </summary>
        public string? UserName { get; set; } = Environment.UserName;

        /// <summary>attributes-natural-language. Default "en".</summary>
        public string NaturalLanguage { get; set; } = "en";

        /// <summary>IPP version sent. Default 2.0 (IPP Everywhere); some older printers need 1.1.</summary>
        public Version IppVersion { get; set; } = new(2, 0);

        /// <summary>HTTP timeout per request. Default 5 minutes (large documents on slow printers).</summary>
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

        /// <summary>HTTP Basic/Digest credentials, when the printer requires authentication.</summary>
        public ICredentials? Credentials { get; set; }

        /// <summary>
        /// Accept any TLS certificate for ipps:// and https:// printers. Printers commonly use self-signed
        /// certificates; enable only on trusted networks. Default false.
        /// </summary>
        public bool AcceptAnyServerCertificate { get; set; }

        /// <summary>
        /// SHA-256 fingerprints of the printer certificates to trust for ipps:// and https:// (certificate pinning).
        /// When the list is not empty, a connection succeeds only when the printer's certificate matches one of
        /// them, whether or not it is self-signed or issued for another name; any other certificate is refused,
        /// even one a public authority issued. Fingerprints are hex, upper or lower case, with or without colons or
        /// spaces; <see cref="IppCertificates.GetServerCertificate"/> and <see cref="IppCertificates.Fingerprint"/>
        /// read one from a printer. <see cref="AcceptAnyServerCertificate"/> wins over this list. Read when the
        /// client is created; not used with a caller-supplied HttpClient. Default empty.
        /// </summary>
        public IList<string> PinnedCertificates { get; } = new List<string>();

        private const long DefaultMaxResponseBytes = 16L * 1024 * 1024;

        private long _maxResponseBytes = DefaultMaxResponseBytes;

        /// <summary>
        /// The largest response read from a printer or CUPS server, in bytes (rc.6). A longer response fails with
        /// <see cref="IppException"/> before more of it is read, so a broken or hostile printer can't fill the
        /// process's memory. A printer's full attributes are tens of KB and a large CUPS server's queue list a few
        /// MB. Default 16 MB (16,777,216 bytes); 1 to <see cref="Array.MaxLength"/>.
        /// </summary>
        public long MaxResponseBytes
        {
            get => _maxResponseBytes;
            set
            {
                if (value < 1 || value > Array.MaxLength)
                    throw new ArgumentOutOfRangeException(nameof(value), value, "MaxResponseBytes must be 1 to " + Array.MaxLength + " bytes.");
                _maxResponseBytes = value;
            }
        }
    }

    /// <summary>
    /// A minimal, complete IPP/1.1-2.x client over HTTP (System.Net.Http only). Accepts ipp://, ipps://,
    /// http:// and https:// printer URIs (ipp and ipps default to port 631).
    /// </summary>
    public sealed class IppClient : IDisposable
    {
        private readonly HttpClient _http;
        private readonly bool _ownsHttp;
        private int _requestId;

        public IppClient(string printerUri, IppClientOptions? options = null)
            : this(printerUri, options ?? new IppClientOptions(), null)
        {
        }

        /// <summary>Uses a caller-supplied HttpClient (not disposed by this client).</summary>
        public IppClient(string printerUri, HttpClient httpClient, IppClientOptions? options = null)
            : this(printerUri, options ?? new IppClientOptions(), httpClient ?? throw new ArgumentNullException(nameof(httpClient)))
        {
        }

        private IppClient(string printerUri, IppClientOptions options, HttpClient? httpClient)
        {
            if (printerUri is null) throw new ArgumentNullException(nameof(printerUri));
            Options = options;
            PrinterUri = printerUri;
            HttpUri = ToHttpUri(printerUri);
            if (httpClient is null)
            {
                var handler = new SocketsHttpHandler { Credentials = options.Credentials, PreAuthenticate = options.Credentials is not null };
                if (options.AcceptAnyServerCertificate)
                {
                    handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
                }
                else if (options.PinnedCertificates.Count > 0)
                {
                    string[] pins = IppCertificates.NormalizeAll(options.PinnedCertificates);
                    handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, _) => IppCertificates.MatchesAny(certificate, pins);
                }
                _http = new HttpClient(handler, disposeHandler: true) { Timeout = options.Timeout };
                _ownsHttp = true;
            }
            else
            {
                _http = httpClient;
            }
        }

        /// <summary>The printer URI as given (sent as printer-uri).</summary>
        public string PrinterUri { get; }

        /// <summary>The HTTP endpoint requests are posted to.</summary>
        public Uri HttpUri { get; }

        public IppClientOptions Options { get; }

        /// <summary>Maps ipp://host/path to http://host:631/path and ipps:// to https://host:631/path.</summary>
        public static Uri ToHttpUri(string printerUri)
        {
            if (!Uri.TryCreate(printerUri, UriKind.Absolute, out Uri? uri))
                throw new ArgumentException("Not an absolute URI: " + printerUri, nameof(printerUri));
            string scheme = uri.Scheme.ToLowerInvariant();
            switch (scheme)
            {
                case "http":
                case "https":
                    return uri;
                case "ipp":
                case "ipps":
                {
                    var builder = new UriBuilder(uri)
                    {
                        Scheme = scheme == "ipp" ? "http" : "https",
                        Port = uri.IsDefaultPort || uri.Port < 0 ? 631 : uri.Port
                    };
                    return builder.Uri;
                }
                default:
                    throw new ArgumentException("Unsupported printer URI scheme: " + uri.Scheme, nameof(printerUri));
            }
        }

        /// <summary>
        /// Who a request is made for: no <c>requesting-user-name</c> at all when <paramref name="anonymous"/> (a private
        /// job, D-529: neither the job's user nor the client's reaches the printer); else <paramref name="userName"/> when
        /// set, in place of the client's.
        /// </summary>
        internal static void SetUser(IppAttributeGroup operation, string? userName, bool anonymous)
        {
            if (anonymous) operation.Remove("requesting-user-name");
            else if (!string.IsNullOrEmpty(userName)) operation.Set("requesting-user-name", IppValue.Name(userName!));
        }

        /// <summary>A request with the standard operation attributes filled in.</summary>
        public IppMessage CreateRequest(IppOperation operation)
        {
            IppMessage request = IppMessage.CreateRequest(operation, Interlocked.Increment(ref _requestId), PrinterUri,
                                                          Options.UserName, Options.NaturalLanguage);
            request.VersionMajor = (byte)Options.IppVersion.Major;
            request.VersionMinor = (byte)Math.Max(0, Options.IppVersion.Minor);
            return request;
        }

        /// <summary>Sends a request (and optional document data) and returns the response, throwing on a non-successful status.</summary>
        public IppMessage Send(IppMessage request, Stream? document = null, CancellationToken cancellationToken = default)
        {
            IppMessage response = SendRaw(request, document, cancellationToken);
            if (!response.IsSuccess)
            {
                // The printer's own words, unaltered; text that isn't valid is named, not replaced (D-625).
                IppValue? message = response.Group(IppTag.OperationAttributes)?["status-message"]?.Value;
                string? detail = message is null ? null
                    : message.TryGetString(out string? text) ? text
                    : message.IsStringTyped ? "(status-message is not valid text, " + message.GetBytes().Length.ToString(CultureInfo.InvariantCulture) + " bytes)"
                    : null;
                throw new IppException("IPP " + request.Operation + " failed: " + response.StatusCode
                                       + " (0x" + ((ushort)response.Code).ToString("X4", CultureInfo.InvariantCulture) + ")"
                                       + (detail is null ? string.Empty : " - " + detail), response.Code, response);
            }
            return response;
        }

        /// <summary>Sends a request and returns the response whatever its status.</summary>
        public IppMessage SendRaw(IppMessage request, Stream? document = null, CancellationToken cancellationToken = default)
        {
            if (request is null) throw new ArgumentNullException(nameof(request));
            byte[] head = request.ToArray();
            var body = new IppRequestContent(head, document);
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, HttpUri) { Content = body };
            long limit = Options.MaxResponseBytes;
            // The response body is read here, not buffered by HttpClient, so that no more than the limit is ever held.
            // The client's Timeout still covers the whole exchange, body included, as it did with a buffered read.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_http.Timeout != System.Threading.Timeout.InfiniteTimeSpan) timeout.CancelAfter(_http.Timeout);
            try
            {
                using HttpResponseMessage httpResponse = _http.Send(httpRequest, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (!httpResponse.IsSuccessStatusCode)
                    throw new IppException("HTTP " + (int)httpResponse.StatusCode + " " + httpResponse.ReasonPhrase + " from " + HttpUri);
                if (httpResponse.Content.Headers.ContentLength is long declared && declared > limit) throw TooLarge(limit);
                using Stream stream = httpResponse.Content.ReadAsStream(timeout.Token);
                byte[] data = IppMessage.ReadAtMost(stream, limit, timeout.Token) ?? throw TooLarge(limit);
                return IppMessage.Parse(data);
            }
            catch (HttpRequestException ex)
            {
                throw new IppException("Could not reach the printer at " + HttpUri + ": " + ex.Message, innerException: ex);
            }
            catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IppException("Timed out waiting for " + HttpUri, innerException: ex);
            }
            catch (IOException ex) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                throw new IppException("Timed out waiting for " + HttpUri, innerException: ex);
            }
            catch (IppFormatException ex)
            {
                throw new IppException("The printer sent an invalid IPP response: " + ex.Message, innerException: ex);
            }
        }

        private static IppException TooLarge(long limit)
            => new("The printer's response is larger than " + limit.ToString(CultureInfo.InvariantCulture)
                   + " bytes (IppClientOptions.MaxResponseBytes).");

        // ------------------------------------------------------------------ operations

        /// <summary>Get-Printer-Attributes. <paramref name="requested"/> null = "all" plus "media-col-database".</summary>
        public IppMessage GetPrinterAttributes(IEnumerable<string>? requested = null, CancellationToken cancellationToken = default)
        {
            IppMessage request = CreateRequest(IppOperation.GetPrinterAttributes);
            var values = new List<IppValue>();
            foreach (string name in requested ?? new[] { "all", "media-col-database" }) values.Add(IppValue.Keyword(name));
            request.Group(IppTag.OperationAttributes)!.Add(new IppAttribute("requested-attributes", values));
            return Send(request, null, cancellationToken);
        }

        /// <summary>Print-Job: sends one document with job template attributes; returns the job id.</summary>
        public int PrintJob(Stream document, string documentFormat, IppAttributeGroup? jobAttributes = null,
                            string? jobName = null, CancellationToken cancellationToken = default)
            => PrintJobWithReply(document, documentFormat, jobAttributes, jobName, null, cancellationToken).JobId;

        /// <summary>
        /// Print-Job, returning the printer's whole answer (1.0.0, D-520): the job id, the status, and the attributes the
        /// printer says it ignored or substituted. Those come with status 0x0001
        /// (successful-ok-ignored-or-substituted-attributes) in the unsupported-attributes group (RFC 8011 4.1.7). The job
        /// has printed by then, so a caller can only report them.
        /// </summary>
        /// <param name="document">The document data, sent after the request.</param>
        /// <param name="documentFormat">Its MIME type (document-format).</param>
        /// <param name="jobAttributes">The job ticket, or null for the printer's defaults.</param>
        /// <param name="jobName">job-name, or null for none.</param>
        /// <param name="requestingUserName">
        /// The user the job is printed for, sent as <c>requesting-user-name</c> in place of
        /// <see cref="IppClientOptions.UserName"/> (1.0.0, D-525). Null or empty: the client's own user name.
        /// </param>
        /// <param name="cancellationToken">Cancels the request.</param>
        public IppJobReply PrintJobWithReply(Stream document, string documentFormat, IppAttributeGroup? jobAttributes = null,
                                             string? jobName = null, string? requestingUserName = null,
                                             CancellationToken cancellationToken = default)
            => PrintJobWithReply(document, documentFormat, jobAttributes, jobName, requestingUserName, false, cancellationToken);

        /// <summary>
        /// <see cref="PrintJobWithReply(Stream, string, IppAttributeGroup, string, string, CancellationToken)"/>, or with
        /// no <c>requesting-user-name</c> at all when <paramref name="anonymous"/> is true (a private job, D-529).
        /// </summary>
        internal IppJobReply PrintJobWithReply(Stream document, string documentFormat, IppAttributeGroup? jobAttributes,
                                               string? jobName, string? requestingUserName, bool anonymous,
                                               CancellationToken cancellationToken)
        {
            if (document is null) throw new ArgumentNullException(nameof(document));
            IppMessage request = CreateRequest(IppOperation.PrintJob);
            SetUser(request.Group(IppTag.OperationAttributes)!, requestingUserName, anonymous);
            AddDocumentOperationAttributes(request, documentFormat, jobName);
            AddJobGroup(request, jobAttributes);
            IppMessage response = Send(request, document, cancellationToken);
            return new IppJobReply(JobId(response), response.StatusCode, response.Group(IppTag.UnsupportedAttributes)?.Attributes);
        }

        /// <summary>Validate-Job: asks whether the printer would accept these attributes, without printing.</summary>
        public IppMessage ValidateJob(string documentFormat, IppAttributeGroup? jobAttributes = null, CancellationToken cancellationToken = default)
        {
            IppMessage request = CreateRequest(IppOperation.ValidateJob);
            AddDocumentOperationAttributes(request, documentFormat, null);
            AddJobGroup(request, jobAttributes);
            return SendRaw(request, null, cancellationToken);
        }

        /// <summary>Create-Job: creates an empty job for later Send-Document calls; returns the job id.</summary>
        public int CreateJob(IppAttributeGroup? jobAttributes = null, string? jobName = null, CancellationToken cancellationToken = default)
        {
            IppMessage request = CreateRequest(IppOperation.CreateJob);
            if (!string.IsNullOrEmpty(jobName)) request.Group(IppTag.OperationAttributes)!.Add("job-name", IppValue.Name(jobName));
            AddJobGroup(request, jobAttributes);
            return JobId(Send(request, null, cancellationToken));
        }

        /// <summary>Send-Document: adds a document to a job created with <see cref="CreateJob"/>.</summary>
        public IppMessage SendDocument(int jobId, Stream document, string documentFormat, bool lastDocument,
                                       CancellationToken cancellationToken = default)
        {
            if (document is null) throw new ArgumentNullException(nameof(document));
            IppMessage request = CreateRequest(IppOperation.SendDocument);
            IppAttributeGroup op = request.Group(IppTag.OperationAttributes)!;
            op.Add("job-id", IppValue.Integer(jobId));
            op.Add("document-format", IppValue.MimeMediaType(documentFormat));
            op.Add("last-document", IppValue.Boolean(lastDocument));
            return Send(request, document, cancellationToken);
        }

        public IppMessage GetJobAttributes(int jobId, IEnumerable<string>? requested = null, CancellationToken cancellationToken = default)
            => GetJobAttributes(jobId, requested, null, cancellationToken);

        /// <summary>
        /// Get-Job-Attributes under <paramref name="requestingUserName"/> when it is set (1.0.0, D-527): a target polls its
        /// job as the user it printed it for, since a printer may show a job only to its owner.
        /// </summary>
        internal IppMessage GetJobAttributes(int jobId, IEnumerable<string>? requested, string? requestingUserName,
                                             CancellationToken cancellationToken)
            => GetJobAttributes(jobId, requested, requestingUserName, false, cancellationToken);

        internal IppMessage GetJobAttributes(int jobId, IEnumerable<string>? requested, string? requestingUserName, bool anonymous,
                                             CancellationToken cancellationToken)
        {
            IppMessage request = CreateRequest(IppOperation.GetJobAttributes);
            IppAttributeGroup op = request.Group(IppTag.OperationAttributes)!;
            SetUser(op, requestingUserName, anonymous);
            op.Add("job-id", IppValue.Integer(jobId));
            if (requested is not null)
            {
                var values = new List<IppValue>();
                foreach (string name in requested) values.Add(IppValue.Keyword(name));
                if (values.Count > 0) op.Add(new IppAttribute("requested-attributes", values));
            }
            return Send(request, null, cancellationToken);
        }

        /// <summary>The job's current state (job-state).</summary>
        public IppJobState GetJobState(int jobId, CancellationToken cancellationToken = default)
            => GetJobState(jobId, null, cancellationToken);

        /// <summary>The job's state, asked under <paramref name="requestingUserName"/> when it is set (1.0.0, D-527).</summary>
        internal IppJobState GetJobState(int jobId, string? requestingUserName, CancellationToken cancellationToken)
            => GetJobState(jobId, requestingUserName, false, cancellationToken);

        internal IppJobState GetJobState(int jobId, string? requestingUserName, bool anonymous, CancellationToken cancellationToken)
        {
            IppMessage response = GetJobAttributes(jobId, new[] { "job-state" }, requestingUserName, anonymous, cancellationToken);
            IppAttribute state = response.Group(IppTag.JobAttributes)?["job-state"]
                                 ?? throw new IppException("The printer did not report job-state.", response.Code, response);
            return (IppJobState)state.Value.AsInteger();
        }

        public IppMessage CancelJob(int jobId, CancellationToken cancellationToken = default)
        {
            IppMessage request = CreateRequest(IppOperation.CancelJob);
            request.Group(IppTag.OperationAttributes)!.Add("job-id", IppValue.Integer(jobId));
            return Send(request, null, cancellationToken);
        }

        /// <summary>Get-Jobs: "not-completed" (default) or "completed".</summary>
        public IppMessage GetJobs(string whichJobs = "not-completed", bool myJobs = false, CancellationToken cancellationToken = default)
        {
            IppMessage request = CreateRequest(IppOperation.GetJobs);
            IppAttributeGroup op = request.Group(IppTag.OperationAttributes)!;
            op.Add("which-jobs", IppValue.Keyword(whichJobs));
            op.Add("my-jobs", IppValue.Boolean(myJobs));
            return Send(request, null, cancellationToken);
        }

        /// <summary>
        /// CUPS-Get-Printers (CUPS extension, operation 0x4002): one printer-attributes group per queue on a CUPS
        /// server. Send it to the server itself, for example ipp://localhost:631/. <paramref name="requested"/> null
        /// asks for "printer-name", "printer-uri-supported", "printer-info", "printer-location",
        /// "printer-make-and-model", "printer-state", "printer-is-accepting-jobs", "printer-is-shared" and
        /// "document-format-supported". <paramref name="limit"/> caps the number of queues returned.
        /// </summary>
        public IReadOnlyList<IppAttributeGroup> CupsGetPrinters(IEnumerable<string>? requested = null, int? limit = null,
                                                                CancellationToken cancellationToken = default)
        {
            if (limit.HasValue && limit.Value < 1) throw new ArgumentOutOfRangeException(nameof(limit));
            IppMessage request = CreateRequest(IppOperation.CupsGetPrinters);
            IppAttributeGroup op = request.Group(IppTag.OperationAttributes)!;
            var values = new List<IppValue>();
            foreach (string name in requested ?? CupsQueues.DefaultAttributes) values.Add(IppValue.Keyword(name));
            if (values.Count > 0) op.Add(new IppAttribute("requested-attributes", values));
            if (limit.HasValue) op.Add("limit", IppValue.Integer(limit.Value));
            IppMessage response = Send(request, null, cancellationToken);
            return new List<IppAttributeGroup>(response.GroupsOf(IppTag.PrinterAttributes));
        }

        public void Dispose()
        {
            if (_ownsHttp) _http.Dispose();
        }

        // ------------------------------------------------------------------ helpers

        private void AddDocumentOperationAttributes(IppMessage request, string documentFormat, string? jobName)
        {
            if (string.IsNullOrEmpty(documentFormat)) throw new ArgumentException("A document format is required.", nameof(documentFormat));
            IppAttributeGroup op = request.Group(IppTag.OperationAttributes)!;
            if (!string.IsNullOrEmpty(jobName)) op.Add("job-name", IppValue.Name(jobName));
            op.Add("document-format", IppValue.MimeMediaType(documentFormat));
        }

        private static void AddJobGroup(IppMessage request, IppAttributeGroup? jobAttributes)
        {
            if (jobAttributes is null || jobAttributes.Attributes.Count == 0) return;
            IppAttributeGroup job = request.AddGroup(IppTag.JobAttributes);
            foreach (IppAttribute a in jobAttributes.Attributes) job.Add(a);
        }

        private static int JobId(IppMessage response)
        {
            IppAttribute? id = response.Group(IppTag.JobAttributes)?["job-id"];
            if (id is null) throw new IppException("The printer accepted the job but returned no job-id.", response.Code, response);
            return id.Value.AsInteger();
        }

        /// <summary>Request body: the encoded IPP message followed by the document, streamed.</summary>
        private sealed class IppRequestContent : HttpContent
        {
            private readonly byte[] _head;
            private readonly Stream? _document;

            public IppRequestContent(byte[] head, Stream? document)
            {
                _head = head;
                _document = document;
                Headers.ContentType = new MediaTypeHeaderValue("application/ipp");
            }

            protected override void SerializeToStream(Stream stream, TransportContext? context, CancellationToken cancellationToken)
            {
                stream.Write(_head, 0, _head.Length);
                _document?.CopyTo(stream);
            }

            protected override System.Threading.Tasks.Task SerializeToStreamAsync(Stream stream, TransportContext? context)
                => SerializeToStreamAsync(stream, context, CancellationToken.None);

            protected override async System.Threading.Tasks.Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
            {
                await stream.WriteAsync(_head, cancellationToken).ConfigureAwait(false);
                if (_document is not null) await _document.CopyToAsync(stream, cancellationToken).ConfigureAwait(false);
            }

            protected override bool TryComputeLength(out long length)
            {
                if (_document is null)
                {
                    length = _head.Length;
                    return true;
                }
                if (_document.CanSeek)
                {
                    length = _head.Length + (_document.Length - _document.Position);
                    return true;
                }
                length = 0;
                return false;
            }
        }

    }

    /// <summary>A printer's answer to Print-Job (1.0.0, D-520).</summary>
    public sealed class IppJobReply
    {
        internal IppJobReply(int jobId, IppStatusCode status, IReadOnlyList<IppAttribute>? unsupported)
        {
            JobId = jobId;
            Status = status;
            UnsupportedAttributes = unsupported is null ? Array.Empty<IppAttribute>() : new List<IppAttribute>(unsupported).ToArray();
        }

        /// <summary>The new job's id.</summary>
        public int JobId { get; }

        /// <summary>The status: <c>SuccessfulOk</c>, or 0x0001 when attributes were ignored or substituted.</summary>
        public IppStatusCode Status { get; }

        /// <summary>The attributes the printer ignored or substituted, as it returned them; empty when none.</summary>
        public IReadOnlyList<IppAttribute> UnsupportedAttributes { get; }

        /// <summary>One note per attribute the printer ignored or substituted, for <c>LastApproximations</c>.</summary>
        internal IEnumerable<string> Notes()
        {
            foreach (IppAttribute a in UnsupportedAttributes)
                yield return "the printer ignored or substituted " + a.Name;
        }
    }
}
