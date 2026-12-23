using System;
using System.Collections.Generic;
using Godot;
using Hearth.Anim;

namespace Hearth.People;

/// <summary>
/// Loose ends of a top in motion: a hoodie's two cords, the two front edges of an open cardigan. Each is a string of
/// points hung from a bone of the trunk (<see cref="ClothSolver"/>), kept out of the body, and each link of it is a
/// bone turned from its joint toward the next. They come before a skirt's grid in the figure's bone order, side by side:
/// the left string's links from the top down, then the right's.
/// </summary>
public sealed class Dangles : Swing
{
    public const int Strings = 2, Links = 3, Bones = Strings * Links;
    /// <summary>Whether this top has any.</summary>
    public static bool On(string style) => style is "hoodie" or "cardigan";

    readonly int _first, _held;
    readonly Vector3[] _rest, _joints;
    readonly ClothSolver _line;
    readonly BodyShell _shell;
    readonly Transform3D[] _world = new Transform3D[Bone.Count];

    /// <param name="first">The first of the bones it adds.</param>
    /// <param name="held">The bone of the body it hangs from.</param>
    /// <param name="points">Each string's joints and its end at rest (body metres), from the top down, the left string first.</param>
    /// <param name="leash">How far an end may go from where the body alone would carry it, as a share of the string.</param>
    /// <param name="hold">How strongly it is drawn back there (a share a step).</param>
    public Dangles(ShapedPerson person, int first, int held, BodyShell shell, Vector3[] points, float leash, float hold)
    {
        _first = first; _held = held; _shell = shell; _rest = points; _joints = person.Plan.Joints;
        _line = new ClothSolver(points.Length, shell.Count) { Skin = 0.01f, Carry = 0.5f, Drag = 1.5f, Damping = 3, Friction = 0.15f, Passes = 3 };
        for (int s = 0; s < Strings; s++)
        {
            int top = s * (Links + 1);
            float hang = 0;
            _line.Pin(top);
            for (int l = 1; l <= Links; l++)
            {
                int i = top + l;
                float length = (points[i] - points[i - 1]).Length();
                hang += length;
                _line.Tie(i - 1, i, length);
                if (l > 1) _line.Tie(i - 2, i, (points[i] - points[i - 2]).Length(), 0, 0.3f);
                _line.Hang(i, top, hang);
                _line.Rule(i, leash * hang, hold);
            }
        }
        for (int b = 0; b < Bone.Count; b++) _world[b] = new Transform3D(Basis.Identity, _joints[b]);
        _shell.Pose(_line.Body, _world, 1);
        for (int i = 0; i < points.Length; i++) _line.Target[i] = _line.Ride[i] = BodyShell.Num(points[i]);
        _line.Cut();
    }

    public ClothSolver Solver => _line;

    /// <summary>The bones to add, in order.</summary>
    public IEnumerable<ExtraBone> Added(string name)
    {
        for (int s = 0; s < Strings; s++)
            for (int l = 0; l < Links; l++)
                yield return new ExtraBone($"{name}{s}_{l}", l == 0 ? _held : _first + s * Links + l - 1, _rest[s * (Links + 1) + l]);
    }

    /// <summary>
    /// Hand <paramref name="share"/> of a point's weight, given the body's own, to the string on its side, by its height along it.
    /// (Four bones a point: the body's two strongest and two links.)
    /// </summary>
    public void Join(float x, float y, float share, int[] bones, float[] weights, int o)
    {
        if (share <= 0) return;
        for (int k = 0; k < 2; k++)
            for (int j = k + 1; j < 4; j++)
                if (weights[o + j] > weights[o + k]) { (weights[o + j], weights[o + k]) = (weights[o + k], weights[o + j]); (bones[o + j], bones[o + k]) = (bones[o + k], bones[o + j]); }
        float sum = MathF.Max(1e-6f, weights[o] + weights[o + 1]);
        weights[o] *= (1 - share) / sum; weights[o + 1] *= (1 - share) / sum;
        int s = x >= 0 ? 0 : 1, top = s * (Links + 1);
        float along = Math.Clamp((_rest[top].Y - y) / (_rest[top].Y - _rest[top + Links].Y), 0, 1) * Links - 0.5f;
        int l = Math.Clamp((int)MathF.Floor(along), 0, Links - 2);
        float u = Math.Clamp(along - l, 0, 1);
        bones[o + 2] = _first + s * Links + l; weights[o + 2] = share * (1 - u);
        bones[o + 3] = _first + s * Links + l + 1; weights[o + 3] = share * u;
    }

    public override void Restart() => _line.Restart();

    public override void Tick(float dt, ExtraPose pose, in Around at)
    {
        for (int b = 0; b < Bone.Count; b++) _world[b] = at.World * pose.Global(b);
        for (int i = 0; i < _rest.Length; i++) _line.Target[i] = _line.Ride[i] = BodyShell.Num(_world[_held] * (_rest[i] - _joints[_held]));
        if (at.Near > 0)
        {
            _shell.Pose(_line.Body, _world, at.Scale);
            _line.Size(at.Scale);
            _line.Seat = at.Seat;
            _line.Wind = BodyShell.Num(at.Wind);
            _line.Advance(dt);
        }
        else _line.Restart();
        // Each link turned from its own joint toward the next point, in its parent's frame.
        var back = pose.Global(_held).Basis.Inverse() * at.World.Basis.Inverse();
        for (int s = 0; s < Strings; s++)
        {
            var turned = Quaternion.Identity;
            for (int l = 0; l < Links; l++)
            {
                int i = s * (Links + 1) + l;
                var from = System.Numerics.Vector3.Lerp(_line.Target[i], _line.Out[i], at.Near);
                var to = System.Numerics.Vector3.Lerp(_line.Target[i + 1], _line.Out[i + 1], at.Near);
                var way = back * new Vector3(to.X - from.X, to.Y - from.Y, to.Z - from.Z);
                var full = way.LengthSquared() > 1e-10f ? new Quaternion((_rest[i + 1] - _rest[i]).Normalized(), way.Normalized()) : turned;
                pose.Turn(_first + s * Links + l, turned.Inverse() * full);
                turned = full;
            }
        }
    }
}
