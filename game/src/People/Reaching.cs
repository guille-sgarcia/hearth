using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;
using Num = System.Numerics.Vector3;

namespace Hearth.People;

/// <summary>Hands brought to places (<see cref="HandAim"/>) by this body's own arms, and feet kept where they stand while the body moves over them.</summary>
public sealed partial class Posing
{
    /// <summary>The top being worked at (a counter, a desk, a table), above the floor (world metres).</summary>
    public float Top = 0.9f;
    /// <summary>How much further ahead than the clips are drawn for that work is (world metres): a table they do not sit close to.</summary>
    public float Away;
    /// <summary>Where the floor is under the figure (skeleton space, body units): how it was stood last frame.</summary>
    public float FloorY;

    static Vector3 V(Num v, int side) => new(v.X * side, v.Y, v.Z);

    /// <summary>Where an aim is, in the skeleton's space.</summary>
    public Vector3 Spot(Transform3D[] g, in HandAim aim)
    {
        int s = aim.Side, arm = s > 0 ? Bone.ArmL : Bone.ArmR;
        switch (aim.Space)
        {
            case Space.Chest:
                float length = (_j[arm + 1] - _j[arm]).Length() + (_j[arm + 2] - _j[arm + 1]).Length();
                // (In front of a deep body as far as in front of a slight one.)
                float deep = MathF.Max(0, MathF.Max(_m.BellyFront, _m.ChestFront) - 0.106f) * Math.Clamp(aim.At.Z / 0.15f, 0, 1);
                return g[Bone.Chest] * (_j[arm] - _j[Bone.Chest] + V(aim.At, s) * (length / GrownArm) + new Vector3(0, 0, deep * 1.6f));
            case Space.Top: return new Vector3(aim.At.X * s, FloorY * _m.Scale + Top + aim.At.Y, aim.At.Z + Away) / _m.Scale;
            case Space.Floor: return new Vector3(aim.At.X * s / _m.Scale, FloorY + aim.At.Y / _m.Scale, aim.At.Z / _m.Scale);
            case Space.Mat: return new Vector3(aim.At.X * s, FloorY / Grown + aim.At.Y, aim.At.Z) * Grown;
            case Space.Knee: return g[s > 0 ? Bone.ShinL : Bone.ShinR].Origin + V(aim.At, s);
            case Space.Lips: return g[Bone.Head] * (Mouth - _j[Bone.Head] + V(aim.At, s));
            default: return g[s > 0 ? Bone.HandR : Bone.HandL].Origin + V(aim.At, s);
        }
    }

    /// <summary>
    /// Bending over the work is drawn for a grown person at a counter. Someone short at the same one (a child at the
    /// sink) stands up to it, or their face would be in it: the bend goes as the top nears their shoulders.
    /// </summary>
    public void StandUpTo(PoseDelta layer)
    {
        float at = 0;
        foreach (var aim in layer.Aims) if (aim.Space == Space.Top) at = MathF.Max(at, MathF.Min(1, aim.W));
        if (at <= 0) return;
        float over = (Frames()[Bone.ArmL].Origin.Y - FloorY) * _m.Scale - Top;
        float keep = Math.Clamp((over - 0.03f) / 0.25f, 0, 1);
        if (keep >= 1) return;
        for (int bone = 0; bone < layer.Rot.Length / 3; bone++)
            if (bone is (Rig.Spine or Rig.Chest or Rig.Neck or Rig.Head) && layer[bone, 0] > 0) layer[bone, 0] *= 1 - at * (1 - keep);
    }

    /// <summary>Whether what is carried keeps its hand from the act: false while the act is done with that very thing.</summary>
    public bool CarryKeeps = true;

    /// <summary>Shoulder to wrist of the body the clips' chest places are drawn for.</summary>
    public const float GrownArm = 0.47f;

    /// <summary>Bring each hand to its place in turn, a later one over an earlier.</summary>
    public void Reach(List<HandAim> aims)
    {
        for (int i = 0; i < aims.Count; i++)
        {
            var aim = aims[i];
            float w = MathF.Min(1, aim.W);
            if (w <= 1e-3f) continue;
            // (A hand with an umbrella in it, or arms with a baby, keep to that; a book being read goes where the reading has it.)
            if (Cradle || CarrySide == aim.Side && CarryKeeps) continue;
            var g = Frames();
            int s = aim.Side, arm = s > 0 ? Bone.ArmL : Bone.ArmR;
            Quaternion a = R[arm].Q, f = R[arm + 1].Q, h = R[arm + 2].Q;
            var spot = Spot(g, aim);
            // (Which way is ahead: the chest's own, the head's, or the upright body's.)
            var frame = aim.Space switch { Space.Chest => g[Bone.Chest].Basis, Space.Lips => g[Bone.Head].Basis, _ => Basis.Identity };
            var chest = g[Bone.Chest].Basis;
            Vector3 Dir(Num v) { var d = chest.Transposed() * (frame * V(v, s)); return new Vector3(d.X * s, d.Y, d.Z); }
            var at = g[Bone.Chest].AffineInverse() * spot + _j[Bone.Chest];
            // Toward full stretch the arm gives way softly, as a leg does: snapped straight it is a jolt.
            var from = at - _j[arm];
            float full = (_j[arm + 1] - _j[arm]).Length() + (_j[arm + 2] - _j[arm + 1]).Length(), ease = full * 0.06f, far = from.Length();
            if (far > full - ease) at = _j[arm] + from / far * (full - ease * MathF.Exp(-(far - full + ease) / ease));
            PlaceArm(s, new Vector3(at.X * s, at.Y, at.Z), Dir(aim.Elbow), Dir(aim.Fingers), Dir(aim.Palm));
            R[arm].Q = a.Slerp(R[arm].Q, w); R[arm + 1].Q = f.Slerp(R[arm + 1].Q, w); R[arm + 2].Q = h.Slerp(R[arm + 2].Q, w);
            if (w > 0.5f)
            {
                var shape = aim.Shape switch { Fist.Open => HandShape.Open, Fist.Flat => HandShape.Flat, Fist.Grip => HandShape.Grip, _ => HandShape.Relaxed };
                if (s > 0) ShapeL = shape; else ShapeR = shape;
            }
        }
    }

    /// <summary>
    /// Part of the way from one turn of a joint to another there are two ways round, and the shorter one changes sides where the two are half a circle
    /// apart: an arm on its way to somebody's back was on the other side of its owner in the next frame. An arm goes on by the way it began, as long as that is no detour.
    /// </summary>
    public sealed class WayRound
    {
        readonly Quaternion[] _by = new Quaternion[3]; readonly bool[] _on = new bool[3], _chosen = new bool[3];
        readonly float[] _w = new float[3]; bool _took;
        /// <summary>A hand that is there in a few frames (a clap, a push): it has no beginning to choose in, and takes the shorter way until it is a third there.</summary>
        public bool Quick;
        public void Forget() { Array.Clear(_on); _took = false; }
        /// <summary>A joint has changed sides since this was last asked.</summary>
        internal bool Took() { bool t = _took; _took = false; return t; }
        internal Quaternion Toward(int joint, Quaternion from, Quaternion to, float w)
        {
            var by = (from.Inverse() * to).Normalized();
            if (_on[joint] ? by.Dot(_by[joint]) < 0 : by.W < 0) by = -by;
            // (Within a hair of half a circle, and going over it: the way it is about to be the shorter one, taken while the hand has hardly left. Once.)
            // (Nor on the way back.)
            if (!_on[joint]) _chosen[joint] = false; else if (w >= 0.15f || w < _w[joint]) _chosen[joint] = true;
            else if (!Quick && !_chosen[joint]) { if (by.W is > 0 and < 0.1f && by.W < _by[joint].W) { by = -by; _chosen[joint] = true; } }
            // (But not the whole way round: a good deal past half a circle it is the other way after all, and the change is eased: Unbroken.)
            if (by.W < (Quick ? -0.17f * Math.Clamp((w - 0.3f) / 0.3f, 0, 1) : -0.17f)) by = -by;
            _took |= _on[joint] && by.Dot(_by[joint]) < 0;
            _by[joint] = by; _w[joint] = w; _on[joint] = true;
            var axis = new Vector3(by.X, by.Y, by.Z); float s = axis.Length();
            return s < 1e-6f ? from : (from * new Quaternion(axis / s, 2 * MathF.Atan2(s, by.W) * w)).Normalized();
        }
    }

    /// <summary>
    /// Bring a wrist to a point of the skeleton's space, <paramref name="w"/> of the way from where the pose has the arm. The
    /// fingers and the palm point in that space too; the elbow hangs by the chest's own (drawn for the left).
    /// </summary>
    public void ReachTo(int side, Vector3 wrist, Vector3 fingers, Vector3 palm, Num elbow, float w, Fist hold, WayRound? round = null)
    {
        int arm = side > 0 ? Bone.ArmL : Bone.ArmR;
        Quaternion a = R[arm].Q, f = R[arm + 1].Q, h = R[arm + 2].Q;
        var chest = Frames()[Bone.Chest];
        var back = chest.Basis.Orthonormalized().Transposed();
        Vector3 Own(Vector3 v) { var d = back * v; return new Vector3(d.X * side, d.Y, d.Z); }
        var at = chest.AffineInverse() * wrist + _j[Bone.Chest];
        var from = at - _j[arm];
        float full = (_j[arm + 1] - _j[arm]).Length() + (_j[arm + 2] - _j[arm + 1]).Length(), ease = full * 0.06f, far = from.Length();
        if (far > full - ease) at = _j[arm] + from / far * (full - ease * MathF.Exp(-(far - full + ease) / ease));
        PlaceArm(side, new Vector3(at.X * side, at.Y, at.Z), new Vector3(elbow.X, elbow.Y, elbow.Z), Own(fingers), Own(palm));
        w = MathF.Min(1, w);
        if (round is null) { R[arm].Q = a.Slerp(R[arm].Q, w); R[arm + 1].Q = f.Slerp(R[arm + 1].Q, w); R[arm + 2].Q = h.Slerp(R[arm + 2].Q, w); }
        else { R[arm].Q = round.Toward(0, a, R[arm].Q, w); R[arm + 1].Q = round.Toward(1, f, R[arm + 1].Q, w); R[arm + 2].Q = round.Toward(2, h, R[arm + 2].Q, w); }
        if (w <= 0.5f) return;
        var shape = hold switch { Fist.Open => HandShape.Open, Fist.Flat => HandShape.Flat, Fist.Grip => HandShape.Grip, _ => HandShape.Relaxed };
        if (side > 0) ShapeL = shape; else ShapeR = shape;
    }

    static readonly PoseDelta _none = new();
    internal readonly Vector3[] _stood = new Vector3[2];
    internal readonly Quaternion[] _soles = new Quaternion[2];

    /// <summary>Remember where the feet are, before the body above is moved.</summary>
    internal void KeepFeet()
    {
        var g = Frames();
        for (int i = 0; i < 2; i++)
        {
            var foot = g[i == 0 ? Bone.FootL : Bone.FootR];
            _stood[i] = foot.Origin; _soles[i] = foot.Basis.GetRotationQuaternion();
        }
    }

    /// <summary>Put them back there, each moved by its step (x, y, z) and its toes pointed by the layer's own turn of that foot.</summary>
    internal void FeetBack(PoseDelta? layer = null)
    {
        layer ??= _none;
        for (int i = 0; i < 2; i++)
        {
            int foot = i == 0 ? Bone.FootL : Bone.FootR;
            PlaceFoot(i == 0 ? 1 : -1, _stood[i] + new Vector3(layer.Step[i * 3], layer.Step[i * 3 + 1], layer.Step[i * 3 + 2]));
            var shin = Frames()[foot - 1].Basis.GetRotationQuaternion();
            R[foot].Q = (shin.Inverse() * _soles[i] * new Quaternion(Vector3.Right, layer[i == 0 ? Rig.FootL : Rig.FootR, 0])).Normalized();
        }
    }

    /// <summary>Turn a foot about the upright (radians), and tip its toes down, where it is.</summary>
    public void TurnFoot(int side, float yaw, float tip)
    {
        if (MathF.Abs(yaw) < 1e-4f && tip < 1e-4f) return;
        int foot = side > 0 ? Bone.FootL : Bone.FootR;
        var g = Frames();
        Quaternion shin = g[foot - 1].Basis.GetRotationQuaternion(), sole = g[foot].Basis.GetRotationQuaternion();
        R[foot].Q = (shin.Inverse() * new Quaternion(Vector3.Up, yaw) * sole * new Quaternion(Vector3.Right, tip)).Normalized();
    }

    /// <summary>Turn a foot as the ground under it leans (skeleton space), where it is.</summary>
    public void LeanFoot(int side, Quaternion by)
    {
        int foot = side > 0 ? Bone.FootL : Bone.FootR;
        var g = Frames();
        Quaternion shin = g[foot - 1].Basis.GetRotationQuaternion(), sole = g[foot].Basis.GetRotationQuaternion();
        R[foot].Q = (shin.Inverse() * by * sole).Normalized();
    }

    /// <summary>The layers over the pose: the body moved (<paramref name="turn"/>), the feet left standing where they were.</summary>
    public void Over(PoseDelta layer, bool stands, Action<PoseDelta> turn)
    {
        bool moves = stands && Moves(layer);
        if (moves) KeepFeet();
        turn(layer);
        if (moves) FeetBack(layer);
    }

    /// <summary>Where a thing in use is (skeleton space, sized for the world): in the fist, on the palm or set down in front.</summary>
    public Transform3D ToolAt(Tool tool)
    {
        float size = (tool.ByHeight ? _m.ShoulderY * _m.Scale / 1.41f : 1) / _m.Scale;
        var turn = new Basis(Vector3.Right, -tool.Tip * MathF.PI / 180) * new Basis(Vector3.Up, tool.Yaw * MathF.PI / 180);
        if (tool.Roll != 0) turn *= new Basis(Vector3.Back, tool.Roll * MathF.PI / 180);
        if (tool.Kept == Kept.Down)
            return new Transform3D(turn.Scaled(Vector3.One * size), new Vector3(tool.X, FloorY * _m.Scale + Top + tool.Y, tool.Z + Away) / _m.Scale);
        if (tool.Kept == Kept.Between)
        {
            Vector3 l = Palm(1), r = Palm(-1), along = (l - r).Normalized(), ahead = along.Cross(Vector3.Up).Normalized();
            return new Transform3D((new Basis(along, ahead.Cross(along), ahead) * turn).Scaled(Vector3.One * size), (l + r) / 2 + (along * tool.X + ahead.Cross(along) * tool.Y + ahead * tool.Z) / _m.Scale);
        }
        if (tool.Kept == Kept.Lap)
        {
            var g = Frames();
            Vector3 hips = (g[Bone.LegL].Origin + g[Bone.LegR].Origin) / 2, knees = (g[Bone.ShinL].Origin + g[Bone.ShinR].Origin) / 2, out_ = (g[Bone.ShinL].Origin - g[Bone.ShinR].Origin) with { Y = 0 };
            Vector3 along = (knees - hips).Normalized(), side = out_.Normalized(), up = along.Cross(side).Normalized();
            float wide = Math.Clamp((out_.Length() / 2 + _m.ThighRadius) * _m.Scale / 0.165f, 0.7f, 1.5f), deep = Math.Clamp((knees - hips).Length() * _m.Scale / 0.42f, 0.7f, 1.2f);
            return new Transform3D(new Basis(side * wide, up, along * deep).Scaled(Vector3.One / _m.Scale), hips.Lerp(knees, 0.62f) + up * (_m.ThighRadius * 1.06f));
        }
        if (tool.Kept == Kept.Feet)
        {
            var g = Frames();
            Vector3 l = g[Bone.FootL].Origin, r = g[Bone.FootR].Origin, side = (l - r) with { Y = 0 };
            float wide = Math.Clamp(side.Length() * _m.Scale / 0.21f, 0.7f, 1.7f);
            side = side.Normalized();
            return new Transform3D(new Basis(side * wide, Vector3.Up, side.Cross(Vector3.Up)).Scaled(Vector3.One / _m.Scale), ((l + r) / 2) with { Y = FloorY });
        }
        bool left = tool.Kept != Kept.Right;
        var hand = Frames()[left ? Bone.HandL : Bone.HandR];
        // (The hand at rest follows its forearm, which is out from the side: fingers, palm and thumb from there, as PlaceArm has them.)
        int fore = left ? Bone.ForeL : Bone.ForeR; float s = left ? 1 : -1;
        var fingers = (_j[fore + 1] - _j[fore]).Normalized();
        var inward = new Vector3(-s, -0.17f, 0.06f); inward = (inward - fingers * inward.Dot(fingers)).Normalized();
        var thumb = inward.Cross(fingers) * s;
        // The middle of the palm, a finger's thickness off it.
        var palm = fingers * 0.075f + inward * 0.027f;
        if (tool.Kept == Kept.Palm)
            return new Transform3D(turn.Scaled(Vector3.One * size), hand * palm + new Vector3(tool.X, tool.Y + 0.004f, tool.Z) / _m.Scale);
        // (Up the tool is out past the thumb, its front along the fingers.)
        var fist = new Basis(thumb.Cross(fingers), thumb, fingers);
        return hand * new Transform3D((fist * turn).Scaled(Vector3.One * size), palm + inward * (tool.X / _m.Scale));
    }

    /// <summary>The middle of what a fist holds (skeleton space).</summary>
    Vector3 Palm(int side)
    {
        int fore = side > 0 ? Bone.ForeL : Bone.ForeR;
        var fingers = (_j[fore + 1] - _j[fore]).Normalized();
        var inward = new Vector3(-side, -0.17f, 0.06f); inward = (inward - fingers * inward.Dot(fingers)).Normalized();
        return Frames()[side > 0 ? Bone.HandL : Bone.HandR] * (fingers * 0.075f + inward * 0.027f);
    }

    /// <summary>This body's size beside the one that places on a mat are drawn for, in the skeleton's own units.</summary>
    float Grown => _m.ShoulderY / 1.41f;

    /// <summary>How much of the body's weight is off its feet, on a seat, a bench or a bar (0..1).</summary>
    public float Borne { get; private set; }

    /// <summary>
    /// The body on what carries it (a saddle, a bench, a bar, its own hands) and the feet where they go (pedals, the floor
    /// beside the bench): after the pose and its layers, before the hands.
    /// </summary>
    public void BearUp(PoseDelta layer)
    {
        Borne = 0;
        foreach (var body in layer.Bodies)
        {
            float w = Math.Clamp(body.W, 0, 1);
            if (w <= 1e-3f) continue;
            R[Bone.Hips].Q = R[Bone.Hips].Q.Normalized().Slerp(new Quaternion(Vector3.Right, body.Pitch), w);
            float y = body.At.Y / _m.Scale + FloorY;
            var at = body.Bear switch
            {
                Bear.Seat => new Vector3(body.At.X / _m.Scale, y + _m.SitHeight, body.At.Z / _m.Scale),
                Bear.Back => new Vector3(body.At.X / _m.Scale, y + MathF.Max(0.06f, -_m.ChestBack + _j[Bone.Hips].Z), body.At.Z / _m.Scale),
                Bear.Limbs => new Vector3(body.At.X * Grown, FloorY + body.At.Y * _j[Bone.Hips].Y, body.At.Z * Grown),
                _ => new Vector3(body.At.X / _m.Scale, HipsPos.Y, body.At.Z / _m.Scale),
            };
            if (body.Bear == Bear.Hang)
            {
                float arm = (_j[Bone.ForeL] - _j[Bone.ArmL]).Length() + (_j[Bone.HandL] - _j[Bone.ForeL]).Length();
                var g = Frames();
                at.Y += FloorY + body.Bar / _m.Scale - 0.08f - body.At.Y * arm - (g[Bone.ArmL].Origin.Y + g[Bone.ArmR].Origin.Y) / 2;
            }
            HipsPos = HipsPos.Lerp(at, w);
            Borne = 1 - (1 - Borne) * (1 - w);
        }
        foreach (var aim in layer.Feet)
        {
            float w = Math.Clamp(aim.W, 0, 1);
            if (w <= 1e-3f) continue;
            int foot = aim.Side > 0 ? Bone.FootL : Bone.FootR;
            var turn = new Quaternion(Vector3.Up, 0.12f * aim.Side) * new Quaternion(Vector3.Right, aim.Pitch);
            // (The place is the ball's: the ankle is up and back from it.)
            var ball = new Vector3(0, -_j[foot].Y, MathF.Max(0.08f, (_m.Toe.Z - _j[foot].Z) * 0.68f));
            var at = new Vector3(aim.At.X * aim.Side, aim.At.Y, aim.At.Z) * (aim.Sized ? Grown : 1 / _m.Scale) + new Vector3(0, FloorY, 0);
            var g = Frames();
            var sole = g[foot].Basis.GetRotationQuaternion();
            PlaceFoot(aim.Side, g[foot].Origin.Lerp(at - turn * ball, w));
            R[foot].Q = (Frames()[foot - 1].Basis.GetRotationQuaternion().Inverse() * sole.Slerp(turn, w)).Normalized();
        }
    }

    static bool Moves(PoseDelta d)
    {
        if (d.Hx != 0 || d.Hy != 0 || d.Hz != 0 || d[Rig.Hips, 0] != 0 || d[Rig.Hips, 1] != 0 || d[Rig.Hips, 2] != 0) return true;
        foreach (var s in d.Step) if (s != 0) return true;
        return false;
    }
}
