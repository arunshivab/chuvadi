using System.Diagnostics;
using System.Text;
using Chuvadi.Internal.Rtf;

namespace Chuvadi.Internal.Tests;

public class RtfTokenizerTests
{
    private static byte[] B(string s) => Encoding.Latin1.GetBytes(s);

    private static List<string> Tokens(string rtf, RtfLimits? limits = null, bool stop = true)
    {
        var t = new RtfTokenizer(B(rtf), limits) { StopAfterOutermostGroup = stop };
        var list = new List<string>();
        while (t.Read())
        {
            list.Add(t.Kind switch
            {
                RtfTokenKind.GroupStart => "{" + t.Depth,
                RtfTokenKind.GroupEnd => "}" + t.Depth,
                RtfTokenKind.ControlWord => "\\" + t.Name + (t.HasParameter ? t.Parameter.ToString() : ""),
                RtfTokenKind.ControlSymbol => "sym:" + (t.Symbol == '\n' ? "LF" : t.Symbol.ToString()),
                RtfTokenKind.HexByte => "hex:" + t.HexValue.ToString("x2"),
                RtfTokenKind.Text => "text:" + Encoding.Latin1.GetString(t.Data.Span),
                RtfTokenKind.Binary => "bin:" + Encoding.Latin1.GetString(t.Data.Span),
                _ => "?",
            });
        }
        Assert.Equal(RtfTokenKind.EndOfInput, t.Kind);
        Assert.False(t.Read());
        return list;
    }

    [Fact]
    public void SimpleDocument()
    {
        var t = Tokens("{\\rtf1\\ansi\\ansicpg1252{\\fonttbl{\\f0\\fswiss Arial;}}\\f0\\fs24 Hello \\b bold\\b0  world\\par\r\n}");
        Assert.Equal(new[]
        {
            "{1", "\\rtf1", "\\ansi", "\\ansicpg1252", "{2", "\\fonttbl", "{3", "\\f0", "\\fswiss", "text:Arial;", "}2", "}1",
            "\\f0", "\\fs24", "text:Hello ", "\\b", "text:bold", "\\b0", "text: world", "\\par", "}0",
        }, t);
    }

    [Fact]
    public void ParametersAndDelimiters()
    {
        Assert.Equal(new[] { "{1", "\\li-720", "text:x", "\\u8364", "text:?", "\\b0", "text:abc", "\\fs24", "text:-5", "}0" },
            Tokens("{\\li-720 x\\u8364?\\b0abc\\fs24-5}"));
        Assert.Equal(new[] { "{1", "\\u-4064", "text:?", "\\x", "text:- y", "}0" }, Tokens("{\\u-4064 ?\\x- y}"));
        Assert.Equal(new[] { "{1", "\\Upper", "\\par", "}0" }, Tokens("{\\Upper\\par}"));
        var tk = new RtfTokenizer(B("{\\Par}"));
        tk.Read(); tk.Read();
        Assert.True(tk.Is("Par"));
        Assert.False(tk.Is("par"));
        Assert.Equal(1, tk.Offset);
    }

    [Fact]
    public void ControlSymbolsAndHex()
    {
        Assert.Equal(new[] { "{1", "sym:~", "sym:-", "sym:_", "sym:*", "sym:{", "sym:}", "sym:\\", "sym:LF", "sym:LF", "hex:e9", "hex:FF".ToLowerInvariant(), "text:z", "}0" },
            Tokens("{\\~\\-\\_\\*\\{\\}\\\\\\\r\\\n\\'e9\\'FFz}"));
    }

    [Fact]
    public void TextRunsSkipCrAndLf()
    {
        Assert.Equal(new[] { "{1", "text:ab", "text:cd", "}0" }, Tokens("{ab\r\ncd}"));
        Assert.Equal(new[] { "{1", "text:  two  spaces ", "}0" }, Tokens("{  two  spaces }")); // spaces kept exactly
    }

    [Fact]
    public void BinaryDataIsSteppedOverByLength()
    {
        Assert.Equal(new[] { "{1", "{2", "\\pict", "bin:{}}\\x", "}1", "text:after", "}0" }, Tokens("{{\\pict\\bin5 {}}\\x}after}"));
        Assert.Equal(new[] { "{1", "bin:", "text:abc", "}0" }, Tokens("{\\bin abc}"));
        Assert.Equal(new[] { "{1", "bin:", "text:abc", "}0" }, Tokens("{\\bin0 abc}"));
        Assert.Equal(RtfError.InvalidBinary, Assert.Throws<RtfFormatException>(() => Tokens("{\\bin-1 x}")).Error);
        Assert.Equal(RtfError.InvalidBinary, Assert.Throws<RtfFormatException>(() => Tokens("{\\bin9 abc}")).Error);
        var ex = Assert.Throws<RtfLimitExceededException>(() => Tokens("{\\bin5 abcde}", new RtfLimits { MaxBinaryBytes = 4 }));
        Assert.Equal(RtfLimit.BinaryBytes, ex.Limit);
        Assert.Equal(5, ex.Actual);
    }

    [Fact]
    public void BadEscapes()
    {
        Assert.Equal(RtfError.InvalidHexEscape, Assert.Throws<RtfFormatException>(() => Tokens("{\\'zz}")).Error);
        Assert.Equal(RtfError.InvalidHexEscape, Assert.Throws<RtfFormatException>(() => Tokens("{\\'e")).Error);
        Assert.Equal(RtfError.InvalidHexEscape, Assert.Throws<RtfFormatException>(() => Tokens("{\\'")).Error);
        Tokens("{\\" + new string('a', 32) + "}");
        Assert.Equal(RtfError.ControlWordTooLong, Assert.Throws<RtfFormatException>(() => Tokens("{\\" + new string('a', 33) + "}")).Error);
        Tokens("{\\x1234567890}".Replace("1234567890", "2147483647"));
        Tokens("{\\x-2147483648}");
        Assert.Equal(RtfError.InvalidParameter, Assert.Throws<RtfFormatException>(() => Tokens("{\\x2147483648}")).Error);
        Assert.Equal(RtfError.InvalidParameter, Assert.Throws<RtfFormatException>(() => Tokens("{\\x12345678901}")).Error);
        var e = Assert.Throws<RtfFormatException>(() => Tokens("{ab\\'q1}"));
        Assert.Equal(3, e.Offset);
    }

    [Fact]
    public void GroupsBalanceAndTrailingBytes()
    {
        Assert.Equal(RtfError.UnbalancedGroupEnd, Assert.Throws<RtfFormatException>(() => Tokens("}")).Error);
        Assert.Equal(RtfError.UnbalancedGroupEnd, Assert.Throws<RtfFormatException>(() => Tokens("{}}", stop: false)).Error);

        var t = new RtfTokenizer(B("{\\rtf1 x}garbage{"));
        while (t.Read()) { }
        Assert.True(t.HasTrailingBytes);
        Assert.False(t.EndedInsideGroup);

        t = new RtfTokenizer(B("{\\rtf1 x}\r\n\0\0"));
        while (t.Read()) { }
        Assert.False(t.HasTrailingBytes);

        Assert.Equal(new[] { "{1", "}0", "{1", "}0" }, Tokens("{}{}", stop: false));

        t = new RtfTokenizer(B("{\\rtf1 {open"));
        while (t.Read()) { }
        Assert.True(t.EndedInsideGroup);
        Assert.Equal(2, t.Depth);

        t = new RtfTokenizer(B("{x\\"));
        while (t.Read()) if (t.Kind == RtfTokenKind.ControlSymbol) Assert.Equal('\0', t.Symbol);
    }

    [Fact]
    public void SkipGroupSkipsADestination()
    {
        var t = new RtfTokenizer(B("{\\rtf1{\\*\\generator {nested} Word;}{\\pict\\bin3 }}}}tail}"));
        var seen = new List<string>();
        while (t.Read())
        {
            if (t.Kind == RtfTokenKind.ControlSymbol && t.Symbol == '*') { t.SkipGroup(); seen.Add("skipped*@" + t.Depth); continue; }
            if (t.Kind == RtfTokenKind.ControlWord && t.Is("pict")) { t.SkipGroup(); seen.Add("skippedpict@" + t.Depth); continue; }
            if (t.Kind == RtfTokenKind.Text) seen.Add(Encoding.Latin1.GetString(t.Data.Span));
        }
        Assert.Equal(new[] { "skipped*@1", "skippedpict@1", "tail" }, seen);
        Assert.Throws<InvalidOperationException>(() => new RtfTokenizer(B("x")).SkipGroup());
    }

    [Fact]
    public void Limits()
    {
        var deep = new string('{', 300) + new string('}', 300);
        var ex = Assert.Throws<RtfLimitExceededException>(() => Tokens(deep));
        Assert.Equal(RtfLimit.GroupDepth, ex.Limit);
        Assert.Equal(257, ex.Actual);
        Tokens(deep, new RtfLimits { MaxGroupDepth = 300 });

        ex = Assert.Throws<RtfLimitExceededException>(() => Tokens("{\\a\\b\\c\\d}", new RtfLimits { MaxTokens = 4 }));
        Assert.Equal(RtfLimit.Tokens, ex.Limit);
        Tokens("{\\a\\b\\c\\d}", new RtfLimits { MaxTokens = 6 });

        ex = Assert.Throws<RtfLimitExceededException>(() => new RtfTokenizer(new byte[100], new RtfLimits { MaxInputBytes = 99 }));
        Assert.Equal(RtfLimit.InputBytes, ex.Limit);

        var d = new RtfLimits();
        Assert.Equal(64L * 1024 * 1024, d.MaxInputBytes);
        Assert.Equal(256, d.MaxGroupDepth);
        Assert.Equal(16L * 1024 * 1024, d.MaxTokens);
        Assert.Equal(16L * 1024 * 1024, d.MaxBinaryBytes);
        var tr = RtfLimits.ForTrustedInput();
        Assert.Null(tr.MaxInputBytes);
        Assert.Equal(1024, tr.MaxGroupDepth);
        Assert.Null(tr.MaxTokens);
        Assert.Null(tr.MaxBinaryBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RtfTokenizer(B("{}"), new RtfLimits { MaxGroupDepth = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RtfTokenizer(B("{}"), new RtfLimits { MaxTokens = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RtfTokenizer(B("{}"), new RtfLimits { MaxBinaryBytes = -1 }));
    }

    [Fact]
    public void MillionDeepGroupsNeedNoRecursion()
    {
        var bytes = new byte[2_000_000];
        bytes.AsSpan(0, 1_000_000).Fill((byte)'{');
        bytes.AsSpan(1_000_000).Fill((byte)'}');
        Exception? caught = null;
        var th = new Thread(() =>
        {
            try
            {
                var t = new RtfTokenizer(bytes, new RtfLimits { MaxGroupDepth = null });
                int max = 0;
                while (t.Read()) max = Math.Max(max, t.Depth);
                Assert.Equal(1_000_000, max);
            }
            catch (Exception ex) { caught = ex; }
        }, 256 * 1024);
        th.Start();
        th.Join();
        Assert.Null(caught);
    }

    [Fact]
    public void Cancellation()
    {
        var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new RtfTokenizer(B("{}"), null, cts.Token));

        var cts2 = new CancellationTokenSource();
        var big = B("{" + string.Concat(Enumerable.Repeat("\\par ", 10_000)) + "}");
        var t = new RtfTokenizer(big, null, cts2.Token);
        for (int i = 0; i < 10; i++) t.Read();
        cts2.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => { while (t.Read()) { } });
    }

    [Fact]
    public void Sniff()
    {
        Assert.True(RtfTokenizer.IsRtf(B("{\\rtf1\\ansi")));
        Assert.False(RtfTokenizer.IsRtf(B("{\\rt")));
        Assert.False(RtfTokenizer.IsRtf(B(" {\\rtf1")));
    }

    [Fact]
    public void CharsetTable()
    {
        Assert.Equal(1252, RtfCharsets.ToCodePage(0));
        Assert.Null(RtfCharsets.ToCodePage(1));
        Assert.Null(RtfCharsets.ToCodePage(2));
        Assert.Equal(932, RtfCharsets.ToCodePage(128));
        Assert.Equal(1251, RtfCharsets.ToCodePage(204));
        Assert.Equal(1250, RtfCharsets.ToCodePage(238));
        Assert.Equal(850, RtfCharsets.ToCodePage(255));
        Assert.Equal(10000, RtfCharsets.ToCodePage(77));
        Assert.Null(RtfCharsets.ToCodePage(999));
        Assert.Equal(437, RtfCharsets.FromCharacterSetWord("pc"));
        Assert.Null(RtfCharsets.FromCharacterSetWord("rtf"));
    }

    // ---- Fuzzing ----------------------------------------------------------------------------

    private const string Seed =
        "{\\rtf1\\ansi\\ansicpg1252\\deff0{\\fonttbl{\\f0\\fnil\\fcharset0 Calibri;}{\\f1\\fcharset128 MS Mincho;}}" +
        "{\\colortbl ;\\red255\\green0\\blue0;}{\\*\\generator Riched20 10.0.19041}\\viewkind4\\uc1 " +
        "\\pard\\sa200\\sl276\\slmult1\\f0\\fs22\\lang9 Hello \\b bold\\b0 , caf\\'e9 \\u8364? \\cf1 red\\cf0\\par" +
        "{\\pict\\pngblip\\picw10\\pich10 89504e47}{\\object\\objemb{\\*\\objdata \\bin4 {}\\}}}" +
        "\\trowd\\cellx1000\\cellx2000 a\\cell b\\cell\\row\\par}";

    [Fact]
    public void MutatedInputOnlyRaisesFormatErrors()
    {
        int seconds = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s) ? Math.Max(1, s / 4) : 5;
        var seed = B(Seed);
        var alphabet = B("{}\\'0123456789-abinpar *\r\n\0\xff");
        var sw = Stopwatch.StartNew();
        int start = Environment.TickCount;
        long cases = 0;
        // wall-clock: fuzz time budget
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            int caseSeed = start + (int)cases++;
            var rnd = new Random(caseSeed);
            var b = new List<byte>(seed);
            for (int k = rnd.Next(1, 8); k > 0; k--)
            {
                int pos = rnd.Next(b.Count + 1);
                switch (rnd.Next(4))
                {
                    case 0: if (b.Count > 0 && pos < b.Count) b[pos] = alphabet[rnd.Next(alphabet.Length)]; break;
                    case 1: b.Insert(pos, alphabet[rnd.Next(alphabet.Length)]); break;
                    case 2: if (pos < b.Count) b.RemoveAt(pos); break;
                    default: b.InsertRange(pos, B("\\bin" + rnd.Next(-3, 40) + " ")); break;
                }
            }
            var input = b.ToArray();
            try
            {
                foreach (bool stop in new[] { true, false })
                {
                    var t = new RtfTokenizer(input) { StopAfterOutermostGroup = stop };
                    long n = 0;
                    while (t.Read())
                    {
                        n++;
                        Assert.True(t.Depth >= 0);
                        if (t.Kind == RtfTokenKind.ControlWord) Assert.InRange(t.Name.Length, 1, 32);
                        if (t.Kind == RtfTokenKind.GroupStart && rnd.Next(20) == 0 && t.Depth > 0) t.SkipGroup();
                    }
                    Assert.True(n <= input.Length + 1);
                }
            }
            catch (RtfFormatException)
            {
            }
            catch (Exception ex)
            {
                Assert.Fail("Seed " + caseSeed + ": " + ex);
            }
        }
        Assert.True(cases > 1000);
    }
}
