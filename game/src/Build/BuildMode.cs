using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.View;
using BuildRay = Hearth.Core.Building.Ray;
using World = Hearth.Core.Sim.World;

namespace Hearth.Build;

/// <summary>
/// Build mode (a port of <c>src/view/build-mode.ts</c> and the build side of <c>main.ts</c>).
///
/// <code>
/// var build = new BuildMode();             // once, anywhere in the 3D scene
/// AddChild(build);
/// build.Closed += (keep) => { var changed = build.Exit(keep); ... };    // Done (keep) or Cancel
/// build.Enter(world, playCamera, laneView); // the sim must not step while build mode is open
/// ...
/// bool changed = build.Exit();             // or let Done / Cancel close it; Exit(keep: false) undoes everything
/// </code>
///
/// While open it owns the camera (its own <see cref="BuildCamera"/>), the pointer and the keys,
/// and edits <c>world.Building</c> through a <see cref="BuildingSession"/>: every edit is checked by
/// the core validation (<c>Validate</c>, <c>Revise</c>), paid from the household's purse
/// (<c>Play.ApplyEdit</c>), and drawn in the editor. The sim publishes the result on <c>ReplaceWorld</c>.
/// Cancel puts the house and the purse back as they were on entering.
/// </summary>
public partial class BuildMode : Node3D
{
    /// <summary>Fastest a drag re-validates and re-syncs the world while the pointer moves, in ms.</summary>
    public const double DragSyncMs = 100;

    /// <summary>Done (true: keep the edits) or Cancel (false) was asked for. The listener calls <see cref="Exit"/>(keep), which says whether the house changed.</summary>
    public event Action<bool>? Closed;

    public bool Active { get; private set; }
    public HouseholdView Household { get; private set; } = null!;
    public BuildCamera Camera { get; private set; } = null!;
    public BuildHud Hud => _hud;
    public BuildingSession Session => _session;
    public int Level => _level;
    public string Walls => _walls;
    public string Hand => _hand;
    public Card? Tool => _tool;
    public string Category => _category;
    public string? SampleLabel => _sample?.Label;
    public Color? SampleColor => _sample?.Color;

    World _world = null!;
    BuildingSession _session = null!;
    Camera3D? _playCamera;
    LaneView? _lane;
    ProcessModeEnum _laneProcess;
    List<(Node3D Node, bool Was)> _laneHidden = new();
    readonly List<MeshInstance3D> _paint = new();
    Vector3? _originalCenter;
    readonly FrameClock _clock = new();
    ILatestThrottle<Vec2> _dragMoves = null!;
    ILatestThrottle<Vector2> _checks = null!;
    BuildHud _hud = null!;
    Node3D _ghostRoot = null!;

    HouseholdModel _entryModel = null!;
    HouseholdModel _opened = null!;
    string _previousLot = "";
    bool _hadLot;
    EconomySnapshot? _entryPurse;
    double _entryRevision;

    string _hand = "move";
    Card? _tool;
    string _category = "pieces";
    double _yaw;
    Vec2? _draft;
    bool _drawing;
    int _serial = 1;
    string _ground = "rise";
    int _level;
    double _runHeight = 2.4;
    string _walls = "cut";
    Sample? _sample;
    Drag? _drag;
    (string Kind, string Id)? _selected;
    Vector2 _mouse;
    bool _shift;

    sealed record Sample(string Kind, string Finish, string Label, Color Color);

    sealed class Drag
    {
        public HouseholdModel Origin = null!;
        public Func<Vec2, BuildingResult<HouseholdModel>> Apply = null!;
        public string? PieceId;
        public bool Previewed;
        public string? Refusal;
    }

    sealed record EconomySnapshot(Hearth.Core.Economy.EconomyState Economy, Dictionary<string, double> Money);

    public override void _Ready()
    {
        Name = "BuildMode";
        Household = new HouseholdView();
        AddChild(Household);
        _ghostRoot = new Node3D { Name = "Ghost" };
        AddChild(_ghostRoot);
        Camera = new BuildCamera { Name = "BuildCamera" };
        AddChild(Camera);
        _hud = new BuildHud(this) { Name = "BuildHud" };
        AddChild(_hud);
        _dragMoves = Throttle.LatestThrottle<Vec2>((point) =>
        {
            if (ApplyDragPoint(point)) Sync(pieceId: _drag?.PieceId);
        }, DragSyncMs, _clock);
        _checks = Throttle.LatestThrottle<Vector2>(Check, DragSyncMs, _clock);
        Visible = false;
        _hud.Visible = false;
        SetProcess(false);
        SetProcessUnhandledInput(false);
    }

    // ---- Enter / Exit ------------------------------------------------------------------------

    /// <summary>
    /// Open build mode on <paramref name="world"/>'s household. <paramref name="camera"/> is the play
    /// camera, given back on <see cref="Exit"/>. With <paramref name="lane"/> the lane's own drawing of
    /// an adopted house is put away (the household draws it) and the lane's cutaway is paused.
    /// Open the played household’s own lot, even when visiting someone else.
    /// </summary>
    public void Enter(World world, Camera3D camera, LaneView? lane = null, HouseholdModel? opened = null)
    {
        if (Active) Exit();
        _world = world;
        _playCamera = camera;
        _lane = lane;
        opened ??= BuildLife.OpenHome(world).Value;
        if (opened == null) throw new InvalidOperationException("Choose a household first");
        _previousLot = world.BuildingLot;
        _hadLot = world.Buildings.TryGetValue(opened.ResidencePlaceId, out var original);
        _entryModel = Model.CloneModel(original ?? opened);
        _opened = Model.CloneModel(opened);
        _entryRevision = world.BuildRevision;
        _entryPurse = new EconomySnapshot(world.Economy, world.Agents.ToDictionary((a) => a.Id, (a) => a.Money));
        _session = new BuildingSession("cinder-lane", opened);
        _whole = null;
        _hand = "move";
        _tool = null;
        _draft = null;
        _drag = null;
        _selected = null;
        _level = 0;
        _walls = "cut";
        _entryHome = double.NaN;
        _lastRooms = new();
        Active = true;
        Visible = true;
        _hud.Visible = true;
        SetProcess(true);
        SetProcessUnhandledInput(true);
        var said = $"Editing {Hearth.Core.Sim.Layout.StructureById(opened.ResidencePlaceId)?.Name ?? opened.ResidencePlaceId}";
        if (_lane != null)
        {
            _laneProcess = _lane.ProcessMode;
            // Stand every wall of the lane (the play cutaway is not build mode's), then pause it.
            _lane.Cutaway.Update(null, camera.GlobalPosition, WallMode.Up, 10f);
            _lane.ProcessMode = ProcessModeEnum.Disabled;
        }
        Sync(said);
        FrameHouse();
        Camera.Current = true;
        Camera.Snap();
    }

    /// <summary>
    /// Close build mode. <paramref name="keep"/> false puts the house and the purse back as they were
    /// on <see cref="Enter"/>. Returns whether the world's household changed.
    /// </summary>
    public bool Exit(bool keep = true)
    {
        if (!Active) return false;
        DropDrag();
        ClearGhost();
        if (!keep)
        {
            if (_hadLot) _world.Building = _entryModel;
            else _world.Buildings.Remove(_entryModel.ResidencePlaceId);
            _world.BuildingLot = _previousLot;
            if (_entryPurse != null)
            {
                _world.Economy = _entryPurse.Economy;
                foreach (var agent in _world.Agents)
                    if (_entryPurse.Money.TryGetValue(agent.Id, out var money)) agent.Money = money;
            }
            _world.BuildRevision += 1;
        }
        var changed = keep && _world.BuildRevision != _entryRevision && !SameModel(_entryModel, _world.Building);
        ReleaseLane();
        if (_lane != null)
        {
            _lane.Materials.Land?.Shape(FieldTerrain.All(_world.Buildings.Values), _lane.Materials.Tufts, _lane.Materials.Flora);
            _lane.ProcessMode = _laneProcess;
        }
        ClearTags();
        ClearMark();
        // A settle stopped part way leaves nothing hanging over its floor.
        FinishSettles();
        Active = false;
        Visible = false;
        _hud.Visible = false;
        SetProcess(false);
        SetProcessUnhandledInput(false);
        Camera.Current = false;
        if (_playCamera != null && GodotObject.IsInstanceValid(_playCamera)) _playCamera.Current = true;
        return changed;
    }

    static bool SameModel(HouseholdModel a, HouseholdModel b) =>
        System.Text.Json.JsonSerializer.Serialize(a, Hearth.Core.Js.JsJson.Options) == System.Text.Json.JsonSerializer.Serialize(b, Hearth.Core.Js.JsJson.Options);

    /// <summary>Done: <see cref="Closed"/>(true). The listener calls <c>Exit(true)</c>; with none, build mode exits itself.</summary>
    public void Done()
    {
        if (HomePlots.ExitRefusal(_world, _session.Model, _opened) is { } why)
        {
            Toast($"{why} before leaving your home");
            return;
        }
        Close(true);
    }

    public HomeChecklist? Checklist { get; private set; }
    public void BuildStarter() => Commit(StarterHome.Build(_session.Model), "Starter cottage built");

    /// <summary>Cancel: <see cref="Closed"/>(false). The listener calls <c>Exit(false)</c>; with none, build mode exits itself.</summary>
    public void Cancel() => Close(false);

    void Close(bool keep)
    {
        if (!Active) return;
        Closed?.Invoke(keep);
        if (Active) Exit(keep);
    }

    void FrameHouse()
    {
        var model = _session.Model;
        var points = model.Walls.SelectMany((w) => new[] { w.A, w.B }).ToList();
        var centre = points.Count > 0
            ? new Vec2(points.Average((p) => p.X), points.Average((p) => p.Z))
            : HomePlots.Find(model.AdoptedStructureId) is { } plot ? new Vec2((plot.MinX + plot.MaxX) / 2, (plot.MinZ + plot.MaxZ) / 2)
            : Geom.CityToLocal(model.CityAnchor, new Vec2(_playCamera?.GlobalPosition.X ?? 0, _playCamera?.GlobalPosition.Z ?? 0));
        var city = Geom.LocalToCity(model.CityAnchor, centre);
        Camera.Yaw = -0.35f;
        Camera.Pitch = 0.78f;
        Camera.Distance = 17f;
        // The catalogue covers the foot of the screen: aim a little short of the house so it sits above it.
        Camera.Focus = new Vector3((float)city.X, 1.2f, (float)city.Z) + new Vector3(Mathf.Sin(Camera.Yaw), 0, Mathf.Cos(Camera.Yaw)) * 2.6f;
    }

    // ---- Sync --------------------------------------------------------------------------------

    /// <summary>Hand the session's house to the world (and the sim), redraw it, and say so.</summary>
    /// <summary>For stills (<see cref="BuildScript"/>): take every piece out of the house, unpaid.</summary>
    public void Empty()
    {
        foreach (var piece in _session.Model.Furniture.ToList()) _session.RemoveFurniture(piece.Id);
        Sync();
    }

    /// <summary>For stills: stand a shelf piece in the house as if placed, unpaid. The refusal, or null.</summary>
    public string? Lay(string id, Vec2 at, double yaw)
    {
        if (Cards.Find(id) is not { Kind: { } kind, Footprint: { } footprint } card) return "no such piece";
        var added = _session.AddFurniture(new FurniturePiece { Id = $"{id}-{_session.Model.Furniture.Count}", Kind = kind, Catalog = card.Catalog, Position = at, Rotation = yaw, Footprint = footprint, Story = _level });
        if (!added.Ok) return string.Join(", ", (added.Issues ?? new()).Select((i) => i.Message));
        Sync();
        return null;
    }

    void Sync(string? message = null, string? pieceId = null)
    {
        BuildLife.BeginFacadeEdit(_opened, _session.Model, BuildLife.AshBathOn(_world));
        _world.Building = _session.Model;
        var player = _world.Agents.FirstOrDefault(a => a.Role == "player");
        var residents = _world.Households.FirstOrDefault(h => h.Id == player?.HouseholdId)?.MemberIds.Count ?? 1;
        Checklist = HomePlots.Find(_session.Model.AdoptedStructureId) != null ? HomePlots.Check(_session.Model, residents) : null;
        _world.BuildRevision += 1;
        // The sim is paused and still owns the live walk field. Publishing previews
        // would recompute reachability from every doorstep on each mouse movement.
        if (pieceId != null)
        {
            Household.RefreshPiece(_session.Model, pieceId);
            if (_whole is { } all) _whole = all with { Model = _session.Model };
            // (The lane's own furniture is drawn again only if some of it was dragged, or carried along.)
            FinishSync(message, !_laneDrawn.SequenceEqual(_session.Model.Furniture.Where(piece => piece.Builtin != null)));
            return;
        }
        if (_lane != null && _whole is var (drawn, onGround, wallsDown) && onGround == (_level == 0) && wallsDown == (_walls == "down") && Model.OnlyGroundDiffers(drawn, _session.Model))
        {
            DrawGround();
            return;
        }
        DrawHouse();
        FinishSync(message);

        void DrawGround()
        {
            var was = _patches;
            _patches = FieldTerrain.All(_world.Buildings.Values);
            _lane!.Materials.Land?.Shape(_patches, _lane.Materials.Tufts, _lane.Materials.Flora);
            Household.Lawn = _patches;
            Household.SyncGround(_session.Model);
            _whole = (_session.Model, _level == 0, _walls == "down");
            // (The lane's own furniture stays as it is, unless some of it is out on the ground that changed.)
            FinishSync(message, _world.Buildings.Values.Any(house => YardGround.MovesBuiltins(house, was, _patches)));
        }
    }

    /// <summary>What <see cref="DrawHouse"/> last drew, and how: after an edit to the ground alone the house need not be drawn again.</summary>
    (HouseholdModel Model, bool OnGround, bool WallsDown)? _whole;
    /// <summary>The lane's own furniture this house carries, as <see cref="BuiltinDrawing"/> last drew it.</summary>
    List<FurniturePiece> _laneDrawn = new();

    void ReleaseLane()
    {
        foreach (var mesh in _paint)
        {
            mesh.Visible = false;
            mesh.QueueFree();
        }
        _paint.Clear();
        foreach (var (node, was) in _laneHidden)
            if (GodotObject.IsInstanceValid(node)) node.Visible = was;
        // The cutaway decides whether to show fittings from their wall's visibility.
        if (_originalCenter != null) _lane!.Cutaway.Update(null, Camera.GlobalPosition, WallMode.Up, 10f);
        _originalCenter = null;
        _laneHidden.Clear();
    }

    void DrawHouse()
    {
        if (_lane != null)
        {
            _patches = FieldTerrain.All(_world.Buildings.Values);
            _lane.Materials.Land?.Shape(_patches, _lane.Materials.Tufts, _lane.Materials.Flora);
        }
        ReleaseLane();
        Household.ClearLane();
        var keepRoof = false;
        var model = _session.Model;
        // Above ground or with every wall lowered we need the editor's individual stubs.
        if (_lane != null && _level == 0 && _walls != "down" &&
            Hearth.Core.Sim.Layout.StructureById(model.ResidencePlaceId) is { } lot)
        {
            var kept = Household.UseOriginal(_lane, model, BuildLife.AshBathOn(_world), (paint, _) => _paint.Add(paint));
            keepRoof = kept.Roof;
            if (kept.Walls)
                _originalCenter = new Vector3((float)(lot.MinX + lot.MaxX) / 2, 0, (float)(lot.MinZ + lot.MaxZ) / 2);
        }
        var covered = _session.Model.FloorFinishes.Count > 0;
        Household.SkipGroundFloors = _session.Model.AdoptedStructureId != null && HomePlots.Find(_session.Model.AdoptedStructureId) == null && !covered;
        Household.Lawn = _patches;
        Household.SyncEdit(model);
        if (HomePlots.Find(_session.Model.AdoptedStructureId) is { } plot)
        {
            var line = new StandardMaterial3D { AlbedoColor = new Color("#ffdc8c"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
            void Edge(double x, double z, float w, float d) => Household.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(w, 0.025f, d), Material = line },
                Position = new Vector3((float)x, 0.07f, (float)z),
            });
            foreach (var z in new[] { plot.MinZ, plot.MaxZ }) Edge((plot.MinX + plot.MaxX) / 2, z, 12, 0.055f);
            foreach (var x in new[] { plot.MinX, plot.MaxX }) Edge(x, (plot.MinZ + plot.MaxZ) / 2, 0.055f, 12);
        }
        _ghostRoot.Transform = Household.Transform;
        if (_lane != null && _session.Model.AdoptedStructureId is { } adopted)
        {
            var keep = _originalCenter != null;
            if (!keep || Household.Replaced.Count != 0) Household.MountFront(_lane, model);
            if (!keep || !keepRoof || covered)
                _laneHidden = HouseholdView.HideAdopted(_lane, adopted, covered, keep, keepRoof);
            foreach (var node in Household.Replaced)
            {
                _laneHidden.Add((node, node.Visible));
                node.Visible = false;
            }
        }
        _whole = (model, _level == 0, _walls == "down");
        // The lane is paused. Retire any batch containing a wall the editor just hid.
        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null, merge: false);
    }

    /// <summary>The frame that last drew an edit.</summary>
    ulong _drew;

    void FinishSync(string? message, bool lanePieces = true)
    {
        if (_lane != null && lanePieces)
        {
            BuiltinDrawing.ApplyAll(_lane.Lane, _world.Buildings.Values);
            _laneDrawn = _session.Model.Furniture.Where(piece => piece.Builtin != null).Select(piece => piece.DeepCopy()).ToList();
        }
        _drew = Engine.GetProcessFrames();
        ResumeSettles();
        _marked = null;
        if (message != null) Toast(message);
        PaintRooms(message != null && _lastRooms.Count > 0);
        _hud.Paint();
    }

    public void Toast(string text) => _hud.Toast(text);

    PursePort Purse() => BuildLife.PursePort(_world);

    /// <summary>The marks the player's household holds now.</summary>
    public double Money => _world.Agents.FirstOrDefault((a) => a.Role == "player")?.Money ?? 0;

    /// <summary>What this visit has cost so far (refunds count back).</summary>
    public double Spent => (_entryPurse?.Money.GetValueOrDefault(_world.Agents.FirstOrDefault((a) => a.Role == "player")?.Id ?? "") ?? Money) - Money;

    public bool CanUndo => _session.CanUndo();
    public bool CanRedo => _session.CanRedo();

    // ---- Per frame ---------------------------------------------------------------------------

    public override void _Process(double delta)
    {
        if (!Active) return;
        if (_recheckAfter is { } frame && Engine.GetProcessFrames() > frame)
        {
            _recheckAfter = null;
            PointerMove();
        }
        if (_ghost != null && _tool is { Kind: not null } card && _previewStage < 2)
            Hearth.Play.DrawnHouse.PrepareShopPiece(card, collision: _previewStage++ == 1);
        _clock.Tick();
        StepSettles((float)delta);
        MarkSelected();
        ApplyCut((float)delta);
        // (The lane is paused, so what of it still waits to be merged is merged from here, but not in a frame that drew an edit.)
        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null, merge: _drew != Engine.GetProcessFrames());
        _hud.Track(_mouse);
        PlaceTags();
    }

    /// <summary>
    /// Build view walls (the editing branch of neighborhood.ts): every story but the one being edited
    /// is away; roofs show only with the walls up; with the walls cut, a wall between the camera and
    /// the house comes down to a stub; with the walls down every wall is a stub.
    /// </summary>
    void ApplyCut(float delta)
    {
        if (_originalCenter != null)
        {
            _lane!.Cutaway.Update(_walls == "cut" ? _originalCenter : null, Camera.GlobalPosition, WallMode.Cut, delta);
            foreach (var (node, _) in _laneHidden) if (node.Visible) node.Visible = false;
        }
        var eye = Camera.GlobalPosition;
        var focus = Camera.Focus;
        var lowered = new HashSet<string>();
        foreach (var child in Household.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            var story = node.GetMeta("hearth_story").AsDouble();
            if (kind == "roof")
            {
                node.Visible = _walls == "up";
                continue;
            }
            if (kind is "opening" or "yard") continue;
            // Only the story being edited shows (neighborhood.ts: the others would hide it or float under it).
            if (story != _level)
            {
                node.Visible = false;
                continue;
            }
            node.Visible = true;
            if (kind != "wall") continue;
            var stub = false;
            if (story == _level)
            {
                if (_walls == "down") stub = true;
                else if (_walls == "cut")
                {
                    var mid = node.ToGlobal(new Vector3(WallLength(node) / 2, 0, 0));
                    stub = (eye.X - mid.X) * (focus.X - mid.X) + (eye.Z - mid.Z) * (focus.Z - mid.Z) < 0;
                }
            }
            else if (story < _level) stub = false;
            var height = (float)WallHeight(node);
            var goal = stub ? Hearth.Play.DrawnHouse.StubScale(height, story) : 1f;
            var s = node.Scale;
            node.Scale = new Vector3(1, s.Y + (goal - s.Y) * 0.35f, 1);
            HouseholdView.CutHeads(node, stub);
            if (stub) lowered.Add(node.GetMeta("hearth_wall_id").AsString());
        }
        foreach (var child in Household.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            if (kind != "opening") continue;
            var story = node.GetMeta("hearth_story").AsDouble();
            node.Visible = story == _level && !lowered.Contains(node.GetMeta("hearth_wall_id").AsString());
        }
    }

    float WallLength(Node3D node)
    {
        var id = node.GetMeta("hearth_wall_id").AsString();
        var wall = _session.Model.Walls.FirstOrDefault((w) => w.Id == id);
        return wall == null ? 0 : (float)Geom.Dist(wall.A, wall.B);
    }

    double WallHeight(Node3D node)
    {
        var id = node.GetMeta("hearth_wall_id").AsString();
        return _session.Model.Walls.FirstOrDefault((w) => w.Id == id)?.Height ?? 2.4;
    }

    // ---- Input -------------------------------------------------------------------------------

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active) return;
        switch (e)
        {
            case InputEventMouseMotion m:
                _mouse = m.Position;
                _shift = m.ShiftPressed;
                PointerMove();
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Left:
                _mouse = b.Position;
                _shift = b.ShiftPressed;
                if (b.Pressed) PointerDown();
                else PointerUp();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey k when k.Pressed && !k.Echo:
                if (Key(k)) GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>The keys of build-mode.ts, plus story (Page Up / Page Down), the plan camera (T) and Escape.</summary>
    public bool Key(InputEventKey e)
    {
        var key = e.Keycode;
        // A key in the middle of a drag first puts the dragged piece back: undone mid-drag, its release
        // applied the move again on the undone house and refunded the same price twice.
        if (_drag != null && key is Godot.Key.Z or Godot.Key.Y or Godot.Key.R or Godot.Key.H)
        {
            _session.Replace(_drag.Origin);
            DropDrag();
            Sync();
        }
        switch (key)
        {
            case Godot.Key.Z:
                if (e.ShiftPressed && (e.CtrlPressed || e.MetaPressed)) Redo();
                else Undo();
                return true;
            case Godot.Key.Y:
                Redo();
                return true;
            case Godot.Key.R:
                Rotate();
                return true;
            case Godot.Key.H when _tool?.Tool == "roof":
                if (StoryRoof() is { } hip) Commit(Validate.TrySetStoryRoofForm(_session.Model, _level, hip.Form == "hip" ? "gable" : "hip"), "Hip");
                return true;
            case Godot.Key.H:
                CycleWalls();
                return true;
            case Godot.Key.C when _tool?.Tool == "roof":
                if (StoryRoof() is { } stack) Commit(Revise.TrySetChimney(_session.Model, stack.Id, stack.Chimney != true), stack.Chimney == true ? "Chimney off" : "Chimney");
                return true;
            case Godot.Key.D when e.AltPressed && _tool?.Tool == "roof":
                if (StoryRoof() is { } dormer) Commit(Revise.TrySetDormer(_session.Model, dormer.Id, dormer.Dormer != true), "Dormer");
                return true;
            case Godot.Key.Pageup:
                StoryUp();
                return true;
            case Godot.Key.Pagedown:
                StoryDown();
                return true;
            case Godot.Key.T:
                ToggleCamera();
                return true;
            case Godot.Key.Escape:
                if (_draft != null || _tool != null)
                {
                    _draft = null;
                    _drawing = false;
                    ChooseHand("move");
                    return true;
                }
                // Nothing in hand: Escape leaves, keeping the house (main.ts).
                Done();
                return true;
        }
        return false;
    }

    RoofSpan? StoryRoof() => Enumerable.Reverse(_session.Model.Roofs).FirstOrDefault((roof) => Stories.StoryOf(roof.Story) == _level);

    // ---- Commands the HUD calls --------------------------------------------------------------

    public void ChooseHand(string hand, Card? card = null)
    {
        _hand = hand;
        if (hand == "place") _tool = card;
        else _tool = null;
        _draft = null;
        _drawing = false;
        ClearGhost();
        _hud.Paint();
        PointerMove();
    }

    /// <summary>Pick a hand by id (move, wall, room, sample, finish, clear, turn) or a shelf card by id.</summary>
    public void Choose(string id)
    {
        var hand = Cards.Hands.Any((h) => h.Id == id);
        var card = Cards.Find(id);
        if (hand && card == null) ChooseHand(id);
        else if (card != null) ChooseHand("place", card);
    }

    public void ShowCategory(string id)
    {
        _category = id;
        _hud.ShowCategory(id);
    }

    public void Undo()
    {
        if (Hearth.Core.Building.Play.UndoEdit(_session, Purse())) Sync("Undone");
        else Toast("Nothing to undo");
    }

    public void Redo()
    {
        if (Hearth.Core.Building.Play.RedoEdit(_session, Purse())) Sync("Redone");
        else Toast("Nothing to redo");
    }

    public void StoryUp() => SetLevel(Math.Min((int)Stories.MAX_STORY, _level + 1));

    public void StoryDown() => SetLevel(Math.Max(0, _level - 1));

    public void SetLevel(int level)
    {
        var changedFloor = (_level == 0) != (level == 0);
        _level = level;
        if (changedFloor && _lane != null) DrawHouse();
        _draft = null;
        ClearGhost();
        var focus = Camera.Focus;
        Camera.Focus = new Vector3(focus.X, 1.2f + (float)Stories.CanonicalFloorY(level) - 0.34f, focus.Z);
        PaintRooms(false);
        _hud.Paint();
    }

    public void CycleWalls()
    {
        SetWalls(_walls == "up" ? "cut" : _walls == "cut" ? "down" : "up");
    }

    public void SetWalls(string walls)
    {
        var changedDrawing = (_walls == "down") != (walls == "down");
        _walls = walls;
        if (changedDrawing && _lane != null) DrawHouse();
        _hud.Paint();
    }

    public void ToggleCamera()
    {
        Camera.TopDown = !Camera.TopDown;
        if (Camera.TopDown) Camera.Distance = Mathf.Max(Camera.Distance, 16f);
        _hud.Paint();
    }

    /// <summary>Absolute free rotation, in degrees, for a selected piece or the placement ghost.</summary>
    public void Aim(double degrees)
    {
        if (!double.IsFinite(degrees)) return;
        var angle = (degrees % 360) * Math.PI / 180;
        if (_hand == "move" && SelectedPiece is { } piece)
        {
            if (Commit(Revise.TryTurnFurniture(_session.Model, piece.Id, angle), "Turned")) Settle(piece.Id, 0.12f);
        }
        else
        {
            _yaw = angle;
            PointerMove();
        }
    }

    void Rotate()
    {
        _yaw += Math.PI / 2;
        if (_selected is { Kind: "furniture" } sf && _session.Model.Furniture.FirstOrDefault((p) => p.Id == sf.Id) is { } piece)
        {
            if (Commit(Revise.TryTurnFurniture(_session.Model, piece.Id, piece.Rotation + Math.PI / 2), "Turned"))
                Settle(piece.Id, 0.12f);
        }
        else if (_selected is { Kind: "stair" } ss && _session.Model.Stairs.FirstOrDefault((s) => s.Id == ss.Id) is { } stair)
            Commit(Revise.TryTurnStair(_session.Model, stair.Id, stair.Rotation + Math.PI / 2), "Turned");
        else if (_tool?.Tool == "terrain")
        {
            _ground = _ground == "rise" ? "dip" : _ground == "dip" ? "terrace" : "rise";
            Toast(_ground);
        }
        else if (_tool?.Tool == "roof" && StoryRoof() is { } roof)
        {
            var covering = roof.Covering == "shingle" ? "slate" : "shingle";
            var changed = Validate.TrySetStoryRoofCovering(_session.Model, _level, covering);
            if (changed.Ok)
            {
                var dormer = Revise.TrySetDormer(changed.Value, roof.Id, roof.Dormer != true);
                Commit(dormer.Ok ? Revise.TrySetChimney(dormer.Value, roof.Id, roof.Chimney == true) : changed, covering);
            }
        }
        PointerMove();
    }

    // ---- Rays --------------------------------------------------------------------------------

    /// <summary>The pointer's ray in the household's own frame (build-mode.ts rayOf).</summary>
    public BuildRay? RayAt(Vector2 screen)
    {
        if (!Camera.IsInsideTree()) return null;
        var o = Camera.ProjectRayOrigin(screen);
        var d = Camera.ProjectRayNormal(screen);
        var anchor = _session.Model.CityAnchor;
        var local = Geom.CityToLocal(anchor, new Vec2(o.X, o.Z));
        var c = Math.Cos(-anchor.Yaw);
        var s = Math.Sin(-anchor.Yaw);
        return new BuildRay(
            new Vec3(local.X, o.Y - (_session.Model.Foundation?.Height ?? 0), local.Z),
            new Vec3(d.X * c + d.Z * s, d.Y, -d.X * s + d.Z * c));
    }

    List<FieldTerrain> _patches = new();

    /// <summary>Where the ray meets the floor being edited, unsnapped.</summary>
    Vec2? RawFloor(BuildRay? ray, int level)
    {
        if (ray is not { } r) return null;
        var plane = level > 0 ? Stories.CanonicalFloorY(level) : 0;
        var t = Math.Abs(r.Direction.Y) < 1e-8 ? -1 : (plane - r.Origin.Y) / r.Direction.Y;
        Vec2? flat = t < 0 ? null : new Vec2(r.Origin.X + r.Direction.X * t, r.Origin.Z + r.Direction.Z * t);
        if (level != 0 || _patches.Count == 0) return flat;
        var indoors = flat is { } floor && Stories.OnWalkableFloor(_session.Model, 0, floor);
        // A floor is seen only if no hill is before it; over a hollow there is none.
        if (HillUnder(r) is { } met)
        {
            var at = Geom.CityToLocal(_session.Model.CityAnchor, new Vec2(met.At.X, met.At.Z));
            return indoors && met.Far > t || met.Far > t && UnderHouse(at) ? flat : at;
        }
        if (indoors || flat == null) return flat;
        // Level grass lies lower than the floor of a house on a raised foundation.
        var grass = (Stories.EXTERIOR_GROUND - (_session.Model.Foundation?.Height ?? 0) - r.Origin.Y) / r.Direction.Y;
        var lawn = new Vec2(r.Origin.X + r.Direction.X * grass, r.Origin.Z + r.Direction.Z * grass);
        return grass < 0 || UnderHouse(lawn) ? flat : lawn;

        // Below the floor's height the ray may go in through the foundation: nothing behind that is pointed at.
        bool UnderHouse(Vec2 p) => flat is { } from && (Stories.OnWalkableFloor(_session.Model, 0, p) ||
            _session.Model.Walls.Any(wall => Stories.StoryOf(wall.Story) == 0 && Geom.SegmentsCross(from, p, wall.A, wall.B)));
    }

    /// <summary>The hill or hollow the ray meets first, in city metres (<see cref="TerrainGrid.Meet"/>).</summary>
    (Vec3 At, double Far)? HillUnder(BuildRay r)
    {
        if (_patches.Count == 0) return null;
        var anchor = _session.Model.CityAnchor;
        var origin = Geom.LocalToCity(anchor, new Vec2(r.Origin.X, r.Origin.Z));
        var ahead = Geom.LocalToCity(anchor, new Vec2(r.Origin.X + r.Direction.X, r.Origin.Z + r.Direction.Z));
        return TerrainGrid.Meet(_patches, new(origin.X, r.Origin.Y + (_session.Model.Foundation?.Height ?? 0), origin.Z), new(ahead.X - origin.X, r.Direction.Y, ahead.Z - origin.Z));
    }

    /// <summary>The wall the ray meets, if no hill of the yard is before it.</summary>
    WallHit? WallUnder(BuildRay ray, double? story = null) =>
        Edit.HitWall(_session.Model, ray, story) is { } hit && !(HillUnder(ray) is { } met && met.Far < hit.T - .02) ? hit : null;

    Vec2? FloorPoint(BuildRay? ray) => RawFloor(ray, _level) is { } p ? Edit.Snap(p) : null;

    /// <summary>A screen point over a household-local floor point (for scripted pointers).</summary>
    public Vector2 ScreenOf(Vec2 local, double? y = null)
    {
        var city = Geom.LocalToCity(_session.Model.CityAnchor, local);
        var height = (y ?? (_level > 0 ? Stories.CanonicalFloorY(_level) : 0)) + (_session.Model.Foundation?.Height ?? 0);
        if (y == null && _level == 0 && _patches.Count > 0 && !Stories.OnWalkableFloor(_session.Model, 0, local))
            height = Occupy.TerrainHeight(_patches, city.X, city.Z);
        return Camera.UnprojectPosition(new Vector3((float)city.X, (float)height, (float)city.Z));
    }
}
