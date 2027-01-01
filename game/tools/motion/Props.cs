using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.MotionTool;

/// <summary>The things in hand and set down in front, drawn on a contact sheet.</summary>
public static class Props
{
    static readonly Dictionary<string, List<(string Material, float[] Colour, List<Vector3> Faces)>> _known = new();

    public static List<(string Material, float[] Colour, List<Vector3> Faces)> Of(Tool tool)
    {
        if (_known.TryGetValue(tool.Model, out var known)) return known;
        var root = System.AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(root, "public/models"))) root = Path.GetDirectoryName(root)!;
        var path = tool.Model.StartsWith("building/") ? Path.Combine(root, "src/building/assets", tool.Model["building/".Length..]) : Path.Combine(root, "public/models", tool.Model);
        return _known[tool.Model] = tool.Part is { } part ? [.. Glb.Meshes(path, name => name.Contains(part)).Select(m => (m.Key, new[] { 0.15f, 0.3f, 0.25f }, m.Value.Select(v => v - Vector3.Up * ActClips.HandsetCentre).ToList()))] : Glb.Surfaces(path, null);
    }

    /// <summary>What a machine of the gym is touched by, at its makers' measures, for a sheet: boxes in the frame of whoever is at it.</summary>
    public static void Machine(Raster raster, string script, float round = 0)
    {
        if (!script.StartsWith("do ") && !script.StartsWith("act ")) return;
        var act = script[(script.IndexOf(' ') + 1)..].Replace(", new", "");
        var steel = new Rgb(0.45f, 0.5f, 0.55f); var pad = new Rgb(0.2f, 0.25f, 0.32f); var mat = new Rgb(0.3f, 0.5f, 0.48f);
        void Box(float x, float y, float z, float w, float h, float d, Rgb c) => raster.Box(new(x - w / 2, y - h / 2, z - d / 2), new(x + w / 2, y + h / 2, z + d / 2), c);
        // A door by its hinge (x, z), which way it reaches from there, its width and height and the height of its middle.
        void Leaf(float x, float z, int way, float wide, float high, float y, float most)
        {
            float turn = most * Answers.Door(act, round);
            for (int i = 0; i < 10; i++) { float far = wide * (i + 0.5f) / 10; Box(x + way * far * Mathf.Cos(turn), y, z - far * Mathf.Sin(turn), 0.045f, high, 0.045f, pad); }
        }
        switch (act)
        {
            case "treadmill walk": case "treadmill run": Box(0, -0.05f, 0.1f, 0.5f, 0.1f, 1.7f, pad); Box(0, 0.9f, script.EndsWith("walk, new") ? 0.34f : 0.52f, 0.74f, 0.03f, 0.03f, steel); break;
            case "bike": Box(0, 0.89f, 0, 0.2f, 0.06f, 0.24f, pad); Box(0, 0.45f, 0, 0.05f, 0.85f, 0.05f, steel); Box(0, 0.3f, 0.3f, 0.12f, 0.06f, 0.06f, steel); Box(0, 1.08f, 0.6f, 0.5f, 0.03f, 0.03f, steel); break;
            case "bench press": Box(0, 0.41f, -0.32f, 0.3f, 0.06f, 1.1f, pad); break;
            case "pull ups": Box(0, 2.2f, 0, 1.2f, 0.035f, 0.035f, steel); break;
            case "punch bag": Box(0, 1.1f, 0.80f, 0.32f, 1.1f, 0.32f, pad); break;
            case "open drum": case "fill drum": case "empty drum": case "shut drum": case "set dial":
                Box(0.10f, 0.15f, 0.84f, 0.62f, 0.26f, 0.57f, steel); Box(0.10f, 0.78f, 0.84f, 0.62f, 0.32f, 0.57f, steel); Box(-0.14f, 0.45f, 0.84f, 0.14f, 0.34f, 0.57f, steel); Box(0.34f, 0.45f, 0.84f, 0.14f, 0.34f, 0.57f, steel); Leaf(0.323f, 0.535f, -1, 0.44f, 0.4f, 0.44f, 1.9f); break;
            case "open fridge": case "take from fridge":
                foreach (var x in new[] { -0.45f, 0.21f }) Box(x, 0.9f, 0.94f, 0.03f, 1.7f, 0.56f, steel);
                foreach (var y in new[] { 0.62f, 0.9f, 1.21f }) Box(-0.12f, y, 0.95f, 0.62f, 0.02f, 0.45f, steel); Leaf(-0.452f, 0.638f, 1, 0.68f, 1.08f, 0.66f, 1.8f); break;
            case "yoga": case "yoga lunge": case "stretch down": Box(0, -0.01f, 0, 0.66f, 0.02f, 1.8f, mat); break;
        }
    }

    /// <summary>The bath and the toilet the visits are paid to (<see cref="MotionScript.Washroom"/>): the near rim only, or it would hide what goes on.</summary>
    public static void Washroom(Raster raster, string script)
    {
        var enamel = new Rgb(0.62f, 0.68f, 0.72f); var foam = new Rgb(0.85f, 0.9f, 0.95f);
        if (script.StartsWith("bathing"))
        {
            bool end = script.Contains("end");
            void Box(float x0, float x1, float y0, float y1, float z0, float z1, Rgb c) => raster.Box(end ? new(z0, y0, -x1) : new(x0, y0, z0), end ? new(z1, y1, -x0) : new(x1, y1, z1), c);
            Box(-0.85f, 0.85f, 0, 0.56f, -0.41f, -0.29f, enamel); Box(-0.85f, 0.85f, 0.50f, 0.56f, 0.29f, 0.41f, enamel);
            Box(-0.85f, -0.73f, 0, 0.56f, -0.29f, 0.29f, enamel); Box(0.73f, 0.85f, 0, 0.56f, -0.29f, 0.29f, enamel); Box(-0.73f, 0.73f, 0, 0.14f, -0.29f, 0.29f, foam);
        }
        if (script == "visit bike")
        {
            var steel = new Rgb(0.45f, 0.5f, 0.55f); var pad = new Rgb(0.2f, 0.25f, 0.32f);
            void Part(float x, float y0, float y1, float z0, float z1, Rgb c) => raster.Box(new(-x, y0, z0 - 0.22f), new(x, y1, z1 - 0.22f), c);
            Part(0.12f, 0.84f, 0.95f, -0.18f, 0.15f, pad); Part(0.03f, 0.10f, 0.84f, 0.05f, 0.15f, steel); Part(0.07f, 0.2f, 0.4f, 0.12f, 0.55f, steel); Part(0.03f, 0.4f, 1.06f, 0.57f, 0.68f, steel); Part(0.23f, 1.065f, 1.095f, 0.585f, 0.615f, steel); Part(0.25f, 0, 0.06f, -0.33f, -0.28f, steel); Part(0.25f, 0, 0.06f, 0.67f, 0.72f, steel);
        }
        if (script.StartsWith("visit treadmill"))
        {
            var steel = new Rgb(0.45f, 0.5f, 0.55f); var pad = new Rgb(0.2f, 0.25f, 0.32f);
            raster.Box(new(-0.38f, 0, -0.88f), new(0.38f, 0.18f, 0.88f), pad); foreach (int s in new[] { -1, 1 }) raster.Box(new(s * 0.34f - 0.02f, 1.06f, 0), new(s * 0.34f + 0.02f, 1.10f, 0.5f), steel);
        }
        if (script.StartsWith("toilet visit"))
        {
            raster.Box(new(-0.18f, 0, -0.16f), new(0.18f, 0.46f, 0.29f), enamel); raster.Box(new(-0.17f, 0.30f, -0.30f), new(0.17f, 0.805f, -0.13f), enamel);
        }
    }

    public static void Draw(Raster raster, Transform3D at, Tool tool)
    {
        foreach (var (_, colour, faces) in Of(tool))
        {
            var points = faces.Select(p => at * p).ToArray();
            var normals = new Vector3[points.Length];
            for (int i = 0; i + 2 < points.Length; i += 3) normals[i] = normals[i + 1] = normals[i + 2] = (points[i + 1] - points[i]).Cross(points[i + 2] - points[i]).Normalized();
            var c = new Rgb(colour[0], colour[1], colour[2]);
            raster.Draw(points, normals, Enumerable.Range(0, points.Length).ToArray(), _ => c, true);
        }
    }
}
