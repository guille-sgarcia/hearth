using System;
using Godot;

namespace Hearth.People.Surfaces;

/// <summary>
/// Two channels packed the way the card reads them (BC5: each 4 x 4 block a pair of ends and sixteen steps between
/// them), mipmaps in it: a byte a pixel, where plain storage takes two and an RGBA image four.
/// </summary>
public static class Blocks
{
    public static Image TwoChannels(float[] red, float[] green, int width, int height)
    {
        var output = new System.IO.MemoryStream();
        var r = Bytes(red); var g = Bytes(green);
        int w = width, h = height;
        Span<byte> block = stackalloc byte[16]; Span<byte> packed = stackalloc byte[8];
        while (true)
        {
            for (int y = 0; y < h; y += 4)
                for (int x = 0; x < w; x += 4)
                    foreach (var from in new[] { r, g })
                    {
                        for (int j = 0; j < 4; j++)
                            for (int i = 0; i < 4; i++) block[j * 4 + i] = from[Math.Min(h - 1, y + j) * w + Math.Min(w - 1, x + i)];
                        Pack(block, packed);
                        output.Write(packed);
                    }
            if (w == 1 && h == 1) break;
            r = Half(r, w, h); g = Half(g, w, h);
            w = Math.Max(1, w / 2); h = Math.Max(1, h / 2);
        }
        return Image.CreateFromData(width, height, true, Image.Format.RgtcRg, output.ToArray());
    }

    static byte[] Bytes(float[] v)
    {
        var o = new byte[v.Length];
        for (int i = 0; i < v.Length; i++) o[i] = (byte)Math.Clamp(v[i] * 255 + 0.5f, 0, 255);
        return o;
    }

    static byte[] Half(byte[] v, int w, int h)
    {
        int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
        var o = new byte[nw * nh];
        for (int y = 0; y < nh; y++)
            for (int x = 0; x < nw; x++)
            {
                int x0 = Math.Min(w - 1, x * 2), x1 = Math.Min(w - 1, x * 2 + 1), y0 = Math.Min(h - 1, y * 2), y1 = Math.Min(h - 1, y * 2 + 1);
                o[y * nw + x] = (byte)((v[y0 * w + x0] + v[y0 * w + x1] + v[y1 * w + x0] + v[y1 * w + x1] + 2) / 4);
            }
        return o;
    }

    /// <summary>One channel's block: the greatest value, the least, and three bits a pixel for one of eight steps from one to the other.</summary>
    static void Pack(ReadOnlySpan<byte> block, Span<byte> to)
    {
        int lo = 255, hi = 0;
        foreach (var b in block) { lo = Math.Min(lo, b); hi = Math.Max(hi, b); }
        to[0] = (byte)hi; to[1] = (byte)lo;
        ulong bits = 0;
        if (hi > lo)
            for (int i = 0; i < 16; i++)
            {
                // Steps down from the greatest: 0 is it, 7 the least; stored as 0, 2..7, 1.
                int step = ((hi - block[i]) * 14 + (hi - lo)) / (2 * (hi - lo));
                int code = step == 0 ? 0 : step == 7 ? 1 : step + 1;
                bits |= (ulong)code << (i * 3);
            }
        for (int i = 0; i < 6; i++) to[2 + i] = (byte)(bits >> (i * 8));
    }
}
