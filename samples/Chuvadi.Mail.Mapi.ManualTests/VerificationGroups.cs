using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Chuvadi.Mail.Mapi.ManualTests
{
    /// <summary>End-to-end checks through the public API only, on the fixture files.</summary>
    internal static class VerificationGroups
    {
        public static IEnumerable<Action> All() => new Action[]
        {
            MsgFixtureReadsEndToEnd,
            MsgFromSeekableStreamAndPath,
            TnefSpecSampleReadsAsTheSpecMaps,
            TnefSpecSampleRtfBodyDecompresses,
            SniffingTellsTheFormatsApart,
            DefaultLimitsAreOn,
            NotAMessageIsRefusedWithAFormatException,
            CancellationIsHonoured,
            DisposedMessageRefusesReads,
            SpecRtfExampleGivesItsHtml,
            WarningsChannelEndToEnd,
        };

        private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", name));

        private static void Check(bool condition, string what)
        {
            if (!condition) throw new Exception(what);
        }

        private static void MsgFixtureReadsEndToEnd()
        {
            using var m = MapiMessage.Open(Fixture("smoke.msg"));
            Check(m.Format == MapiFileFormat.Msg, "format");
            Check(m.Subject == "会議の件 / சுவடி", "subject");
            Check(m.From?.EmailAddress == "asha@example.org", "sender");
            Check(m.GetTextBody() == "Plain body.", "text body");
            Check(Encoding.ASCII.GetString(m.GetRtfBody()!) == "{\\rtf1\\ansi\\ansicpg1251\\fromhtml1 {\\*\\htmltag64 <p>}\\htmlrtf {\\b\\htmlrtf0 \\'cf\\'f0\\'e8\\'e2\\'e5\\'f2 \\u8364?\\htmlrtf }\\htmlrtf0 {\\*\\htmltag72 </p>}}", "rtf body");
            var html = m.GetHtmlFromRtf();
            Check(html is not null && html.CodePage == 65001 && Encoding.UTF8.GetString(html.Bytes.Span) == "<p>Привет €</p>", "html from rtf (UTF-8)");
            Check(m.GetTextFromRtf() is null, "not an rtf made from text");
            Check(m.Attachments.Count == 1 && m.Attachments[0].FileName == "note.txt", "attachment name");
            Check(Encoding.ASCII.GetString(m.Attachments[0].ReadAllBytes()) == "payload", "attachment data");
            Check(m.Attachments[0].FileNameWarnings == MapiFileNameWarnings.None, "warnings");
        }

        private static void MsgFromSeekableStreamAndPath()
        {
            byte[] file = Fixture("smoke.msg");
            using (var s = new MemoryStream(file))
            using (var m = MapiMessage.Open(s))
                Check(m.Attachments[0].DataLength == 7, "stream in place");
            string path = Path.Combine(Path.GetTempPath(), "chuvadi-mapi-manual-" + Guid.NewGuid().ToString("N") + ".msg");
            File.WriteAllBytes(path, file);
            try
            {
                using (var m = MapiMessage.Open(path))
                    Check(m.Subject!.StartsWith("会議", StringComparison.Ordinal), "path");
            }
            finally { File.Delete(path); }
        }

        private static void TnefSpecSampleReadsAsTheSpecMaps()
        {
            using var m = MapiMessage.Open(Fixture("spec-sample-legacy.tnef"));
            Check(m.Format == MapiFileFormat.Tnef, "format");
            Check(m.Subject == "Simple subject", "subject");
            Check(m.MessageClass == "IPM.Note", "class mapped per [MS-OXTNEF] 2.3.3.4");
            Check(m.SentTime == new DateTimeOffset(2004, 2, 17, 11, 25, 35, TimeSpan.Zero), "date sent");
            Check(m.TnefAttributes!.Count == 8, "attributes");
        }

        private static void TnefSpecSampleRtfBodyDecompresses()
        {
            using var m = MapiMessage.Open(Fixture("spec-sample-props38.tnef"));
            byte[] rtf = m.GetRtfBody()!;
            Check(rtf.Length == 0xAB && Encoding.ASCII.GetString(rtf).StartsWith("{\\rtf1", StringComparison.Ordinal), "rtf");
        }

        private static void SniffingTellsTheFormatsApart()
        {
            Check(MapiMessage.IsMsg(Fixture("smoke.msg")), "msg is msg");
            Check(!MapiMessage.IsTnef(Fixture("smoke.msg")), "msg is not tnef");
            Check(MapiMessage.IsTnef(Fixture("spec-sample-legacy.tnef")), "tnef is tnef");
            Check(!MapiMessage.IsMsg(Fixture("spec-sample-legacy.tnef")), "tnef is not msg");
        }

        private static void DefaultLimitsAreOn()
        {
            var o = new MapiReaderOptions();
            Check(o.MaxInputBytes == 100L * 1024 * 1024 && o.MaxNestingDepth == 8 && o.MaxAttachments == 1_000, "defaults");
            try
            {
                MapiMessage.Open(Fixture("smoke.msg"), new MapiReaderOptions { MaxInputBytes = 100 });
                throw new Exception("limit not applied");
            }
            catch (MapiLimitExceededException ex) when (ex.Limit == MapiLimit.InputBytes) { }
        }

        private static void NotAMessageIsRefusedWithAFormatException()
        {
            try
            {
                MapiMessage.Open(Encoding.ASCII.GetBytes("Subject: not a stored message\r\n\r\nbody"));
                throw new Exception("accepted");
            }
            catch (MapiFormatException) { }
        }

        private static void CancellationIsHonoured()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            try
            {
                MapiMessage.Open(Fixture("smoke.msg"), cancellationToken: cts.Token);
                throw new Exception("not cancelled");
            }
            catch (OperationCanceledException) { }
        }

        private static void DisposedMessageRefusesReads()
        {
            var m = MapiMessage.Open(Fixture("smoke.msg"));
            m.Dispose();
            try
            {
                m.GetTextBody();
                throw new Exception("read after dispose");
            }
            catch (ObjectDisposedException) { }
        }
    
        private static void SpecRtfExampleGivesItsHtml()
        {
            // [MS-OXRTFEX] 3.1: the spec's example RTF, stored as a compressed RTF body; the result is pinned in the unit
            // tests' expected file (reviewed against the spec's source HTML).
            using var m = MapiMessage.Open(Fixture("spec-oxrtfex-3.1.msg"));
            var html = m.GetHtmlFromRtf();
            Check(html is not null && html.CodePage == 65001, "html from rtf");
            Check(html!.Bytes.Span.SequenceEqual(Fixture("spec-oxrtfex-3.1.expected.html")), "matches the expected HTML");
        }

        private static void WarningsChannelEndToEnd()
        {
            // D-505: clean files report nothing; the header counts and the message's storage are exposed.
            foreach (string name in new[] { "smoke.msg", "spec-oxrtfex-3.1.msg" })
            {
                using var m = MapiMessage.Open(Fixture(name));
                Check(m.Warnings.Count == 0, name + ": no warnings");
                Check(m.StoredRecipientCount == (uint)m.Recipients.Count && m.StoredAttachmentCount == (uint)m.Attachments.Count, name + ": header counts");
                Check(m.NonZeroReservedCount == 0, name + ": reserved bytes all zero (D-518 count)");
                Check(m.GetStorageEntries()!.Any(e => e.Name == "__properties_version1.0"), name + ": storage listed");
                m.GetHtmlFromRtf(out var w);
                Check(w.Count == 0, name + ": RTF conversion reports nothing");
            }
            // The spec's TNEF sample: a stream with legacy attributes, read without loss.
            using var t = MapiMessage.Open(Fixture("spec-sample-legacy.tnef"));
            Check(t.GetStorageEntries() is null && t.StoredRecipientCount is null && t.NonZeroReservedCount is null, "TNEF has no storage, header counts or reserved count");
            Check(t.Warnings.All(x => x.Code != MapiWarningCode.LegacyValueUnreadable), "TNEF legacy values read");
        }
}
}
