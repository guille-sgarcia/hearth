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
        if (_model != null && !_detached) Cut((float)delta);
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
        if (model == null)
        {
            foreach (var child in _house.GetChildren()) child.QueueFree();
            return;
        }
        var covered = model.FloorFinishes.Count > 0;
        _house.SkipGroundFloors = model.AdoptedStructureId != null && !covered;
        _house.Sync(model);
        for (var story = 0; story < _rooms.Length; story++)
            _rooms[story] = Rooms.DeriveRooms(model, story).Select((room) => room.Polygon.ToList()).ToList();
        if (model.AdoptedStructureId is { } adopted)
        {
            var hidden = HouseholdView.HideAdopted(_view.City, adopted, covered);
            foreach (var (node, was) in hidden) node.Visible = was;
            _view.Retire(hidden.Select((h) => h.Node));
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
        var ease = 1f - Mathf.Exp(-dt * 9f);
        var lowered = new HashSet<string>();
        foreach (var child in _house.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            var level = node.GetMeta("hearth_story").AsDouble();
            if (kind is "opening" or "yard") continue;
            if (kind == "roof")
            {
                node.Visible = mode == WallMode.Up || !(inside || beside && Hides(node, eye, player!.Value));
                continue;
            }
            // Inside, the stories over the person are away (their floors, walls and pieces).
            var above = inside && mode != WallMode.Up && level > story;
            node.Visible = !above;
            if (kind != "wall" || above) continue;
            var stub = false;
            if (mode == WallMode.Down) stub = (inside || beside) && level == story;
            else if (mode == WallMode.Cut && level == story && player is { } feet)
            {
                var partition = node.HasMeta("hearth_street_side") && node.GetMeta("hearth_street_side").AsInt32() == 0;
                var length = WallLength(node);
                var mid = node.ToGlobal(new Vector3(length / 2, 0, 0));
                var facing = (eye.X - mid.X) * (feet.X - mid.X) + (eye.Z - mid.Z) * (feet.Z - mid.Z) < 0;
                if (inside) stub = partition || facing;
                else if (beside) stub = facing && Hides(node, eye, feet);
            }
            var height = (float)(model.Walls.FirstOrDefault((w) => w.Id == node.GetMeta("hearth_wall_id").AsString())?.Height ?? 2.4);
            var goal = stub ? Mathf.Min(1f, WallCutaway.StubRise / Mathf.Max(0.1f, height)) : 1f;
            var s = node.Scale;
            var y = s.Y + (goal - s.Y) * ease;
            if (Mathf.Abs(y - goal) < 0.004f) y = goal;
            if (y != s.Y) node.Scale = new Vector3(1, y, 1);
            if (stub) lowered.Add(node.GetMeta("hearth_wall_id").AsString());
        }
        foreach (var child in _house.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build") || node.GetMeta("hearth_build").AsString() != "opening") continue;
            var level = node.GetMeta("hearth_story").AsDouble();
            node.Visible = !(inside && mode != WallMode.Up && level > story) && !lowered.Contains(node.GetMeta("hearth_wall_id").AsString());
        }
    }

    float WallLength(Node3D node)
    {
        var id = node.GetMeta("hearth_wall_id").AsString();
        var wall = _model!.Walls.FirstOrDefault((w) => w.Id == id);
        return wall == null ? 0 : (float)Geom.Dist(wall.A, wall.B);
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
