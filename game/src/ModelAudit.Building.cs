using Godot;
using Hearth.View;
using System;
using System.IO;
using System.Linq;

namespace Hearth;

public partial class ModelAudit
{
    static void RequireLevels(string name, int near, int far, double limit)
    {
        if (far >= near || far <= 0) throw new InvalidDataException($"{name} missing levels");
        if (far > near * limit) throw new InvalidDataException($"{name} coarse share {far}/{near} exceeds {limit}");
    }

    void CheckBuilding(string path, double limit)
    {
        var scene = GD.Load<PackedScene>("res://models/shells/" + Path.GetFileName(path));
        var root = scene.Instantiate<Node3D>();
        AddChild(root);
        try
        {
            if (Path.GetFileName(path) == "police-station.glb")
            {
                var (rooms, facade, frontage, _) = StationShell.Prepare(root, null);
                foreach (var group in new[] { "Rooms", "WallArt", "Grille" })
                    if (((Node3D)root.FindChild(group, true, false)).IsVisibleInTree())
                        throw new InvalidDataException($"{group} visible outside");
                // What goes away when the station opens must not stay behind in the bounced light.
                var closed = new[] { facade, frontage }.SelectMany(part => part.FindChildren("*", "GeometryInstance3D", true, false).Append(part)).OfType<GeometryInstance3D>().ToList();
                if (closed.Count == 0) throw new InvalidDataException("the closed station has no meshes");
                foreach (var mesh in closed)
                    if (mesh.GIMode != GeometryInstance3D.GIModeEnum.Dynamic)
                        throw new InvalidDataException($"{mesh.Name} of the closed station is kept in the bounced light");
            }
            else if (root.FindChild("Rooms", true, false) is Node3D { Visible: true })
                throw new InvalidDataException("Rooms visible outside");
            foreach (var m in root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            {
                CheckLevels(m, limit);
            }

            // Rebuild a real group without index levels, as a broken import
            // would. The same inspection must reject it even with paint intact.
            var source = root.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().First();
            using var flat = new ArrayMesh();
            flat.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, source.Mesh.SurfaceGetArrays(0));
            flat.SurfaceSetMaterial(0, source.GetActiveMaterial(0));
            var fixture = new MeshInstance3D { Mesh = flat, Name = "NoLevels" };
            try { CheckLevels(fixture, limit); }
            catch (InvalidDataException ex) when (ex.Message.Contains("missing levels")) { return; }
            finally { fixture.Free(); }
            throw new InvalidDataException("building without levels passed");
        }
        finally { root.Free(); }
    }

    static void CheckLevels(MeshInstance3D m, double limit)
    {
        var surfaces = m.Mesh.Get("_surfaces").AsGodotArray();
        int near = 0, far = 0;
        for (int i = 0; i < surfaces.Count; i++)
        {
            var data = surfaces[i].AsGodotDictionary();
            var count = data["index_count"].AsInt32();
            var arrays = m.Mesh.SurfaceGetArrays(i);
            var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            var mat = (BaseMaterial3D)m.GetActiveMaterial(i);
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (data.ContainsKey("lods"))
            {
                var lods = data["lods"].AsGodotArray();
                if (lods.Count > 0)
                {
                    var bytes = lods[lods.Count-1].AsByteArray();
                    int stride = data["vertex_count"].AsInt32() > 65536 ? 4 : 2;
                    indices = Enumerable.Range(0, bytes.Length / stride).Select(j =>
                        stride == 4 ? BitConverter.ToInt32(bytes, j*4) : BitConverter.ToUInt16(bytes, j*2)).ToArray();
                }
            }
            if (indices.Length == 0 || indices.Length % 3 != 0) throw new InvalidDataException("broken coarse surface");
            bool Painted(int j) => colors[j].R < .96f || colors[j].G < .96f || colors[j].B < .96f;
            if (mat.AlbedoTexture == null && (i == 0 || colors.Any(c => c.R < .96f || c.G < .96f || c.B < .96f)) &&
                (!mat.VertexColorUseAsAlbedo || colors.Length == 0 || !indices.Any(Painted)))
                throw new InvalidDataException($"{m.Name} white surface {i}");
            near += count;
            far += indices.Length;
        }
        GD.Print($"Building {m.Name}: {far/3} of {near/3}");
        RequireLevels(m.Name.ToString(), near, far, limit);
    }
}
