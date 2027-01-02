using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.People;

/// <summary>A bed as drawn: where to lie on it, and its duvet to lie under (null: none that can be lifted), with the surfaces that has as drawn.</summary>
public sealed record MadeBed(BedShape Shape, Duvet? Duvet, List<(MeshInstance3D Mesh, int Surface)> Aside)
{
    /// <summary>Edges of the duvet inside surfaces that stay (<see cref="People.Duvet.Strips"/>).</summary>
    public List<(MeshInstance3D Mesh, int Surface, int[] Triangles)> Strips { get; init; } = new();

    /// <summary>Measure a bed that stands in the world.</summary>
    public static MadeBed? Of(Node3D bed)
    {
        var surfaces = new List<IReadOnlyList<Vector3>>(); var of = new List<(MeshInstance3D, int)>();
        void Add(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } drawn && !node.HasMeta(DuvetView.StandIn))
            {
                var at = drawn.GlobalTransform;
                for (int s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    using var arrays = mesh.SurfaceGetArrays(s);
                    var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                    var faces = new Vector3[index.Length > 0 ? index.Length : points.Length];
                    for (int k = 0; k < faces.Length; k++) faces[k] = at * points[index.Length > 0 ? index[k] : k];
                    surfaces.Add(faces); of.Add((drawn, s));
                }
            }
            foreach (var child in node.GetChildren()) Add(child);
        }
        Add(bed);
        var x = bed.GlobalTransform.Basis.X;
        float turn = Mathf.Atan2(-x.Z, x.X);
        if (Duvet.Of(surfaces, turn) is { } duvet)
        {
            var aside = new List<(MeshInstance3D, int)>();
            foreach (int s in duvet.Aside) aside.Add(of[s]);
            return new MadeBed(duvet.Bed, duvet, aside) { Strips = duvet.Strips.ConvertAll(k => (of[k.Surface].Item1, of[k.Surface].Item2, k.Triangles)) };
        }
        var all = new List<Vector3>();
        foreach (var s in surfaces) all.AddRange(s);
        return BedShape.Of(all, turn) is { } shape ? new MadeBed(shape, null, new()) : null;
    }
}

/// <summary>
/// The cover over one sleeper as drawn (<see cref="Duvet"/>, <see cref="Covers"/>), in the bed's own duvet's material. While
/// it is there the bed's duvet as modelled is put away: its node hidden or, where a bed is one mesh, that mesh stood in for by
/// one without the duvet's surface. Freed, the bed is as it was.
/// </summary>
public sealed partial class DuvetView : MeshInstance3D
{
    /// <summary>Marks a node that stands in for a bed's mesh.</summary>
    public const string StandIn = "hearth_standin";

    readonly MadeBed _made;
    readonly Covers? _covers;
    readonly SkirtCloth? _skirt;
    readonly ArrayMesh _mesh = new();
    readonly List<(MeshInstance3D Mesh, Transform3D At)> _hidden = new();
    readonly List<Node> _standIns = new();
    readonly Godot.Collections.Array _arrays = new();
    readonly Material? _material;
    readonly Vector3[] _at, _normal;
    readonly Vector2[] _uv;
    readonly (Vector3 U, Vector3 V) _map;
    /// <summary>Seconds since the sleeper rose: the cover is turned down by then, and the made bed comes back.</summary>
    float _left = -1;
    const float Leaving = 0.65f;

    /// <summary>Over somebody who lies in the bed.</summary>
    public DuvetView(MadeBed made, Person person, bool asleep) : this(made, person)
    {
        _covers = new Covers(person.Figure!.Person);
        _covers.Restart(asleep);
        _skirt = person.Figure.Swings.OfType<SkirtCloth>().FirstOrDefault();
    }

    /// <summary>Nobody in it: <paramref name="person"/> makes the bed (<see cref="Air"/>).</summary>
    public DuvetView(MadeBed made, Person person)
    {
        Name = "Duvet";
        _made = made;
        Of = person;
        var duvet = made.Duvet!;
        var (mesh, surface) = made.Aside[0];
        _material = mesh.GetActiveMaterial(surface);
        _map = Map(mesh, surface, duvet);
        _at = new Vector3[duvet.At.Length]; _normal = new Vector3[_at.Length]; _uv = new Vector2[_at.Length];
        _arrays.Resize((int)Mesh.ArrayType.Max);
        _arrays[(int)Mesh.ArrayType.Index] = duvet.Index;
        CastShadow = ShadowCastingSetting.On;
        GIMode = GIModeEnum.Dynamic;
    }

    /// <summary>Who lies under it.</summary>
    public readonly Person Of;
    public bool Over(MadeBed made) => ReferenceEquals(made, _made);

    /// <summary>How the duvet's picture lies on it: u and v as they go across and along the bed.</summary>
    static (Vector3 U, Vector3 V) Map(MeshInstance3D mesh, int surface, Duvet duvet)
    {
        using var arrays = mesh.Mesh.SurfaceGetArrays(surface);
        var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
        if (uv.Length == 0) return default;
        var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var n = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        // Least squares over the points of the upper face, about their mean.
        double c = 0, mx = 0, mz = 0, mu = 0, mv = 0, xx = 0, xz = 0, zz = 0, xu = 0, zu = 0, xv = 0, zv = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < at.Length; i++)
            {
                if ((mesh.GlobalBasis * n[i]).Normalized().Y < 0.7f) continue;
                var p = duvet.In(mesh.GlobalTransform * at[i]);
                if (pass == 0) { c++; mx += p.X; mz += p.Z; mu += uv[i].X; mv += uv[i].Y; continue; }
                double x = p.X - mx, z = p.Z - mz, u = uv[i].X - mu, v = uv[i].Y - mv;
                xx += x * x; xz += x * z; zz += z * z; xu += x * u; zu += z * u; xv += x * v; zv += z * v;
            }
            if (c < 3) return default;
            if (pass == 0) { mx /= c; mz /= c; mu /= c; mv /= c; }
        }
        double det = xx * zz - xz * xz;
        if (Math.Abs(det) < 1e-9) return default;
        double ux = (xu * zz - zu * xz) / det, uz = (zu * xx - xu * xz) / det, vx = (xv * zz - zv * xz) / det, vz = (zv * xx - xv * xz) / det;
        return (new Vector3((float)ux, (float)uz, (float)(mu - ux * mx - uz * mz)), new Vector3((float)vx, (float)vz, (float)(mv - vx * mx - vz * mz)));
    }

    public override void _Ready()
    {
        TopLevel = true;
        GlobalTransform = Transform3D.Identity;
        PutAside();
    }

    void PutAside()
    {
        foreach (var mesh in _made.Aside.Select(a => a.Mesh).Concat(_made.Strips.Select(a => a.Mesh)).Distinct())
        {
            if (!IsInstanceValid(mesh)) continue;
            var gone = _made.Aside.Where(a => a.Mesh == mesh).Select(a => a.Surface).ToHashSet();
            if (gone.Count < mesh.Mesh.GetSurfaceCount())
            {
                var rest = new ArrayMesh();
                var stand = new MeshInstance3D { Name = mesh.Name + "_bare", CastShadow = mesh.CastShadow, GIMode = mesh.GIMode };
                var looks = new List<Material?>();
                for (int s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
                {
                    if (gone.Contains(s)) continue;
                    using var arrays = mesh.Mesh.SurfaceGetArrays(s);
                    var stripped = false;
                    foreach (var strip in _made.Strips)
                        if (strip.Mesh == mesh && strip.Surface == s)
                        {
                            var index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
                            if (index.Length == 0) index = Enumerable.Range(0, arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length).ToArray();
                            arrays[(int)Mesh.ArrayType.Index] = index.Where((_, i) => Array.BinarySearch(strip.Triangles, i / 3) < 0).ToArray();
                            stripped = true;
                        }
                    // (A throw that lies on the cover from edge to edge goes whole.)
                    if (stripped && arrays[(int)Mesh.ArrayType.Index].AsInt32Array().Length == 0) continue;
                    rest.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
                    looks.Add(mesh.GetActiveMaterial(s));
                }
                stand.Mesh = rest;
                for (int s = 0; s < looks.Count; s++) stand.SetSurfaceOverrideMaterial(s, looks[s]);
                // Picked and bumped into like the bed itself.
                foreach (string name in mesh.GetMetaList().Select(m => m.ToString())) stand.SetMeta(name, mesh.GetMeta(name));
                stand.SetMeta(StandIn, true);
                foreach (var child in mesh.GetChildren()) if (child is StaticBody3D) stand.AddChild(child.Duplicate());
                mesh.GetParent().AddChild(stand);
                stand.GlobalTransform = mesh.GlobalTransform;
                stand.VisibilityParent = mesh.VisibilityParent;
                _standIns.Add(stand);
            }
            _hidden.Add((mesh, mesh.GlobalTransform));
            mesh.Visible = false;
        }
    }

    /// <summary>The bed as it was, now.</summary>
    public void Release()
    {
        Restore();
        QueueFree();
    }

    public override void _ExitTree() => Restore();

    void Restore()
    {
        foreach (var (mesh, _) in _hidden) if (IsInstanceValid(mesh)) mesh.Visible = true;
        _hidden.Clear();
        foreach (var s in _standIns) if (IsInstanceValid(s)) s.QueueFree();
        _standIns.Clear();
    }

    /// <summary>The bed is still where it was, and nobody else has brought its own duvet back.</summary>
    public bool Holds => _hidden.TrueForAll(h => IsInstanceValid(h.Mesh) && h.Mesh.IsInsideTree() && !h.Mesh.Visible && h.Mesh.GlobalTransform == h.At);

    /// <summary>One frame. False when the sleeper is up and off the bed (<paramref name="on"/>: still sat on it), and it is to be as it was.</summary>
    public bool Step(Person person, bool lying, float dt, bool on = false)
    {
        if (!lying)
        {
            if (_left < 0) { _left = 0; _covers!.TurnDown(); }
            _left += dt;
            if (_left > Leaving && !on) return false;
        }
        else if (_left >= 0) { _left = -1; _covers!.Restart(false); }
        if (_covers!.Lay(_made.Duvet!, person.Puppet, dt, _skirt)) Draw();
        return true;
    }

    Airing? _airing;

    /// <summary>One frame of the bed being made: the cover goes with the hands that throw it, and lies smooth where they have been.</summary>
    public void Air(string move, float round, float done, bool over, Vector3 left, Vector3 right, Vector2 way, float dt)
    {
        var duvet = _made.Duvet!;
        _airing ??= new Airing();
        if (_airing.Step(duvet, move, round, done, over, left, right, way, dt)) { duvet.Lay(default, duvet.Start - 0.085f, 1, air: _airing); Draw(); }
    }

    void Draw()
    {
        var duvet = _made.Duvet!;
        Array.Copy(duvet.At, _at, _at.Length); Array.Copy(duvet.Normal, _normal, _normal.Length);
        for (int i = 0; i < _uv.Length; i++)
        {
            // (From the head's edge, not the headboard: the picture goes with the cover as it is drawn up.)
            var p = duvet.In(_at[i]);
            float z = p.Z - duvet.Edge + duvet.Start;
            _uv[i] = new Vector2(_map.U.X * p.X + _map.U.Y * z + _map.U.Z, _map.V.X * p.X + _map.V.Y * z + _map.V.Z);
        }
        _arrays[(int)Mesh.ArrayType.Vertex] = _at;
        _arrays[(int)Mesh.ArrayType.Normal] = _normal;
        _arrays[(int)Mesh.ArrayType.TexUV] = _uv;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, _arrays);
        _mesh.SurfaceSetMaterial(0, _material);
        Mesh ??= _mesh;
    }
}
