using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Creator;
using Hearth.People;
using Hearth.Play;
using CoreLook = Hearth.Core.Sim.Appearance;

namespace Hearth.Creator;

/// <summary>
/// The creator's stage (stage/stage.ts): a <see cref="SubViewport"/> with its own world, a studio
/// backdrop and one live <see cref="Person"/>. New looks go through the core build <see cref="Pump{L,F}"/>:
/// one build runs (on a worker, as PeopleView does), the newest request waits, and a waiting look the
/// finished build already shows is dropped. The figure on show stays until its replacement is ready.
/// The camera is the core <see cref="Turntable"/>: framings per region, drag to turn, wheel to zoom.
/// The stage is as large as the window and lies under all of the creator's glass, which shows it blurred; the figure stands in the
/// middle of the part left free (<see cref="Free"/>). While the figure turns, walks or changes it is drawn on every frame; while they
/// stand there, blink and their hair stirs, thirty times a second.
/// </summary>
public partial class CreatorStage : SubViewport
{
    readonly Node3D root = new() { Name = "Studio" };
    readonly Node3D turn = new() { Name = "Turn" };
    const float Near = 0.05f, Fov = 30;
    readonly Camera3D camera = new() { Name = "Camera", Projection = Camera3D.ProjectionType.Frustum, Near = Near, Far = 60, Current = true };
    readonly Turntable table = new("full");
    readonly Pump<CoreLook, (Person Person, string Key)> pump;
    Person? person;
    string shownKey = "", wantKey = "", settleKey = "";
    CoreLook? liveWant;
    PoseKind pose = PoseKind.Idle;
    MeshInstance3D? stool;
    Node3D? daybed;
    bool snapped;
    static bool warm;
    double busySince = -1;
    double awake = 3;
    Hearth.Hud.Glass.Haze? haze;
    ShaderMaterial? cloth;
    Rect2 free = new(0, 0, 1, 1);

    /// <summary>The part of the picture that no panel covers, in shares of it: the figure is framed in that.</summary>
    public Rect2 Free { get => free; set { if (free == value) return; free = value; Lens(); } }

    /// <summary>Something on it moves, or has just moved: it is being drawn.</summary>
    public bool Awake => awake > 0;

    /// <summary>Draw it for at least so long from now.</summary>
    void Wake(double seconds) => awake = Math.Max(awake, seconds);

    /// <summary>The same view as a picture of just the free part would have, seen through a larger window.</summary>
    void Lens()
    {
        float high = 2 * Near * MathF.Tan(Mathf.DegToRad(Fov / 2)) / Math.Max(0.1f, free.Size.Y), wide = high * Size.X / Math.Max(1, Size.Y);
        var middle = free.GetCenter();
        camera.Size = high;
        camera.FrustumOffset = new Vector2((0.5f - middle.X) * wide, (middle.Y - 0.5f) * high);
        cloth?.SetShaderParameter("middle", middle);
        Wake(0.6);
    }

    /// <summary>Builds finished (for previews and tests).</summary>
    public int Builds { get; private set; }

    /// <summary>A figure is being cut (the shell shows "Fitting…" after a moment).</summary>
    public bool Fitting => pump.Queue().Running != null || pump.Queue().Waiting != null;

    /// <summary>The resident on show (null for someone new): the first ones have faces of their own.</summary>
    public string? Who;
    /// <summary>Someone new has no stage of their own yet: they are shown at the years they will move in with, or the game would age them overnight.</summary>
    string? StageOf => Who is null ? "adult" : null;

    /// <summary>Fired when a new figure goes on show.</summary>
    public event Action? Shown;

    public CreatorStage()
    {
        Name = "CreatorStage";
        OwnWorld3D = true;
        TransparentBg = false;
        ScreenSpaceAA = ScreenSpaceAAEnum.Fxaa;
        RenderTargetUpdateMode = UpdateMode.Always;
        GuiDisableInput = true;
        HandleInputLocally = false;
        pump = new Pump<CoreLook, (Person, string)>(Start, Built, () => 8);
    }

    public override void _Ready()
    {
        AddChild(root);
        Backdrop();
        root.AddChild(turn);
        root.AddChild(camera);
        SizeChanged += Lens;
        Lens();
        HumanAsset.Load();
    }

    public override void _ExitTree()
    {
        haze?.Leave();
        haze = null;
        pump.Dispose();
        TilePainter.FreeWhenCut(cutting);
        cutting = null;
    }

    Task<Person>? cutting;

    IEnumerator<BuildStep<(Person, string)>> Start(CoreLook look)
    {
        var key = LookBridge.KeyOf(look);
        var drawn = LookBridge.ToDrawn(look, Who, StageOf);
        busySince = Time.GetTicksMsec();
        if (!warm)
        {
            // The first figure is cut here, on the main thread: People makes its shaders lazily, and a
            // shader first made on a worker can be drawn before it is ready (grey cloth, Vulkan errors).
            warm = true;
            Person first;
            try { using (MeshSource.Keeping()) first = Person.Build(drawn); }
            catch (Exception e)
            {
                GD.PushError($"creator: could not build the figure: {e.Message}");
                first = null!;
            }
            yield return BuildStep<(Person, string)>.Finish((first, key));
            yield break;
        }
        // (The figure keeps its meshes' arrays, so a slider drag's live morph needs no read-back.)
        int step = Style.Step;
        var task = Beside.Run(Task.Run(() => { using (Style.For(step)) using (MeshSource.Keeping()) return Person.Build(drawn); }));
        cutting = task;
        while (!task.IsCompleted) yield return BuildStep<(Person, string)>.Step("wait");
        cutting = null;
        if (task.IsFaulted)
        {
            GD.PushError($"creator: could not build the figure: {task.Exception?.GetBaseException().Message}");
            yield return BuildStep<(Person, string)>.Finish((null!, key));
            yield break;
        }
        yield return BuildStep<(Person, string)>.Finish((task.Result, key));
    }

    void Built((Person Person, string Key) built, CoreLook look)
    {
        busySince = -1;
        if (built.Person == null) return;
        // (A waiting request for the look just built is redundant.)
        if (pump.Queue().Waiting is { } waiting && LookBridge.KeyOf(waiting) == built.Key) pump.Drop(waiting);
        if (person != null)
        {
            turn.RemoveChild(person);
            person.QueueFree();
        }
        person = built.Person;
        person.Frozen = true;
        person.Phase = 0.6f;
        person.StillWalkSpeed = 1.2f;
        Place(person);
        person.SetPose(pose, 0);
        turn.AddChild(person);
        // (Bind clothes and hair to the body now, so the first drag on a slider only shapes its ends.)
        person.Figure?.WarmLive();
        Wake(2.5);
        shownKey = built.Key;
        Builds++;
        Shown?.Invoke();
    }

    /// <summary>Show this look (a build when it differs from what is on show or on its way).</summary>
    public void Show(CoreLook look)
    {
        var key = LookBridge.KeyOf(look);
        bool morphed = Morphed;
        if (key == wantKey && (!morphed || key == settleKey)) return;
        wantKey = key;
        liveWant = null;
        if (person != null && pump.Queue().Running == null)
        {
            // A repaint or a new height lands at once; a figure morphed live is cut properly now
            // that the drag is over (the morph stays on show until the cut is ready).
            var done = person.Edit(LookBridge.ToDrawn(look, Who, StageOf));
            Wake(1);
            if (done == Figure.Edited.Done && !Morphed)
            {
                shownKey = key;
                Edits++;
                pump.Drop();
                return;
            }
            if (done == Figure.Edited.Done) shownKey = key;
        }
        else if (key == shownKey && pump.Queue().Running == null)
        {
            pump.Drop();
            return;
        }
        settleKey = key;
        pump.Request(look);
    }

    /// <summary>
    /// Show a look while a drag runs, on the figure in place (a repaint, a height, a live morph of
    /// the dragged shape key): false when only a new figure can show it.
    /// </summary>
    public bool Preview(CoreLook look)
    {
        if (person == null || pump.Queue().Running != null) return false;
        var key = LookBridge.KeyOf(look);
        if (key == wantKey && liveWant == null && key == shownKey) return true;
        var done = person.Edit(LookBridge.ToDrawn(look, Who, StageOf));
        Wake(1);
        if (done == Figure.Edited.Rebuild)
        {
            liveWant = null;
            return false;
        }
        wantKey = key;
        pump.Drop();
        if (done == Figure.Edited.Waiting)
        {
            liveWant = look;
            return true;
        }
        liveWant = null;
        shownKey = key;
        Edits++;
        return true;
    }

    /// <summary>The figure on show carries a live morph (it is cut properly when the drag ends).</summary>
    public bool Morphed => person?.Figure?.Live is { Attached: true };

    /// <summary>A live morph or a face repaint is still on its way.</summary>
    public bool Settling => liveWant != null || person?.Figure?.FacePending == true;

    /// <summary>Edits shown in place, without a new figure (for previews and tests).</summary>
    public int Edits { get; private set; }

    public void Frame(string framing, bool profile = false) => table.SetFraming(framing, profile);
    public void Turn(double delta) => table.Turn(delta);
    public void Drag(double dx) => table.Drag(dx);
    public void Zoom(double wheel) => table.Zoom(wheel);
    public void Front() => table.Front();

    /// <summary>stand, walk, sit or lie (on a daybed, the body side-on to the camera).</summary>
    public void SetPose(string name)
    {
        pose = name switch { "walk" => PoseKind.Walk, "sit" => PoseKind.Sit, "lie" => PoseKind.Sleep, _ => PoseKind.Idle };
        if (stool != null) stool.Visible = pose == PoseKind.Sit;
        if (daybed != null) daybed.Visible = pose == PoseKind.Sleep;
        Wake(1);
        if (person == null) return;
        person.Frozen = true;
        Place(person);
        person.SetPose(pose, 0.3f);
    }

    const float DaybedHeight = 0.42f;

    /// <summary>Lying, the figure turns side-on on the daybed; otherwise it faces the camera.</summary>
    void Place(Person p)
    {
        p.BedHeight = DaybedHeight;
        p.Rotation = new Vector3(0, pose == PoseKind.Sleep ? -MathF.PI / 2 : 0, 0);
    }

    /// <summary>Seconds the current build has run (or -1).</summary>
    public double BusySeconds => busySince < 0 ? -1 : (Time.GetTicksMsec() - busySince) / 1000.0;

    static readonly Dictionary<string, (double, double, double)> AimDefault = new()
    {
        ["hips"] = (0, 0.92, 0), ["chest"] = (0, 1.3, 0), ["head"] = (0, 1.62, 0),
        ["knee"] = (0, 0.5, 0), ["foot"] = (0, 0.1, 0.05), ["hand"] = (-0.25, 0.85, 0),
    };

    Vector3 At(Figure fig, int bone) => fig.Skeleton.GlobalTransform * fig.Skeleton.GetBoneGlobalPose(bone).Origin;

    /// <summary>stage.ts aimOf: the framing's aim point in the world (the figure turned).</summary>
    (double, double, double) Aim()
    {
        var spec = Framings.FRAMINGS[table.Framing()];
        if (spec.Height is { } h) return (0, h, 0);
        if (person?.Figure is not { } fig || fig.Skeleton == null || !fig.IsInsideTree()) return AimDefault[spec.Aim];
        Vector3 p;
        switch (spec.Aim)
        {
            case "chest": p = At(fig, Bone.Chest) + new Vector3(0, 0.02f, 0); break;
            case "head":
                // (People's head joint sits a little below the eyes.)
                p = At(fig, Bone.Head) + new Vector3(0, 0.012f * fig.Plan.Marks.Scale, 0);
                break;
            case "knee": p = (At(fig, Bone.ShinL) + At(fig, Bone.ShinR)) / 2; break;
            case "foot":
            {
                var m = (At(fig, Bone.FootL) + At(fig, Bone.FootR)) / 2;
                p = new Vector3(m.X, Math.Max(0.06f, m.Y - 0.02f), m.Z + 0.04f);
                break;
            }
            case "hand": p = At(fig, Bone.HandR); break;
            default: p = At(fig, Bone.Hips); break;
        }
        return (p.X, p.Y, p.Z);
    }

    /// <summary>A place on the figure as the stage's camera sees it (viewport pixels).</summary>
    public readonly record struct Spot(string Id, string Label, int Side, Vector2 At, float Radius);

    static string Mirror(string bone) => bone.EndsWith('L') ? bone[..^1] + "R" : bone;

    /// <summary>Where a region place is on the figure now (world), on one side (+1 the figure's left, -1 its right).</summary>
    Vector3? PlaceAt(RegionPlace at, int side)
    {
        if (person?.Figure is not { } fig || fig.Skeleton == null || !fig.IsInsideTree()) return null;
        int Find(string? name)
        {
            if (name == null) return -1;
            return Array.IndexOf(Bone.Names, side < 0 ? Mirror(name) : name);
        }
        if (at.Kind == "segment")
        {
            int a = Find(at.From), b = Find(at.To);
            if (a < 0 || b < 0) return null;
            return (At(fig, a) + At(fig, b)) / 2;
        }
        int bone = Find(at.Bone);
        if (bone < 0) return null;
        var o = at.Offset ?? (0, 0, 0);
        // (Offsets are on the standing figure, in metres at the plain size, mirrored for the other side.)
        float k = fig.Plan.Marks.Scale;
        var local = new Vector3((float)o.X * side, (float)o.Y, (float)o.Z);
        if (bone == Bone.Head)
        {
            // (The regions' head offsets are from a head joint level with a point 0.1 below the eyes and
            // 0.09 behind them; this figure's head joint sits elsewhere, so they are moved by its eyes.)
            var eyes = (fig.Person.EyeL + fig.Person.EyeR) / 2 - fig.Plan.Joints[Bone.Head];
            local += new Vector3(0, eyes.Y - 0.1f, eyes.Z - 0.09f);
        }
        local *= k;
        return At(fig, bone) + fig.GlobalTransform.Basis * local;
    }

    /// <summary>The figure's regions (sculpt) or hotspots as the camera sees them now; places behind the figure are left out.</summary>
    public List<Spot> Spots(IEnumerable<(string Id, string Label, bool Symmetric, RegionPlace At)> places)
    {
        var output = new List<Spot>();
        if (person == null || pose != PoseKind.Idle) return output;
        foreach (var (id, label, symmetric, at) in places)
        {
            foreach (var side in symmetric && (at.Kind == "segment" ? at.From!.EndsWith('L') : (at.Bone!.EndsWith('L') || (at.Offset?.X ?? 0) != 0)) ? new[] { 1, -1 } : new[] { 1 })
            {
                if (PlaceAt(at, side) is not { } world) continue;
                // A place on the side of the body turned away from the camera is hidden (the middle line always shows).
                var toCam = (camera.GlobalPosition - world).Normalized();
                var local = turn.GlobalTransform.AffineInverse() * world;
                var across = turn.GlobalTransform.Basis.X.Normalized() * Math.Sign(local.X);
                if (Math.Abs(local.X) > 0.05f && across.Dot(toCam) < -0.45f) continue;
                if (camera.IsPositionBehind(world)) continue;
                var p = camera.UnprojectPosition(world);
                var edge = camera.UnprojectPosition(world + camera.GlobalTransform.Basis.X * (float)at.Radius);
                output.Add(new Spot(id, label, side, p, Math.Max(10, (edge - p).Length())));
            }
        }
        return output;
    }

    /// <summary>The middle of the figure on screen (viewport pixels): outward from it is "more".</summary>
    public Vector2 Middle => person?.Figure is { } fig && fig.Skeleton != null && fig.IsInsideTree() ? camera.UnprojectPosition(At(fig, Bone.Spine)) : Size / 2;

    public override void _Process(double delta)
    {
        pump.Step();
        // (A live morph waits for its ends to be shaped.)
        if (liveWant != null && !Preview(liveWant)) { var look = liveWant; liveWant = null; Show(look); }
        var aim = Aim();
        var p = snapped ? table.Step(delta, aim) : table.Snap(aim);
        snapped = true;
        Vector3 stands = new((float)p.Position.X, (float)p.Position.Y, (float)p.Position.Z), looks = new((float)p.Target.X, (float)p.Target.Y, (float)p.Target.Z);
        var sees = (stands, looks, (float)p.Yaw);
        if (!SameView(sees, seen))
        {
            seen = sees;
            turn.Rotation = new Vector3(0, (float)p.Yaw, 0);
            camera.Position = stands;
            camera.LookAt(looks, Vector3.Up);
            Wake(0.5);
        }
        if (person != null && pose == PoseKind.Walk) { person.Phase += (float)delta * person.Figure.Posing.WalkRate(person.StillWalkSpeed, 1); Wake(0.5); }
        if (Fitting || Settling) Wake(1);
        Blink((float)delta);
        awake -= delta;
        since += delta;
        if (awake > 0) { if (RenderTargetUpdateMode != UpdateMode.Always) RenderTargetUpdateMode = UpdateMode.Always; since = 0; }
        else if (since < Calm) { if (RenderTargetUpdateMode != UpdateMode.Disabled) RenderTargetUpdateMode = UpdateMode.Disabled; }
        else { RenderTargetUpdateMode = UpdateMode.Once; since %= Calm; }
    }

    /// <summary>How long a picture of someone at rest stands (a little less than two frames at sixty, or it would wait for a third).</summary>
    const double Calm = 1 / 32.0;
    double since;
    float blinkIn = 2.5f;
    bool shut;

    /// <summary>The lids close and open again in a fifth of a second, every few seconds.</summary>
    void Blink(float dt)
    {
        const float Long = 0.2f;
        if (person == null || pose == PoseKind.Sleep) return;
        blinkIn -= dt;
        if (blinkIn > 0) return;
        var open = blinkIn < -Long;
        if (open) blinkIn = 2.2f + GD.Randf() * 3.4f;
        if (open && !shut) return;
        shut = !open;
        person.Express("blink", open ? 0 : MathF.Sin(-blinkIn / Long * MathF.PI));
    }

    (Vector3 At, Vector3 To, float Yaw) seen = (Vector3.Inf, Vector3.Inf, 0);
    static bool SameView((Vector3 At, Vector3 To, float Yaw) a, (Vector3 At, Vector3 To, float Yaw) b) =>
        a.At.DistanceSquaredTo(b.At) < 1e-9f && a.To.DistanceSquaredTo(b.To) < 1e-9f && Math.Abs(a.Yaw - b.Yaw) < 1e-4f;

    /// <summary>
    /// What hangs behind them: a pale sky over two low hills, out of focus, and a light behind the figure. It is painted on the picture
    /// and not on a wall, so it stays where it is while the camera goes near. Nothing of it falls on the figure: the lights are their own.
    /// </summary>
    const string Cloth = """
        shader_type spatial;
        render_mode unshaded, depth_draw_never, cull_disabled, fog_disabled, shadows_disabled;
        uniform vec2 middle = vec2(0.5);

        void vertex() { POSITION = vec4(VERTEX.xy, 0.0, 1.0); }

        float hill(vec2 at, float high, float wave, float shift, float soft) {
            float line = high + 0.045 * sin(at.x * wave + shift) + 0.02 * sin(at.x * wave * 2.3 + shift * 1.7);
            return smoothstep(-soft, soft, at.y - line);
        }

        void fragment() {
            vec2 at = SCREEN_UV;
            float wide = VIEWPORT_SIZE.x / VIEWPORT_SIZE.y;
            vec3 colour = mix(vec3(0.44, 0.71, 0.95), vec3(0.80, 0.91, 0.99), smoothstep(-0.05, 0.60, at.y));
            colour = mix(colour, vec3(0.63, 0.80, 0.70), hill(at, 0.575, 4.2, 0.4, 0.045) * 0.8);
            colour = mix(colour, vec3(0.56, 0.77, 0.43), hill(at, 0.665, 5.5, 2.6, 0.04) * 0.9);
            colour = mix(colour, vec3(0.80, 0.84, 0.77), smoothstep(0.70, 0.84, at.y));
            float far = length((at - vec2(middle.x, 0.44)) * vec2(wide, 1.0));
            colour = mix(colour, vec3(0.93, 0.97, 1.0), 0.52 * (1.0 - smoothstep(0.05, 0.60, far)));
            // (Written as it should look; the picture's own curve, which bends and pales bright colours, is undone.)
            float grey = dot(colour, vec3(0.299, 0.587, 0.114));
            colour = pow(clamp(mix(vec3(grey), colour, 1.25), 0.0, 0.985), vec3(2.2));
            colour = colour / (1.03 - colour) * 0.73;
            // (A grain too fine to see: a long gradient would show in steps.)
            colour += (fract(sin(dot(FRAGCOORD.xy, vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 90.0;
            ALBEDO = colour;
        }
        """;

    /// <summary>The floor near their feet, with their shadow on it; it is gone before it would meet the hills.</summary>
    const string Ground = """
        shader_type spatial;
        render_mode depth_draw_never, specular_disabled;
        varying vec3 where;
        void vertex() { where = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
        void fragment() {
            float far = length(where.xz);
            float ring = smoothstep(0.012, 0.0, abs(far - 0.72));
            ALBEDO = mix(vec3(0.93, 0.95, 0.92), vec3(1.0, 1.0, 0.99), 1.0 - smoothstep(0.70, 0.74, far));
            ALBEDO = mix(ALBEDO, vec3(0.42, 0.72, 0.34), ring * 0.85);
            ALPHA = 1.0 - smoothstep(0.9, 2.6, far);
            ROUGHNESS = 1.0;
        }
        """;

    void Backdrop()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.86f, 0.86f, 0.86f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.68f, 0.66f),
            AmbientLightEnergy = 0.6f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
        };
        var world = new WorldEnvironment { Environment = env };
        root.AddChild(world);
        haze = Hearth.Hud.Glass.Haze.On(world, this);
        // (Only the cloth is behind the glass, and it does not move with the figure.)
        if (haze != null) haze.Lasts = 8;
        cloth = new ShaderMaterial { Shader = new Shader { Code = Cloth }, RenderPriority = -10 };
        root.AddChild(new MeshInstance3D { Name = "Cloth", Mesh = new QuadMesh { Size = new Vector2(2, 2) }, MaterialOverride = cloth, ExtraCullMargin = 1000, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // (One shadow, of this stage only: the engine's own four reach a hundred metres.)
        var key = new DirectionalLight3D { Name = "Key", LightEnergy = 2.3f, LightColor = new Color(1, 0.95f, 0.88f), ShadowEnabled = true, ShadowBlur = 2f, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 9 };
        key.RotationDegrees = new Vector3(-40, 30, 0);
        root.AddChild(key);
        var fill = new DirectionalLight3D { Name = "Fill", LightEnergy = 0.7f, LightColor = new Color(0.82f, 0.88f, 1f) };
        fill.RotationDegrees = new Vector3(-12, -125, 0);
        root.AddChild(fill);
        var rim = new DirectionalLight3D { Name = "Rim", LightEnergy = 0.9f, LightColor = new Color(1f, 0.92f, 0.85f) };
        rim.RotationDegrees = new Vector3(-20, 180, 0);
        root.AddChild(rim);
        root.AddChild(new MeshInstance3D
        {
            Name = "Floor", Mesh = new PlaneMesh { Size = new Vector2(5.4f, 5.4f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = Ground } },
        });
        stool = new MeshInstance3D
        {
            Name = "Stool", Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 0.18f, Height = 0.46f, RadialSegments = 32 },
            Position = new Vector3(0, 0.23f, -0.08f), Visible = false,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.38f, 0.28f), Roughness = 0.6f },
        };
        turn.AddChild(stool);
        // A daybed for the lying pose, long side across the view (its head end to the right of the figure).
        daybed = new Node3D { Name = "Daybed", Visible = false };
        var frame = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.38f, 0.28f), Roughness = 0.6f };
        var cushion = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.66f, 0.6f), Roughness = 0.95f };
        daybed.AddChild(new MeshInstance3D { Name = "Base", Mesh = new BoxMesh { Size = new Vector3(2.05f, DaybedHeight - 0.12f, 0.72f) }, Position = new Vector3(0.12f, (DaybedHeight - 0.12f) / 2, 0), MaterialOverride = frame });
        daybed.AddChild(new MeshInstance3D { Name = "Cushion", Mesh = new BoxMesh { Size = new Vector3(2.01f, 0.12f, 0.68f) }, Position = new Vector3(0.12f, DaybedHeight - 0.06f, 0), MaterialOverride = cushion });
        daybed.AddChild(new MeshInstance3D { Name = "Pillow", Mesh = new BoxMesh { Size = new Vector3(0.34f, 0.08f, 0.5f) }, Position = new Vector3(0.98f, DaybedHeight + 0.02f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.93f, 0.92f, 0.9f), Roughness = 0.95f } });
        turn.AddChild(daybed);
    }
}
