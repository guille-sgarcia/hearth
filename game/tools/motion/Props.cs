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
