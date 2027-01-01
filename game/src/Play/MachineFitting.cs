using System;
using Godot;
using Hearth.Anim;

namespace Hearth.Play;

/// <summary>
/// A machine to train on, answering whoever is on it, by the names its makers give the parts that move: <c>Bag</c> swings
/// from where it hangs, <c>Crank</c> turns with the feet (<c>PedalL</c> and <c>PedalR</c> on it stay level), the picture on
/// <c>Belt</c> runs, and a racked <c>Bar</c> is gone while it is in the hands. What a piece has none of is left out.
/// </summary>
public sealed partial class MachineFitting : Fitting
{
    readonly Node3D? _bag, _crank, _bar;
    readonly Node3D?[] _pedals;
    readonly MeshInstance3D? _belt;
    readonly StandardMaterial3D? _beltIs;
    readonly Transform3D _bagAt, _crankAt;
    readonly Vector3 _across;
    readonly float _long = 1, _back = 1;
    float _swing, _going, _round, _ran, _belts, _idle, _turn;
    bool _away;

    /// <param name="piece">The machine as it is drawn.</param>
    /// <param name="ahead">The way whoever trains on it faces (world).</param>
    public MachineFitting(Node3D piece, Vector3 ahead)
    {
        Name = "Machine in use";
        Node3D? Part(string name) => piece.FindChild(name, true, false) as Node3D;
        (_bag, _crank, _bar) = (Part("Bag"), Part("Crank"), Part("Bar"));
        _pedals = [Part("PedalL"), Part("PedalR")];
        _belt = Part("Belt") as MeshInstance3D;
        _across = Vector3.Up.Cross(ahead).Normalized();
        if (_bag != null) _bagAt = _bag.Transform;
        if (_crank != null) _crankAt = _crank.Transform;
        if (_belt is { Mesh: { } mesh } && _belt.GetActiveMaterial(0) is StandardMaterial3D was)
        {
            _beltIs = (StandardMaterial3D)was.Duplicate();
            _belt.SetSurfaceOverrideMaterial(0, _beltIs);
            _long = MathF.Max(0.5f, mesh.GetAabb().GetLongestAxisSize());
            _back = Backward(mesh, _belt.GlobalBasis.Orthonormalized().Transposed() * ahead);
        }
    }

    /// <summary>Which way the picture on a belt is shifted for it to go back under the feet: 1 where it is drawn from the back to the front, else -1.</summary>
    static float Backward(Mesh mesh, Vector3 ahead)
    {
        var made = mesh.SurfaceGetArrays(0);
        var (spots, picture) = (made[(int)Mesh.ArrayType.Vertex].AsVector3Array(), made[(int)Mesh.ArrayType.TexUV].AsVector2Array());
        int first = 0, last = 0;
        for (int i = 1; i < picture.Length; i++) { if (picture[i].Y < picture[first].Y) first = i; if (picture[i].Y > picture[last].Y) last = i; }
        return picture.Length > 0 && (spots[last] - spots[first]).Dot(ahead) < 0 ? -1 : 1;
    }

    /// <summary>This frame of someone on it: the move and how far round it is, how fast the belt goes, and whether the bar is in their hands.</summary>
    public void Drive(string move, float round, float belt, bool lifted)
    {
        _idle = 0;
        if (move == "punch bag")
            foreach (var (at, hard) in ActClips.BLOWS)
                if (_round <= round ? at > _round && at <= round : at > _round || at <= round) _going += hard;
        _round = round;
        _belts = belt;
        if (_crank != null && move == "bike") Turned(_crank, _crankAt, _turn = MathF.Tau * round);
        // (Got onto and off with the left pedal up: it comes round to that.)
        else if (_crank != null && move == MachineVisit.GetOn) Turned(_crank, _crankAt, _turn = _turn == 0 || _turn >= MathF.Tau ? 0 : MathF.Min(MathF.Tau, _turn + (float)GetProcessDeltaTime() * 9));
        _away = lifted;
        if (_bar != null) _bar.Visible = !lifted;
    }

    /// <summary>Turned about the way across whoever is on it, from how it was made.</summary>
    void Turned(Node3D part, Transform3D was, float angle)
    {
        if (part.GetParent() is not Node3D parent) return;
        var axis = (parent.GlobalBasis.Orthonormalized().Transposed() * _across).Normalized();
        part.Transform = new Transform3D(new Basis(axis, angle) * was.Basis, was.Origin);
        if (part != _crank) return;
        foreach (var pedal in _pedals)
            if (pedal?.GetParent() is Node3D on) pedal.Basis = on.GlobalBasis.Orthonormalized().Transposed() * parent.GlobalBasis.Orthonormalized();
    }

    public override void CarryOn(Fitting old)
    {
        if (old is not MachineFitting was) return;
        (_swing, _going, _round, _ran, _belts, _idle, _turn) = (was._swing, was._going, was._round, was._ran, was._belts, was._idle, was._turn);
        if (_crank != null && _turn != 0) Turned(_crank, _crankAt, _turn);
        if (_bar != null ) _bar.Visible = !(_away = was._away);
    }
    public override string State => $"bag {_swing:0.00}, crank {_turn:0.00}, belt {_ran:0.00}";

    public override bool Step(float dt)
    {
        if (_idle > 0) { _belts = 0; if (_bar != null) _bar.Visible = true; }
        _idle += dt;
        // (The picture on a belt cannot be told from afar.)
        Moved(_bag != null || (_crank != null || _bar != null) && _idle < 0.5f);
        if (_bag != null && dt > 0)
        {
            (_swing, _going) = Swung(_swing, _going, dt);
            // (Away from the blow: its foot goes ahead of them.)
            Turned(_bag, _bagAt, -_swing);
        }
        if (_beltIs != null && _belts > 0.01f)
        {
            _ran = (_ran + _belts * dt / _long) % 1;
            _beltIs.Uv1Offset = new Vector3(0, _back * _ran, 0);
        }
        return _idle > 0.5f && MathF.Abs(_swing) < 0.003f && MathF.Abs(_going) < 0.01f;
    }

    /// <summary>A heavy bag on a short chain after <paramref name="dt"/>: a swing a second and a half long that dies in three or four.</summary>
    public static (float Swing, float Going) Swung(float swing, float going, float dt)
    {
        const float pull = 17.5f, drag = 1.5f;
        // (In small steps, whatever the frame is.)
        int steps = Math.Clamp((int)MathF.Ceiling(dt / 0.01f), 1, 25); float h = MathF.Min(dt, 0.25f) / steps;
        for (int i = 0; i < steps; i++) { going += (-pull * swing - drag * going) * h; swing += going * h; }
        return (swing, going);
    }

    public override void _ExitTree()
    {
        Moved(false);
        if (_bag != null && IsInstanceValid(_bag)) _bag.Transform = _bagAt;
        if (_crank != null && IsInstanceValid(_crank)) _crank.Transform = _crankAt;
        if (_bar != null && IsInstanceValid(_bar)) _bar.Visible = true;
        if (_belt != null && IsInstanceValid(_belt)) _belt.SetSurfaceOverrideMaterial(0, null);
    }
}
