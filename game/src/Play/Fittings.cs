using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.People;
using Hearth.Anim;

namespace Hearth.Play;

/// <summary>
/// Pieces that answer whoever uses them: a door swings, water runs, steam rises. One is made for a piece the first time
/// someone uses it, told each frame what is wanted of it (<see cref="Fitting.Want"/>), and rests again by itself.
/// </summary>
public sealed class Fittings(Func<string, Node3D?> find, Node3D under)
{
    readonly Dictionary<string, (Fitting Is, Func<Node3D, Fitting> Make)> _all = new();
    readonly List<string> _gone = new(), _lost = new();

    /// <summary>The fitting of a piece, made by <paramref name="make"/> if it has none yet (null: the piece is not drawn).</summary>
    public T? Of<T>(string id, Func<Node3D, T> make) where T : Fitting
    {
        bool known = _all.TryGetValue(id, out var had);
        if (known && had.Is.Holds) return had.Is as T;
        return Renew(id, known ? had.Is : null, make) as T;
    }

    /// <summary>
    /// A house edited is drawn anew in part: a piece painted, or a larder with less in it, is another node in the same spot. What went on at
    /// the old one goes on at it: a door half open, the water, the drum still turning.
    /// </summary>
    Fitting? Renew(string id, Fitting? had, Func<Node3D, Fitting> make)
    {
        if (find(id) is not { } piece) return null;
        had?.QueueFree();
        var made = make(piece);
        (made.Piece, made.Stood) = (piece, piece.GlobalTransform);
        under.AddChild(made);
        if (had != null && had.GetType() == made.GetType() && had.Stood.IsEqualApprox(made.Stood)) made.CarryOn(had);
        made.Anew = true;
        _all[id] = (made, make);
        return made;
    }

    /// <summary>The one it has (null: none yet). Asked every frame, so that a way of making one is only made up when one is.</summary>
    public T? Had<T>(string id) where T : Fitting => _all.TryGetValue(id, out var had) && had.Is.Holds ? had.Is as T : null;

    /// <summary>Whether each still belongs to the piece that is drawn; and what each is at, for a script to read.</summary>
    public string Say(string id) => _all.TryGetValue(id, out var had) ? $"{had.Is.GetType().Name} {(had.Is.Holds ? "on" : "off")} its piece, {had.Is.State}{(had.Is.Holds ? $", {(had.Is.Piece.IsVisibleInTree() ? "shown" : "hidden")} at {had.Is.Piece.GetPath()}" : "")}" : "nothing at work";

    public Dictionary<string, (Fitting Is, Func<Node3D, Fitting> Make)>.ValueCollection All => _all.Values;

    public void Step(float dt)
    {
        foreach (var (id, fitting) in _all) if (!fitting.Is.Holds) _lost.Add(id);
        // (Where nobody is at it there is still a drum that turns, or mist on the glass.)
        foreach (var id in _lost) if (Renew(id, _all[id].Is, _all[id].Make) == null) _gone.Add(id);
        _lost.Clear();
        foreach (var (id, fitting) in _all)
        {
            if (!fitting.Is.Holds) continue;
            if (fitting.Is.Step(dt)) _gone.Add(id);
            if (!fitting.Is.Anew) continue;
            // (A piece made anew with its door open was never shut: the engine draws between where a thing was and where it is, and showed it half shut for a moment.)
            fitting.Is.Anew = false;
            fitting.Is.Piece.ResetPhysicsInterpolation();
        }
        foreach (var id in _gone) { _all[id].Is.QueueFree(); _all.Remove(id); }
        _gone.Clear();
    }
}

/// <summary>
/// The fittings' shaders made ready while the game loads (as the figures' are: <see cref="FigureShaders"/>). One of each,
/// never shown, stands under the view: the engine then has the card's part of the work done on its own threads long before
/// the first of them is drawn. Asked for at the first shower or the first tap, it held the picture for the better part of a second.
/// </summary>
public static class FittingShaders
{
    public static void Ready(Node under)
    {
        if (FigureShaders.Off) return;
        foreach (var (mesh, shader) in ShowerFitting.Samples.Concat(BathFitting.Samples).Concat(FlushFitting.Samples).Concat(WorkFitting.Samples).Concat(EaselFitting.Samples).Append(Person.Screen))
        {
            shader.GetRid();
            under.AddChild(new MeshInstance3D { Name = "Fitting made ready", Mesh = mesh, MaterialOverride = new ShaderMaterial { Shader = shader }, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled });
        }
    }
}

/// <summary>What moves on one piece.</summary>
public abstract partial class Fitting : Node3D
{
    public Node3D Piece = null!;
    /// <summary>Where the piece stood when it was made.</summary>
    public Transform3D Stood;
    /// <summary>Made this frame, and its piece perhaps too.</summary>
    public bool Anew;
    /// <summary>The piece it was made for is still the one drawn.</summary>
    public bool Holds => IsInstanceValid(Piece) && Piece.IsInsideTree() && !Piece.IsQueuedForDeletion();
    /// <summary>One frame; true once all is at rest and it can go.</summary>
    public abstract bool Step(float dt);
    /// <summary>Goes on from where the same one was, on the piece drawn in its place.</summary>
    public abstract void CarryOn(Fitting old);
    /// <summary>What moves on it and how far that is, in words (for a script's log).</summary>
    public abstract string State { get; }

    bool _moved;
    /// <summary>Whether a part of the piece is out of its place, so that its copy for far off does not show it shut.</summary>
    protected void Moved(bool moved)
    {
        if (moved == _moved) return;
        _moved = moved;
        if (Holds) Hearth.Build.HomeCopies.Moved(Piece, moved);
    }
}

/// <summary>A shower in use: its glass door, the water, the splashes on the tray, the steam and the mist on the glass.</summary>
public sealed partial class ShowerFitting : Fitting
{
    // (Water, splash and steam are three draws, one shader each, moved by the clock alone: nothing is sent to the card but how much there is.)
    // Each stream is a line down the middle of nothing, opened toward the eye: thin from every side, and broken into drops that fall quicker the lower.
    const string WaterCode = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
varying float id;
void vertex() {
	id = floor(UV2.x * 97.0);
	vec4 eye = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	eye.x += (UV.x - 0.5) * 0.013;
	POSITION = PROJECTION_MATRIX * eye;
}
void fragment() {
	float way = fract(sin(id * 12.99) * 43758.5);
	float run = fract(sqrt(UV.y + 0.02) * (5.0 + 2.0 * way) - TIME * (4.6 + 1.5 * way) + way * 7.0);
	float drop = smoothstep(0.0, 0.2, run) * smoothstep(1.0, 0.5, run);
	ALBEDO = vec3(0.90, 0.96, 1.0);
	ALPHA = (0.14 + 0.6 * drop) * smoothstep(1.0, 0.2, abs(UV.x - 0.5) * 2.0) * step(UV.y, amount * 1.05);
}";
    const string SplashCode = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
varying float seen;
void vertex() {
	// Each drop is thrown up and out from where it lands, over and over, and turned to the eye.
	float id = UV2.x * 91.7, born = TIME * 2.6 + fract(id * 0.731) * 9.0, t = fract(born), turn = fract(sin(floor(born) * 7.1 + id) * 4375.5) * 6.283;
	float far = 0.03 + 0.11 * fract(id * 3.17), high = 0.05 + 0.11 * fract(id * 5.31);
	vec3 at = VERTEX + vec3(cos(turn) * far * t, high * 4.0 * t * (1.0 - t), sin(turn) * far * t);
	vec4 eye = MODELVIEW_MATRIX * vec4(at, 1.0);
	eye.xy += (UV - 0.5) * 0.022 * (1.0 - 0.5 * t);
	POSITION = PROJECTION_MATRIX * eye;
	seen = (1.0 - t) * amount;
}
void fragment() {
	ALBEDO = vec3(0.92, 0.97, 1.0);
	ALPHA = 0.9 * seen * smoothstep(1.0, 0.3, length(UV - 0.5) * 2.0);
}";
    const string SteamCode = @"shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
varying float seen;
varying float turn;
void vertex() {
	float id = UV2.x * 53.3, t = fract(TIME * 0.17 + fract(id * 0.618) * 5.0);
	vec3 at = VERTEX + vec3(sin(TIME * 0.5 + id) * 0.07, 1.25 * t, cos(TIME * 0.43 + id * 2.0) * 0.07);
	vec4 eye = MODELVIEW_MATRIX * vec4(at, 1.0);
	eye.xy += (UV - 0.5) * (0.42 + 0.5 * t);
	POSITION = PROJECTION_MATRIX * eye;
	seen = smoothstep(0.0, 0.25, t) * smoothstep(1.0, 0.45, t) * amount;
	turn = id + TIME * 0.1;
}
void fragment() {
	vec2 p = UV - 0.5;
	float wisps = 0.72 + 0.28 * sin(p.x * 9.0 + turn * 3.0) * sin(p.y * 8.0 - turn * 2.0);
	ALBEDO = vec3(0.97, 0.98, 1.0);
	ALPHA = 0.26 * seen * wisps * smoothstep(0.5, 0.05, length(p));
}";
    // The clear glass above and below the frosted band mists over while the water runs, runnels wiped through it by drops. A
    // stall without such a band (veil) is frosted from the knees to the shoulders instead. It clears by itself after. (Blended, not a picture of the screen looked up again: that copy costs every pixel.)
    const string MistCode = @"shader_type spatial;
render_mode cull_disabled, depth_draw_never, shadows_disabled;
uniform float amount = 0.0;
uniform float veil = 0.0;
varying vec3 at;
void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz - (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz; }
float grain(vec2 p) { return fract(sin(dot(floor(p), vec2(12.98, 78.23))) * 43758.5); }
float cloud(vec2 p) {
	vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
	return mix(mix(grain(i), grain(i + vec2(1.0, 0.0)), f.x), mix(grain(i + vec2(0.0, 1.0)), grain(i + vec2(1.0, 1.0)), f.x), f.y);
}
void fragment() {
	vec2 q = vec2(at.x + at.z, at.y);
	float lane = grain(vec2(q.x * 38.0, 3.0));
	float run = step(0.84, lane) * smoothstep(0.0, 0.02, fract(q.y * 0.6 + TIME * 0.09 + lane * 9.0) - 0.45);
	float body = smoothstep(0.25, 0.25 + 0.35, q.y) * smoothstep(1.42 + 0.12, 1.42 - 0.15, q.y);
	float fog = amount * (mix(0.42, 0.88, body * veil) + 0.22 * (cloud(q * 7.0) - 0.5)) * (1.0 - 0.22 * run);
	ALBEDO = mix(vec3(0.72, 0.80, 0.82), vec3(0.90, 0.94, 0.95), fog);
	ROUGHNESS = mix(0.06, 0.55, fog);
	SPECULAR = 0.5;
	ALPHA = clamp(max(0.16, fog), 0.0, 0.92);
}";
    static Shader? _water, _splash, _steam, _mist;
    /// <summary>One of each thing drawn here, to be made ready.</summary>
    internal static IEnumerable<(Mesh, Shader)> Samples =>
    [
        (_curtain ??= Curtain(), _water ??= new Shader { Code = WaterCode }), (_drops ??= Drops(), _splash ??= new Shader { Code = SplashCode }),
        (_puffs ??= Puffs(), _steam ??= new Shader { Code = SteamCode }), (new BoxMesh { Size = Vector3.One * 0.1f }, _mist ??= new Shader { Code = MistCode }),
    ];
    static ArrayMesh? _curtain, _drops, _puffs;

    static readonly StringName Amount = "amount";
    readonly ShaderMaterial _waterIs, _splashIs, _steamIs, _mistIs;
    readonly MeshInstance3D _waterAt, _splashAt, _steamAt;
    readonly Node3D? _door;
    /// <summary>The further leaves of a door that folds, and where its hinge is.</summary>
    readonly Node3D[] _leaves = [];
    readonly Vector3 _hinge;
    readonly List<(MeshInstance3D Mesh, int Surface, Material? Was)> _panes = new();
    float _swing, _going, _wet, _fog, _doorWant;
    bool _waterWant, _misted, _band;
    float _idle;
    /// <summary>Someone is in the door's way: it waits.</summary>
    public bool Blocked;
    /// <summary>Who is at it.</summary>
    public string User = "";
    public bool Folds => _leaves.Length > 0;
    /// <summary>The door stands open yet, for somebody in its way.</summary>
    public bool Ajar => _door != null && _swing > 0.12f;
    /// <summary>Whoever is at it wants the door shut, and it is not.</summary>
    public bool Shuts => _idle < 0.1f && _doorWant == 0 && Ajar;

    static ShaderMaterial Of(ref Shader? shader, string code) => new() { Shader = shader ??= new Shader { Code = code } };

    public ShowerFitting(Node3D piece, Vector3 at, float yaw)
    {
        Name = "Shower in use";
        TopLevel = true;
        Transform = new Transform3D(new Basis(Vector3.Up, yaw), at);
        (_waterIs, _splashIs, _steamIs, _mistIs) = (Of(ref _water, WaterCode), Of(ref _splash, SplashCode), Of(ref _steam, SteamCode), Of(ref _mist, MistCode));
        AddChild(_waterAt = Part("Water", _curtain ??= Curtain(), _waterIs));
        AddChild(_splashAt = Part("Splash", _drops ??= Drops(), _splashIs));
        AddChild(_steamAt = Part("Steam", _puffs ??= Puffs(), _steamIs));
        // (The steam is drawn after the glass it rises behind.)
        _steamIs.RenderPriority = 2; _waterIs.RenderPriority = -1; _splashIs.RenderPriority = -1;
        _door = piece.FindChild("ShowerDoor", true, false) as Node3D;
        Panes(piece);
        _mistIs.SetShaderParameter("veil", _band ? 0f : 1f);
        if (_door?.GetParent() is { } on && on.GetNodeOrNull<Node3D>("ShowerDoor2") != null)
        {
            _leaves = new Node3D[ShowerWay.Leaves - 1];
            for (var i = 0; i < _leaves.Length; i++) _leaves[i] = on.GetNode<Node3D>($"ShowerDoor{i + 2}");
            _hinge = _door.Position;
        }
        _swing = _door is null ? 0 : Math.Clamp(-_door.Rotation.Y / (Folds ? ShowerWay.Folded : MathF.PI / 2), 0, 1);
    }

    static MeshInstance3D Part(string name, Mesh mesh, Material material) => new() { Name = name, Mesh = mesh, MaterialOverride = material, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled };

    void Panes(Node node)
    {
        if (node is MeshInstance3D { Mesh: { } mesh } shown)
            for (var i = 0; i < mesh.GetSurfaceCount(); i++)
                if ((shown.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i)) is BaseMaterial3D { Transparency: not BaseMaterial3D.TransparencyEnum.Disabled } glass)
                {
                    // (The frosted band hides whoever is behind it as it is.)
                    if (glass.AlbedoColor.A >= 0.9f) _band = true;
                    else _panes.Add((shown, i, shown.GetSurfaceOverrideMaterial(i)));
                }
        foreach (var child in node.GetChildren()) Panes(child);
    }

    /// <summary>Streams from the head's holes, spreading a little on the way down; the second coordinate says which one it is.</summary>
    static ArrayMesh Curtain()
    {
        const int streams = 26; const float top = 2.0f, low = ShowerWay.Tray + 0.01f;
        var at = new List<Vector3>(); var uv = new List<Vector2>(); var id = new List<Vector2>(); var index = new List<int>();
        for (var i = 0; i < streams; i++)
        {
            // (The seeds of a sunflower: even over the round head.)
            float far = MathF.Sqrt((i + 0.5f) / streams), turn = i * 2.39996f; int o = at.Count;
            foreach (var (y, wide, v) in new[] { (top, 0.075f, 0f), (low, 0.23f, 1f) })
                foreach (var side in new[] { 0f, 1f }) { at.Add(new Vector3(MathF.Cos(turn) * far * wide, y, -0.15f + 0.07f * v + MathF.Sin(turn) * far * wide)); uv.Add(new Vector2(side, v)); id.Add(new Vector2((i + 0.5f) / streams, 0)); }
            index.AddRange([o, o + 1, o + 2, o + 1, o + 3, o + 2]);
        }
        return Made(at, uv, id, index, new Aabb(new Vector3(-0.3f, 0, -0.45f), new Vector3(0.6f, 2.1f, 0.7f)));
    }

    static ArrayMesh Drops() => Dots(46, 7, (r) => new Vector3(r.NextSingle() * 0.5f - 0.25f, ShowerWay.Tray + 0.012f, r.NextSingle() * 0.5f - 0.28f));
    static ArrayMesh Puffs() => Dots(9, 3, (r) => new Vector3(r.NextSingle() * 0.4f - 0.2f, 0.95f + r.NextSingle() * 0.35f, r.NextSingle() * 0.4f - 0.25f));

    /// <summary>Little squares, each at its own place: all four corners there, opened toward the eye by the shader.</summary>
    internal static ArrayMesh Dots(int count, int seed, Func<Random, Vector3> place)
    {
        var random = new Random(seed);
        var at = new List<Vector3>(); var uv = new List<Vector2>(); var id = new List<Vector2>(); var index = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var p = place(random); int o = at.Count;
            foreach (var corner in new[] { Vector2.Zero, Vector2.Right, Vector2.Down, Vector2.One }) { at.Add(p); uv.Add(corner); id.Add(new Vector2((i + 0.5f) / count, 0)); }
            index.AddRange([o, o + 1, o + 2, o + 1, o + 3, o + 2]);
        }
        return Made(at, uv, id, index, new Aabb(new Vector3(-0.8f, 0, -0.8f), new Vector3(1.6f, 3, 1.6f)));
    }

    static ArrayMesh Made(List<Vector3> at, List<Vector2> uv, List<Vector2> id, List<int> index, Aabb box)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = at.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV2] = id.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.CustomAabb = box;
        return mesh;
    }

    public override void CarryOn(Fitting old)
    {
        if (old is ShowerFitting was) (_swing, _going, _wet, _fog, _doorWant, _waterWant, _idle, Blocked) = (was._swing, was._going, was._wet, was._fog, was._doorWant, was._waterWant, was._idle, was.Blocked);
        if (old is ShowerFitting had) User = had.User;
    }
    public override string State => $"door {_swing:0.00}, water {_wet:0.00}, mist {_fog:0.00}";

    /// <summary>What is wanted this frame by whoever is at it.</summary>
    public void Want(float door, bool water)
    {
        (_doorWant, _waterWant, _idle) = (door, water, 0);
    }

    public override bool Step(float dt)
    {
        // (Told nothing: nobody is at it.)
        if (_idle > 0) { _doorWant = 0; _waterWant = false; }
        _idle += dt;
        if (_door != null && dt > 0)
        {
            var want = Blocked && _doorWant < _swing ? _swing : _doorWant;
            // (A door has weight: it starts and comes to rest softly.)
            var spring = new Hearth.Anim.Spring(_swing) { Velocity = _going };
            _swing = Math.Clamp(spring.Step(want, 0.11f, dt), 0, 1);
            _going = spring.Velocity;
            Open(_swing);
            Moved(_swing > 0.004f);
        }
        _wet = Mathf.MoveToward(_wet, _waterWant ? 1 : 0, dt / (_waterWant ? 0.3f : 0.18f));
        // (Drawn clear only once nobody is behind it: the mist comes with the first of the water and stays a while.)
        _fog = Mathf.MoveToward(_fog, _waterWant ? 1 : 0, dt / (_waterWant ? 0.35f : 6));
        Set(_waterAt, _waterIs, _wet); Set(_splashAt, _splashIs, _wet > 0.7f ? _wet : 0); Set(_steamAt, _steamIs, MathF.Min(1, _fog * 1.2f));
        Mist(_fog > 0.004f);
        if (_misted) _mistIs.SetShaderParameter(Amount, _fog);
        return _idle > 0.5f && _wet <= 0 && _fog <= 0 && _swing < 0.004f;
    }

    void Open(float share)
    {
        if (!Folds) { _door!.Rotation = new Vector3(0, -share * MathF.PI / 2, 0); return; }
        for (var i = 0; i <= _leaves.Length; i++)
        {
            var (turn, x, z) = ShowerWay.Leaf(i, share);
            var leaf = i == 0 ? _door! : _leaves[i - 1];
            if (!IsInstanceValid(leaf)) continue;
            leaf.Rotation = new Vector3(0, turn, 0);
            if (i > 0) leaf.Position = _hinge + new Vector3(x, 0, z);
        }
    }

    /// <summary>The mist is on the glass at once from now on (someone is behind it already).</summary>
    public void Misted() => _fog = 1;

    static void Set(MeshInstance3D part, ShaderMaterial material, float amount)
    {
        part.Visible = amount > 0.004f;
        if (part.Visible) material.SetShaderParameter(Amount, amount);
    }

    void Mist(bool on)
    {
        if (on == _misted) return;
        _misted = on;
        foreach (var (mesh, surface, was) in _panes) if (IsInstanceValid(mesh)) mesh.SetSurfaceOverrideMaterial(surface, on ? _mistIs : was);
    }

    public override void _ExitTree()
    {
        Mist(false);
        Moved(false);
        if (_door != null && IsInstanceValid(_door)) Open(0);
    }
}
