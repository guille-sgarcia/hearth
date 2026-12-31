using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    /// <summary>What has a motion of its own (a skirt, hair), ticked by <see cref="Person"/> after the pose each frame.</summary>
    public readonly List<Swing> Swings = new();
    /// <summary>The bones they turn.</summary>
    public ExtraPose? Extra;
    MeshInstance3D? _teeth, _lowerTeeth, _tongue;
    /// <summary>How far back the teeth are set: from farther off the lips are cut coarser, and teeth stood as close behind them came through.</summary>
    public float TeethBack;
    Vector3 _teethRest, _lowerRest, _tongueRest, _jawDrop;
    readonly float[] _face = new float[HumanMorph.MoveNames.Length], _sent = Enumerable.Repeat(float.NaN, HumanMorph.MoveNames.Length).ToArray();
    /// <summary>Whether it was cut on this machine or came ready-cut.</summary>
    public Origin Origin { get; private set; }
    /// <summary>How long each stage of the last build took (ms).</summary>
    public static readonly Dictionary<string, double> LastBuild = new();

    /// <summary>The lips meet at rest; the jaw holds shut at or below this.</summary>
    public const float RestJaw = -0.1f;


    public static Figure Build(Appearance look)
    {
        HumanAsset.Load();
        Surfaces.SurfaceMaps.Warm();
        var clock = Stopwatch.StartNew();
        double lap = 0;
        LastBuild.Clear();
        Prof.Spent.Clear();
        void Mark(string stage) { double now = clock.Elapsed.TotalMilliseconds; LastBuild[stage] = Math.Round(now - lap, 1); Prof.Trace?.Enqueue($"[{stage}]"); lap = now; }

        var cut = FigureCache.Take(look);
        if (cut is not null) Mark("read");
        else
        {
            cut = FigureCut.Of(look, Mark);
            FigureCache.Keep(look, cut);
            Mark("kept");
        }
        cut.MakeLight();
        Mark("light meshes");
        var person = cut.Person;
        var plan = person.Plan;
        var fig = new Figure { Name = "Figure", Person = person, Plan = plan, Look = look, Origin = cut.Origin };
        fig.Scaled = new Node3D { Name = "Scaled", Scale = Vector3.One * plan.Marks.Scale };
        fig.AddChild(fig.Scaled);
        fig.Skeleton = BodyMesh.Skeleton(plan.Joints);
        fig.Scaled.AddChild(fig.Skeleton);
        var skin = BodyMesh.Bind(plan.Joints);
        fig.Posing = cut.Posing;
        fig.Body = new MeshInstance3D { Name = "Body", Mesh = cut.Body, Skin = skin, MaterialOverride = Materials.Skin(look, cut.Face) };
        fig.Skeleton.AddChild(fig.Body);
        fig.Body.Skeleton = fig.Body.GetPathTo(fig.Skeleton);
        fig.Soles = cut.Soles;
        fig.SoleBones = cut.SoleBones;
        fig.Tier(fig.Body, cut, 0);
        fig.Near(fig.Body, cut, 0, cut.Body);

        // Eyes, lashes, teeth: rigid on the head bone.
        fig.HeadAttach = new BoneAttachment3D { Name = "Head", BoneName = "head" };
        fig.Skeleton.AddChild(fig.HeadAttach);
        var headAt = plan.Joints[Bone.Head];
        foreach (var (c, lashes, side) in new[] { (person.EyeL, cut.Lashes[0], 1), (person.EyeR, cut.Lashes[1], -1) })
        {
            var eye = Surfaces.EyeBall.Make(look, person, side);
            eye.Position = c - headAt;
            fig.HeadAttach.AddChild(eye);
            fig.EyeBalls.Add(eye.GetNode<Node3D>("Ball"));
            if (lashes is not null)
            {
                var mi = new MeshInstance3D { Name = "Lashes", Mesh = lashes, Skin = skin, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = Materials.Lashes(plan.Marks.Feminine) };
                fig.Skeleton.AddChild(mi);
                mi.Skeleton = mi.GetPathTo(fig.Skeleton);
                if (!FigureMesh.NoLods) mi.VisibilityRangeEnd = Reach(1);
                fig.Lashes.Add(mi);
            }
        }
        fig.BuildTeeth(cut.JawMove);
        Mark("face parts");

        var extra = cut.Bones;
        fig.Extra = new ExtraPose(extra, plan.Joints);
        foreach (var eb in extra)
        {
            int id = fig.Skeleton.GetBoneCount();
            fig.Skeleton.AddBone(eb.Name);
            if (eb.Parent >= 0) fig.Skeleton.SetBoneParent(id, eb.Parent);
            var parentAt = eb.Parent < 0 ? Vector3.Zero : eb.Parent < Bone.Count ? plan.Joints[eb.Parent] : extra[eb.Parent - Bone.Count].Rest;
            fig.Skeleton.SetBoneRest(id, new Transform3D(Basis.Identity, eb.Rest - parentAt));
            fig.Skeleton.SetBonePosePosition(id, eb.Rest - parentAt);
            fig.Skeleton.SetBonePoseRotation(id, Quaternion.Identity);
            skin.AddNamedBind(eb.Name, new Transform3D(Basis.Identity, -eb.Rest));
        }
        int number = 1;
        foreach (var pieces in new[] { cut.Clothes, cut.Hair })
            foreach (var g in pieces)
            {
                // (The shared patterns are laid on here, not when the piece is cut: a cut kept on disk would carry a copy of each.)
                Materials.Dress(g.Material);
                Materials.SetAge(g.Material, look);
                var mi = new MeshInstance3D { Name = g.Name, Mesh = g.Mesh, Skin = skin, MaterialOverride = g.Material };
                fig.Skeleton.AddChild(mi);
                mi.Skeleton = mi.GetPathTo(fig.Skeleton);
                fig._pieces.Add((mi, g));
                if (pieces == cut.Hair) fig._hair.Add(mi);
                if (g.OnFace)
                {
                    var at = new int[HumanMorph.MoveNames.Length];
                    FindMoves(mi, at);
                    fig._onFace.Add((mi, at));
                }
                fig.Tier(mi, cut, number);
                fig.Near(mi, cut, number, g.Mesh);
                number++;
            }
        fig.Swings.AddRange(cut.Swings);
        fig._nearPath = cut.NearPath;
        fig.Shade(cut, skin);
        cut.Settle();
        Mark("nodes");
        fig.Express(HumanMove.Jaw, RestJaw);
        LastBuild["total"] = Math.Round(clock.Elapsed.TotalMilliseconds, 1);
        return fig;
    }

    /// <summary>The lighter copies, by the mesh they stand in for.</summary>
    readonly Dictionary<MeshInstance3D, List<MeshInstance3D>> _light = new();

    /// <summary>Lines on the screen the lighter copies' distances are worked out for (a finer screen sees further).</summary>
    public static float Lines = 1080;
    /// <summary>For looking at one: this lighter copy at any distance.</summary>
    public static int? Shown;
    /// <summary>From how far the face's moves are not drawn (the first lighter copy has none).</summary>
    public static float FaceReach => FigureMesh.NoLods ? float.PositiveInfinity : Reach(1) + 1;
    /// <summary>From how far tier <paramref name="tier"/> stands in for the near cut (0 is the near cut).</summary>
    static float Reach(int tier) => Shown is { } only ? tier <= only ? 0.01f : 10000 : FigureCut.Tiers[tier - 1].From * MathF.Max(0.7f, Lines / 1080);

    // At 50° FOV a 4.5 mm cloth fold spans one pixel at 3.9 m on
    // 810 lines. Keep a metre of margin; faces retain their full range.
    static float PieceBias => Shown == null && PlayLook.On ? 0.72f : 1;
    static float PieceReach(int tier) => tier == 1 ? Reach(1) * PieceBias : Reach(tier);

    /// <summary>The share of the screen's lines the picture is really drawn on (<see cref="DrawnOn"/>).</summary>
    float _share = 1;
    readonly HashSet<MeshInstance3D> _hair = new();

    /// <summary>
    /// From how far a piece's first lighter copy stands in for it. A picture drawn on two thirds of the lines shows a fold two
    /// thirds as fine, so the copy is within a pixel from nearer. What moves with the face keeps its distance, and so does hair:
    /// its copy leaves out whole locks, and shows a hollow where the full one is closed.
    /// </summary>
    float PieceFrom(MeshInstance3D piece) => Shown is not null || !PlayLook.On || _hair.Contains(piece) || _onFace.Exists(worn => worn.Item1 == piece) ? PieceReach(1)
        : FigureCut.Tiers[0].From * MathF.Max(0.7f, Lines * _share / 1080) * PieceBias;

    /// <summary>Told the render scale each frame: clothes change over where that many lines can no longer tell.</summary>
    internal void DrawnOn(float share)
    {
        share = Math.Clamp(share, 0.1f, 1);
        if (MathF.Abs(share - _share) < 0.02f) return;
        _share = share;
        if (!_nearIn) return;
        foreach (var (node, _, _) in _near)
            if (node != Body && _light.TryGetValue(node, out var made)) made[0].VisibilityRangeBegin = PieceFrom(node);
    }

    /// <summary>
    /// Give a mesh its lighter copies, each drawn from its own distance on: they share the skeleton and the material,
    /// and differ from the near cut by less than a pixel where they take over. The renderer measures a distance to the
    /// middle of a mesh's own box, and the copies' boxes differ by centimetres, so two bands that meet at one number
    /// leave a gap where neither is drawn. Instead each finer copy asks the coarser one (its visibility parent), and is
    /// drawn exactly when that one is still too near.
    /// </summary>
    List<MeshInstance3D> Tier(MeshInstance3D near, FigureCut cut, int number)
    {
        var made = new List<MeshInstance3D>();
        var last = near;
        for (int t = 0; t < FigureCut.Tiers.Length; t++)
        {
            if (cut.LightMesh(number, t) is not { } mesh) continue;
            var mi = new MeshInstance3D { Name = $"{near.Name}_{t + 1}", Mesh = mesh, Skin = near.Skin, MaterialOverride = near.MaterialOverride, VisibilityRangeBegin = near == Body ? Reach(t + 1) : PieceReach(t + 1) };
            // Keep the renderer's index selection in step with the lighter
            // skinned copy. Never lower the detail of a portrait or the body.
            if (near != Body) mi.LodBias = PieceBias;
            Skeleton.AddChild(mi);
            mi.Skeleton = mi.GetPathTo(Skeleton);
            last.VisibilityParent = last.GetPathTo(mi);
            made.Add(mi);
            last = mi;
        }
        if (made.Count > 0) _light[near] = made;
        return made;
    }

    /// <summary>
    /// A mesh is taking the live morph's place: its lighter copies would show the old shape, so the near cut (whose LODs
    /// still follow the distance) is drawn from any distance until the figure is cut again.
    /// </summary>
    public void Only(MeshInstance3D near)
    {
        Unshade();
        if (!_light.Remove(near, out var made)) return;
        near.VisibilityParent = new NodePath();
        foreach (var mi in made) mi.QueueFree();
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
        if (change == null || Beard.Grown(Look) != Beard.Grown(next)) return null;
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
            foreach (var ball in EyeBalls)
                if (ball.GetNodeOrNull<MeshInstance3D>("Iris")?.MaterialOverride is ShaderMaterial m) Surfaces.EyeBall.SetIris(m, next.Eye);
        }
        if (change.Hair || change.Cloth || change.Shoes || change.Face)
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
        _facePaint = Beside.Run(System.Threading.Tasks.Task.Run(() => FacePaint.Paint(shaped)));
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
        if (live == null || Beard.Grown(Look) != Beard.Grown(next)) return Edited.Rebuild;
        if (live.Shape is { } key)
        {
            if (_live != null && _live.Key != key) return Edited.Rebuild;
            if (!NearReady()) return Edited.Waiting;
            if (NearLost) return Edited.Rebuild;
            if (_live == null) _live = LiveShape.Begin(this, key, Followers());
            if (_live.Failed) return Edited.Rebuild;
            if (!_live.Ready) return Edited.Waiting;
            if (!_live.Attached)
            {
                _live.Attach();
                Only(Body);
                foreach (var (mi, _) in _pieces) Only(mi);
                Array.Fill(_sent, float.NaN);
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
        float wrap = MathF.Min(1.32f, MathF.Asin(MathF.Min(0.97f, cornerHalf * 1.05f / arch)));
        var lips = asset.Landmarks["lipLoop"];
        float seam = 0, front = float.NegativeInfinity;
        foreach (var v in lips) { seam += P[v * 3 + 1]; front = MathF.Max(front, P[v * 3 + 2]); }
        seam /= lips.Length;
        var mat = new ShaderMaterial { Shader = Parts.Enamel };
        _teethRest = new Vector3(teethAt.X - headAt.X, seam - (Plan.Marks.Feminine ? 0.0012f : 0.0032f) - headAt.Y, MathF.Min(teethFront.Z + 0.0098f, front - 0.0006f) - arch - headAt.Z);
        _teeth = new MeshInstance3D { Name = "Teeth", Mesh = Parts.TeethFitted(person, headAt), MaterialOverride = mat, Visible = false };
        _lowerTeeth = new MeshInstance3D { Name = "LowerTeeth", Mesh = Parts.TeethRow(arch, wrap, true), MaterialOverride = mat, Scale = new Vector3(0.9f, 0.8f, 0.9f), Visible = false };
        int low = lips[0];
        foreach (var v in lips) if (P[v * 3 + 1] < P[low * 3 + 1]) low = v;
        _jawDrop = new Vector3(jawMove[low * 3], jawMove[low * 3 + 1], jawMove[low * 3 + 2]);
        // (Of the lower row a mouth shows an edge at most: it was a white block standing in it.)
        _lowerRest = _teethRest + new Vector3(0, -0.0242f, -0.0105f);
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

    /// <summary>What sits on the face (a beard, a ring), and which of its blend shapes each move is (-1: none).</summary>
    readonly List<(MeshInstance3D Mesh, int[] At)> _onFace = new();

    /// <summary>How many of the face's moves what is worn on it follows, now.</summary>
    public int MovesWorn => _onFace.Sum(w => w.At.Count(i => i >= 0));

    static void FindMoves(MeshInstance3D worn, int[] at)
    {
        for (int i = 0; i < at.Length; i++) at[i] = worn.FindBlendShapeByName(HumanMorph.MoveNames[i]);
    }

    /// <summary>Set a face move ("jaw" opens only past the resting -0.1).</summary>
    public void Express(HumanMove move, float value)
    {
        _face[(int)move] = value;
        float v = move == HumanMove.Jaw ? MathF.Max(0, value - RestJaw) : value;
        // (A face at rest sends nothing: each weight sent has the whole body skinned again.)
        if (MathF.Abs(v - _sent[(int)move]) < 0.002f && (v != 0 || _sent[(int)move] == 0)) return;
        _sent[(int)move] = v;
        if (Body.Mesh is not null) Body.SetBlendShapeValue((int)move, v);
        if (move is (HumanMove.Smile or HumanMove.BrowUp or HumanMove.BrowDown or HumanMove.Frown) && Body.MaterialOverride is ShaderMaterial skin)
            SkinRelief.Express(skin, Look, new SkinRelief.Pull(MathF.Max(0, _sent[(int)HumanMove.Smile]), MathF.Max(0, _sent[(int)HumanMove.BrowUp]), MathF.Max(0, _sent[(int)HumanMove.BrowDown]), MathF.Max(0, _sent[(int)HumanMove.Frown])));
        foreach (var (worn, at) in _onFace) if (at[(int)move] >= 0 && worn.Mesh is not null) worn.SetBlendShapeValue(at[(int)move], v);
        if (move == HumanMove.Blink) foreach (var l in Lashes) l.SetBlendShapeValue(0, v);
        float jaw = MathF.Max(0, _face[0] - RestJaw), pucker = MathF.Min(1, _face[(int)HumanMove.Pucker]);
        bool pursed = pucker > 0.6f;
        if (_teeth is not null)
        {
            float grin = _face[(int)HumanMove.Grin];
            _teeth.Position = new Vector3(0, 0.0025f, -0.007f) * pucker + new Vector3(0, 0, -TeethBack);
            _teeth.Visible = (jaw > 0.06f || grin > 0.05f) && !pursed;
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
        if (MathF.Abs(x - _gaze.X) + MathF.Abs(y - _gaze.Y) < 0.0005f) return;
        _gaze = new Vector2(x, y);
        foreach (var b in EyeBalls) { b.Rotation = new Vector3(-y, x, 0); Surfaces.EyeBall.Turn(b, x, y); }
    }

    Vector2 _gaze;

    /// <summary>Each mesh's name and how many triangles and vertices its near cut has (the Studio's --stages).</summary>
    public IEnumerable<(string Name, string Count)> Counts()
    {
        foreach (var (name, mesh) in new[] { ("body", Body.Mesh) }.Concat(_pieces.Select(p => (p.Piece.Name, p.Mesh.Mesh))))
            if (mesh is not null) yield return (name, $"{((ArrayMesh)mesh).SurfaceGetArrayIndexLen(0) / 3} triangles, {((ArrayMesh)mesh).SurfaceGetArrayLen(0)} vertices");
    }

    /// <summary>Set the hands' shapes (relaxed, or one of the baked shapes).</summary>
    public void Hands(HandShape left, HandShape right)
    {
        if (left == _left && right == _right) return;
        (_left, _right) = (left, right);
        for (int i = 0; i < 6; i++)
        {
            var shape = (HandShape)(i % 3 + 1);
            bool on = i < 3 ? shape == left : shape == right;
            if (Body.Mesh is not null) Body.SetBlendShapeValue(HumanMorph.MoveNames.Length + i, on ? 1 : 0);
            if (_light.TryGetValue(Body, out var made)) foreach (var mi in made) mi.SetBlendShapeValue(i, on ? 1 : 0);
        }
    }

    HandShape? _left, _right;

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
