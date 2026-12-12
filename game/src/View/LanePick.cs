using Godot;

namespace Hearth.View;

/// <summary>
/// What piece of furniture is under the pointer (the play picker of
/// <c>pick-object.ts</c>, reduced to the view's part): a ray from the camera
/// through the screen point against the city's collision, walked up to the
/// nearest node that carries a sim object id. Glass has no collision, so a
/// click goes through a window to the piece behind. Which pieces have actions
/// is the sim's to say.
/// </summary>
public static class LanePick
{
    /// <summary>The sim object id under <paramref name="screen"/>, or null.</summary>
    public static string? At(Camera3D camera, Vector2 screen, LaneIndex lane, float reach = 80f)
    {
        var from = camera.ProjectRayOrigin(screen);
        var to = from + camera.ProjectRayNormal(screen) * reach;
        var space = camera.GetWorld3D().DirectSpaceState;
        var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, LaneCollision.WorldLayer));
        if (hit.Count == 0 || hit["collider"].AsGodotObject() is not Node collider) return null;
        for (Node? at = collider; at is not null; at = at.GetParent())
        {
            if (at is Node3D n3 && !n3.IsVisibleInTree()) return null;
            var id = HearthMeta.Str(at, "hearth_id");
            if (id != "" && lane.Pieces.ContainsKey(id)) return id;
        }
        return null;
    }
}
