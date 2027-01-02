using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// The world view of Cinder Lane: it indexes the imported city, gives it
/// collision, better materials, lamps, sprung doors, reflection probes and
/// rain, and each frame draws the state it is given (<see cref="LaneState"/>):
/// the lamps by the clock, the wind and the wet, the doors, the cutaway of the
/// house in view and the camera's framing of the person. It decides nothing
/// for the sim.
/// </summary>
public partial class LaneView : Node3D
{
    public LaneState State { get; }
    public Node3D City { get; }
    public Atmosphere Air { get; }
    public OrbitCamera Camera { get; }

    public LaneIndex Lane { get; private set; } = null!;
    public LaneMaterials Materials { get; private set; } = null!;
    public LaneLights Lights { get; private set; } = null!;
    public LaneDoors Doors { get; private set; } = null!;
    public LaneCollision Collision { get; private set; } = null!;
    public WallCutaway Cutaway { get; private set; } = null!;
    public InteriorProbes Probes { get; private set; } = null!;
    public Rain Rain { get; private set; } = null!;
    /// <summary>The house the cutaway has open to the eye, or null.</summary>
    public string? Opened { get; private set; }
    public LaneBatches Batches { get; private set; } = null!;

    /// <summary>How high over the feet the camera looks (the web build's chest height, 1.15 m).</summary>
    public const float LifeHeight = 1.15f;

    readonly List<(Node3D Node, bool Visible, ProcessModeEnum Mode)> _retired = new();

    string? _ignored = "";
    IReadOnlyList<Hearth.Core.Building.FieldTerrain>? _lawn;
    float _wet = -1;
    float _lastDark = -1;

    public LaneView(LaneState state, Node3D city, Atmosphere air, OrbitCamera camera)
    {
        State = state;
        City = city;
        Air = air;
        Camera = camera;
        Name = "LaneView";
    }

    public override void _Ready()
    {
        LaneFurniture.Sort(City);
        Play.Preparing.Step();
        Lane = LaneIndex.Build(City);
        Play.Preparing.Step();
        LaneFurniture.Rest(Lane);
        Play.Preparing.Step();
        Materials = new LaneMaterials(Lane);
        Play.Preparing.Step();
        AddChild(Materials.Land = new Land(Lane));
        Play.Preparing.Step();
        AddChild(Materials.Tufts = new Tufts(Lane));
        Play.Preparing.Step();
        AddChild(Materials.Flora = new Flora.FloraView(Lane, Materials.Tufts));
        Play.Preparing.Step();
        Collision = new LaneCollision(Lane);
        Play.Preparing.Step();
        Doors = new LaneDoors(Lane);
        Play.Preparing.Step();
        Lights = new LaneLights(Lane, this);
        Play.Preparing.Step();
        HouseNumbers.Mount(Lane, this);
        Play.Preparing.Step();
        LaneFixtures.Place(Lane, this);
        Play.Preparing.Step();
        Cutaway = new WallCutaway(Lane);
        Cutaway.Ahead();
        Play.Preparing.Step();
        Batches = new LaneBatches(Lane, Materials, Cutaway);
        AddChild(Batches);
        Play.Preparing.Step();
        Batches.Prime();
        Play.Preparing.Step();
        foreach (var child in GetChildren())
            if (child is Node3D node && node is not (LaneBatches or Land or Tufts or Flora.FloraView) && node != Rain && HearthMeta.Str(node, "hearth_id") == "") Batches.Also(node);
        BuiltinDrawing.Drawn += OnBuiltins;
        Probes = new InteriorProbes(Lane, this);
        Play.Preparing.Step();
        Rain = new Rain { Name = "Rain" };
        AddChild(Rain);
        Play.Preparing.Step();
        Rain.Shelter(Lane);
        Wind.Settle(State.Weather);
        GD.Print($"Lane: {Lane.Structures.Count} structures, {Lane.Walls.Count} walls, {Lane.Roofs.Count} roofs, {Lane.Doors.Count} doors, {Lane.Sockets.Count} sockets, {Lane.Glass.Count} panes, {Lane.StreetGlow.Count} lanterns");
    }

    HashSet<string> _changed = new();

    void OnBuiltins(HashSet<string> structures)
    {
        foreach (var id in _changed) if (!structures.Contains(id)) Batches.Rejoin(id);
        foreach (var id in structures) if (!_changed.Contains(id)) Batches.Leave(id);
        _changed = structures;
    }

    public override void _ExitTree() => BuiltinDrawing.Drawn -= OnBuiltins;

    /// <summary>
    /// Put lane nodes away while another view draws them (an adopted house the household view
    /// draws after build mode): hidden every frame after the cutaway and doors have had their say,
    /// and out of physics (their collision and door bodies stop with them).
    /// </summary>
    public void Retire(IEnumerable<Node3D> nodes)
    {
        foreach (var node in nodes)
        {
            if (!GodotObject.IsInstanceValid(node) || _retired.Exists((r) => r.Node == node)) continue;
            _retired.Add((node, node.Visible, node.ProcessMode));
            node.Visible = false;
            node.ProcessMode = ProcessModeEnum.Disabled;
        }
    }

    /// <summary>Bring back everything <see cref="Retire"/> put away.</summary>
    public void Unretire()
    {
        foreach (var (node, visible, mode) in _retired)
        {
            if (!GodotObject.IsInstanceValid(node)) continue;
            node.Visible = visible;
            node.ProcessMode = mode;
        }
        _retired.Clear();
    }

    /// <summary>Take on the state's weather at once: the street wet or dry, the wind up or down.</summary>
    public void Settle()
    {
        _wet = -1;
        Wind.Settle(State.Weather);
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;
        Air.Hour = State.Hour;
        Air.Weather = State.Weather;
        Wind.Stir(dt, State.Weather);
        Air.WindNow = Wind.Now;
        var look = WeatherLook.Of(State.Weather);
        var dark = LampClock.Darkness(State.Hour);

        // The camera frames the person first, so the cutaway and doors read this frame's eye.
        if (State.Player is { } feet) Camera.Focus = feet + new Vector3(0, LifeHeight, 0);
        var eye = Camera.GlobalPosition;

        var viewed = Cutaway.Update(State.Player, eye, State.Walls, dt);
        var inside = State.Player is { } p ? Lane.Inside(p.X, p.Z)?.Id : null;
        var beside = inside is null && State.Player is { } q ? Lane.HouseBeside(q.X, q.Z)?.Id : null;
        // The house the person is in or beside never pulls the camera in: its walls are cut instead.
        if ((inside ?? beside) != _ignored)
        {
            _ignored = inside ?? beside;
            Camera.Ignore = new Godot.Collections.Array<Rid>(Collision.SolidsOf(_ignored));
        }

        Doors.Update(State.Bodies, inside, eye, dt, Cutaway);
        foreach (var (workplace, front) in Lights.Fronts) front.Visible = !Cutaway.FrontDown(workplace);
        // Warm indoor windows and lanterns glow at dusk/night and also on gloomy rainy days.
        var glow = Mathf.Max(dark, look.Wet ? 0.72f : 0f);
        Lights.Update(State, glow, viewed ?? inside);
        Materials.SetWindowGlow(glow);
        Probes.WindowLight((float)Core.Sim.Time.SunAltitude(State.Hour * 60), Air.CloudCover);

        // The street wets through over half a minute of rain and dries more slowly.
        var wantWet = look.Wet ? 1f : 0f;
        _wet = _wet < 0 ? wantWet : _wet + (wantWet - _wet) * Mathf.Min(1f, dt * (look.Wet ? 0.05f : 0.02f));
        Materials.SetWetness(_wet);
        if ((Opened == null) != (viewed == null)) Air.RoomContacts(viewed != null);
        Opened = viewed;
        Rain.Open(viewed);
        Probes.Open(viewed);
        Materials.Glass.Open(viewed != null && Lane.Structures.TryGetValue(viewed, out var opened) ? opened.Plan : null);
        Rain.Stir(eye, Wind.Now, look.Wet, look.Storm);

        foreach (var (node, _, _) in _retired) if (GodotObject.IsInstanceValid(node)) node.Visible = false;
        // (Only when another one is published: just out of build mode the lawn is ahead of it, by as long as the sim takes.)
        var lawn = Hearth.Core.Building.Occupy.WalkField().Terrain;
        if (!ReferenceEquals(lawn, _lawn)) Materials.Land?.Shape(_lawn = lawn, Materials.Tufts, Materials.Flora);
        Materials.Tufts?.Follow(Camera, Wind.Now);
        Materials.Flora?.Follow(State, eye, dt, dark, _wet);
        Batches.Update(eye, viewed, inside ?? beside);

        // Day to night (or back) changes what the rooms reflect: redraw the probes.
        if (_lastDark < 0 || Mathf.Abs(dark - _lastDark) > 0.35f)
        {
            if (_lastDark >= 0) Probes.Refresh();
            _lastDark = dark;
        }
    }
}
