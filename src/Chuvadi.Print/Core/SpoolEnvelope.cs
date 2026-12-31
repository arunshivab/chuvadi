using System.Globalization;
using System;
using System.IO;
using System.Text;

namespace Chuvadi.Print
{
    /// <summary>
    /// The wire/spool payload: the document's PDF bytes plus its <see cref="PrintSettings"/> and job
    /// metadata, in a self-describing, checksummed, hand-rolled binary format (no third-party serializer).
    /// This is what a web host hands to a print agent; the agent rasterises and prints.
    /// </summary>
    /// <remarks>
    /// <para>Version 2 adds <see cref="PrintSettings.AutoRotate"/> and the job metadata
    /// (<see cref="JobId"/>, <see cref="DocumentTitle"/>, <see cref="UserName"/>, <see cref="TenantId"/>).
    /// Version 1 envelopes are still read; their metadata is null and AutoRotate is false (the value version 1 always
    /// meant, even though the <see cref="PrintSettings"/> default is true from 1.0.0-rc.7).</para>
    /// <para>Version 3 (1.0.0-rc.4) adds <see cref="PrintSettings.PrinterDefaults"/>. It is written only when that
    /// setting is not <see cref="PrinterDefault.None"/>; otherwise <see cref="Serialize(Stream)"/> still writes
    /// version 2, byte for byte as before, so agents on 1.0.0-rc.3 and earlier keep reading those jobs.</para>
    /// <para>Version 4 (1.0.0-rc.5) adds <see cref="PrintSettings.Private"/>. It is written only for a private job;
    /// agents older than 1.0.0-rc.5 refuse it, so a private job is never printed by an agent that does not keep its
    /// title out of its records.</para>
    /// <para>Version 5 (1.0.0) adds <see cref="MediaType"/> and the job's <see cref="IncludeAnnotations"/> and
    /// <see cref="IncludeFormFields"/> switches (G1, N1). It is written only for a document that is not a PDF or a job
    /// with a switch off; agents older than 1.0.0 refuse it, so they never print such a document as a PDF or print what
    /// the job left out. It also carries the job options that change the printed page (D-514): <see cref="MarginReference"/>,
    /// <see cref="RenderDpiX"/>, <see cref="RenderDpiY"/>, <see cref="Monochrome"/>, <see cref="MonochromeThreshold"/>, <see cref="AntiAlias"/>, <see cref="CopyHandling"/> and
    /// <see cref="DocumentFonts"/>, and is written when any of them is not its default, so an agent never prints a different
    /// page with its own defaults. The host-only options (the rasteriser, audit sink, progress and
    /// <see cref="PrintJobOptions.ThrowOnFailure"/>) belong to whoever prints, and are not carried.</para>
    /// </remarks>
    public sealed class SpoolEnvelope
    {
        private static readonly byte[] MagicBytes = { (byte)'C', (byte)'V', (byte)'P', (byte)'R' };

        /// <summary>
        /// The newest envelope format version this library writes and reads. <see cref="Serialize(Stream)"/> writes the
        /// oldest version that holds the settings (see the remarks): 2, 3 or 4.
        /// </summary>
        public const byte CurrentVersion = 5;

        /// <summary>Oldest envelope format version <see cref="Deserialize"/> accepts.</summary>
        public const byte MinimumVersion = 1;

        public byte[] PdfBytes { get; }
        public PrintSettings Settings { get; }

        /// <summary>Identifier of the print job, if known.</summary>
        public Guid? JobId { get; init; }

        /// <summary>Human-readable document title for the audit trail.</summary>
        public string? DocumentTitle { get; init; }

        /// <summary>The user on whose behalf the job is printed.</summary>
        public string? UserName { get; init; }

        /// <summary>The tenant (organisation, site) the job belongs to.</summary>
        public string? TenantId { get; init; }

        private readonly string _mediaType = MediaTypes.Pdf;

        /// <summary>The media type of <see cref="PdfBytes"/> (1.0.0, G1). Default <c>application/pdf</c>.</summary>
        /// <exception cref="ArgumentException">Not of the form type/subtype.</exception>
        public string MediaType
        {
            get => _mediaType;
            init => _mediaType = MediaTypes.Require(value, nameof(MediaType));
        }

        /// <summary>The job's annotation switch (<see cref="PrintJob.WithAnnotations"/>, N1). Default true.</summary>
        public bool IncludeAnnotations { get; init; } = true;

        /// <summary>The job's form-field switch (<see cref="PrintJob.WithFormFields"/>, N1). Default true.</summary>
        public bool IncludeFormFields { get; init; } = true;

        private readonly MarginReference _marginReference = MarginReference.SheetEdge;
        private readonly MonochromeConversion _monochrome = MonochromeConversion.Threshold;
        private readonly CopyHandling _copyHandling = CopyHandling.Auto;
        private readonly FontEmbedding _documentFonts = FontEmbedding.Unknown;

        /// <summary>The job's <see cref="PrintJobOptions.MarginReference"/> (1.0.0, D-514). Default <see cref="MarginReference.SheetEdge"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a defined value.</exception>
        public MarginReference MarginReference { get => _marginReference; init => _marginReference = Defined(value); }

        /// <summary>The job's <see cref="PrintJobOptions.Monochrome"/> (1.0.0, D-514). Default <see cref="MonochromeConversion.Threshold"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a defined value.</exception>
        public MonochromeConversion Monochrome { get => _monochrome; init => _monochrome = Defined(value); }

        /// <summary>The job's <see cref="PrintJobOptions.MonochromeThreshold"/> (1.0.0, D-514). Default 128.</summary>
        public byte MonochromeThreshold { get; init; } = 128;

        /// <summary>The job's <see cref="PrintJobOptions.AntiAlias"/> (1.0.0, D-514). Default true.</summary>
        public bool AntiAlias { get; init; } = true;

        /// <summary>The job's <see cref="PrintJobOptions.CopyHandling"/> (1.0.0, D-514). Default <see cref="CopyHandling.Auto"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a defined value.</exception>
        public CopyHandling CopyHandling { get => _copyHandling; init => _copyHandling = Defined(value); }

        /// <summary>The job's <see cref="PrintJobOptions.DocumentFonts"/> (1.0.0, D-514). Default <see cref="FontEmbedding.Unknown"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not a defined value.</exception>
        public FontEmbedding DocumentFonts { get => _documentFonts; init => _documentFonts = Defined(value); }

        private readonly double? _renderDpiX, _renderDpiY;

        /// <summary>The job's <see cref="PrintJobOptions.RenderDpiX"/> (1.0.0, D-514). Default null (the printer's).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not positive and finite.</exception>
        public double? RenderDpiX { get => _renderDpiX; init => _renderDpiX = Dpi(value); }

        /// <summary>The job's <see cref="PrintJobOptions.RenderDpiY"/> (1.0.0, D-514). Default null (the printer's).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Not positive and finite.</exception>
        public double? RenderDpiY { get => _renderDpiY; init => _renderDpiY = Dpi(value); }

        private static double? Dpi(double? value)
            => value is null || (value.Value > 0 && double.IsFinite(value.Value))
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), value, "A resolution must be positive and finite.");

        private static T Defined<T>(T value) where T : struct, Enum
            => Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "Not a defined " + typeof(T).Name + ".");

        /// <summary>True when a page-changing job option is not its default (they need version 5).</summary>
        private bool HasJobOptions
            => MarginReference != MarginReference.SheetEdge || Monochrome != MonochromeConversion.Threshold
               || MonochromeThreshold != 128 || !AntiAlias || CopyHandling != CopyHandling.Auto
               || DocumentFonts != FontEmbedding.Unknown || RenderDpiX is not null || RenderDpiY is not null;

        public SpoolEnvelope(byte[] pdfBytes, PrintSettings settings)
        {
            PdfBytes = pdfBytes ?? throw new ArgumentNullException(nameof(pdfBytes));
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>
        /// Writes the envelope: version 5 for a document that is not a PDF, a job with an annotation or form-field switch
        /// off, or a job option that is not its default, else version 4 for a <see cref="PrintSettings.Private"/> job, else version 3 when
        /// <see cref="PrintSettings.PrinterDefaults"/> is set, otherwise version 2.
        /// </summary>
        public void Serialize(Stream destination) => Serialize(destination, NeededVersion);

        /// <summary>The oldest envelope version that holds this envelope.</summary>
        internal byte NeededVersion
            => !MediaTypes.IsPdf(MediaType) || !IncludeAnnotations || !IncludeFormFields || HasJobOptions ? (byte)5 : VersionFor(Settings);

        /// <summary>The oldest envelope version that holds <paramref name="settings"/>.</summary>
        internal static byte VersionFor(PrintSettings settings)
            => settings.Private ? (byte)4 : settings.PrinterDefaults != PrinterDefault.None ? (byte)3 : (byte)2;

        /// <summary>Writes a specific format version (used to verify backward compatibility).</summary>
        /// <exception cref="InvalidOperationException">
        /// The version cannot hold these settings (<see cref="PrintSettings.PrinterDefaults"/> needs version 3).
        /// </exception>
        internal void Serialize(Stream destination, byte version)
        {
            if (destination is null) throw new ArgumentNullException(nameof(destination));
            if (version < MinimumVersion || version > CurrentVersion)
                throw new ArgumentOutOfRangeException(nameof(version));
            byte needed = NeededVersion;
            if (needed > 2 && version < needed)
                throw new InvalidOperationException("Spool envelope version " + version + " cannot hold these settings ("
                    + (needed == 5 ? "MediaType, IncludeAnnotations, IncludeFormFields or a job option"
                       : Settings.Private ? "PrintSettings.Private" : "PrintSettings.PrinterDefaults") + ").");
            byte[] body = BuildBody(version);
            using var w = new BinaryWriter(destination, StrictUtf8, leaveOpen: true);
            w.Write(MagicBytes);
            w.Write(version);
            w.Write((byte)0);            // flags (reserved: bit0 = compressed)
            w.Write(Crc32.Compute(body));
            w.Write(body.Length);
            w.Write(body);
        }

        public byte[] ToArray()
        {
            using var ms = new MemoryStream();
            Serialize(ms);
            return ms.ToArray();
        }

        public static SpoolEnvelope Deserialize(Stream source)
        {
            if (source is null) throw new ArgumentNullException(nameof(source));
            using var r = new BinaryReader(source, StrictUtf8, leaveOpen: true);
            byte[] magic = r.ReadBytes(4);
            if (magic.Length != 4 || magic[0] != MagicBytes[0] || magic[1] != MagicBytes[1]
                || magic[2] != MagicBytes[2] || magic[3] != MagicBytes[3])
                throw new InvalidDataException("Not a Chuvadi spool envelope.");
            byte version;
            uint expectedCrc;
            int bodyLength;
            try
            {
                version = r.ReadByte();
                if (version < MinimumVersion || version > CurrentVersion)
                    throw new InvalidDataException("Unsupported spool envelope version: " + version + ".");
                _ = r.ReadByte();            // flags (reserved)
                expectedCrc = r.ReadUInt32();
                bodyLength = r.ReadInt32();
            }
            catch (EndOfStreamException ex)
            {
                throw new InvalidDataException("Truncated spool envelope.", ex);
            }
            if (bodyLength < 0) throw new InvalidDataException("Corrupt spool envelope (negative length).");
            byte[] body = ReadBody(source, bodyLength);
            if (Crc32.Compute(body) != expectedCrc) throw new InvalidDataException("Checksum mismatch (corrupt spool).");
            try
            {
                return ParseBody(body, version);
            }
            catch (Exception ex) when (ex is EndOfStreamException or FormatException or ArgumentException or OverflowException)
            {
                // Every corrupt body gives the same exception type, whatever part of it is wrong (rc.6).
                throw new InvalidDataException("Corrupt spool envelope body.", ex);
            }
        }

        /// <summary>
        /// The body, read without allocating more than the source holds (rc.6, P-03): a declared length is checked
        /// against what a seekable source has left before anything is allocated, and a non-seekable source is read in
        /// chunks, so memory grows only with bytes that actually arrive.
        /// </summary>
        private static byte[] ReadBody(Stream source, int bodyLength)
        {
            long remaining = -1;
            if (source.CanSeek)
            {
                try { remaining = source.Length - source.Position; }
                catch (NotSupportedException) { remaining = -1; }
            }

            if (remaining >= 0)
            {
                if (bodyLength > remaining) throw new InvalidDataException("Truncated spool envelope.");
                byte[] body = new byte[bodyLength];
                try { source.ReadExactly(body); }
                catch (EndOfStreamException ex) { throw new InvalidDataException("Truncated spool envelope.", ex); }
                return body;
            }

            using var chunks = new MemoryStream();
            byte[] chunk = new byte[81920];
            while (chunks.Length < bodyLength)
            {
                int read = source.Read(chunk, 0, (int)Math.Min(chunk.Length, bodyLength - chunks.Length));
                if (read == 0) throw new InvalidDataException("Truncated spool envelope.");
                chunks.Write(chunk, 0, read);
            }

            return chunks.ToArray();
        }

        public static SpoolEnvelope FromArray(byte[] data)
        {
            if (data is null) throw new ArgumentNullException(nameof(data));
            using var ms = new MemoryStream(data, writable: false);
            return Deserialize(ms);
        }

        /// <summary>
        /// UTF-8 that never replaces (1.0.0, D-663): writing a lone surrogate is refused (see <see cref="CheckText"/>), and
        /// reading bytes that aren't UTF-8 fails as a corrupt body, instead of either becoming U+FFFD.
        /// </summary>
        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>A text field UTF-8 can carry exactly; a lone surrogate is refused, naming the field (D-663).</summary>
        private static void CheckText(string? value, string field)
        {
            if (value is null) return;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) { i++; continue; }
                if (char.IsSurrogate(c))
                    throw new InvalidOperationException("The spool envelope's " + field + " holds a lone surrogate (U+"
                        + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + " at index " + i.ToString(CultureInfo.InvariantCulture)
                        + "); UTF-8 can't carry it, so it is refused rather than written as U+FFFD.");
            }
        }

        private byte[] BuildBody(byte version)
        {
            CheckText(Settings.Paper.Name, "paper name");
            CheckText(DocumentTitle, "DocumentTitle");
            CheckText(UserName, "UserName");
            CheckText(TenantId, "TenantId");
            CheckText(MediaType, "MediaType");
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, StrictUtf8, leaveOpen: true))
            {
                w.Write(Settings.Copies);
                w.Write(Settings.Collate);
                w.Write((byte)Settings.Duplex);
                w.Write((byte)Settings.Color);
                w.Write((byte)Settings.Orientation);
                w.Write((byte)Settings.Scale);
                w.Write(Settings.CustomScalePercent);
                w.Write(Settings.Paper.WidthPoints);
                w.Write(Settings.Paper.HeightPoints);
                WriteNullableString(w, Settings.Paper.Name);
                w.Write(Settings.Margins.Left);
                w.Write(Settings.Margins.Top);
                w.Write(Settings.Margins.Right);
                w.Write(Settings.Margins.Bottom);
                w.Write((byte)Settings.Alignment.Horizontal);
                w.Write((byte)Settings.Alignment.Vertical);
                w.Write(Settings.Silent);
                w.Write(Settings.Pages.ToCanonicalString());
                if (version >= 2)
                {
                    w.Write(Settings.AutoRotate);
                    w.Write(JobId.HasValue);
                    if (JobId.HasValue) w.Write(JobId.Value.ToByteArray());
                    WriteNullableString(w, DocumentTitle);
                    WriteNullableString(w, UserName);
                    WriteNullableString(w, TenantId);
                }
                if (version >= 3) w.Write((int)Settings.PrinterDefaults);
                if (version >= 4) w.Write((byte)(Settings.Private ? 1 : 0));
                if (version >= 5)
                {
                    w.Write(MediaType);
                    w.Write((byte)((IncludeAnnotations ? 0 : 1) | (IncludeFormFields ? 0 : 2)));
                    w.Write((byte)MarginReference);
                    w.Write((byte)Monochrome);
                    w.Write(MonochromeThreshold);
                    w.Write((byte)(AntiAlias ? 0 : 1));
                    w.Write((byte)CopyHandling);
                    w.Write((byte)DocumentFonts);
                    WriteNullableDouble(w, RenderDpiX);
                    WriteNullableDouble(w, RenderDpiY);
                }
                w.Write((long)PdfBytes.LongLength);
                w.Write(PdfBytes);
            }
            return ms.ToArray();
        }

        private static SpoolEnvelope ParseBody(byte[] body, byte version)
        {
            using var ms = new MemoryStream(body, writable: false);
            using var r = new BinaryReader(ms, StrictUtf8, leaveOpen: true);
            var settings = new PrintSettings
            {
                Copies = r.ReadInt32(),
                Collate = r.ReadBoolean()
            };
            settings.Duplex = (Duplex)r.ReadByte();
            settings.Color = (ColorMode)r.ReadByte();
            settings.Orientation = (PageOrientation)r.ReadByte();
            settings.Scale = (ScaleMode)r.ReadByte();
            settings.CustomScalePercent = r.ReadDouble();
            double paperWidth = r.ReadDouble();
            double paperHeight = r.ReadDouble();
            string? paperName = ReadNullableString(r);
            settings.Paper = new PaperSize(paperWidth, paperHeight, paperName);
            double ml = r.ReadDouble(), mt = r.ReadDouble(), mr = r.ReadDouble(), mb = r.ReadDouble();
            settings.Margins = new Margins(ml, mt, mr, mb);
            var ha = (HorizontalAlignment)r.ReadByte();
            var va = (VerticalAlignment)r.ReadByte();
            settings.Alignment = new ContentAlignment(ha, va);
            settings.Silent = r.ReadBoolean();
            settings.Pages = PageSelection.Parse(r.ReadString());

            Guid? jobId = null;
            string? title = null, user = null, tenant = null;
            // Version 1 has no AutoRotate field and always meant "off"; the settings default changed in 1.0.0-rc.7, so
            // it is set here and an old spooled job prints as it would have (D-436). Every version writes the margins.
            settings.AutoRotate = false;
            if (version >= 2)
            {
                settings.AutoRotate = r.ReadBoolean();
                if (r.ReadBoolean())
                {
                    byte[] guid = r.ReadBytes(16);
                    if (guid.Length != 16) throw new InvalidDataException("Truncated job id.");
                    jobId = new Guid(guid);
                }
                title = ReadNullableString(r);
                user = ReadNullableString(r);
                tenant = ReadNullableString(r);
            }
            if (version >= 3)
            {
                int flags = r.ReadInt32();
                const int known = (int)(PrinterDefault.Paper | PrinterDefault.Duplex | PrinterDefault.Color | PrinterDefault.Copies);
                if ((flags & ~known) != 0) throw new InvalidDataException("Unknown printer default flags in spool envelope: " + flags + ".");
                settings.PrinterDefaults = (PrinterDefault)flags;
            }
            if (version >= 4)
            {
                byte options = r.ReadByte();
                if ((options & ~1) != 0) throw new InvalidDataException("Unknown job options in spool envelope: " + options + ".");
                settings.Private = (options & 1) != 0;
            }
            string mediaType = MediaTypes.Pdf;
            bool annotations = true, formFields = true, antiAlias = true;
            MarginReference marginReference = MarginReference.SheetEdge;
            MonochromeConversion monochrome = MonochromeConversion.Threshold;
            byte threshold = 128;
            CopyHandling copyHandling = CopyHandling.Auto;
            FontEmbedding documentFonts = FontEmbedding.Unknown;
            double? dpiX = null, dpiY = null;
            if (version >= 5)
            {
                mediaType = r.ReadString();
                if (!MediaTypes.IsValid(mediaType)) throw new InvalidDataException("Invalid media type in spool envelope.");
                byte left = r.ReadByte();
                if ((left & ~3) != 0) throw new InvalidDataException("Unknown content switches in spool envelope: " + left + ".");
                annotations = (left & 1) == 0;
                formFields = (left & 2) == 0;
                marginReference = ReadDefined<MarginReference>(r, "margin reference");
                monochrome = ReadDefined<MonochromeConversion>(r, "monochrome conversion");
                threshold = r.ReadByte();
                byte render = r.ReadByte();
                if ((render & ~1) != 0) throw new InvalidDataException("Unknown rendering options in spool envelope: " + render + ".");
                antiAlias = (render & 1) == 0;
                copyHandling = ReadDefined<CopyHandling>(r, "copy handling");
                documentFonts = ReadDefined<FontEmbedding>(r, "document fonts");
                dpiX = ReadDpi(r);
                dpiY = ReadDpi(r);
            }

            long pdfLength = r.ReadInt64();
            if (pdfLength < 0 || pdfLength > int.MaxValue)
                throw new InvalidDataException("Invalid PDF length in spool envelope.");
            // Checked before allocating: the CRC doesn't stop a crafted length, since anyone can compute it.
            if (pdfLength > ms.Length - ms.Position) throw new InvalidDataException("Truncated PDF payload.");
            byte[] pdf = r.ReadBytes((int)pdfLength);
            if (pdf.Length != pdfLength) throw new InvalidDataException("Truncated PDF payload.");
            return new SpoolEnvelope(pdf, settings)
            {
                JobId = jobId,
                DocumentTitle = title,
                UserName = user,
                TenantId = tenant,
                MediaType = mediaType,
                IncludeAnnotations = annotations,
                IncludeFormFields = formFields,
                MarginReference = marginReference,
                Monochrome = monochrome,
                MonochromeThreshold = threshold,
                AntiAlias = antiAlias,
                CopyHandling = copyHandling,
                DocumentFonts = documentFonts,
                RenderDpiX = dpiX,
                RenderDpiY = dpiY
            };
        }

        private static void WriteNullableDouble(BinaryWriter w, double? value)
        {
            w.Write(value.HasValue);
            if (value.HasValue) w.Write(value.Value);
        }

        private static double? ReadDpi(BinaryReader r)
        {
            if (!r.ReadBoolean()) return null;
            double dpi = r.ReadDouble();
            return dpi > 0 && double.IsFinite(dpi) ? dpi : throw new InvalidDataException("Invalid render resolution in spool envelope.");
        }

        private static T ReadDefined<T>(BinaryReader r, string what) where T : struct, Enum
        {
            byte raw = r.ReadByte();
            T value = (T)Enum.ToObject(typeof(T), raw);
            return Enum.IsDefined(value) ? value : throw new InvalidDataException("Unknown " + what + " in spool envelope: " + raw + ".");
        }

        private static void WriteNullableString(BinaryWriter w, string? value)
        {
            w.Write(value is not null);
            if (value is not null) w.Write(value);
        }

        private static string? ReadNullableString(BinaryReader r)
            => r.ReadBoolean() ? r.ReadString() : null;
    }
}
