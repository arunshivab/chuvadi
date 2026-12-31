using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Chuvadi.Print.Ipp
{
    /// <summary>A printer found on the local network by <see cref="NetworkPrinterDiscovery"/>.</summary>
    public sealed class DiscoveredPrinter
    {
        internal DiscoveredPrinter(string instanceName, string serviceType, string? hostName, int port,
                                   IReadOnlyList<IPAddress> addresses, TxtRecord txt, IPAddress responder,
                                   IReadOnlyList<string> invalidTextFields)
        {
            InstanceName = instanceName;
            ServiceType = serviceType;
            HostName = hostName;
            Port = port;
            Addresses = addresses;
            Txt = txt.Text;
            TxtBytes = txt.Bytes;
            Responder = responder;
            InvalidTextFields = invalidTextFields;
            Uri = BuildUri();
        }

        /// <summary>A printer whose advertised text was all valid (TXT values as text).</summary>
        internal DiscoveredPrinter(string instanceName, string serviceType, string? hostName, int port,
                                   IReadOnlyList<IPAddress> addresses, IReadOnlyDictionary<string, string> txt, IPAddress responder)
            : this(instanceName, serviceType, hostName, port, addresses, TxtRecord.FromText(txt), responder, Array.Empty<string>())
        {
        }

        /// <summary>
        /// The service's name as the printer advertises it, for example "HP Laser Ward 3". One form for every name (1.0.0,
        /// D-663, D-691): a byte that isn't valid UTF-8 is written as \DDD (three decimal digits, the DNS presentation
        /// form) and a backslash always as \\, so nothing is replaced and two different names never look the same. A name
        /// with such a byte is also named in <see cref="InvalidTextFields"/>.
        /// </summary>
        public string InstanceName { get; }

        /// <summary>The DNS-SD service type: "_ipp._tcp", "_ipps._tcp" or "_pdl-datastream._tcp" (raw port).</summary>
        public string ServiceType { get; }

        /// <summary>
        /// The printer's host name (the SRV target, without the final dot), in DNS presentation form: a dot inside a label is
        /// \., a backslash \\, and a byte that isn't valid UTF-8 \DDD (1.0.0, D-663). Null when it did not say.
        /// </summary>
        public string? HostName { get; }

        /// <summary>The service port (631 for IPP, 9100 for the raw port, as advertised); 0 when it did not say.</summary>
        public int Port { get; }

        /// <summary>The printer's addresses from its A and AAAA records; when it sent none, the address it answered from.</summary>
        public IReadOnlyList<IPAddress> Addresses { get; }

        /// <summary>
        /// The TXT record keys and values (keys in lower case), for example "ty", "note", "pdl", "rp", "UUID". A value whose
        /// bytes aren't valid UTF-8 is left out here, never replaced (1.0.0, D-663): its bytes are in <see cref="TxtBytes"/>
        /// and its key is named in <see cref="InvalidTextFields"/>.
        /// </summary>
        public IReadOnlyDictionary<string, string> Txt { get; }

        /// <summary>
        /// Every TXT value's exact bytes, by the same keys as <see cref="Txt"/> (RFC 6763: a value may hold any bytes;
        /// 1.0.0, D-663). A key whose own bytes aren't valid UTF-8 is in DNS presentation form (\DDD).
        /// </summary>
        public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> TxtBytes { get; }

        /// <summary>
        /// What the printer advertised as text that isn't valid UTF-8, never replaced (1.0.0, D-663): "instance name",
        /// "host name", and "TXT key" or "TXT &lt;key&gt;" for a TXT key or value. Empty when everything was valid.
        /// </summary>
        public IReadOnlyList<string> InvalidTextFields { get; }

        /// <summary>The address the answer came from.</summary>
        public IPAddress Responder { get; }

        /// <summary>The printer's make and model (TXT "ty"), when given.</summary>
        public string? MakeAndModel => Txt.TryGetValue("ty", out string? v) ? v : null;

        /// <summary>The printer's location (TXT "note"), when given.</summary>
        public string? Location => Txt.TryGetValue("note", out string? v) ? v : null;

        /// <summary>
        /// The URI to print to: ipp://host:port/rp or ipps://host:port/rp (rp from the TXT record, empty when absent: its
        /// exact bytes, percent-encoded except printable ASCII path characters, so "ipp/print" is unchanged, "a b" is
        /// "a%20b", "q%FF" is "q%25FF", and the non-UTF-8 bytes q FF are "q%FF"; 1.0.0 D-691, D-711),
        /// or socket://host:port for the raw port. The host is the first IPv4 address, else an IPv6 address, else
        /// the host name. Null when the port is unknown.
        /// </summary>
        public string? Uri { get; }

        private string? BuildUri()
        {
            if (Port <= 0) return null;
            string host = HostForUri();
            string port = Port.ToString(CultureInfo.InvariantCulture);
            // The queue path: rp's exact bytes, percent-encoded, in one form whether or not they are UTF-8 (D-691, D-711),
            // so the text "q%FF" (q%25FF) and the bytes q FF (q%FF) name different queues, and a space or "#" in a text
            // path can't break the URI. Printable ASCII path characters, "/" included, are kept: "ipp/print" is as before.
            string? rp = TxtBytes.TryGetValue("rp", out ReadOnlyMemory<byte> bytes) ? DnsText.PercentEncodePath(bytes.Span) : null;
            string path = "/" + (rp ?? string.Empty).TrimStart('/');
            return ServiceType switch
            {
                "_ipp._tcp" => "ipp://" + host + ":" + port + path,
                "_ipps._tcp" => "ipps://" + host + ":" + port + path,
                "_pdl-datastream._tcp" => "socket://" + host + ":" + port,
                _ => null
            };
        }

        private string HostForUri()
        {
            foreach (IPAddress a in Addresses) if (a.AddressFamily == AddressFamily.InterNetwork) return a.ToString();
            foreach (IPAddress a in Addresses)
                if (a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6LinkLocal) return "[" + a + "]";
            return HostName ?? Responder.ToString();
        }

        /// <summary>
        /// A <see cref="SavedPrinter"/> for this service: <see cref="PrinterConnection.Ipp"/> for IPP and IPPS,
        /// <see cref="PrinterConnection.RawSocket"/> for the raw port, with the location (TXT "note") and the make and
        /// model (TXT "ty") as notes. <paramref name="name"/> defaults to the instance name.
        /// </summary>
        /// <exception cref="InvalidOperationException">The printer did not say its port, so there is no URI.</exception>
        public SavedPrinter ToSavedPrinter(string? name = null) => new()
        {
            Name = string.IsNullOrWhiteSpace(name) ? InstanceName : name,
            Connection = ServiceType == "_pdl-datastream._tcp" ? PrinterConnection.RawSocket : PrinterConnection.Ipp,
            Address = Uri ?? throw new InvalidOperationException("'" + InstanceName + "' did not give its port."),
            Location = Location,
            Notes = MakeAndModel
        };

        public override string ToString() => InstanceName + " (" + ServiceType + ") " + (Uri ?? "no address");
    }

    /// <summary>Options for <see cref="NetworkPrinterDiscovery.Browse"/>.</summary>
    public sealed class NetworkPrinterDiscoveryOptions
    {
        private TimeSpan _duration = TimeSpan.FromSeconds(3);

        /// <summary>
        /// How long to listen for answers. Default 3 seconds; at most 60. Windows Firewall lets answers to a
        /// multicast query in for about 3 seconds, so longer values mostly help on other systems.
        /// </summary>
        public TimeSpan Duration
        {
            get => _duration;
            set => _duration = value > TimeSpan.Zero && value <= TimeSpan.FromSeconds(60)
                ? value : throw new ArgumentOutOfRangeException(nameof(Duration), "Between 0 and 60 seconds.");
        }

        /// <summary>
        /// The service types to look for. Default "_ipp._tcp" (IPP), "_ipps._tcp" (IPP over TLS) and
        /// "_pdl-datastream._tcp" (raw port 9100).
        /// </summary>
        public IList<string> ServiceTypes { get; } = new List<string> { "_ipp._tcp", "_ipps._tcp", "_pdl-datastream._tcp" };
    }

    /// <summary>
    /// Finds printers on the local network with DNS-SD over multicast DNS (RFC 6762, RFC 6763), in our own code.
    /// It runs only when the application calls <see cref="Browse"/> (D-132 item 6). It sends one-shot queries from
    /// a temporary port and reads the answers sent back to that port (RFC 6762 section 5.1); it never listens on
    /// port 5353 and opens no service port (P07). Only IPv4 interfaces are queried.
    /// </summary>
    public static class NetworkPrinterDiscovery
    {
        private static readonly IPEndPoint MulticastGroup = new(IPAddress.Parse("224.0.0.251"), 5353);

        /// <summary>
        /// Queries every active IPv4 network interface and returns the printers that answered within the duration,
        /// one entry per advertised service (a printer offering IPP and the raw port appears twice). Returns an
        /// empty list when no interface can send multicast.
        /// </summary>
        public static IReadOnlyList<DiscoveredPrinter> Browse(NetworkPrinterDiscoveryOptions? options = null,
                                                             CancellationToken cancellationToken = default)
        {
            var local = new List<IPAddress>();
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || !nic.SupportsMulticast) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (UnicastIPAddressInformation ua in nic.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork) local.Add(ua.Address);
            }
            return BrowseFrom(options ?? new NetworkPrinterDiscoveryOptions(), local, MulticastGroup, cancellationToken);
        }

        /// <summary>
        /// What Browse would report from these answers, all from <paramref name="responder"/>, and the follow-up questions it
        /// would then ask (tests: the same state as a real browse, without sockets).
        /// </summary>
        internal static (IReadOnlyList<DiscoveredPrinter> Printers, List<(string Name, ushort Type)> FollowUp) FromAnswers(
            IEnumerable<byte[]> answers, IPAddress responder, IEnumerable<string> types)
        {
            var state = new BrowseState(new List<string>(types));
            foreach (byte[] answer in answers) state.Add(DnsMessage.ParseRecords(answer), responder);
            return (state.Results(), state.MissingQuestions());
        }

        /// <summary>The same as Browse, with the local addresses and the destination given (tests).</summary>
        internal static IReadOnlyList<DiscoveredPrinter> BrowseFrom(NetworkPrinterDiscoveryOptions options, IReadOnlyList<IPAddress> localAddresses,
                                                               IPEndPoint destination, CancellationToken cancellationToken)
        {
            if (options is null) throw new ArgumentNullException(nameof(options));
            var types = new List<string>();
            foreach (string t in options.ServiceTypes)
            {
                if (string.IsNullOrWhiteSpace(t)) throw new ArgumentException("A service type is empty.", nameof(options));
                types.Add(DnsText.AsciiLower(t.Trim().TrimEnd('.')));
            }
            var state = new BrowseState(types);
            var sockets = new List<Socket>();
            try
            {
                foreach (IPAddress address in localAddresses)
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    try
                    {
                        socket.Bind(new IPEndPoint(address, 0));
                        if (IsMulticast(destination.Address))
                        {
                            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                        }
                        sockets.Add(socket);
                    }
                    catch (SocketException)
                    {
                        socket.Dispose(); // an interface that cannot send: skip it
                    }
                }
                if (sockets.Count == 0) return Array.Empty<DiscoveredPrinter>();

                var questions = new List<(string Name, ushort Type)>();
                foreach (string t in types) questions.Add((t + ".local", DnsMessage.TypePtr));
                Send(sockets, destination, DnsMessage.Query(questions));

                DateTime start = DateTime.UtcNow;
                DateTime followUpAt = start + TimeSpan.FromTicks(options.Duration.Ticks / 2);
                DateTime deadline = start + options.Duration;
                bool followedUp = false;
                var buffer = new byte[9000];
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    DateTime now = DateTime.UtcNow;
                    if (now >= deadline) break;
                    if (!followedUp && now >= followUpAt)
                    {
                        followedUp = true;
                        List<(string, ushort)> missing = state.MissingQuestions();
                        if (missing.Count > 0) Send(sockets, destination, DnsMessage.Query(missing));
                    }
                    DateTime wake = followedUp ? deadline : followUpAt;
                    int micros = (int)Math.Clamp((wake - now).TotalMilliseconds * 1000, 1000, 200_000);
                    var readable = new List<Socket>(sockets);
                    Socket.Select(readable, null, null, micros);
                    foreach (Socket s in readable)
                    {
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        int read;
                        try { read = s.ReceiveFrom(buffer, ref from); }
                        catch (SocketException) { continue; }
                        try { state.Add(DnsMessage.ParseRecords(buffer.AsSpan(0, read)), ((IPEndPoint)from).Address); }
                        catch (FormatException) { /* not a DNS answer: ignore */ }
                    }
                }
                return state.Results();
            }
            finally
            {
                foreach (Socket s in sockets) s.Dispose();
            }
        }

        private static void Send(List<Socket> sockets, IPEndPoint destination, byte[] query)
        {
            foreach (Socket s in sockets)
            {
                try { s.SendTo(query, destination); }
                catch (SocketException) { /* this interface cannot reach the group now */ }
            }
        }

        private static bool IsMulticast(IPAddress a) => a.AddressFamily == AddressFamily.InterNetwork && (a.GetAddressBytes()[0] & 0xF0) == 0xE0;

        /// <summary>Everything heard so far, keyed by lower-case DNS names.</summary>
        private sealed class BrowseState
        {
            private readonly List<string> _types;
            private readonly Dictionary<string, (string Type, string Instance, string FullName, bool InvalidInstance)> _instances = new(StringComparer.Ordinal);
            private readonly Dictionary<string, (string Target, int Port, bool InvalidTarget)> _srv = new(StringComparer.Ordinal);
            private readonly Dictionary<string, TxtRecord> _txt = new(StringComparer.Ordinal);
            private readonly Dictionary<string, List<IPAddress>> _addresses = new(StringComparer.Ordinal);
            private readonly Dictionary<string, IPAddress> _responder = new(StringComparer.Ordinal);

            public BrowseState(List<string> types) => _types = types;

            public void Add(List<DnsRecord> records, IPAddress from)
            {
                foreach (DnsRecord r in records)
                {
                    string key = r.Name.Key;
                    switch (r.Type)
                    {
                        case DnsMessage.TypePtr when r.Target is not null:
                            foreach (string t in _types)
                            {
                                if (key != t + ".local") continue;
                                string full = r.Target.Key;
                                if (!_instances.ContainsKey(full)) _instances[full] = (t, r.Target.Labels[0], r.Target.Display, r.Target.FirstLabelInvalid);
                                _responder[full] = from;
                            }
                            break;
                        case DnsMessage.TypeSrv when r.Target is not null:
                            _srv[key] = (r.Target.Display, r.Port, r.Target.HasInvalidText);
                            _responder.TryAdd(key, from);
                            break;
                        case DnsMessage.TypeTxt when r.Txt is not null:
                            _txt[key] = r.Txt;
                            break;
                        case DnsMessage.TypeA:
                        case DnsMessage.TypeAaaa:
                            if (r.Address is null) break;
                            if (!_addresses.TryGetValue(key, out List<IPAddress>? list)) _addresses[key] = list = new List<IPAddress>();
                            if (!list.Contains(r.Address)) list.Add(r.Address);
                            break;
                    }
                }
            }

            public List<(string, ushort)> MissingQuestions()
            {
                var q = new List<(string, ushort)>();
                foreach (var (key, i) in _instances)
                {
                    if (!_srv.TryGetValue(key, out var srv)) q.Add((i.FullName, DnsMessage.TypeSrv));
                    else if (!_addresses.ContainsKey(DnsText.AsciiLower(srv.Target))) q.Add((srv.Target, DnsMessage.TypeA));
                    if (!_txt.ContainsKey(key)) q.Add((i.FullName, DnsMessage.TypeTxt));
                }
                return q;
            }

            public IReadOnlyList<DiscoveredPrinter> Results()
            {
                var list = new List<DiscoveredPrinter>();
                foreach (var (key, i) in _instances)
                {
                    _srv.TryGetValue(key, out var srv);
                    IPAddress responder = _responder.TryGetValue(key, out IPAddress? r) ? r : IPAddress.None;
                    var addresses = new List<IPAddress>();
                    if (srv.Target is not null && _addresses.TryGetValue(DnsText.AsciiLower(srv.Target), out List<IPAddress>? a)) addresses.AddRange(a);
                    if (addresses.Count == 0 && !responder.Equals(IPAddress.None)) addresses.Add(responder);
                    TxtRecord txt = _txt.TryGetValue(key, out TxtRecord? t) ? t : TxtRecord.Empty;
                    var invalid = new List<string>();
                    if (i.InvalidInstance) invalid.Add("instance name");
                    if (srv.InvalidTarget) invalid.Add("host name");
                    invalid.AddRange(txt.Invalid);
                    list.Add(new DiscoveredPrinter(i.Instance, i.Type, srv.Target, srv.Port, addresses, txt, responder, invalid));
                }
                list.Sort((x, y) =>
                {
                    int c = string.Compare(x.InstanceName, y.InstanceName, StringComparison.OrdinalIgnoreCase);
                    return c != 0 ? c : string.CompareOrdinal(x.ServiceType, y.ServiceType);
                });
                return list;
            }
        }
    }

    /// <summary>
    /// A DNS name as labels. <see cref="Labels"/> are the labels' text (a byte that isn't valid UTF-8 as \DDD, a backslash
    /// in such a label as \\); <see cref="Display"/> is the whole name in DNS presentation form (\. \\ \DDD), which
    /// <see cref="DnsMessage.WriteName"/> turns back into the same bytes; <see cref="Key"/> is its lower case, for matching.
    /// </summary>
    internal sealed class DnsName
    {
        public DnsName(IReadOnlyList<byte[]> labels)
        {
            var text = new string[labels.Count];
            var parts = new string[labels.Count];
            for (int i = 0; i < labels.Count; i++)
            {
                bool valid = DnsText.IsUtf8(labels[i]);
                if (!valid) HasInvalidText = true;
                if (i == 0) FirstLabelInvalid = !valid;
                // One form for every name (D-691): a backslash is always \\, so a name holding the text \255 can't look
                // like one holding the byte 255.
                text[i] = DnsText.Escape(labels[i], escapeDots: false);
                parts[i] = DnsText.Escape(labels[i], escapeDots: true);
            }
            Labels = text;
            Display = string.Join(".", parts);
            Key = DnsText.AsciiLower(Display); // DNS ignores case for A-Z only (RFC 4343): "Café" and "CAFÉ" are two names (D-691)
        }

        public IReadOnlyList<string> Labels { get; }
        public string Display { get; }
        public string Key { get; }
        public bool HasInvalidText { get; }
        public bool FirstLabelInvalid { get; }
    }

    /// <summary>A TXT record: valid-UTF-8 values as text, every value's bytes, and what wasn't valid text (D-663).</summary>
    internal sealed class TxtRecord
    {
        public static readonly TxtRecord Empty = new();

        public Dictionary<string, string> Text { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ReadOnlyMemory<byte>> Bytes { get; } = new(StringComparer.Ordinal);
        public List<string> Invalid { get; } = new();

        /// <summary>The text value of <paramref name="key"/>.</summary>
        public string this[string key] => Text[key];

        public bool ContainsKey(string key) => Text.ContainsKey(key);

        /// <summary>A record of valid text values only (for tests and callers that build one).</summary>
        public static TxtRecord FromText(IReadOnlyDictionary<string, string> values)
        {
            var record = new TxtRecord();
            foreach (KeyValuePair<string, string> kv in values)
            {
                record.Text[kv.Key] = kv.Value;
                record.Bytes[kv.Key] = Encoding.UTF8.GetBytes(kv.Value);
            }
            return record;
        }
    }

    /// <summary>DNS text without replacement (1.0.0, D-663): strict UTF-8, and the presentation form for bytes that aren't.</summary>
    internal static class DnsText
    {
        private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        public static bool IsUtf8(ReadOnlySpan<byte> bytes) => System.Text.Unicode.Utf8.IsValid(bytes);

        public static string Utf8(ReadOnlySpan<byte> bytes) => Strict.GetString(bytes);

        /// <summary>A-Z to a-z, nothing else: DNS compares names without case for ASCII letters only (RFC 4343).</summary>
        public static string AsciiLower(string s)
        {
            int first = -1;
            for (int i = 0; i < s.Length; i++) if (s[i] is >= 'A' and <= 'Z') { first = i; break; }
            if (first < 0) return s;
            var chars = s.ToCharArray();
            for (int i = first; i < chars.Length; i++) if (chars[i] is >= 'A' and <= 'Z') chars[i] = (char)(chars[i] + 32);
            return new string(chars);
        }

        /// <summary>
        /// A URI path from exact bytes, lossless (RFC 3986): printable ASCII path characters as they are, every other
        /// byte as %XX (D-691).
        /// </summary>
        public static string PercentEncodePath(ReadOnlySpan<byte> bytes)
        {
            var sb = new StringBuilder(bytes.Length * 3);
            foreach (byte b in bytes)
            {
                bool plain = b is > 0x20 and < 0x7F && "%?#\"<>\\^`{|}[]".IndexOf((char)b) < 0;
                if (plain) sb.Append((char)b);
                else sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>
        /// The DNS presentation form (RFC 1035 section 5.1) of a label: valid UTF-8 sequences as text, every other byte as
        /// \DDD, a backslash as \\, and (with <paramref name="escapeDots"/>) a dot as \.; lossless.
        /// </summary>
        public static string Escape(ReadOnlySpan<byte> bytes, bool escapeDots)
        {
            var sb = new StringBuilder(bytes.Length);
            while (!bytes.IsEmpty)
            {
                OperationStatus status = Rune.DecodeFromUtf8(bytes, out Rune rune, out int used);
                if (status != OperationStatus.Done)
                {
                    sb.Append('\\').Append(bytes[0].ToString("D3", CultureInfo.InvariantCulture));
                    bytes = bytes.Slice(1);
                    continue;
                }
                if (rune.Value == '\\') sb.Append("\\\\");
                else if (rune.Value == '.' && escapeDots) sb.Append("\\.");
                else sb.Append(rune.ToString());
                bytes = bytes.Slice(used);
            }
            return sb.ToString();
        }
    }

    internal sealed class DnsRecord
    {
        public DnsName Name { get; init; } = new(Array.Empty<byte[]>());
        public ushort Type { get; init; }
        public DnsName? Target { get; init; }
        public int Port { get; init; }
        public TxtRecord? Txt { get; init; }
        public IPAddress? Address { get; init; }
    }

    /// <summary>The parts of the DNS message format (RFC 1035 section 4, RFC 2782, RFC 6763) that discovery needs.</summary>
    internal static class DnsMessage
    {
        public const ushort TypeA = 1;
        public const ushort TypePtr = 12;
        public const ushort TypeTxt = 16;
        public const ushort TypeAaaa = 28;
        public const ushort TypeSrv = 33;
        private const ushort ClassIn = 1;
        private const int MaxPointerJumps = 64;

        /// <summary>A standard query (id 0, no flags) with the given questions, class IN, names uncompressed.</summary>
        public static byte[] Query(IReadOnlyList<(string Name, ushort Type)> questions)
        {
            if (questions.Count > ushort.MaxValue) throw new ArgumentException("Too many questions.", nameof(questions));
            var bytes = new List<byte>(512);
            void U16(int v) { bytes.Add((byte)(v >> 8)); bytes.Add((byte)v); }
            U16(0); U16(0); U16(questions.Count); U16(0); U16(0); U16(0);
            foreach ((string name, ushort type) in questions)
            {
                WriteName(bytes, name);
                U16(type);
                U16(ClassIn);
            }
            return bytes.ToArray();
        }

        /// <summary>
        /// Writes a name in DNS presentation form (\\. a dot inside a label, \\\\ a backslash, \\DDD a byte) as
        /// length-prefixed labels: the exact bytes <see cref="DnsName.Display"/> came from (D-663). A lone surrogate is
        /// refused, never replaced.
        /// </summary>
        public static void WriteName(List<byte> bytes, string name)
        {
            foreach (byte[] utf8 in SplitLabels(name))
            {
                if (utf8.Length == 0 || utf8.Length > 63) throw new ArgumentException("A DNS label must be 1 to 63 bytes: " + name, nameof(name));
                bytes.Add((byte)utf8.Length);
                bytes.AddRange(utf8);
            }
            bytes.Add(0);
        }

        /// <summary>
        /// The labels of a name in DNS presentation form, as bytes: "\." a dot and "\\" a backslash inside a label, "\DDD"
        /// the byte DDD (000 to 255), any other text as UTF-8 (a lone surrogate is refused, never replaced; D-663). A final
        /// dot (the root) is dropped.
        /// </summary>
        private static List<byte[]> SplitLabels(string name)
        {
            var labels = new List<byte[]>();
            var current = new List<byte>();
            var text = new StringBuilder();
            void FlushText()
            {
                if (text.Length == 0) return;
                try
                {
                    current.AddRange(StrictUtf8.GetBytes(text.ToString()));
                }
                catch (EncoderFallbackException ex)
                {
                    throw new ArgumentException("A DNS name can't hold a lone surrogate (U+"
                        + ((int)ex.CharUnknown).ToString("X4", CultureInfo.InvariantCulture) + "); UTF-8 can't carry it: " + name, nameof(name), ex);
                }
                text.Clear();
            }
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (c == '\\' && i + 3 < name.Length && char.IsAsciiDigit(name[i + 1]) && char.IsAsciiDigit(name[i + 2]) && char.IsAsciiDigit(name[i + 3]))
                {
                    int value = (name[i + 1] - '0') * 100 + (name[i + 2] - '0') * 10 + (name[i + 3] - '0');
                    if (value > 255) throw new ArgumentException("A DNS \\DDD escape is 000 to 255: " + name, nameof(name));
                    FlushText();
                    current.Add((byte)value);
                    i += 3;
                }
                else if (c == '\\' && i + 1 < name.Length)
                {
                    text.Append(name[i + 1]);
                    i++;
                }
                else if (c == '.')
                {
                    FlushText();
                    labels.Add(current.ToArray());
                    current.Clear();
                }
                else text.Append(c);
            }
            FlushText();
            if (current.Count > 0) labels.Add(current.ToArray());
            return labels;
        }

        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>Every answer, authority and additional record of a response. Throws FormatException on malformed data.</summary>
        public static List<DnsRecord> ParseRecords(ReadOnlySpan<byte> m)
        {
            if (m.Length < 12) throw new FormatException("A DNS message has a 12-byte header.");
            ushort flags = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(2));
            if ((flags & 0x8000) == 0) return new List<DnsRecord>(); // a query, not a response
            int qd = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(4));
            int records = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(6)) + BinaryPrimitives.ReadUInt16BigEndian(m.Slice(8))
                          + BinaryPrimitives.ReadUInt16BigEndian(m.Slice(10));
            int pos = 12;
            for (int i = 0; i < qd; i++)
            {
                ReadName(m, ref pos);
                Need(m, pos, 4);
                pos += 4;
            }
            var list = new List<DnsRecord>();
            for (int i = 0; i < records; i++)
            {
                DnsName name = ReadName(m, ref pos);
                Need(m, pos, 10);
                ushort type = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(pos));
                int rdLength = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(pos + 8));
                pos += 10;
                Need(m, pos, rdLength);
                int rdStart = pos;
                int rdEnd = pos + rdLength;
                DnsRecord? record = type switch
                {
                    TypePtr => new DnsRecord { Name = name, Type = type, Target = ReadNameAt(m, rdStart) },
                    TypeSrv when rdLength >= 7 => new DnsRecord
                    {
                        Name = name, Type = type,
                        Port = BinaryPrimitives.ReadUInt16BigEndian(m.Slice(rdStart + 4)),
                        Target = ReadNameAt(m, rdStart + 6)
                    },
                    TypeTxt => new DnsRecord { Name = name, Type = type, Txt = ReadTxt(m.Slice(rdStart, rdLength)) },
                    TypeA when rdLength == 4 => new DnsRecord { Name = name, Type = type, Address = new IPAddress(m.Slice(rdStart, 4)) },
                    TypeAaaa when rdLength == 16 => new DnsRecord { Name = name, Type = type, Address = new IPAddress(m.Slice(rdStart, 16)) },
                    _ => null
                };
                if (record is not null) list.Add(record);
                pos = rdEnd;
            }
            return list;
        }

        private static DnsName ReadNameAt(ReadOnlySpan<byte> m, int pos) => ReadName(m, ref pos);

        /// <summary>Reads a possibly compressed name (RFC 1035 section 4.1.4); a pointer loop or an overlong name is malformed.</summary>
        private static DnsName ReadName(ReadOnlySpan<byte> m, ref int pos)
        {
            var labels = new List<byte[]>();
            int cursor = pos;
            int jumps = 0;
            int total = 0;
            bool jumped = false;
            while (true)
            {
                Need(m, cursor, 1);
                byte len = m[cursor];
                if (len == 0)
                {
                    cursor++;
                    break;
                }
                if ((len & 0xC0) == 0xC0)
                {
                    Need(m, cursor, 2);
                    int target = ((len & 0x3F) << 8) | m[cursor + 1];
                    if (++jumps > MaxPointerJumps) throw new FormatException("DNS name compression loop.");
                    if (!jumped) { pos = cursor + 2; jumped = true; }
                    cursor = target;
                    continue;
                }
                if ((len & 0xC0) != 0) throw new FormatException("Unknown DNS label type.");
                Need(m, cursor + 1, len);
                total += len + 1;
                if (total > 255) throw new FormatException("DNS name longer than 255 bytes.");
                labels.Add(m.Slice(cursor + 1, len).ToArray()); // exact bytes, decoded by DnsName without replacement (D-663)
                cursor += 1 + len;
            }
            if (!jumped) pos = cursor;
            return new DnsName(labels);
        }

        /// <summary>
        /// TXT strings "key=value" (RFC 6763 section 6); keys in lower case; the first value of a key wins. Values keep
        /// their exact bytes; one that isn't valid UTF-8 is left out of the text map and named, never replaced (D-663).
        /// </summary>
        private static TxtRecord ReadTxt(ReadOnlySpan<byte> data)
        {
            var txt = new TxtRecord();
            int pos = 0;
            while (pos < data.Length)
            {
                int len = data[pos++];
                if (pos + len > data.Length) throw new FormatException("TXT string runs past its record.");
                ReadOnlySpan<byte> entry = data.Slice(pos, len);
                pos += len;
                if (entry.IsEmpty) continue;
                int eq = entry.IndexOf((byte)'=');
                ReadOnlySpan<byte> keyBytes = eq < 0 ? entry : entry.Slice(0, eq);
                if (keyBytes.IsEmpty) continue;
                bool keyValid = DnsText.IsUtf8(keyBytes);
                string key = DnsText.AsciiLower(keyValid ? DnsText.Utf8(keyBytes) : DnsText.Escape(keyBytes, escapeDots: false));
                ReadOnlySpan<byte> value = eq < 0 ? ReadOnlySpan<byte>.Empty : entry.Slice(eq + 1);
                if (!txt.Bytes.TryAdd(key, value.ToArray())) continue;
                if (!keyValid) txt.Invalid.Add("TXT key " + key);
                if (DnsText.IsUtf8(value)) txt.Text[key] = DnsText.Utf8(value);
                else txt.Invalid.Add("TXT " + key);
            }
            return txt;
        }

        private static void Need(ReadOnlySpan<byte> m, int pos, int count)
        {
            if (pos < 0 || count < 0 || pos + count > m.Length) throw new FormatException("DNS message is truncated.");
        }
    }
}
