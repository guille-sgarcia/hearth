using System.Collections.Generic;
using Godot;
using Hearth.Core.Building;

namespace Hearth.View;

/// <summary>
/// What piece of furniture is under the pointer (the play picker of
/// <c>pick-object.ts</c>, reduced to the view's part): a ray from the camera
/// through the screen point against the city's collision, walked up to the
/// nearest node that carries a sim object id. Glass has no collision, so a
/// click goes through a window to the piece behind. Which pieces have actions
/// is the sim's to say. A piece placed in build mode (drawn by <c>HouseholdView</c>, not the baked lane)
/// carries its sim object id as <c>hearth_use</c> (<c>raised-</c> and the piece id) and is picked the same way.
/// </summary>
public static class LanePick
{
    /// <summary>
    /// What is seen at <paramref name="screen"/>: a piece (the sim object id), or the point that is hit, or neither. A hill or hollow of the
    /// yard has no collision of its own (<paramref name="lawn"/> says where they are): a hill hides what is behind it, and through the street's level, whose sheet
    /// still collides, one looks down into a hollow. <paramref name="lawned"/>: the point is on such ground.
    /// </summary>
    public static (string? Piece, Vector3? Point, bool Lawned) Look(Camera3D camera, Vector2 screen, LaneIndex lane, IReadOnlyList<FieldTerrain> lawn)
    {
        var from = camera.ProjectRayOrigin(screen);
        var way = camera.ProjectRayNormal(screen);
        var ground = TerrainGrid.Meet(lawn, new(from.X, from.Y, from.Z), new(way.X, way.Y, way.Z));
        using var hit = Ray(camera, screen, 120, lawn);
        var at = hit.Count == 0 ? (Vector3?)null : (Vector3)hit["position"];
        // (A hair's breadth: the foot of a piece stands in the grass.)
        if (ground is { } met && (at is not { } p || met.Far < p.DistanceTo(from) - .02f)) return (null, new((float)met.At.X, (float)met.At.Y, (float)met.At.Z), true);
        if (at is not { } point) return (null, null, false);
        return (point.DistanceTo(from) <= Arm ? PieceOf(hit, lane) : null, point, false);
    }

    /// <summary>No piece is picked from further off.</summary>
    const float Arm = 80;

    static string? PieceOf(Godot.Collections.Dictionary hit, LaneIndex lane)
    {
        if (hit["collider"].AsGodotObject() is not Node collider) return null;
        for (Node? at = collider; at is not null; at = at.GetParent())
        {
            if (at.HasMeta("hearth_use")) return at.GetMeta("hearth_use").AsString();
            var id = HearthMeta.Str(at, "hearth_id");
            if (id != "" && lane.Pieces.ContainsKey(id)) return id;
        }
        return null;
    }

    /// <summary>
    /// The first thing drawn under <paramref name="screen"/> on the world layer. What is hidden (the roof
    /// and walls the cutaway put away) is passed through: its collision stays for the camera and bodies,
    /// and every click into a cut-away house used to land on the invisible roof (seen in a play still:
    /// placed pieces and the floor inside could not be clicked from the play camera).
    /// </summary>
    public static Godot.Collections.Dictionary Ray(Camera3D camera, Vector2 screen, float reach = 120f, IReadOnlyList<FieldTerrain>? lawn = null)
    {
        var from = camera.ProjectRayOrigin(screen);
        var to = from + camera.ProjectRayNormal(screen) * reach;
        var space = camera.GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(from, to, LaneCollision.WorldLayer);
        var skip = new Godot.Collections.Array<Rid>();
        for (var tries = 0; ; tries++)
        {
            var hit = space.IntersectRay(query);
            if (hit.Count == 0 || tries >= 12 || hit["collider"].AsGodotObject() is not Node collider || Shown(collider) && !(OverHollow(hit, lawn) && !Furniture(collider))) return hit;
            skip.Add(hit["rid"].AsRid());
            query.Exclude = skip;
            hit.Dispose();
        }
    }

    /// <summary>A level sheet where the lawn lies lower than that. (The lane's file has two, neither drawn: the yards' at 0 and the fields' 5 cm under it.)</summary>
    static bool OverHollow(Godot.Collections.Dictionary hit, IReadOnlyList<FieldTerrain>? lawn)
    {
        if (lawn is not { Count: > 0 }) return false;
        var at = (Vector3)hit["position"];
        return Mathf.Abs(at.Y) < .08f && ((Vector3)hit["normal"]).Y > .99f && Occupy.TerrainHeight(lawn, at.X, at.Z) < -.001;
    }

    /// <summary>A seat or a table's top in a hollow may be at the street's level too.</summary>
    static bool Furniture(Node collider)
    {
        for (Node? at = collider; at is not null; at = at.GetParent())
            if (at.HasMeta("hearth_use") || at.HasMeta("hearth_build") || HearthMeta.Str(at, "hearth_id") != "") return true;
        return false;
    }

    /// <summary>Whether a collider is drawn: no hidden node between it and the root.</summary>
    static bool Shown(Node collider)
    {
        for (Node? at = collider; at is not null; at = at.GetParent())
            if (at is Node3D n3 && !n3.Visible) return false;
        return true;
    }
}
