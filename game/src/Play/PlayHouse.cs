using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Build;
using Hearth.Core.Building;
using Hearth.View;

namespace Hearth.Play;

/// <summary>
/// The household's house in play, as build mode left it (main.ts draws the edited house through
/// <c>syncHouseholdView</c> once build mode closes). Whenever the sim's <c>buildRevision</c> or world
/// changes (an edit, a load, a switched home, a replaced world) it takes a copy of
/// <c>world.Building</c> between substeps and draws it with <see cref="HouseholdView"/>; the lane's
/// own drawing of an adopted house is retired (<see cref="LaneView.Retire"/>) so it does not come back.
/// Each frame it cuts the house for play as <see cref="WallCutaway"/> cuts the lane's: while the person
/// is inside, the walls the camera looks in through and every partition of their floor come down to a
/// stub, the stories above them and the roof go; out in the yard, a wall between the camera and the
/// person comes down. <c>--walls=up|down</c> (the HUD's Walls button) stand them all or stub them all.
/// </summary>
public partial class PlayHouse : Node3D
{
    readonly PlaySession _session;
    readonly LaneView _view;
    readonly PlayBuild _build;
    readonly LaneState _state;
    HouseholdView _house = null!;
    HouseholdModel? _model;
    double _revision = double.NaN;
    long _version = -1;
    bool _fetching;
    bool _dirty = true;
    bool _detached;
    readonly List<List<Vec2>>[] _rooms = { new(), new(), new() };
    readonly List<Rid> _solids = new();
    readonly List<Door> _doors = new();

    sealed class Door
    {
        public required Node3D Node;
        public float Rest, Angle, Speed;
    }

    /// <summary>The household view drawing the house in play.</summary>
    public HouseholdView House => _house;
    /// <summary>The model drawn now (a copy of the sim's), or null.</summary>
    public HouseholdModel? Model => _model;

    public PlayHouse(PlaySession session, LaneView view, PlayBuild build, LaneState state)
    {
        _session = session;
        _view = view;
        _build = build;
        _state = state;
        Name = "PlayHouse";
        // After the lane (its cutaway and camera ignore list), before the camera.
        ProcessPriority = -5;
    }

    public override void _Ready()
    {
        _house = new HouseholdView { Name = "PlayHousehold" };
        AddChild(_house);
        _build.Changed += (open) =>
        {
            if (open) Detach();
            else _dirty = true;
        };
        _session.WorldReplaced += () => _dirty = true;
        _session.ControlledChanged += (_) => _dirty = true;
    }

    /// <summary>Build mode draws the house while it is open: put ours away and give the lane back.</summary>
    void Detach()
    {
        _detached = true;
        _house.Visible = false;
        _house.ProcessMode = ProcessModeEnum.Disabled;
        _view.Unretire();
    }

    public override void _Process(double delta)
    {
        if (_build.Active) return;
        var snap = _session.Snapshot;
        if ((_dirty || snap.BuildRevision != _revision || snap.WorldVersion != _version) && !_fetching) Fetch(snap.BuildRevision, snap.WorldVersion);
        if (_model != null && !_detached)
        {
            Cut((float)delta);
            Swing((float)delta);
        }
    }

    async void Fetch(double revision, long version)
    {
        _fetching = true;
        _dirty = false;
        try
        {
            var model = await _session.Sim.Ask((world) => world.Building == null ? null : Hearth.Core.Building.Model.CloneModel(world.Building));
            _revision = revision;
            _version = version;
            if (!_build.Active) Show(model);
        }
        catch (Exception error)
        {
            GD.PushWarning($"Could not read the house: {error.Message}");
        }
        finally
        {
            _fetching = false;
        }
    }

    /// <summary>Draw <paramref name="model"/> (null or an empty lot: nothing) and retire the lane's drawing of its adopted house.</summary>
    public void Show(HouseholdModel? model)
    {
        _view.Unretire();
        _model = model;
        _detached = false;
        _house.Visible = true;
        _house.ProcessMode = ProcessModeEnum.Inherit;
        _solids.Clear();
        _doors.Clear();
        BuiltinDrawing.Apply(_view.Lane, model);
        if (model == null)
        {
            foreach (var child in _house.GetChildren()) child.QueueFree();
            _pieces.Clear();
            return;
        }
        var covered = model.FloorFinishes.Count > 0;
        _house.SkipGroundFloors = model.AdoptedStructureId != null && !covered;
        _house.Sync(model);
        for (var story = 0; story < _rooms.Length; story++)
            _rooms[story] = Rooms.DeriveRooms(model, story).Select((room) => room.Polygon.ToList()).ToList();
        Collide();
        Index(model);
        GD.Print($"House: {model.Walls.Count} walls, {_solids.Count} street walls, {_doors.Count} doors drawn in play");
        if (model.AdoptedStructureId is { } adopted)
        {
            var hidden = HouseholdView.HideAdopted(_view.City, adopted, covered);
            foreach (var (node, was) in hidden) node.Visible = was;
            _view.Retire(hidden.Select((h) => h.Node));
        }
    }

    // ---- Collision and doors -----------------------------------------------------------------

    /// <summary>
    /// Physics for the drawn house on <see cref="LaneCollision"/>'s layers: walls, floors, stairs, roofs,
    /// window frames and pieces on the world layer, the walls with a street face also on the solid layer
    /// (they pull the play camera in), door leaves on the door layer with their own kinematic bodies.
    /// </summary>
    void Collide()
    {
        foreach (var child in _house.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            switch (kind)
            {
                case "yard":
                    continue;
                case "opening" when node.Name.ToString().StartsWith("Door_"):
                    _doors.Add(new Door { Node = node, Rest = node.Rotation.Y });
                    DoorBody(node);
                    continue;
            }
            var solid = kind == "wall" && node.HasMeta("hearth_street_side") && node.GetMeta("hearth_street_side").AsInt32() != 0;
            foreach (var mesh in BuildKit.Meshes(node))
            {
                if (mesh.Mesh == null || mesh.Name.ToString().Contains("glass", StringComparison.OrdinalIgnoreCase)) continue;
                var shape = mesh.Mesh.CreateTrimeshShape();
                if (shape == null) continue;
                var body = Body(shape, LaneCollision.WorldLayer | (solid ? LaneCollision.SolidLayer : 0));
                mesh.AddChild(body);
                if (solid) _solids.Add(body.GetRid());
            }
            // Floors laid in kit modules are one MultiMesh: one flat shape over the tiles' tops.
            foreach (var multi in BuildKit.Walk(node).OfType<MultiMeshInstance3D>())
                if (TileShape(multi) is { } tiles) multi.AddChild(Body(tiles, LaneCollision.WorldLayer));
        }
    }

    static StaticBody3D Body(Shape3D shape, uint layer)
    {
        var body = new StaticBody3D { Name = "Collision", CollisionLayer = layer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = shape });
        return body;
    }

    static ConcavePolygonShape3D? TileShape(MultiMeshInstance3D multi)
    {
        var mm = multi.Multimesh;
        if (mm?.Mesh == null || mm.InstanceCount == 0) return null;
        var box = mm.Mesh.GetAabb();
        var faces = new Vector3[mm.InstanceCount * 6];
        for (var i = 0; i < mm.InstanceCount; i++)
        {
            var t = mm.GetInstanceTransform(i);
            var y = box.End.Y;
            var a = t * new Vector3(box.Position.X, y, box.Position.Z);
            var b = t * new Vector3(box.End.X, y, box.Position.Z);
            var c = t * new Vector3(box.End.X, y, box.End.Z);
            var d = t * new Vector3(box.Position.X, y, box.End.Z);
            faces[i * 6 + 0] = a; faces[i * 6 + 1] = b; faces[i * 6 + 2] = c;
            faces[i * 6 + 3] = a; faces[i * 6 + 4] = c; faces[i * 6 + 5] = d;
        }
        return new ConcavePolygonShape3D { Data = faces, BackfaceCollision = true };
    }

    /// <summary>A box round the leaf, riding the hinge (the piece's origin) as it turns.</summary>
    static void DoorBody(Node3D door)
    {
        var b = HouseholdView.LocalBox(door);
        if (b.Size == Vector3.Zero) return;
        var body = new AnimatableBody3D { Name = "DoorBody", SyncToPhysics = true, CollisionLayer = LaneCollision.DoorLayer, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(Mathf.Max(b.Size.X, 0.04f), Mathf.Max(b.Size.Y, 0.04f), Mathf.Max(b.Size.Z, 0.04f)) },
            Position = b.GetCenter(),
        });
        door.AddChild(body);
    }

    /// <summary>Doors swing open on their sprung hinge for anyone near (<see cref="LaneDoors.Swing"/>).</summary>
    void Swing(float dt)
    {
        foreach (var door in _doors)
        {
            if (!GodotObject.IsInstanceValid(door.Node)) continue;
            var at = door.Node.GlobalPosition;
            var open = false;
            foreach (var body in _state.Bodies)
            {
                if (new Vector2(body.X - at.X, body.Z - at.Z).Length() < LaneDoors.Reach && Mathf.Abs(body.Y - at.Y) < 1.6f)
                {
                    open = true;
                    break;
                }
            }
            (door.Angle, door.Speed) = LaneDoors.Swing(door.Angle, door.Speed, open ? LaneDoors.Open : 0f, dt);
            var r = door.Node.Rotation;
            door.Node.Rotation = new Vector3(r.X, door.Rest + door.Angle, r.Z);
        }
    }

    // ---- The play cutaway --------------------------------------------------------------------

    /// <summary>The story a body at this height stands on.</summary>
    double StoryAt(float y) => y > Stories.FinishedFloorY(1, Stories.GroundWallTop(_model!)) - 0.6 ? 1 : 0;

    bool InRoom(Vec2 local, double story)
    {
        var s = (int)Math.Clamp(story, 0, _rooms.Length - 1);
        return _rooms[s].Any((polygon) => Geom.PointInPolygon(local, polygon));
    }

    void Cut(float dt)
    {
        var model = _model!;
        var eye = _view.Camera.GlobalPosition;
        var player = _state.Player;
        var story = player is { } p ? StoryAt(p.Y) : 0;
        var local = player is { } q ? Geom.CityToLocal(model.CityAnchor, new Vec2(q.X, q.Z)) : (Vec2?)null;
        var inside = local is { } l && InRoom(l, story);
        var beside = !inside && local is { } b && Near(model, b, 2.5);
        var mode = _state.Walls;
        // The house the person is in or beside never pulls the camera in: its walls are cut instead.
        if ((inside || beside) && _solids.Count > 0)
        {
            var ignore = _view.Camera.Ignore;
            foreach (var rid in _solids) ignore.Add(rid);
            _view.Camera.Ignore = ignore;
        }
        var ease = 1f - Mathf.Exp(-dt * 9f);
        var lowered = new HashSet<string>();
        foreach (var piece in _pieces)
        {
            var node = piece.Node;
            if (!IsInstanceValid(node)) continue;
            var kind = piece.Kind;
            var level = piece.Story;
            if (kind is "opening" or "yard") continue;
            if (kind == "roof")
            {
                node.Visible = mode == WallMode.Up || !(inside || beside && Hides(node, eye, player!.Value));
                continue;
            }
            // Inside, the stories over the person are away (their floors, walls and pieces).
            var above = inside && mode != WallMode.Up && level > story;
            node.Visible = !above;
            // Out of physics too, or a click would land on the hidden floor overhead.
            node.ProcessMode = above ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
            if (kind != "wall" || above) continue;
            var stub = false;
            if (mode == WallMode.Down) stub = (inside || beside) && level == story;
            else if (mode == WallMode.Cut && level == story && player is { } feet)
            {
                var mid = node.ToGlobal(new Vector3(piece.Length / 2, 0, 0));
                var facing = (eye.X - mid.X) * (feet.X - mid.X) + (eye.Z - mid.Z) * (feet.Z - mid.Z) < 0;
                if (inside) stub = piece.Partition || facing;
                else if (beside) stub = facing && Hides(node, eye, feet);
            }
            var goal = stub ? Mathf.Min(1f, WallCutaway.StubRise / Mathf.Max(0.1f, piece.Height)) : 1f;
            var s = node.Scale;
            var y = s.Y + (goal - s.Y) * ease;
            if (Mathf.Abs(y - goal) < 0.004f) y = goal;
            if (y != s.Y) node.Scale = new Vector3(1, y, 1);
            if (stub && piece.WallId != null) lowered.Add(piece.WallId);
        }
        foreach (var piece in _pieces)
        {
            if (piece.Kind != "opening" || !IsInstanceValid(piece.Node)) continue;
            var shown = !(inside && mode != WallMode.Up && piece.Story > story) && !(piece.WallId != null && lowered.Contains(piece.WallId));
            piece.Node.Visible = shown;
            // A door or window put away with its wall leaves physics with it.
            piece.Node.ProcessMode = shown ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
        }
    }

    /// <summary>A drawn piece of the house as <see cref="Cut"/> needs it each frame, read once from its metadata.</summary>
    sealed record Piece(Node3D Node, string Kind, double Story, string? WallId, bool Partition, float Height, float Length);
    readonly List<Piece> _pieces = new();

    /// <summary>
    /// Reads the drawn pieces' metadata once per drawing. (Read every frame, each <c>GetMeta</c> made
    /// Godot strings, variants and names for the collector: thousands a frame.)
    /// </summary>
    void Index(HouseholdModel model)
    {
        _pieces.Clear();
        foreach (var child in _house.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            var story = node.GetMeta("hearth_story").AsDouble();
            var wallId = node.HasMeta("hearth_wall_id") ? node.GetMeta("hearth_wall_id").AsString() : null;
            var partition = node.HasMeta("hearth_street_side") && node.GetMeta("hearth_street_side").AsInt32() == 0;
            var wall = wallId == null ? null : model.Walls.FirstOrDefault((w) => w.Id == wallId);
            _pieces.Add(new Piece(node, kind, story, wallId, partition, (float)(wall?.Height ?? 2.4), wall == null ? 0 : (float)Geom.Dist(wall.A, wall.B)));
        }
    }

    static bool Near(HouseholdModel model, Vec2 at, double margin)
    {
        if (model.Walls.Count == 0) return false;
        var minX = model.Walls.Min((w) => Math.Min(w.A.X, w.B.X)) - margin;
        var maxX = model.Walls.Max((w) => Math.Max(w.A.X, w.B.X)) + margin;
        var minZ = model.Walls.Min((w) => Math.Min(w.A.Z, w.B.Z)) - margin;
        var maxZ = model.Walls.Max((w) => Math.Max(w.A.Z, w.B.Z)) + margin;
        return at.X >= minX && at.X <= maxX && at.Z >= minZ && at.Z <= maxZ;
    }

    /// <summary>True when the node's box stands between the camera and the person (knees to crown).</summary>
    static bool Hides(Node3D node, Vector3 eye, Vector3 feet)
    {
        // Unscaled: a stubbed wall must still count as the wall it was, or it would spring back up.
        var box = new Transform3D(node.GlobalBasis.Orthonormalized(), node.GlobalPosition) * HouseholdView.LocalBox(node);
        foreach (var h in new[] { 0.5f, 1.0f, 1.5f, 1.75f })
            if (box.Grow(0.05f).IntersectsSegment(eye, feet + new Vector3(0, h, 0))) return true;
        return false;
    }
}
