using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The play-mode cutaway (a port of the wall picture in <c>neighborhood.ts</c>).
///
/// While the person is inside a house, its exterior walls that face the camera
/// come down to a low stub that still draws the room's outline, its partitions
/// and door jambs come down too, its gable ends and wall caps go, and its roof and
/// ceiling are off. Out in the yard beside a house, any wall or roof of it between
/// the camera and the person is put away. Porch roofs and awnings go while they hide
/// the person. Walls ease between standing, stub and away over about half a second,
/// and a stub has a flat top of one colour, so it reads as cut, not as a bench.
/// </summary>
public sealed class WallCutaway
{
    /// <summary>How high above its floor a cut wall stands.</summary>
    public const float StubRise = 0.36f;
    /// <summary>A cut wall shorter than this along its run is put away, not kept as a block.</summary>
    public const float ShortStub = 0.6f;
    /// <summary>How fast a wall eases toward cut, hide or show.</summary>
    const float PictureRate = 5.5f;
    /// <summary>And no slower than this when it is to go altogether (of its height, a second).</summary>
    const float SinkRate = 1.5f;
    /// <summary>Heights above the feet sighted at (knees, hands, chest, crown) when deciding what hides a person.</summary>
    static readonly float[] SightHeights = { 0.5f, 1.0f, 1.5f, 1.75f };

    enum Goal { Show, Cut, Hide }

    sealed class Rest
    {
        public float Sy, Py, Base, Top, ParentY, Span, CutAt;
        public Vector3 Centre;
        public Aabb Box;
        public bool Stubbed, Hidden, Easing;
        public required FoldingWall Fold;
        // (Read from the node's properties once: asked of every wall of the lane each frame.)
        public string Structure = "", Face = "";
        public bool Exterior;
        public string? Cap;
    }

    readonly LaneIndex _lane;
    readonly StubMeshes _stubs = new();
    readonly HashSet<MeshInstance3D> _surrounds = new();
    readonly List<(MeshInstance3D Solid, MeshInstance3D Layer)> _layers = new();
    readonly Dictionary<MeshInstance3D, Rest> _rest = new();
    readonly Dictionary<MeshInstance3D, (Goal Goal, float Floor)> _goals = new();
    readonly List<(MeshInstance3D Mesh, List<MeshInstance3D> Walls)> _dressings = new();
    readonly List<(MeshInstance3D Mesh, Aabb Box)> _canopies = new();
    readonly List<(MeshInstance3D Mesh, string Structure)> _roofs = new();
    /// <summary>What hangs on a workplace's street wall and goes with it: its awning, its sign, the trim of its windows.</summary>
    readonly List<(MeshInstance3D Mesh, string Workplace)> _hung = new();
    public IEnumerable<MeshInstance3D> Hung { get { foreach (var (mesh, _) in _hung) yield return mesh; } }
    /// <summary>The largest piece of each workplace's street wall: its door and the lamps by it go when that does.</summary>
    readonly Dictionary<string, MeshInstance3D> _fronts = new();

    public WallCutaway(LaneIndex lane)
    {
        _lane = lane;
        foreach (var wall in lane.Walls) RestOf(wall);
        foreach (var roof in lane.Roofs)
            if (!lane.Canopies.Contains(roof)) _roofs.Add((roof, HearthMeta.Structure(roof)));
        foreach (var structure in lane.Structures.Values)
            foreach (var jamb in structure.Jambs) RestOf(jamb);
        foreach (var structure in lane.Structures.Values)
        {
            if (structure.Kind != StructureKind.Workplace) continue;
            var most = 0f;
            foreach (var wall in structure.Walls)
            {
                var rest = RestOf(wall);
                var size = rest.Span * (rest.Top - rest.Base);
                if (rest.Exterior && rest.Face == "s" && size > most) (_fronts[structure.Id], most) = (wall, size);
            }
        }
        foreach (var (mesh, kind) in lane.Meshes)
        {
            var canopy = lane.Canopies.Contains(mesh);
            if (!canopy && kind != "trim" && !LaneIndex.IsShopSign(mesh.Name.ToString())) continue;
            // (By where it is: the loaf on the bakery's sign says nowhere whose it is.)
            var box = LaneIndex.WorldBox(mesh);
            var at = box.GetCenter();
            foreach (var (id, wall) in _fronts)
            {
                var plan = lane.Structures[id].Plan;
                if (at.X < plan.Position.X || at.X > plan.End.X || Mathf.Abs(at.Z - RestOf(wall).Centre.Z) > (canopy ? 1.2f : .35f)) continue;
                // (Off the ground, or standing on it as tall as the wall: a shop's pilasters.)
                if ((box.Position.Y > .25f || box.End.Y > 1.5f) && !lane.Structures[id].Jambs.Contains(mesh)) _hung.Add((mesh, id));
                break;
            }
        }
        // Window boxes, curtains and trims, each with the exterior walls it hangs on.
        var faces = new List<(MeshInstance3D Wall, Aabb Box)>();
        foreach (var wall in lane.Solids)
        {
            if (wall.Name.ToString().EndsWith("_solid")) faces.Add((wall, RestOf(wall).Box.Grow(0.45f)));
        }
        foreach (var dressing in lane.Dressings)
        {
            var centre = LaneIndex.WorldBox(dressing).GetCenter();
            var name = dressing.Name.ToString();
            var prefix = name.Split('_')[0] + "_wall_";
            var on = faces.FindAll(f => f.Box.HasPoint(centre)).ConvertAll(f => f.Wall);
            if (LaneIndex.IsDoorSurround(name))
                on = faces.FindAll(f => f.Wall.Name.ToString().StartsWith(prefix) &&
                    // The head bridges a 2.1 m opening, including the two
                    // jamb blocks. Match both wall ends by their common plane.
                    Mathf.Abs(f.Box.GetCenter().Z - centre.Z) < .3f &&
                    f.Box.Size.X > f.Box.Size.Z).ConvertAll(f => f.Wall);
            else if (name.Contains("-house_base_"))
            {
                var id = name.Split('_')[2];
                on = faces.FindAll(f => f.Wall.Name.ToString().StartsWith(prefix) &&
                    f.Wall.Name.ToString().EndsWith("_" + id + "_solid")).ConvertAll(f => f.Wall);
            }
            if (on.Count > 0)
            {
                _dressings.Add((dressing, on));
                if (LaneIndex.IsDoorSurround(name)) _surrounds.Add(dressing);
            }
        }
        // Looking just past a reveal can hit the plaster but miss the siding
        // behind it. Only the solid decides what happens to the whole panel.
        foreach (var (solid, _) in faces)
        {
            string name = solid.Name.ToString();
            if (!name.Contains("-house_wall_")) continue;
            var stem = name[..^5];
            foreach (var suffix in new[] { "inside", "trim", "glass" })
                if (solid.GetParent().GetNodeOrNull<MeshInstance3D>(stem + suffix) is { } layer)
                    _layers.Add((solid, layer));
        }
        foreach (var canopy in lane.Canopies)
        {
            var box = LaneIndex.WorldBox(canopy);
            // A little skirt round it: a head just past the edge is still hidden by it from above.
            _canopies.Add((canopy, box.Grow(0.05f).Expand(box.Position - new Vector3(0.3f, 0, 0.3f)).Expand(box.End + new Vector3(0.3f, 0, 0.3f))));
        }
    }

    /// <summary>Everything a house can have cut, cut before anyone walks into one. (Called once the lane stands as it is going to.)</summary>
    public void Ahead()
    {
        var walls = new List<(Mesh, float)>();
        foreach (var house in _lane.Structures.Values)
        {
            var floor = FloorOf(house);
            foreach (var list in new[] { house.Walls, house.Jambs })
                foreach (var wall in list)
                    if (wall.Mesh is { } mesh && RestOf(wall) is { Cap: null } rest && !Sliver(rest, floor)) walls.Add((mesh, CutOfWall(rest, floor)));
        }
        foreach (var (mesh, _) in _dressings)
            if (IsCorner(mesh) && mesh.Mesh is { } board && RestOf(mesh) is var rest && _lane.Structures.TryGetValue(rest.Structure, out var house))
                walls.Add((board, CutOfWall(rest, FloorOf(house))));
        _stubs.Ahead(walls);
    }

    /// <summary>Window trim, sill and glass (anything that starts above the stub's top) and a wall too short to read as one: they go, rather than stay as a floating sill.</summary>
    static bool Sliver(Rest rest, float floor) => rest.Base > floor + StubRise - 0.04f || rest.Span < ShortStub;

    /// <summary>Where a wall is cut, in its own frame.</summary>
    static float CutOfWall(Rest rest, float floor) => (Mathf.Max(rest.Base, floor) + StubRise - rest.ParentY - rest.Py) / rest.Sy;

    Rest RestOf(MeshInstance3D mesh)
    {
        if (_rest.TryGetValue(mesh, out var rest)) return rest;
        var box = LaneIndex.WorldBox(mesh);
        var parentY = mesh.GetParent() is Node3D p ? p.GlobalPosition.Y : 0f;
        rest = new Rest
        {
            Sy = mesh.Scale.Y,
            Py = mesh.Position.Y,
            Base = box.Position.Y,
            Top = box.End.Y,
            ParentY = parentY,
            Span = Mathf.Max(box.Size.X, box.Size.Z),
            Centre = box.GetCenter(),
            Box = box,
            Structure = HearthMeta.Structure(mesh),
            Face = HearthMeta.Str(mesh, "hearth_facing"),
            Exterior = HearthMeta.Num(mesh, "hearth_exterior") == 1,
            Cap = CapOf(mesh),
            Fold = new FoldingWall(_stubs, mesh),
        };
        _rest[mesh] = rest;
        return rest;
    }

    /// <summary>Whether the cutaway has this mesh as the file does: whole, in its place and its own colours.</summary>
    public bool AtRest(MeshInstance3D mesh) => !_rest.TryGetValue(mesh, out var rest) || !(rest.Stubbed || rest.Hidden || rest.Easing);

    /// <summary>How much of a wall over its cut is standing: 1 all of it, 0 none. (A wall put away is squashed whole.)</summary>
    public float Up(MeshInstance3D wall) => _rest.TryGetValue(wall, out var rest) ? rest.Fold.Rise * wall.Scale.Y / rest.Sy : 1;

    /// <summary>Walls that came down without having been cut ahead: each costs its frame the cutting.</summary>
    public int Late => _stubs.Late;

    /// <summary>The structure whose roof and ceiling are off this frame, or null.</summary>
    public string? OpenRoof { get; private set; }

    /// <summary>Whether a workplace's street wall is down or going, and so what hangs in and on it.</summary>
    public bool FrontDown(string structure) => _fronts.TryGetValue(structure, out var wall) && Lowered(wall, false);

    /// <summary>Whether it is the cutaway that has this mesh out of sight.</summary>
    public bool Took(MeshInstance3D mesh) => _away.Contains(mesh) || (_rest.TryGetValue(mesh, out var rest) && rest.Hidden);
    readonly HashSet<MeshInstance3D> _away = new();

    void Put(MeshInstance3D mesh, bool shown)
    {
        if (mesh.Visible == shown) return;
        mesh.Visible = shown;
        if (shown) _away.Remove(mesh); else _away.Add(mesh);
    }

    static Vector3 Facing(string face) => face switch
    {
        "s" => new Vector3(0, 0, -1),
        "e" => new Vector3(1, 0, 0),
        "w" => new Vector3(-1, 0, 0),
        _ => new Vector3(0, 0, 1),
    };

    /// <summary>"gable" for a gable end, "cap" for a wall-top coping or crown, else null.</summary>
    internal static string? CapOf(MeshInstance3D wall)
    {
        var name = wall.Name.ToString();
        if (name.Contains("_gable_")) return "gable";
        if (name.Contains("_coping_") || name.Contains("_crown_")) return "cap";
        return null;
    }

    void Show(MeshInstance3D m)
    {
        var rest = RestOf(m);
        if (!rest.Stubbed && !rest.Easing && !rest.Hidden) return;
        _goals[m] = (Goal.Show, 0);
    }

    void Cut(MeshInstance3D m, float floor)
    {
        // Door surrounds follow their supports. They never Step on their own,
        // so setting Stubbed here would permanently exclude them from batching.
        if (_surrounds.Contains(m)) return;
        _goals[m] = (Goal.Cut, floor);
        RestOf(m).Stubbed = true;
    }

    void Hide(MeshInstance3D m) => _goals[m] = (Goal.Hide, 0);

    /// <summary>
    /// Picture the lane for this frame. <paramref name="player"/> is where the person's feet are
    /// (null with nobody to follow); <paramref name="camera"/> is the eye.
    /// </summary>
    /// <returns>The structure in view (the one whose walls are cut), or null.</returns>
    public string? Update(Vector3? player, Vector3 camera, WallMode mode, float dt)
    {
        _stubs.Finish(1.5);
        _goals.Clear();
        var inside = player is { } p ? _lane.Inside(p.X, p.Z) : null;
        var beside = inside is null && player is { } q ? _lane.HouseBeside(q.X, q.Z) : null;
        var viewed = inside ?? (beside is not null && beside.Plan.Grow(0.4f).HasPoint(new Vector2(camera.X, camera.Z)) ? beside : null);
        var shop = inside is { Kind: StructureKind.Workplace };

        foreach (var wall in _lane.Walls)
        {
            if (_surrounds.Contains(wall)) continue;
            Show(wall);
            if (viewed is null) continue;
            var rest = RestOf(wall);
            if (rest.Structure != viewed.Id || !rest.Exterior) continue;
            // The street wall of a workplace is the one between the station and the lane.
            if (shop && rest.Face == "s")
            {
                Hide(wall);
                continue;
            }
            var facing = Facing(rest.Face);
            var c = rest.Centre;
            var dot = facing.X * (camera.X - c.X) + facing.Z * (camera.Z - c.Z);
            // A wall the camera looks in through comes down to a stub: the rooms show, the house keeps its outline.
            if (dot >= 0.25f)
            {
                if (rest.Cap is not null) Hide(wall);
                else Cut(wall, FloorOf(viewed));
            }
        }

        // Inside, every partition of the floor comes down to a stub, and the jambs of its doorways with it;
        // the gable ends and wall caps (which would stand over the open rooms) go with the roof.
        foreach (var structure in _lane.Structures.Values)
        {
            var cutting = player is not null && viewed == structure;
            foreach (var jamb in structure.Jambs)
            {
                if (cutting) Cut(jamb, FloorOf(structure));
                else Show(jamb);
            }
            if (!cutting) continue;
            foreach (var wall in structure.Walls)
            {
                if (RestOf(wall).Exterior)
                {
                    if (RestOf(wall).Cap is not null) Hide(wall);
                    continue;
                }
                Cut(wall, FloorOf(structure));
            }
        }

        var openRoof = viewed;
        // Out in a yard beside a house: any wall or roof of it between the camera and the person is put away.
        if (beside is not null && player is { } feet)
        {
            foreach (var wall in beside.Walls)
            {
                if (_surrounds.Contains(wall)) continue;
                if (_goals.TryGetValue(wall, out var g) && g.Goal != Goal.Show) continue;
                if (!Hides(RestOf(wall).Box.Grow(0.05f), camera, feet)) continue;
                if (viewed == beside && RestOf(wall).Cap is null) Cut(wall, FloorOf(beside));
                else Hide(wall);
            }
            // One sight line opens the entire roof, including the ceiling below it.
            // Canopies have their own sight lines and never open the house.
            if (openRoof == null)
                foreach (var roof in beside.Roofs)
                    if (!_lane.Canopies.Contains(roof) && Hides(LaneIndex.WorldBox(roof), camera, feet))
                    {
                        openRoof = beside;
                        break;
                    }
        }

        OpenRoof = openRoof?.Id;
        foreach (var (roof, structure) in _roofs) Put(roof, structure != OpenRoof);

        foreach (var (canopy, box) in _canopies)
        {
            var shown = player is not { } at || !Hides(box, camera, at);
            Put(canopy, shown);
        }

        // Play mode can put the walls away, or leave them all standing.
        if (viewed is not null && mode != WallMode.Cut)
        {
            foreach (var wall in viewed.Walls)
            {
                if (mode == WallMode.Down) Hide(wall);
                else _goals[wall] = (Goal.Show, 0);
            }
        }

        // Jambs and the lintel hide with their supports instead of shrinking
        // independently across the door leaf.
        foreach (var surround in _surrounds) _goals.Remove(surround);
        foreach (var (solid, layer) in _layers)
        {
            if (_goals.TryGetValue(solid, out var target)) _goals[layer] = target;
            else if (_goals.ContainsKey(layer)) _goals[layer] = (Goal.Show, 0);
        }
        var step = 1f - Mathf.Exp(-Mathf.Max(0f, dt) * PictureRate);
        foreach (var (mesh, goal) in _goals) Step(mesh, goal.Goal, goal.Floor, step, dt * SinkRate);
        // A coping or a crown moulding lies on its wall's top. Put away, it did not go down with the wall but was pressed flat where it
        // hung, a white strip across the open rooms for most of a second: it is there when its wall stands, and not on the way.
        foreach (var (mesh, _) in _goals)
            if (RestOf(mesh) is { Cap: not null, Easing: true }) mesh.Visible = false;

        // A window box hangs on its wall: when the wall is down to its stub (or put away), so is the box.
        foreach (var (mesh, walls) in _dressings)
        {
            var shown = true;
            foreach (var wall in walls) if (Lowered(wall, _surrounds.Contains(mesh))) { shown = false; break; }
            if (!shown && IsCorner(mesh) && walls.TrueForAll((wall) => wall.Visible && RestOf(wall) is { Hidden: false, Stubbed: true } || !Lowered(wall, false))) shown = CutCorner(mesh, step);
            else if (shown && RestOf(mesh).Stubbed) RaiseCorner(mesh, step);
            Put(mesh, shown);
        }

        foreach (var (mesh, workplace) in _hung)
            if (FrontDown(workplace)) Put(mesh, false);
            else if (!_lane.Canopies.Contains(mesh)) Put(mesh, true);

        return viewed?.Id;
    }

    static bool IsCorner(MeshInstance3D mesh) => mesh.Name.ToString().Contains("-house_corner_");

    /// <summary>The board over a house's corner closes the two stubs as it closed the two walls. (It is too narrow to be one by itself.)</summary>
    bool CutCorner(MeshInstance3D corner, float step)
    {
        var rest = RestOf(corner);
        if (!_lane.Structures.TryGetValue(rest.Structure, out var house)) return false;
        rest.CutAt = CutOfWall(rest, FloorOf(house));
        rest.Stubbed = true;
        rest.Easing = !rest.Fold.To(0, step, rest.CutAt);
        return true;
    }

    void RaiseCorner(MeshInstance3D corner, float step)
    {
        var rest = RestOf(corner);
        rest.Easing = !rest.Fold.To(1, step, rest.CutAt);
        if (!rest.Easing) rest.Stubbed = false;
    }

    static float FloorOf(LaneStructure s) => s.FloorTop > 0.05f ? s.FloorTop : 0.34f;

    /// <summary>True when the box stands between the camera and any sight point over the feet.</summary>
    static bool Hides(Aabb box, Vector3 camera, Vector3 feet)
    {
        foreach (var h in SightHeights)
        {
            var target = feet + new Vector3(0, h, 0);
            if (box.IntersectsSegment(camera, target)) return true;
        }
        return false;
    }

    bool Lowered(MeshInstance3D wall, bool surround)
    {
        var rest = RestOf(wall);
        // A window edit retires one run without cutting the door alongside it.
        if (!rest.Stubbed && !rest.Hidden) return !surround && !wall.Visible;
        return wall.Scale.Y < rest.Sy * 0.62f || rest.Fold.Rise < 0.9f;
    }

    /// <summary>Whether it hangs in a workplace's street wall rather than standing on the ground: the frames and panes of its windows.</summary>
    static bool Aloft(Rest rest) => rest.Exterior && rest.Face == "s" && rest.Base > StubRise && !rest.Structure.EndsWith("-house");

    void Step(MeshInstance3D m, Goal goal, float floorY, float step, float least)
    {
        var rest = RestOf(m);
        switch (goal)
        {
            case Goal.Hide:
            {
                const float k = 0.02f;
                rest.Hidden = true;
                // (What lies along the top of a wall goes with the roof, or it hangs in the air while the wall folds under it.)
                if (rest.Cap == "cap")
                {
                    m.Visible = false;
                    rest.Easing = false;
                    return;
                }
                // (It goes into the floor and does not creep there: eased alone, the last of it lay about the house for half a second as bright slabs.)
                float left = (m.Scale.Y / rest.Sy - k) / (1 - k);
                var there = Blend(m, rest.Sy * k, (rest.Base - rest.ParentY) * (1 - k) + k * rest.Py, left > 0 ? Mathf.Min(1, step + least / left) : 1);
                rest.Easing = !there;
                // (A wall is gone once it is flat on the ground, and what begins above it, its windows, goes when a window
                // box does: the frames were pressed flat in the air, and stayed there to be seen for most of a second.)
                m.Visible = !there && (rest.Cap is not null || m.Scale.Y > rest.Sy * (Aloft(rest) ? 0.62f : 0.06f));
                return;
            }
            case Goal.Show:
            {
                var there = Blend(m, rest.Sy, rest.Py, step) & rest.Fold.To(1, step, rest.CutAt);
                m.Visible = there || rest.Cap is not null || !Aloft(rest) || m.Scale.Y > rest.Sy * 0.62f;
                rest.Easing = !there;
                if (there)
                {
                    rest.Stubbed = false;
                    rest.Hidden = false;
                }
                return;
            }
            default:
            {
                if (Sliver(rest, floorY))
                {
                    m.Visible = false;
                    rest.Stubbed = true;
                    rest.Hidden = true;
                    rest.Easing = false;
                    return;
                }
                // Cut, not squashed: what is below the cut stays as it was built, and what is above folds down to it.
                rest.CutAt = CutOfWall(rest, floorY);
                var there = Blend(m, rest.Sy, rest.Py, step) & rest.Fold.To(0, step, rest.CutAt);
                m.Visible = true;
                rest.Stubbed = true;
                rest.Hidden = false;
                rest.Easing = !there;
                return;
            }
        }
    }

    static bool Blend(MeshInstance3D m, float sy, float py, float step)
    {
        var s = m.Scale;
        var p = m.Position;
        if (s.Y == sy && p.Y == py) return true;
        s.Y += (sy - s.Y) * step;
        p.Y += (py - p.Y) * step;
        var there = Mathf.Abs(s.Y - sy) < 0.012f && Mathf.Abs(p.Y - py) < 0.012f;
        if (there)
        {
            s.Y = sy;
            p.Y = py;
        }
        m.Scale = s;
        m.Position = p;
        return there;
    }
}
