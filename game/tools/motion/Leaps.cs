using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.People;

namespace Hearth.MotionTool;

/// <summary>
/// Bodies put somewhere else or into another pose between two frames, as when a save is loaded, a sit is skipped, the clock runs
/// fast or someone comes back into view: does what hangs on them (skirts, dresses, hair, cords) come along?
/// </summary>
public sealed class Leaps
{
    /// <summary>The frame of the jump, and how many follow.</summary>
    public const int At = 60, After = 90;

    /// <summary>Told once a frame what to do; the time step, and whether the person is near the eye at that frame.</summary>
    public sealed record Case(string Name, Action<Puppet, int> Drive, float Dt = 1 / 60f, Func<int, float>? Near = null, float Seat = 0.46f);

    static void Turned(Puppet p, float yaw) => p.Space = new Transform3D(new Basis(Vector3.Up, yaw), Vector3.Zero);
    static void Sit(Puppet p, float seconds = 0) => p.SetPose(PoseKind.Sit, seconds);
    static void Stand(Puppet p, int f) { if (f == 0) { p.Space = Transform3D.Identity; p.SetPose(PoseKind.Idle, 0); } }

    /// <summary>Along the sides of a square of four metres.</summary>
    static void Round(Puppet p, float s)
    {
        int leg = (int)(s / 4) % 4; float u = s % 4;
        p.MoveTo(leg is 0 ? u : leg is 1 ? 4 : leg is 2 ? 4 - u : 0, leg is 1 ? u : leg is 2 ? 4 : leg is 3 ? 4 - u : 0, MathF.PI / 2 - leg * MathF.PI / 2);
    }

    public static readonly Case[] All =
    [
        new("stand-to-sit", (p, f) => { Stand(p, f); p.MoveTo(0, 0, 0); if (f == At) Sit(p); }),
        new("sit-to-stand", (p, f) => { if (f == 0) Sit(p); p.MoveTo(0, 0, 0); if (f == At) p.SetPose(PoseKind.Idle, 0); }),
        new("table-to-sofa", (p, f) => { if (f == 0) Sit(p); if (f < At) p.MoveTo(0, 0, 0); else p.MoveTo(2.4f, 1.8f, 2.6f); }),
        new("stand-to-far-sofa", (p, f) => { Stand(p, f); if (f < At) p.MoveTo(0, 0, 0); else p.MoveTo(3, -2, -2f); if (f == At) Sit(p); }),
        new("five-metres", (p, f) => { Stand(p, f); p.MoveTo(f < At ? 0 : 5, 0, 0); }),
        new("five-metres-walking", (p, f) => { Stand(p, f); p.MoveTo(f < At ? 0 : 5, f / 60f * 1.65f, 0); }),
        new("half-turn", (p, f) => { Stand(p, f); p.MoveTo(0, 0, 0); Turned(p, f < At ? 0 : MathF.PI); }),
        new("half-turn-seated", (p, f) => { if (f == 0) Sit(p); p.MoveTo(0, 0, 0); Turned(p, f < At ? 0 : MathF.PI); }),
        new("loaded-seated", (p, f) => { if (f == 0) Sit(p); p.MoveTo(3, 2, 1.2f); }),
        new("loaded-sitting-down", (p, f) => { if (f == 0) { p.SetPose(PoseKind.Idle, 0); } if (f == 1) Sit(p, 0.5f); p.MoveTo(3, 2, 1.2f); }),
        new("back-in-view-seated", (p, f) => { Stand(p, f); p.MoveTo(0, 0, 0); if (f == At) Sit(p); }, Near: f => f < 20 ? 1 : f < At + 4 ? 0 : Math.Clamp((f - At - 4) / 20f, 0, 1)),
        new("slow-frames-sit", (p, f) => { Stand(p, f); if (f < At) p.MoveTo(0, 0, 0); else p.MoveTo(1.5f, 0, 1.8f); if (f == At) Sit(p); }, 0.095f),
        new("very-slow-frames-sit", (p, f) => { Stand(p, f); p.MoveTo(0, 0, 0); if (f == At) Sit(p); }, 0.2f),
        new("fastest-on-and-on", (p, f) => { Stand(p, f); Round(p, f / 60f * 13.2f); }),
        new("fast-on-and-on", (p, f) => { Stand(p, f); Round(p, f / 60f * 5f); }),
        // (Eight times the pace: a walk of thirteen metres a second round corners, then down on a seat at once.)
        new("fastest", (p, f) => { Stand(p, f); if (f < At) Round(p, f / 60f * 13.2f); else p.MoveTo(1, 1, 2); if (f == At) Sit(p); }),
    ];

    /// <summary>What the cloth did after the jump, in one case.</summary>
    public struct Result
    {
        /// <summary>How far (metres) the cloth's points are from those of the same body newly dressed, on average: the frame of the jump, five frames on and at the end.</summary>
        public float First, Fifth, Last;
        /// <summary>The most any tie is stretched (a share) from the fifth frame on, and the furthest a point is from where the skin alone has it, as a share of its leash.</summary>
        public float Stretch, Stray, Folded;
        /// <summary>Thigh bared at the end (cm², <see cref="Bared"/>).</summary>
        public double Bare, BareFresh;
    }

    /// <param name="swing">Which of the swings on the body.</param>
    public static Result Run(Func<Mannequin> dress, Case c, Func<Mannequin, ClothSolver> swing, bool bare = false, Action<int, Mannequin>? seen = null)
    {
        Mannequin a = dress(), b = dress();
        var r = new Result();
        for (int f = 0; f <= At + After; f++)
        {
            foreach (var m in new[] { a, b })
            {
                m.Puppet.SeatHeight = c.Seat; m.Puppet.Ground = (_, _) => 0;
                c.Drive(m.Puppet, f);
                m.Puppet.Step(c.Dt);
                if (m == b && f == At) foreach (var s in m.Swings) s.Restart();
                m.Sway(c.Dt, new Vector3(0.6f, 0, 0.3f), c.Near?.Invoke(f) ?? 1);
            }
            seen?.Invoke(f, a);
            if (f < At) continue;
            var x = swing(a); var y = swing(b);
            float d = 0; int free = 0;
            for (int i = 0; i < x.Count; i++) if (!x.Pinned(i)) { d += (x.Out[i] - y.Out[i]).Length(); free++; }
            d /= Math.Max(1, free);
            if (f == At) r.First = d;
            if (f == At + 5) r.Fifth = d;
            r.Last = d;
            if (f >= At + 5 && (c.Near?.Invoke(f) ?? 1) > 0) { r.Stretch = MathF.Max(r.Stretch, x.MostStretch()); r.Stray = MathF.Max(r.Stray, x.Stray); r.Folded = MathF.Max(r.Folded, x.Folded); }
        }
        if (bare) { r.Bare = Bared.Now(a); r.BareFresh = Bared.Now(b); }
        return r;
    }

    public static ClothSolver Skirt(Mannequin m) => m.Swings.OfType<SkirtCloth>().Single().Solver;
    public static ClothSolver Hair(Mannequin m) => m.Swings.OfType<HairStrings>().Single().Solver;
    public static ClothSolver Cords(Mannequin m) => m.Swings.OfType<Dangles>().Single().Solver;
}
