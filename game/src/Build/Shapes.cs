using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.Build;

/// <summary>
/// Small mesh builders for the parts the kit has no file for: wall boxes cut round their
/// openings, floor slabs with stair holes, and stair blocks. Faces are wound for Godot
/// (clockwise from the front) from the normal they are given, so a caller never thinks
/// about winding.
/// </summary>
public sealed class Shapes
{
    readonly List<SurfaceTool> _surfaces = new();
    readonly List<Material> _materials = new();

    /// <summary>The surface for a material (one per material, made on first use).</summary>
    public SurfaceTool On(Material material)
    {
        var at = _materials.IndexOf(material);
        if (at >= 0) return _surfaces[at];
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        _surfaces.Add(st);
        _materials.Add(material);
        return st;
    }

    public bool Empty => _surfaces.Count == 0;

    public ArrayMesh Commit()
    {
        var mesh = new ArrayMesh();
        for (var i = 0; i < _surfaces.Count; i++)
        {
            _surfaces[i].GenerateTangents();
            _surfaces[i].Commit(mesh);
            mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, _materials[i]);
        }
        return mesh;
    }

    /// <summary>A sheet of paint or paper for a wall of the lane, with its arrays at hand for when the wall is cut (<see cref="Hearth.View.FoldingWall"/>).</summary>
    public MeshInstance3D Sheet()
    {
        var (mesh, arrays) = (new ArrayMesh(), new Godot.Collections.Array());
        for (var i = 0; i < _surfaces.Count; i++)
        {
            _surfaces[i].GenerateTangents();
            var one = _surfaces[i].CommitToArrays();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, one);
            mesh.SurfaceSetMaterial(i, _materials[i]);
            arrays.Add(one);
        }
        var sheet = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        sheet.SetMeta(Hearth.View.FoldingWall.ArraysOf, arrays);
        return sheet;
    }

    /// <summary>One triangle facing <paramref name="normal"/>, with UVs.</summary>
    public static void Tri(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Vector2 ua, Vector2 ub, Vector2 uc)
    {
        // Godot's front faces are clockwise seen from the front: the right-hand normal points away.
        if ((b - a).Cross(c - a).Dot(normal) > 0)
        {
            (b, c) = (c, b);
            (ub, uc) = (uc, ub);
        }
        st.SetNormal(normal);
        st.SetUV(ua);
        st.AddVertex(a);
        st.SetNormal(normal);
        st.SetUV(ub);
        st.AddVertex(b);
        st.SetNormal(normal);
        st.SetUV(uc);
        st.AddVertex(c);
    }

    /// <summary>A quad a-b-c-d (in order round its edge) facing <paramref name="normal"/>. UVs in metres along (a→b, a→d).</summary>
    public static void Quad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Vector2? uvA = null, Vector2? uvSize = null)
    {
        var o = uvA ?? Vector2.Zero;
        var size = uvSize ?? new Vector2(a.DistanceTo(b), a.DistanceTo(d));
        var ua = o;
        var ub = o + new Vector2(size.X, 0);
        var uc = o + size;
        var ud = o + new Vector2(0, size.Y);
        Tri(st, a, b, c, normal, ua, ub, uc);
        Tri(st, a, c, d, normal, ua, uc, ud);
    }

    /// <summary>An axis box from <paramref name="lo"/> to <paramref name="hi"/>, each side on the material the picker gives (null skips the side).</summary>
    public void Box(Vector3 lo, Vector3 hi, System.Func<Vector3, Material?> side)
    {
        var x0 = lo.X; var y0 = lo.Y; var z0 = lo.Z;
        var x1 = hi.X; var y1 = hi.Y; var z1 = hi.Z;
        void Face(Vector3 n, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 uv0, Vector2 uvSize)
        {
            var m = side(n);
            if (m != null) Quad(On(m), a, b, c, d, n, uv0, uvSize);
        }
        // UVs run in metres: along X (or Z) and up Y, so wall patterns line up piece to piece.
        Face(Vector3.Back, new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(x0, y0), new(x1 - x0, y1 - y0));
        Face(Vector3.Forward, new(x0, y0, z0), new(x1, y0, z0), new(x1, y1, z0), new(x0, y1, z0), new(x0, y0), new(x1 - x0, y1 - y0));
        Face(Vector3.Up, new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), new(x0, z0), new(x1 - x0, z1 - z0));
        Face(Vector3.Down, new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), new(x0, z0), new(x1 - x0, z1 - z0));
        Face(Vector3.Right, new(x1, y0, z0), new(x1, y0, z1), new(x1, y1, z1), new(x1, y1, z0), new(z0, y0), new(z1 - z0, y1 - y0));
        Face(Vector3.Left, new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), new(z0, y0), new(z1 - z0, y1 - y0));
    }

    /// <summary>
    /// A flat slab over the polygon between <paramref name="bottom"/> and <paramref name="top"/>, with
    /// holes (stair openings). Holes are cut by splitting the plan through each hole first, so every
    /// piece the clip leaves is a simple polygon Godot can triangulate.
    /// </summary>
    public void Slab(IReadOnlyList<Vec2> polygon, IReadOnlyList<IReadOnlyList<Vec2>> holes, float bottom, float top, Material material)
    {
        var pieces = new List<Vector2[]> { ToPlan(polygon) };
        foreach (var hole in holes)
        {
            var h = ToPlan(hole);
            if (h.Length < 3) continue;
            var cx = 0f;
            foreach (var p in h) cx += p.X;
            cx /= h.Length;
            var next = new List<Vector2[]>();
            foreach (var piece in pieces)
            {
                foreach (var half in new[] { HalfPlane(cx, true), HalfPlane(cx, false) })
                {
                    foreach (var cut in Geometry2D.IntersectPolygons(piece, half))
                    {
                        foreach (var kept in Geometry2D.ClipPolygons(cut, h)) next.Add(kept);
                    }
                }
            }
            pieces = next;
        }
        var st = On(material);
        foreach (var piece in pieces)
        {
            if (piece.Length < 3) continue;
            var tris = Geometry2D.TriangulatePolygon(piece);
            for (var i = 0; i + 2 < tris.Length; i += 3)
            {
                var a = piece[tris[i]];
                var b = piece[tris[i + 1]];
                var c = piece[tris[i + 2]];
                Tri(st, new(a.X, top, a.Y), new(b.X, top, b.Y), new(c.X, top, c.Y), Vector3.Up, a, b, c);
                Tri(st, new(a.X, bottom, a.Y), new(b.X, bottom, b.Y), new(c.X, bottom, c.Y), Vector3.Down, a, b, c);
            }
            // The edges: each side faces out of the piece.
            var ccw = !Geometry2D.IsPolygonClockwise(piece);
            for (var i = 0; i < piece.Length; i++)
            {
                var a = piece[i];
                var b = piece[(i + 1) % piece.Length];
                var dir = (b - a).Normalized();
                // Outward is to the right of a counter-clockwise edge in (x, z) as Godot reads the plan.
                var outward = ccw ? new Vector2(dir.Y, -dir.X) : new Vector2(-dir.Y, dir.X);
                var n = new Vector3(outward.X, 0, outward.Y);
                Quad(st, new(a.X, bottom, a.Y), new(b.X, bottom, b.Y), new(b.X, top, b.Y), new(a.X, top, a.Y), n);
            }
        }
    }

    static Vector2[] ToPlan(IReadOnlyList<Vec2> poly)
    {
        var points = new Vector2[poly.Count];
        for (var i = 0; i < poly.Count; i++) points[i] = new Vector2((float)poly[i].X, (float)poly[i].Z);
        return points;
    }

    static Vector2[] HalfPlane(float x, bool left)
    {
        const float far = 10000f;
        return left
            ? new[] { new Vector2(-far, -far), new Vector2(x, -far), new Vector2(x, far), new Vector2(-far, far) }
            : new[] { new Vector2(x, -far), new Vector2(far, -far), new Vector2(far, far), new Vector2(x, far) };
    }
}
