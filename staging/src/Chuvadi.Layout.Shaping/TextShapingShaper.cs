using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Chuvadi.Layout.Fonts;
using Chuvadi.Layout.Text;
using Chuvadi.OpenType;
using TS = Chuvadi.Text.Shaping;

namespace Chuvadi.Layout.Shaping
{
    /// <summary>
    /// Complex-script shaping for Chuvadi.Layout through Chuvadi.Text.Shaping (reordering, GSUB and GPOS). Set
    /// <c>LayoutOptions.Shaper = TextShapingShaper.Default</c>, or a new instance with the scripts to shape.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only the scripts in <see cref="Scripts"/> are shaped here; every other run keeps Layout's simple shaper (nominal
    /// glyphs and the <c>ComplexScriptNotShaped</c> warning for complex scripts). The default set is the scripts
    /// Chuvadi.Text.Shaping's phase 2 shapes completely: Devanagari, Bengali, Gurmukhi, Gujarati and Odia. Tamil,
    /// Telugu, Kannada and Malayalam are its phase 3; they can be switched on with <see cref="Scripts"/> to try the
    /// shaper's progress, but are not correct before that phase.
    /// </para>
    /// <para>
    /// Each face is loaded once by Chuvadi.OpenType (<c>OpenTypeFont.Load</c>) and kept with the face
    /// (<see cref="ConditionalWeakTable{TKey, TValue}"/>), so the line-fitting loop does no font parsing. The whole
    /// paragraph is passed as context and only the run is shaped; clusters are UTF-16 indices into Layout's text.
    /// Advances and offsets are font units, as Layout's <see cref="ShapedGlyph"/> expects. A face the shaper cannot
    /// load, or an error while shaping, falls back to nominal glyphs (<see cref="SimpleShaper"/>). Thread-safe.
    /// </para>
    /// </remarks>
    public sealed class TextShapingShaper : IShaper
    {
        /// <summary>The scripts shaped by default: those Chuvadi.Text.Shaping shapes completely (phase 2).</summary>
        public static IReadOnlySet<UnicodeScript> DefaultScripts { get; } = new HashSet<UnicodeScript>
        {
            UnicodeScript.Devanagari, UnicodeScript.Bengali, UnicodeScript.Gurmukhi, UnicodeScript.Gujarati, UnicodeScript.Oriya,
        };

        /// <summary>The scripts this adapter can pass to Chuvadi.Text.Shaping (the Indic scripts it has plans for).</summary>
        public static IReadOnlySet<UnicodeScript> KnownScripts { get; } = new HashSet<UnicodeScript>
        {
            UnicodeScript.Devanagari, UnicodeScript.Bengali, UnicodeScript.Gurmukhi, UnicodeScript.Gujarati, UnicodeScript.Oriya,
            UnicodeScript.Tamil, UnicodeScript.Telugu, UnicodeScript.Kannada, UnicodeScript.Malayalam,
        };

        /// <summary>A shaper for <see cref="DefaultScripts"/>.</summary>
        public static TextShapingShaper Default { get; } = new TextShapingShaper();

        private static readonly ConditionalWeakTable<FontFace, Loaded> Faces = new ConditionalWeakTable<FontFace, Loaded>();

        [ThreadStatic]
        private static TS.GlyphBuffer? t_buffer;

        /// <summary>A shaper for <see cref="DefaultScripts"/>.</summary>
        public TextShapingShaper()
            : this(DefaultScripts)
        {
        }

        /// <summary>A shaper for the given scripts; each must be in <see cref="KnownScripts"/>.</summary>
        /// <exception cref="ArgumentException">A script Chuvadi.Text.Shaping has no plan for.</exception>
        public TextShapingShaper(IEnumerable<UnicodeScript> scripts)
        {
            ArgumentNullException.ThrowIfNull(scripts);
            HashSet<UnicodeScript> set = new HashSet<UnicodeScript>();
            foreach (UnicodeScript s in scripts)
            {
                if (!KnownScripts.Contains(s))
                {
                    throw new ArgumentException($"Chuvadi.Text.Shaping has no plan for {s}.", nameof(scripts));
                }
                set.Add(s);
            }
            Scripts = set;
        }

        /// <summary>The scripts this instance shapes.</summary>
        public IReadOnlySet<UnicodeScript> Scripts { get; }

        /// <inheritdoc />
        public string Name => "Chuvadi.Text.Shaping";

        /// <inheritdoc />
        public bool Supports(FontFace face, UnicodeScript script)
        {
            ArgumentNullException.ThrowIfNull(face);
            return Scripts.Contains(script) && face.HasGsub && Load(face) is not null;
        }

        /// <inheritdoc />
        public IReadOnlyList<ShapedGlyph> Shape(FontFace face, string text, int start, int length, ShapingOptions options)
        {
            ArgumentNullException.ThrowIfNull(face);
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(options);
            if (start < 0 || length < 0 || start > text.Length - length)
            {
                throw new ArgumentOutOfRangeException(nameof(length));
            }
            TS.ShapingFont? font = Load(face);
            TS.Script? script = ToScript(options.Script);
            if (font is null || script is null || length == 0)
            {
                return SimpleShaper.Instance.Shape(face, text, start, length, options);
            }
            TS.ShapeOptions shapeOptions = new TS.ShapeOptions
            {
                Script = script.Value,
                Features = new[]
                {
                    TS.Feature.Create("kern", options.Kerning ? 1u : 0u),
                    TS.Feature.Create("liga", options.Ligatures ? 1u : 0u),
                },
            };
            TS.GlyphBuffer buffer = t_buffer ??= new TS.GlyphBuffer(256);
            try
            {
                buffer.Clear();
                TS.TextShaper.Shape(font, text.AsSpan(), start, length, shapeOptions, buffer);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not OperationCanceledException)
            {
                // Malformed font data or a table the shaper refuses: nominal glyphs, as PdfShaper does.
                return SimpleShaper.Instance.Shape(face, text, start, length, options);
            }
            int last = start + length - 1;
            ShapedGlyph[] result = new ShapedGlyph[buffer.Count];
            ReadOnlySpan<int> ids = buffer.GlyphIds;
            ReadOnlySpan<int> clusters = buffer.Clusters;
            ReadOnlySpan<int> adv = buffer.XAdvances;
            ReadOnlySpan<int> xo = buffer.XOffsets;
            ReadOnlySpan<int> yo = buffer.YOffsets;
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = new ShapedGlyph(ids[i], Math.Clamp(clusters[i], start, last), adv[i], xo[i], yo[i]);
            }
            return result;
        }

        /// <summary>Chuvadi.Text.Shaping's script for a Layout script, or null when it has no plan for it.</summary>
        internal static TS.Script? ToScript(UnicodeScript script) => script switch
        {
            UnicodeScript.Devanagari => TS.Script.Devanagari,
            UnicodeScript.Bengali => TS.Script.Bengali,
            UnicodeScript.Gurmukhi => TS.Script.Gurmukhi,
            UnicodeScript.Gujarati => TS.Script.Gujarati,
            UnicodeScript.Oriya => TS.Script.Odia,
            UnicodeScript.Tamil => TS.Script.Tamil,
            UnicodeScript.Telugu => TS.Script.Telugu,
            UnicodeScript.Kannada => TS.Script.Kannada,
            UnicodeScript.Malayalam => TS.Script.Malayalam,
            _ => null,
        };

        private static TS.ShapingFont? Load(FontFace face) => Faces.GetValue(face, static f =>
        {
            try
            {
                return new Loaded(TS.ShapingFont.Get(OpenTypeFont.Load(f.Data, f.FaceIndex)));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new Loaded(null); // a face Chuvadi.OpenType cannot read: never shaped here
            }
        }).Font;

        private sealed class Loaded
        {
            public Loaded(TS.ShapingFont? font) => Font = font;

            public TS.ShapingFont? Font { get; }
        }
    }
}
