using System.Text;
using Chuvadi.Sheets.Model;
using static Chuvadi.Sheets.Legacy.Tests.TestFiles;

namespace Chuvadi.Sheets.Legacy.Tests;

/// <summary>
/// Chuvadi.Sheets.Legacy 0.1.0 (D-424, D-427): .xls (BIFF8) read-only, values never formulas. The oracle is the
/// fixture workbook saved by LibreOffice (and Excel, once Arun's files are in Fixtures/). All data is fictional (D-60).
/// </summary>
public class LegacyWorkbookTests
{
    private static Workbook Source() => Workbook.Load(FixturePath("sheets-fixture-source.xlsx"));

    // ---- Files saved by LibreOffice -----------------------------------------------------------------------------------

    [Fact]
    public void LibreOffice_saved_xls_has_every_value_of_the_source_workbook()
    {
        var xls = LegacyWorkbook.Load(FixturePath("libre-saved.xls"));
        SameValues(Source(), xls, sheetCount: 5, skipFormulaSheet: true);
    }

    [Fact]
    public void LibreOffice_saved_xls_shows_the_same_text_as_the_source()
    {
        var src = Source().Sheets[0];
        var xls = LegacyWorkbook.Load(FixturePath("libre-saved.xls")).Sheets[0];
        foreach (var c in src.PopulatedCells)
            Assert.Equal(c.DisplayText, xls.Cell(c.Row, c.Column).DisplayText);
        Assert.Equal("1,234.50", xls.Cell("B4").DisplayText);
        Assert.Equal("12.5%", xls.Cell("B8").DisplayText);
        Assert.Equal("₹250,000.00", xls.Cell("B9").DisplayText);
        Assert.Equal("15-03-2026", xls.Cell("B10").DisplayText);
    }

    [Fact]
    public void Formula_results_never_formulas()
    {
        var f = LegacyWorkbook.Load(FixturePath("libre-saved.xls")).Sheets[1];
        Assert.Equal(42.0, f.Cell("B4").Value);
        Assert.Equal("Total: 42", f.Cell("B5").Value);
        Assert.Equal(true, f.Cell("B6").Value);
        Assert.Equal("#DIV/0!", f.Cell("B7").Value);
        Assert.Equal("#N/A", f.Cell("B8").Value);
        Assert.Equal(new DateTime(2026, 11, 27), f.Cell("B9").Value);
        Assert.Equal(84.0, f.Cell("B10").Value);
        Assert.All(f.PopulatedCells, c => Assert.Null(c.Formula));
    }

    [Fact]
    public void Layout_merges_widths_heights_hidden_rows_and_sheets()
    {
        var wb = LegacyWorkbook.Load(FixturePath("libre-saved.xls"));
        Assert.Equal(new[] { "Values", "Formulas", "Layout", "Hidden sheet", "தரவு 2026" }, wb.Sheets.Select(s => s.Name));
        var l = wb.Sheets[2];
        Assert.Equal(new[] { "A1:C1", "A6:A8" }, l.MergeRanges);
        Assert.Equal(40.0, l.Rows[2].Height);
        Assert.True(l.Rows[2].CustomHeight);
        Assert.True(l.Rows[3].Hidden);
        Assert.Equal(40.0, l.Columns[2].Width, 1);
        Assert.Equal(28.0, wb.Sheets[0].Columns[1].Width, 1);
        Assert.Equal(SheetVisibility.Hidden, wb.Sheets[3].Visibility);
        Assert.Equal(1500.75, wb.Sheets[4].Cell("C2").Value);
        Assert.Empty(wb.LoadWarnings);
        Assert.False(wb.HasMacros);
    }

    [Fact]
    public void Saved_as_xlsx_the_values_carry_over()
    {
        var wb = LegacyWorkbook.Load(FixturePath("libre-saved.xls"));
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        var back = Workbook.Load(new MemoryStream(ms.ToArray()));
        SameValues(wb, back, sheetCount: 5, skipFormulaSheet: false);
        Assert.Equal("1,234.50", back.Sheets[0].Cell("B4").DisplayText);
    }

    [Theory]
    [InlineData("excel-saved.xls")]
    public void Excel_saved_xls_has_every_value_of_the_source_workbook(string name)
    {
        var path = FixturePath(name);
        if (!File.Exists(path)) return;   // Arun's Excel-saved file: added to Fixtures/ when it arrives
        SameValues(Source(), LegacyWorkbook.Load(path), sheetCount: 5, skipFormulaSheet: true);
    }

    [Fact]
    public void Excel_saved_password_xls_opens_with_its_password()
    {
        var path = FixturePath("excel-saved-password.xls");
        if (!File.Exists(path)) return;   // Arun's Excel-saved file (password Demo-2026): added to Fixtures/ when it arrives
        SameValues(Source(), LegacyWorkbook.Load(path, "Demo-2026"), sheetCount: 5, skipFormulaSheet: true);
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path));
    }

    // ---- Password-protected files (D-429) -----------------------------------------------------------------------------

    [Fact]
    public void LibreOffice_password_xls_opens_with_its_password_and_equals_the_plain_save()
    {
        // LibreOffice writes RC4 (MD5 key derivation, [MS-OFFCRYPTO] 2.3.6), the Office 97-2000 scheme.
        var plain = LegacyWorkbook.Load(FixturePath("libre-saved.xls"));
        var opened = LegacyWorkbook.Load(FixturePath("libre-saved-password.xls"), "Demo-2026");
        SameValues(Source(), opened, sheetCount: 5, skipFormulaSheet: true);
        for (int i = 0; i < plain.Sheets.Count; i++)
        {
            var p = plain.Sheets[i];
            var o = opened.Sheets[i];
            Assert.Equal(p.Name, o.Name);
            Assert.Equal(p.Visibility, o.Visibility);
            Assert.Equal(p.PopulatedCells.Count(), o.PopulatedCells.Count());
            foreach (var c in p.PopulatedCells)
            {
                Assert.Equal(c.Value, o.Cell(c.Row, c.Column).Value);
                Assert.Equal(c.DisplayText, o.Cell(c.Row, c.Column).DisplayText);
            }
            Assert.Equal(p.MergeRanges, o.MergeRanges);
        }
        // From a stream, too, with options.
        using var fs = File.OpenRead(FixturePath("libre-saved-password.xls"));
        Assert.Equal(5, LegacyWorkbook.Load(fs, "Demo-2026", new XlsxReaderOptions()).Sheets.Count);
    }

    [Fact]
    public void A_password_over_15_characters_opens_a_file_that_was_keyed_from_its_first_15()
    {
        // LibreOffice (like Word 97-2003) keys a long password from its first 15 characters. The file opens with the
        // password as typed, as it does in LibreOffice, and with those 15 characters.
        var path = FixturePath("libre-saved-password-long.xls");
        SameValues(Source(), LegacyWorkbook.Load(path, "Demo-2026-Long-Password-27"), sheetCount: 5, skipFormulaSheet: true);
        Assert.Equal(5, LegacyWorkbook.Load(path, "Demo-2026-Long-").Sheets.Count);
        Assert.Equal(5, LegacyWorkbook.Load(path, "Demo-2026-Long-and-anything-after").Sheets.Count);
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path, "Demo-2026-Long"));    // 14: too short
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path, "demo-2026-Long-Password-27"));
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path));
        // The full password is tried first: a file keyed from all of a long password opens too (CryptoAPI, test writer).
        var (stream, expected) = EncryptedWorkbook("A long passphrase, twenty-nine", 128);
        CheckEncryptedWorkbook(LegacyWorkbook.Load(new MemoryStream(Xls(stream)), "A long passphrase, twenty-nine", null), expected);
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(stream)), "A long passphra", null));
    }

    [Fact]
    public void A_missing_or_wrong_password_is_the_same_exception_as_for_xlsx()
    {
        var path = FixturePath("libre-saved-password.xls");
        Assert.Contains("password-protected", Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path)).Message);
        Assert.Contains("password-protected", Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path, "")).Message);
        Assert.Contains("wrong", Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path, "demo-2026")).Message);   // case counts
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(path, "Demo-2026 "));                                   // used exactly as given
        Assert.Throws<ArgumentException>(() => LegacyWorkbook.Load(path, new string('a', 256)));
        // A password for a file that isn't protected is ignored, as for .xlsx.
        Assert.Equal(5, LegacyWorkbook.Load(FixturePath("libre-saved.xls"), "anything").Sheets.Count);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(56)]
    [InlineData(128)]
    public void Rc4_CryptoApi_files_open_at_every_key_size(int bits)
    {
        var (stream, expected) = EncryptedWorkbook("Pässwörd ௧", bits);
        var wb = LegacyWorkbook.Load(new MemoryStream(Xls(stream)), "Pässwörd ௧", null);
        CheckEncryptedWorkbook(wb, expected);
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(stream)), "Password", null));
        // The test file really is encrypted: its text is not in the stream in the clear.
        Assert.Equal(-1, IndexOf(stream, Encoding.ASCII.GetBytes("Ward 7")));
        Assert.Equal(-1, IndexOf(stream, Encoding.Unicode.GetBytes("Second")));
    }

    [Fact]
    public void Excels_default_password_opens_without_asking_as_in_Excel()
    {
        // Excel encrypts some write-protected workbooks with the built-in password "VelvetSweatshop" and opens them
        // without asking ([MS-OFFCRYPTO] 2.3.6.2).
        var (stream, expected) = EncryptedWorkbook("VelvetSweatshop", 128);
        CheckEncryptedWorkbook(LegacyWorkbook.Load(new MemoryStream(Xls(stream))), expected);
        CheckEncryptedWorkbook(LegacyWorkbook.Load(new MemoryStream(Xls(stream)), "some other password", null), expected);
    }

    [Fact]
    public void Xor_obfuscation_and_unknown_or_damaged_headers_are_clear_errors()
    {
        var sheet = new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) };
        XlsFormatException Fails(byte[] filePass, string? password = "x")
            => Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(WorkbookStream(new[] { filePass }, sheet))), password, null));

        // XOR obfuscation (wEncryptionType 0, then the key and the verifier): named, with what to do.
        var xor = Fails(Rec(0x002F, U16(0), U16(0x1234), U16(0x5678)));
        Assert.True(xor.IsPasswordProtected);
        Assert.Contains("XOR", xor.Message);
        Assert.True(Fails(Rec(0x002F, U16(0), U16(0x1234), U16(0x5678)), password: null).IsPasswordProtected);
        // An unknown type, a truncated record, and damaged RC4 and CryptoAPI headers.
        Assert.Contains("unknown encryption type", Fails(Rec(0x002F, U16(2), U16(1), U16(1))).Message);
        Assert.True(Fails(Rec(0x002F, B(1))).IsPasswordProtected);
        Assert.True(Fails(Rec(0x002F, U16(1), U16(1), U16(1), new byte[10])).IsPasswordProtected);       // RC4, verifier cut short
        Assert.True(Fails(Rec(0x002F, U16(1), U16(4), U16(2), U32(4), U32(0x7FFFFFFF))).IsPasswordProtected); // CryptoAPI, header size past the record
        Assert.True(Fails(Rec(0x002F, U16(1), U16(9), U16(9), new byte[60])).IsPasswordProtected);       // an unknown version
    }

    [Fact]
    public void Fuzz_mutated_encrypted_copies_give_a_workbook_or_a_documented_exception()
    {
        var good = File.ReadAllBytes(FixturePath("libre-saved-password.xls"));
        var rnd = new Random(4290);
        for (int run = 0; run < 3_000; run++)
        {
            var b = (byte[])good.Clone();
            int n = rnd.Next(1, 6);
            for (int k = 0; k < n; k++) b[rnd.Next(1536, b.Length)] = (byte)rnd.Next(256);
            try { LegacyWorkbook.Load(new MemoryStream(b), "Demo-2026", null); }
            catch (XlsFormatException) { }
            catch (XlsLimitExceededException) { }
            catch (XlsxPasswordRequiredException) { }   // a changed verifier byte: the password no longer checks
        }
    }

    [Fact]
    public void Real_files_from_msoffcrypto_tool_when_present()
    {
        // msoffcrypto-tool's test inputs (third-party files, not committed): CHUVADI_MSOFFCRYPTO_INPUTS names its
        // tests folder, as the Internal tests read it (the family meaning since Docs' shared drop 3); the files are in
        // its inputs subfolder. rc4cryptoapi_password.xls was saved by Excel with RC4 CryptoAPI.
        var tests = Environment.GetEnvironmentVariable("CHUVADI_MSOFFCRYPTO_INPUTS");
        if (string.IsNullOrEmpty(tests) || !Directory.Exists(tests)) return;
        var dir = Path.Combine(tests, "inputs");
        var plain = LegacyWorkbook.Load(Path.Combine(dir, "plain.xls"));
        var enc = LegacyWorkbook.Load(Path.Combine(dir, "rc4cryptoapi_password.xls"), "Password1234_");
        Assert.Equal(plain.Sheets.Count, enc.Sheets.Count);
        for (int i = 0; i < plain.Sheets.Count; i++)
            foreach (var c in plain.Sheets[i].PopulatedCells)
                Assert.Equal(c.Value, enc.Sheets[i].Cell(c.Row, c.Column).Value);
        Assert.Throws<XlsxPasswordRequiredException>(() => LegacyWorkbook.Load(Path.Combine(dir, "rc4cryptoapi_password.xls")));
        Assert.Contains("XOR", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(Path.Combine(dir, "xor_password_123456789012345.xls"), "123456789012345")).Message);
    }

    /// <summary>
    /// A workbook encrypted with RC4 CryptoAPI by the test's own writer: shared strings, two sheets, and enough records
    /// that the key stream crosses many 1,024-byte blocks (so record bodies straddle block edges).
    /// </summary>
    private static (byte[] Stream, double[] Numbers) EncryptedWorkbook(string password, int bits)
    {
        var filePass = TestCrypto.CryptoApiFilePass(password, bits, out var keyForBlock);
        var sst = Rec(0x00FC, U32(3), U32(3), XlString("Ward 7", wide: false), XlString("தரவு", wide: true), XlString("Second", wide: true));
        var numbers = Enumerable.Range(0, 700).Select(i => i * 1.25 - 300).ToArray();
        var big = numbers.Select((v, i) => Number(1 + i, 0, v)).Prepend(LabelSst(0, 0, 0)).Append(LabelSst(0, 1, 1)).ToArray();
        var second = new[] { LabelSst(0, 0, 2), Rk(1, 0, RkInt(42)), BoolErr(2, 0, 1, error: false) };
        var stream = WorkbookStream(new[] { filePass, sst }, new[] { ("Big", (byte)0, (byte)0, big), ("Second", (byte)1, (byte)0, second) });
        return (TestCrypto.EncryptAfterFilePass(stream, keyForBlock), numbers);
    }

    private static void CheckEncryptedWorkbook(Workbook wb, double[] numbers)
    {
        Assert.Equal(new[] { "Big", "Second" }, wb.Sheets.Select(s => s.Name));
        var big = wb.Sheets[0];
        Assert.Equal("Ward 7", big.Cell("A1").Value);
        Assert.Equal("தரவு", big.Cell("B1").Value);
        for (int i = 0; i < numbers.Length; i++) Assert.Equal(numbers[i], big.Cell(2 + i, 1).Value);
        var second = wb.Sheets[1];
        Assert.Equal(SheetVisibility.Hidden, second.Visibility);
        Assert.Equal("Second", second.Cell("A1").Value);
        Assert.Equal(42d, second.Cell("A2").Value);
        Assert.Equal(true, second.Cell("A3").Value);
    }

    private static int IndexOf(byte[] hay, byte[] needle)
    {
        for (int i = 0; i + needle.Length <= hay.Length; i++)
            if (hay.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
    }

    // ---- Sniffing and the wrong kind of file --------------------------------------------------------------------------

    [Fact]
    public void IsLegacyWorkbook_tells_xls_from_everything_else()
    {
        Assert.True(LegacyWorkbook.IsLegacyWorkbook(FixturePath("libre-saved.xls")));
        Assert.True(LegacyWorkbook.IsLegacyWorkbook(FixturePath("libre-saved-password.xls")));
        Assert.False(LegacyWorkbook.IsLegacyWorkbook(FixturePath("sheets-fixture-source.xlsx")));
        Assert.False(LegacyWorkbook.IsLegacyWorkbook(new MemoryStream(Encoding.ASCII.GetBytes("plain text"))));
        Assert.False(LegacyWorkbook.IsLegacyWorkbook(new MemoryStream(Compound(("WordDocument", new byte[100])))));
        var damaged = File.ReadAllBytes(FixturePath("libre-saved.xls"));
        Array.Resize(ref damaged, 1000);
        Assert.False(LegacyWorkbook.IsLegacyWorkbook(new MemoryStream(damaged)));
        var ms = new MemoryStream(File.ReadAllBytes(FixturePath("libre-saved.xls"))) { Position = 0 };
        LegacyWorkbook.IsLegacyWorkbook(ms);
        Assert.Equal(0, ms.Position);
    }

    [Fact]
    public void The_wrong_kind_of_file_gets_a_message_naming_it()
    {
        Assert.Contains("Workbook.Load", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(FixturePath("sheets-fixture-source.xlsx"))).Message);
        Assert.Contains("not a compound file", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Encoding.ASCII.GetBytes("hello, not a workbook")))).Message);
        Assert.Contains("Word", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Compound(("WordDocument", new byte[100]))))).Message);
        Assert.Contains("PowerPoint", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Compound(("PowerPoint Document", new byte[100]))))).Message);
        Assert.Contains("BIFF5", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Compound(("Book", new byte[100]))))).Message);
        var enc = new Workbook();
        enc.AddSheet("S").Cell("A1").Value = 1;
        var ms = new MemoryStream();
        enc.SaveTo(ms, new EncryptionOptions { Password = "pw" });
        Assert.Contains("Workbook.Load(path, password)", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(ms.ToArray()))).Message);
        var biff5 = Rec(0x0809, U16(0x0500), U16(5), U16(0), U16(0));
        Assert.Contains("BIFF5", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(biff5)))).Message);
    }

    // ---- D-437: the password to modify (FILESHARING) ----------------------------------------------------------------

    [Fact]
    public void FileSharing_from_LibreOffice_is_kept_as_read_only_recommended()
    {
        // LibreOffice 24.2 writes FILESHARING with read-only recommended and its own name, and no password hash.
        var wb = LegacyWorkbook.Load(FixturePath("libre-saved-readonly.xls"));
        var wp = Assert.IsType<WriteProtection>(wb.WriteProtection);
        Assert.True(wp.ReadOnlyRecommended);
        Assert.False(wp.HasPassword);
        Assert.Equal("Calc", wp.UserName);
        Assert.Null(LegacyWorkbook.Load(FixturePath("libre-saved.xls")).WriteProtection);
    }

    [Fact]
    public void FileSharing_password_hash_checks_and_saves_as_reservationPassword()
    {
        var fileSharing = Rec(0x005B, U16(1), U16(0x83AF), XlString("Asha Menon", wide: false));
        var stream = WorkbookStream(new[] { fileSharing }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 7) }) });
        var wb = LegacyWorkbook.Load(new MemoryStream(Xls(stream)));
        var wp = Assert.IsType<WriteProtection>(wb.WriteProtection);
        Assert.True(wp.ReadOnlyRecommended);
        Assert.Equal("83AF", wp.ReservationPassword);
        Assert.Equal("Asha Menon", wp.UserName);
        Assert.True(wb.CheckWriteProtection("password"));
        Assert.False(wb.CheckWriteProtection("Password"));

        // Saved as .xlsx it is Excel's <fileSharing>, the 16-bit hash in reservationPassword, as Excel converts it.
        var ms = new MemoryStream();
        wb.SaveTo(ms);
        var back = Workbook.Load(new MemoryStream(ms.ToArray()));
        Assert.Equal("83AF", back.WriteProtection!.ReservationPassword);
        Assert.True(back.CheckWriteProtection("password"));

        // No hash and no name: only read-only recommended.
        var plain = WorkbookStream(new[] { Rec(0x005B, U16(0), U16(0), XlString("", wide: false)) }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 7) }) });
        var p = LegacyWorkbook.Load(new MemoryStream(Xls(plain))).WriteProtection!;
        Assert.False(p.ReadOnlyRecommended);
        Assert.False(p.HasPassword);
        Assert.Null(p.UserName);
    }

    // ---- Hand-built workbooks: the record types ----------------------------------------------------------------------

    [Fact]
    public void Record_types_numbers_rk_mulrk_labels_booleans_errors()
    {
        var mulrk = Rec(0x00BD, U16(2), U16(0), U16(0), U32(RkInt(5)), U16(0), U32(RkInt(-3)), U16(0), U32(0x3FF00000), U16(2));
        var stream = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[]
        {
            Number(0, 0, 0.1 + 0.2),
            Rk(0, 1, RkInt(123456)),
            Rk(0, 2, RkInt(1234) | 1),          // 12.34 (integer ÷ 100)
            Rk(0, 3, 0x3FF00001),             // 1.0 ÷ 100 = 0.01 (double ÷ 100)
            Label(1, 0, "wide ✓ தமிழ்", wide: true),
            Label(1, 1, "narrow café", wide: false),
            BoolErr(1, 2, 1, false),
            BoolErr(1, 3, 0x07, true),
            BoolErr(1, 4, 0x2A, true),
            mulrk,
        }) });
        var s = LegacyWorkbook.Load(new MemoryStream(Xls(stream))).Sheets[0];
        Assert.Equal(0.30000000000000004, s.Cell("A1").Value);
        Assert.Equal(123456.0, s.Cell("B1").Value);
        Assert.Equal(12.34, (double)s.Cell("C1").Value!, 12);
        Assert.Equal(0.01, (double)s.Cell("D1").Value!, 12);
        Assert.Equal("wide ✓ தமிழ்", s.Cell("A2").Value);
        Assert.Equal("narrow café", s.Cell("B2").Value);
        Assert.Equal(true, s.Cell("C2").Value);
        Assert.Equal("#DIV/0!", s.Cell("D2").Value);
        Assert.Equal("#N/A", s.Cell("E2").Value);
        Assert.Equal(5.0, s.Cell("A3").Value);
        Assert.Equal(-3.0, s.Cell("B3").Value);
        Assert.Equal(1.0, s.Cell("C3").Value);
    }

    [Fact]
    public void Shared_strings_split_across_continue_records_switch_between_8_and_16_bit()
    {
        // String 1: "ABCDEF" begins 8-bit, continues 16-bit; string 2 starts in the CONTINUE record.
        var sstHead = Rec(0x00FC, U32(2), U32(2), U16(6), B(0), Encoding.ASCII.GetBytes("ABC"));
        var cont = Rec(0x003C, B(1), Encoding.Unicode.GetBytes("DEF"), U16(2), B(1), Encoding.Unicode.GetBytes("த✓"));
        var stream = WorkbookStream(new[] { sstHead, cont }, new[] { ("S", (byte)0, (byte)0, new[] { LabelSst(0, 0, 0), LabelSst(0, 1, 1) }) });
        var s = LegacyWorkbook.Load(new MemoryStream(Xls(stream))).Sheets[0];
        Assert.Equal("ABCDEF", s.Cell("A1").Value);
        Assert.Equal("த✓", s.Cell("B1").Value);
    }

    [Fact]
    public void A_string_whose_characters_start_in_the_continue_record_reads_its_new_flags_byte()
    {
        var sstHead = Rec(0x00FC, U32(1), U32(1), U16(3), B(0));          // header only; characters follow
        var cont = Rec(0x003C, B(1), Encoding.Unicode.GetBytes("xyz"));    // a new flags byte: 16-bit
        var stream = WorkbookStream(new[] { sstHead, cont }, new[] { ("S", (byte)0, (byte)0, new[] { LabelSst(0, 0, 0) }) });
        Assert.Equal("xyz", LegacyWorkbook.Load(new MemoryStream(Xls(stream))).Sheets[0].Cell("A1").Value);
    }

    [Fact]
    public void Dates_follow_the_format_and_the_1904_date_system()
    {
        var format = Rec(0x041E, U16(164), XlString("dd/mm/yyyy", false));
        byte[] Xf(int fmt) => Rec(0x00E0, U16(0), U16(fmt), new byte[16]);
        var xfs = Enumerable.Range(0, 15).Select(_ => Xf(0)).Append(Xf(164)).Append(Xf(14)).ToArray();   // XF 15 custom date, 16 built-in 14
        var globals = new[] { format }.Concat(xfs).ToArray();
        var sheet = new[] { Number(0, 0, 45000, xf: 15), Number(0, 1, 45000, xf: 16), Number(0, 2, 45000, xf: 0) };
        var s1900 = LegacyWorkbook.Load(new MemoryStream(Xls(WorkbookStream(globals, new[] { ("S", (byte)0, (byte)0, sheet) })))).Sheets[0];
        Assert.Equal(new DateTime(2023, 3, 15), s1900.Cell("A1").Value);
        Assert.Equal("15/03/2023", s1900.Cell("A1").DisplayText);
        Assert.Equal(new DateTime(2023, 3, 15), s1900.Cell("B1").Value);
        Assert.Equal(45000.0, s1900.Cell("C1").Value);
        var g1904 = new[] { Rec(0x0022, U16(1)) }.Concat(globals).ToArray();
        var s1904 = LegacyWorkbook.Load(new MemoryStream(Xls(WorkbookStream(g1904, new[] { ("S", (byte)0, (byte)0, sheet) })))).Sheets[0];
        Assert.Equal(new DateTime(2027, 3, 16), s1904.Cell("A1").Value);
        var noDetect = LegacyWorkbook.Load(new MemoryStream(Xls(WorkbookStream(globals, new[] { ("S", (byte)0, (byte)0, sheet) }))), new XlsxReaderOptions { AutoDetectDates = false }).Sheets[0];
        Assert.Equal(45000.0, noDetect.Cell("A1").Value);
    }

    [Fact]
    public void Sheet_kinds_visibility_and_macros()
    {
        var stream = WorkbookStream(new byte[][] { }, new[]
        {
            ("Visible", (byte)0, (byte)0, new[] { Number(0, 0, 1) }),
            ("Very hidden", (byte)2, (byte)0, new[] { Number(0, 0, 2) }),
            ("Chart1", (byte)0, (byte)2, new byte[][] { }),
            ("Macro1", (byte)0, (byte)1, new byte[][] { }),
        });
        var wb = LegacyWorkbook.Load(new MemoryStream(Xls(stream)));
        Assert.Equal(new[] { "Visible", "Very hidden" }, wb.Sheets.Select(s => s.Name));
        Assert.Equal(SheetVisibility.VeryHidden, wb.Sheets[1].Visibility);
        Assert.True(wb.HasMacros);   // the Excel 4.0 macro sheet: flagged, never read or run
        var vba = LegacyWorkbook.Load(new MemoryStream(Xls(WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) }), vba: true)));
        Assert.True(vba.HasMacros);
    }

    [Fact]
    public void An_embedded_chart_substream_inside_a_sheet_is_skipped()
    {
        var stream = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[]
        {
            Number(0, 0, 1), Bof(0x20), Number(0, 1, 99), Eof(), Number(0, 2, 3),
        }) });
        var s = LegacyWorkbook.Load(new MemoryStream(Xls(stream))).Sheets[0];
        Assert.Equal(1.0, s.Cell("A1").Value);
        Assert.Null(s.FindCell("B1"));
        Assert.Equal(3.0, s.Cell("C1").Value);
    }

    // ---- Hostile workbooks ------------------------------------------------------------------------------------------

    [Fact]
    public void Damaged_records_are_XlsFormatException()
    {
        var good = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) });
        // A record longer than BIFF8 allows.
        Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(Bof(5).Concat(RawHeader(0x0085, 9000)).ToArray()))));
        // No EOF in the globals (the stream just stops: the rest is padding of zero-length records... then the end).
        Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(Bof(5).Concat(RawHeader(0x0022, 2)).ToArray()))));
        // A shared-string index that doesn't exist.
        var badSst = WorkbookStream(new[] { Rec(0x00FC, U32(1), U32(1), U16(1), B(0), B('a')) }, new[] { ("S", (byte)0, (byte)0, new[] { LabelSst(0, 0, 5) }) });
        Assert.Contains("shared string 5", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(badSst)))).Message);
        // A sheet offset outside the stream.
        var outside = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) }, (i, o) => 1_000_000);
        Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(outside))));
        // Two sheets with one name.
        var dup = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, new[] { Number(0, 0, 1) }), ("s", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) });
        Assert.Contains("Two sheets", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(dup)))).Message);
        Assert.NotNull(LegacyWorkbook.Load(new MemoryStream(Xls(good))));
    }

    [Fact]
    public void A_huge_shared_string_count_allocates_nothing()
    {
        var sst = Rec(0x00FC, U32(uint.MaxValue), U32(uint.MaxValue), U16(1), B(0), B('a'));
        var stream = WorkbookStream(new[] { sst }, new[] { ("S", (byte)0, (byte)0, new[] { LabelSst(0, 0, 0) }) });
        Assert.Equal("a", LegacyWorkbook.Load(new MemoryStream(Xls(stream))).Sheets[0].Cell("A1").Value);
    }

    [Fact]
    public void Many_sheets_pointing_at_one_substream_stop_quickly()
    {
        var big = Enumerable.Range(0, 200).Select(i => Number(i, 0, i)).ToArray();
        var sheets = Enumerable.Range(0, 60).Select(i => ($"S{i}", (byte)0, (byte)0, i == 0 ? big : new byte[][] { })).ToArray();
        int first = -1;
        var stream = WorkbookStream(new byte[][] { }, sheets, (i, o) => { if (i == 0) first = o; return first; });
        Assert.Contains("overlap", Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(stream)))).Message);
    }

    [Fact]
    public void Column_record_flood_is_refused()
    {
        var colinfo = Rec(0x007D, U16(0), U16(255), U16(2560), U16(0), U16(0), U16(0));
        var stream = WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, Enumerable.Repeat(colinfo, 1100).ToArray()) });
        Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(Xls(stream))));
    }

    [Fact]
    public void Limits_apply_and_ForTrustedInput_turns_them_off()
    {
        var cells = Enumerable.Range(0, 50).Select(i => Number(i, 0, i)).ToArray();
        var stream = Xls(WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, cells) }));
        var ex = Assert.Throws<XlsLimitExceededException>(() => LegacyWorkbook.Load(new MemoryStream(stream), new XlsxReaderOptions { MaxCells = 10 }));
        Assert.Equal("MaxCells", ex.LimitName);
        Assert.IsAssignableFrom<IOException>(ex);
        Assert.Equal("MaxRowsPerSheet", Assert.Throws<XlsLimitExceededException>(() => LegacyWorkbook.Load(new MemoryStream(stream), new XlsxReaderOptions { MaxRowsPerSheet = 20 })).LimitName);
        Assert.Equal("MaxTotalUncompressedBytes", Assert.Throws<XlsLimitExceededException>(() => LegacyWorkbook.Load(new MemoryStream(stream), new XlsxReaderOptions { MaxTotalUncompressedBytes = 2000 })).LimitName);
        Assert.Equal("MaxPartBytes", Assert.Throws<XlsLimitExceededException>(() => LegacyWorkbook.Load(new MemoryStream(stream), new XlsxReaderOptions { MaxPartBytes = 1000 })).LimitName);
        Assert.Equal(50, LegacyWorkbook.Load(new MemoryStream(stream), XlsxReaderOptions.ForTrustedInput()).Sheets[0].PopulatedCells.Count());
    }

    [Fact]
    public void Over_MaxCells_is_refused_before_cells_are_kept_and_the_count_takes_only_kept_cells()
    {
        // SEC-01 (D-436): 8,000 cells in MULRK records, MaxCells 4,000: refused by the pre-count, before the load keeps
        // any cell (it allocates a fraction of what loading 4,000 cells does). (The test's compound-file builder holds
        // up to 64 KB; the real check is the same at any size.)
        static byte[] MulRk(int row, int first, int count)
        {
            var parts = new List<byte[]> { U16(row), U16(first) };
            for (int i = 0; i < count; i++) { parts.Add(U16(0)); parts.Add(U32(RkInt(row * 100 + i))); }
            parts.Add(U16(first + count - 1));
            return Rec(0x00BD, parts.ToArray());
        }
        byte[] Book(int rows) => Xls(WorkbookStream(new byte[][] { },
            new[] { ("S", (byte)0, (byte)0, Enumerable.Range(0, rows).Select(r => MulRk(r, 0, 100)).ToArray()) }));
        var over = Book(80);
        var at = Book(40);
        var o = new XlsxReaderOptions { MaxCells = 4_000 };
        long before = GC.GetAllocatedBytesForCurrentThread();
        var ex = Assert.Throws<XlsLimitExceededException>(() => LegacyWorkbook.Load(new MemoryStream(over), null, o));
        long refused = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal("MaxCells", ex.LimitName);
        Assert.Equal(4_001, ex.Actual);
        Assert.Contains("counted before loading", ex.Message);
        Assert.Contains("XlsxReaderOptions.MaxCells exceeded (4,001 > 4,000)", ex.Message);
        Assert.Contains("ForTrustedInput()", ex.Message);
        before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(4_000, LegacyWorkbook.Load(new MemoryStream(at), null, o).Sheets[0].PopulatedCells.Count());
        long loaded = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(refused < loaded / 2, $"refused after {refused:N0} bytes; loading the cells takes {loaded:N0}");

        // Only cells the load keeps are counted: a string FORMULA without its STRING record, an empty-string result,
        // a cell beyond column XFD and the same position twice don't count, so a file at the limit still loads.
        static byte[] FormulaResult(int row, int col, int kind) => Rec(0x0006, U16(row), U16(col), U16(0),
            B(kind, 0, 0, 0, 0, 0, 0xFF, 0xFF), U16(0), U32(0), U16(0));
        var cells = new List<byte[]>();
        for (int r = 0; r < 10; r++)
        {
            cells.Add(Number(r, 0, r));
            cells.Add(FormulaResult(r, 1, 0));   // a string result whose STRING record never comes: not kept
            cells.Add(FormulaResult(r, 2, 3));   // an empty string: not kept
            cells.Add(Number(r, 16_384, 1));     // beyond XFD: not kept
            cells.Add(Number(r, 0, r + 0.5));    // the same position again: kept once
        }
        var mixed = Xls(WorkbookStream(new byte[][] { }, new[] { ("S", (byte)0, (byte)0, cells.ToArray()) }));
        Assert.Equal(10, LegacyWorkbook.Load(new MemoryStream(mixed), null, new XlsxReaderOptions { MaxCells = 10 }).Sheets[0].PopulatedCells.Count());
    }

    [Theory]
    [InlineData("a:b")]
    [InlineData("a/b")]
    [InlineData("a?b")]
    [InlineData("[a]")]
    [InlineData("'q'")]
    [InlineData("1234567890123456789012345678901x")]
    public void A_sheet_name_a_worksheet_cant_have_is_refused_at_load(string name)
    {
        // NEW-E (D-436): the names Chuvadi.Sheets' writer refuses, so a workbook that loads can be saved as xlsx.
        var stream = Xls(WorkbookStream(new byte[][] { }, new[] { (name, (byte)0, (byte)0, new[] { Number(0, 0, 1) }) }));
        var ex = Assert.Throws<XlsFormatException>(() => LegacyWorkbook.Load(new MemoryStream(stream)));
        Assert.Contains(name, ex.Message);
        var ok = Xls(WorkbookStream(new byte[][] { }, new[] { ("a'b (தரவு)", (byte)0, (byte)0, new[] { Number(0, 0, 1) }) }));
        LegacyWorkbook.Load(new MemoryStream(ok)).SaveTo(new MemoryStream());
    }

    [Fact]
    public void Cancellation_and_a_non_seekable_stream()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => LegacyWorkbook.Load(FixturePath("libre-saved.xls"), null, new XlsxReaderOptions { CancellationToken = cts.Token }));
        var wb = LegacyWorkbook.Load(new OneWay(new MemoryStream(File.ReadAllBytes(FixturePath("libre-saved.xls")))));
        Assert.Equal(5, wb.Sheets.Count);
    }

    [Fact]
    public void Fuzz_mutated_copies_give_a_workbook_or_a_documented_exception()
    {
        var good = File.ReadAllBytes(FixturePath("libre-saved.xls"));
        var rnd = new Random(2302);
        // 20,000 runs (a few seconds) by default; CHUVADI_FUZZ_SECONDS=n runs for n seconds instead, with no cap.
        bool timed = int.TryParse(Environment.GetEnvironmentVariable("CHUVADI_FUZZ_SECONDS"), out var s);
        var deadline = DateTime.UtcNow.AddSeconds(timed ? s : 60);
        int runs = 0;
        while (DateTime.UtcNow < deadline && (timed || runs < 20_000))
        {
            var b = (byte[])good.Clone();
            int n = rnd.Next(1, 10);
            for (int k = 0; k < n; k++)
            {
                // Mostly inside the Workbook stream (after the header and FAT), sometimes anywhere.
                int at = rnd.Next(4) == 0 ? rnd.Next(b.Length) : rnd.Next(1536, b.Length);
                b[at] = (byte)rnd.Next(256);
            }
            if (runs % 7 == 0) Array.Resize(ref b, rnd.Next(512, b.Length));
            try { LegacyWorkbook.Load(new MemoryStream(b)); }
            catch (XlsFormatException) { }
            catch (XlsLimitExceededException) { }
            runs++;
        }
        Assert.True(runs > 100);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------------

    private static uint RkInt(int integer) => (uint)(integer << 2) | 0x02;

    private static void SameValues(Workbook want, Workbook got, int sheetCount, bool skipFormulaSheet)
    {
        Assert.Equal(sheetCount, got.Sheets.Count);
        for (int i = 0; i < sheetCount; i++)
        {
            var w = want.Sheets[i];
            var g = got.Sheets[i];
            Assert.Equal(w.Name, g.Name);
            if (skipFormulaSheet && w.Name == "Formulas") continue;   // the source workbook holds no saved results
            foreach (var c in w.PopulatedCells.Where(c => c.Value is not null and not ""))   // an empty text cell is no data; LibreOffice drops them
                Assert.True(Equals(c.Value, g.FindCell(c.Row, c.Column)?.Value), $"{w.Name}!{c.Address}: {c.Value} vs {g.FindCell(c.Row, c.Column)?.Value}");
            Assert.All(g.PopulatedCells, c => Assert.Null(c.Formula));
        }
    }

    private sealed class OneWay : Stream
    {
        private readonly Stream _s;
        public OneWay(Stream s) { _s = s; }
        public override int Read(byte[] buffer, int offset, int count) => _s.Read(buffer, offset, count);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
