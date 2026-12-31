using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Chuvadi.Print.Ipp
{
    /// <summary>PWG Raster colour spaces used by IPP Everywhere printers (pwg-raster-document-type-supported).</summary>
    public enum PwgColorSpace
    {
        /// <summary>"black_1": 1 bit per pixel, 1 = black ink, 0 = white paper.</summary>
        Black1,
        /// <summary>"sgray_8": 8-bit gray, 0 = black, 255 = white.</summary>
        SGray8,
        /// <summary>"srgb_8": 8 bits per channel R, G, B.</summary>
        SRgb8
    }

    /// <summary>The fields of a PWG Raster page header (PWG 5102.4) that a producer sets.</summary>
    public sealed class PwgPageHeader
    {
        public const int Size = 1796;

        public PwgColorSpace ColorSpace { get; init; } = PwgColorSpace.SGray8;
        public int Width { get; init; }
        public int Height { get; init; }
        public int DpiX { get; init; } = 300;
        public int DpiY { get; init; } = 300;

        /// <summary>Media size in points (PageSize).</summary>
        public int PageWidthPoints { get; init; }
        public int PageHeightPoints { get; init; }

        /// <summary>
        /// PWG self-describing media name, e.g. "iso_a4_210x297mm" (cupsPageSizeName). US-ASCII, at most 63 bytes, no NUL:
        /// anything else is refused when the header is written (1.0.0, D-663). In a header read from a stream whose bytes
        /// aren't US-ASCII, null: the bytes are in <see cref="PageSizeNameBytes"/> and the field is named in
        /// <see cref="InvalidTextFields"/>.
        /// </summary>
        public string? PageSizeName { get; init; } = string.Empty;

        /// <summary>The exact bytes of cupsPageSizeName in a header read from a stream (up to its NUL); empty otherwise (1.0.0, D-663).</summary>
        public ReadOnlyMemory<byte> PageSizeNameBytes { get; private init; }

        public bool Duplex { get; init; }

        /// <summary>Short-edge binding (Tumble) when <see cref="Duplex"/> is set.</summary>
        public bool Tumble { get; init; }

        public int NumCopies { get; init; } = 1;

        /// <summary>Total pages in the stream (0 = unknown).</summary>
        public int TotalPageCount { get; init; }

        /// <summary>1 or -1: whether the producer mirrored the page across the feed (cross-feed) or feed direction.</summary>
        public int CrossFeedTransform { get; init; } = 1;
        public int FeedTransform { get; init; } = 1;

        /// <summary>PrintQuality: 0 = default, 3 draft, 4 normal, 5 high.</summary>
        public int PrintQuality { get; init; }

        /// <summary>
        /// The media type (MediaType), e.g. "stationery". The same rules as <see cref="PageSizeName"/>: US-ASCII when
        /// written; null when read bytes aren't US-ASCII, with the bytes in <see cref="MediaTypeBytes"/> (1.0.0, D-663).
        /// </summary>
        public string? MediaType { get; init; } = string.Empty;

        /// <summary>The exact bytes of MediaType in a header read from a stream (up to its NUL); empty otherwise (1.0.0, D-663).</summary>
        public ReadOnlyMemory<byte> MediaTypeBytes { get; private init; }

        /// <summary>
        /// The text fields of a header read from a stream whose bytes aren't US-ASCII ("MediaType", "PageSizeName"): their
        /// string property is null and their bytes are kept. Empty for a header built in code (1.0.0, D-663).
        /// </summary>
        public IReadOnlyList<string> InvalidTextFields { get; private init; } = Array.Empty<string>();

        public int BitsPerPixel => ColorSpace switch { PwgColorSpace.Black1 => 1, PwgColorSpace.SGray8 => 8, _ => 24 };
        /// <summary>
        /// Bytes per line. Computed without wrapping (1.0.0, D-625): a width too large for one line throws
        /// <see cref="OverflowException"/> here; a decoded header never gets that far.
        /// </summary>
        public int BytesPerLine => checked((int)(((long)Width * BitsPerPixel + 7) / 8));

        /// <summary>Bytes per compression unit: whole pixels for 8/24-bit, single bytes for 1-bit.</summary>
        internal int UnitBytes => ColorSpace switch { PwgColorSpace.Black1 => 1, PwgColorSpace.SGray8 => 1, _ => 3 };

        /// <summary>The value of a unit that is "white" (used for fill-to-end-of-line).</summary>
        internal byte WhiteByte => ColorSpace == PwgColorSpace.Black1 ? (byte)0x00 : (byte)0xFF;

        internal static int ColorSpaceCode(PwgColorSpace space) => space switch
        {
            PwgColorSpace.Black1 => 3,
            PwgColorSpace.SGray8 => 18,
            _ => 19
        };

        /// <remarks>
        /// <para>Bytes 0-63 always hold "PwgRaster", NUL-padded, as PWG 5102.4 §4.3.2.1 requires of every page header; without
        /// it CUPS takes the stream for CUPS Raster and refuses it (1.0.0 r18, D-864).</para>
        /// Every field is written as it is or refused (1.0.0, D-663): a negative count, size or quality, a resolution below
        /// 1, and text that isn't US-ASCII give <see cref="ArgumentException"/>. A header read from a stream writes back
        /// its text fields' exact bytes when they weren't US-ASCII.
        /// </remarks>
        internal byte[] Encode()
        {
            NotNegative(NumCopies, nameof(NumCopies));
            NotNegative(TotalPageCount, nameof(TotalPageCount));
            NotNegative(PageWidthPoints, nameof(PageWidthPoints));
            NotNegative(PageHeightPoints, nameof(PageHeightPoints));
            NotNegative(PrintQuality, nameof(PrintQuality));
            if (DpiX < 1 || DpiY < 1) throw new ArgumentException("A PWG Raster resolution must be at least 1 (DpiX " + DpiX + ", DpiY " + DpiY + ").");
            var h = new byte[Size];
            "PwgRaster"u8.CopyTo(h);                               // PwgRaster[64], NUL-padded: required (PWG 5102.4 §4.3.2.1, D-864)
            WriteText(h, 128, MediaType, MediaTypeBytes, nameof(MediaType));                    // MediaType (after MediaClass[64], MediaColor[64])
            WriteUInt(h, 272, Duplex ? 1u : 0u);                   // Duplex
            WriteUInt(h, 276, (uint)DpiX);                         // HWResolution[0]
            WriteUInt(h, 280, (uint)DpiY);                         // HWResolution[1]
            WriteUInt(h, 340, (uint)NumCopies);                    // NumCopies
            WriteUInt(h, 352, (uint)PageWidthPoints);              // PageSize[0]
            WriteUInt(h, 356, (uint)PageHeightPoints);             // PageSize[1]
            WriteUInt(h, 368, Tumble ? 1u : 0u);                   // Tumble
            WriteUInt(h, 372, (uint)Width);                        // cupsWidth
            WriteUInt(h, 376, (uint)Height);                       // cupsHeight
            WriteUInt(h, 384, ColorSpace == PwgColorSpace.Black1 ? 1u : 8u); // cupsBitsPerColor
            WriteUInt(h, 388, (uint)BitsPerPixel);                 // cupsBitsPerPixel
            WriteUInt(h, 392, (uint)BytesPerLine);                 // cupsBytesPerLine
            WriteUInt(h, 396, 0);                                  // cupsColorOrder: chunky
            WriteUInt(h, 400, (uint)ColorSpaceCode(ColorSpace));   // cupsColorSpace
            WriteUInt(h, 420, ColorSpace == PwgColorSpace.SRgb8 ? 3u : 1u); // cupsNumColors
            WriteUInt(h, 452, (uint)TotalPageCount);               // cupsInteger[0] TotalPageCount
            WriteInt(h, 456, CrossFeedTransform);                  // cupsInteger[1] CrossFeedTransform
            WriteInt(h, 460, FeedTransform);                       // cupsInteger[2] FeedTransform
            WriteUInt(h, 484, (uint)PrintQuality);                 // cupsInteger[8] PrintQuality
            // cupsRenderingIntent: left empty (the default).
            WriteText(h, 1732, PageSizeName, PageSizeNameBytes, nameof(PageSizeName)); // cupsPageSizeName
            return h;
        }

        /// <remarks>
        /// Checked against hostile input (1.0.0, D-625): every failure is <see cref="InvalidDataException"/>, never an
        /// overflow or a nonsense page. Width, height and both resolutions must be 1 to int.MaxValue; bits per colour,
        /// bits per pixel, colour count and colour order must agree with the colour space; and cupsBytesPerLine, computed
        /// without wrapping, must match.
        /// </remarks>
        internal static PwgPageHeader Decode(ReadOnlySpan<byte> h)
        {
            if (h.Length < Size) throw new InvalidDataException("Truncated PWG Raster page header.");
            uint colorSpace = ReadUInt(h, 400);
            uint bitsPerPixel = ReadUInt(h, 388);
            PwgColorSpace space = (colorSpace, bitsPerPixel) switch
            {
                (3, 1) => PwgColorSpace.Black1,
                (18, 8) => PwgColorSpace.SGray8,
                (19, 24) => PwgColorSpace.SRgb8,
                _ => throw new InvalidDataException("Unsupported PWG Raster colour space " + colorSpace + " at " + bitsPerPixel + " bits.")
            };
            uint bitsPerColor = ReadUInt(h, 384), numColors = ReadUInt(h, 420), colorOrder = ReadUInt(h, 396);
            (uint wantBits, uint wantColors) = space switch
            {
                PwgColorSpace.Black1 => (1u, 1u),
                PwgColorSpace.SGray8 => (8u, 1u),
                _ => (8u, 3u)
            };
            if (bitsPerColor != wantBits || numColors != wantColors || colorOrder != 0)
                throw new InvalidDataException("PWG Raster cupsBitsPerColor " + bitsPerColor + ", cupsNumColors " + numColors
                    + " and cupsColorOrder " + colorOrder + " don't match colour space " + colorSpace + " at " + bitsPerPixel + " bits.");
            uint width = ReadUInt(h, 372), height = ReadUInt(h, 376), dpiX = ReadUInt(h, 276), dpiY = ReadUInt(h, 280);
            Positive(width, "cupsWidth");
            Positive(height, "cupsHeight");
            Positive(dpiX, "HWResolution[0]");
            Positive(dpiY, "HWResolution[1]");
            long bytesPerLine = ((long)width * bitsPerPixel + 7) / 8;
            if (bytesPerLine > int.MaxValue || ReadUInt(h, 392) != bytesPerLine)
                throw new InvalidDataException("PWG Raster cupsBytesPerLine does not match width and colour space.");
            var invalid = new List<string>();
            byte[] mediaType = TextBytes(h, 128), pageSizeName = TextBytes(h, 1732);
            var header = new PwgPageHeader
            {
                ColorSpace = space,
                MediaType = Ascii(mediaType, nameof(MediaType), invalid),
                MediaTypeBytes = mediaType,
                Duplex = Flag(h, 272, "Duplex"),
                DpiX = (int)dpiX,
                DpiY = (int)dpiY,
                NumCopies = NotWrapped(h, 340, "NumCopies"),
                PageWidthPoints = NotWrapped(h, 352, "PageSize[0]"),
                PageHeightPoints = NotWrapped(h, 356, "PageSize[1]"),
                Tumble = Flag(h, 368, "Tumble"),
                Width = (int)width,
                Height = (int)height,
                TotalPageCount = NotWrapped(h, 452, "TotalPageCount"),
                CrossFeedTransform = BinaryPrimitives.ReadInt32BigEndian(h.Slice(456)),
                FeedTransform = BinaryPrimitives.ReadInt32BigEndian(h.Slice(460)),
                PrintQuality = NotWrapped(h, 484, "PrintQuality"),
                PageSizeName = Ascii(pageSizeName, nameof(PageSizeName), invalid),
                PageSizeNameBytes = pageSizeName,
                InvalidTextFields = invalid.Count == 0 ? Array.Empty<string>() : invalid.ToArray()
            };
            return header;
        }

        /// <summary>An unsigned header field read as an int: 0 to int.MaxValue, else refused rather than wrapped negative (1.0.0, D-663).</summary>
        private static int NotWrapped(ReadOnlySpan<byte> h, int offset, string field)
        {
            uint value = ReadUInt(h, offset);
            if (value > int.MaxValue)
                throw new InvalidDataException("PWG Raster " + field + " is " + value + "; it must be 0 to " + int.MaxValue + ".");
            return (int)value;
        }

        /// <summary>A boolean header field: 0 or 1, else refused rather than read as true (1.0.0, D-663).</summary>
        private static bool Flag(ReadOnlySpan<byte> h, int offset, string field)
        {
            uint value = ReadUInt(h, offset);
            if (value > 1) throw new InvalidDataException("PWG Raster " + field + " is " + value + "; it must be 0 or 1.");
            return value == 1;
        }

        private static void NotNegative(int value, string field)
        {
            if (value < 0) throw new ArgumentException("A PWG Raster " + field + " can't be negative (" + value + ").");
        }

        /// <summary>A text field's bytes, up to its NUL (the whole 64 bytes when it has none).</summary>
        private static byte[] TextBytes(ReadOnlySpan<byte> h, int offset)
        {
            ReadOnlySpan<byte> s = h.Slice(offset, 64);
            int end = s.IndexOf((byte)0);
            return (end < 0 ? s : s.Slice(0, end)).ToArray();
        }

        /// <summary>
        /// The text when every byte is US-ASCII and the field ends with a NUL; else null, and the field is named (D-663,
        /// D-691). A field of 64 bytes with no NUL isn't a valid C string (PWG 5102.4), so it is flagged like non-ASCII
        /// text, and written back with the same 64 bytes.
        /// </summary>
        private static string? Ascii(byte[] bytes, string field, List<string> invalid)
        {
            if (bytes.Length < 64 && IppValue.TryAscii(bytes, out string? text)) return text;
            invalid.Add(field);
            return null;
        }

        private static void Positive(uint value, string field)
        {
            if (value == 0 || value > int.MaxValue)
                throw new InvalidDataException("PWG Raster " + field + " is " + value + "; it must be 1 to " + int.MaxValue + ".");
        }

        private static void WriteUInt(byte[] h, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(h.AsSpan(offset), value);
        private static void WriteInt(byte[] h, int offset, int value) => BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(offset), value);
        private static uint ReadUInt(ReadOnlySpan<byte> h, int offset) => BinaryPrimitives.ReadUInt32BigEndian(h.Slice(offset));

        /// <summary>
        /// A 64-byte text field: the string as US-ASCII, refused when it isn't, holds a NUL or is longer than 63 bytes; or,
        /// for a header read from a stream whose field wasn't US-ASCII (the string is null), its exact bytes.
        /// </summary>
        private static void WriteText(byte[] h, int offset, string? value, ReadOnlyMemory<byte> kept, string field)
        {
            byte[] bytes = value is null ? kept.ToArray() : IppValue.Ascii(field, value, field, "A PWG Raster ");
            // Kept bytes from a read header go back as they came, up to the whole 64-byte field (D-691).
            int most = value is null ? 64 : 63;
            if (bytes.Length > most) throw new ArgumentException("A PWG Raster " + field + " is at most " + most + " bytes (" + bytes.Length + ").", field);
            if (value is not null && Array.IndexOf(bytes, (byte)0) >= 0)
                throw new ArgumentException("A PWG Raster " + field + " can't hold a NUL: it ends the field.", field);
            bytes.CopyTo(h, offset);
        }
    }

    /// <summary>
    /// Writes a PWG Raster stream ("image/pwg-raster", PWG 5102.4): the "RaS2" sync word, then per page a
    /// 1796-byte header and the PackBits-style compressed lines. Lines are written one at a time.
    /// </summary>
    public sealed class PwgRasterWriter
    {
        private readonly Stream _output;
        private PwgPageHeader? _page;
        private int _linesWritten;
        private byte[]? _pending;
        private int _pendingRepeat;
        private byte[] _encodeBuffer = Array.Empty<byte>();

        public PwgRasterWriter(Stream output)
        {
            _output = output ?? throw new ArgumentNullException(nameof(output));
            _output.Write("RaS2"u8);
        }

        public int PagesWritten { get; private set; }

        public void BeginPage(PwgPageHeader header)
        {
            if (header is null) throw new ArgumentNullException(nameof(header));
            if (_page is not null) throw new InvalidOperationException("EndPage was not called.");
            if (header.Width <= 0 || header.Height <= 0) throw new ArgumentException("Page must have positive pixel dimensions.", nameof(header));
            _output.Write(header.Encode());
            _page = header;
            _linesWritten = 0;
            _pending = null;
            int worst = header.BytesPerLine + header.BytesPerLine / header.UnitBytes + 16;
            if (_encodeBuffer.Length < worst) _encodeBuffer = new byte[worst];
        }

        /// <summary>Writes the next line (exactly <see cref="PwgPageHeader.BytesPerLine"/> bytes). Identical consecutive lines are merged.</summary>
        public void WriteLine(ReadOnlySpan<byte> line)
        {
            PwgPageHeader page = _page ?? throw new InvalidOperationException("BeginPage was not called.");
            if (line.Length != page.BytesPerLine) throw new ArgumentException("Line must be " + page.BytesPerLine + " bytes.", nameof(line));
            if (_linesWritten >= page.Height) throw new InvalidOperationException("More lines than the page height.");
            _linesWritten++;

            if (_pending is not null && _pendingRepeat < 255 && line.SequenceEqual(_pending))
            {
                _pendingRepeat++;
                return;
            }
            FlushPending();
            _pending = line.ToArray();
            _pendingRepeat = 0;
        }

        public void EndPage()
        {
            PwgPageHeader page = _page ?? throw new InvalidOperationException("BeginPage was not called.");
            if (_linesWritten != page.Height)
                throw new InvalidOperationException("Page has " + _linesWritten + " lines; header says " + page.Height + ".");
            FlushPending();
            _page = null;
            PagesWritten++;
        }

        private void FlushPending()
        {
            if (_pending is null) return;
            _output.WriteByte((byte)_pendingRepeat);
            int length = EncodeLine(_pending, _page!.UnitBytes, _page.WhiteByte, _encodeBuffer);
            _output.Write(_encodeBuffer, 0, length);
            _pending = null;
        }

        /// <summary>
        /// PackBits-style line encoding: 0..127 = repeat the next unit n+1 times; 129..255 = 257-n literal
        /// units follow; 128 = fill the rest of the line with white.
        /// </summary>
        internal static int EncodeLine(ReadOnlySpan<byte> line, int unit, byte white, Span<byte> output)
        {
            int units = line.Length / unit;
            int o = 0, i = 0;

            // Trailing white run: one 128 code instead of repeats.
            int lastNonWhite = units - 1;
            while (lastNonWhite >= 0 && IsWhite(line.Slice(lastNonWhite * unit, unit), white)) lastNonWhite--;
            int end = lastNonWhite + 1;

            while (i < end)
            {
                int run = 1;
                while (i + run < end && run < 128 && line.Slice((i + run) * unit, unit).SequenceEqual(line.Slice(i * unit, unit))) run++;
                if (run > 1)
                {
                    output[o++] = (byte)(run - 1);
                    line.Slice(i * unit, unit).CopyTo(output.Slice(o));
                    o += unit;
                    i += run;
                    continue;
                }

                int start = i, count = 0;
                while (i < end && count < 128)
                {
                    if (i + 1 < end && line.Slice((i + 1) * unit, unit).SequenceEqual(line.Slice(i * unit, unit))) break;
                    i++;
                    count++;
                }
                // Literal codes cover 2..128 units; a single unit is written as a 1-unit repeat.
                output[o++] = count == 1 ? (byte)0 : (byte)(257 - count);
                line.Slice(start * unit, count * unit).CopyTo(output.Slice(o));
                o += count * unit;
            }

            if (end < units) output[o++] = 128;
            return o;
        }

        private static bool IsWhite(ReadOnlySpan<byte> unit, byte white)
        {
            foreach (byte b in unit) if (b != white) return false;
            return true;
        }
    }

    /// <summary>Reads a PWG Raster stream page by page (for verification and for IPP servers).</summary>
    public sealed class PwgRasterReader
    {
        private readonly Stream _input;

        /// <summary>The default <see cref="MaxPagePixelBytes"/>: 1 GiB (an A3 page at 1200 dpi in sRGB is about 0.8 GiB).</summary>
        public const long DefaultMaxPagePixelBytes = 1L << 30;

        private long _maxPagePixelBytes = DefaultMaxPagePixelBytes;

        /// <summary>
        /// The most pixel bytes one page may decode to (width × height × bytes per pixel), checked from the header before
        /// anything is allocated (1.0.0, D-625). A page over it is refused with <see cref="InvalidDataException"/>.
        /// Default <see cref="DefaultMaxPagePixelBytes"/>; 1 to <see cref="Array.MaxLength"/>.
        /// </summary>
        public long MaxPagePixelBytes
        {
            get => _maxPagePixelBytes;
            set => _maxPagePixelBytes = value >= 1 && value <= Array.MaxLength
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), value, "The limit must be 1 to " + Array.MaxLength + " bytes.");
        }

        /// <summary>The default <see cref="MaxTotalPixelBytes"/>: 2 GiB.</summary>
        public const long DefaultMaxTotalPixelBytes = 2L << 30;

        private long _maxTotalPixelBytes = DefaultMaxTotalPixelBytes;

        /// <summary>
        /// The most pixel bytes <see cref="ReadAll"/> may hold for all its pages together, checked from each header before
        /// that page is allocated (1.0.0, D-663). Past it, <see cref="ReadAll"/> is refused with
        /// <see cref="InvalidDataException"/>: a few hundred kilobytes of white pages can otherwise decode to gigabytes.
        /// <see cref="ReadPage()"/> keeps nothing, so only <see cref="MaxPagePixelBytes"/> applies to it; for input you
        /// don't trust, read page by page and let each page go. Default <see cref="DefaultMaxTotalPixelBytes"/>; at least 1.
        /// </summary>
        public long MaxTotalPixelBytes
        {
            get => _maxTotalPixelBytes;
            set => _maxTotalPixelBytes = value >= 1
                ? value
                : throw new ArgumentOutOfRangeException(nameof(value), value, "The limit must be at least 1 byte.");
        }

        public PwgRasterReader(Stream input)
        {
            _input = input ?? throw new ArgumentNullException(nameof(input));
            Span<byte> sync = stackalloc byte[4];
            if (ReadFully(sync) != 4 || !sync.SequenceEqual("RaS2"u8))
                throw new InvalidDataException("Not a PWG Raster stream (missing RaS2 sync word).");
        }

        /// <summary>Reads the next page, or returns null at the end of the stream.</summary>
        public (PwgPageHeader Header, byte[] Pixels)? ReadPage() => ReadPage(long.MaxValue);

        /// <summary>The next page, refused before allocation when it needs more than <paramref name="budget"/> bytes.</summary>
        private (PwgPageHeader Header, byte[] Pixels)? ReadPage(long budget)
        {
            var headerBytes = new byte[PwgPageHeader.Size];
            int got = ReadFully(headerBytes);
            if (got == 0) return null;
            if (got != headerBytes.Length) throw new InvalidDataException("Truncated PWG Raster page header.");
            PwgPageHeader header = PwgPageHeader.Decode(headerBytes);

            int bpl = header.BytesPerLine, unit = header.UnitBytes;
            long pageBytes = (long)bpl * header.Height;
            if (pageBytes > _maxPagePixelBytes)
                throw new InvalidDataException("PWG Raster page of " + header.Width + " x " + header.Height + " pixels needs "
                    + pageBytes + " bytes; the limit is " + _maxPagePixelBytes + " (MaxPagePixelBytes).");
            if (pageBytes > budget)
                throw new InvalidDataException("PWG Raster pages need more than " + _maxTotalPixelBytes + " bytes together; ReadAll stops at"
                    + " that limit (MaxTotalPixelBytes). Read page by page with ReadPage to keep less.");
            var pixels = new byte[pageBytes];
            var line = new byte[bpl];
            int y = 0;
            while (y < header.Height)
            {
                int repeat = ReadByte() + 1;
                if (repeat > header.Height - y)
                    throw new InvalidDataException("PWG Raster line repeat of " + repeat + " runs past the page's last line (line "
                        + y + " of " + header.Height + ").");
                int x = 0;
                while (x < bpl)
                {
                    int code = ReadByte();
                    if (code == 128)
                    {
                        line.AsSpan(x).Fill(header.WhiteByte);
                        x = bpl;
                    }
                    else if (code < 128)
                    {
                        int count = (code + 1) * unit;
                        if (x + count > bpl) throw new InvalidDataException("PWG Raster run overflows the line.");
                        var value = new byte[unit];
                        if (ReadFully(value) != unit) throw new InvalidDataException("Truncated PWG Raster data.");
                        for (int k = 0; k < count; k += unit) value.CopyTo(line, x + k);
                        x += count;
                    }
                    else
                    {
                        int count = (257 - code) * unit;
                        if (x + count > bpl) throw new InvalidDataException("PWG Raster literal overflows the line.");
                        if (ReadFully(line.AsSpan(x, count)) != count) throw new InvalidDataException("Truncated PWG Raster data.");
                        x += count;
                    }
                }
                for (int r = 0; r < repeat && y < header.Height; r++, y++)
                    line.CopyTo(pixels, (long)y * bpl);
            }
            return (header, pixels);
        }

        /// <summary>
        /// Reads every remaining page, holding them all: at most <see cref="MaxTotalPixelBytes"/> pixel bytes together,
        /// each page at most <see cref="MaxPagePixelBytes"/>.
        /// </summary>
        public IReadOnlyList<(PwgPageHeader Header, byte[] Pixels)> ReadAll()
        {
            var pages = new List<(PwgPageHeader, byte[])>();
            long held = 0;
            while (ReadPage(_maxTotalPixelBytes - held) is { } page)
            {
                pages.Add(page);
                held += page.Pixels.LongLength;
            }
            return pages;
        }

        private int ReadByte()
        {
            int b = _input.ReadByte();
            if (b < 0) throw new InvalidDataException("Truncated PWG Raster data.");
            return b;
        }

        private int ReadFully(Span<byte> buffer)
        {
            int total = 0;
            while (total < buffer.Length)
            {
                int n = _input.Read(buffer.Slice(total));
                if (n == 0) break;
                total += n;
            }
            return total;
        }
    }
}
