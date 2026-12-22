using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// A built person (Figure in build.ts): the skeleton, the skinned body with its face moves, hand
/// shapes and blink, clothes and shoes skinned to the same bones, hair, and the eyes, lashes and
/// teeth on the head bone. Node layout:
/// <code>
/// Figure (Node3D)
///   Scaled (Node3D, uniform world scale)
///     Skeleton (Skeleton3D)
///       Body, Lashes, garments, shoes (skinned MeshInstance3D)
///       Head (BoneAttachment3D): Eye x2, teeth, tongue, hair
/// </code>
/// </summary>
public partial class Figure : Node3D
{
    public ShapedPerson Person = null!;
    /// <summary>The look the figure shows (a recolour changes it without a new build).</summary>
    public Appearance Look = null!;
    /// <summary>The clothes', shoes' and hair's meshes with what made them, for a recolour.</summary>
    readonly List<(MeshInstance3D Mesh, SkinnedPiece Piece)> _pieces = new();
    public BodyPlan Plan = null!;
    public Skeleton3D Skeleton = null!;
    public MeshInstance3D Body = null!;
    public Node3D Scaled = null!;
    public BoneAttachment3D HeadAttach = null!;
    public readonly List<MeshInstance3D> Lashes = new();
    public readonly List<Node3D> EyeBalls = new();
    public Posing Posing = null!;
    /// <summary>Sole points (rest body space) and the bone each rides, for standing the figure on the ground.</summary>
    public Vector3[] Soles = [];
    public int[] SoleBones = [];
    /// <summary>The hair and hem pendulums, if any; ticked by <see cref="Person"/>.</summary>
    /// <summary>The hair's and the hems' swinging chains, ticked after the pose each frame.</summary>
    public readonly List<HairSwing> Swings = new();
    MeshInstance3D? _teeth, _lowerTeeth, _tongue;
    Vector3 _teethRest, _lowerRest, _tongueRest, _jawDrop;
    readonly float[] _face = new float[7];
    /// <summary>How long each stage of the last build took (ms).</summary>
    public static readonly Dictionary<string, double> LastBuild = new();

    /// <summary>The lips meet at rest; the jaw holds shut at or below this.</summary>
    public const float RestJaw = -0.1f;

    public static Figure Build(Appearance look)
    {
        HumanAsset.Load();
        var clock = Stopwatch.StartNew();
        double lap = 0;
        LastBuild.Clear();
        Prof.Spent.Clear();
        void Mark(string stage) { double now = clock.Elapsed.TotalMilliseconds; LastBuild[stage] = Math.Round(now - lap, 1); lap = now; }

        float lift = PersonShape.ShoeLift(look.ShoeStyle);
        var person = PersonShape.ShapeKept(look, lift);
        Mark("shape");
        var plan = person.Plan;
        var fig = new Figure { Name = "Figure", Person = person, Plan = plan, Look = look };
        fig.Scaled = new Node3D { Name = "Scaled", Scale = Vector3.One * plan.Marks.Scale };
        fig.AddChild(fig.Scaled);
        fig.Skeleton = BodyMesh.Skeleton(plan.Joints);
        fig.Scaled.AddChild(fig.Skeleton);
        var skin = BodyMesh.Bind(plan.Joints);
        fig.Posing = new Posing(plan) { Skirted = look.BottomStyle is "skirt" or "mini" || look.TopStyle == "dress" };

        // Side by side, across the cores: the body's blend shapes and paint; the body's field (kept
        // per shape), then the clothes, the shoes and the hair cut from it. Only the Godot resources
        // are made here on the main thread, after.
        var prepTask = System.Threading.Tasks.Task.Run(() => BodyMesh.Prepare(person));
        var paintTask = System.Threading.Tasks.Task.Run(() => SkinPaint.Paint(person));
        var faceTask = System.Threading.Tasks.Task.Run(() => FacePaint.Paint(person));
        var outfit = new Dressing();
        BodyFields.For(person, outfit);
        Mark("body field");
        int hairBase = Bone.Count + Outfit.BoneCount(look);
        var hairTask = System.Threading.Tasks.Task.Run(() => { using (Prof.Lap("hair (worker)")) return HairBuilder.Build(person, outfit, hairBase); });
        using (Prof.Lap("outfit (worker)")) Wardrobe.Dress(person, outfit);
        if (outfit.Bones.Count != Outfit.BoneCount(look)) throw new InvalidOperationException("the clothes' bone count changed");
        Mark("outfit");
        var hair = hairTask.Result;
        Mark("hair");
        var colors = paintTask.Result;
        var prep = prepTask.Result;
        Mark("paint+shapes");
        var asset = person.Human.Asset;
        Func<int, bool>? keep = null;
        if (outfit.Covered is not null)
        {
            var P = person.Human.Positions;
            var hidden = new bool[asset.Welded];
            for (int v = 0; v < asset.Welded; v++) hidden[v] = outfit.Covered(P[v * 3], P[v * 3 + 1], P[v * 3 + 2]);
            keep = t => !(hidden[asset.Remap[asset.Index[t * 3]]] && hidden[asset.Remap[asset.Index[t * 3 + 1]]] && hidden[asset.Remap[asset.Index[t * 3 + 2]]]);
        }
        var bodyMesh = BodyMesh.Build(person, colors, keep, out var moves, prep);
        fig.Body = new MeshInstance3D { Name = "Body", Mesh = bodyMesh, Skin = skin, MaterialOverride = Materials.Skin(look, faceTask.Result) };
        fig.Skeleton.AddChild(fig.Body);
        fig.Body.Skeleton = fig.Body.GetPathTo(fig.Skeleton);
        Mark("body mesh");
        fig.Soles = outfit.Soles;
        fig.SoleBones = outfit.SoleBones;
        fig.Posing.Sets = BodySets.Of(person, fig.Soles, fig.SoleBones);
        if (outfit.Drape is { } drape && !fig.Posing.Sets.Seat.Empty)
        {
            // (The skirt's lying shape is laid on the body as it sleeps.)
            fig.Posing.Pose(PoseKind.Sleep, 0);
            drape.LieOn(fig.Posing.Frames(), fig.Posing.Sets.Seat);
        }
        foreach (var g in outfit.Meshes)
        {
            var mi = new MeshInstance3D { Name = g.Name, Mesh = g.Mesh, Skin = skin, MaterialOverride = g.Material };
            fig.Skeleton.AddChild(mi);
            mi.Skeleton = mi.GetPathTo(fig.Skeleton);
            fig._pieces.Add((mi, g));
            if (g.Mesh.GetBlendShapeCount() > 0 && g.Mesh.GetBlendShapeName(0) == SkirtDrape.ShapeName) fig._draped.Add(mi);
        }

        // Eyes, lashes, teeth: rigid on the head bone.
        fig.HeadAttach = new BoneAttachment3D { Name = "Head", BoneName = "head" };
        fig.Skeleton.AddChild(fig.HeadAttach);
        var headAt = plan.Joints[Bone.Head];
        var blink = moves[HumanMove.Blink];
        foreach (var (c, side) in new[] { (person.EyeL, 1), (person.EyeR, -1) })
        {
            var eye = Parts.Eye(look, person.EyeRadius, plan.Marks.Feminine);
            eye.Position = c - headAt;
            fig.HeadAttach.AddChild(eye);
            fig.EyeBalls.Add(eye.GetNode<Node3D>("Ball"));
            var lashes = Parts.Lashes(person, side, blink);
            if (lashes is not null)
            {
                var mi = new MeshInstance3D { Name = "Lashes", Mesh = lashes, Skin = skin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Materials.Lashes() };
                fig.Skeleton.AddChild(mi);
                mi.Skeleton = mi.GetPathTo(fig.Skeleton);
                fig.Lashes.Add(mi);
            }
        }
        fig.BuildTeeth(moves[HumanMove.Jaw]);
        Mark("face parts");

        var extra = new List<ExtraBone>(outfit.Bones);
        if (hair is not null) extra.AddRange(hair.Bones);
        foreach (var eb in extra)
        {
            int id = fig.Skeleton.GetBoneCount();
            fig.Skeleton.AddBone(eb.Name);
            fig.Skeleton.SetBoneParent(id, eb.Parent);
            var parentAt = eb.Parent < Bone.Count ? plan.Joints[eb.Parent] : extra[eb.Parent - Bone.Count].Rest;
            fig.Skeleton.SetBoneRest(id, new Transform3D(Basis.Identity, eb.Rest - parentAt));
            fig.Skeleton.SetBonePosePosition(id, eb.Rest - parentAt);
            fig.Skeleton.SetBonePoseRotation(id, Quaternion.Identity);
            skin.AddNamedBind(eb.Name, new Transform3D(Basis.Identity, -eb.Rest));
        }
        fig.Swings.AddRange(outfit.Swings);
        if (hair is not null)
        {
            foreach (var h in hair.Meshes)
            {
                var mi = new MeshInstance3D { Name = h.Name, Mesh = h.Mesh, Skin = skin, MaterialOverride = h.Material };
                fig.Skeleton.AddChild(mi);
                mi.Skeleton = mi.GetPathTo(fig.Skeleton);
                fig._pieces.Add((mi, h));
            }
            fig.Swings.AddRange(hair.Swings);
        }
        // Every mesh is made: the build's fields can go.
        outfit.Release();
        Mark("meshes");
        fig.Express(HumanMove.Jaw, RestJaw);
        LastBuild["total"] = Math.Round(clock.Elapsed.TotalMilliseconds, 1);
        return fig;
    }

    /// <summary>A look as text per key, to see what a change touches.</summary>
    static Dictionary<string, string> Flat(Appearance look)
    {
        var output = new Dictionary<string, string>();
        foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(look.ToJson())!.AsObject()) output[key] = value?.ToJsonString() ?? "";
        return output;
    }

    /// <summary>
    /// The colour fast path: when <paramref name="next"/> differs from the look on show only in paint
    /// (skin, lips, makeup, eyes, hair colour, the clothes' and shoes' colours), repaint the figure in
    /// place: material parameters, the face's painting, the iris. Returns what was repainted, or null
    /// when the change needs a new figure (nothing is touched then).
    /// </summary>
    public PaintChange? Restyle(Appearance next)
    {
        var change = LookPalette.Change(Flat(Look), Flat(next));
        if (change == null) return null;
        Repaint(change, next);
        Look = next;
        return change;
    }

    void Repaint(PaintChange change, Appearance next)
    {
        using var lap = Prof.Lap("restyle");
        if (change.Skin && Body.MaterialOverride is ShaderMaterial skinMat) Materials.SetSkin(skinMat, Materials.SkinParams(next));
        if (change.Face)
        {
            // (The face layer is a painting: it is repainted on a worker and lands a moment later,
            // while the skin's palette has changed at once.)
            _faceWant = next;
            StartFace();
        }
        if (change.Eyes)
        {
            var iris = Parts.PaintIris(next.Eye);
            foreach (var ball in EyeBalls)
                if (ball.GetNodeOrNull<MeshInstance3D>("Iris")?.MaterialOverride is StandardMaterial3D m) m.AlbedoTexture = iris;
        }
        if (change.Hair || change.Cloth || change.Shoes)
            foreach (var (mi, piece) in _pieces)
                if (piece.Recolour is { } recolour && mi.MaterialOverride is { } mat) recolour(mat, next);
    }

    System.Threading.Tasks.Task<FacePainting>? _facePaint;
    Appearance? _faceWant;

    /// <summary>A face repaint is running or waiting.</summary>
    public bool FacePending => _facePaint != null || _faceWant != null;

    void StartFace()
    {
        if (_facePaint != null || _faceWant is not { } look) return;
        _faceWant = null;
        var shaped = new ShapedPerson
        {
            Look = look, Human = Person.Human, Gain = Person.Gain, Lift = Person.Lift, Plan = Person.Plan, Major = Person.Major,
            EyeL = Person.EyeL, EyeR = Person.EyeR, EyeRadius = Person.EyeRadius,
        };
        _facePaint = System.Threading.Tasks.Task.Run(() => FacePaint.Paint(shaped));
    }

    /// <summary>Lay a finished face repaint on the skin (main thread; the newest wins).</summary>
    public void Settle()
    {
        if (_facePaint is not { IsCompleted: true } done) return;
        _facePaint = null;
        if (done.IsCompletedSuccessfully && Body.MaterialOverride is ShaderMaterial m) Materials.SetFace(m, done.Result);
        StartFace();
    }

    public override void _Process(double delta)
    {
        if (_facePaint != null) Settle();
    }

    /// <summary>What <see cref="Edit"/> made of a new look.</summary>
    public enum Edited { Rebuild, Done, Waiting }

    LiveShape? _live;
    System.Threading.Tasks.Task<Dictionary<ArrayMesh, int[]>>? _binding;

    /// <summary>What a live morph follows the body with: clothes, hair and lashes.</summary>
    List<MeshInstance3D> Followers()
    {
        var followers = new List<MeshInstance3D>(Lashes);
        foreach (var (mi, _) in _pieces) followers.Add(mi);
        return followers;
    }

    /// <summary>
    /// Get a live morph ready before any drag: bind the clothes, hair and lashes to the body on a
    /// worker (from the arrays a <see cref="MeshSource.Keeping"/> build kept), so the first drag only
    /// shapes the key's two ends. The creator calls it when a figure goes on show.
    /// </summary>
    public void WarmLive() => _binding ??= LiveShape.BindFollowers(Person, Followers());

    /// <summary>Bind the packed meshes (<see cref="MeshSource.Packing"/>) to the body, on the thread that built them.</summary>
    public void BindPacked()
    {
        using var lap = Prof.Lap("pack");
        var grid = new LiveShape.Nearest(Person.Human.Positions, Person.Human.Asset.Welded);
        foreach (var mi in Followers()) if (mi.Mesh is ArrayMesh m) MeshSource.PackedOf(m)?.Bind(grid);
        if (Body.Mesh is ArrayMesh body) MeshSource.PackedOf(body)?.Settle();
    }

    /// <summary>The followers' bindings (started now if <see cref="WarmLive"/> was not called).</summary>
    public System.Threading.Tasks.Task<Dictionary<ArrayMesh, int[]>> LiveBinding()
    {
        WarmLive();
        return _binding!;
    }

    /// <summary>The live morph on this figure, if a shape drag has started one.</summary>
    public LiveShape? Live => _live;

    /// <summary>
    /// Take a new look without being cut again where it can: a repaint, a new height (the world scale)
    /// and one shape key as a live morph. Waiting means the morph's ends are still being shaped (ask
    /// again next frame); Rebuild means only a new figure shows this look.
    /// </summary>
    public Edited Edit(Appearance next)
    {
        var from = Flat(Look);
        var to = Flat(next);
        var live = LookPalette.Live(from, to);
        if (live == null) return Edited.Rebuild;
        if (live.Shape is { } key)
        {
            if (_live != null && _live.Key != key) return Edited.Rebuild;
            if (_live == null) _live = LiveShape.Begin(this, key, Followers());
            if (_live.Failed) return Edited.Rebuild;
            if (!_live.Ready) return Edited.Waiting;
            if (!_live.Attached)
            {
                _live.Attach();
                for (int i = 0; i < _face.Length; i++) if (_face[i] != 0) Express((HumanMove)i, _face[i]);
            }
            _live.Set(double.Parse(to[key], System.Globalization.CultureInfo.InvariantCulture));
        }
        if (live.Height)
        {
            Plan.Marks.Scale = PersonShape.WorldScale(next);
            Scaled.Scale = Vector3.One * Plan.Marks.Scale;
        }
        if (live.Paint.Any) Repaint(live.Paint, next);
        Look = next;
        return Edited.Done;
    }

    void BuildTeeth(float[] jawMove)
    {
        var person = Person; var human = person.Human; var asset = human.Asset; var P = human.Positions;
        var headAt = Plan.Joints[Bone.Head];
        var teethAt = human.Joint("teethUpper"); var teethFront = human.Joint("teethUpperFront");
        float arch = MathF.Max(0.012f, teethFront.Z - teethAt.Z);
        float cornerHalf = 0;
        foreach (var v in asset.Landmarks["mouthCorners"]) cornerHalf = MathF.Max(cornerHalf, MathF.Abs(P[v * 3] - teethAt.X));
        float wrap = MathF.Min(0.95f, MathF.Asin(MathF.Min(1, cornerHalf * 0.8f / arch)));
        var lips = asset.Landmarks["lipLoop"];
        float seam = 0, front = float.NegativeInfinity;
        foreach (var v in lips) { seam += P[v * 3 + 1]; front = MathF.Max(front, P[v * 3 + 2]); }
        seam /= lips.Length;
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.45f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        _teethRest = new Vector3(teethAt.X - headAt.X, seam - (Plan.Marks.Feminine ? 0.0012f : 0.0032f) - headAt.Y, MathF.Min(teethFront.Z + 0.008f, front - 0.001f) - arch - headAt.Z);
        _teeth = new MeshInstance3D { Name = "Teeth", Mesh = Parts.TeethRow(arch, wrap, false), MaterialOverride = mat, Position = _teethRest, Visible = false };
        _lowerTeeth = new MeshInstance3D { Name = "LowerTeeth", Mesh = Parts.TeethRow(arch, wrap, true), MaterialOverride = mat, Scale = new Vector3(0.9f, 0.8f, 0.9f), Visible = false };
        int low = lips[0];
        foreach (var v in lips) if (P[v * 3 + 1] < P[low * 3 + 1]) low = v;
        _jawDrop = new Vector3(jawMove[low * 3], jawMove[low * 3 + 1], jawMove[low * 3 + 2]);
        _lowerRest = _teethRest + new Vector3(0, -0.0165f, -0.0075f);
        _lowerTeeth.Position = _lowerRest;
        _tongueRest = _lowerRest + new Vector3(0, 0.0015f, -0.002f);
        _tongue = new MeshInstance3D
        {
            Name = "Tongue", Mesh = new SphereMesh { Radius = 1, Height = 2, RadialSegments = 16, Rings = 8 }, Position = _tongueRest,
            Scale = new Vector3(arch * 0.6f, 0.0045f, arch * 0.8f), Visible = false,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.04f, 0.008f, 0.01f), Roughness = 0.9f },
        };
        HeadAttach.AddChild(_teeth);
        HeadAttach.AddChild(_lowerTeeth);
        HeadAttach.AddChild(_tongue);
    }

    /// <summary>Set a face move ("jaw" opens only past the resting -0.1).</summary>
    public void Express(HumanMove move, float value)
    {
        _face[(int)move] = value;
        float v = move == HumanMove.Jaw ? MathF.Max(0, value - RestJaw) : value;
        Body.SetBlendShapeValue((int)move, v);
        if (move == HumanMove.Blink) foreach (var l in Lashes) l.SetBlendShapeValue(0, v);
        float jaw = MathF.Max(0, _face[0] - RestJaw), pucker = MathF.Min(1, _face[(int)HumanMove.Pucker]);
        bool pursed = pucker > 0.6f;
        if (_teeth is not null)
        {
            _teeth.Position = _teethRest + new Vector3(0, 0.0025f, -0.007f) * pucker;
            _teeth.Visible = jaw > 0.06f && !pursed;
            _lowerTeeth!.Position = _lowerRest + _jawDrop * jaw + new Vector3(0, -0.001f, -0.006f) * pucker;
            _lowerTeeth.Visible = jaw > 0.2f && !pursed;
            _tongue!.Position = _tongueRest + _jawDrop * jaw * 0.8f + new Vector3(0, -0.001f, -0.006f) * pucker;
            _tongue.Visible = jaw > 0.15f && !pursed;
        }
    }

    public float Face(HumanMove move) => _face[(int)move];

    /// <summary>Close the eyes, 0..1.</summary>
    public void Blink(float closed) => Express(HumanMove.Blink, closed);

    /// <summary>Turn the eyeballs: x across (positive toward the figure's left), y up, radians.</summary>
    public void Gaze(float x, float y)
    {
        foreach (var b in EyeBalls) b.Rotation = new Vector3(-y, x, 0);
    }

    /// <summary>Set the hands' shapes (relaxed, or one of the baked shapes).</summary>
    public void Hands(HandShape left, HandShape right)
    {
        for (int i = 0; i < 6; i++)
        {
            var shape = (HandShape)(i % 3 + 1);
            bool on = i < 3 ? shape == left : shape == right;
            Body.SetBlendShapeValue(HumanMorph.MoveNames.Length + i, on ? 1 : 0);
        }
    }

    readonly List<MeshInstance3D> _draped = new();
    float _lying;

    /// <summary>How far the figure is lying down (0..1): a skirt or dress falls from its bell onto the legs and the bed.</summary>
    public void LieDown(float amount)
    {
        if (_draped.Count == 0 || amount == _lying) return;
        _lying = amount;
        foreach (var mi in _draped) mi.SetBlendShapeValue(0, amount);
    }

    /// <summary>Pose the skeleton now (and the hands with it).</summary>
    public void ApplyPose()
    {
        Posing.Apply(Skeleton);
        Hands(Posing.ShapeL, Posing.ShapeR);
    }

    /// <summary>The lowest posed point of the seat, in this node's (Figure's) frame: what rests on a mattress.</summary>
    public float LowestSeat() => Posing.Sets is { } s && !s.Seat.Empty ? Posing.Lowest(s.Seat).Y * Plan.Marks.Scale : 0;

    /// <summary>The lowest posed sole point of one foot (1 left, -1 right), in this node's frame.</summary>
    public float LowestSole(int side)
    {
        if (Posing.Sets is not { } s) return LowestSole();
        var set = side > 0 ? s.SoleL : s.SoleR;
        return set.Empty ? LowestSole() : Posing.Lowest(set).Y * Plan.Marks.Scale;
    }

    /// <summary>The posed ankle of one foot (1 left, -1 right), in this node's frame.</summary>
    public Vector3 Ankle(int side) => Posing.Frames()[side > 0 ? Bone.FootL : Bone.FootR].Origin * Plan.Marks.Scale;

    /// <summary>The lowest posed sole point, in this node's (Figure's) frame.</summary>
    public float LowestSole()
    {
        float low = float.PositiveInfinity;
        var s = Plan.Marks.Scale;
        for (int i = 0; i < Soles.Length; i++)
        {
            int b = SoleBones[i];
            var p = Skeleton.GetBoneGlobalPose(b) * (Soles[i] - Plan.Joints[b]);
            low = MathF.Min(low, p.Y * s);
        }
        return low;
    }
}
