using System;
using System.Collections.Generic;
using System.Numerics;

namespace Hearth.Anim;

/// <summary>A limb, a trunk's slice or a head to keep cloth out of: a capsule whose radius runs from one end to the other (metres).</summary>
public struct Capsule
{
    public Vector3 A, B;
    public float Ra, Rb;

    public Capsule(Vector3 a, Vector3 b, float ra, float rb) { A = a; B = b; Ra = ra; Rb = rb; }

    /// <summary>How far outside its surface a point is (negative inside), and which way is out.</summary>
    public readonly float Distance(Vector3 p, out Vector3 way, out float along)
    {
        var ab = B - A;
        float l2 = ab.LengthSquared();
        along = l2 > 1e-10f ? Math.Clamp(Vector3.Dot(p - A, ab) / l2, 0, 1) : 0;
        var d = p - (A + ab * along);
        float l = d.Length();
        way = l > 1e-7f ? d / l : Vector3.UnitY;
        return l - (Ra + (Rb - Ra) * along);
    }

    public static Capsule Lerp(in Capsule a, in Capsule b, float t) =>
        new(Vector3.Lerp(a.A, b.A, t), Vector3.Lerp(a.B, b.B, t), a.Ra + (b.Ra - a.Ra) * t, a.Rb + (b.Rb - a.Rb) * t);
}

/// <summary>
/// What a body rests on: a level top at <see cref="Top"/>, ending at a front edge (a seat) or not (a bed,
/// the ground). <see cref="Forward"/> is the level way the edge faces and <see cref="Edge"/> how far along it the edge is.
/// </summary>
public struct Ledge
{
    /// <summary>An edge this far off is none.</summary>
    public const float Endless = 1e5f;
    public bool On;
    public float Top, Edge;
    public Vector3 Forward;
}

/// <summary>
/// Cloth and hair as points tied by links (position-based dynamics), stepped at a fixed rate so it moves
/// the same at any frame rate. Each point has a target, where the body's skinning alone would carry it:
/// held points are there exactly, free ones may leave it by at most their leash, hang from the held ones,
/// and stay out of the body's capsules and off what it sits or lies on. Between steps the drawn points
/// ride their targets, so cloth never lags the body it hangs on by a step. No Godot types, no garbage.
/// </summary>
public sealed class ClothSolver
{
    /// <summary>The fixed step (seconds) and the passes over the links in each.</summary>
    public const float StepSeconds = 1 / 90f;
    /// <summary>A frame longer than this is a stall: the cloth is carried to where the body is now and settles there.</summary>
    public const float LongestFrame = 0.12f;
    /// <summary>A body moved further than this in one frame, or faster than this (m/s), was put there: the cloth goes with it.</summary>
    public const float Leap = 0.45f, LeapSpeed = 9f;
    /// <summary>
    /// A body that turned or changed its pose by more than this in one frame (metres), and faster than this (m/s), did not move so: it was put
    /// there, and its cloth is laid on it afresh. (All a body does by itself moves the cloth's place on it by 4 m/s at the most.)
    /// </summary>
    public const float Jump = 0.08f, JumpSpeed = 6f;
    /// <summary>
    /// How far the cloth may stray (<see cref="Stray"/>) before it is lost, and for how many frames: then it is laid on afresh too. Whatever
    /// sent it there, caught on the wrong side of a leg it does not come back by itself.
    /// </summary>
    public float Lost = float.PositiveInfinity;
    public const int LostFrames = 6;
    /// <summary>How much of it may be folded back (<see cref="Folded"/>), and for how many frames more than this.</summary>
    public const float FoldedMost = 0.26f;
    public const int FoldedFrames = 24;

    struct Link { public int A, B; public float Rest, Pull, Push, Wa, Wb, Cut, Ease; }

    public readonly int Count;
    /// <summary>Where the skinned pose puts each point this frame (set before <see cref="Advance"/>).</summary>
    public readonly Vector3[] Target;
    /// <summary>
    /// Where each point would be carried by what the cloth hangs from alone (the hips, the head), rigid as
    /// it is cut: what is drawn between two steps rides on it, and a body put elsewhere takes its cloth along by it.
    /// </summary>
    public readonly Vector3[] Ride;
    /// <summary>Where each point is drawn this frame.</summary>
    public readonly Vector3[] Out;
    /// <summary>The body this frame (set before <see cref="Advance"/>).</summary>
    public readonly Capsule[] Body;
    /// <summary>
    /// The last of <see cref="Body"/> are somebody else's: the legs of who stands against this body (set before <see cref="Advance"/>, with how many there
    /// are now). The cloth goes round those first and round its own body after, so that squeezed between the two it is never in its wearer.
    /// </summary>
    public int Guests { get => _guests; set => _guests = Math.Min(value, Body.Length - _own); }
    readonly int _own; int _guests, _guestsWas;
    int Caps => _own + _guests;
    public Ledge Seat;
    /// <summary>
    /// The side of the body each point belongs on: it stays at least <see cref="FenceBy"/> from a point
    /// inside the body (a leg's bone at its height) along a way out of it. A thin fast limb can pass
    /// between two points of the grid in one step; this is what it cannot pass.
    /// </summary>
    public readonly Vector3[] FenceAt, FenceOut;
    public readonly float[] FenceBy;
    /// <summary>The air around the body (m/s), and how much of it the cloth takes a second.</summary>
    public Vector3 Wind;
    public float Drag = 1.6f, Damping = 1.2f, Gravity = 9.8f, Friction = 0.35f;
    /// <summary>How much of the body's own travel the cloth is carried by rather than left behind (0 all its own inertia, 1 none).</summary>
    public float Carry = 0.35f;
    /// <summary>How far cloth stands off the body.</summary>
    public float Skin = 0.006f;
    public int Passes = 2;

    readonly Vector3[] _fenceAt, _fenceOut, _rode, _p, _was, _began, _from, _off, _offWas;
    readonly Capsule[] _bodyWas, _bodyAt, _bodyLast;
    readonly float[] _free, _leash, _hold, _air;
    readonly int[] _anchor;
    readonly float[] _reach, _reachCut, _reachEase;
    /// <summary>How far into (negative) or off each capsule each point may be: never asked to stand further off than it is cut.</summary>
    readonly float[] _stand;
    readonly uint[] _near;
    readonly bool[] _sat;
    /// <summary>For how many steps yet a point counts as pinched between the body and what it is on.</summary>
    readonly byte[] _pinched;
    readonly Vector4[] _q;
    Link[] _links = [];
    (int A, int B)[] _between = [];
    readonly List<Link> _adding = new();
    Ledge _seatWas;
    float _left;
    /// <summary>How long the body has been on what it is on (seconds).</summary>
    float _lain;
    bool _started, _fenced;
    /// <summary>For how many frames it has been lost, how often it was laid on afresh for that without staying within its limits, and how long since it was last laid on.</summary>
    int _lost, _tries;
    float _sinceLaid = 10;

    public ClothSolver(int points, int capsules, int guests = 0)
    {
        Count = points; _own = capsules; capsules += guests;
        Target = new Vector3[points]; Ride = new Vector3[points]; _rode = new Vector3[points]; Out = new Vector3[points];
        _p = new Vector3[points]; _was = new Vector3[points]; _began = new Vector3[points]; _from = new Vector3[points]; _off = new Vector3[points]; _offWas = new Vector3[points];
        _free = new float[points]; _leash = new float[points]; _hold = new float[points]; _air = new float[points];
        _anchor = new int[points]; _reach = new float[points]; _reachCut = new float[points]; _reachEase = new float[points];
        Array.Fill(_free, 1f); Array.Fill(_leash, 1f); Array.Fill(_air, 1f); Array.Fill(_anchor, -1);
        FenceAt = new Vector3[points]; FenceOut = new Vector3[points]; FenceBy = new float[points]; _fenceAt = new Vector3[points]; _fenceOut = new Vector3[points];
        Body = new Capsule[capsules]; _bodyWas = new Capsule[capsules]; _bodyAt = new Capsule[capsules]; _bodyLast = new Capsule[capsules];
        _stand = new float[points * capsules];
        _near = new uint[points];
        _sat = new bool[points]; _pinched = new byte[points];
        _q = new Vector4[points];
        Array.Fill(_stand, float.PositiveInfinity);
    }

    /// <summary>A point that goes exactly where the body carries it.</summary>
    public void Pin(int i) => _free[i] = 0;
    public bool Pinned(int i) => _free[i] == 0;
    /// <summary>How far a point may leave its target, how hard it is drawn back to it (0..1 a step), and how much air it takes.</summary>
    public void Rule(int i, float leash, float hold = 0, float air = 1) { _leash[i] = leash; _hold[i] = hold; _air[i] = air; }
    /// <summary>A point hangs from another by no more than this length of cloth, however few passes run.</summary>
    public void Hang(int i, int from, float length, float ease = 0) { _anchor[i] = from; _reach[i] = _reachCut[i] = length; _reachEase[i] = ease; }
    /// <summary>Tie two points: <paramref name="pull"/> and <paramref name="push"/> are how much of a stretch or a squeeze one pass takes out.</summary>
    /// <param name="ease">How much longer it is when the cloth is let out all the way (<see cref="Loosen"/>), as a share.</param>
    public void Tie(int a, int b, float rest, float pull = 1, float push = 1, float ease = 0) => _adding.Add(new Link { A = a, B = b, Rest = rest, Cut = rest, Pull = pull, Push = push, Ease = ease });
    float _loose;
    /// <summary>Let the cloth out by its ties' ease: 0 as it is cut, 1 all of it (a skirt tugged down over the lap).</summary>
    public void Loosen(float t)
    {
        if (t == _loose) return;
        _loose = t;
        for (int k = 0; k < _links.Length; k++) if (_links[k].Ease != 0) _links[k].Rest = _links[k].Cut * _size * (1 + _links[k].Ease * t);
        for (int i = 0; i < Count; i++) if (_reachEase[i] > 0) _reach[i] = _reachCut[i] * _size * (1 + _reachEase[i] * t);
    }
    /// <summary>Keep the middle between two tied points out of the body too (a limb is narrower than the grid is wide).</summary>
    public void Between(List<(int, int)> pairs) => _between = pairs.ToArray();

    /// <summary>
    /// Once every link is in: how the cloth lies on the body as it is cut (<see cref="Target"/> and <see cref="Body"/>
    /// at rest), so a proxy larger than the body there does not push the cloth off it.
    /// </summary>
    /// <param name="least">
    /// By point and capsule, the least it stands off all the same (null: nothing): where the pattern itself runs into a leg,
    /// which the rest pose stands apart, the cloth is held off that leg from the first frame.
    /// </param>
    public void Cut(Func<int, int, float>? least = null)
    {
        _adding.RemoveAll(k => _free[k.A] + _free[k.B] == 0);
        _links = _adding.ToArray();
        for (int k = 0; k < _links.Length; k++) { ref var l = ref _links[k]; float w = _free[l.A] + _free[l.B]; l.Wa = _free[l.A] / w; l.Wb = _free[l.B] / w; }
        _adding.Clear();
        _fenced = Array.Exists(FenceBy, f => f > 0);
        for (int i = 0; i < Count; i++)
            for (int c = 0; c < Body.Length; c++)
                _stand[i * Body.Length + c] = c >= _own ? 0.006f : MathF.Min(Skin, MathF.Max(least?.Invoke(i, c) ?? float.NegativeInfinity, Body[c].Distance(Target[i], out _, out _) - 0.001f));
    }

    float _size = 1;

    /// <summary>The person's scale: every length was given at body size.</summary>
    public void Size(float scale)
    {
        if (scale == _size) return;
        float by = scale / _size;
        _size = scale;
        for (int k = 0; k < _links.Length; k++) _links[k].Rest *= by;
        for (int i = 0; i < Count; i++) { _reach[i] *= by; _leash[i] *= by; FenceBy[i] *= by; }
        for (int i = 0; i < _stand.Length; i++) _stand[i] *= by;
        Restart();
    }

    /// <summary>Forget all motion: the next frame starts at rest on the body.</summary>
    public void Restart() => _started = false;

    /// <summary>The furthest any point's place on the body went in the last frame, but for what the body moved as a whole (metres).</summary>
    public float Bend { get; private set; }
    /// <summary>How often it was laid on the body afresh.</summary>
    public int Laid { get; private set; }

    /// <summary>
    /// Asked before a frame is worked out, with <see cref="Target"/> set: is the cloth to be laid on the body afresh, as when it was put on?
    /// So it is at first, after a jump into another pose or direction, and once it was lost.
    /// </summary>
    public bool Afresh(float dt)
    {
        if (!_started) return true;
        var moved = Vector3.Zero;
        for (int i = 0; i < Count; i++) moved += Ride[i] - _rode[i];
        moved /= Math.Max(1, Count);
        float bend = 0;
        for (int i = 0; i < Count; i++) bend = MathF.Max(bend, (Target[i] - _from[i] - moved).LengthSquared());
        Bend = bend = MathF.Sqrt(bend);
        if (bend > (dt > 0 ? MathF.Max(Jump, JumpSpeed * MathF.Min(dt, 0.05f)) : 0.25f)) _started = false;
        return !_started;
    }

    /// <summary>One frame: <paramref name="dt"/> seconds in which the body went from where it was to <see cref="Target"/> and <see cref="Body"/>.</summary>
    public void Advance(float dt)
    {
        _sinceLaid += dt;
        // (Who was not there a frame ago did not come in from anywhere.)
        for (int c = _own + _guestsWas; c < Caps; c++) _bodyWas[c] = _bodyLast[c] = Body[c];
        _guestsWas = _guests;
        if (Afresh(dt))
        {
            _started = true;
            _left = 0;
            _lain = 10;
            Array.Copy(Target, _p, Count); Array.Copy(Target, _was, Count); Array.Copy(Target, _from, Count); Array.Copy(Ride, _rode, Count); Array.Copy(FenceAt, _fenceAt, Count); Array.Copy(FenceOut, _fenceOut, Count);
            Array.Copy(Body, _bodyWas, Body.Length); Array.Copy(Body, _bodyLast, Body.Length);
            for (int i = 0; i < Count; i++) _off[i] = _offWas[i] = Target[i] - Ride[i];
            _seatWas = Seat;
            // (Jump upon jump, at the clock's highest speed, only the first is settled all the way.)
            Settle(_sinceLaid < 0.25f ? 12 : 80);
            _sinceLaid = 0;
            Laid++;
            Draw(1);
            return;
        }
        if (dt <= 0) { Draw(1); Keep(); return; }
        _lain = Seat.On && _seatWas.On ? _lain + dt : 0;
        var moved = Vector3.Zero;
        for (int i = 0; i < Count; i++) moved += Ride[i] - _rode[i];
        moved /= Math.Max(1, Count);
        float far = moved.Length();
        if (dt > LongestFrame || far > Leap || (far > 0.05f && far / dt > LeapSpeed))
        {
            for (int i = 0; i < Count; i++) { _p[i] = Ride[i] + _off[i]; _was[i] = _p[i]; }
            _seatWas = Seat;
            Array.Copy(Body, _bodyLast, Body.Length);
            _left = 0;
            Settle(16);
            Draw(1);
            Keep();
            return;
        }
        float start = _left;
        _left += dt;
        int steps = (int)(_left / StepSeconds + 1e-4f);
        for (int s = 1; s <= steps; s++)
        {
            float at = Math.Clamp((s * StepSeconds - start) / dt, 0, 1);
            Step(at, moved * (Carry * StepSeconds / dt));
        }
        _left = MathF.Max(0, _left - steps * StepSeconds);
        Draw(_left / StepSeconds);
        Keep();
        if (Lost > 1) return;
        // (Folded back it may be for a moment, a knee under it on a stair: that long it has to stay so.)
        bool strays = Stray > Lost;
        if (!strays && Folded <= FoldedMost) { _lost = _tries = 0; return; }
        // (Lost again at once, what sends it off is still there: it is tried again after twice as long each time, not every few frames.)
        if ((_lost += strays ? FoldedFrames / LostFrames : 1) < FoldedFrames << Math.Min(_tries, 5)) return;
        _lost = 0; _tries++;
        Restart();
    }

    void Keep()
    {
        Array.Copy(Target, _from, Count); Array.Copy(Ride, _rode, Count); Array.Copy(FenceAt, _fenceAt, Count); Array.Copy(FenceOut, _fenceOut, Count);
        Array.Copy(Body, _bodyWas, Body.Length);
        _seatWas = Seat;
    }

    /// <summary>Come to rest on the body as it stands.</summary>
    void Settle(int steps)
    {
        Array.Copy(Target, _from, Count); Array.Copy(Ride, _rode, Count); Array.Copy(FenceAt, _fenceAt, Count); Array.Copy(FenceOut, _fenceOut, Count);
        Array.Copy(Body, _bodyWas, Body.Length);
        for (int s = 0; s < steps; s++)
        {
            Step(1, Vector3.Zero);
            // (Falling, not flying: most of the speed is let go at every step.)
            for (int i = 0; i < Count; i++) _was[i] = Vector3.Lerp(_was[i], _p[i], 0.3f);
        }
        for (int i = 0; i < Count; i++) { _was[i] = _p[i]; _offWas[i] = _off[i]; }
    }

    void Step(float at, Vector3 carried)
    {
        const float h = StepSeconds;
        int caps = Caps;
        for (int c = 0; c < caps; c++) _bodyAt[c] = Capsule.Lerp(_bodyWas[c], Body[c], at);
        var seat = Seat;
        if (Seat.On && _seatWas.On)
        {
            seat.Top = _seatWas.Top + (Seat.Top - _seatWas.Top) * at;
            seat.Edge = _seatWas.Edge + (Seat.Edge - _seatWas.Edge) * at;
        }
        float keep = 1 - Damping * h;
        var fall = new Vector3(0, -Gravity * h * h, 0);
        for (int i = 0; i < Count; i++)
        {
            var target = Vector3.Lerp(_from[i], Target[i], at);
            var p = _p[i];
            _began[i] = p + carried;
            if (_free[i] == 0) { _was[i] = p; _p[i] = target; continue; }
            var move = p - _was[i];
            float drag = Drag * _air[i] * h;
            var next = p + move * keep + fall + (Wind * h - move) * drag + carried;
            if (_hold[i] > 0) next += (target - next) * _hold[i];
            _was[i] = p + carried;
            _p[i] = next;
        }
        Near(_bodyAt, _p);
        for (int pass = 0; pass < Passes; pass++)
        {
            Links();
            Hanging();
            if (_fenced) for (int i = 0; i < Count; i++)
            {
                if (_free[i] == 0 || FenceBy[i] <= 0) continue;
                var way = Vector3.Lerp(_fenceOut[i], FenceOut[i], at);
                float d = Vector3.Dot(_p[i] - Vector3.Lerp(_fenceAt[i], FenceAt[i], at), way) - FenceBy[i];
                if (d < 0) _p[i] -= way * d;
            }
            if (pass == Passes - 1) Collide(_bodyAt, seat, _p, true, true);
        }
        // (Pinched between the seat and a sitter who stays, a point could go to and fro between the two for ever: it creeps to rest.)
        float creep = _lain <= 0 ? 1 : MathF.Max(0.0008f, 0.02f - _lain * 0.02f);
        for (int i = 0; i < Count; i++)
        {
            var target = Vector3.Lerp(_from[i], Target[i], at);
            if (_sat[i] && _pinched[i] > 0)
            {
                _pinched[i]--;
                var went = _p[i] - _began[i];
                float far = went.Length();
                if (far > creep) _p[i] = _began[i] + went * (creep / far);
            }
            if (_free[i] != 0)
            {
                var o = _p[i] - target;
                float l = o.Length();
                if (l > _leash[i]) _p[i] = target + o * (_leash[i] / l);
            }
            _offWas[i] = _off[i];
            _off[i] = _p[i] - Vector3.Lerp(_rode[i], Ride[i], at);
        }
        Array.Copy(_bodyAt, _bodyLast, caps);
    }

    /// <summary>
    /// One pass over the ties. The points are taken as four floats each for it (whole registers in and out): this is the
    /// solver's busiest loop. A tie that only pushes, or only pulls, is passed over without its length being worked out.
    /// </summary>
    void Links()
    {
        var q = _q.AsSpan(0, Count);
        for (int i = 0; i < q.Length; i++) q[i] = new Vector4(_p[i], 0);
        foreach (ref readonly var k in _links.AsSpan())
        {
            ref var pa = ref q[k.A];
            ref var pb = ref q[k.B];
            var d = pb - pa;
            float l2 = Vector4.Dot(d, d), rest = k.Rest;
            float give = l2 > rest * rest ? k.Pull : k.Push;
            if (give == 0 || l2 < 1e-14f) continue;
            float l = MathF.Sqrt(l2);
            d *= (l - rest) * give / l;
            pa += d * k.Wa;
            pb -= d * k.Wb;
        }
        for (int i = 0; i < q.Length; i++) { ref var v = ref q[i]; _p[i] = new Vector3(v.X, v.Y, v.Z); }
    }

    void Hanging()
    {
        for (int i = 0; i < Count; i++)
        {
            int a = _anchor[i];
            if (a < 0) continue;
            var d = _p[i] - _p[a];
            float l2 = d.LengthSquared(), r = _reach[i];
            if (l2 > r * r) _p[i] = _p[a] + d * (r / MathF.Sqrt(l2));
        }
    }

    /// <summary>
    /// Which capsules each point is close enough to touch within this step (one bit each): most are the
    /// other leg or the far end of this one, and are not looked at again.
    /// </summary>
    void Near(Capsule[] body, Vector3[] p)
    {
        int caps = Caps;
        Array.Clear(_near);
        for (int c = 0; c < caps; c++)
        {
            ref readonly var k = ref body[c];
            var ab = k.B - k.A;
            float inv = 1 / MathF.Max(1e-9f, ab.LengthSquared()), reach = MathF.Max(k.Ra, k.Rb) + Skin * _size + 0.05f;
            reach *= reach;
            uint bit = 1u << c;
            for (int i = 0; i < p.Length; i++)
            {
                var at = p[i] - k.A;
                float t = Math.Clamp(Vector3.Dot(at, ab) * inv, 0, 1);
                if ((at - ab * t).LengthSquared() < reach) _near[i] |= bit;
            }
        }
    }

    /// <summary>Out of the seat, then out of the body (which wins where the two press together).</summary>
    void Collide(Capsule[] body, in Ledge seat, Vector3[] p, bool rub, bool middles)
    {
        Array.Clear(_sat);
        bool endless = seat.Edge >= Ledge.Endless;
        float over = MathF.Max(0, _lain - 0.7f) * 0.3f;
        if (seat.On)
            for (int i = 0; i < p.Length; i++)
            {
                if (_free[i] == 0) continue;
                // (On a bed, not at first pushed above where the body's own pose has it: someone lying down starts standing through it.)
                float down = (endless ? MathF.Min(seat.Top, Target[i].Y + over) : seat.Top) + 0.004f - p[i].Y;
                if (down <= -0.03f) continue;
                float inside = seat.Edge - Vector3.Dot(p[i], seat.Forward);
                if (inside <= 0) continue;
                // (Just over it too: the body would press it in, and the seat throw it out again.)
                _sat[i] = true;
                if (down <= 0) continue;
                // (Well under a seat they have settled on, it is held there by them: it lies still.)
                if (rub && down > 0.02f && _lain > 0.7f) _pinched[i] = 120;
                if (down <= inside || down < 0.05f)
                {
                    // (Eased up where it starts well under the top: a seat slides in under cloth, it does not throw it.)
                    p[i].Y += rub ? MathF.Min(down, 0.02f) : 0;
                    if (rub) { var slid = p[i] - _was[i]; slid.Y = 0; _was[i] += slid * 0.5f; }
                }
                else p[i] += seat.Forward * inside;
            }
        int caps = Body.Length;
        for (int i = 0; i < p.Length; i++)
        {
            if (_free[i] == 0 || _near[i] == 0) continue;
            var at = p[i];
            int o = i * caps;
            for (uint own = _near[i] & (1u << _own) - 1, bits = _near[i] & ~own; bits != 0 || own != 0; bits &= bits - 1)
            {
                if (bits == 0) (bits, own) = (own, 0);
                int c = System.Numerics.BitOperations.TrailingZeroCount(bits);
                float d = body[c].Distance(at, out var way, out float along) - _stand[o + c];
                if (d >= 0) continue;
                if (_sat[i] && way.Y < 0)
                {
                    // Sat on: the seat has it, and the body may not press it down into that (the two would throw it to and fro).
                    // It is let out sideways from under a round edge, and lies still between the two in the middle.
                    if (rub) _pinched[i] = 120;
                    float level = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
                    if (level > 0.6f) at -= new Vector3(way.X, 0, way.Z) * (d / (level * level));
                    if (rub) _was[i] = Vector3.Lerp(_was[i], at, 0.5f);
                    continue;
                }
                at -= way * d;
                if (!rub) continue;
                // Rubbing: what the cloth slides over the limb is slowed, against the limb's own move.
                var limb = Vector3.Lerp(body[c].A - _bodyLast[c].A, body[c].B - _bodyLast[c].B, along);
                var slid = at - _was[i] - limb;
                slid -= way * Vector3.Dot(slid, way);
                _was[i] += slid * Friction;
            }
            p[i] = at;
        }
        if (!middles) return;
        foreach (var (a, b) in _between)
        {
            uint bits = _near[a] | _near[b];
            if (bits == 0) continue;
            float wa = _free[a], wb = _free[b], w = wa + wb;
            if (w == 0) continue;
            var mid = (p[a] + p[b]) * 0.5f;
            var was = mid;
            uint mine = bits & (1u << _own) - 1; bits &= ~mine;
            for (; bits != 0 || mine != 0; bits &= bits - 1)
            {
                if (bits == 0) (bits, mine) = (mine, 0);
                int c = System.Numerics.BitOperations.TrailingZeroCount(bits);
                float d = body[c].Distance(mid, out var way, out _) - MathF.Min(_stand[a * caps + c], _stand[b * caps + c]);
                if (d >= 0) continue;
                mid -= way * d;
            }
            var push = mid - was;
            if (push == Vector3.Zero) continue;
            push *= 2 / w;
            p[a] += push * wa * 0.5f * w; p[b] += push * wb * 0.5f * w;
            // (On a seat this gives no speed: a hem's corner would be thrown out and drawn in again for ever.)
            if (rub && _sat[a]) _was[a] = Vector3.Lerp(_was[a], p[a], 0.9f);
            if (rub && _sat[b]) _was[b] = Vector3.Lerp(_was[b], p[b], 0.9f);
        }
        if (_guests == 0) return;
        // (Somebody stands against it: what their legs pushed in between two points is not left in its own wearer.)
        for (int i = 0; i < p.Length; i++)
        {
            if (_free[i] == 0) continue;
            for (uint bits = _near[i] & (1u << _own) - 1; bits != 0; bits &= bits - 1)
            {
                int c = System.Numerics.BitOperations.TrailingZeroCount(bits);
                float d = body[c].Distance(p[i], out var way, out _) - _stand[i * caps + c];
                if (d < 0 && !(_sat[i] && way.Y < 0)) p[i] -= way * d;
            }
        }
    }

    /// <summary>The points as drawn: each riding on this frame's body, between the last two steps.</summary>
    void Draw(float at)
    {
        for (int i = 0; i < Count; i++) Out[i] = _free[i] == 0 ? Target[i] : Ride[i] + Vector3.Lerp(_offWas[i], _off[i], at);
        Near(Body, Out);
        Collide(Body, Seat, Out, false, true);
        // Under the sitter the body may hold cloth well down in the seat: it is not drawn lower than the top of the seat (a chair has little under that, and it hung out below).
        if (Seat.On && Seat.Edge < Ledge.Endless)
            for (int i = 0; i < Count; i++)
            {
                if (!_sat[i] || _free[i] == 0) continue;
                // (Less and less toward the edge: what hangs over that is left hanging.)
                float inside = Seat.Edge - Vector3.Dot(Out[i], Seat.Forward);
                Out[i].Y = MathF.Max(Out[i].Y, Seat.Top - 0.006f - 8 * MathF.Max(0, 0.06f - inside));
            }
    }

    /// <summary>
    /// How far the cloth is from where the body's skinning alone has it, over all its free points, as a share of what each may leave it by.
    /// Hanging, blown about or drawn over a lap it stays under a third; rolled up round the hips it is not.
    /// </summary>
    public float Stray
    {
        get
        {
            float sum = 0; int free = 0;
            for (int i = 0; i < Count; i++) if (_free[i] != 0) { sum += Vector3.Distance(Out[i], Target[i]) / _leash[i]; free++; }
            return free == 0 ? 0 : sum / free;
        }
    }

    /// <summary>
    /// How much of the cloth is folded back: the share of its hanging points, the far ones counting most, that lie from where they hang another way than the
    /// body's skinning alone has them (more than about sixty degrees). A skirt hitched up in tiers strays no further than a wind takes it, but is this.
    /// </summary>
    public float Folded
    {
        get
        {
            float back = 0, all = 0;
            for (int i = 0; i < Count; i++)
            {
                int a = _anchor[i]; if (a < 0) continue;
                var is_ = Out[i] - Out[a]; var due = Target[i] - Target[a];
                all += _reachCut[i]; if (Vector3.Dot(is_, due) < 0.45f * due.LengthSquared()) back += _reachCut[i];
            }
            return all <= 0 ? 0 : back / all;
        }
    }

    /// <summary>How far each link is from its length, as a share of it: the most stretched.</summary>
    public float MostStretch(bool tiesOnly = true)
    {
        float most = 0;
        foreach (var k in _links) if (!tiesOnly || k.Pull >= 0.99f) most = MathF.Max(most, Vector3.Distance(Out[k.A], Out[k.B]) / k.Rest - 1);
        return most;
    }

    /// <summary>The deepest any free point is drawn inside the body, past where it is cut to lie. (Not what is sat on: the seat has that.)</summary>
    public float DeepestInside()
    {
        float most = 0;
        for (int i = 0; i < Count; i++)
            if (_free[i] != 0 && !_sat[i])
                for (int c = 0; c < _own; c++) most = MathF.Max(most, _stand[i * Body.Length + c] - Body[c].Distance(Out[i], out _, out _));
        return most;
    }
}
