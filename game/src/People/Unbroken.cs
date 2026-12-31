using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// What a touch asks of a body can break off between two frames: it is let go of, dropped because the other is gone, cut short, or an arm that goes after
/// the other's back finds another way round. Drawn as asked, a hand was half a metre further on in the next frame. Whoever knows of the break says so
/// (<see cref="Break"/>); then the trunk and the arms go on from how they were drawn and as fast as they were going, and what is between that and what is
/// asked is given up by a spring, slower the more it is. It is told, never guessed from how far a joint went in a frame: at thirty frames a second a wave of
/// the hand goes as far in one as a broken pose does at two hundred. Without a break nothing is changed, and all of it runs by the clock and not by frames.
/// </summary>
public sealed class Unbroken
{
    // (Where the feet stand is their own affair: they are planted, and step. How high they stand and how steep, on their toes for a kiss, is not.)
    static readonly int[] Bones = [Bone.Hips, Bone.Spine, Bone.Chest, Bone.Neck, Bone.Head, Bone.ArmL, Bone.ForeL, Bone.HandL, Bone.ArmR, Bone.ForeR, Bone.HandR];
    const int LeftArm = 5, RightArm = 8;

    /// <summary>Something as it was last drawn, how fast it goes (a second), and what is left of the last break.</summary>
    struct Left
    {
        public Vector3 Went, Off, Going; public float Half; public bool New;
        public readonly bool Any => Off != Vector3.Zero || Going != Vector3.Zero;
        /// <summary>From where it was drawn, on as it went.</summary>
        public void Break(Vector3 off, float half) { Off = off; Going = Went; Half = half; New = true; }
        /// <summary>What is asked goes this fast itself (known a frame after the break): that is not to be gone twice.</summary>
        public void Asked(Vector3 goes) { if (New) Going -= goes; New = false; }
        /// <summary>This much later: a spring to nothing that does not swing past, the same however the time is cut up.</summary>
        public void Settle(float dt)
        {
            if (!Any) return;
            float w = 1.678f / Half, e = MathF.Exp(-w * dt); var j = Going + Off * w;
            Off = (Off + j * dt) * e; Going = (Going - j * (w * dt)) * e;
            if (Off.LengthSquared() < 1e-8f && Going.LengthSquared() < 1e-5f) Off = Going = Vector3.Zero;
        }
    }
    readonly Left[] _turns = new Left[Bones.Length], _soles = new Left[2], _heights = new Left[2]; Left _hips;
    readonly Quaternion[] _drawn = new Quaternion[Bones.Length], _asked = new Quaternion[Bones.Length], _solesDrawn = new Quaternion[2]; readonly float[] _heightsDrawn = new float[2]; Vector3 _hipsDrawn, _hipsAsked;
    bool _on, _stood, _all, _left, _right;

    /// <summary>What is asked from now on is not what was: ease into it. (<paramref name="side"/>: only that arm, 1 the left.)</summary>
    public void Break(int side = 0) { if (side == 0) _all = true; else if (side > 0) _left = true; else _right = true; }

    /// <summary>They are somewhere else, or come in from a save: as they are asked, at once.</summary>
    public void Forget()
    {
        _on = _stood = _all = _left = _right = false;
        Array.Clear(_turns); Array.Clear(_soles); Array.Clear(_heights); _hips = default;
    }

    /// <summary>The body it is about has been changed for another of the same person: it goes on.</summary>
    public void TakeFrom(Unbroken old)
    {
        Array.Copy(old._turns, _turns, _turns.Length); Array.Copy(old._soles, _soles, 2); Array.Copy(old._heights, _heights, 2);
        Array.Copy(old._drawn, _drawn, _drawn.Length); Array.Copy(old._asked, _asked, _asked.Length); Array.Copy(old._solesDrawn, _solesDrawn, 2); Array.Copy(old._heightsDrawn, _heightsDrawn, 2);
        (_hips, _hipsDrawn, _hipsAsked, _on, _stood, _all, _left, _right) = (old._hips, old._hipsDrawn, old._hipsAsked, old._on, old._stood, old._all, old._left, old._right);
    }

    /// <summary>The turn from one to the other, as an axis times an angle (the shorter way).</summary>
    static Vector3 Between(Quaternion from, Quaternion to)
    {
        var q = (to * from.Inverse()).Normalized(); if (q.W < 0) q = -q;
        var v = new Vector3(q.X, q.Y, q.Z); float s = v.Length(); return s < 1e-7f ? Vector3.Zero : v * (2 * MathF.Atan2(s, q.W) / s);
    }
    static Quaternion By(Vector3 turn) { float a = turn.Length(); return a < 1e-7f ? Quaternion.Identity : new Quaternion(turn / a, a); }
    static float Slow(float angle) => 0.08f + 0.075f * angle;

    /// <summary>
    /// One frame, once the pose is whole. <paramref name="watch"/>: a break may come, so how it is drawn is kept; <paramref name="stands"/>: the feet are on
    /// the ground where the pose has them (<paramref name="walks"/>: or walk).
    /// </summary>
    public void Step(Posing pose, bool watch, bool stands, bool walks, float dt)
    {
        if (dt <= 0) return;
        bool busy = _hips.Any; foreach (ref readonly var t in _turns.AsSpan()) busy |= t.Any; for (int f = 0; f < 2; f++) busy |= _soles[f].Any || _heights[f].Any;
        if (!watch && !busy && !_all) { _on = _stood = false; return; }
        bool all = _all && _on, left = _left && _on, right = _right && _on; _all = _left = _right = false;

        var hips = pose.HipsPos; if (_hips.New) _hips.Asked((hips - _hipsAsked) / dt); _hipsAsked = hips;
        if (all) { var off = _hipsDrawn - hips; _hips.Break(off, 0.09f + 0.3f * off.Length()); }
        _hips.Settle(dt); hips += _hips.Off;
        if (_on) _hips.Went = (hips - _hipsDrawn) / dt;
        _hipsDrawn = hips;

        bool feet = false;
        if (stands) pose.KeepFeet();
        // (Walking, the feet go their own quick way: only what is left of a break is still given up.)
        bool still = stands && (!walks || _soles[0].Any || _soles[1].Any || _heights[0].Any || _heights[1].Any);
        if (still) for (int f = 0; f < 2; f++)
        {
            ref var sole = ref _soles[f]; ref var high = ref _heights[f]; var asked = pose._soles[f]; float y = pose._stood[f].Y;
            if (all && _stood) { var off = Between(asked, _solesDrawn[f]); sole.Break(off, Slow(off.Length())); high.Break(new Vector3(0, _heightsDrawn[f] - y, 0), 0.08f); }
            sole.Settle(dt); high.Settle(dt);
            if (sole.Any || high.Any) { feet = true; pose._soles[f] = (By(sole.Off) * asked).Normalized(); pose._stood[f].Y = y + high.Off.Y; }
            if (_stood) { sole.Went = Between(_solesDrawn[f], pose._soles[f]) / dt; high.Went = new Vector3(0, (pose._stood[f].Y - _heightsDrawn[f]) / dt, 0); }
            _solesDrawn[f] = pose._soles[f]; _heightsDrawn[f] = pose._stood[f].Y;
        }
        else { Array.Clear(_soles); Array.Clear(_heights); }
        _stood = still;

        // (Hips that are not where the pose has them are over feet that are: the knees make up for it.)
        feet |= stands && _hips.Any; pose.HipsPos = hips;
        for (int i = 0; i < Bones.Length; i++)
        {
            ref var one = ref _turns[i]; var asked = pose.R[Bones[i]].Q; var q = asked;
            if (one.New) one.Asked(Between(_asked[i], asked) / dt); _asked[i] = asked;
            if (all || left && i is >= LeftArm and < RightArm || right && i >= RightArm) { var off = Between(asked, _drawn[i]); one.Break(off, Slow(off.Length())); }
            one.Settle(dt);
            if (one.Off != Vector3.Zero) { q = (By(one.Off) * asked).Normalized(); pose.R[Bones[i]].Q = q; feet |= i == 0 && stands; }
            if (_on) one.Went = Between(_drawn[i], q) / dt;
            _drawn[i] = q;
        }
        if (feet) pose.FeetBack();
        _on = true;
    }
}
