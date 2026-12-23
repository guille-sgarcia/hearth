using Godot;
using Hearth.Anim;
using Hearth.MotionTool;
using Hearth.People.LookData;
using Hearth.People;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System;
using Xunit;

namespace Hearth.Tests.Anim;

/// <summary>Whoever sleeps lies on the bed they are in: every bed model of the game, read from its GLB.</summary>
public class BedTests(Xunit.Abstractions.ITestOutputHelper log)
{
    static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../.."));

    /// <summary>Where the repository keeps a model of the game: <c>game/models</c> is a copy that tools/sync-models.sh makes, not there on a fresh checkout.</summary>
    static string Source(string path) => Path.Combine(Root(), path.StartsWith("models/building/") ? "src/building/assets/" + path["models/building/".Length..] : "public/" + path);

    /// <summary>The triangles under a node of a GLB (plain floats, no compression), in the world, turned and moved as asked.</summary>
    static List<Vector3> Triangles(string path, string? id, float yaw = 0, Vector3 at = default)
    {
        var bytes = File.ReadAllBytes(Source(path));
        int n = BitConverter.ToInt32(bytes, 12), bin = 20 + n + 8;
        var j = JsonDocument.Parse(bytes.AsMemory(20, n)).RootElement;
        var nodes = j.GetProperty("nodes"); var views = j.GetProperty("bufferViews"); var accessors = j.GetProperty("accessors");
        static float[] Floats(JsonElement e) => e.EnumerateArray().Select(v => v.GetSingle()).ToArray();
        static int Int(JsonElement e, string name, int or = 0) => e.TryGetProperty(name, out var v) ? v.GetInt32() : or;
        var outp = new List<Vector3>();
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
            if (inside && node.TryGetProperty("mesh", out var mesh))
                foreach (var prim in j.GetProperty("meshes")[mesh.GetInt32()].GetProperty("primitives").EnumerateArray())
                {
                    var pos = View(prim.GetProperty("attributes").GetProperty("POSITION").GetInt32(), 12);
                    Assert.Equal(5126, pos.Type);
                    Vector3 P(int v) { int o = pos.At + v * pos.Stride; return m * new Vector3(BitConverter.ToSingle(bytes, o), BitConverter.ToSingle(bytes, o + 4), BitConverter.ToSingle(bytes, o + 8)); }
                    if (!prim.TryGetProperty("indices", out var ix)) { for (int v = 0; v < pos.Count; v++) outp.Add(P(v)); continue; }
                    int size = accessors[ix.GetInt32()].GetProperty("componentType").GetInt32() switch { 5125 => 4, 5123 => 2, _ => 1 };
                    var idx = View(ix.GetInt32(), size);
                    for (int k = 0; k < idx.Count; k++) { int o = idx.At + k * size; outp.Add(P(size == 4 ? BitConverter.ToInt32(bytes, o) : size == 2 ? BitConverter.ToUInt16(bytes, o) : bytes[o])); }
                }
            if (node.TryGetProperty("children", out var kids)) foreach (var k in kids.EnumerateArray()) Walk(k.GetInt32(), m, inside);
        }
        foreach (var r in j.GetProperty("scenes")[0].GetProperty("nodes").EnumerateArray()) Walk(r.GetInt32(), place, id is null);
        return outp;
    }

    public static readonly TheoryData<string, string?> Beds = new()
    {
        { "models/props/bedroom/single-bed.glb", null }, { "models/props/bedroom/double-bed.glb", null }, { "models/props/bedroom/loft-bed.glb", null }, { "models/building/bed.glb", null },
        { "models/cinder-lane.glb", "ash-bed" }, { "models/cinder-lane.glb", "birch-bed" }, { "models/cinder-lane.glb", "maple-bed" },
        { "models/cinder-lane.glb", "willow-bed" }, { "models/cinder-lane.glb", "moss-bed" }, { "models/cinder-lane.glb", "orchard-bed" },
    };

    [Theory]
    [MemberData(nameof(Beds))]
    public void ASleeperLiesOnTheBedWithTheirHeadOnThePillow(string path, string? id)
    {
        foreach (float yaw in new[] { 0f, 0.7f })
        {
            var faces = Triangles(path, id, yaw, new Vector3(1, 0.34f, 2));
            var bed = BedShape.Of(faces, yaw)!.Value;
            log.WriteLine($"{yaw} {bed}");
            // The head is where the board is (the loft bed's posts are level all round: where its pillow is).
            Assert.InRange(bed.Length, 1.4f, 2f);
            float tall = faces.Max(f => f.Y); var board = faces.Where(f => f.Y > tall - 0.02f).Aggregate(Vector3.Zero, (a, f) => a + f) / faces.Count(f => f.Y > tall - 0.02f);
            if (!path.Contains("loft")) Assert.True((new Vector2(board.X, board.Z) - bed.Head).Dot(new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw))) < 0.03f, "the head is not at the headboard");
            else Assert.True(bed.Pillow > bed.Top + 0.02f, "the head is not at the pillow");
            foreach (var look in new[] { "hoodie", "dress-slim", "dress-heavy", "mini" })
            {
                var parts = BodiesInMotionTests.Person(look);
                var m = new Mannequin(parts);
                var script = new MotionScript { Name = "bed", Seconds = 3, From = 0, To = 3, Bed = bed.Top - 0.34f, Ground = (_, _) => 0.34f, Drive = (p, t) =>
                {
                    if (t <= 0) p.SetPose(PoseKind.Sleep, 0);
                    var o = p.LieOn(bed, 0.34f);
                    p.MoveTo(o.X, o.Y, bed.Yaw);
                } };
                for (int f = 0; f < 60; f++) m.StepBody(script, f / 60f, 1 / 60f);
                m.Skin();
                var way = new Vector2(MathF.Sin(bed.Yaw), MathF.Cos(bed.Yaw));
                var body = m.Meshes.First(k => k.Name == "body");
                float Along(Vector3 p) => (new Vector2(p.X, p.Z) - bed.Head).Dot(way);
                float crown = body.At.Min(Along); float feet = body.At.Max(Along);
                float Low(int bone)
                {
                    float low = 9;
                    for (int v = 0; v < body.At.Length; v++) if (body.Bones[v * 4] == bone && body.Weights[v * 4] > 0.6f) low = MathF.Min(low, body.At[v].Y);
                    return low;
                }
float hips = 9;
                foreach (var k in m.Meshes) for (int v = 0; v < k.At.Length; v++) for (int w = 0; w < 4; w++) if (k.Bones[v * 4 + w] == Bone.Hips && k.Weights[v * 4 + w] > 0.5f) hips = MathF.Min(hips, k.At[v].Y);
                float chest = Low(Bone.Chest) - bed.Top, head = Low(Bone.Head) - bed.Pillow, foot = Low(Bone.FootL) - bed.Top;
                string where = $"{look} in {id ?? Path.GetFileName(path)}";
                log.WriteLine($"{where}: seat {(hips - bed.Top) * 1000:0} back {chest * 1000:0} foot {foot * 1000:0} mm over the top, head {head * 1000:0} over the pillow; crown {crown:0.00}, toes {feet:0.00} of {bed.Length:0.00} m");
                Assert.InRange(hips - bed.Top, -0.03f, 0.03f);
                Assert.InRange(chest, -0.03f, 0.02f);
                Assert.InRange(foot, -0.02f, 0.04f);
                // (On the build kit's bed the pillow is lower than the duvet: the head is not tipped back all the way.)
                Assert.InRange(head, -0.04f, bed.Pillow < bed.Top ? 0.06f : 0.02f);
                Assert.InRange(crown, 0, 0.12f);
                // (A mini is lain in with the legs long.)
                if (look != "mini") Assert.True(feet < bed.Length + 0.07f, $"{where}: the feet are {feet - bed.Length:0.00} m past the end");
            }
        }
    }
}
