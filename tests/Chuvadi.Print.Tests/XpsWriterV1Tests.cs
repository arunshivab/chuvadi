using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Chuvadi.Print.Windows;

namespace Chuvadi.Print.Tests
{
    /// <summary>1.0.0, G2 (a cluster of several glyphs stays searchable) and G3 (one face of a font collection).</summary>
    public partial class XpsWriterTests
    {
        private static string RepoFile(string relative)
        {
            string? dir = AppContext.BaseDirectory;
            while (dir is not null && !File.Exists(Path.Combine(dir, "Chuvadi.slnx"))) dir = Path.GetDirectoryName(dir);
            return Path.Combine(dir ?? throw new InvalidOperationException("Repository root not found."), relative);
        }

        private static byte[] Liberation(string name) => File.ReadAllBytes(RepoFile("src/Chuvadi.Fonts.Liberation/Fonts/" + name));

        /// <summary>A font collection (ttcf 1.0) of the given single fonts, each face's tables copied after the directories.</summary>
        internal static byte[] MakeCollection(params byte[][] fonts)
        {
            int header = 12 + fonts.Length * 4;
            int dirs = 0;
            foreach (byte[] f in fonts) dirs += 12 + BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(4)) * 16;
            var tables = new MemoryStream();
            var output = new byte[header + dirs];
            BinaryPrimitives.WriteUInt32BigEndian(output, 0x74746366);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(4), 0x00010000);
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(8), (uint)fonts.Length);
            int dirAt = header;
            for (int f = 0; f < fonts.Length; f++)
            {
                byte[] font = fonts[f];
                BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(12 + f * 4), (uint)dirAt);
                int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
                Array.Copy(font, 0, output, dirAt, 12 + n * 16);
                for (int i = 0; i < n; i++)
                {
                    int rec = 12 + i * 16;
                    uint offset = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 8));
                    uint length = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 12));
                    BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(dirAt + rec + 8), (uint)(header + dirs + tables.Length));
                    tables.Write(font, (int)offset, (int)length);
                    tables.Write(new byte[((length + 3) & ~3u) - length]);
                }
                dirAt += 12 + n * 16;
            }
            return output.Concat(tables.ToArray()).ToArray();
        }

        private static Dictionary<uint, byte[]> Tables(byte[] font, int dir = 0)
        {
            var result = new Dictionary<uint, byte[]>();
            int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(dir + 4));
            for (int i = 0; i < n; i++)
            {
                int rec = dir + 12 + i * 16;
                uint tag = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec));
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 8));
                uint length = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(rec + 12));
                byte[] data = font.AsSpan((int)offset, (int)length).ToArray();
                if (tag == 0x68656164) BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), 0); // head: ignore checkSumAdjustment
                result[tag] = data;
            }
            return result;
        }

        // ---------------------------------------------------------------- G3: one face of a collection

        [Fact]
        public void A_face_of_a_collection_is_copied_out_whole_with_valid_checksums()
        {
            byte[] regular = Liberation("LiberationSans-Regular.ttf");
            byte[] bold = Liberation("LiberationSans-Bold.ttf");
            byte[] ttc = MakeCollection(regular, bold);

            byte[] face = new VectorFont(ttc, "Sans Bold", 1).GetFaceData();
            Assert.Equal(0x00010000u, BinaryPrimitives.ReadUInt32BigEndian(face));
            Dictionary<uint, byte[]> got = Tables(face), want = Tables(bold);
            Assert.Equal(want.Keys.OrderBy(k => k), got.Keys.OrderBy(k => k));
            foreach (uint tag in want.Keys) Assert.Equal(want[tag], got[tag]);
            // The whole-file checksum of a font with a correct head.checkSumAdjustment is 0xB1B0AFBA.
            Assert.Equal(0xB1B0AFBAu, SfntFaces.Checksum(face, 0, (uint)face.Length));
            // Every table record's checksum is right.
            int n = BinaryPrimitives.ReadUInt16BigEndian(face.AsSpan(4));
            for (int i = 0; i < n; i++)
            {
                int rec = 12 + i * 16;
                uint tag = BinaryPrimitives.ReadUInt32BigEndian(face.AsSpan(rec));
                byte[] copy = (byte[])face.Clone();
                uint offset = BinaryPrimitives.ReadUInt32BigEndian(face.AsSpan(rec + 8));
                if (tag == 0x68656164) BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan((int)offset + 8), 0);
                Assert.Equal(BinaryPrimitives.ReadUInt32BigEndian(face.AsSpan(rec + 4)),
                             SfntFaces.Checksum(copy, offset, BinaryPrimitives.ReadUInt32BigEndian(face.AsSpan(rec + 12))));
            }
            Assert.Equal(Tables(regular)[0x676C7966], Tables(new VectorFont(ttc, null, 0).GetFaceData())[0x676C7966]);
        }

        [Fact]
        public void A_single_font_is_its_own_face_and_has_no_other()
        {
            byte[] regular = Liberation("LiberationSans-Regular.ttf");
            Assert.Same(regular, new VectorFont(regular).GetFaceData());
            Assert.Equal(0, new VectorFont(regular).FaceIndex);
            var wrong = new VectorFont(regular, "Sans", 2);
            Assert.False(wrong.TryGetFaceData(out byte[]? face, out string? reason));
            Assert.Null(face);
            Assert.Equal("is a single font, so it has no face 2", reason);
            Assert.Throws<InvalidDataException>(() => wrong.GetFaceData());
            Assert.Throws<ArgumentOutOfRangeException>(() => new VectorFont(regular, null, -1));
            Assert.False(new VectorFont(MakeCollection(regular), null, 1).TryGetFaceData(out _, out reason));
            Assert.Equal("is a font collection of 1 faces, so it has no face 1", reason);
        }

        [Fact]
        public void The_writer_embeds_the_chosen_face_and_refuses_a_missing_one()
        {
            byte[] regular = Liberation("LiberationSans-Regular.ttf");
            byte[] bold = Liberation("LiberationSans-Bold.ttf");
            byte[] ttc = MakeCollection(regular, bold);
            var page = A4();
            var boldFont = new VectorFont(ttc, "Sans Bold", 1);
            var regularFont = new VectorFont(ttc, "Sans", 0);
            foreach (VectorFont f in new[] { boldFont, regularFont, boldFont })
            {
                var run = new VectorGlyphRun(f, 12, Solid(0, 0, 0));
                run.Glyphs.Add(new VectorGlyph(36, 10, 20, 7, "A"));
                page.Elements.Add(run);
            }
            Assert.True(XpsWriter.CanWrite(page, out string? why), why);
            Package p = Write(page);
            List<string> fontParts = p.Parts.Keys.Where(k => k.StartsWith("/Resources/Fonts/", StringComparison.Ordinal)).ToList();
            Assert.Equal(2, fontParts.Count); // two faces, two parts; the same instance once
            var stored = fontParts.Select(part => XpsWriter.ObfuscateFont(p.Parts[part],
                                                    Guid.Parse(part.Substring("/Resources/Fonts/".Length, 36)))).ToList();
            Assert.Contains(stored, s => s.SequenceEqual(boldFont.GetFaceData()));
            Assert.Contains(stored, s => s.SequenceEqual(regularFont.GetFaceData()));

            var missing = A4();
            var badRun = new VectorGlyphRun(new VectorFont(ttc, "Sans Italic", 5), 12, Solid(0, 0, 0));
            badRun.Glyphs.Add(new VectorGlyph(36, 10, 20, 7, "A"));
            missing.Elements.Add(badRun);
            Assert.False(XpsWriter.CanWrite(missing, out why));
            Assert.Equal("font Sans Italic is a font collection of 2 faces, so it has no face 5", why);
        }

        // ---------------------------------------------------------------- G2: clusters of several glyphs

        private static XElement GlyphsOf(Package p) => p.Content(1).Single(e => e.Name == X + "Glyphs");

        [Fact]
        public void A_cluster_of_three_glyphs_for_two_characters_keeps_its_text()
        {
            // Tamil கொ (U+0B95 U+0BCA) drawn as ெ, க, ா; then ம (one glyph, one character).
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0));
            run.Glyphs.Add(new VectorGlyph(5, 100, 200, 4, "கொ", 3));
            run.Glyphs.Add(new VectorGlyph(6, 104, 200, 6));
            run.Glyphs.Add(new VectorGlyph(7, 110, 200, 5));
            run.Glyphs.Add(new VectorGlyph(8, 115, 200, 6, "ம"));
            var page = A4();
            page.Elements.Add(run);
            XElement g = GlyphsOf(Write(page));
            Assert.Equal("(2:3)5,40;6,60;7,50;8,60", (string)g.Attribute("Indices")!);
            Assert.Equal("கொம", (string)g.Attribute("UnicodeString")!);
        }

        [Fact]
        public void One_character_over_two_glyphs_and_a_ligature_both_map()
        {
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0));
            run.Glyphs.Add(new VectorGlyph(1, 0, 50, 5, "é", 2)); // é drawn as e + combining acute
            run.Glyphs.Add(new VectorGlyph(2, 5, 50, 0));
            run.Glyphs.Add(new VectorGlyph(3, 5, 50, 10, "ffi"));     // a ligature, as before
            var page = A4();
            page.Elements.Add(run);
            XElement g = GlyphsOf(Write(page));
            Assert.Equal("(1:2)1,50;2,0;(3:1)3,100", (string)g.Attribute("Indices")!);
            Assert.Equal("éffi", (string)g.Attribute("UnicodeString")!);
        }

        [Fact]
        public void A_mark_above_the_line_stays_in_its_cluster_with_a_vertical_offset()
        {
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 20, Solid(0, 0, 0));
            run.Glyphs.Add(new VectorGlyph(1, 100, 300, 10, "कि", 2));
            run.Glyphs.Add(new VectorGlyph(2, 104, 290, 0)); // 10 points above the baseline
            run.Glyphs.Add(new VectorGlyph(3, 110, 300, 10, "x"));
            var page = A4();
            page.Elements.Add(run);
            XElement g = Assert.Single(Write(page).Content(1));
            Assert.Equal(X + "Glyphs", g.Name);
            Assert.Equal("300", (string)g.Attribute("OriginY")!);
            Assert.Equal("(2:2)1,20;2,30,0,50;3,50", (string)g.Attribute("Indices")!);
            Assert.Equal("किx", (string)g.Attribute("UnicodeString")!);
        }

        [Fact]
        public void Without_clusters_a_change_of_line_still_starts_a_new_element()
        {
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0));
            run.Glyphs.Add(new VectorGlyph(1, 0, 50, 5, "a"));
            run.Glyphs.Add(new VectorGlyph(2, 0, 70, 5, "b"));
            var page = A4();
            page.Elements.Add(run);
            XElement canvas = Assert.Single(Write(page).Content(1));
            Assert.Equal(2, canvas.Elements(X + "Glyphs").Count());
        }

        [Theory]
        [InlineData(true, false)]  // a glyph inside the cluster carries text
        [InlineData(false, true)]  // the cluster runs past the end of the run
        public void A_cluster_that_does_not_fit_prints_without_text(bool textInside, bool overrun)
        {
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0));
            run.Glyphs.Add(new VectorGlyph(1, 0, 50, 5, "ab", overrun ? 3 : 2));
            run.Glyphs.Add(new VectorGlyph(2, 5, 50, 5, textInside ? "b" : null));
            var page = A4();
            page.Elements.Add(run);
            XElement g = GlyphsOf(Write(page));
            Assert.Null(g.Attribute("UnicodeString"));
            Assert.Equal("1,50;2,50", (string)g.Attribute("Indices")!);
        }

        [Fact]
        public void Cluster_counts_default_to_one_and_must_be_positive()
        {
            Assert.Equal(1, new VectorGlyph(1, 0, 0, 0, "a").ClusterGlyphCount);
            Assert.Equal(1, default(VectorGlyph).ClusterGlyphCount);
            Assert.Equal(4, new VectorGlyph(1, 0, 0, 0, "a", 4).ClusterGlyphCount);
            Assert.Throws<ArgumentOutOfRangeException>(() => new VectorGlyph(1, 0, 0, 0, "a", 0));
        }
    
        // ---------------------------------------------------------------- D-508: links

        [Fact]
        public void Links_are_written_on_paths_glyphs_images_and_groups_but_not_inside_a_mask()
        {
            var page = A4();
            var path = new VectorPath(new VectorGeometry().Rectangle(10, 10, 50, 20)) { Fill = Solid(0, 0, 0, 0), NavigateUri = new Uri("https://example.com/a b") };
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0)) { NavigateUri = new Uri("mailto:someone@example.com") };
            run.Glyphs.Add(new VectorGlyph(3, 10, 60, 5, "A"));
            var image = new VectorImageElement(VectorImage.FromPixels(1, 1, VectorPixelFormat.Gray8, new byte[] { 0 }), 10, 80, 10, 10)
            {
                NavigateUri = new Uri("https://example.com/image")
            };
            var masked = new VectorPath(new VectorGeometry().Rectangle(0, 0, 100, 100)) { Fill = Solid(0, 0, 0), NavigateUri = new Uri("https://example.com/mask") };
            var mask = new VectorGroup();
            mask.Children.Add(masked);
            var group = new VectorGroup { NavigateUri = new Uri("https://example.com/group"), SoftMask = new VectorSoftMask(VectorSoftMaskKind.Alpha, mask) };
            group.Children.Add(new VectorPath(new VectorGeometry().Rectangle(200, 200, 10, 10)) { Fill = Solid(255, 0, 0) });
            page.Elements.Add(path);
            page.Elements.Add(run);
            page.Elements.Add(image);
            page.Elements.Add(group);
            page.Elements.Add(new VectorPath(new VectorGeometry().Rectangle(300, 300, 10, 10)) { Fill = Solid(0, 0, 255) });

            List<XElement> content = Write(page).Content(1);
            static string? Link(XElement e) => (string?)e.Attribute("FixedPage.NavigateUri");
            Assert.Equal("https://example.com/a%20b", Link(content[0]));
            Assert.Equal("Path", content[0].Name.LocalName);
            Assert.Equal("mailto:someone@example.com", Link(content[1]));
            Assert.Equal("Glyphs", content[1].Name.LocalName);
            Assert.Equal("https://example.com/image", Link(content[2]));
            Assert.Equal("Canvas", content[3].Name.LocalName);
            Assert.Equal("https://example.com/group", Link(content[3]));
            Assert.Null(Link(content[4]));
            // The mask's own content carries no link: only the group's link is in the page.
            Assert.Equal(4, content.SelectMany(e => e.DescendantsAndSelf()).Count(e => Link(e) is not null));
            Assert.True(XpsWriter.CanWrite(page, out string? why), why);
        }

        [Fact]
        public void A_link_on_a_run_of_two_lines_is_on_the_canvas_that_holds_them()
        {
            var run = new VectorGlyphRun(new VectorFont(MakeFont(20)), 10, Solid(0, 0, 0)) { NavigateUri = new Uri("https://example.com/") };
            run.Glyphs.Add(new VectorGlyph(3, 10, 60, 5, "A"));
            run.Glyphs.Add(new VectorGlyph(4, 10, 80, 5, "B"));
            var page = A4();
            page.Elements.Add(run);
            XElement canvas = Write(page).Content(1).Single();
            Assert.Equal("Canvas", canvas.Name.LocalName);
            Assert.Equal("https://example.com/", (string?)canvas.Attribute("FixedPage.NavigateUri"));
            Assert.All(canvas.Elements(), g => Assert.Null(g.Attribute("FixedPage.NavigateUri")));
        }
    }
}
