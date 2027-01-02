using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Anim;
using Hearth.People;

namespace Hearth.MotionTool;

/// <summary>Whether a body doing something touches what it does it with, and stands still where it stands.</summary>
public static class Contact
{
    /// <summary>The furthest a hand is from the place its loop has it, once settled (metres), and which and when.</summary>
    public static (float Far, string Where) Worst(FigureParts parts, MotionScript script, Action<Posing>? set = null)
    {
        var m = new Mannequin(parts); var p = m.Puppet; set?.Invoke(p.Posing);
        var d = new PoseDelta();
        (float, string) worst = (0, "");
        for (int f = 0; f < (int)(script.Seconds * 60); f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            if (f < 90) continue;
            d.Clear(); p.Anim.Shots.Sample(d);
            foreach (var aim in d.Aims)
            {
                if (aim.W < 0.99f) continue;
                var g = p.Posing.Frames();
                float off = (g[aim.Side > 0 ? Bone.HandL : Bone.HandR].Origin - p.Posing.Spot(g, aim)).Length() * p.Plan.Marks.Scale;
                if (off > worst.Item1) worst = (off, $"{(aim.Side > 0 ? "left" : "right")} at {f / 60f:0.00} s");
            }
        }
        return worst;
    }

    /// <summary>How far each hand is from each stop of a loop at the very moment the loop has it there (metres; the worst of the rounds after the first).</summary>
    public static IEnumerable<(int Side, float T, float Off)> Stops(FigureParts parts, MotionScript script, string move)
    {
        var m = new Mannequin(parts); var p = m.Puppet; var d = new PoseDelta();
        var clip = ActClips.For(move.Replace(", new", ""), move.EndsWith(", new") ? 0 : 1);
        var worst = clip.Hands.Select(h => new float[h.Stops.Length]).ToArray();
        float was = 0;
        for (int f = 0; f < (int)(script.Seconds * 60); f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            float now = p.Anim.Acts.Round;
            if (f > (clip.Stays ? 42 : 90))
            {
                d.Clear(); p.Anim.Shots.Sample(d); var g = p.Posing.Frames();
                for (int h = 0; h < clip.Hands.Count; h++) for (int s = 0; s < worst[h].Length; s++)
                {
                    float t = clip.Hands[h].Stops[s].T;
                    if (was <= now ? t < was || t >= now : t < was && t >= now) continue;
                    foreach (var aim in d.Aims)
                        if (aim.Side == clip.Hands[h].Side && aim.W > 0.99f)
                            worst[h][s] = MathF.Max(worst[h][s], (g[aim.Side > 0 ? Bone.HandL : Bone.HandR].Origin - p.Posing.Spot(g, aim)).Length() * p.Plan.Marks.Scale);
                }
            }
            was = now;
        }
        for (int h = 0; h < clip.Hands.Count; h++) for (int s = 0; s < worst[h].Length; s++) yield return (clip.Hands[h].Side, clip.Hands[h].Stops[s].T, worst[h][s]);
    }

    /// <summary>The working end of a thing held in the fist (its own space).</summary>
    public static readonly System.Collections.Generic.Dictionary<string, Vector3> End = new()
    {
        ["spoon"] = new(0, -0.2f, 0), ["pen"] = new(0, -0.073f, 0), ["fork"] = new(0, -0.14f, 0), ["toothbrush"] = new(0, -0.012f, 0.108f), ["cup"] = new(0, 0.046f, 0), ["knife"] = new(0, -0.025f, 0.14f), 
    };

    /// <summary>Where a held thing's working end goes over the loop, once settled (world metres): over the middle of the top being worked at, or from the lips.</summary>
    public static (Vector3 Low, Vector3 High) Reach(FigureParts parts, MotionScript script, string tool, bool lips, float at0 = 1.5f, float at1 = 99)
    {
        var m = new Mannequin(parts); var p = m.Puppet;
        Vector3 low = Vector3.One * 9, high = Vector3.One * -9;
        for (int f = 0; f < (int)(script.Seconds * 60); f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            if (f / 60f < at0 || f / 60f > at1) continue;
            float size = p.Plan.Marks.Scale;
            var at = p.Posing.ToolAt(Tools.For(tool)) * End[tool];
            var g = p.Posing.Frames();
            var off = lips ? g[Bone.Head].AffineInverse() * at - (p.Posing.Mouth - p.Plan.Joints[Bone.Head])
                : at - new Vector3(0, p.Posing.FloorY + p.Posing.Top / size, 0);
            low = low.Min(off * size); high = high.Max(off * size);
        }
        return (low, high);
    }

    /// <summary>
    /// How far the hands are from a loop's places on average (metres), over three seconds: <paramref name="acting"/> as the act
    /// has them, or in the bare pose the game had people in for it before there were acts.
    /// </summary>
    public static float Mean(FigureParts parts, Hearth.Core.Sim.Act act, string move, bool acting)
    {
        var script = MotionScript.At(act, move, 4.5f); var clip = ActClips.For(move);
        if (!acting) script = MotionScript.At(act with { Moves = [] }, null, 4.5f);
        var m = new Mannequin(parts); var p = m.Puppet; var d = new PoseDelta();
        float sum = 0; int n = 0;
        for (int f = 0; f < 270; f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            if (f < 90) continue;
            d.Clear();
            if (acting) p.Anim.Shots.Sample(d); else clip.Sample((f / 60f - 0.3f) / clip.Seconds, d);
            foreach (var aim in d.Aims)
            {
                var g = p.Posing.Frames();
                sum += (g[aim.Side > 0 ? Bone.HandL : Bone.HandR].Origin - p.Posing.Spot(g, aim)).Length() * p.Plan.Marks.Scale; n++;
            }
        }
        return n == 0 ? 0 : sum / n;
    }

    public static bool Trace;

    /// <summary>How far either ankle strays over the floor from where it stood before the act began (metres).</summary>
    public static float Slid(FigureParts parts, MotionScript script)
    {
        var m = new Mannequin(parts); var p = m.Puppet;
        float most = 0;
        Vector2 l = default, r = default;
        for (int f = 0; f < (int)(script.Seconds * 60); f++)
        {
            m.StepBody(script, f / 60f, 1 / 60f);
            var g = p.Posing.Frames(); var world = p.Skeleton;
            Vector3 a = world * g[Bone.FootL].Origin, b = world * g[Bone.FootR].Origin;
            if (f == 17) { l = new(a.X, a.Z); r = new(b.X, b.Z); }
            if (Trace && f > 17 && f % 20 == 0) Console.WriteLine($"{f / 60f:0.00} L {(new Vector2(a.X, a.Z) - l) * 1000} R {(new Vector2(b.X, b.Z) - r) * 1000}");
            if (f > 17) most = MathF.Max(most, MathF.Max(new Vector2(a.X, a.Z).DistanceTo(l), new Vector2(b.X, b.Z).DistanceTo(r)));
        }
        return most;
    }
}
