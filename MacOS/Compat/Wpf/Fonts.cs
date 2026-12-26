using System.Buffers.Binary;
using System.IO;
using Avalonia.Media.Fonts;

namespace MajdataMac;

// One font file outside the application bundle. Avalonia finds a face by the family name stored in
// it, which a replaced or altered copy shares with its original, so each file is its own collection.
public sealed class FontFileCollection : FontCollectionBase
{
    private static readonly Dictionary<string, FontFamily> loaded = [];
    private readonly Uri key;
    private FontFileCollection(Uri key) => this.key = key;
    public override Uri Key => key;

    public static ICollection<FontFamily> Add(string path)
    {
        lock (loaded)
        {
            if (loaded.TryGetValue(path, out var family)) return [family];
            var collection = new FontFileCollection(new Uri("fonts:file" + loaded.Count));
            using var stream = File.OpenRead(path);
            if (!collection.TryAddGlyphTypeface(stream, out var face)) return [];
            FontManager.Current.AddFontCollection(collection);
            return [loaded[path] = new FontFamily($"{collection.key}#{face.FamilyName}")];
        }
    }
}

// Avalonia tries the next family of a list only for characters the previous one lacks. To take Han
// characters from another font, the first font is given a character map without them.
public static class FontSplit
{
    public static string WithoutCharacters(string path, (uint First, uint Last)[] ranges)
    {
        var target = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "-latin2" + Path.GetExtension(path));
        if (File.Exists(target)) return target;
        var temporary = target + "." + Environment.ProcessId;
        File.WriteAllBytes(temporary, Rewrite(File.ReadAllBytes(path), code => !ranges.Any(range => code >= range.First && code <= range.Last)));
        File.Move(temporary, target, true);
        return target;
    }

    private static byte[] Rewrite(byte[] font, Func<uint, bool> keep)
    {
        const int directory = 12, record = 16;
        var count = U16(font, 4);
        var tables = new List<(string Tag, byte[] Data)>();
        for (var index = 0; index < count; index++)
        {
            var at = directory + index * record;
            var tag = System.Text.Encoding.ASCII.GetString(font, at, 4);
            var data = font.AsSpan((int)U32(font, at + 8), (int)U32(font, at + 12)).ToArray();
            // A signature would no longer match.
            if (tag == "DSIG") continue;
            tables.Add((tag, tag == "cmap" ? Map(data, keep) : data));
            if (tag == "hhea") LineBox(font, data, 4);
            if (tag == "OS/2") LineBox(font, data, 68);
        }

        var output = new MemoryStream();
        var header = new byte[directory + tables.Count * record];
        font.AsSpan(0, 4).CopyTo(header);
        var power = (int)Math.Log2(tables.Count);
        W16(header, 4, tables.Count); W16(header, 6, 16 << power); W16(header, 8, power); W16(header, 10, tables.Count * 16 - (16 << power));
        output.Write(header);
        var head = 0;
        for (var index = 0; index < tables.Count; index++)
        {
            var (tag, data) = tables[index];
            var offset = (int)output.Position;
            if (tag == "head") { head = offset; W32(data, 8, 0); }
            var at = directory + index * record;
            System.Text.Encoding.ASCII.GetBytes(tag, header.AsSpan(at, 4));
            W32(header, at + 4, Sum(data)); W32(header, at + 8, (uint)offset); W32(header, at + 12, (uint)data.Length);
            output.Write(data);
            while (output.Position % 4 != 0) output.WriteByte(0);
        }
        var result = output.ToArray();
        header.CopyTo(result, 0);
        W32(result, head + 8, 0xB1B0AFBA - Sum(result));
        return result;
    }

    // FOT-Seurat asks for a line gap as large as the text, which doubles every line. The box that
    // OS/2 gives for clipping holds all of its glyphs.
    private static void LineBox(byte[] font, byte[] data, int at)
    {
        var windows = Enumerable.Range(0, U16(font, 4)).Select(index => 12 + index * 16)
            .Where(entry => System.Text.Encoding.ASCII.GetString(font, entry, 4) == "OS/2").Select(entry => (int)U32(font, entry + 8) + 74).Single();
        W16(data, at, U16(font, windows));
        W16(data, at + 2, -U16(font, windows + 2));
        W16(data, at + 4, 0);
    }

    // Writes one format 12 table, which covers every plane, under the two usual Unicode encodings.
    private static byte[] Map(byte[] cmap, Func<uint, bool> keep)
    {
        var pairs = Read(cmap).Where(pair => pair.Value != 0 && keep(pair.Key)).OrderBy(pair => pair.Key);
        var groups = new List<(uint First, uint Last, uint Glyph)>();
        foreach (var (code, glyph) in pairs)
            if (groups.Count > 0 && groups[^1] is var last && last.Last + 1 == code && last.Glyph + (code - last.First) == glyph)
                groups[^1] = last with { Last = code };
            else groups.Add((code, code, glyph));
        const int start = 20, groupStart = start + 16;
        var output = new byte[groupStart + groups.Count * 12];
        W16(output, 2, 2);
        W16(output, 4, 0); W16(output, 6, 4); W32(output, 8, start);
        W16(output, 12, 3); W16(output, 14, 10); W32(output, 16, start);
        W16(output, start, 12); W32(output, start + 4, (uint)(output.Length - start)); W32(output, start + 12, (uint)groups.Count);
        for (var index = 0; index < groups.Count; index++)
        {
            var at = groupStart + index * 12;
            W32(output, at, groups[index].First); W32(output, at + 4, groups[index].Last); W32(output, at + 8, groups[index].Glyph);
        }
        return output;
    }

    private static Dictionary<uint, uint> Read(byte[] cmap)
    {
        var tables = Enumerable.Range(0, U16(cmap, 2)).Select(index => (Platform: U16(cmap, 4 + index * 8), Offset: (int)U32(cmap, 8 + index * 8)))
            .Where(table => table.Platform is 0 or 3).Select(table => (table.Offset, Format: U16(cmap, table.Offset))).ToArray();
        var map = new Dictionary<uint, uint>();
        if (tables.FirstOrDefault(table => table.Format == 12) is { Format: 12 } full)
        {
            for (var index = 0; index < U32(cmap, full.Offset + 12); index++)
            {
                var at = full.Offset + 16 + index * 12;
                for (uint code = U32(cmap, at), first = code, last = U32(cmap, at + 4), glyph = U32(cmap, at + 8); code <= last; code++)
                    map[code] = glyph + code - first;
            }
            return map;
        }
        var basic = tables.First(table => table.Format == 4).Offset;
        var segments = U16(cmap, basic + 6) / 2;
        int ends = basic + 14, starts = ends + segments * 2 + 2, deltas = starts + segments * 2, offsets = deltas + segments * 2;
        for (var segment = 0; segment < segments; segment++)
            for (int code = U16(cmap, starts + segment * 2), first = code, last = U16(cmap, ends + segment * 2); code <= last && code != 0xFFFF; code++)
            {
                int delta = U16(cmap, deltas + segment * 2), offset = U16(cmap, offsets + segment * 2);
                var glyph = offset == 0 ? code : U16(cmap, offsets + segment * 2 + offset + (code - first) * 2);
                map[(uint)code] = glyph == 0 ? 0 : (uint)((glyph + delta) & 0xFFFF);
            }
        return map;
    }

    private static uint Sum(byte[] data)
    {
        uint sum = 0;
        for (var at = 0; at < data.Length; at += 4)
            for (var part = 0; part < 4; part++) sum += (at + part < data.Length ? (uint)data[at + part] : 0) << (24 - part * 8);
        return sum;
    }
    private static int U16(byte[] data, int at) => BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(at));
    private static uint U32(byte[] data, int at) => BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(at));
    private static void W16(byte[] data, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(at), (ushort)value);
    private static void W32(byte[] data, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(at), value);
}
