using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;

namespace Hearth.Build;

public partial class HouseholdView
{
    // This is the plot's free landscaping. It follows the door and gives way to a path or hedge
    // the player lays. Build a single mesh for the stonework, with one surface per material.
    void AddFrontWalk(Node3D yard, HouseholdModel model, Structure lot, PlotDoor door)
    {
        var inside = new Vector3((float)door.Inside.X, 0, (float)door.Inside.Z);
        var outside = new Vector3((float)door.Outside.X, 0, (float)door.Outside.Z);
        var outward = (outside - inside).Normalized();
        var side = new Vector3(outward.Z, 0, -outward.X);
        var sill = inside + .75f * outward;
        var bottom = -(float)(model.Foundation?.Height ?? 0);
        var stone = Plain("step", Color.FromHtml("#bcab92"));
        var light = Plain("flagstone", Color.FromHtml("#d6c6b0"));
        var shapes = new Shapes();
        void Block(Vector3 center, Vector3 size, float top, Material finish)
        {
            var half = size.Abs() / 2;
            shapes.Box(center - half + Vector3.Up * bottom, center + half + Vector3.Up * top, _ => finish);
        }
        // Out on a shaped lawn the paving is laid over it, and what is planted stands on it.
        bool shaped = _lawn is { Count: > 0 };
        var laid = new Laid(model, _lawn);
        Vector3 OnLawn(Vector3 at) => shaped ? at + Vector3.Up * (YardHeight(model, new Vec2(at.X, at.Z), _lawn) - bottom) : at;
        void Flag(Vector3 center, Vector3 dir, float run, Material finish)
        {
            if (shaped) laid.Add(new Vec2(center.X - dir.X * run / 2, center.Z - dir.Z * run / 2), new Vec2(center.X + dir.X * run / 2, center.Z + dir.Z * run / 2), .61, .045f, finish);
            else Block(center, dir.Abs() * run + new Vector3(dir.Z, 0, -dir.X).Abs() * .61f, bottom + .045f, finish);
        }
        var rise = (float)Stories.FinishedFloorY(0);
        Block(sill + outward * .29f, side.Abs() * 1.85f + outward.Abs() * .63f, rise - .025f, light);
        Block(sill + outward * .76f, side.Abs() * 2.04f + outward.Abs() * .33f, (bottom + rise) / 2, stone);
        if (!(model.Yard?.Paths.Count > 0))
        {
            var start = sill + outward * .94f;
            void Pave(Vector3 end)
            {
                var length = start.DistanceTo(end);
                if (length < .15f) return;
                var dir = (end - start).Normalized();
                var count = Mathf.Max(1, Mathf.RoundToInt(length / .55f));
                var run = length / count;
                var width = new Vector3(dir.Z, 0, -dir.X);
                for (var i = 0; i < count; i++)
                {
                    var mid = start + dir * ((i + .5f) * run);
                    Flag(mid - width * .32f, dir, run - .033f, i % 3 == 0 ? stone : light);
                    Flag(mid + width * .32f, dir, run - .033f, i % 3 == 1 ? stone : light);
                }
                start = end;
            }
            // A side or rear door goes round the house before turning towards the lane.
            if (outward.Z < .5f)
            {
                var west = outward.X < -.5f || (outward.X < .5f && start.X < (lot.MinX + lot.MaxX) / 2);
                Pave(new Vector3((float)(west ? lot.MinX + .65 : lot.MaxX - .65), 0, start.Z));
            }
            Pave(new Vector3(start.X, 0, -10.8f));
        }
        if (model.Yard?.Hedges?.Count is not > 0 && model.Yard?.Fences?.Count is not > 0 && outward.Z > .9f &&
            model.Yard?.Paths.Count is not > 0 && model.Yard?.Plant == null)
        {
            // Leave the walk clear. An irregular bank of foliage at each corner
            // gives the planters a backdrop and yields to the owner's landscaping.
            var leaf = Plain("laurel", Color.FromHtml("#486438"));
            var tips = Plain("laurel-tips", Color.FromHtml("#708b46"));
            var bloom = Plain("rose", Color.FromHtml("#df9485"));
            void Bush(Vector3 root, float radius, Material material)
            {
                var top = root + Vector3.Up * radius;
                Vector3 Rim(int i) => root + radius * new Vector3(Mathf.Cos(i * Mathf.Pi / 4), .46f, Mathf.Sin(i * Mathf.Pi / 4));
                for (int i = 0; i < 8; i++)
                {
                    var a = Rim(i);
                    var b = Rim(i + 1);
                    var normal = (b - top).Cross(a - top).Normalized();
                    Shapes.Tri(shapes.On(material), top, a, b, normal, Vector2.Up, Vector2.Zero, Vector2.Right);
                    Shapes.Tri(shapes.On(material), root, a, b, (a + b - root * 2).Normalized(), Vector2.Up, Vector2.Zero, Vector2.Right);
                }
            }
            foreach (int sign in new[] { -1, 1 })
            {
                var corner = OnLawn(sill + side * (3.57f * sign) + outward * .39f + Vector3.Up * bottom);
                if (corner.X < lot.MinX + 1.5 || corner.X > lot.MaxX - 1.5 || corner.Z > lot.MaxZ - 1.6) continue;
                Bush(corner, .86f, leaf);
                Bush(OnLawn(sill + side * (4.37f * sign) + outward * .39f + Vector3.Up * bottom), .64f, tips);
                Bush(OnLawn(sill + side * (3.57f * sign) + outward * 1.02f + Vector3.Up * bottom), .47f, tips);
                for (int i = 0; i < 7; i++)
                    Bush(corner + new Vector3(.16f * i - .48f, .53f + .09f * (i % 3), .58f - .11f * (i % 3)), .09f, bloom);
            }
        }
        yard.AddChild(new MeshInstance3D { Name = "Doorstep", Mesh = shapes.Commit() });
        if (shaped) yard.AddChild(new MeshInstance3D { Name = "Walk", Mesh = laid.Commit() });
        if (model.Yard?.Hedges?.Count > 0) return;
        foreach (var sign in new[] { -1, 1 })
        {
            var p = sill + side * (2.12f * sign) + outward * .53f;
            if (p.X < lot.MinX + 1 || p.X > lot.MaxX - 1 || p.Z < lot.MinZ || p.Z > lot.MaxZ) continue;
            if (Kit.Make("flower-bed") is not { } planter) continue;
            planter.Position = p + Vector3.Up * bottom;
            planter.Rotation = new Vector3(0, Mathf.Atan2(-side.Z, side.X), 0);
            if (shaped)
            {
                var box = LocalBox(planter);
                var stand = YardGround.Under(_lawn!, Geom.LocalToCity(model.CityAnchor, new Vec2(p.X, p.Z)), planter.Rotation.Y + model.CityAnchor.Yaw, box.Size.X * 1.14, box.Size.Z * 1.37);
                planter.Position = planter.Position with { Y = (float)stand.Rise - (float)(model.Foundation?.Height ?? 0) };
                Lean(planter, stand);
            }
            planter.Scale = new Vector3(1.14f, 1.18f, 1.37f);
            yard.AddChild(planter);
        }
    }
}
