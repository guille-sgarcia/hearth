using System;
using Godot;
using Hearth.Core.Sim.Look;
using Hearth.People.LookData;

namespace Hearth.People;

/// <summary>
/// The body of someone still growing (<see cref="YoungLook"/> says how old): the same rig and mesh as
/// everyone's, with shorter legs and arms, a larger head and a straight, flat trunk. The whole figure
/// is then scaled to their height, so poses, clothes and hair all follow from the one shaped body.
/// </summary>
public static class Growth
{
    static double? Years(Appearance look) => look.Extra is not null && look.Extra.TryGetValue(YoungLook.YEARS, out var e) && e.ValueKind == System.Text.Json.JsonValueKind.Number ? e.GetDouble() : null;

    public static double Size(Appearance look) => Years(look) is { } years ? YoungLook.Size(years) : 1;

    /// <summary>1 a small child, 0 grown (and for any look without years).</summary>
    public static double Youth(Appearance look) => Years(look) is { } years ? YoungLook.Youth(years) : 0;

    /// <summary>A grown person's look (one without years is).</summary>
    public static bool Grown(Appearance look) => Years(look) is not { } years || Hearth.Core.Sim.Grown.Is(years);

    /// <summary>What is left of a child's face in the teens: a third at thirteen, nothing at eighteen.</summary>
    public static double Teen(Appearance look) => Years(look) is { } years ? 0.36 * Math.Clamp((18 - years) / 5, 0, 1) : 0;

    public static double Head(Appearance look) => Years(look) is { } years ? YoungLook.Head(years) : 1;

    /// <summary>A look that carries its years, as the game would dress and shape it at that age (the studio's rows).</summary>
    public static Appearance AsYoung(Appearance look)
    {
        if (Years(look) is not { } years) return look;
        var render = new Hearth.Core.Js.OrderedMap<object>();
        foreach (var (key, value) in System.Text.Json.Nodes.JsonNode.Parse(look.ToJson())!.AsObject())
            if (key != YoungLook.YEARS && value is not null) render[key] = value.GetValueKind() == System.Text.Json.JsonValueKind.Number ? value.GetValue<double>() : value.ToString();
        var made = YoungLook.Apply(Hearth.Core.Sim.Appearance.FromRender(render), years).ToRender();
        var flat = new System.Collections.Generic.Dictionary<string, object>();
        foreach (var key in made.Keys) flat[key] = made[key];
        return Appearance.FromJson(System.Text.Json.JsonSerializer.Serialize(flat));
    }

    /// <summary>The frame's place between the two bodies: the middle for a child, parting through the teens.</summary>
    public static double Frame(Appearance look, double male) =>
        Years(look) is { } years ? male + (0.5 - male) * 0.85 * Math.Clamp((17 - years) / 5, 0, 1) : male;

    /// <summary>Shorten the legs and arms and straighten the trunk, in place (before the head is styled).</summary>
    public static void Shape(MorphedHuman human, Appearance look)
    {
        if (Years(look) is not { } years) return;
        float young = (float)YoungLook.Youth(years), flat = (float)Math.Clamp((14 - years) / 3, 0, 1);
        if (young <= 0) return;
        var asset = human.Asset; var P = human.Positions; var J = human.Joints;
        float leg = 1 - 0.13f * young, arm = 1 - 0.1f * young;
        Vector3 shoulderL = human.Joint("armL"), shoulderR = human.Joint("armR");
        float ankle = human.Joint("footL").Y, hip = human.Joint("legL").Y, drop = (hip - ankle) * (1 - leg);
        float chest = human.Joint("chest").Y, neck = human.Joint("neck").Y;

        // How far down a point comes: the leg is drawn in between ankle and hip, all above comes with it.
        float Down(float y) => y <= ankle ? 0 : y >= hip ? drop : (y - ankle) * (1 - leg);

        // The front of the trunk at rib height, and how far a child's flat chest lets it stand out.
        float ribs = float.NegativeInfinity;
        for (int v = 0; v < asset.Welded; v++)
            if (asset.SkinIndex[v * 4] <= Bone.Chest && MathF.Abs(P[v * 3]) < 0.012f && MathF.Abs(P[v * 3 + 1] - chest) < 0.04f) ribs = MathF.Max(ribs, P[v * 3 + 2]);

        for (int v = 0; v < asset.Welded; v++)
        {
            int i = v * 3;
            float x = P[i], y = P[i + 1], z = P[i + 2];
            if (flat > 0 && float.IsFinite(ribs) && z > ribs && y > chest - 0.12f && y < neck)
            {
                float trunk = 0;
                for (int k = 0; k < 4; k++) if (asset.SkinIndex[v * 4 + k] <= Bone.Chest) trunk += asset.SkinWeight[v * 4 + k] / 255f;
                z -= (z - ribs) * 0.8f * flat * trunk;
            }
            float wl = 0, wr = 0;
            for (int k = 0; k < 4; k++)
            {
                int bone = asset.SkinIndex[v * 4 + k]; float w = asset.SkinWeight[v * 4 + k] / 255f;
                if (bone is Bone.ArmL or Bone.ForeL or Bone.HandL) wl += w;
                else if (bone is Bone.ArmR or Bone.ForeR or Bone.HandR) wr += w;
            }
            float arms = wl + wr, down = Down(y) * (1 - arms) + drop * arms;
            var move = (new Vector3(x, y, z) - shoulderL) * ((arm - 1) * wl) + (new Vector3(x, y, z) - shoulderR) * ((arm - 1) * wr);
            P[i] = x + move.X; P[i + 1] = y + move.Y - down; P[i + 2] = z + move.Z;
        }
        foreach (var (name, at) in asset.Joint)
        {
            int i = at * 3;
            var p = new Vector3(J[i], J[i + 1], J[i + 2]);
            bool left = name.EndsWith('L');
            if (name.StartsWith("arm") || name.StartsWith("fore") || name.StartsWith("hand"))
            {
                var s = left ? shoulderL : shoulderR;
                p = s + (p - s) * arm + Vector3.Down * drop;
            }
            else p.Y -= name.StartsWith("toe") ? 0 : Down(p.Y);
            J[i] = p.X; J[i + 1] = p.Y; J[i + 2] = p.Z;
        }
        human.Height -= drop;
    }
}
