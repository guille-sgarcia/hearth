using System;
using System.Collections.Generic;
using Godot;

namespace Hearth.View.Flora;

/// <summary>
/// Gathers leaf cards or limbs into one mesh. Plain arrays, so it can work on any thread; <see cref="Join"/> hands them to
/// the renderer. On each corner: colour r how far the wind moves it (metres, halved), g its own time, b how much sky it
/// sees, a its spray's shade; the second UV is its kind and the card's own number.
/// </summary>
public sealed class FoliageMesh
{
    readonly List<Vector3> _at = new(), _normal = new();
    readonly List<Vector2> _uv = new(), _own = new();
    readonly List<Color> _colour = new();
    readonly List<int> _index = new();
    readonly List<float> _root = new();

    public int Triangles => _index.Count / 3;
    public bool Empty => _index.Count == 0;

    /// <summary>
    /// A square of leaves: its middle, the way its top points, the way it faces, and the normals it is lit by (one at each
    /// corner, bent from <paramref name="light"/> toward the corner, so a crown is lit as a mass and not as cards).
    /// </summary>
    public void Card(Vector3 middle, Vector3 up, Vector3 face, float size, Vector3 light, float flex, float phase, float sky, float shade, int kind, float own, float round = 0.55f)
    {
        var right = up.Cross(face);
        right = right.LengthSquared() < 1e-5f ? Vector3.Right : right.Normalized();
        up = face.Cross(right).Normalized();
        var first = _at.Count;
        for (var i = 0; i < 4; i++)
        {
            float x = i is 1 or 2 ? 1 : -1, y = i > 1 ? 1 : -1;
            var out_ = (right * x + up * y) * 0.7071f;
            _at.Add(middle + (right * x + up * y) * size * 0.5f);
            _normal.Add((light + out_ * round).Normalized());
            _uv.Add(new Vector2(x * 0.5f + 0.5f, 0.5f - y * 0.5f));
            _own.Add(new Vector2(kind, own));
            _colour.Add(new Color(Mathf.Clamp(flex * 0.5f, 0, 1), phase, sky, shade));
        }
        foreach (var k in new[] { 0, 2, 1, 0, 3, 2 }) _index.Add(first + k);
    }

    /// <summary>
    /// A limb along <paramref name="points"/>, round, tapering by <paramref name="radius"/>. A <paramref name="plain"/> one is
    /// painted from the leaf sheet's solid wood, so a lighter tree is one surface and one draw.
    /// </summary>
    public void Limb(IReadOnlyList<Vector3> points, Func<float, float> radius, int sides, int kind, Func<Vector3, float> flex, float phase, float seam = 0, bool plain = false)
    {
        var first = _at.Count;
        var length = 0f;
        var side = Vector3.Zero;
        for (var i = 0; i < points.Count; i++)
        {
            if (i > 0) length += points[i].DistanceTo(points[i - 1]);
            var along = (points[Math.Min(i + 1, points.Count - 1)] - points[Math.Max(i - 1, 0)]).Normalized();
            if (i == 0) side = Mathf.Abs(along.Y) > 0.9f ? Vector3.Right : Vector3.Up;
            side = (side - along * side.Dot(along)).Normalized();
            var other = along.Cross(side);
            var r = radius(i / (float)(points.Count - 1));
            for (var k = 0; k <= sides; k++)
            {
                var (sin, cos) = Mathf.SinCos(k * Mathf.Tau / sides);
                var out_ = side * cos + other * sin;
                _at.Add(points[i] + out_ * r);
                _normal.Add(out_);
                _uv.Add(plain ? new Vector2(0.05f + 0.9f * Mathf.Abs(1 - 2f * k / sides), i % 2 == 0 ? 0.05f : 0.95f) : new Vector2(k / (float)sides * Mathf.Max(1, Mathf.Round(r * 8)) + seam, length));
                _own.Add(new Vector2(plain ? kind + 16 : kind, 0));
                _colour.Add(new Color(Mathf.Clamp(flex(points[i]) * 0.5f, 0, 1), phase, plain ? 0.75f : 1, 0));
            }
        }
        for (var i = 0; i + 1 < points.Count; i++)
            for (var k = 0; k < sides; k++)
            {
                int a = first + i * (sides + 1) + k, b = a + sides + 1;
                foreach (var v in new[] { a, a + 1, b, a + 1, b + 1, b }) _index.Add(v);
            }
    }

    /// <summary>Two crossed strips of solid wood on the leaf sheet: a far tree's trunk. (The kind is given as the wood's by a number past any leaf's.)</summary>
    public void Strip(Vector3 foot, Vector3 top, float girth, int kind)
    {
        foreach (var side in new[] { Vector3.Right, Vector3.Back })
        {
            var first = _at.Count;
            for (var i = 0; i < 4; i++)
            {
                float x = i is 1 or 2 ? 1 : -1, y = i > 1 ? 1 : 0;
                _at.Add(foot.Lerp(top, y) + side * x * girth * (1.2f - 0.5f * y));
                _normal.Add((side * x + new Vector3(0, 0.2f, 0) + side.Cross(Vector3.Up) * 0.6f).Normalized());
                _uv.Add(new Vector2(x * 0.45f + 0.5f, 0.95f - y * 0.9f));
                _own.Add(new Vector2(kind + 16, 0));
                _colour.Add(new Color(0, 0, 0.8f - 0.4f * y, 0.5f));
            }
            foreach (var k in new[] { 0, 2, 1, 0, 3, 2 }) _index.Add(first + k);
        }
    }

    /// <summary>The dark heart of a hedge or a bush: a box of its own leaves, so nothing shows through.</summary>
    public void Heart(Vector3 low, Vector3 high, int kind, float sky)
    {
        var mid = (low + high) / 2;
        foreach (var n in new[] { Vector3.Up, Vector3.Back, Vector3.Forward, Vector3.Left, Vector3.Right })
        {
            var right = Mathf.Abs(n.Y) > 0.5f ? Vector3.Right : Vector3.Up.Cross(n);
            var up = n.Cross(right);
            Vector3 half = (high - low) / 2, c = mid + n * half;
            float w = Mathf.Abs(right.Dot(half)), h = Mathf.Abs(up.Dot(half));
            var first = _at.Count;
            for (var i = 0; i < 4; i++)
            {
                float x = i is 1 or 2 ? 1 : -1, y = i > 1 ? 1 : -1;
                _at.Add(c + right * x * w + up * y * h);
                _normal.Add(n);
                // (The thick middle of a spray, where there are no gaps.)
                _uv.Add(new Vector2(0.5f + x * 0.16f, 0.5f - y * 0.16f));
                _own.Add(new Vector2(kind, 0.12f));
                _colour.Add(new Color(0, 0, sky, 0.5f));
            }
            foreach (var k in new[] { 0, 2, 1, 0, 3, 2 }) _index.Add(first + k);
        }
    }

    /// <summary>
    /// Another mesh, moved into place, for many plants drawn as one. A <paramref name="shade"/> replaces its own. A
    /// <paramref name="root"/> says where the plant it belongs to is and (w) which copy of it this is, for the shader to
    /// leave out at the wrong distance (<see cref="FloraShaders.Leaf"/>).
    /// </summary>
    public void Add(FoliageMesh other, Transform3D to, float? shade, Vector4? root = null)
    {
        var first = _at.Count;
        var turn = to.Basis.Inverse().Transposed();
        for (var i = 0; i < other._at.Count; i++)
        {
            _at.Add(to * other._at[i]);
            _normal.Add((turn * other._normal[i]).Normalized());
            _uv.Add(other._uv[i]);
            _own.Add(other._own[i]);
            var c = other._colour[i];
            _colour.Add(new Color(c.R, c.G, c.B, shade ?? c.A));
            if (root is { } r) { _root.Add(r.X); _root.Add(r.Y); _root.Add(r.Z); _root.Add(r.W); }
        }
        foreach (var k in other._index) _index.Add(first + k);
    }

    /// <summary>One mesh of these parts, each in its own material.</summary>
    public static ArrayMesh Join(params (FoliageMesh Part, Material Material)[] parts)
    {
        var mesh = new ArrayMesh();
        foreach (var (part, material) in parts) if (!part.Empty) part.Into(mesh, material);
        return mesh;
    }

    void Into(ArrayMesh mesh, Material material)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _at.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normal.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = _uv.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = _own.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colour.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = _index.ToArray();
        var format = (Mesh.ArrayFormat)0;
        if (_root.Count > 0)
        {
            arrays[(int)Mesh.ArrayType.Custom0] = _root.ToArray();
            format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: format);
        mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, material);
    }
}
