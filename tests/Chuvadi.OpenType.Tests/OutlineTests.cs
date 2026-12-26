using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using Chuvadi.TestSupport;
using Xunit;
using static Chuvadi.OpenType.Tests.OutlineBuilder;

namespace Chuvadi.OpenType.Tests;

/// <summary>Glyph outlines: TrueType, CFF and CFF2 (R-OT-0061 to R-OT-0068).</summary>
public class OutlineTests
{
    private const byte Endchar = 14;
    private const byte Rmoveto = 21;
    private const byte Rlineto = 5;
    private const byte Rrcurveto = 8;
    private const byte Callsubr = 10;
    private const byte Return = 11;
    private const byte Vsindex = 15;
    private const byte Blend = 16;

    // ---- Sinks ----

    private sealed class RecordingSink : IGlyphOutlineSink
    {
        internal List<string> Items { get; } = new List<string>();

        public override string ToString() => string.Join(" ", Items);

        public void MoveTo(double x, double y) => Items.Add($"M{F(x)},{F(y)}");

        public void LineTo(double x, double y) => Items.Add($"L{F(x)},{F(y)}");

        public void QuadraticTo(double cx, double cy, double x, double y) => Items.Add($"Q{F(cx)},{F(cy)},{F(x)},{F(y)}");

        public void CubicTo(double c1x, double c1y, double c2x, double c2y, double x, double y) =>
            Items.Add($"C{F(c1x)},{F(c1y)},{F(c2x)},{F(c2y)},{F(x)},{F(y)}");

        public void ClosePath() => Items.Add("Z");

        private static string F(double v) => Math.Round(v, 6).ToString("0.######", CultureInfo.InvariantCulture);
    }

    private struct CountingSink : IGlyphOutlineSink
    {
        internal int Moves;
        internal int Segments;
        internal int Closes;
        internal double Sum;

        public void MoveTo(double x, double y)
        {
            Moves++;
            Sum += x + y;
        }

        public void LineTo(double x, double y)
        {
            Segments++;
            Sum += x + y;
        }

        public void QuadraticTo(double cx, double cy, double x, double y)
        {
            Segments++;
            Sum += x + y;
        }

        public void CubicTo(double c1x, double c1y, double c2x, double c2y, double x, double y)
        {
            Segments++;
            Sum += x + y;
        }

        public void ClosePath() => Closes++;
    }

    private static string Draw(OpenTypeFont f, int glyph, GlyphOutlineOptions? options = null)
    {
        RecordingSink sink = new RecordingSink();
        GlyphOutlineStatus status = f.DrawGlyph(glyph, sink, options);
        return status == GlyphOutlineStatus.Drawn ? sink.ToString() : status.ToString();
    }

    // ---- TrueType: simple glyphs ----

    [Fact]
    public void ImpliedOnCurvePointsAndContourStarts()
    {
        OpenTypeFont f = TrueType(
            Simple(new[] { (0, 0, true), (100, 100, false), (200, 100, false), (300, 0, true) }),
            Simple(new[] { (100, 100, false), (200, 0, true), (0, 0, true) }),
            Simple(new[] { (0, 100, false), (100, 0, false), (0, -100, false) }),
            Simple(new[] { (5, 5, true) }),
            Simple(Square(0, 0, 10, 10), Square(20, 0, 30, 10)));

        Assert.Equal("M0,0 Q100,100,150,100 Q200,100,300,0 Z", Draw(f, 0));
        Assert.Equal("M0,0 Q100,100,200,0 Z", Draw(f, 1));
        Assert.Equal("M0,0 Q0,100,50,50 Q100,0,50,-50 Q0,-100,0,0 Z", Draw(f, 2));
        Assert.Equal("M5,5 Z", Draw(f, 3));
        Assert.Equal("M0,0 L10,0 L10,10 L0,10 Z M20,0 L30,0 L30,10 L20,10 Z", Draw(f, 4));
    }

    [Fact]
    public void ShortVectorsSameFlagsAndRepeatsAreRead()
    {
        // Points (10,20) (210,20) (210,15) (160,10) (100,0): a 1-byte positive x, an int16 x, an unchanged x and y,
        // 1-byte negative x and y, and a repeated flag.
        byte[] g =
        {
            0, 1, 0, 100, 0, 0, 0, 210, 0, 20, // one contour, box
            0, 4, 0, 0,                        // endPts[0] = 4, no instructions
            0x13, 0x21, 0x15, 0x0F, 1,         // flags, the last repeated once
            10, 0, 200, 50, 60,                // x
            0, 20, 5, 5, 10,                   // y
        };
        OpenTypeFont f = TrueType(g);
        Assert.Equal("M10,20 L210,20 L210,15 L160,10 L100,0 Z", Draw(f, 0));
    }

    [Fact]
    public void OutlineBoundsFollowTheCurveNotTheControlPoints()
    {
        OpenTypeFont f = TrueType(Simple(new[] { (0, 0, true), (50, 100, false), (100, 0, true) }));
        Assert.Equal(GlyphOutlineStatus.Drawn, f.TryGetOutlineBounds(0, out GlyphBounds b));
        Assert.Equal(new GlyphBounds(0, 0, 100, 50), b);
        Assert.Equal(new GlyphBounds(0, 0, 100, 100), f.GetGlyphBounds(0)); // the header box, as stored
    }

    // ---- TrueType: composites ----

    [Fact]
    public void CompositeOffsetsAndTransforms()
    {
        OpenTypeFont f = TrueType(
            Array.Empty<byte>(),
            Simple(Square(0, 0, 100, 100)),
            Simple(Square(0, 0, 10, 10)),
            Composite(new Component(ArgsAreXyValues, 1, 5, -7)),
            Composite(new Component(ArgsAreWords | ArgsAreXyValues, 1, 1000, -2000)),
            Composite(new Component(ArgsAreXyValues, 1, 100, 0, 0.5)),
            Composite(new Component(ArgsAreXyValues | ScaledComponentOffset, 1, 100, 0, 0.5)),
            Composite(new Component(ArgsAreXyValues | UnscaledComponentOffset, 1, 100, 0, 0.5)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0, 1.5, 0.5)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0, 0, 1, -1, 0)),
            Composite(new Component(ArgsAreXyValues, 3, 10, 10)));

        Assert.Equal("M5,-7 L105,-7 L105,93 L5,93 Z", Draw(f, 3));
        Assert.Equal("M1000,-2000 L1100,-2000 L1100,-1900 L1000,-1900 Z", Draw(f, 4));
        Assert.Equal("M100,0 L150,0 L150,50 L100,50 Z", Draw(f, 5)); // unscaled offset by default
        Assert.Equal("M50,0 L100,0 L100,50 L50,50 Z", Draw(f, 6));
        Assert.Equal("M100,0 L150,0 L150,50 L100,50 Z", Draw(f, 7));
        Assert.Equal("M0,0 L150,0 L150,50 L0,50 Z", Draw(f, 8));
        Assert.Equal("M0,0 L0,100 L-100,100 L-100,0 Z", Draw(f, 9)); // x' = -y, y' = x
        Assert.Equal("M15,3 L115,3 L115,103 L15,103 Z", Draw(f, 10));
        Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(0, new RecordingSink()));
    }

    [Fact]
    public void CompositePointMatching()
    {
        OpenTypeFont f = TrueType(
            Array.Empty<byte>(),
            Simple(Square(0, 0, 100, 100)),
            Simple(Square(0, 0, 10, 10)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(0, 2, 2, 0)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(ArgsAreWords, 2, 2, 0)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(0, 2, 1, 1, 1.5)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(0, 2, 4, 0)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(0, 2, 9, 0)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(0, 2, 0, 5)));

        const string square = "M0,0 L100,0 L100,100 L0,100 Z ";
        Assert.Equal(square + "M100,100 L110,100 L110,110 L100,110 Z", Draw(f, 3));
        Assert.Equal(square + "M100,100 L110,100 L110,110 L100,110 Z", Draw(f, 4));
        // The child is scaled first, then its point 1 (15, 0) meets the parent's point 1 (100, 0).
        Assert.Equal(square + "M85,0 L100,0 L100,15 L85,15 Z", Draw(f, 5));
        Assert.Equal("NotSupported", Draw(f, 6)); // a phantom point
        Assert.Equal("Malformed", Draw(f, 7));
        Assert.Equal("NotSupported", Draw(f, 8));
    }

    [Fact]
    public void CompositeLimitsAndCycles()
    {
        // 1: itself; 2 and 3: each other; 4 to 12: a chain of nine composites ending at 13, a square.
        List<byte[]> glyphs = new List<byte[]>
        {
            Array.Empty<byte>(),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0)),
            Composite(new Component(ArgsAreXyValues, 3, 0, 0)),
            Composite(new Component(ArgsAreXyValues, 2, 0, 0)),
        };
        for (int i = 4; i <= 12; i++)
        {
            glyphs.Add(Composite(new Component(ArgsAreXyValues, i + 1, 1, 0)));
        }

        glyphs.Add(Simple(Square(0, 0, 10, 10))); // 13
        glyphs.Add(Composite(Enumerable.Repeat(new Component(ArgsAreXyValues, 13, 0, 0), 257).ToArray())); // 14
        glyphs.Add(Composite(Enumerable.Repeat(new Component(ArgsAreXyValues, 13, 0, 0), 256).ToArray())); // 15
        OpenTypeFont f = TrueType(glyphs.ToArray());

        Assert.Equal("LimitExceeded", Draw(f, 1));
        Assert.Equal("LimitExceeded", Draw(f, 2));
        Assert.Equal("LimitExceeded", Draw(f, 4)); // nine deep
        Assert.Equal("M8,0 L18,0 L18,10 L8,10 Z", Draw(f, 5)); // eight deep
        Assert.Equal("M9,0 L19,0 L19,10 L9,10 Z", Draw(f, 4, new GlyphOutlineOptions { MaxCompositeDepth = 9 }));
        Assert.Equal("LimitExceeded", Draw(f, 14));
        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(15, new RecordingSink()));
        Assert.Equal("LimitExceeded", Draw(f, 15, new GlyphOutlineOptions { MaxComponents = 255 }));
    }

    [Fact]
    public void TruncatedOrWronglyCountedCharstringsAreMalformed()
    {
        // TRACE R-OT-0085
        // A number, hint mask or escape cut off by the end of the charstring, and an operator given operands its
        // argument format doesn't allow, make the glyph Malformed, never Empty or partly drawn (D-664). Each damaged
        // charstring draws a line first, so a lenient reader would report Drawn or Repaired, not Empty.
        byte[] line = Cs(0, 0, Rmoveto, 100, 0, Rlineto);
        byte[][] damaged =
        {
            Cs(line, (byte)28, (byte)1),                                  // 28 needs two more bytes
            Cs(line, (byte)247),                                          // 247 needs one more
            Cs(line, (byte)255, (byte)0, (byte)1),                        // 255 needs four more
            Cs(line, 10, 20, 30, 40, 50, Rrcurveto, Endchar),             // rrcurveto with 5 operands
            Cs(line, 10, 20, 30, (byte)5, Endchar),                       // rlineto with 3
            Cs(line, 1, 2, 3, 4, 5, 6, (byte)31, Endchar),                // hvcurveto with 6
            Cs(line, 1, 2, 3, 4, 5, 6, (byte)26, Endchar),                // vvcurveto with 6
            Cs(line, 1, 2, 3, 4, 5, 6, 7, (byte)24, Endchar),             // rcurveline with 7
            Cs(line, 1, 2, 3, 4, 5, 6, 7, (byte)25, Endchar),             // rlinecurve with 7
            Cs(line, 5, Rmoveto, Endchar),                                // rmoveto with 1 (width already taken)
            Cs(line, 1, 2, Endchar),                                      // endchar with 2
            Cs(line, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, (byte)12, (byte)35, Endchar), // flex with 12
            Cs(line, 1, (byte)12, (byte)10, (byte)5, Endchar),            // add with 1
            Cs(line, (byte)12),                                           // escape cut off
            Cs(0, 10, (byte)1, (byte)19),                                 // hstem, then a hint mask cut off
            Cs(0, 10, (byte)1, 0, 10, 20, (byte)1, 0, 0, Rmoveto, 10, 0, Rlineto, Endchar), // a second hstem with 3
        };
        byte[][] valid =
        {
            Cs(500, 0, 0, Rmoveto, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, Rrcurveto, Endchar), // width, two curves
            Cs(0, 0, Rmoveto, 1, 2, 3, 4, 5, (byte)31, Endchar),          // hvcurveto with 5
            Cs(0, 0, Rmoveto, 1, 2, 3, 4, 5, 6, 7, 8, (byte)24, Endchar), // rcurveline with 8
            Cs(0, 10, (byte)1, (byte)19, (byte)0x80, 0, 0, Rmoveto, 10, 0, (byte)5, Endchar), // hstem, hint mask
            Cs(0, 0, Rmoveto, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 50, (byte)12, (byte)35, Endchar), // flex with 13
        };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = new[] { Cs(Endchar) }.Concat(damaged).Concat(valid).ToArray() }), 1 + damaged.Length + valid.Length);
        for (int g = 1; g <= damaged.Length; g++)
        {
            Assert.True(Draw(f, g) == "Malformed", $"damaged charstring {g}: {Draw(f, g)}");
        }

        for (int g = damaged.Length + 1; g <= damaged.Length + valid.Length; g++)
        {
            Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(g, new RecordingSink()));
        }

        // A charstring with nothing to draw is still Empty, not Malformed.
        Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(0, new RecordingSink()));
    }

    [Fact]
    public void DamagedTrueTypeGlyphsAreMalformed()
    {
        byte[] decreasing = { 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 1, 0, 0, 1, 1, 1, 1 };
        byte[] truncatedFlags = { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9, 0, 0, 1, 1 };
        byte[] truncatedCoordinates = { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 1, 1, 0, 5 };
        byte[] hugeCount = { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFE, 0, 0, 1 };
        byte[] repeatPastCount = { 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0x09, 5, 0, 0, 0, 0 };
        byte[] shortHeader = { 0, 1, 0, 0 };
        byte[] missingComponent = Composite(new Component(ArgsAreXyValues, 200, 0, 0));
        byte[] cutComposite = Composite(new Component(ArgsAreXyValues, 8, 0, 0), new Component(ArgsAreXyValues, 8, 0, 0)).Take(20).ToArray();
        OpenTypeFont f = TrueType(decreasing, truncatedFlags, truncatedCoordinates, hugeCount, repeatPastCount, shortHeader,
            missingComponent, cutComposite, Simple(Square(0, 0, 10, 10)));

        for (int g = 0; g <= 7; g++)
        {
            RecordingSink sink = new RecordingSink();
            Assert.Equal(GlyphOutlineStatus.Malformed, f.DrawGlyph(g, sink));
            Assert.Empty(sink.Items); // all or nothing: the good first component of glyph 7 isn't given out
        }
    }

    [Fact]
    public void LocaPointingOutsideGlyfIsMalformed()
    {
        byte[] glyf = Simple(Square(0, 0, 10, 10));
        List<byte> loca = new List<byte>();
        FontBuilder.P32(loca, 0);
        FontBuilder.P32(loca, (uint)glyf.Length);
        FontBuilder.P32(loca, (uint)glyf.Length + 400); // glyph 1 runs past 'glyf'
        FontBuilder.P32(loca, 4);                       // glyph 2 ends before it starts
        OpenTypeFont f = OpenTypeFont.Load(FontBuilder.Basic(3, indexToLocFormat: 1).Table("glyf", glyf).Table("loca", loca.ToArray()).Build());
        Assert.Equal("M0,0 L10,0 L10,10 L0,10 Z", Draw(f, 0));
        Assert.Equal("Malformed", Draw(f, 1));
        Assert.Equal("Malformed", Draw(f, 2));
    }

    // ---- The API contract ----

    [Fact]
    public void GlyphIdsOutsideTheFontAreMalformedNotExceptions()
    {
        OpenTypeFont f = TrueType(Simple(Square(0, 0, 10, 10)));
        Assert.Equal(GlyphOutlineStatus.Malformed, f.DrawGlyph(-1, new RecordingSink()));
        Assert.Equal(GlyphOutlineStatus.Malformed, f.DrawGlyph(1, new RecordingSink()));
        Assert.Equal(GlyphOutlineStatus.Malformed, f.GetGlyphOutline(5, out IReadOnlyList<GlyphOutlineCommand> list));
        Assert.Empty(list);
        Assert.Equal(GlyphOutlineStatus.Malformed, f.TryGetOutlineBounds(int.MaxValue, out GlyphBounds b));
        Assert.Equal(default, b);
    }

    [Fact]
    public void ListFormMatchesTheSink()
    {
        OpenTypeFont f = TrueType(Simple(new[] { (0, 0, true), (100, 100, false), (200, 0, true) }));
        Assert.Equal(GlyphOutlineStatus.Drawn, f.GetGlyphOutline(0, out IReadOnlyList<GlyphOutlineCommand> list));
        Assert.Equal(
            new[]
            {
                new GlyphOutlineCommand(GlyphOutlineVerb.MoveTo, 0, 0, 0, 0, 0, 0),
                new GlyphOutlineCommand(GlyphOutlineVerb.QuadraticTo, 100, 100, 0, 0, 200, 0),
                new GlyphOutlineCommand(GlyphOutlineVerb.ClosePath, 0, 0, 0, 0, 0, 0),
            },
            list);
    }

    [Fact]
    public void NoOutlineTableOrAnInstanceIsNotSupported()
    {
        OpenTypeFont none = OpenTypeFont.Load(FontBuilder.Basic(2).Build());
        Assert.False(none.HasDrawableOutlines);
        Assert.Equal(GlyphOutlineStatus.NotSupported, none.DrawGlyph(0, new RecordingSink()));

        OpenTypeFont f = TrueType(Simple(Square(0, 0, 10, 10)));
        Assert.True(f.HasDrawableOutlines);
        GlyphOutlineOptions instance = new GlyphOutlineOptions { NormalizedCoordinates = new[] { 0.5f } };
        Assert.Equal(GlyphOutlineStatus.NotSupported, f.DrawGlyph(0, new RecordingSink(), instance));
    }

    [Fact]
    public void CallerErrorsThrow()
    {
        OpenTypeFont f = TrueType(Simple(Square(0, 0, 10, 10)));
        Assert.Throws<ArgumentNullException>(() => f.DrawGlyph(0, null!));
        using CancellationTokenSource cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => f.DrawGlyph(0, new RecordingSink(), null, cts.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => f.TryGetOutlineBounds(0, out _, null, cts.Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxComponents = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxCharStringOperations = -1 });
        Assert.Equal(8, GlyphOutlineOptions.Default.MaxCompositeDepth);
        Assert.Equal(256, GlyphOutlineOptions.Default.MaxComponents);
        Assert.Equal(10, GlyphOutlineOptions.Default.MaxSubroutineDepth);
        Assert.Equal(65_536, GlyphOutlineOptions.Default.MaxCharStringOperations);
        Assert.Null(GlyphOutlineOptions.Default.NormalizedCoordinates);
    }

    [Fact]
    public void StructSinkGetsTheSameOutlineWithoutBoxing()
    {
        OpenTypeFont f = TrueType(Simple(Square(0, 0, 100, 100), new[] { (0, 0, true), (50, 80, false), (100, 0, true) }));
        CountingSink counts = default;
        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(0, ref counts));
        Assert.Equal(2, counts.Moves);
        Assert.Equal(4, counts.Segments); // three lines and a curve; closes draw the rest
        Assert.Equal(2, counts.Closes);
    }

    [Fact]
    public void ASinkMayDrawAnotherGlyphFromInsideACallback()
    {
        OpenTypeFont f = TrueType(Simple(Square(0, 0, 10, 10)), Simple(Square(0, 0, 20, 20)));
        RecordingSink inner = new RecordingSink();
        ReentrantSink outer = new ReentrantSink(f, inner);
        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(0, outer));
        Assert.Equal("M0,0 L10,0 L10,10 L0,10 Z", outer.Inner.ToString());
        Assert.Equal("M0,0 L20,0 L20,20 L0,20 Z", inner.ToString());
    }

    private sealed class ReentrantSink : IGlyphOutlineSink
    {
        private readonly OpenTypeFont _font;
        private readonly RecordingSink _other;

        internal ReentrantSink(OpenTypeFont font, RecordingSink other)
        {
            _font = font;
            _other = other;
        }

        internal RecordingSink Inner { get; } = new RecordingSink();

        public void MoveTo(double x, double y)
        {
            _font.DrawGlyph(1, _other);
            Inner.MoveTo(x, y);
        }

        public void LineTo(double x, double y) => Inner.LineTo(x, y);

        public void QuadraticTo(double cx, double cy, double x, double y) => Inner.QuadraticTo(cx, cy, x, y);

        public void CubicTo(double c1x, double c1y, double c2x, double c2y, double x, double y) => Inner.CubicTo(c1x, c1y, c2x, c2y, x, y);

        public void ClosePath() => Inner.ClosePath();
    }

    [Fact]
    public void NothingIsAllocatedPerSegment()
    {
        // A contour of 2,000 alternating on- and off-curve points, and a CFF glyph of 40 curves.
        (int, int, bool)[] wave = Enumerable.Range(0, 2000).Select(i => (i * 10, i % 4 == 1 ? 50 : i % 4 == 3 ? -50 : 0, i % 2 == 0)).ToArray();
        OpenTypeFont tt = TrueType(Simple(wave));
        List<object> cs = new List<object> { 0, 0, Rmoveto };
        for (int i = 0; i < 40; i++)
        {
            cs.AddRange(new object[] { 10, 20, 10, -20, 10, 0, Rrcurveto });
        }

        cs.Add(Endchar);
        OpenTypeFont cff = CffFont(Cff1(new Cff1Spec { CharStrings = new[] { Cs(cs.ToArray()) } }), 1);

        foreach (OpenTypeFont f in new[] { tt, cff })
        {
            CountingSink warm = default;
            f.DrawGlyph(0, ref warm);
            f.DrawGlyph(0, ref warm);
            CountingSink sink = default;
            long before = GC.GetAllocatedBytesForCurrentThread();
            GlyphOutlineStatus status = f.DrawGlyph(0, ref sink);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(GlyphOutlineStatus.Drawn, status);
            Assert.True(sink.Segments >= 40);
            Assert.Equal(0, allocated);
        }
    }

    // ---- CFF ----

    [Fact]
    public void CffCommandsSubpathsAndBoundsAgreeWithTheBoundsReader()
    {
        byte[][] glyphs =
        {
            Cs(500, 100, -20, Rmoveto, 300, 0, 0, 720, -300, 0, Rlineto, Endchar),
            Cs(0, 0, Rmoveto, 0, 300, 300, 0, 0, -300, Rrcurveto, Endchar),
            // A moveto no segment follows is dropped; a new moveto closes the open contour.
            Cs(0, 0, Rmoveto, 10, 0, Rlineto, 50, 50, Rmoveto, 100, 100, Rmoveto, 10, 0, Rlineto, Endchar),
            Cs(250, Endchar),
            Cs(10, (byte)22, -107, Callsubr, Endchar), // hmoveto, then a local subroutine
        };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, LocalSubrs = new[] { Cs(200, (byte)6, 100, (byte)7, Return) } }), glyphs.Length);

        Assert.Equal("M100,-20 L400,-20 L400,700 L100,700 Z", Draw(f, 0));
        Assert.Equal("M0,0 C0,300,300,300,300,0 Z", Draw(f, 1));
        Assert.Equal("M0,0 L10,0 Z M160,150 L170,150 Z", Draw(f, 2));
        Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(3, new RecordingSink()));
        Assert.Equal("M10,0 L210,0 L210,100 Z", Draw(f, 4));
        for (int g = 0; g < glyphs.Length; g++)
        {
            GlyphOutlineStatus status = f.TryGetOutlineBounds(g, out GlyphBounds outline);
            Assert.Equal(f.TryGetGlyphBounds(g, out GlyphBounds header), status == GlyphOutlineStatus.Drawn);
            Assert.Equal(header, outline);
        }
    }

    private static readonly byte[] Triangle = Cs(0, 0, Rmoveto, 100, 0, -50, 100, Rlineto, Endchar);
    private static readonly byte[] Acute = Cs(0, 0, Rmoveto, 20, 0, 0, 20, Rlineto, Endchar);

    [Fact]
    public void SeacDrawsTheBaseAndTheAccentFromTheCharset()
    {
        // Glyph 1 is 'A' (SID 34), glyph 2 'acute' (SID 125); glyph 3: endchar with adx 40, ady 120, 'A' (65), acute (194).
        byte[][] glyphs = { Cs(Endchar), Triangle, Acute, Cs(600, 40, 120, 65, 194, Endchar), Cs(0, 0, 65, 66, Endchar), Cs(0, 0, 3, 194, Endchar) };
        byte[] format0 = { 0, 0, 34, 0, 125, 0, 1, 0, 2, 0, 3 };
        byte[] format1 = { 1, 0, 34, 0, 0, 125, 0, 0, 1, 2 };
        const string expected = "M0,0 L100,0 L50,100 Z M40,120 L60,120 L60,140 Z";
        foreach (byte[] charset in new[] { format0, format1 })
        {
            OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, Charset = charset }), glyphs.Length);
            Assert.Equal(expected, Draw(f, 3));
            Assert.Equal("Malformed", Draw(f, 4)); // 'B' isn't in the font
            Assert.Equal("Malformed", Draw(f, 5)); // code 3 has no Standard Encoding glyph
        }

        // A seac base that is itself a seac glyph.
        byte[][] nested = { Cs(Endchar), Cs(0, 0, 65, 194, Endchar), Acute, Cs(0, 0, 65, 194, Endchar) };
        OpenTypeFont n = CffFont(Cff1(new Cff1Spec { CharStrings = nested, Charset = format0 }), nested.Length);
        Assert.Equal("Malformed", Draw(n, 3));
    }

    [Fact]
    public void FontMatrixIsAppliedAndScaledToUnitsPerEm()
    {
        byte[][] glyphs = { Triangle };
        string Drawn(double[]? matrix, int upem) => Draw(CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, FontMatrix = matrix }), 1, upem), 0);

        Assert.Equal("M0,0 L100,0 L50,100 Z", Drawn(null, 1000));
        Assert.Equal("M0,0 L100,0 L50,100 Z", Drawn(new[] { 0.001, 0, 0, 0.001, 0, 0 }, 2048)); // 0.001: as stored
        Assert.Equal("M0,0 L100,0 L50,100 Z", Drawn(new[] { 0.00048828125, 0, 0, 0.00048828125, 0, 0 }, 2048)); // 1/upem
        Assert.Equal("M0,0 L200,0 L100,200 Z", Drawn(new[] { 0.002, 0, 0, 0.002, 0, 0 }, 1000));
        Assert.Equal("M0,0 L100,0 L100,100 Z", Drawn(new[] { 0.001, 0, 0.0005, 0.001, 0, 0 }, 1000)); // x' = x + y/2
        Assert.Equal("M10,0 L110,0 L60,100 Z", Drawn(new[] { 0.001, 0, 0, 0.001, 0.01, 0 }, 1000));
        Assert.Equal("Malformed", Drawn(new[] { 0.0, 0, 0, 0, 0, 0 }, 1000));
    }

    [Fact]
    public void CidFontsUseEachFontDictsSubroutinesAndMatrix()
    {
        byte[][] glyphs = { Cs(Endchar), Cs(-107, Callsubr, Endchar), Cs(-107, Callsubr, Endchar), Cs(0, 0, 65, 194, Endchar) };
        byte[][][] subrs = { new[] { Cs(0, 0, Rmoveto, 10, 0, Rlineto, Return) }, new[] { Cs(0, 0, Rmoveto, 0, 10, Rlineto, Return) } };
        byte[] select = { 0, 0, 0, 1, 0 };

        // Font DICT 1 has a matrix and the Top DICT none: the Font DICT's applies.
        OpenTypeFont a = CffFont(Cff1(new Cff1Spec
        {
            CharStrings = glyphs, FdSelect = select, FdSubrs = subrs, FdMatrices = new[] { null, new[] { 0.002, 0, 0, 0.002, 0, 0 } },
        }), glyphs.Length);
        Assert.Equal("M0,0 L10,0 Z", Draw(a, 1));
        Assert.Equal("M0,0 L0,20 Z", Draw(a, 2));
        Assert.Equal("Malformed", Draw(a, 3)); // seac isn't used in CID-keyed fonts

        // Both: the Font DICT's matrix, then the Top DICT's.
        OpenTypeFont b = CffFont(Cff1(new Cff1Spec
        {
            CharStrings = glyphs, FdSelect = select, FdSubrs = subrs, FontMatrix = new[] { 0.001, 0, 0, 0.001, 0, 0 },
            FdMatrices = new[] { null, new[] { 3.0, 0, 0, 3, 0, 0 } },
        }), glyphs.Length);
        Assert.Equal("M0,0 L10,0 Z", Draw(b, 1));
        Assert.Equal("M0,0 L0,30 Z", Draw(b, 2));
    }

    [Fact]
    public void HostileCharstringsGiveAStatus()
    {
        List<object> overflow = new List<object> { 0, 0, Rmoveto };
        overflow.AddRange(Enumerable.Repeat((object)1, 49));
        overflow.Add(Rlineto);
        overflow.Add(Endchar);
        byte[][] glyphs =
        {
            Cs(Endchar),
            Cs(overflow.ToArray()),                    // 1: 49 operands
            Cs(0, 0, Rmoveto, -107, Callsubr, Endchar), // 2: a subroutine that calls itself
            Cs(0, 0, Rmoveto, 5, Callsubr, Endchar),    // 3: no such subroutine
            Cs(0, 0, Rmoveto, 10, 10, (byte)2, Endchar), // 4: reserved operator 2
            Cs(0, 0, Rmoveto, 10, 10, Rlineto, 10, 10, Rlineto, 10, 10, Rlineto, Endchar),
        };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, LocalSubrs = new[] { Cs(-107, Callsubr, Return) } }), glyphs.Length);
        Assert.Equal("Malformed", Draw(f, 1));
        Assert.Equal("LimitExceeded", Draw(f, 2));
        Assert.Equal("Malformed", Draw(f, 3));
        Assert.Equal("Malformed", Draw(f, 4));
        Assert.Equal("LimitExceeded", Draw(f, 5, new GlyphOutlineOptions { MaxCharStringOperations = 8 }));
        Assert.StartsWith("M0,0", Draw(f, 5), StringComparison.Ordinal);
        Assert.Equal("LimitExceeded", Draw(f, 2, new GlyphOutlineOptions { MaxSubroutineDepth = 1 }));

        OpenTypeFont type1 = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, CharStringType = 1 }), glyphs.Length);
        Assert.Equal("NotSupported", Draw(type1, 1));
    }

    [Fact]
    public void CffRepairsAreDrawnAndReported()
    {
        byte[][] glyphs =
        {
            Cs(Endchar),
            Cs(0, 0, Rmoveto, 10, 0, Rlineto),                   // 1: no endchar
            Cs(0, 0, Rmoveto, 10, 0, Rlineto, Return),           // 2: returns instead of endchar
            Cs(10, 0, Rlineto, 0, 10, Rlineto, Endchar),         // 3: a segment before any moveto
            Cs(0, 0, Rmoveto, 10, 0, Rlineto, Endchar),          // 4: well formed
            Triangle,                                            // 5: 'A'
            Cs(0, 0, Rmoveto, 20, 0, 0, 20, Rlineto),            // 6: 'acute' without endchar
            Cs(600, 40, 120, 65, 194, Endchar),                  // 7: seac of 5 and 6
        };
        byte[] charset = { 0, 0, 1, 0, 2, 0, 3, 0, 4, 0, 34, 0, 125, 0, 7 };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, Charset = charset }), glyphs.Length);

        foreach ((int glyph, string expected) in new[] { (1, "M0,0 L10,0 Z"), (2, "M0,0 L10,0 Z"), (3, "M0,0 L10,0 L10,10 Z"),
            (7, "M0,0 L100,0 L50,100 Z M40,120 L60,120 L60,140 Z") })
        {
            RecordingSink sink = new RecordingSink();
            Assert.Equal(GlyphOutlineStatus.Repaired, f.DrawGlyph(glyph, sink));
            Assert.Equal(expected, sink.ToString());
            Assert.Equal(GlyphOutlineStatus.Repaired, f.GetGlyphOutline(glyph, out IReadOnlyList<GlyphOutlineCommand> list));
            Assert.NotEmpty(list);
            Assert.Equal(GlyphOutlineStatus.Repaired, f.TryGetOutlineBounds(glyph, out GlyphBounds b));
            Assert.NotEqual(default, b);
        }

        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(4, new RecordingSink()));
        Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(0, new RecordingSink()));

        // CFF2 charstrings end with their data: no repair.
        OpenTypeFont cff2 = Cff2Font(Cff2(new Cff2Spec { CharStrings = new[] { Cs(0, 0, Rmoveto, 10, 0, Rlineto) } }), 1);
        Assert.Equal(GlyphOutlineStatus.Drawn, cff2.DrawGlyph(0, new RecordingSink()));
    }

    [Fact]
    public void ACharstringCutOffBeforeItDrawsIsMalformed()
    {
        // TRACE R-OT-0087
        // A CFF charstring that runs out (or returns) without endchar before drawing anything is damage: Malformed,
        // never Empty (D-703, the Checker's L-1). One that drew something stays Repaired; one with endchar stays Empty.
        byte[][] glyphs =
        {
            Cs(Endchar),                                   // 0: empty, with endchar
            Cs(569),                                       // 1: only a width
            Cs(1139, 314, 1082, Rmoveto),                  // 2: a width and a moveto
            Cs(0, 0, Rmoveto),                             // 3: a moveto
            Cs(0, 0, Rmoveto, Return),                     // 4: returns at the top level
            Cs(),                                          // 5: no bytes at all
            Cs(500, Endchar),                              // 6: a width and endchar
            Cs(0, 0, Rmoveto, Endchar),                    // 7: a moveto and endchar
            Cs(0, 0, Rmoveto, 10, 0, Rlineto),             // 8: drew a line, then ran out
        };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs }), glyphs.Length);
        for (int g = 1; g <= 5; g++)
        {
            Assert.True(Draw(f, g) == "Malformed", $"cut-off charstring {g}: {Draw(f, g)}");
            Assert.Equal(GlyphOutlineStatus.Malformed, f.GetGlyphOutline(g, out IReadOnlyList<GlyphOutlineCommand> list));
            Assert.Empty(list);
            Assert.Equal(GlyphOutlineStatus.Malformed, f.TryGetOutlineBounds(g, out _));
        }

        foreach (int g in new[] { 0, 6, 7 })
        {
            Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(g, new RecordingSink()));
        }

        Assert.Equal(GlyphOutlineStatus.Repaired, f.DrawGlyph(8, new RecordingSink()));

        // CFF2 charstrings end with their data, so an empty one is a blank glyph.
        OpenTypeFont cff2 = Cff2Font(Cff2(new Cff2Spec { CharStrings = new[] { Cs(), Cs(0, 0, Rmoveto) } }), 2);
        Assert.Equal(GlyphOutlineStatus.Empty, cff2.DrawGlyph(0, new RecordingSink()));
        Assert.Equal(GlyphOutlineStatus.Empty, cff2.DrawGlyph(1, new RecordingSink()));
    }

    [Fact]
    public void DataAfterEndcharIsARepairOrDamage()
    {
        // TRACE R-OT-0089
        // endchar must be the last operator. Data after it, in the charstring or in a caller after the subroutine that
        // ended the glyph, is a repair when something was drawn (the outline up to endchar is kept), and damage when
        // nothing was (D-720, the Checker's O-1). endchar at the very end, here or in a subroutine, is as before; so is
        // a lone return after it in a subroutine, which ends the subroutine as Adobe's tools write it ("endchar
        // return"). In the glyph's own charstring a return is data (R-OT-0093, D-763, the Checker's W-1).
        byte[][] glyphs =
        {
            Cs(Endchar),                                            // 0: blank
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar, 5),         // 1: drew, then a number after endchar
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar, Endchar),   // 2: drew, then a second endchar
            Cs(Endchar, 0, 0, Rmoveto, 100, 0, Rlineto),            // 3: endchar first, the outline after it
            Cs(500, Endchar, 7),                                    // 4: a width and endchar, then a number
            Cs(-107, Callsubr, 5),                                  // 5: the subroutine ends the glyph; data after the call
            Cs(-106, Callsubr),                                     // 6: data after endchar inside the subroutine
            Cs(-107, Callsubr),                                     // 7: the subroutine ends the glyph; nothing after
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar),            // 8: drawn
            Cs(-105, Callsubr),                                     // 9: "endchar return" in the subroutine, as Adobe writes it
            Cs(-104, Callsubr),                                     // 10: through a subroutine that ends "callsubr return"
            Cs(-105, Callsubr, Return),                             // 11: a return after the call, in the glyph's own charstring
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar, Return),    // 12: "endchar return" in the glyph's own charstring
            Cs(Endchar, Return),                                    // 13: the same, with nothing drawn
        };
        byte[][] subrs =
        {
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar),
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar, 9),
            Cs(0, 0, Rmoveto, 100, 0, Rlineto, Endchar, Return),
            Cs(-105, Callsubr, Return),
        };
        OpenTypeFont f = CffFont(Cff1(new Cff1Spec { CharStrings = glyphs, LocalSubrs = subrs }), glyphs.Length);

        Assert.Equal(GlyphOutlineStatus.Empty, f.DrawGlyph(0, new RecordingSink()));
        foreach (int g in new[] { 1, 2, 5, 6, 11, 12 })
        {
            RecordingSink sink = new RecordingSink();
            Assert.True(f.DrawGlyph(g, sink) == GlyphOutlineStatus.Repaired, $"glyph {g}");
            Assert.Equal("M0,0 L100,0 Z", sink.ToString());
        }

        Assert.Equal("Malformed", Draw(f, 3));
        Assert.Equal("Malformed", Draw(f, 4));
        Assert.Equal("Malformed", Draw(f, 13));
        foreach (int g in new[] { 7, 8, 9, 10 })
        {
            Assert.True(Draw(f, g) == "M0,0 L100,0 Z", $"glyph {g}: {Draw(f, g)}");
        }

        // The outline's bounds are those of what came before endchar.
        Assert.Equal(GlyphOutlineStatus.Drawn, f.TryGetOutlineBounds(8, out GlyphBounds drawn));
        Assert.Equal(GlyphOutlineStatus.Repaired, f.TryGetOutlineBounds(1, out GlyphBounds repaired));
        Assert.Equal(drawn, repaired);
    }

    // ---- CFF2 ----

    [Fact]
    public void Cff2DrawsTheDefaultInstance()
    {
        byte[][] glyphs =
        {
            // blend with vsindex 0 (2 regions): 10 20 + four deltas → 10 20; vsindex 1 (1 region): 30 40 + two deltas.
            Cs(10, 20, 5, 6, 7, 8, 2, Blend, Rmoveto, 1, Vsindex, 30, 40, 9, 9, 2, Blend, Rlineto),
            Cs(0, 0, Rmoveto, -107, Callsubr), // a local subroutine ending with its data
            Cs(0, 0, Rmoveto, 0, 300, 300, 0, 0, -300, Rrcurveto),
            Cs(0, 0, Rmoveto, 10, 0, Rlineto, Endchar), // endchar isn't CFF2
            Cs(0, 0, Rmoveto, 10, 3, Blend, Rlineto),    // too few operands for the blend
            Cs(0, 0, Rmoveto, 7, Vsindex, 10, 0, 9, 9, 9, 9, 2, Blend, Rlineto), // no such ItemVariationData
        };
        OpenTypeFont f = Cff2Font(Cff2(new Cff2Spec { CharStrings = glyphs, RegionCounts = new[] { 2, 1 }, LocalSubrs = new[] { Cs(10, 0, Rlineto) } }), glyphs.Length);

        Assert.Equal(OutlineFormat.Cff2, f.OutlineFormat);
        Assert.True(f.HasDrawableOutlines);
        Assert.Equal("M10,20 L40,60 Z", Draw(f, 0));
        Assert.Equal("M0,0 L10,0 Z", Draw(f, 1));
        Assert.Equal("M0,0 C0,300,300,300,300,0 Z", Draw(f, 2));
        Assert.Equal(GlyphOutlineStatus.Drawn, f.TryGetOutlineBounds(2, out GlyphBounds b));
        Assert.Equal(new GlyphBounds(0, 0, 300, 225), b);
        Assert.False(f.TryGetGlyphBounds(2, out _)); // the header-box API still doesn't read CFF2
        Assert.Equal("Malformed", Draw(f, 3));
        Assert.Equal("Malformed", Draw(f, 4));
        Assert.Equal("Malformed", Draw(f, 5));
    }

    [Fact]
    public void Cff2PrivateVsIndexAndNoVariationStore()
    {
        byte[][] glyphs = { Cs(10, 20, 7, 7, 2, Blend, Rmoveto, 5, 0, Rlineto) };
        OpenTypeFont withVs = Cff2Font(Cff2(new Cff2Spec { CharStrings = glyphs, RegionCounts = new[] { 3, 1 }, PrivateVsIndex = 1 }), 1);
        Assert.Equal("M10,20 L15,20 Z", Draw(withVs, 0));

        // No store: k is 0, so blend keeps its n values and drops nothing.
        byte[][] plain = { Cs(10, 20, 2, Blend, Rmoveto, 5, 0, Rlineto) };
        OpenTypeFont noStore = Cff2Font(Cff2(new Cff2Spec { CharStrings = plain }), 1);
        Assert.Equal("M10,20 L15,20 Z", Draw(noStore, 0));

        OpenTypeFont scaled = Cff2Font(Cff2(new Cff2Spec { CharStrings = plain, FontMatrix = new[] { 0.00048828125, 0, 0, 0.00048828125, 0, 0 } }), 1, 2048);
        Assert.Equal("M10,20 L15,20 Z", Draw(scaled, 0));
    }

    // ---- Garbage never throws ----

    [Fact]
    public void GarbageOutlinesNeverThrow()
    {
        Random r = new Random(11);
        for (int i = 0; i < 400; i++)
        {
            byte[] junk = new byte[r.Next(0, 300)];
            r.NextBytes(junk);
            byte[] cff = (byte[])junk.Clone();
            if (cff.Length > 0)
            {
                cff[0] = (byte)(i % 2 == 0 ? 1 : 2);
            }

            byte[] good = Simple(Square(0, 0, 10, 10));
            byte[] mixed = good.Concat(junk).ToArray();
            if (mixed.Length > 0 && i % 3 == 0)
            {
                mixed[r.Next(mixed.Length)] ^= 0xFF;
            }

            OpenTypeFont[] fonts =
            {
                i % 2 == 0 ? CffFont(cff, 5) : Cff2Font(cff, 5),
                TrueType(junk, mixed, Composite(new Component(ArgsAreXyValues, r.Next(4), r.Next(-5, 5), 0), new Component(r.Next(0, 0x2000), r.Next(4), 1, 2))),
            };
            foreach (OpenTypeFont f in fonts)
            {
                for (int g = -1; g < 6; g++)
                {
                    _ = f.DrawGlyph(g, new RecordingSink());
                    _ = f.TryGetOutlineBounds(g, out _);
                }
            }
        }
    }

    // ---- Adversarial pass (D-556) ----

    [Fact]
    public void LimitOptionsHaveCeilings()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxCompositeDepth = 65 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxSubroutineDepth = 65 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxComponents = 65_536 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new GlyphOutlineOptions { MaxCharStringOperations = 10_000_001 });
        GlyphOutlineOptions most = new GlyphOutlineOptions
        {
            MaxCompositeDepth = 64, MaxSubroutineDepth = 64, MaxComponents = 65_535, MaxCharStringOperations = 10_000_000,
        };

        // At the ceilings, a 64-deep subroutine chain and a 60-deep composite chain finish with a status.
        OpenTypeFont cff = CffFont(Cff1(new Cff1Spec
        {
            CharStrings = new[] { Cs(0, 0, Rmoveto, -107, Callsubr, Endchar) },
            LocalSubrs = new[] { Cs(-107, Callsubr, Return) },
        }), 1);
        Assert.Equal("LimitExceeded", Draw(cff, 0, most));

        List<byte[]> chain = new List<byte[]> { Array.Empty<byte>() };
        for (int i = 1; i <= 70; i++)
        {
            chain.Add(Composite(new Component(ArgsAreXyValues, i + 1, 1, 0)));
        }

        chain.Add(Simple(Square(0, 0, 10, 10)));
        OpenTypeFont tt = TrueType(chain.ToArray());
        Assert.Equal("LimitExceeded", Draw(tt, 1, most)); // 70 deep
        Assert.Equal("M64,0 L74,0 L74,10 L64,10 Z", Draw(tt, 7, most)); // 64 deep
    }

    [Fact]
    public void AGlyphOfMoreThan65535PointsIsALimit()
    {
        // 65,535 points at (0, 0) from 526 bytes (repeated flags, no coordinate bytes), used once and then twice.
        List<byte> b = new List<byte>();
        FontBuilder.P16(b, 1);
        for (int k = 0; k < 4; k++)
        {
            FontBuilder.P16(b, 0);
        }

        FontBuilder.P16(b, 65_534);
        FontBuilder.P16(b, 0);
        for (int left = 65_535; left > 0; left -= 256)
        {
            b.Add(0x39);
            b.Add((byte)(Math.Min(left, 256) - 1));
        }

        OpenTypeFont f = TrueType(Array.Empty<byte>(), b.ToArray(),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0)),
            Composite(new Component(ArgsAreXyValues, 1, 0, 0), new Component(ArgsAreXyValues, 1, 0, 0)));
        CountingSink one = default;
        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(1, ref one));
        Assert.Equal(65_534, one.Segments);
        Assert.Equal(GlyphOutlineStatus.Drawn, f.DrawGlyph(2, new RecordingSink()));
        RecordingSink two = new RecordingSink();
        Assert.Equal(GlyphOutlineStatus.LimitExceeded, f.DrawGlyph(3, two));
        Assert.Empty(two.Items);
    }

    [Fact]
    public void ACoordinateThatIsNotFiniteIsMalformed()
    {
        // 100 multiplied by 100 two hundred times overflows to infinity; so does a FontMatrix of 1e306 scaled to 1000.
        List<object> parts = new List<object> { 0, 0, Rmoveto, 100 };
        for (int i = 0; i < 200; i++)
        {
            parts.Add(100);
            parts.Add(new byte[] { 12, 24 });
        }

        parts.Add(0);
        parts.Add(Rlineto);
        parts.Add(Endchar);
        OpenTypeFont mul = CffFont(Cff1(new Cff1Spec { CharStrings = new[] { Cs(parts.ToArray()) } }), 1);
        OpenTypeFont matrix = CffFont(Cff1(new Cff1Spec { CharStrings = new[] { Triangle }, FontMatrix = new[] { 1e306, 0, 0, 1e306, 0, 0 } }), 1);
        foreach (OpenTypeFont f in new[] { mul, matrix })
        {
            RecordingSink sink = new RecordingSink();
            Assert.Equal(GlyphOutlineStatus.Malformed, f.DrawGlyph(0, sink));
            Assert.Empty(sink.Items);
            Assert.Equal(GlyphOutlineStatus.Malformed, f.TryGetOutlineBounds(0, out _));
        }
    }

    [Fact]
    public void EverySingleByteChangeToACff2TableOrACompositeFontGivesAStatus()
    {
        byte[] cff2 = Cff2(new Cff2Spec
        {
            CharStrings = new[]
            {
                Cs(10, 20, 5, 6, 7, 8, 2, Blend, Rmoveto, 1, Vsindex, 30, 40, 9, 9, 2, Blend, Rlineto),
                Cs(0, 0, Rmoveto, -107, Callsubr),
            },
            RegionCounts = new[] { 2, 1 },
            PrivateVsIndex = 0,
            LocalSubrs = new[] { Cs(10, 0, Rlineto) },
        });
        byte[] tt = OpenTypeFont.Load(TrueTypeBytes(
            Array.Empty<byte>(),
            Simple(Square(0, 0, 100, 100)),
            Composite(new Component(ArgsAreXyValues, 1, 5, 5), new Component(0, 1, 2, 0, 0.5)),
            Composite(new Component(ArgsAreWords | ArgsAreXyValues, 2, 300, 0, 0, 1, -1, 0)))).GetTableData(Tag.Parse("glyf")).ToArray();

        int checkedFonts = 0;
        foreach (byte value in new byte[] { 0x00, 0x01, 0x7F, 0x80, 0xFF })
        {
            for (int i = 0; i < cff2.Length; i++)
            {
                byte[] m = (byte[])cff2.Clone();
                m[i] = value;
                Check(Cff2Font(m, 2));
            }

            for (int i = 0; i < tt.Length; i++)
            {
                byte[] m = (byte[])tt.Clone();
                m[i] = value;
                Check(TrueTypeFromGlyf(m, 4));
            }
        }

        Assert.True(checkedFonts > 1000);

        void Check(OpenTypeFont f)
        {
            checkedFonts++;
            for (int g = 0; g < f.GlyphCount; g++)
            {
                RecordingSink sink = new RecordingSink();
                GlyphOutlineStatus status = f.DrawGlyph(g, sink);
                Assert.Equal(status is GlyphOutlineStatus.Drawn or GlyphOutlineStatus.Repaired, sink.Items.Count > 0);
            }
        }
    }

    private static byte[] TrueTypeBytes(params byte[][] glyphs)
    {
        List<byte> glyf = new List<byte>();
        List<byte> loca = new List<byte>();
        foreach (byte[] g in glyphs)
        {
            FontBuilder.P32(loca, (uint)glyf.Count);
            glyf.AddRange(g);
            while (glyf.Count % 4 != 0)
            {
                glyf.Add(0);
            }
        }

        FontBuilder.P32(loca, (uint)glyf.Count);
        return FontBuilder.Basic(glyphs.Length, indexToLocFormat: 1).Table("glyf", glyf.ToArray()).Table("loca", loca.ToArray()).Build();
    }

    // The same 'glyf' bytes with a 'loca' that keeps each glyph where it was, so a changed byte stays in its glyph.
    private static OpenTypeFont TrueTypeFromGlyf(byte[] glyf, int glyphs)
    {
        OpenTypeFont original = OpenTypeFont.Load(TrueTypeBytes(
            Array.Empty<byte>(),
            Simple(Square(0, 0, 100, 100)),
            Composite(new Component(ArgsAreXyValues, 1, 5, 5), new Component(0, 1, 2, 0, 0.5)),
            Composite(new Component(ArgsAreWords | ArgsAreXyValues, 2, 300, 0, 0, 1, -1, 0))));
        byte[] loca = original.GetTableData(Tag.Parse("loca")).ToArray();
        return OpenTypeFont.Load(FontBuilder.Basic(glyphs, indexToLocFormat: 1).Table("glyf", glyf).Table("loca", loca).Build());
    }

    // ---- Every font in the repository ----

    // Glyphs whose own points don't match the box in their header: stale boxes in composites (Selawik's ellipsis has
    // dots out to x = 1371 under a box ending at 362) and stray points left in degenerate contours. Checked by hand.
    private static readonly Dictionary<string, int> HeaderBoxQuirks = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["LiberationMono-Bold.ttf"] = 15, ["LiberationMono-BoldItalic.ttf"] = 14, ["LiberationMono-Italic.ttf"] = 17,
        ["LiberationMono-Regular.ttf"] = 8, ["LiberationSans-Bold.ttf"] = 1, ["LiberationSans-BoldItalic.ttf"] = 1,
        ["LiberationSans-Italic.ttf"] = 1, ["LiberationSans-Regular.ttf"] = 1, ["LiberationSerif-Bold.ttf"] = 18,
        ["LiberationSerif-BoldItalic.ttf"] = 20, ["LiberationSerif-Italic.ttf"] = 14, ["LiberationSerif-Regular.ttf"] = 11,
        ["selawk.ttf"] = 2, ["selawkb.ttf"] = 2, ["selawkl.ttf"] = 2, ["selawksb.ttf"] = 2, ["selawksl.ttf"] = 2,
        ["DejaVuSerif.ttf"] = 176,
    };

    [Fact]
    public void EveryGlyphOfEveryRepositoryFontDraws()
    {
        string root = TraceLogCheck.FindRepositoryRoot();
        string[] required = { "src/Chuvadi.Fonts/Fonts", "src/Chuvadi.Fonts.Liberation/Fonts", "src/Chuvadi.Layout.Fonts/Fonts" };
        string[] optional = { "staging/tests/Chuvadi.Layout.Pdf.Tests/Fonts", "staging/samples/Chuvadi.Layout.ReferenceCorpus/Fonts" };
        List<string> files = new List<string>();
        foreach (string dir in required.Concat(optional.Where(d => Directory.Exists(Path.Combine(root, d)))))
        {
            files.AddRange(Directory.GetFiles(Path.Combine(root, dir)).Where(p => p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                || p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)));
        }

        Assert.True(files.Count >= 52, $"{files.Count} font files");
        int glyphs = 0;
        int cffGlyphs = 0;
        foreach (string file in files)
        {
            byte[] data = File.ReadAllBytes(file);
            int faces = file.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ? FontCollection.Load(data).Count : 1;
            for (int face = 0; face < faces; face++)
            {
                OpenTypeFont f = OpenTypeFont.Load(data, face);
                int quirks = 0;
                for (int g = 0; g < f.GlyphCount; g++)
                {
                    GlyphOutlineStatus status = f.GetGlyphOutline(g, out IReadOnlyList<GlyphOutlineCommand> outline);
                    Assert.True(status is GlyphOutlineStatus.Drawn or GlyphOutlineStatus.Empty, $"{Path.GetFileName(file)} glyph {g}: {status}");
                    Assert.Equal(status == GlyphOutlineStatus.Empty, outline.Count == 0);
                    Assert.Equal(status, f.TryGetOutlineBounds(g, out GlyphBounds exact));
                    glyphs++;
                    if (status != GlyphOutlineStatus.Drawn)
                    {
                        continue;
                    }

                    GlyphBounds points = PointBox(outline);
                    Assert.True(exact.XMin >= points.XMin && exact.YMin >= points.YMin && exact.XMax <= points.XMax && exact.YMax <= points.YMax,
                        $"{Path.GetFileName(file)} glyph {g}: {exact} outside {points}");
                    Assert.True(f.TryGetGlyphBounds(g, out GlyphBounds header), $"{Path.GetFileName(file)} glyph {g}: no header box");
                    if (f.OutlineFormat == OutlineFormat.Cff)
                    {
                        Assert.Equal(header, exact); // the same interpreter as the bounds reader
                        cffGlyphs++;
                    }
                    else if (points != header)
                    {
                        quirks++;
                    }
                }

                Assert.Equal(HeaderBoxQuirks.GetValueOrDefault(Path.GetFileName(file)), quirks);
            }
        }

        Assert.True(glyphs > 80_000, $"{glyphs} glyphs");
        if (files.Any(p => p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)))
        {
            Assert.True(cffGlyphs > 0);
        }
    }

    private static GlyphBounds PointBox(IReadOnlyList<GlyphOutlineCommand> outline)
    {
        double x0 = double.MaxValue;
        double y0 = double.MaxValue;
        double x1 = double.MinValue;
        double y1 = double.MinValue;
        foreach (GlyphOutlineCommand c in outline)
        {
            if (c.Verb == GlyphOutlineVerb.ClosePath)
            {
                continue;
            }

            Include(c.X, c.Y);
            if (c.Verb is GlyphOutlineVerb.QuadraticTo or GlyphOutlineVerb.CubicTo)
            {
                Include(c.X1, c.Y1);
            }

            if (c.Verb == GlyphOutlineVerb.CubicTo)
            {
                Include(c.X2, c.Y2);
            }
        }

        return new GlyphBounds((int)Math.Floor(x0), (int)Math.Floor(y0), (int)Math.Ceiling(x1), (int)Math.Ceiling(y1));

        void Include(double x, double y)
        {
            x0 = Math.Min(x0, x);
            y0 = Math.Min(y0, y);
            x1 = Math.Max(x1, x);
            y1 = Math.Max(y1, y);
        }
    }
}
