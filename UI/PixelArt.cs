using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace InOfBounds.UI;

/// <summary>Pixel-art primitives: sprites, snowfall, light strings, and frames.</summary>
internal static class PixelArt
{
    // y = gold star, g/G = tree greens, r = red bauble, b = ice bauble, t = trunk
    public static readonly string[] Tree =
    {
        ".....y.....",
        "....yyy....",
        ".....y.....",
        "....ggG....",
        "...grggG...",
        "....gbG....",
        "...ggggG...",
        "..ggrggbG..",
        "...gggggG..",
        "..gbgggrgG.",
        ".ggggrggggG",
        "....ttt....",
        "....ttt....",
    };

    // w = snow, i = ice
    public static readonly string[] Snowflake =
    {
        "..w.w..",
        "w..w..w",
        ".w.i.w.",
        "..iii..",
        ".w.i.w.",
        "w..w..w",
        "..w.w..",
    };

    // A tiny Santa for the nudge pad's center tile (r suit, w trim/beard, s skin, k belt/boots, y buckle).
    public static readonly string[] Santa =
    {
        "....rrww.",
        "...rrrrww",
        "..rrrrr..",
        ".wwwwwww.",
        "..sksks..",
        ".wwsssww.",
        ".wwwwwww.",
        "..wwwww..",
        ".rrrrrrr.",
        "rrkkykkrr",
        ".rrrrrrr.",
        "..kk.kk..",
    };

    public static Dictionary<char, uint> TreePalette() => new()
    {
        ['y'] = Theme.U32(Theme.Gold),
        ['g'] = Theme.U32(Theme.Leaf),
        ['G'] = Theme.U32(Theme.LeafDark),
        ['r'] = Theme.U32(Theme.Holly),
        ['b'] = Theme.U32(Theme.Ice),
        ['t'] = Theme.U32(Theme.Bark),
        ['w'] = Theme.U32(Theme.Snow),
        ['i'] = Theme.U32(Theme.Ice),
        ['s'] = Theme.U32(new Vector4(0.98f, 0.85f, 0.72f, 1f)),
        ['k'] = Theme.U32(new Vector4(0.10f, 0.07f, 0.07f, 1f)),
    };

    public static Vector2 SpriteSize(string[] sprite, float px) => new(sprite[0].Length * px, sprite.Length * px);

    public static void Sprite(ImDrawListPtr dl, Vector2 pos, string[] sprite, float px, IReadOnlyDictionary<char, uint> palette)
    {
        pos = new Vector2(MathF.Floor(pos.X), MathF.Floor(pos.Y));
        for (var y = 0; y < sprite.Length; y++)
        {
            var row = sprite[y];
            for (var x = 0; x < row.Length; x++)
            {
                if (!palette.TryGetValue(row[x], out var color))
                    continue;
                dl.AddRectFilled(pos + new Vector2(x * px, y * px), pos + new Vector2((x + 1) * px, (y + 1) * px), color);
            }
        }
    }

    /// <summary>Rect with the four corner pixels notched out — reads as "8-bit".</summary>
    public static void NotchedRect(ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float px)
    {
        dl.AddRectFilled(new Vector2(min.X + px, min.Y), new Vector2(max.X - px, max.Y), color);
        dl.AddRectFilled(new Vector2(min.X, min.Y + px), new Vector2(min.X + px, max.Y - px), color);
        dl.AddRectFilled(new Vector2(max.X - px, min.Y + px), new Vector2(max.X, max.Y - px), color);
    }

    /// <summary>A hollow notched frame of thickness <paramref name="px"/>.</summary>
    public static void NotchedFrame(ImDrawListPtr dl, Vector2 min, Vector2 max, uint color, float px)
    {
        dl.AddRectFilled(new Vector2(min.X + px, min.Y), new Vector2(max.X - px, min.Y + px), color);
        dl.AddRectFilled(new Vector2(min.X + px, max.Y - px), new Vector2(max.X - px, max.Y), color);
        dl.AddRectFilled(new Vector2(min.X, min.Y + px), new Vector2(min.X + px, max.Y - px), color);
        dl.AddRectFilled(new Vector2(max.X - px, min.Y + px), new Vector2(max.X, max.Y - px), color);
    }

    /// <summary>Stair-stepped diagonal candy-cane stripes filling a band.</summary>
    public static void CandyStripe(ImDrawListPtr dl, Vector2 min, Vector2 max, float px)
    {
        var red = Theme.U32(Theme.Holly);
        var white = Theme.U32(Theme.Snow, 0.92f);
        var rows = (int)MathF.Max(1, MathF.Round((max.Y - min.Y) / px));
        var cols = (int)MathF.Ceiling((max.X - min.X) / px);
        const int stripe = 4; // stripe width in pixels
        for (var r = 0; r < rows; r++)
        {
            var c = 0;
            while (c < cols)
            {
                var band = ((c + r) / stripe) % 2;
                var start = c;
                while (c < cols && ((c + r) / stripe) % 2 == band) c++;
                dl.AddRectFilled(
                    new Vector2(min.X + start * px, min.Y + r * px),
                    new Vector2(MathF.Min(max.X, min.X + c * px), min.Y + (r + 1) * px),
                    band == 0 ? red : white);
            }
        }
    }

    /// <summary>A sagging string of twinkling Christmas lights.</summary>
    public static void LightString(ImDrawListPtr dl, Vector2 start, float width, float px, double time, int seed = 0)
    {
        var wire = Theme.U32(Theme.Ink);
        var colors = new[] { Theme.Holly, Theme.Gold, Theme.Ice, Theme.Snow };
        var spacing = 9 * px;
        var count = (int)(width / spacing);
        if (count <= 0)
            return;

        var sag = 2 * px;
        float WireY(float x) => start.Y + sag * (1 - MathF.Abs(MathF.Sin((x - start.X) / spacing * MathF.PI)));

        // wire as a stepped line
        for (var x = 0f; x < width; x += px)
            dl.AddRectFilled(new Vector2(start.X + x, WireY(start.X + x)), new Vector2(start.X + x + px, WireY(start.X + x) + px), wire);

        for (var i = 0; i < count; i++)
        {
            var bx = MathF.Floor(start.X + spacing * (i + 0.5f));
            var by = MathF.Floor(WireY(bx) + px);
            var color = colors[(i + seed) % colors.Length];
            var twinkle = 0.55f + 0.45f * MathF.Max(0, MathF.Sin((float)time * 2.1f + i * 1.7f + seed));
            dl.AddRectFilled(new Vector2(bx, by), new Vector2(bx + 2 * px, by + px), wire);                        // cap
            dl.AddRectFilled(new Vector2(bx, by + px), new Vector2(bx + 2 * px, by + 4 * px), Theme.U32(color, twinkle)); // bulb
            dl.AddRectFilled(new Vector2(bx, by + px), new Vector2(bx + px, by + 2 * px), Theme.U32(Theme.Snow, 0.55f * twinkle)); // glint
        }
    }

    /// <summary>Gentle pixel snowfall across a rectangle (deterministic, stateless).</summary>
    public static void Snowfall(ImDrawListPtr dl, Vector2 min, Vector2 max, float px, double time, int flakes = 48)
    {
        var w = max.X - min.X;
        var h = max.Y - min.Y;
        for (var i = 0; i < flakes; i++)
        {
            var seed = Hash(i);
            var speed = 10f + Frac(seed * 1.73f) * 20f;
            var size = (i % 4 == 0) ? 2 * px : px;
            var x = Frac(seed * 0.618f) * w + MathF.Sin((float)time * 0.7f + i) * 6f;
            var y = (float)((time * speed + Frac(seed * 3.11f) * (h + 20)) % (h + 20)) - 10;
            x = MathF.Floor((x % w + w) % w / px) * px;
            y = MathF.Floor(y / px) * px;
            var alpha = 0.25f + Frac(seed * 5.3f) * 0.45f;
            var p = min + new Vector2(x, y);
            dl.AddRectFilled(p, p + new Vector2(size, size), Theme.U32(Theme.Snow, alpha));
        }
    }

    private static float Hash(int i)
    {
        var x = (uint)i * 2654435761u;
        x ^= x >> 15;
        x *= 2246822519u;
        x ^= x >> 13;
        return (x & 0xFFFF) / 65535f * 97.13f + i * 0.37f;
    }

    private static float Frac(float v) => v - MathF.Floor(v);
}
