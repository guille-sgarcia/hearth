using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

/// <summary>One play mesh per room. The originals still own picking, bed measurements
/// and animation. Changing a piece invalidates only the room(s) it left and entered.</summary>
sealed class RoomFurniture
{
    readonly Dictionary<string, Batch> _rooms = new();

    public void KeepBatches(HashSet<Node> keep)
    {
        foreach (var room in _rooms.Values) keep.Add(room.Draw);
    }

    public void Sync(HouseholdView house, HouseholdModel model, IEnumerable<Room> rooms)
    {
        var groups = new Dictionary<string, List<Node3D>>();
        if (!LaneBatches.Off && System.Environment.GetEnvironmentVariable("EARLIER") == "0")
        foreach (var item in model.Furniture)
        {
            if (!house.Pieces.TryGetValue(item.Id, out var node) || Catalog.MountOf(item) == "wall") continue;
            var room = rooms.FirstOrDefault(r => r.Story == (item.Story ?? 0) && Geom.PointInPolygon(item.Position, r.Polygon));
            if (room == null) continue;
            if (!groups.TryGetValue(room.Id, out var list)) groups[room.Id] = list = new();
            list.Add(node);
        }
        foreach (var (id, old) in _rooms.ToArray())
        {
            if (groups.TryGetValue(id, out var current) && current.SequenceEqual(old.Nodes))
            {
                groups.Remove(id);
                continue;
            }
            old.Remove();
            _rooms.Remove(id);
        }
        foreach (var (id, nodes) in groups) _rooms[id] = new Batch(house, nodes);
    }

    public void Step(bool closed, double top, HashSet<string> active)
    {
        foreach (var room in _rooms.Values) room.Step(closed || room.Story > top, active);
    }

    // Position ranges of one piece in a material surface. In use its own nodes
    // take over. Collapse only its triangles, without re-uploading the room.
    sealed record SpanOfPiece(int Surface, int Offset, byte[] Positions);

    sealed class Member(Node3D node)
    {
        public readonly string Id = node.GetMeta("hearth_use").AsString();
        public readonly List<(MeshInstance3D Mesh, uint Layers)> Sources = new();
        public readonly List<SpanOfPiece> Spans = new();
        public bool Separate = true;

        public void ShowOriginal(bool show)
        {
            if (Separate == show) return;
            Separate = show;
            foreach (var (source, layers) in Sources)
                if (GodotObject.IsInstanceValid(source)) source.Layers = show ? layers : 0;
        }
    }

    static StandardMaterial3D? _paint;
    static StandardMaterial3D Paint => _paint ??= new StandardMaterial3D
    {
        ResourceName = "Room cloth and paint", VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = .7f,
    };

    sealed class Surface
    {
        public readonly HomeCopies.Gathered Data = new();
        public readonly List<Vector2> Uvs = new();
        public readonly List<(Member Item, int Start)> Starts = new();

        public void Add(Member item, MeshInstance3D source, int index, Transform3D at, bool plain, BaseMaterial3D mat)
        {
            if (Starts.Count == 0 || Starts[^1].Item != item) Starts.Add((item, Data.At.Count));
            using var arrays = source.Mesh.SurfaceGetArrays(index);
            int first = Data.At.Count;
            Data.Add(arrays, at, plain ? mat.AlbedoColor : Colors.White);
            if (!plain)
            {
                var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                if (uv.Length == Data.At.Count - first) Uvs.AddRange(uv);
                else while (Uvs.Count < Data.At.Count) Uvs.Add(Vector2.Zero);
            }
            if (mat.VertexColorUseAsAlbedo && arrays[(int)Mesh.ArrayType.Color].AsColorArray() is { Length: > 0 } colors)
                for (var i = 0; i < colors.Length; ++i) Data.Tint[first + i] = colors[i];
        }

        public int Finish(ArrayMesh mesh, Material material)
        {
            var vertices = CollectionsMarshal.AsSpan(Data.At);
            int surface = mesh.GetSurfaceCount(), longest = 0;
            for (int i = 0; i < Starts.Count; ++i)
            {
                var (item, first) = Starts[i];
                var end = i + 1 < Starts.Count ? Starts[i + 1].Start : vertices.Length;
                var positions = MemoryMarshal.AsBytes(vertices[first..end]).ToArray();
                item.Spans.Add(new(surface, first * 12, positions));
                longest = Math.Max(longest, positions.Length);
            }
            using var arrays = Data.Arrays();
            if (Uvs.Count > 0) arrays[(int)Mesh.ArrayType.TexUV] = Uvs.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: Mesh.ArrayFormat.FlagUseDynamicUpdate);
            mesh.SurfaceSetMaterial(surface, material);
            return longest;
        }
    }

    sealed class Batch
    {
        public readonly List<Node3D> Nodes;
        public readonly double Story;
        readonly List<Member> _members = new();
        readonly ArrayMesh _mesh = new();
        public readonly MeshInstance3D Draw;
        readonly byte[] _blank;

        public Batch(HouseholdView house, List<Node3D> nodes)
        {
            var probeTime = System.Diagnostics.Stopwatch.StartNew();

            Nodes = nodes;
            Story = nodes[0].GetMeta("hearth_story").AsDouble();
            var parts = new Dictionary<Material, Surface>();
            foreach (var node in nodes)
            {
                var item = new Member(node);
                var meshes = BuildKit.Meshes(node).Where(m => m.Mesh != null && m.Visible && m.Layers != 0).ToList();
                // Glass, lit shades and textures keep their own material and UVs.
                if (meshes.Any(m => m.Skin != null || m.Mesh.GetSurfaceCount() == 0 ||
                    Enumerable.Range(0, m.Mesh.GetSurfaceCount()).Any(i => m.GetActiveMaterial(i) is not BaseMaterial3D))) continue;
                foreach (var m in meshes)
                {
                    item.Sources.Add((m, m.Layers));
                    if (m.VisibilityRangeBegin > 0 || m.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly) continue;
                    var at = HomeCopies.Under(m, house);
                    for (var i = 0; i < m.Mesh.GetSurfaceCount(); ++i)
                    {
                        var mat = (BaseMaterial3D)m.GetActiveMaterial(i);
                        bool plain = mat.AlbedoTexture == null && !mat.EmissionEnabled && !mat.NormalEnabled &&
                            !mat.VertexColorUseAsAlbedo && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled &&
                            mat.CullMode == BaseMaterial3D.CullModeEnum.Back;
                        Material key = plain ? Paint : mat;
                        if (!parts.TryGetValue(key, out var surface)) parts[key] = surface = new();
                        surface.Add(item, m, i, at, plain, mat);
                    }
                }
                _members.Add(item);
            }
            int longest = 0;
            foreach (var (material, part) in parts) longest = Math.Max(longest, part.Finish(_mesh, material));
            _blank = new byte[longest];
            Draw = new MeshInstance3D { Mesh = _mesh, GIMode = GeometryInstance3D.GIModeEnum.Dynamic };
            house.AddChild(Draw);
            foreach (var member in _members) member.ShowOriginal(false);
            GD.Print($"TIMER game/src/Play/RoomFurniture.cs {probeTime.Elapsed.TotalMilliseconds:F2} ms");
        }

        public void Step(bool hidden, HashSet<string> active)
        {
            if (Draw.Visible == hidden) Draw.Visible = !hidden;
            if (hidden) return;
            foreach (var item in _members)
            {
                bool use = active.Contains(item.Id);
                if (use == item.Separate) continue;
                foreach (var span in item.Spans)
                    _mesh.SurfaceUpdateVertexRegion(span.Surface, span.Offset, use ? _blank.AsSpan(0, span.Positions.Length) : span.Positions.AsSpan());
                item.ShowOriginal(use);
            }
        }

        public void Remove()
        {
            foreach (var item in _members) item.ShowOriginal(true);
            Draw.Visible = false;
            Draw.QueueFree();
        }
    }
}
