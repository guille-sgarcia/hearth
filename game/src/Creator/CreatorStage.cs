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
/// </summary>
public partial class CreatorStage : SubViewport
{
    readonly Node3D root = new() { Name = "Studio" };
    readonly Node3D turn = new() { Name = "Turn" };
    readonly Camera3D camera = new() { Name = "Camera", Fov = 30, Current = true };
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
        HandleInputLocally = false;
        pump = new Pump<CoreLook, (Person, string)>(Start, Built, () => 8);
    }

    public override void _Ready()
    {
        AddChild(root);
        Backdrop();
        root.AddChild(turn);
        root.AddChild(camera);
        HumanAsset.Load();
    }

    public override void _ExitTree() => pump.Dispose();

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
        while (!task.IsCompleted) yield return BuildStep<(Person, string)>.Step("wait");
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
        turn.Rotation = new Vector3(0, (float)p.Yaw, 0);
        camera.Position = new Vector3((float)p.Position.X, (float)p.Position.Y, (float)p.Position.Z);
        camera.LookAt(new Vector3((float)p.Target.X, (float)p.Target.Y, (float)p.Target.Z), Vector3.Up);
        if (person != null && pose == PoseKind.Walk) person.Phase += (float)delta * person.Figure.Posing.WalkRate(person.StillWalkSpeed, 1);
    }

    void Backdrop()
    {
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.86f, 0.82f, 0.77f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.72f, 0.68f, 0.66f),
            AmbientLightEnergy = 0.6f,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            SsaoEnabled = true,
            SsaoRadius = 0.25f,
            SsaoIntensity = 1.1f,
            FogEnabled = true,
            FogLightColor = new Color(0.86f, 0.82f, 0.77f),
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogDepthBegin = 9,
            FogDepthEnd = 30,
            FogDensity = 1,
            FogSkyAffect = 0,
        };
        root.AddChild(new WorldEnvironment { Environment = env });
        var key = new DirectionalLight3D { Name = "Key", LightEnergy = 2.3f, LightColor = new Color(1, 0.95f, 0.88f), ShadowEnabled = true, ShadowBlur = 2f };
        key.RotationDegrees = new Vector3(-40, 30, 0);
        root.AddChild(key);
        var fill = new DirectionalLight3D { Name = "Fill", LightEnergy = 0.7f, LightColor = new Color(0.82f, 0.88f, 1f) };
        fill.RotationDegrees = new Vector3(-12, -125, 0);
        root.AddChild(fill);
        var rim = new DirectionalLight3D { Name = "Rim", LightEnergy = 0.9f, LightColor = new Color(1f, 0.92f, 0.85f) };
        rim.RotationDegrees = new Vector3(-20, 180, 0);
        root.AddChild(rim);
        // A round dais on a warm floor that fades into the backdrop.
        root.AddChild(new MeshInstance3D
        {
            Name = "Floor", Mesh = new PlaneMesh { Size = new Vector2(160, 160) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.76f, 0.71f), Roughness = 0.95f },
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "Dais", Mesh = new CylinderMesh { TopRadius = 0.7f, BottomRadius = 0.72f, Height = 0.02f, RadialSegments = 64 },
            Position = new Vector3(0, -0.009f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.93f, 0.9f, 0.85f), Roughness = 0.8f },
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
