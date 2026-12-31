using System;
using Godot;

namespace Hearth.People;

/// <summary>
/// What a touch asks of a body can break off between two frames: it is let go of, dropped because the other is gone, cut short, or an arm that goes after
/// the other's back finds another way round. Drawn as asked, a hand was half a metre further on in the next frame. So for as long as somebody is at a
/// touch, and a moment after, the trunk and the arms are watched: where what is asked turns from one frame to the next as no joint does, the body goes on
/// from how it was drawn and as fast as it was going, and what is between the two is given up by a spring, slower the more it is. While nothing breaks,
/// nothing is changed.
/// </summary>
public sealed class Unbroken
{
    // (Where the feet stand is their own affair: they are planted, and step. How high they stand and how steep, on their toes for a kiss, is not.)
    static readonly int[] Bones = [Bone.Hips, Bone.Spine, Bone.Chest, Bone.Neck, Bone.Head, Bone.ArmL, Bone.ForeL, Bone.HandL, Bone.ArmR, Bone.ForeR, Bone.HandR];
    struct Joint { public Quaternion Asked, Drawn; public Vector3 Turned, Went, Off, Going; public float Half; }
    readonly Joint[] _joints = new Joint[Bones.Length], _soles = new Joint[2], _heights = new Joint[2]; bool _stood;
    Vector3 _asked, _drawn, _moved, _went, _off, _going; float _half;
    // (Nobody who has not been at a touch is watched; and nothing is dropped half way.)
    bool _on, _busy; float _after = float.PositiveInfinity;

    /// <summary>The body it is about has been changed for another of the same person: it goes on.</summary>
    public void TakeFrom(Unbroken old)
    {
        Array.Copy(old._joints, _joints, _joints.Length); Array.Copy(old._soles, _soles, 2); Array.Copy(old._heights, _heights, 2); _stood = old._stood;
        (_asked, _drawn, _moved, _went, _off, _going, _half, _on, _after, _busy) = (old._asked, old._drawn, old._moved, old._went, old._off, old._going, old._half, old._on, old._after, old._busy);
    }

    /// <summary>The turn from one to the other, as an axis times an angle (the shorter way).</summary>
    static Vector3 Between(Quaternion from, Quaternion to)
    {
        var q = (to * from.Inverse()).Normalized(); if (q.W < 0) q = -q;
        var v = new Vector3(q.X, q.Y, q.Z); float s = v.Length(); return s < 1e-7f ? Vector3.Zero : v * (2 * MathF.Atan2(s, q.W) / s);
    }
    static Quaternion By(Vector3 turn) { float a = turn.Length(); return a < 1e-7f ? Quaternion.Identity : new Quaternion(turn / a, a); }

    /// <summary>One frame of a spring to nothing that does not swing past.</summary>
    static void Settle(ref Vector3 off, ref Vector3 going, float half, float dt)
    {
        float w = 1.678f / half, e = MathF.Exp(-w * dt); var j = going + off * w;
        off = (off + j * dt) * e; going = (going - j * (w * dt)) * e;
        if (off.LengthSquared() < 1e-9f && going.LengthSquared() < 1e-6f) off = going = Vector3.Zero;
    }

    /// <summary>What is asked of a joint this frame, and what is left of the last break.</summary>
    static void Follow(ref Joint one, Quaternion asked, float dt, float least, bool watch = true)
    {
        var turned = Between(one.Asked, asked);
        // (A quick hand gets there by and by; a broken pose is elsewhere at once.)
        if (watch && (turned - one.Turned).Length() > least + 0.5f * one.Turned.Length())
        {
            one.Off = Between(asked, By(one.Went) * one.Drawn); one.Going = (one.Went - one.Turned) / dt; one.Half = 0.08f + 0.075f * one.Off.Length();
            one.Turned *= 0.8f;
        }
        else { one.Turned = turned; if (one.Off != Vector3.Zero || one.Going != Vector3.Zero) Settle(ref one.Off, ref one.Going, one.Half, dt); }
    }

    /// <summary>One frame, once the pose is whole. <paramref name="touching"/>: they are at a touch now; <paramref name="stands"/>: the feet stay on the ground where the pose has them (<paramref name="walks"/>: or walk); <paramref name="strikes"/>: a palm is on its way to a clap.</summary>
    public void Step(Posing pose, bool touching, bool stands, bool walks, bool strikes, float dt)
    {
        _after = touching ? 0 : _after + dt;
        if (dt <= 0 || _after > 0.5f && !_busy) { _on = false; return; }
        // (A clap and a shove are meant to be sudden.)
        float arms = strikes ? 0.24f : 0.05f;
        _busy = false; bool watch = _after <= 0.5f;
        var hips = pose.HipsPos; var at = hips;
        if (!_on) { _asked = _drawn = hips; _moved = _went = _off = _going = Vector3.Zero; }
        var moved = hips - _asked;
        if (watch && (moved - _moved).Length() > 0.006f + 0.5f * _moved.Length()) { _off = _drawn + _went - hips; _going = (_went - _moved) / dt; _half = 0.09f + 0.3f * _off.Length(); _moved *= 0.8f; }
        else { _moved = moved; if (_off != Vector3.Zero || _going != Vector3.Zero) Settle(ref _off, ref _going, _half, dt); }
        at += _off; _busy |= _off != Vector3.Zero;
        // (Walking, the feet go their own quick way: only what is left of a break is still given up.)
        bool left = false; if (_stood) for (int f = 0; f < 2; f++) left |= _soles[f].Off != Vector3.Zero || _heights[f].Off != Vector3.Zero;
        bool feet = false, still = stands && (!walks || left);
        if (stands) pose.KeepFeet();
        if (still) for (int f = 0; f < 2; f++)
        {
            ref var sole = ref _soles[f]; ref var high = ref _heights[f];
            var asked = pose._soles[f]; float y = pose._stood[f].Y;
            if (!_on || !_stood) { sole = new Joint { Asked = asked, Drawn = asked }; high = new Joint { Asked = new(0, y, 0, 0), Drawn = new(0, y, 0, 0) }; }
            Follow(ref sole, asked, dt, 0.05f, watch && !walks); 
            float up = y - high.Asked.Y;
            if (watch && !walks && MathF.Abs(up - high.Turned.Y) > 0.006f + 0.5f * MathF.Abs(high.Turned.Y)) { high.Off = new(0, high.Drawn.Y + high.Went.Y - y, 0); high.Going = new(0, (high.Went.Y - high.Turned.Y) / dt, 0); high.Half = 0.075f; high.Turned *= 0.8f; }
            else { high.Turned = new(0, up, 0); if (high.Off != Vector3.Zero || high.Going != Vector3.Zero) Settle(ref high.Off, ref high.Going, high.Half, dt); }
            float to = y + high.Off.Y; var turn = sole.Off != Vector3.Zero ? (By(sole.Off) * asked).Normalized() : asked;
            if (sole.Off != Vector3.Zero || high.Off != Vector3.Zero) { feet = _busy = true; pose._soles[f] = turn; pose._stood[f].Y = to; }
            high.Went = new(0, to - high.Drawn.Y, 0); high.Asked = new(0, y, 0, 0); high.Drawn = new(0, to, 0, 0); sole.Went = Between(sole.Drawn, turn); sole.Asked = asked; sole.Drawn = turn;
        }
        _stood = still;
        for (int i = 0; i < Bones.Length; i++)
        {
            ref var one = ref _joints[i]; var asked = pose.R[Bones[i]].Q; var q = asked;
            if (!_on) one = new Joint { Asked = asked, Drawn = asked };
            Follow(ref one, asked, dt, i > 4 ? arms : 0.05f, watch); _busy |= one.Off != Vector3.Zero;
            // (Hips that are not where the pose has them are over feet that are: the knees make up for it.)
            if (i == 0 && stands && (_off != Vector3.Zero || one.Off != Vector3.Zero)) feet = true;
            if (i == 0) pose.HipsPos = at;
            if (one.Off != Vector3.Zero) { q = (By(one.Off) * asked).Normalized(); pose.R[Bones[i]].Q = q; }
            one.Went = Between(one.Drawn, q); one.Asked = asked; one.Drawn = q;
        }
        if (feet) pose.FeetBack();
        _went = at - _drawn; _asked = hips; _drawn = at; _on = true;
    }
}
