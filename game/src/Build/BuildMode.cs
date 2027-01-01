using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Building;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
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
    string _category = "seats";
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
    // (A piece checked in one colour is not the piece bought in another.)
    string? _finishPicked;
    string? _previewFinish { get => _finishPicked; set { _finishPicked = value; _checkedPiece = null; } }
    bool _usingCursor;
    double _lastShownCost = double.NaN;
    string _lastShownKey = "";
    Node3D? _plotOutline;
    string _plotOutlineId = "";
    double _keyHoldTime;
    double _keyRepeatCooldown;
    Vector2 _heldDir;
    public bool IsInteracting => _drag != null || _drawing;
    internal Vector2 LastMouse => _mouse;

    /// <summary>The slip shown beside a piece being placed or selected (design section 12; passive information only).</summary>
    public sealed record BuildSlip(
        string Title,
        bool Fits,
        bool CanPay,
        double Cost,
        double Have,
        double Left,
        string Breakdown,
        string Line,
        Vector3 WorldPos,
        string Dimension,
        bool IsPlacing,
        List<Swatch> Swatches,
        string? ActiveFinish,
        bool HasOriginal);

    public enum BuildRegion { World, Shelf, Tools }
    public BuildRegion Region { get; private set; } = BuildRegion.World;
    Vec2? _cursor;
    double _stickCooldown;

    public BuildSlip? Slip { get; private set; }
    public string? PreviewFinish => _previewFinish;
    public bool HasUnsavedEdits => Active && (CanUndo || Math.Abs(Spent) > 0.5);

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
        _previewFinish = null;
        Slip = null;
        _draft = null;
        _drag = null;
        _selected = null;
        _level = 0;
        _walls = "cut";
        _entryHome = double.NaN;
        _lastRooms = new();
        _suppressAt = null;
        _cursor = null;
        _usingCursor = _pointed = false;
        _lastShownCost = double.NaN;
        _lastShownKey = "";
        _heldDir = Vector2.Zero;
        _keyHoldTime = 0;
        Region = BuildRegion.World;
        Active = true;
        Visible = true;
        _hud.Visible = true;
        _hud.OnEnter();
        SetProcess(true);
        SetProcessInput(true);
        SetProcessUnhandledInput(true);
        // Warm baseline walkability cache off the UI frame so the very first furniture check doesn't stall.
        var warmModel = opened;
        _ = System.Threading.Tasks.Task.Run(() => { try { Reach.WarmCache(warmModel); } catch { } });
        var said = $"Editing {Hearth.Core.Sim.Layout.StructureById(opened.ResidencePlaceId)?.Name ?? opened.ResidencePlaceId}";
        if (_lane != null)
        {
            _laneProcess = _lane.ProcessMode;
            // Stand every wall of the lane (the play cutaway is not build mode's), then pause it.
            _lane.Cutaway.Update(null, camera.GlobalPosition, WallMode.Up, 10f);
            _lane.ProcessMode = ProcessModeEnum.Disabled;
        }
        Sync(said, touch: false);
        FrameHouse();
        Camera.Current = true;
        Camera.Snap();
        ApplyCut(force: true);
        PlaceTags(force: true);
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
        SetProcessInput(false);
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
        // Frame the active room (where the played person stands, or the central room) closer so furniture reads clearly above the shelf.
        Vec2? roomCentre = null;
        var rooms = Rooms.DeriveRooms(model, _level);
        var player = _world.Agents.FirstOrDefault((a) => a.Role == "player");
        if (rooms.Count > 0 && player != null)
        {
            var localPlayer = Geom.CityToLocal(model.CityAnchor, new Vec2(player.X, player.Z));
            var inRoom = rooms.FirstOrDefault((r) => Geom.PointInPolygon(localPlayer, r.Polygon));
            if (inRoom != null) roomCentre = Geom.Centroid(inRoom.Polygon);
        }
        var points = model.Walls.SelectMany((w) => new[] { w.A, w.B }).ToList();
        var centre = roomCentre
            ?? (points.Count > 0
                ? new Vec2(points.Average((p) => p.X), points.Average((p) => p.Z))
                : HomePlots.Find(model.AdoptedStructureId) is { } plot ? new Vec2((plot.MinX + plot.MaxX) / 2, (plot.MinZ + plot.MaxZ) / 2)
                : Geom.CityToLocal(model.CityAnchor, new Vec2(_playCamera?.GlobalPosition.X ?? 0, _playCamera?.GlobalPosition.Z ?? 0)));
        _cursor = Edit.Snap(centre);
        var city = Geom.LocalToCity(model.CityAnchor, centre);
        Camera.Yaw = -0.35f;
        Camera.Pitch = 0.78f;
        Camera.Distance = roomCentre != null ? 13.8f : 16.5f;
        // The catalogue covers the foot of the screen: aim a little short of the room so it sits cleanly above the shelf.
        Camera.Focus = new Vector3((float)city.X, 1.2f, (float)city.Z) + new Vector3(Mathf.Sin(Camera.Yaw), 0, Mathf.Cos(Camera.Yaw)) * 2.2f;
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

    string _checkStructKey = "";
    HomeChecklist? _cachedCheck;
    double _cachedCheckCharged;

    HomeChecklist? ComputeChecklist(HouseholdModel model, int residents)
    {
        if (HomePlots.Find(model.AdoptedStructureId) == null) return null;
        // Walkability & missing items depend only on walls, openings, furniture, stairs, and residents —
        // never on roof form/covering/chimney/dormer or wall/floor paint.
        var structKey = $"{residents}|{model.AdoptedStructureId}|{model.Walls.Count}|{model.Openings.Count}|{model.Furniture.Count}|{model.Stairs.Count}|"
            + string.Join(";", model.Walls.Select((w) => $"{w.Id}:{w.A.X:0.##},{w.A.Z:0.##}-{w.B.X:0.##},{w.B.Z:0.##}:{w.Story ?? 0}")) + "|"
            + string.Join(";", model.Openings.Select((o) => $"{o.Id}:{o.Kind}:{o.WallId}:{o.Along:0.##}")) + "|"
            + string.Join(";", model.Furniture.Select((f) => $"{f.Id}:{f.Kind}:{f.Position.X:0.##},{f.Position.Z:0.##}:{f.Story ?? 0}"));
        var charged = Cost.ChargedTotal(model);
        if (_cachedCheck != null && structKey == _checkStructKey)
        {
            var landCost = _cachedCheck.Total - _cachedCheckCharged;
            return _cachedCheck with { Total = charged + landCost };
        }
        _checkStructKey = structKey;
        _cachedCheckCharged = charged;
        return _cachedCheck = HomePlots.Check(model, residents);
    }

    void Sync(string? message = null, string? pieceId = null, bool touch = true)
    {
        BuildLife.BeginFacadeEdit(_opened, _session.Model, BuildLife.AshBathOn(_world));
        _world.Building = _session.Model;
        var player = _world.Agents.FirstOrDefault((a) => a.Role == "player");
        var residents = _world.Households.FirstOrDefault((h) => h.Id == player?.HouseholdId)?.MemberIds.Count ?? 1;
        Checklist = ComputeChecklist(_session.Model, residents);
        if (touch) _world.BuildRevision += 1;
        // The sim is paused and still owns the live walk field. Publishing previews
        // would recompute reachability from every doorstep on each mouse movement.
        if (pieceId != null)
        {
            Household.RefreshPiece(_session.Model, pieceId);
            RebuildCutCache();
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
        SyncPlotOutline();
        if (Household.LastSyncOnlyRoofs && _cutNodes.Count > 0)
        {
            _cutNodes.RemoveAll((c) => c.Kind == "roof");
            foreach (var roofNode in Household.RoofNodes)
                if (GodotObject.IsInstanceValid(roofNode))
                    _cutNodes.Add(new CutNode(roofNode, "roof", roofNode.GetMeta("hearth_story").AsDouble(), "", 0f, 0f));
            _cutSettled = false;
        }
        else RebuildCutCache();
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
        _checkCacheKey = "";
        _selectedSlipKey = "";
        if (message != null) Toast(message);
        PaintRooms(message != null && _lastRooms.Count > 0);
        ApplyCut(force: true);
        RefreshActiveSlip();
        _hud.Paint();
    }

    /// <summary>Recompute any active placement or selection slip immediately after undo, redo, or purse changes.</summary>
    void RefreshActiveSlip()
    {
        if (!Active) return;
        if (_hand == "place" && _tool != null && _ghostPoint != null && _ghostRay != null)
            Check(_ghostScreen);
        else
            UpdateSelectedSlip();
    }

    void SyncPlotOutline()
    {
        var plot = HomePlots.Find(_session.Model.AdoptedStructureId);
        var wantId = plot?.Id ?? "";
        if (wantId == _plotOutlineId && (_plotOutline == null || GodotObject.IsInstanceValid(_plotOutline))) return;
        if (_plotOutline != null && GodotObject.IsInstanceValid(_plotOutline))
        {
            _plotOutline.GetParent()?.RemoveChild(_plotOutline);
            _plotOutline.QueueFree();
        }
        _plotOutline = null;
        _plotOutlineId = wantId;
        if (plot == null) return;
        var root = new Node3D { Name = "PlotOutline" };
        var line = new StandardMaterial3D { AlbedoColor = new Color("#ffdc8c"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
        void Edge(double x, double z, float w, float d) => root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(w, 0.025f, d), Material = line },
            Position = new Vector3((float)x, 0.07f, (float)z),
        });
        foreach (var z in new[] { plot.MinZ, plot.MaxZ }) Edge((plot.MinX + plot.MaxX) / 2, z, 12, 0.055f);
        foreach (var x in new[] { plot.MinX, plot.MaxX }) Edge(x, (plot.MinZ + plot.MaxZ) / 2, 0.055f, 12);
        Household.AddChild(root);
        _plotOutline = root;
    }

    /// <summary>The last line it said.</summary>
    public string Said { get; private set; } = "";
    public void Toast(string text) => _hud.Toast(Said = text);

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
        Camera.AllowRotateKeys = !HasActiveSwatches;
        StepSettles((float)delta);
        StepPadStick(delta);
        StepHeldCursor(delta);
        MarkSelected();
        UpdateCursorRing();
        ApplyCut(delta: (float)delta);
        // (The lane is paused, so what of it still waits to be merged is merged from here, but not in a frame that drew an edit. And it draws whole
        // shells merged, roof and all: a merged one steps aside as soon as a part of it is cut.)
        _lane?.Batches.Update(Camera.GlobalPosition, _session.Model.AdoptedStructureId, null, merge: _drew != Engine.GetProcessFrames());
        UpdateSelectedSlip();
        _hud.Track(_mouse);
        PlaceTags();
    }

    bool HasActiveSwatches => (_hand == "place" && _tool?.Kind != null && CardSwatches(_tool).Count > 0)
        || (SelectedPiece is { } p && PieceSwatches(p).Count > 0);

    readonly record struct CutNode(Node3D Node, string Kind, double Story, string WallId, float HalfLen, float Height);
    readonly List<CutNode> _cutNodes = new();
    readonly HashSet<string> _loweredCache = new();
    Vector3 _lastCutEye, _lastCutFocus;
    string _lastCutMode = "";
    int _lastCutLevel = -1;
    Vec2? _lastCutGhost;
    bool _cutSettled;

    void RebuildCutCache()
    {
        _cutNodes.Clear();
        var wallsById = _session.Model.Walls.ToDictionary((w) => w.Id);
        foreach (var child in Household.GetChildren())
        {
            if (child is not Node3D node || !node.HasMeta("hearth_build")) continue;
            var kind = node.GetMeta("hearth_build").AsString();
            var story = node.GetMeta("hearth_story").AsDouble();
            var wallId = node.HasMeta("hearth_wall_id") ? node.GetMeta("hearth_wall_id").AsString() : "";
            float halfLen = 0f, height = 2.4f;
            if (kind == "wall" && wallsById.TryGetValue(wallId, out var w))
            {
                halfLen = (float)(Geom.Dist(w.A, w.B) * 0.5);
                height = (float)w.Height;
            }
            _cutNodes.Add(new CutNode(node, kind, story, wallId, halfLen, height));
        }
        _cutSettled = false;
    }

    /// <summary>
    /// Auto-cut obstructing roof and front walls while placing, moving, or turning interior pieces even
    /// if the player had Walls Up, restoring their chosen walls mode automatically afterwards.
    /// </summary>
    string EffectiveWalls()
    {
        if (_walls != "up") return _walls;
        if (_hand == "place" && _tool != null && (_tool.Kind != null || _tool.Tool is "floor" or "stairs" or "interior" or "cloth"))
            return "cut";
        if (_drag != null || (_selected is { Kind: "furniture" or "stair" } && _hand is "move" or "turn"))
            return "cut";
        return _walls;
    }

    /// <summary>
    /// Cached, dirty-checked build-view wall cut: zero allocations at rest, cuts walls obstructing either
    /// camera focus or the active placement/moving piece, and snaps immediately under Reduced Motion.
    /// </summary>
    void ApplyCut(bool force = false, float delta = 0)
    {
        if (_originalCenter != null)
        {
            _lane!.Cutaway.Update(EffectiveWalls() == "cut" ? _originalCenter : null, Camera.GlobalPosition, WallMode.Cut, delta);
            foreach (var (node, _) in _laneHidden) if (node.Visible) node.Visible = false;
        }
        var eye = Camera.GlobalPosition;
        var focus = Camera.Focus;
        var mode = EffectiveWalls();
        Vec2? ghostAt = null;
        if (_hand == "place") ghostAt = _ghostPoint;
        else if (_drag?.PieceId is { } pid && _session.Model.Furniture.FirstOrDefault((p) => p.Id == pid) is { } dp) ghostAt = dp.Position;
        else if (SelectedPiece is { } sp) ghostAt = sp.Position;

        if (!force && _cutSettled && mode == _lastCutMode && _level == _lastCutLevel
            && ghostAt == _lastCutGhost
            && eye.DistanceSquaredTo(_lastCutEye) < 1e-5f
            && focus.DistanceSquaredTo(_lastCutFocus) < 1e-5f)
            return;

        _lastCutEye = eye;
        _lastCutFocus = focus;
        _lastCutMode = mode;
        _lastCutLevel = _level;
        _lastCutGhost = ghostAt;

        var ghostWorld = ghostAt is { } gp
            ? Household.ToGlobal(new Vector3((float)gp.X, Lift(_level) + 0.6f, (float)gp.Z))
            : (Vector3?)null;
        var instant = force || Menu.Prefs.Now.ReducedMotion;
        _loweredCache.Clear();
        var stillMoving = false;

        foreach (var item in _cutNodes)
        {
            if (!GodotObject.IsInstanceValid(item.Node) || !item.Node.IsInsideTree()) continue;
            if (item.Kind == "roof")
            {
                item.Node.Visible = mode == "up";
                continue;
            }
            if (item.Kind is "opening" or "yard") continue;
            if (item.Story != _level)
            {
                item.Node.Visible = false;
                continue;
            }
            item.Node.Visible = true;
            if (item.Kind != "wall") continue;
            var stub = false;
            if (mode == "down") stub = true;
            else if (mode == "cut")
            {
                var mid = item.Node.ToGlobal(new Vector3(item.HalfLen, 0, 0));
                stub = (eye.X - mid.X) * (focus.X - mid.X) + (eye.Z - mid.Z) * (focus.Z - mid.Z) < 0;
                if (!stub && ghostWorld is { } gw)
                    stub = (eye.X - mid.X) * (gw.X - mid.X) + (eye.Z - mid.Z) * (gw.Z - mid.Z) < 0;
            }
            var goal = stub ? Hearth.Play.DrawnHouse.StubScale(item.Height, item.Story) : 1f;
            var s = item.Node.Scale;
            var nextY = instant || MathF.Abs(goal - s.Y) < 0.004f ? goal : s.Y + (goal - s.Y) * 0.35f;
            if (MathF.Abs(goal - nextY) >= 0.004f) stillMoving = true;
            if (MathF.Abs(nextY - s.Y) > 1e-5f) item.Node.Scale = new Vector3(1, nextY, 1);
            HouseholdView.CutHeads(item.Node, stub);
            if (stub) _loweredCache.Add(item.WallId);
        }
        foreach (var item in _cutNodes)
        {
            if (item.Kind != "opening" || !GodotObject.IsInstanceValid(item.Node)) continue;
            item.Node.Visible = item.Story == _level && !_loweredCache.Contains(item.WallId);
        }
        _cutSettled = !stillMoving;
    }

    // ---- Input (mouse, keyboard & gamepad) ---------------------------------------------------

    public void SetRegion(BuildRegion region)
    {
        Region = region;
        if (region == BuildRegion.World)
        {
            GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
            // (By keys: the cursor is what aims from here on, and it shows.)
            _usingCursor = Nav.On;
            EnsureCursor();
            AimAtCursor();
        }
        else _hud.FocusRegion(region);
        _hud.Paint();
    }

    public void CycleRegion(int dir)
    {
        var order = new[] { BuildRegion.World, BuildRegion.Shelf, BuildRegion.Tools };
        var idx = Array.IndexOf(order, Region);
        SetRegion(order[(idx + dir + order.Length) % order.Length]);
    }

    void EnsureCursor()
    {
        if (_cursor != null) return;
        if (_ghostPoint is { } gp) { _cursor = gp; return; }
        var rooms = Rooms.DeriveRooms(_session.Model, _level);
        if (rooms.Count > 0) _cursor = Edit.Snap(Geom.Centroid(rooms[0].Polygon));
        else _cursor = new Vec2(0, 0);
    }

    void AimAtCursor()
    {
        if (_cursor is not { } c || Camera == null || !Camera.IsInsideTree()) return;
        var screen = ScreenOf(c);
        _mouse = screen;
        _suppressAt = null;
        if (_drag != null) _dragMoves.Push(c);
        else UpdateGhost(RayAt(screen));
    }

    void StepCursor(Vector2 screenDir, bool fast)
    {
        _usingCursor = true;
        EnsureCursor();
        var step = fast ? 0.5 : Edit.BUILD_GRID;
        var yaw = Camera.Yaw - _session.Model.CityAnchor.Yaw;
        var right = new Vec2(Math.Cos(yaw), -Math.Sin(yaw));
        var forward = new Vec2(-Math.Sin(yaw), -Math.Cos(yaw));
        var dx = right.X * screenDir.X + forward.X * screenDir.Y;
        var dz = right.Z * screenDir.X + forward.Z * screenDir.Y;
        var len = Math.Sqrt(dx * dx + dz * dz);
        if (len < 1e-6) return;
        _cursor = Edit.Snap(new Vec2(_cursor!.Value.X + (dx / len) * step, _cursor.Value.Z + (dz / len) * step));
        AimAtCursor();
    }

    void StepHeldCursor(double delta)
    {
        if (Region != BuildRegion.World || _hud.ConfirmOpen || Nav.Has(GetViewport()) != Nav.Holder.Game)
        {
            _heldDir = Vector2.Zero;
            _keyHoldTime = 0;
            return;
        }
        var dir = Vector2.Zero;
        if (Input.IsKeyPressed(Godot.Key.Left) || Input.IsJoyButtonPressed(0, JoyButton.DpadLeft)) dir.X -= 1;
        if (Input.IsKeyPressed(Godot.Key.Right) || Input.IsJoyButtonPressed(0, JoyButton.DpadRight)) dir.X += 1;
        if (Input.IsKeyPressed(Godot.Key.Up) || Input.IsJoyButtonPressed(0, JoyButton.DpadUp)) dir.Y += 1;
        if (Input.IsKeyPressed(Godot.Key.Down) || Input.IsJoyButtonPressed(0, JoyButton.DpadDown)) dir.Y -= 1;
        if (dir == Vector2.Zero)
        {
            _heldDir = Vector2.Zero;
            _keyHoldTime = 0;
            _keyRepeatCooldown = 0;
            return;
        }
        if (dir != _heldDir)
        {
            _heldDir = dir;
            _keyHoldTime = 0;
            _keyRepeatCooldown = 0.24;
            return;
        }
        _keyHoldTime += delta;
        _keyRepeatCooldown -= delta;
        if (_keyRepeatCooldown > 0) return;
        var fast = _keyHoldTime > 0.55 || Input.IsKeyPressed(Godot.Key.Shift);
        StepCursor(dir, fast);
        _keyRepeatCooldown = _keyHoldTime > 0.9 ? 0.05 : _keyHoldTime > 0.45 ? 0.085 : 0.14;
    }

    void StepPadStick(double delta)
    {
        if (Region != BuildRegion.World || _hud.ConfirmOpen || Nav.Has(GetViewport()) != Nav.Holder.Game) return;
        _stickCooldown = Math.Max(0, _stickCooldown - delta);
        if (_stickCooldown > 0) return;
        var x = Input.GetJoyAxis(0, JoyAxis.LeftX);
        var y = Input.GetJoyAxis(0, JoyAxis.LeftY);
        if (MathF.Abs(x) < 0.45f && MathF.Abs(y) < 0.45f) return;
        var mag = MathF.Sqrt(x * x + y * y);
        StepCursor(new Vector2(x, -y), mag > 0.88f);
        _stickCooldown = mag > 0.88f ? 0.07 : 0.13;
    }

    /// <summary>
    /// Enter, Space or the pad's A over the house. While the mouse aims, the cursor of the keys stands somewhere else and is not seen: the
    /// first press only brings it to where the mouse points, and nothing is picked up, laid or paid for until the next.
    /// </summary>
    void CursorKey()
    {
        if (_usingCursor) { CursorAction(); return; }
        if (_drag != null || _drawing) return;
        _usingCursor = true;
        // (Not moved over the house yet since Build opened: the cursor is in their room already.)
        if (_pointed && RawFloor(RayAt(_mouse), _level) is { } at) _cursor = Edit.Snap(at);
        EnsureCursor();
        AimAtCursor();
    }

    public void CursorAction()
    {
        EnsureCursor();
        AimAtCursor();
        if (_drag != null) { ReleaseDrag(); return; }
        if (_drawing) { PointerUp(); return; }
        PointerDown();
    }

    public void CycleFinish(int dir = 1)
    {
        List<Swatch> swatches;
        string? current;
        bool hasOrig;
        if (_hand == "place" && _tool?.Kind != null)
        {
            swatches = CardSwatches(_tool);
            current = _previewFinish;
            hasOrig = _tool.Kind == "prop";
        }
        else if (SelectedPiece is { } piece)
        {
            swatches = PieceSwatches(piece);
            current = piece.Finish;
            hasOrig = true;
        }
        else return;
        if (swatches.Count == 0) return;
        var ids = (hasOrig ? swatches.Select((s) => s.Id).Prepend(Swatches.ORIGINAL) : swatches.Select((s) => s.Id)).ToList();
        var cur = current ?? Swatches.ORIGINAL;
        var idx = ids.IndexOf(cur);
        var next = ids[(idx + dir + ids.Count) % ids.Count];
        PickFinish(next);
    }

    public void DeleteSelected()
    {
        var model = _session.Model;
        if (SelectedPiece is { } piece && Stories.StoryOf(piece.Story) == _level)
        {
            if (Commit(Validate.TryRemoveFurniture(model, piece.Id), "Removed")) _selected = null;
            return;
        }
        if (_selected is { Kind: "stair" } st
            && model.Stairs.FirstOrDefault((s) => s.Id == st.Id) is { } stair
            && Stories.StoryOf(stair.Story) == _level)
        {
            if (Commit(Validate.TryRemoveStair(model, st.Id), "Stair removed")) _selected = null;
            return;
        }
        // Only delete an unmarked target when the active input device is visibly targeting it on this floor.
        if (_usingCursor && _cursor is { } c && Region == BuildRegion.World)
        {
            var r = RayAt(ScreenOf(c));
            Erase(c, r is { } ray ? WallUnder(ray, _level) : null);
            return;
        }
        if (!_usingCursor && _hand == "clear" && RayAt(_mouse) is { } mr && FloorPoint(mr) is { } mp)
        {
            Erase(mp, WallUnder(mr, _level));
            return;
        }
    }

    void HandleBack()
    {
        if (_hud.ConfirmOpen) { _hud.CloseConfirm(); return; }
        if (Region != BuildRegion.World)
        {
            SetRegion(BuildRegion.World);
            return;
        }
        if (_drag != null)
        {
            _session.Replace(_drag.Origin);
            DropDrag();
            Sync();
            return;
        }
        if (_draft != null || _tool != null || _selected != null)
        {
            _draft = null;
            _drawing = false;
            _selected = null;
            _lastShownCost = double.NaN;
            _lastShownKey = "";
            ChooseHand("move");
            return;
        }
        if (HasUnsavedEdits) _hud.OpenExitConfirm();
        else Done();
    }

    public override void _Input(InputEvent e)
    {
        // (A question of the menu's over it, on the way out, has the keys.)
        if (!Active || Nav.Alone != null) return;
        // Moving or clicking the mouse anywhere (even over the shelf) switches out of keyboard-cursor mode immediately.
        if (e is InputEventMouseMotion or InputEventMouseButton) _usingCursor = false;
        // Let Escape / B dismiss exit confirmation even while a modal button holds focus.
        if (_hud.ConfirmOpen)
        {
            if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.Escape }
                || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B })
            {
                _hud.CloseConfirm();
                GetViewport().SetInputAsHandled();
            }
            else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.Tab or Godot.Key.Left or Godot.Key.Right or Godot.Key.Up or Godot.Key.Down }
                or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft or JoyButton.DpadRight or JoyButton.DpadUp or JoyButton.DpadDown } && GetViewport().GuiGetFocusOwner() == null)
            {
                Nav.On = true;
                _hud.FocusConfirm();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        // Out of the search field: Escape ends the typing (and no more than that), Tab goes on to what was found.
        var typing = Nav.Typing(GetViewport());
        if (typing && e is InputEventKey { Pressed: true, Keycode: Godot.Key.Escape })
        {
            // (By keys the house has them again, with its cursor to be seen.)
            if (Nav.On) SetRegion(BuildRegion.World);
            else GetViewport().GuiGetFocusOwner().ReleaseFocus();
            GetViewport().SetInputAsHandled();
            return;
        }
        // Reserve Tab for switching the three build regions before Godot's focus traversal eats it.
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.Tab } tab)
        {
            Nav.On = true;
            if (typing) SetRegion(BuildRegion.Shelf);
            else CycleRegion(tab.ShiftPressed ? -1 : 1);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Active) return;
        if (_hud.ConfirmOpen) return;
        switch (e)
        {
            case InputEventMouseMotion m:
                Point();
                _usingCursor = false;
                _mouse = m.Position;
                _shift = m.ShiftPressed;
                PointerMove();
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Left:
                Point();
                _usingCursor = false;
                _mouse = b.Position;
                _shift = b.ShiftPressed;
                if (b.Pressed) PointerDown();
                else PointerUp();
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey k when k.Pressed && !k.Echo:
                if (Key(k)) GetViewport().SetInputAsHandled();
                break;
            case InputEventJoypadButton j when j.Pressed:
                if (Joy(j)) GetViewport().SetInputAsHandled();
                break;
        }
    }

    bool _pointed;
    /// <summary>The mouse is over the house: it aims there now, and no tile of the catalogue goes on having the arrows. (What is typed in a field goes on.)</summary>
    void Point()
    {
        _pointed = true;
        if (Region == BuildRegion.World) return;
        Region = BuildRegion.World;
        if (!Nav.Typing(GetViewport())) GetViewport().GuiGetFocusOwner()?.ReleaseFocus();
    }

    bool Joy(InputEventJoypadButton j)
    {
        switch (j.ButtonIndex)
        {
            case JoyButton.LeftShoulder: CycleRegion(-1); return true;
            case JoyButton.RightShoulder: CycleRegion(1); return true;
            case JoyButton.B: HandleBack(); return true;
            case JoyButton.X: RotateCurrent(); return true;
            case JoyButton.Y: CycleFinish(1); return true;
            case JoyButton.Start: Done(); return true;
            case JoyButton.Back: CycleWalls(); return true;
            case JoyButton.A when Region == BuildRegion.World: CursorKey(); return true;
            case JoyButton.DpadLeft when Region == BuildRegion.World: StepCursor(new Vector2(-1, 0), false); return true;
            case JoyButton.DpadRight when Region == BuildRegion.World: StepCursor(new Vector2(1, 0), false); return true;
            case JoyButton.DpadUp when Region == BuildRegion.World: StepCursor(new Vector2(0, 1), false); return true;
            case JoyButton.DpadDown when Region == BuildRegion.World: StepCursor(new Vector2(0, -1), false); return true;
        }
        return false;
    }

    /// <summary>The keys of build-mode.ts, plus region switching (Tab), world cursor (arrows/Enter), finishes (Q/E), Delete, story, plan and Escape.</summary>
    public bool Key(InputEventKey e)
    {
        if (Nav.Typing(GetViewport())) return false;
        var key = e.Keycode;
        if (_drag != null && key is Godot.Key.Z or Godot.Key.Y or Godot.Key.R or Godot.Key.H)
        {
            _session.Replace(_drag.Origin);
            DropDrag();
            Sync();
        }
        switch (key)
        {
            case Godot.Key.Tab:
                CycleRegion(e.ShiftPressed ? -1 : 1);
                return true;
            case Godot.Key.Z:
                if (e.ShiftPressed && (e.CtrlPressed || e.MetaPressed)) Redo();
                else Undo();
                return true;
            case Godot.Key.Y:
                Redo();
                return true;
            case Godot.Key.R:
                Rotate(e.ShiftPressed ? Math.PI / 12 : Math.PI / 2);
                return true;
            case Godot.Key.Q:
                CycleFinish(-1);
                return true;
            case Godot.Key.E:
                CycleFinish(1);
                return true;
            case Godot.Key.Delete:
            case Godot.Key.Backspace:
                DeleteSelected();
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
            case Godot.Key.Left when Region == BuildRegion.World:
                StepCursor(new Vector2(-1, 0), e.ShiftPressed);
                return true;
            case Godot.Key.Right when Region == BuildRegion.World:
                StepCursor(new Vector2(1, 0), e.ShiftPressed);
                return true;
            case Godot.Key.Up when Region == BuildRegion.World:
                StepCursor(new Vector2(0, 1), e.ShiftPressed);
                return true;
            case Godot.Key.Down when Region == BuildRegion.World:
                StepCursor(new Vector2(0, -1), e.ShiftPressed);
                return true;
            case Godot.Key.Enter:
            case Godot.Key.KpEnter:
            case Godot.Key.Space:
                if (Region == BuildRegion.World)
                {
                    CursorKey();
                    return true;
                }
                return false;
            case Godot.Key.Escape:
                HandleBack();
                return true;
        }
        return false;
    }

    RoofSpan? StoryRoof() => Enumerable.Reverse(_session.Model.Roofs).FirstOrDefault((roof) => Stories.StoryOf(roof.Story) == _level);

    // ---- Commands the HUD calls --------------------------------------------------------------

    public string GroundMode => _ground;
    public RoofSpan? ActiveStoryRoof => StoryRoof();

    public void SetGround(string mode)
    {
        if (mode is not ("rise" or "dip" or "terrace")) return;
        _ground = mode;
        _hud.Paint();
    }

    public (string Label, double Delta)? RoofActionQuote(string action)
    {
        if (StoryRoof() is not { } roof) return null;
        var model = _session.Model;
        BuildingResult<HouseholdModel> next = action switch
        {
            "hip" => Validate.TrySetStoryRoofForm(model, _level, roof.Form == "hip" ? "gable" : "hip"),
            "chimney" => Revise.TrySetChimney(model, roof.Id, roof.Chimney != true),
            "dormer" => Revise.TrySetDormer(model, roof.Id, roof.Dormer != true),
            _ => Model.Fail("roof", ""),
        };
        if (!next.Ok) return null;
        var delta = BuildQuote.Of(model, next.Value).Total;
        var baseLabel = action switch
        {
            "hip" => roof.Form == "hip" ? "Gable" : "Hip",
            "chimney" => roof.Chimney == true ? "Chimney off" : "Chimney",
            "dormer" => roof.Dormer == true ? "Dormer off" : "Dormer",
            _ => action,
        };
        var tag = delta > 0.01 ? $" +{delta:0.#}" : delta < -0.01 ? $" −{-delta:0.#}" : "";
        return ($"{baseLabel}{tag}", delta);
    }

    public void ToggleRoofForm()
    {
        if (StoryRoof() is not { } roof) { Toast("This story has no roof"); return; }
        var form = roof.Form == "hip" ? "gable" : "hip";
        Commit(Validate.TrySetStoryRoofForm(_session.Model, _level, form), $"Roof is {form}");
    }

    public void ToggleChimney()
    {
        if (StoryRoof() is not { } stack) { Toast("This story has no roof"); return; }
        Commit(Revise.TrySetChimney(_session.Model, stack.Id, stack.Chimney != true), stack.Chimney == true ? "Chimney off" : "Chimney");
    }

    public void ToggleDormer()
    {
        if (StoryRoof() is not { } dormer) { Toast("This story has no roof"); return; }
        Commit(Revise.TrySetDormer(_session.Model, dormer.Id, dormer.Dormer != true), dormer.Dormer == true ? "Dormer off" : "Dormer");
    }

    public void ChooseHand(string hand, Card? card = null)
    {
        _hand = hand;
        if (hand == "place")
        {
            if (_tool?.Id != card?.Id) _previewFinish = null;
            _tool = card;
            // (A stair stands square: no odd angle left from the piece before.)
            if (card?.Tool == "stairs") _yaw = Math.Round(_yaw / (Math.PI / 2)) * (Math.PI / 2);
            _selected = null;
            _lastShownCost = card?.Kind != null ? PriceOf(card) : double.NaN;
            _lastShownKey = "";
        }
        else
        {
            _tool = null;
            _lastShownCost = double.NaN;
            _lastShownKey = "";
        }
        _draft = null;
        _drawing = false;
        _suppressAt = null;
        ClearGhost();
        ApplyCut(force: true);
        _hud.Paint();
    }

    /// <summary>Pick a finish swatch either for the piece being placed or the selected placed piece.</summary>
    public void PickFinish(string swatchId)
    {
        if (_hand == "place" && _tool?.Kind != null)
        {
            _previewFinish = swatchId == Swatches.ORIGINAL ? null : swatchId;
            if (_ghost != null) ApplyGhostFinish();
            RefreshGhostSlip();
            _hud.Paint();
            return;
        }
        SetFinish(swatchId);
    }

    /// <summary>Rotate the ghost being placed or the selected piece.</summary>
    public void RotateCurrent() => Rotate();

    /// <summary>Put away the current piece or deselect the selected piece.</summary>
    public void ClearHand()
    {
        _selected = null;
        _previewFinish = null;
        ChooseHand("move");
    }

    /// <summary>Step through stories (0 -> 1 -> 2 -> 0) for the top-right floor label.</summary>
    public void CycleStory() => SetLevel((_level + 1) % ((int)Stories.MAX_STORY + 1));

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
        if (_drag != null)
        {
            _session.Replace(_drag.Origin);
            DropDrag();
            Sync();
        }
        var changedFloor = (_level == 0) != (level == 0);
        _level = level;
        _selected = null;
        if (changedFloor && _lane != null) DrawHouse();
        _draft = null;
        _drawing = false;
        _suppressAt = null;
        _lastShownCost = double.NaN;
        _lastShownKey = "";
        Slip = null;
        ClearGhost();
        ClearMark();
        var focus = Camera.Focus;
        Camera.Focus = new Vector3(focus.X, 1.2f + (float)Stories.CanonicalFloorY(level) - 0.34f, focus.Z);
        PaintRooms(false);
        ApplyCut(force: true);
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
        if (Camera.TopDown) Camera.Distance = Mathf.Max(Camera.Distance, 17.5f);
        _hud.Paint();
    }

    /// <summary>How the selected piece stands, or the one in hand will: 0 to 360 degrees.</summary>
    public double AngleNow
    {
        get
        {
            var degrees = Math.Round((_hand != "place" && SelectedPiece is { } piece ? piece.Rotation : _yaw) * 180 / Math.PI, 1) % 360;
            return degrees < 0 ? degrees + 360 : degrees;
        }
    }

    /// <summary>Absolute free rotation, in degrees, for a selected piece or the placement ghost.</summary>
    public void Aim(double degrees)
    {
        if (!double.IsFinite(degrees)) return;
        var angle = (degrees % 360) * Math.PI / 180;
        if (_hand != "place" && SelectedPiece is { } piece)
        {
            if (Commit(Revise.TryTurnFurniture(_session.Model, piece.Id, angle), "Turned")) Settle(piece.Id, 0.12f);
        }
        else
        {
            _yaw = angle;
            PointerMove();
        }
    }

    /// <param name="by">A quarter turn; a stair and the ground know no other.</param>
    void Rotate(double by = Math.PI / 2)
    {
        if (_tool?.Kind == null && _selected is not { Kind: "furniture" }) by = Math.PI / 2;
        // (A small turn of a piece that stands there is its own, and not the next one's.)
        if (_selected == null || by == Math.PI / 2) _yaw += by;
        if (_selected is { Kind: "furniture" } sf && _session.Model.Furniture.FirstOrDefault((p) => p.Id == sf.Id) is { } piece)
        {
            if (Commit(Revise.TryTurnFurniture(_session.Model, piece.Id, piece.Rotation + by), "Turned"))
                Settle(piece.Id, 0.12f);
        }
        else if (_selected is { Kind: "stair" } ss && _session.Model.Stairs.FirstOrDefault((s) => s.Id == ss.Id) is { } stair)
            Commit(Revise.TryTurnStair(_session.Model, stair.Id, stair.Rotation + Math.PI / 2), "Turned");
        else if (_tool?.Tool == "terrain")
        {
            _ground = _ground == "rise" ? "dip" : _ground == "dip" ? "terrace" : "rise";
            Toast($"Ground {_ground}");
            _hud.Paint();
        }
        else if (_tool?.Tool == "roof" && StoryRoof() is { } roof)
        {
            var covering = roof.Covering == "shingle" ? "slate" : "shingle";
            Commit(Validate.TrySetStoryRoofCovering(_session.Model, _level, covering), $"Roof is {covering}");
        }
        _checkCacheKey = "";
        PointerMove();
        if (_hand == "place") _hud.Paint();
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
