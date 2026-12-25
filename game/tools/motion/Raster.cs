using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim.Look;

namespace Hearth.MotionTool;

/// <summary>A small software renderer (z-buffer, one light, four samples a pixel) and a PNG writer, for contact sheets with no GPU.</summary>
public sealed class Raster
{
    public readonly int W, H;
    readonly int _w, _h;
    readonly float[] _z;
    readonly float[] _c;
    /// <summary>What is seen at each sample (a triangle's tag: positive from its front, negative from its back, 0 nothing).</summary>
    public readonly int[] Seen;
    public int Wide => _w;
    public int High => _h;
    /// <summary>Samples to the metre at a distance.</summary>
    public float PerMetre(float distance) => _f / distance;
    Vector3 _eye, _right, _up, _back;
    float _f;

    public Raster(int w, int h)
    {
        W = w; H = h; _w = w * 2; _h = h * 2;
        _z = new float[_w * _h]; _c = new float[_w * _h * 3]; Seen = new int[_w * _h];
    }

    public void Look(Vector3 eye, Vector3 at, float fov = 30)
    {
        _eye = eye; _back = (eye - at).Normalized(); _right = Vector3.Up.Cross(_back).Normalized(); _up = _back.Cross(_right);
        _f = _h / 2f / MathF.Tan(fov * MathF.PI / 360);
        Array.Fill(_z, float.PositiveInfinity);
        Array.Clear(Seen);
        for (int i = 0; i < _c.Length; i += 3) { float g = 0.62f + 0.12f * (i / 3 / _w) / _h; _c[i] = g; _c[i + 1] = g * 1.01f; _c[i + 2] = g * 1.03f; }
    }

    Vector3 Eye(Vector3 p) { var d = p - _eye; return new Vector3(d.Dot(_right), d.Dot(_up), -d.Dot(_back)); }

    static readonly Vector3 Key = new Vector3(0.45f, 0.75f, 0.65f).Normalized();

    public void Draw(Vector3[] at, Vector3[] normal, int[] index, Func<int, Rgb> colour, bool twoSided, Func<int, int>? tag = null)
    {
        var v = new Vector3[at.Length];
        for (int i = 0; i < v.Length; i++) { var e = Eye(at[i]); v[i] = new Vector3(_w / 2f + e.X / e.Z * _f, _h / 2f - e.Y / e.Z * _f, e.Z); }
        var shade = new Vector3[at.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var c = colour(i);
            var n = normal[i];
            float l = MathF.Max(0, n.Dot(Key)), s = 0.34f + 0.16f * n.Y + 0.1f * MathF.Max(0, -n.Dot(Key));
            float k = l * 0.75f + s;
            shade[i] = new Vector3(MathF.Sqrt(c.R * k), MathF.Sqrt(c.G * k), MathF.Sqrt(c.B * k));
        }
        int bands = 8;
        Parallel.For(0, bands, band =>
        {
            int y0 = _h * band / bands, y1 = _h * (band + 1) / bands;
            for (int t = 0; t < index.Length; t += 3)
            {
                int ia = index[t], ib = index[t + 1], ic = index[t + 2];
                Vector3 a = v[ia], b = v[ib], c = v[ic];
                if (a.Z < 0.05f || b.Z < 0.05f || c.Z < 0.05f) continue;
                float area = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
                // (Godot's front is clockwise on screen: with y down that is a positive area.)
                bool back = area < 0;
                if (area == 0 || (back && !twoSided)) continue;
                int lo = Math.Max(y0, (int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)))), hi = Math.Min(y1 - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
                if (lo > hi) continue;
                int mark = tag is null ? 0 : back ? -tag(ia) : tag(ia);
                int xl = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X)))), xh = Math.Min(_w - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X))));
                for (int y = lo; y <= hi; y++)
                    for (int x = xl; x <= xh; x++)
                    {
                        float u = ((b.X - x) * (c.Y - y) - (c.X - x) * (b.Y - y)) / area, w = ((c.X - x) * (a.Y - y) - (a.X - x) * (c.Y - y)) / area, q = 1 - u - w;
                        if (u < 0 || w < 0 || q < 0) continue;
                        float z = u * a.Z + w * b.Z + q * c.Z;
                        int o = y * _w + x;
                        if (z >= _z[o]) continue;
                        _z[o] = z;
                        Seen[o] = mark;
                        var s = shade[ia] * u + shade[ib] * w + shade[ic] * q;
                        if (back) s *= 0.55f;
                        _c[o * 3] = s.X; _c[o * 3 + 1] = s.Y; _c[o * 3 + 2] = s.Z;
                    }
            }
        });
    }

    /// <summary>A flat box (a seat, a bed, a step), drawn as part of the scene.</summary>
    public void Box(Vector3 lo, Vector3 hi, Rgb colour)
    {
        var p = new List<Vector3>(); var n = new List<Vector3>(); var ix = new List<int>();
        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nn) { int i = p.Count; p.AddRange([a, b, c, d]); for (int k = 0; k < 4; k++) n.Add(nn); ix.AddRange([i, i + 1, i + 2, i, i + 2, i + 3]); }
        Face(new(lo.X, hi.Y, lo.Z), new(hi.X, hi.Y, lo.Z), new(hi.X, hi.Y, hi.Z), new(lo.X, hi.Y, hi.Z), Vector3.Up);
        Face(new(lo.X, lo.Y, hi.Z), new(lo.X, hi.Y, hi.Z), new(hi.X, hi.Y, hi.Z), new(hi.X, lo.Y, hi.Z), Vector3.Back);
        Face(new(hi.X, lo.Y, lo.Z), new(hi.X, lo.Y, hi.Z), new(hi.X, hi.Y, hi.Z), new(hi.X, hi.Y, lo.Z), Vector3.Right);
        Face(new(lo.X, lo.Y, lo.Z), new(lo.X, hi.Y, lo.Z), new(lo.X, hi.Y, hi.Z), new(lo.X, lo.Y, hi.Z), Vector3.Left);
        Face(new(lo.X, lo.Y, lo.Z), new(hi.X, lo.Y, lo.Z), new(hi.X, hi.Y, lo.Z), new(lo.X, hi.Y, lo.Z), Vector3.Forward);
        Draw(p.ToArray(), n.ToArray(), ix.ToArray(), _ => colour, true);
    }

    /// <summary>The picture into a sheet's cell.</summary>
    public void Into(byte[] sheet, int sheetW, int ox, int oy)
    {
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                for (int k = 0; k < 3; k++)
                {
                    float s = _c[((y * 2) * _w + x * 2) * 3 + k] + _c[((y * 2) * _w + x * 2 + 1) * 3 + k] + _c[((y * 2 + 1) * _w + x * 2) * 3 + k] + _c[((y * 2 + 1) * _w + x * 2 + 1) * 3 + k];
                    sheet[((oy + y) * sheetW + ox + x) * 3 + k] = (byte)Math.Clamp(s / 4 * 255, 0, 255);
                }
    }

    public static void Png(string path, byte[] rgb, int w, int h)
    {
        using var file = File.Create(path);
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var head = new byte[13];
        Big(head, 0, w); Big(head, 4, h); head[8] = 8; head[9] = 2;
        Chunk("IHDR", head);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, true))
            for (int y = 0; y < h; y++) { z.WriteByte(0); z.Write(rgb, y * w * 3, w * 3); }
        Chunk("IDAT", packed.ToArray());
        Chunk("IEND", []);

        static void Big(byte[] b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
        void Chunk(string type, byte[] data)
        {
            var b = new byte[data.Length + 12];
            Big(b, 0, data.Length);
            for (int i = 0; i < 4; i++) b[4 + i] = (byte)type[i];
            data.CopyTo(b, 8);
            uint c = 0xffffffff;
            for (int i = 4; i < b.Length - 4; i++) { c ^= b[i]; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xedb88320 ^ (c >> 1) : c >> 1; }
            Big(b, b.Length - 4, (int)~c);
            file.Write(b);
        }
    }
}
