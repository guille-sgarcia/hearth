using System.Collections.Generic;
using Godot;

namespace Hearth.Play;

/// <summary>What the people need to know of the pieces as they are drawn, read off the models once.</summary>
public partial class PeopleView
{
    readonly Dictionary<string, (ulong Node, bool Lid, Vector3? Screen)> _drawnAs = new();
    /// <summary>The middle of a model's picture in its mesh, by the mesh.</summary>
    static readonly Dictionary<ulong, Vector3> Pictures = new();

    (ulong Node, bool Lid, Vector3? Screen) DrawnAs(string id)
    {
        if (Beds?.Drawn(id) is not { } node) return default;
        if (_drawnAs.TryGetValue(id, out var had) && had.Node == node.GetInstanceId()) return had;
        return _drawnAs[id] = (node.GetInstanceId(), node.FindChild("Lid", true, false) != null, Picture(node) is { } at ? node.GlobalTransform.AffineInverse() * at : null);
    }

    /// <summary>A grill with a lid to lift (one of brick has none).</summary>
    bool Lidded(string id) => DrawnAs(id).Lid;

    /// <summary>The middle of a television's picture (world): the contact point <c>screen</c> of its model.</summary>
    Vector3? ScreenOf(string id) => DrawnAs(id).Screen is { } at && Beds?.Drawn(id) is { } node ? node.GlobalTransform * at : null;

    /// <summary>Found by the names the sets' makers give the glass, so that any set on the shelf is looked at where its picture is.</summary>
    static Vector3? Picture(Node node)
    {
        if (node is MeshInstance3D { Mesh: ArrayMesh mesh } shown)
        {
            if (Pictures.TryGetValue(mesh.GetInstanceId(), out var known)) return shown.GlobalTransform * known;
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            {
                if (mesh.SurfaceGetMaterial(i)?.ResourceName is not ("WarmPicture" or "tv_screen" or "dark_glass")) continue;
                using var arrays = mesh.SurfaceGetArrays(i);
                var points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                if (points.Length == 0) continue;
                var box = new Aabb(points[0], Vector3.Zero);
                foreach (var p in points) box = box.Expand(p);
                Pictures[mesh.GetInstanceId()] = box.GetCenter();
                return shown.GlobalTransform * box.GetCenter();
            }
        }
        foreach (var child in node.GetChildren()) if (Picture(child) is { } at) return at;
        return null;
    }
}
