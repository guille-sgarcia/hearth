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
        return _known[tool.Model] = Glb.Surfaces(Path.Combine(root, "public/models", tool.Model), null);
    }

    /// <summary>What a machine of the gym is touched by, at its makers' measures, for a sheet: boxes in the frame of whoever is at it.</summary>
    public static void Machine(Raster raster, string script)
    {
        if (!script.StartsWith("do ") && !script.StartsWith("act ")) return;
        var act = script[(script.IndexOf(' ') + 1)..].Replace(", new", "");
        var steel = new Rgb(0.45f, 0.5f, 0.55f); var pad = new Rgb(0.2f, 0.25f, 0.32f); var mat = new Rgb(0.3f, 0.5f, 0.48f);
        void Box(float x, float y, float z, float w, float h, float d, Rgb c) => raster.Box(new(x - w / 2, y - h / 2, z - d / 2), new(x + w / 2, y + h / 2, z + d / 2), c);
        switch (act)
        {
            case "treadmill walk": case "treadmill run": Box(0, -0.05f, 0.1f, 0.5f, 0.1f, 1.7f, pad); Box(0, 0.9f, script.EndsWith("walk, new") ? 0.34f : 0.52f, 0.74f, 0.03f, 0.03f, steel); break;
            case "bike": Box(0, 0.89f, 0, 0.2f, 0.06f, 0.24f, pad); Box(0, 0.45f, 0, 0.05f, 0.85f, 0.05f, steel); Box(0, 0.3f, 0.3f, 0.12f, 0.06f, 0.06f, steel); Box(0, 1.08f, 0.6f, 0.5f, 0.03f, 0.03f, steel); break;
            case "bench press": Box(0, 0.41f, -0.32f, 0.3f, 0.06f, 1.1f, pad); break;
            case "pull ups": Box(0, 2.2f, 0, 1.2f, 0.035f, 0.035f, steel); break;
            case "punch bag": Box(0, 1.1f, 0.80f, 0.32f, 1.1f, 0.32f, pad); break;
            case "yoga": case "yoga lunge": case "stretch down": Box(0, -0.01f, 0, 0.66f, 0.02f, 1.8f, mat); break;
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
