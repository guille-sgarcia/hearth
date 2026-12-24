using System;
using Godot;
using Hearth.Anim;
using Hearth.People;

namespace Hearth.MotionTool;

/// <summary>Whether a body doing something touches what it does it with, and stands still where it stands.</summary>
public static class Contact
{
    /// <summary>The furthest a hand is from the place its loop has it, once settled (metres), and which and when.</summary>
    public static (float Far, string Where) Worst(FigureParts parts, MotionScript script)
    {
        var m = new Mannequin(parts); var p = m.Puppet;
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
            if (f > 17) most = MathF.Max(most, MathF.Max(new Vector2(a.X, a.Z).DistanceTo(l), new Vector2(b.X, b.Z).DistanceTo(r)));
        }
        return most;
    }
}
