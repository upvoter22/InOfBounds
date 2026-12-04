using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InOfBounds.UI;

/// <summary>A tiny 5×7 bitmap font drawn with filled squares, for crisp 8-bit text.</summary>
internal static class PixelFont
{
    public const int GlyphWidth = 5;
    public const int GlyphHeight = 7;
    public const int Advance = GlyphWidth + 1;

    private static readonly Dictionary<char, byte[]> Glyphs = Build(new (char, string)[]
    {
        ('A', ".###.|#...#|#...#|#####|#...#|#...#|#...#"),
        ('B', "####.|#...#|#...#|####.|#...#|#...#|####."),
        ('C', ".###.|#...#|#....|#....|#....|#...#|.###."),
        ('D', "####.|#...#|#...#|#...#|#...#|#...#|####."),
        ('E', "#####|#....|#....|####.|#....|#....|#####"),
        ('F', "#####|#....|#....|####.|#....|#....|#...."),
        ('G', ".###.|#...#|#....|#.###|#...#|#...#|.####"),
        ('H', "#...#|#...#|#...#|#####|#...#|#...#|#...#"),
        ('I', ".###.|..#..|..#..|..#..|..#..|..#..|.###."),
        ('J', "..###|...#.|...#.|...#.|...#.|#..#.|.##.."),
        ('K', "#...#|#..#.|#.#..|##...|#.#..|#..#.|#...#"),
        ('L', "#....|#....|#....|#....|#....|#....|#####"),
        ('M', "#...#|##.##|#.#.#|#.#.#|#...#|#...#|#...#"),
        ('N', "#...#|#...#|##..#|#.#.#|#..##|#...#|#...#"),
        ('O', ".###.|#...#|#...#|#...#|#...#|#...#|.###."),
        ('P', "####.|#...#|#...#|####.|#....|#....|#...."),
        ('Q', ".###.|#...#|#...#|#...#|#.#.#|#..#.|.##.#"),
        ('R', "####.|#...#|#...#|####.|#.#..|#..#.|#...#"),
        ('S', ".####|#....|#....|.###.|....#|....#|####."),
        ('T', "#####|..#..|..#..|..#..|..#..|..#..|..#.."),
        ('U', "#...#|#...#|#...#|#...#|#...#|#...#|.###."),
        ('V', "#...#|#...#|#...#|#...#|#...#|.#.#.|..#.."),
        ('W', "#...#|#...#|#...#|#.#.#|#.#.#|#.#.#|.#.#."),
        ('X', "#...#|#...#|.#.#.|..#..|.#.#.|#...#|#...#"),
        ('Y', "#...#|#...#|.#.#.|..#..|..#..|..#..|..#.."),
        ('Z', "#####|....#|...#.|..#..|.#...|#....|#####"),
        ('0', ".###.|#...#|#..##|#.#.#|##..#|#...#|.###."),
        ('1', "..#..|.##..|..#..|..#..|..#..|..#..|.###."),
        ('2', ".###.|#...#|....#|...#.|..#..|.#...|#####"),
        ('3', "####.|....#|....#|.###.|....#|....#|####."),
        ('4', "...#.|..##.|.#.#.|#..#.|#####|...#.|...#."),
        ('5', "#####|#....|####.|....#|....#|#...#|.###."),
        ('6', ".###.|#....|#....|####.|#...#|#...#|.###."),
        ('7', "#####|....#|...#.|..#..|.#...|.#...|.#..."),
        ('8', ".###.|#...#|#...#|.###.|#...#|#...#|.###."),
        ('9', ".###.|#...#|#...#|.####|....#|....#|.###."),
        ('!', "..#..|..#..|..#..|..#..|..#..|.....|..#.."),
        ('?', ".###.|#...#|....#|...#.|..#..|.....|..#.."),
        ('.', ".....|.....|.....|.....|.....|.....|..#.."),
        (',', ".....|.....|.....|.....|.....|..#..|.#..."),
        (':', ".....|..#..|.....|.....|.....|..#..|....."),
        ('-', ".....|.....|.....|.###.|.....|.....|....."),
        ('+', ".....|..#..|..#..|#####|..#..|..#..|....."),
        ('/', "....#|....#|...#.|..#..|.#...|#....|#...."),
        ('\'', "..#..|..#..|.....|.....|.....|.....|....."),
        ('×', ".....|#...#|.#.#.|..#..|.#.#.|#...#|....."),
        ('↑', "..#..|.###.|#.#.#|..#..|..#..|..#..|..#.."),
        ('↓', "..#..|..#..|..#..|..#..|#.#.#|.###.|..#.."),
        ('←', ".....|..#..|.#...|#####|.#...|..#..|....."),
        ('→', ".....|..#..|...#.|#####|...#.|..#..|....."),
        ('•', ".....|.....|.###.|.###.|.###.|.....|....."),
    });

    /// <summary>Width in screen pixels of <paramref name="text"/> at a pixel size.</summary>
    public static float Measure(string text, float px) =>
        text.Length == 0 ? 0 : (text.Length * Advance - 1) * px;

    public static float Height(float px) => GlyphHeight * px;

    public static void Draw(ImDrawListPtr drawList, Vector2 pos, string text, float px, uint color)
    {
        pos = new Vector2(MathF.Floor(pos.X), MathF.Floor(pos.Y));
        var x = pos.X;
        foreach (var raw in text)
        {
            var ch = char.ToUpperInvariant(raw);
            if (Glyphs.TryGetValue(ch, out var rows))
            {
                for (var r = 0; r < GlyphHeight; r++)
                {
                    var bits = rows[r];
                    if (bits == 0)
                        continue;

                    // Merge horizontal runs into a single rect per run.
                    var c = 0;
                    while (c < GlyphWidth)
                    {
                        if ((bits & (1 << (GlyphWidth - 1 - c))) == 0) { c++; continue; }
                        var start = c;
                        while (c < GlyphWidth && (bits & (1 << (GlyphWidth - 1 - c))) != 0) c++;
                        drawList.AddRectFilled(
                            new Vector2(x + start * px, pos.Y + r * px),
                            new Vector2(x + c * px, pos.Y + (r + 1) * px),
                            color);
                    }
                }
            }

            x += Advance * px;
        }
    }

    /// <summary>Draws text with a hard, offset drop shadow (classic 8-bit look).</summary>
    public static void DrawShadowed(ImDrawListPtr drawList, Vector2 pos, string text, float px, uint color, uint shadow)
    {
        Draw(drawList, pos + new Vector2(px, px), text, px, shadow);
        Draw(drawList, pos, text, px, color);
    }

    private static Dictionary<char, byte[]> Build((char Ch, string Rows)[] defs)
    {
        var map = new Dictionary<char, byte[]>();
        foreach (var (ch, rows) in defs)
        {
            var lines = rows.Split('|');
            var bits = new byte[GlyphHeight];
            for (var r = 0; r < GlyphHeight; r++)
                for (var c = 0; c < GlyphWidth; c++)
                    if (lines[r][c] == '#')
                        bits[r] |= (byte)(1 << (GlyphWidth - 1 - c));
            map[ch] = bits;
        }

        return map;
    }
}
