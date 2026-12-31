using System;
using System.Threading.Tasks;
using Godot;

namespace Hearth.People.Surfaces;

/// <summary>
/// The fine patterns every person's surfaces share, drawn by code once and kept on the card once: the skin's
/// pores, the iris's fibres, the weaves of the cloth, the strands of hair and an old face's lines. They tile (or
/// are laid on by the face's own measurements), and they carry mipmaps, so a pattern too fine for the screen
/// fades to its mean instead of sparkling.
/// </summary>
public static class SurfaceMaps
{
    static readonly object Gate = new();
    static ImageTexture? _skin, _iris, _strands;
    static Texture2DArray? _weaves;

    /// <summary>Pores and fine creases, 4 cm to the tile: slope in RG (0.5 flat), how open in B, blotches in A.</summary>
    public static ImageTexture Skin => Once(ref _skin, DrawSkin);
    /// <summary>An iris seen from the front in the middle disc: fibres in R, crypts in G; the white's veins in B; a ragged ring in A.</summary>
    public static ImageTexture Iris => Once(ref _iris, DrawIris);
    /// <summary>Hair 4 cm across: single hairs in R, tufts in G, each hair's own number in B, how far it lies over the others in A.</summary>
    public static ImageTexture Strands => Once(ref _strands, DrawStrands);
    /// <summary>One weave a layer (<see cref="Weave"/>): slope in RG, thread height in B, how much the white cross threads show in A.</summary>
    public static Texture2DArray Weaves
    {
        get { lock (Gate) return _weaves ??= DrawWeaves(); }
    }

    /// <summary>The layers of <see cref="Weaves"/>.</summary>
    public static class Weave { public const int Plain = 0, Denim = 1, Knit = 2, Leather = 3, Jersey = 4, Count = 5; }

    /// <summary>The game closes: let go of them.</summary>
    public static void Drop()
    {
        // (A worker still drawing one holds the gate: then they are left.)
        if (!System.Threading.Monitor.TryEnter(Gate, 200)) return;
        try
        {
            foreach (var map in new Texture?[] { _skin, _iris, _strands, _weaves }) map?.Dispose();
            (_skin, _iris, _strands, _weaves) = (null, null, null, null);
        }
        finally { System.Threading.Monitor.Exit(Gate); }
    }

    static int _warmed;
    /// <summary>Draw them on a worker, once, ahead of the first figure's wanting them.</summary>
    public static void Warm()
    {
        if (System.Threading.Interlocked.Exchange(ref _warmed, 1) == 0) Beside.Run(Task.Run(() => { _ = Skin; _ = Weaves; _ = Strands; _ = Iris; }));
    }

    /// <summary>What they take on the card together, in bytes.</summary>
    public static long Bytes
    {
        get
        {
            long sum = 0;
            foreach (var t in new[] { Skin, Iris, Strands }) { using var image = t.GetImage(); sum += image.GetData().Length; }
            for (int i = 0; i < Weaves.GetLayers(); i++) { using var image = Weaves.GetLayerData(i); sum += image.GetData().Length; }
            return sum;
        }
    }

    static ImageTexture Once(ref ImageTexture? kept, Func<Image> draw)
    {
        lock (Gate)
        {
            if (kept is not null) return kept;
            var image = draw();
            kept = ImageTexture.CreateFromImage(image);
            Pictures.LetGo(image);
            return kept;
        }
    }

    // ------------------------------------------------------------ noise that tiles

    static float Hash(int x, int y, int seed)
    {
        uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
        h = (h ^ (h >> 13)) * 1274126177;
        return ((h ^ (h >> 16)) & 0xffffff) / 16777216f;
    }

    static int Mod(int a, int n) => ((a % n) + n) % n;

    /// <summary>Smooth noise over the unit square, <paramref name="nx"/> by <paramref name="ny"/> cells, repeating at its edges.</summary>
    static float Noise(float u, float v, int nx, int ny, int seed)
    {
        float x = u * nx, y = v * ny;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = Hash(Mod(ix, nx), Mod(iy, ny), seed), b = Hash(Mod(ix + 1, nx), Mod(iy, ny), seed);
        float c = Hash(Mod(ix, nx), Mod(iy + 1, ny), seed), d = Hash(Mod(ix + 1, nx), Mod(iy + 1, ny), seed);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }

    /// <summary>Scattered points, one a cell: how far the nearest and the next are (in cells), and the nearest one's number.</summary>
    static (float Near, float Next, float Id) Cells(float u, float v, int nx, int ny, int seed)
    {
        float x = u * nx, y = v * ny;
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float near = 9, next = 9, id = 0;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int cx = Mod(ix + i, nx), cy = Mod(iy + j, ny);
                float px = ix + i + 0.15f + 0.7f * Hash(cx, cy, seed), py = iy + j + 0.15f + 0.7f * Hash(cx, cy, seed + 1);
                float d = MathF.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                if (d < near) { next = near; near = d; id = Hash(cx, cy, seed + 2); }
                else if (d < next) next = d;
            }
        return (near, next, id);
    }

    static float Ease(float a, float b, float x)
    {
        float t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * (3 - 2 * t);
    }

    static byte Byte(float v) => (byte)Math.Clamp(v * 255 + 0.5f, 0, 255);

    /// <summary>
    /// A tile from its heights (metres) and two more channels: the slopes along x and y, halved about grey
    /// (a slope of 1 is white), then the two channels as they are.
    /// </summary>
    static Image Relief(int size, float metres, Func<float, float, (float Height, float B, float A)> at)
    {
        var h = new float[size * size]; var bytes = new byte[size * size * 4];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                var (height, b, a) = at((x + 0.5f) / size, (y + 0.5f) / size);
                h[y * size + x] = height;
                bytes[(y * size + x) * 4 + 2] = Byte(b); bytes[(y * size + x) * 4 + 3] = Byte(a);
            }
        });
        float per = size / metres / 2;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (h[y * size + Mod(x + 1, size)] - h[y * size + Mod(x - 1, size)]) * per;
                float dy = (h[Mod(y + 1, size) * size + x] - h[Mod(y - 1, size) * size + x]) * per;
                bytes[(y * size + x) * 4] = Byte(0.5f + 0.5f * dx); bytes[(y * size + x) * 4 + 1] = Byte(0.5f + 0.5f * dy);
            }
        var image = Image.CreateFromData(size, size, false, Image.Format.Rgba8, bytes);
        image.GenerateMipmaps();
        return image;
    }

    static Image Picture(int w, int h, Func<float, float, (float, float, float, float)> at)
    {
        var bytes = new byte[w * h * 4];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                var (r, g, b, a) = at((x + 0.5f) / w, (y + 0.5f) / h);
                int i = (y * w + x) * 4;
                bytes[i] = Byte(r); bytes[i + 1] = Byte(g); bytes[i + 2] = Byte(b); bytes[i + 3] = Byte(a);
            }
        });
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
        image.GenerateMipmaps();
        return image;
    }

    // ------------------------------------------------------------ the maps

    /// <summary>Skin is cut into small many-sided plates by fine creases, with a pore where some of them meet.</summary>
    static Image DrawSkin() => Relief(512, 0.04f, (u, v) =>
    {
        float wu = u + 0.006f * (Noise(u, v, 9, 9, 5) - 0.5f), wv = v + 0.006f * (Noise(u, v, 9, 9, 6) - 0.5f);
        var plates = Cells(wu, wv, 62, 62, 11);
        float crease = 1 - Ease(0.02f, 0.3f, plates.Next - plates.Near);
        var pore = Cells(wu, wv, 44, 44, 23);
        float open = pore.Id > 0.35f ? 1 - Ease(0.06f, 0.26f + 0.14f * pore.Id, pore.Near) : 0;
        float swell = Noise(u, v, 30, 30, 31) * 0.6f + Noise(u, v, 62, 62, 32) * 0.4f;
        float height = 0.00005f * swell - 0.000028f * crease - 0.00007f * open;
        float blotch = Noise(u, v, 5, 5, 41) * 0.45f + Noise(u, v, 11, 11, 42) * 0.35f + Noise(u, v, 37, 37, 43) * 0.2f;
        return (height, 1 - 0.75f * open - 0.25f * crease, blotch);
    });

    static Image DrawIris()
    {
        // The fibres: brightness by the angle, drawn finer and coarser, bending a little on the way out.
        return Picture(256, 256, (u, v) =>
        {
            float x = u * 2 - 1, y = v * 2 - 1, r = MathF.Sqrt(x * x + y * y);
            float turn = MathF.Atan2(y, x) / MathF.Tau + 0.5f;
            float bend = turn + 0.006f * MathF.Sin(r * 9 + 5 * Noise(turn, 0.5f, 14, 1, 71));
            float fine = Noise(bend, r * 0.25f, 150, 5, 72), broad = Noise(bend, r * 0.25f, 44, 3, 73);
            float fibre = 0.55f * fine + 0.45f * broad;
            fibre = Ease(0.2f, 0.85f, fibre);
            // The collarette, a ragged ring a third of the way out; inside it the fibres are shorter and closer.
            float ring = 0.47f + 0.05f * (Noise(turn, 0.5f, 22, 1, 74) - 0.5f);
            float collar = MathF.Exp(-MathF.Pow((r - ring) / 0.045f, 2));
            // Crypts: dark lozenges between the fibres, mostly beside the collarette.
            var pit = Cells(turn, r * 0.9f, 26, 7, 75);
            float crypt = pit.Id > 0.55f ? (1 - Ease(0.12f, 0.42f, pit.Near)) * Ease(0.36f, 0.5f, r) * (1 - Ease(0.72f, 0.9f, r)) : 0;
            // Folds that run round it near the edge, where it gathers as the pupil opens.
            float folds = 0.5f + 0.5f * MathF.Sin(r * 58 + 2.5f * Noise(turn, 0.5f, 9, 1, 76));
            fibre *= 1 - 0.16f * folds * Ease(0.6f, 0.8f, r);
            // The veins of the white: thin wandering lines, laid over the same square.
            float veins = 0;
            for (int k = 0; k < 3; k++)
            {
                float a = Noise(u, v, 5 + 4 * k, 9 + 6 * k, 81 + k) + 0.35f * Noise(u, v, 23, 27, 84 + k);
                veins = MathF.Max(veins, (1 - Ease(0.0f, 0.022f, MathF.Abs(a - 0.66f))) * (1 - 0.25f * k));
            }
            return (fibre, crypt, veins, collar);
        });
    }

    static Image DrawStrands() => Picture(256, 128, (u, v) =>
    {
        // 96 hairs across, each its own number, wandering a little sideways as it runs.
        float wander = 0.010f * (Noise(u, v, 6, 2, 91) - 0.5f) + 0.004f * (Noise(u, v, 24, 3, 92) - 0.5f);
        float x = (u + wander - MathF.Floor(u + wander)) * 96;
        int id = Math.Min(95, (int)x);
        float across = (x - MathF.Floor(x)) * 2 - 1;
        float round = MathF.Sqrt(MathF.Max(0, 1 - across * across * 0.9f));
        float own = Hash(id, 0, 93), over = Noise(v, own, 3, 7, 94);
        float hair = round * (0.62f + 0.38f * own);
        float tuft = Noise(u + wander, v, 13, 1, 95) * 0.6f + Noise(u + wander, v, 29, 2, 96) * 0.4f;
        return (hair, tuft, own, over);
    });

    static Texture2DArray DrawWeaves()
    {
        const int S = 256;
        // Plain weave: one thread over, one under, each thread its own thickness.
        (float, float, float) Plain(float u, float v)
        {
            const int n = 24;
            float x = u * n, y = v * n; int ix = (int)x, iy = (int)y;
            float cx = MathF.Sin(MathF.PI * (x - ix)), cy = MathF.Sin(MathF.PI * (y - iy));
            bool over = ((ix + iy) & 1) == 0;
            float warp = cx * (0.75f + 0.5f * Hash(ix, 0, 3)), weft = cy * (0.75f + 0.5f * Hash(iy, 1, 3));
            float height = over ? warp * (0.55f + 0.45f * cy) : weft * (0.55f + 0.45f * cx);
            return (height * 0.00011f, 0.45f + 0.55f * height, over ? 0 : 0.5f);
        }
        // Denim: the warp passes over three threads and under one, a step across at each row, so the ridges run aslant.
        (float, float, float) Denim(float u, float v)
        {
            const int n = 32;
            float x = u * n, y = v * n; int ix = (int)x, iy = (int)y;
            float cx = MathF.Sin(MathF.PI * (x - ix)), cy = MathF.Sin(MathF.PI * (y - iy));
            bool under = Mod(ix + iy, 4) == 0;
            float slub = 0.7f + 0.6f * Noise(u, v, n, 3, 15);
            float height = under ? 0.35f * cy : cx * slub * (0.72f + 0.28f * MathF.Sin(MathF.PI * Mod(ix + iy, 4) / 4f));
            return (height * 0.00016f, 0.35f + 0.65f * height, under ? 1 : 0.12f * (1 - cx));
        }
        // Knit: columns of stitches, each stitch two legs leaning together into a V.
        (float, float, float) Knit(float u, float v, int across, int down, float deep)
        {
            float x = u * across, y = v * down; int ix = (int)x;
            float fx = (x - ix) * 2 - 1, side = MathF.Abs(fx);
            float lean = y + side * 0.55f; float fy = lean - MathF.Floor(lean);
            float leg = MathF.Exp(-MathF.Pow((side - 0.48f) / 0.3f, 2)), stitch = MathF.Pow(MathF.Sin(MathF.PI * fy), 0.6f);
            float ply = 0.85f + 0.15f * MathF.Sin((fy * 2 + side * 3) * MathF.Tau);
            float height = leg * stitch * ply * (0.85f + 0.3f * Hash(ix, (int)lean, 19));
            return (height * deep, 0.3f + 0.7f * height, 0);
        }
        // Leather: pebbles of many sizes with creases between them.
        (float, float, float) Leather(float u, float v)
        {
            float wu = u + 0.02f * (Noise(u, v, 6, 6, 51) - 0.5f), wv = v + 0.02f * (Noise(u, v, 6, 6, 52) - 0.5f);
            var a = Cells(wu, wv, 22, 22, 53);
            float pebble = Ease(0.0f, 0.4f, a.Next - a.Near) * (0.7f + 0.5f * a.Id);
            return (pebble * 0.00016f + 0.00005f * Noise(u, v, 60, 60, 54), 0.45f + 0.55f * pebble, 0);
        }
        var layers = new Godot.Collections.Array<Image>
        {
            Relief(S, 0.012f, Plain), Relief(S, 0.016f, Denim), Relief(S, 0.032f, (u, v) => Knit(u, v, 8, 11, 0.00055f)),
            Relief(S, 0.02f, Leather), Relief(S, 0.012f, (u, v) => Knit(u, v, 14, 18, 0.00012f)),
        };
        var array = new Texture2DArray();
        array.CreateFromImages(layers);
        foreach (var image in layers) Pictures.LetGo(image);
        return array;
    }
}
