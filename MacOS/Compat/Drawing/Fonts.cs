using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Drawing.Text;
using System.Text;
using SkiaSharp;

namespace System.Drawing.Text
{
    public enum TextRenderingHint { SystemDefault, AntiAliasGridFit = 3, AntiAlias }

    public sealed class PrivateFontCollection : IDisposable
    {
        internal readonly List<FontFamily> Items = new();
        public FontFamily[] Families => Items.ToArray();

        public void AddFontFile(string filename)
        {
            var face = SKTypeface.FromFile(filename) ?? throw new ArgumentException(filename);
            Items.Add(new FontFamily(face, this));
            Items.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.GetName(1033), b.GetName(1033)));
        }

        public void Dispose()
        {
            foreach (var family in Items) family.Face.Dispose();
            Items.Clear();
        }
    }
}

namespace System.Drawing
{
    public enum FontStyle { Regular, Bold }

    public sealed class FontFamily
    {
        internal readonly SKTypeface Face;
        internal readonly PrivateFontCollection? Collection;
        internal readonly int Ascent, Descent, Em;
        private readonly string englishName;

        internal FontFamily(SKTypeface face, PrivateFontCollection? collection = null)
        {
            Face = face;
            Collection = collection;
            Em = face.UnitsPerEm;
            var os2 = face.GetTableData(0x4f532f32);
            Ascent = U16(os2, 74);
            Descent = U16(os2, 76);
            englishName = ReadName(1033) ?? face.FamilyName;
        }

        private static int U16(byte[] bytes, int offset) =>
            BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset));

        private string? ReadName(int language)
        {
            var table = Face.GetTableData(0x6e616d65);
            int count = U16(table, 2), strings = U16(table, 4);
            for (int i = 0; i < count; i++)
            {
                int record = 6 + 12 * i;
                // Windows family name (ID 1) includes the weight suffix on the FOT faces.
                if (U16(table, record) == 3 && U16(table, record + 4) == language && U16(table, record + 6) == 1)
                    return Encoding.BigEndianUnicode.GetString(table, strings + U16(table, record + 10),
                        U16(table, record + 8));
            }
            return null;
        }

        public string GetName(int language) => language == 1033 ? englishName : ReadName(language) ?? englishName;
        public int GetCellAscent(FontStyle style) => Ascent;
        public int GetEmHeight(FontStyle style) => Em;
        public static FontFamily GenericSansSerif { get; } = Resolve("PingFang SC", FontStyle.Regular);

        internal static FontFamily Resolve(string name, FontStyle style)
        {
            var weight = style == FontStyle.Bold ? SKFontStyle.Bold : SKFontStyle.Normal;
            var manager = SKFontManager.Default;
            var face = manager.MatchFamily(name, weight);
            if (face == null)
            {
                var mapped = name switch
                {
                    "Consolas" or "Cascadia Mono" => "Menlo",
                    "Segoe UI" => "Helvetica Neue",
                    _ => "PingFang SC"
                };
                face = manager.MatchFamily(mapped, weight);
            }
            return new FontFamily(face);
        }
    }

    public sealed partial class Font : IDisposable
    {
        private readonly FontFamily family;
        private readonly bool bold;
        private readonly bool ownsFamily;
        private readonly Dictionary<FontFamily, SKFont> privateFonts = new();
        private readonly List<(SKTypeface Face, SKFont Font)> systemFonts = new();
        internal readonly SKFont Primary;
        internal readonly float Pixels;
        internal float Ascent => Pixels * family.Ascent / family.Em;
        internal float Height => Pixels * (family.Ascent + family.Descent) / family.Em;

        public Font(string familyName, float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
            : this(FontFamily.Resolve(familyName, style), size, style, unit)
        {
            ownsFamily = true;
        }

        public Font(FontFamily family, float size, FontStyle style, GraphicsUnit unit)
        {
            this.family = family;
            Pixels = unit == GraphicsUnit.Pixel ? size : size * (96f / 72f);
            bold = style == FontStyle.Bold;
            Primary = Create(family.Face);
        }

        private SKFont Create(SKTypeface face) => new(face, Pixels)
        {
            Embolden = bold && face.FontWeight < (int)SKFontStyleWeight.Bold,
            Subpixel = true, LinearMetrics = true, Edging = SKFontEdging.Antialias
        };

        internal SKFont ForScalar(int scalar)
        {
            if (Primary.ContainsGlyph(scalar)) return Primary;
            if (family.Collection != null)
            {
                foreach (var other in family.Collection.Items)
                {
                    if (other == family || !other.Face.ContainsGlyph(scalar)) continue;
                    if (!privateFonts.TryGetValue(other, out var font))
                        privateFonts[other] = font = Create(other.Face);
                    return font;
                }
            }

            foreach (var item in systemFonts)
                if (item.Font.ContainsGlyph(scalar)) return item.Font;

            var face = SKFontManager.Default.MatchCharacter(scalar);
            if (face == null) return Primary;
            var fallback = Create(face);
            systemFonts.Add((face, fallback));
            return fallback;
        }

        public void Dispose()
        {
            Primary.Dispose();
            if (ownsFamily) family.Face.Dispose();
            foreach (var font in privateFonts.Values) font.Dispose();
            foreach (var item in systemFonts)
            {
                item.Font.Dispose();
                item.Face.Dispose();
            }
        }
    }
}
