#if DEBUG || HOUSEHOLD_TESTS
// Run the editor build with --new --check-headroom.
// Nobody may stand with their head in a roof: what is drawn over every floor people walk on, in every house of the lane and in
// houses such as players build, has to leave room for a grown person.
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;

namespace Hearth.Play;

static class Headroom
{
    /// <summary>What a person needs over the floor, in metres.</summary>
    const float ROOM = 2.1f;
    /// <summary>
    /// The ground story of a house a player builds: walls of 2.4 m from the ground, with the floor 0.34 m up. That leaves 2.06 m, and
    /// other walls would change every house already saved.
    /// </summary>
    const float GROUND = 2.05f;
    /// <summary>As near to a wall as the middle of a person comes.</summary>
    const double BODY = 0.2;
    const float STEP = 0.2f;

    /// <summary>
    /// Too low, and known to be: the lane's roof lies on Ash House's loft floor until the house gets its new one. It is listed here
    /// so that nothing else can hide behind it. When it has room the check fails until the line is taken out.
    /// </summary>
    static readonly HashSet<string> EXPECTED = new() { "ash-house, story 1" };

    /// <summary>What hangs higher than this over a floor shuts it in, and how much of a floor may be under such things: the tops of walls.</summary>
    const float HIGH = 1.9f;
    const double COVER = 0.15;

    static bool _done;

    sealed record Lid(Vector3 A, Vector3 B, Vector3 C, bool Roof, string Name);
    sealed record Row(string House, float Least, Vector2 At, string Under, double Share, int Points, float Need, double Open);

    public static void Check(Node3D parent, LaneView view, IReadOnlyCollection<DrawnHouse> shells, List<HouseholdModel> models)
    {
        if (_done) return;
        _done = true;
        var rows = new List<Row>();
        var field = Occupy.WalkField();
        var retired = shells.SelectMany(shell => shell.Retired).ToHashSet();

        var shut = new List<string>();
        var still = Still(view.GetTree().Root);

        // The lane as it stands, with everybody's own drawing over it.
        foreach (var s in view.Lane.Structures.Values)
        {
            if (s.Kind is not (StructureKind.House or StructureKind.Workplace) || s.Plan.Size == Vector2.Zero) continue;
            var lids = s.Roofs.Where(mesh => !retired.Contains(mesh)).SelectMany(mesh => Lids(mesh, HearthMeta.Kind(mesh) == "roof")).ToList();
            foreach (var shell in shells.Where(shell => shell.Model?.AdoptedStructureId == s.Id)) lids.AddRange(Own(shell));
            var inner = s.Plan.Grow(-0.32f);
            Vec2 P(float x, float z) => new(x, z);
            var plan = new List<Vec2> { P(inner.Position.X, inner.Position.Y), P(inner.End.X, inner.Position.Y), P(inner.End.X, inner.End.Y), P(inner.Position.X, inner.End.Y) };
            rows.Add(Measure($"{s.Id}, story 0", plan, s.FloorTop, [], lids));
            Shut(s.Id, plan, s.FloorTop, [], still);
            foreach (var story in field.Floors.Where(floor => floor.Story > 0 && s.Plan.Grow(0.5f).HasPoint(Middle(floor.Polygon))).GroupBy(floor => floor.Story))
                foreach (var floor in story)
                    rows.Add(Measure($"{s.Id}, story {floor.Story}", floor.Polygon, (float)floor.Top, field.Walls.Where(wall => wall.Story == floor.Story).ToList(), lids));
            // The room's light must not reach the roof either: a band of it took the colour of the room.
            foreach (var (name, box) in view.Probes.Boxes().Where(probe => probe.Name == $"Probe_{s.Id}"))
            {
                var inside = new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
                var low = lids.Where(lid => lid.Roof && lid.Name.EndsWith("_roof")).SelectMany(lid => Over(lid, inside)).DefaultIfEmpty(float.PositiveInfinity).Min();
                if (box.End.Y > low) throw new Exception($"{name} reaches {box.End.Y:0.00} m, into the roof at {low:0.00} m");
            }
        }

        // Houses such as players build, and the lane's own with the roof the game draws once a player has changed it.
        foreach (var (name, model) in Built(models))
        {
            var house = new HouseholdView();
            parent.AddChild(house);
            try
            {
                var shell = new DrawnHouse(view, new LaneState(), house);
                shell.Show(model);
                var lids = Own(shell);
                var own = Occupy.FieldFromModel(model);
                if (own.Floors.Count == 0) throw new Exception($"{name} has no floor to stand on");
                var over = Still(house);
                foreach (var floor in own.Floors)
                {
                    Shut($"{name}, story {floor.Story}", floor.Polygon, (float)floor.Top, own.Walls.Where(wall => wall.Story == floor.Story).ToList(), over);
                    rows.Add(Measure($"{name}, story {floor.Story}", floor.Polygon, (float)floor.Top, own.Walls.Where(wall => wall.Story == floor.Story).ToList(), lids, model.AdoptedStructureId == null && floor.Story == 0 ? GROUND : ROOM));
                }
            }
            finally { house.Free(); }
        }

        Redrawn(parent, models);

        // The bounced light keeps still things in its store after they were hidden. A roof or an upper floor among them goes on
        // shutting the light out of the opened rooms, which then turn black (the police station's did).
        void Shut(string house, List<Vec2> polygon, float floor, List<SolidSpan> walls, List<MeshInstance3D> still)
        {
            float x0 = (float)polygon.Min(p => p.X), x1 = (float)polygon.Max(p => p.X), z0 = (float)polygon.Min(p => p.Z), z1 = (float)polygon.Max(p => p.Z);
            var above = new Godot.Aabb(new Vector3(x0, floor + HIGH, z0), new Vector3(x1 - x0, 12, z1 - z0));
            var lids = still.Where(mesh => (mesh.GlobalTransform * mesh.GetAabb()).Intersects(above)).SelectMany(mesh => Lids(mesh, false)).Where(lid => Top(lid) > floor + HIGH).ToList();
            int points = 0, under = 0;
            var names = new Dictionary<string, int>();
            for (var x = x0 + STEP / 2; x < x1; x += STEP)
                for (var z = z0 + STEP / 2; z < z1; z += STEP)
                {
                    if (!Geom.PointInPolygon(new Vec2(x, z), polygon) || walls.Any(wall => Geom.DistToSegment(wall.A, wall.B, new Vec2(x, z)) < wall.Thickness / 2 + BODY)) continue;
                    points++;
                    if (lids.FirstOrDefault(lid => Height(lid, x, z) is { } y && y > floor + HIGH) is not { } hit) continue;
                    under++;
                    names[hit.Name] = names.GetValueOrDefault(hit.Name) + 1;
                }
            var share = (double)under / Math.Max(1, points);
            var what = string.Join(", ", names.OrderByDescending(one => one.Value).Take(3).Select(one => $"{one.Key} {(double)one.Value / points:0 %}"));
            GD.Print($"OVERHEAD {(share > COVER ? "SHUT" : "ok"),-8} {house,-44} {share:0 %} under still things{(what == "" ? "" : ": " + what)}");
            if (share > COVER) shut.Add(house);
        }

        var wrong = new List<string>();
        if (shut.Count > 0) wrong.Add("still things in the bounced light over " + string.Join(" and ", shut));
        foreach (var group in rows.GroupBy(row => row.House))
        {
            var row = group.MinBy(one => one.Least)!;
            var low = row.Least < row.Need;
            var known = EXPECTED.Contains(row.House);
            GD.Print($"HEADROOM {(low ? known ? "EXPECTED" : "LOW" : "ok"),-8} {row.House,-44} {row.Least:0.00} m at {row.At.X:0.0}, {row.At.Y:0.0} under {row.Under}; {row.Share:0 %} of {group.Sum(one => one.Points)} spots have {row.Need} m; open to the sky {group.Max(one => one.Open):0 %}");
            // (A roof that stops short leaves room enough: to the sky.)
            var open = group.Max(one => one.Open);
            if (open > 0.01) wrong.Add($"{row.House} is open to the sky over {open:0 %} of a floor");
            if (low && !known) wrong.Add(row.House);
            if (!low && known) wrong.Add($"{row.House} has room now: take it off the list");
        }
        foreach (var missing in EXPECTED.Except(rows.Select(row => row.House))) wrong.Add($"{missing} was not measured");
        if (wrong.Count > 0) throw new Exception("Headroom: " + string.Join("; ", wrong));
        GD.Print("PASS headroom suite");
    }

    /// <summary>
    /// Build mode draws only what an edit changed. Going from house to house, the roofs it keeps have to be those of a house drawn
    /// anew: a roof also changes when a story beside it, a room under it or the siding below it does.
    /// </summary>
    static void Redrawn(Node3D parent, List<HouseholdModel> models)
    {
        static string Roofs(HouseholdView view) => string.Join("\n", view.RoofNodes.Select(roof =>
            $"{roof.Name}: " + string.Join(" ", BuildKit.Meshes(roof).SelectMany(mesh => Lids(mesh, true)).Select(lid => $"{lid.A:0.00}{lid.B:0.00}{lid.C:0.00}")) +
            string.Join(" ", BuildKit.Meshes(roof).SelectMany(mesh => Enumerable.Range(0, mesh.Mesh.GetSurfaceCount()).Select(i => mesh.GetActiveMaterial(i)?.GetInstanceId())))).Order());
        var kept = new HouseholdView();
        parent.AddChild(kept);
        int steps = 0, roofs = 0;
        string last = "";
        foreach (var (name, model) in Built(models).Concat(Edits()).ToList())
        {
            if (steps == 0) kept.Sync(model); else kept.SyncEdit(model);
            var anew = new HouseholdView();
            parent.AddChild(anew);
            anew.Sync(model);
            var (is_, should) = (Roofs(kept), Roofs(anew));
            anew.Free();
            if (is_ != should) throw new Exception($"Roofs kept from {last} are not those of {name}");
            (last, steps, roofs) = (name, steps + 1, roofs + kept.RoofNodes.Count());
        }
        kept.Free();
        GD.Print($"ROOFS KEPT ok: {roofs} roofs over {steps} edits are those of a house drawn anew");
    }

    /// <summary>One house after another with the same roof in it, laid by hand, and something else changed.</summary>
    static IEnumerable<(string, HouseholdModel)> Edits()
    {
        static HouseholdModel Must(BuildingResult<HouseholdModel> made) => made.Ok ? made.Value : throw new Exception("Headroom: " + string.Join(", ", made.Issues.Select(issue => issue.Message)));
        var plot = Sample.CreateHousehold("headroom", "headroom");
        var laid = Must(Validate.TryAddRoof(Must(Validate.TryAddRoom(plot, "wide", new(40, -26), new(52, -16), 2.4, 0)),
            new RoofSpan { Id = "laid", A = new(40, -21), B = new(52, -21), Depth = 10, Rise = 1.2, Eave = 2.4, Story = 0, Covering = "shingle", Form = "gable" }));
        yield return ("a laid roof", laid);
        yield return ("the same with a story beside it", Must(Validate.TryAddRoom(laid, "corner", new(40, -26), new(46, -16), 2.4, 1)));
        yield return ("the same without the story", laid);
        yield return ("the same with a story over it", Must(Validate.TryAddRoom(laid, "over", new(40, -26), new(52, -16), 2.4, 1)));
        yield return ("the same without that story", laid);
        var brick = Model.CloneModel(laid);
        foreach (var wall in brick.Walls) if (wall.Exterior != null) wall.Exterior = wall.Exterior == "brick" ? "clapboard" : "brick";
        yield return ("the same in brick", brick);
    }

    /// <summary>All that the bounced light keeps, whoever drew it and whether or not it is shown now.</summary>
    static List<MeshInstance3D> Still(Node root) =>
        root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(mesh => mesh.Mesh is not null && mesh.IsInsideTree() && mesh.GIMode == GeometryInstance3D.GIModeEnum.Static).ToList();

    static List<Lid> Own(DrawnHouse shell) =>
        shell.Overhead().SelectMany(part => BuildKit.Meshes(part.Node).SelectMany(mesh => Lids(mesh, part.Kind == "roof"))).ToList();

    static IEnumerable<Lid> Lids(MeshInstance3D mesh, bool roof)
    {
        if (mesh.Mesh is null) yield break;
        var faces = mesh.Mesh.GetFaces();
        var at = mesh.GlobalTransform;
        var name = mesh.Name.ToString();
        for (var i = 0; i + 2 < faces.Length; i += 3) yield return new Lid(at * faces[i], at * faces[i + 1], at * faces[i + 2], roof, name);
    }

    static Vector2 Middle(IReadOnlyList<Vec2> polygon)
    {
        var at = Geom.Centroid(polygon);
        return new Vector2((float)at.X, (float)at.Z);
    }

    static Row Measure(string house, List<Vec2> polygon, float floor, List<SolidSpan> walls, List<Lid> lids, float need = ROOM)
    {
        float x0 = (float)polygon.Min(p => p.X), x1 = (float)polygon.Max(p => p.X), z0 = (float)polygon.Min(p => p.Z), z1 = (float)polygon.Max(p => p.Z);
        // A roof that lies in the floor counts (that is the worst of them); the floor's own slab and the ceiling under it do not.
        var near = lids.Where(lid => Top(lid) > floor + (lid.Roof ? -0.35f : 0.35f) &&
            Math.Max(lid.A.X, Math.Max(lid.B.X, lid.C.X)) >= x0 && Math.Min(lid.A.X, Math.Min(lid.B.X, lid.C.X)) <= x1 &&
            Math.Max(lid.A.Z, Math.Max(lid.B.Z, lid.C.Z)) >= z0 && Math.Min(lid.A.Z, Math.Min(lid.B.Z, lid.C.Z)) <= z1).ToList();
        int points = 0, enough = 0, open = 0;
        var least = float.PositiveInfinity;
        var where = Vector2.Zero;
        var under = "the sky";
        for (var x = x0 + STEP / 2; x < x1; x += STEP)
            for (var z = z0 + STEP / 2; z < z1; z += STEP)
            {
                var at = new Vec2(x, z);
                if (!Geom.PointInPolygon(at, polygon) || walls.Any(wall => Geom.DistToSegment(wall.A, wall.B, at) < wall.Thickness / 2 + BODY)) continue;
                points++;
                var room = float.PositiveInfinity;
                var over = "the sky";
                foreach (var lid in near)
                    if (Height(lid, x, z) is { } y && y > floor + (lid.Roof ? -0.35f : 0.35f) && y - floor < room) (room, over) = (y - floor, lid.Name);
                if (float.IsPositiveInfinity(room)) open++;
                if (room >= need) enough++;
                if (room < least) (least, where, under) = (room, new Vector2(x, z), over);
            }
        if (points == 0) throw new Exception($"{house}: nowhere to stand");
        return new Row(house, least, where, under, (double)enough / points, points, need, (double)open / points);
    }

    static float Top(Lid lid) => Math.Max(lid.A.Y, Math.Max(lid.B.Y, lid.C.Y));

    static float? Height(Lid lid, float x, float z)
    {
        var (a, b, c) = (lid.A, lid.B, lid.C);
        var all = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
        if (Math.Abs(all) < 1e-7f) return null;
        var u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / all;
        var v = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / all;
        return u < -1e-4f || v < -1e-4f || u + v > 1.0001f ? null : u * a.Y + v * b.Y + (1 - u - v) * c.Y;
    }

    static IEnumerable<float> Over(Lid lid, Rect2 plan)
    {
        for (var i = 0; i <= 40; i++)
            for (var j = 0; j <= 40; j++)
                if (Height(lid, plan.Position.X + plan.Size.X * i / 40, plan.Position.Y + plan.Size.Y * j / 40) is { } y) yield return y;
    }

    static IEnumerable<(string, HouseholdModel)> Built(List<HouseholdModel> models)
    {
        static HouseholdModel Must(BuildingResult<HouseholdModel> made) => made.Ok ? made.Value : throw new Exception("Headroom: " + string.Join(", ", made.Issues.Select(issue => issue.Message)));
        static HouseholdModel Room(HouseholdModel on, string id, double x0, double z0, double x1, double z1) =>
            Stories.CoverClosedRooms(Must(Validate.TryAddRoom(on, id, new(x0, z0), new(x1, z1), 2.4, 0)));
        // As the stair tool does it.
        static HouseholdModel Raise(HouseholdModel on, double x, double z, double turn = 0)
        {
            var from = on.Stairs.Count;
            var rise = Stories.FlightRise(from, from + 1, Stories.GroundWallTop(on));
            return Stories.RaiseForStair(Must(Validate.TryAddStair(on, new StairRun
            {
                Id = $"stair-{from}", Position = new(x, z), Rotation = turn, Width = 1, Run = 3.2, Rise = rise, Steps = Stories.FlightSteps(rise),
                Form = "straight", Direction = "up", Story = from,
            })));
        }
        var plot = Sample.CreateHousehold("headroom", "headroom");
        var small = Room(plot, "small", 40, -22, 44, -18);
        var wide = Room(plot, "wide", 40, -26, 52, -16);
        // A wing leaning on the long side of a house: three walls more.
        var bent = Room(plot, "long", 40, -26, 52, -20);
        foreach (var (id, a, b) in new[] { ("wing-west", new Vec2(40, -20), new Vec2(40, -14)), ("wing-north", new Vec2(40, -14), new Vec2(46, -14)), ("wing-east", new Vec2(46, -14), new Vec2(46, -20)) })
            bent = Stories.CoverClosedRooms(Must(Validate.TryAddWall(bent, new WallSegment { Id = id, A = a, B = b, Thickness = 0.22, Height = 2.4, Exterior = "clapboard", Interior = "plaster", Story = 0 })));
        foreach (var form in new[] { "gable", "shed", "hip", "flat" })
        {
            yield return ($"built 4 x 4 m, {form}", Must(Validate.TrySetStoryRoofForm(small, 0, form)));
            yield return ($"built 12 x 10 m, {form}", Must(Validate.TrySetStoryRoofForm(wide, 0, form)));
            yield return ($"built two stories, {form}", Must(Validate.TrySetStoryRoofForm(Raise(wide, 46, -21), 1, form)));
        }
        yield return ("built with a wing", bent);
        yield return ("built with a wing, two stories", Raise(bent, 46, -23));
        // A small story at one end of a large house, and in its corner: the rest keeps a roof.
        yield return ("built with a story at one end", Stories.CoverClosedRooms(Must(Validate.TryAddRoom(wide, "end", new(40, -26), new(46, -16), 2.4, 1))));
        yield return ("built with a story in a corner", Stories.CoverClosedRooms(Must(Validate.TryAddRoom(wide, "corner", new(40, -26), new(46, -21), 2.4, 1))));
        yield return ("built three stories", Raise(Raise(wide, 46, -21), 46, -18.5));
        // A roof laid by hand over the ground floor, and a story built over it afterwards.
        var laid = new RoofSpan { Id = "laid", A = new(40, -21), B = new(52, -21), Depth = 10, Rise = 1.2, Eave = 2.4, Story = 0, Covering = "shingle", Form = "gable" };
        var bare = Must(Validate.TryAddRoom(plot, "wide", new(40, -26), new(52, -16), 2.4, 0));
        yield return ("built under a laid roof", Stories.CoverClosedRooms(Must(Validate.TryAddRoof(bare, laid))));
        yield return ("built a story over a laid roof", Raise(Stories.CoverClosedRooms(Must(Validate.TryAddRoof(bare, laid))), 46, -21));
        foreach (var model in models.Where(model => model.AdoptedStructureId != null && model.Roofs.Count > 0))
        {
            var story = model.Roofs.Max(roof => roof.Story ?? 0);
            yield return ($"{model.AdoptedStructureId} with a new roof", Must(Validate.TrySetStoryRoofColor(model, story, "slate")));
        }
        foreach (var site in HomePlots.Sites)
        {
            var empty = Sample.CreateHousehold("headroom", site.Id);
            empty.AdoptedStructureId = site.Id;
            yield return ($"{site.Id} cottage", Must(StarterHome.Build(empty)));
        }
    }
}
#endif
