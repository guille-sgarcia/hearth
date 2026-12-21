using Godot;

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
    /// <summary>The sim object id under <paramref name="screen"/>, or null.</summary>
    public static string? At(Camera3D camera, Vector2 screen, LaneIndex lane, float reach = 80f)
    {
        using var hit = Ray(camera, screen, reach);
        if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node collider) return null;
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
    public static Godot.Collections.Dictionary Ray(Camera3D camera, Vector2 screen, float reach = 120f)
    {
        var from = camera.ProjectRayOrigin(screen);
        var to = from + camera.ProjectRayNormal(screen) * reach;
        var space = camera.GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(from, to, LaneCollision.WorldLayer);
        var skip = new Godot.Collections.Array<Rid>();
        for (var tries = 0; ; tries++)
        {
            var hit = space.IntersectRay(query);
            if (hit.Count == 0 || tries >= 12 || hit["collider"].AsGodotObject() is not Node collider || Shown(collider)) return hit;
            skip.Add(hit["rid"].AsRid());
            query.Exclude = skip;
            hit.Dispose();
        }
    }

    /// <summary>Whether a collider is drawn: no hidden node between it and the root.</summary>
    static bool Shown(Node collider)
    {
        for (Node? at = collider; at is not null; at = at.GetParent())
            if (at is Node3D n3 && !n3.Visible) return false;
        return true;
    }
}
