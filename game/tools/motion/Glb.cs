using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Hearth.MotionTool;

/// <summary>Just enough of a GLB to stand a bed under a mannequin.</summary>
public static class Glb
{
    /// <summary>The surfaces under a node of a GLB, three points a triangle (plain floats, no compression), in the world, turned and moved as asked.</summary>
    public static List<(string Material, float[] Colour, List<Vector3> Faces)> Surfaces(string path, string? id, float yaw = 0, Vector3 at = default)
        => Read(path, id, yaw, at, null).Select(s => (s.Material, s.Colour, s.Faces)).ToList();

    /// <summary>Read selected meshes in world space in a single pass, retaining their node names.</summary>
    public static Dictionary<string, Vector3[]> Meshes(string path, Func<string, bool> include)
        => Read(path, null, 0, default, include).GroupBy(s => s.Node)
            .ToDictionary(g => g.Key, g => g.SelectMany(s => s.Faces).ToArray());

    static List<(string Node, string Material, float[] Colour, List<Vector3> Faces)> Read(
        string path, string? id, float yaw, Vector3 at, Func<string, bool>? include)
    {
        var bytes = File.ReadAllBytes(path);
        int n = BitConverter.ToInt32(bytes, 12), bin = 20 + n + 8;
        var j = JsonDocument.Parse(bytes.AsMemory(20, n)).RootElement;
        var nodes = j.GetProperty("nodes"); var views = j.GetProperty("bufferViews"); var accessors = j.GetProperty("accessors");
        static float[] Floats(JsonElement e) => e.EnumerateArray().Select(v => v.GetSingle()).ToArray();
        static int Int(JsonElement e, string name, int or = 0) => e.TryGetProperty(name, out var v) ? v.GetInt32() : or;
        var all = new List<(string, string, float[], List<Vector3>)>();
        var place = new Transform3D(new Basis(Vector3.Up, yaw), at);
        (int At, int Stride, int Type, int Count) View(int accessor, int size)
        {
            var a = accessors[accessor]; var v = views[a.GetProperty("bufferView").GetInt32()];
            return (bin + Int(v, "byteOffset") + Int(a, "byteOffset"), Int(v, "byteStride", size), a.GetProperty("componentType").GetInt32(), a.GetProperty("count").GetInt32());
        }
        void Walk(int i, Transform3D m, bool inside)
        {
            var node = nodes[i];
            if (node.TryGetProperty("matrix", out var mx)) { var f = Floats(mx); m *= new Transform3D(new Vector3(f[0], f[1], f[2]), new Vector3(f[4], f[5], f[6]), new Vector3(f[8], f[9], f[10]), new Vector3(f[12], f[13], f[14])); }
            else
            {
                var t = node.TryGetProperty("translation", out var tr) ? Floats(tr) : new float[] { 0, 0, 0 };
                var r = node.TryGetProperty("rotation", out var ro) ? Floats(ro) : new float[] { 0, 0, 0, 1 };
                var s = node.TryGetProperty("scale", out var sc) ? Floats(sc) : new float[] { 1, 1, 1 };
                m *= new Transform3D(new Basis(new Godot.Quaternion(r[0], r[1], r[2], r[3]).Normalized()).ScaledLocal(new Vector3(s[0], s[1], s[2])), new Vector3(t[0], t[1], t[2]));
            }
            inside |= node.TryGetProperty("extras", out var ex) && ex.TryGetProperty("hearth_id", out var hid) && hid.ValueEquals(id);
            var nodeName = node.TryGetProperty("name", out var key) ? key.GetString() ?? "" : "";
            if (inside && node.TryGetProperty("mesh", out var mesh) && (include == null || include(nodeName)))
                foreach (var prim in j.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var outp = new List<Vector3>();
                    string name = ""; var colour = new[] { 0.6f, 0.6f, 0.6f, 1f };
                    if (prim.TryGetProperty("material", out var mi))
                    {
                        var mat = j.GetProperty("materials")[mi.GetInt32()];
                        name = mat.GetProperty("name").GetString()!;
                        if (mat.TryGetProperty("pbrMetallicRoughness", out var pbr) && pbr.TryGetProperty("baseColorFactor", out var bc)) colour = Floats(bc);
                    }
                    all.Add((nodeName, name, colour, outp));
                    var pos = View(prim.GetProperty("attributes").GetProperty("POSITION").GetInt32(), 12);
                    if (pos.Type != 5126) throw new InvalidDataException(path + ": packed positions");
                    Vector3 P(int v) { int o = pos.At + v * pos.Stride; return m * new Vector3(BitConverter.ToSingle(bytes, o), BitConverter.ToSingle(bytes, o + 4), BitConverter.ToSingle(bytes, o + 8)); }
                    if (!prim.TryGetProperty("indices", out var ix)) { for (int v = 0; v < pos.Count; v++) outp.Add(P(v)); continue; }
                    int size = accessors[ix.GetInt32()].GetProperty("componentType").GetInt32() switch { 5125 => 4, 5123 => 2, _ => 1 };
                    var idx = View(ix.GetInt32(), size);
                    for (int k = 0; k < idx.Count; k++) { int o = idx.At + k * size; outp.Add(P(size == 4 ? BitConverter.ToInt32(bytes, o) : size == 2 ? BitConverter.ToUInt16(bytes, o) : bytes[o])); }
                }
            if (node.TryGetProperty("children", out var kids)) foreach (var k in kids.EnumerateArray()) Walk(k.GetInt32(), m, inside);
        }
        foreach (var r in j.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Walk(r.GetInt32(), place, id is null);
        return all;
    }
}
