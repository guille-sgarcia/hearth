using System;
using System.Collections.Concurrent;
using System.Text;

namespace Hearth.Core.Sim;

/// <summary>bodies.ts: standing exclusion radii from the body sliders.</summary>
public static class Bodies
{
    static readonly ConcurrentDictionary<string, double> RADIUS = new();

    static readonly double[] GIRTH_FEMININE = { 0.1726, 0.0283, 0.0136, 0.0198, -0.0017, 0.0167, 0.0071 };
    static readonly double[] GIRTH_MASCULINE = { 0.213, 0.0263, 0.0254, 0.0383, 0.0024, 0.002, 0.0003 };
    static readonly double[] SEAT_FEMININE = { 0.1425, 0.0323, -0.0079, -0.0015, -0.001, 0.0738, -0.0001 };
    static readonly double[] SEAT_MASCULINE = { 0.1432, 0.0305, 0.0041, -0.0005, -0.0003, 0.062, 0.0028 };

    /// <summary>view/figure/person.ts HOUSE_SCALE.</summary>
    static double HouseScale(string frame) => frame == "masculine" ? 0.95 : 0.945;

    /// <summary>view/figure/body.ts tri.</summary>
    public static double Tri(double value, double lo, double mid, double hi) =>
        value < 0.5 ? lo + (mid - lo) * value * 2 : mid + (hi - mid) * (value - 0.5) * 2;

    /// <summary>view/figure/person.ts worldScale.</summary>
    public static double WorldScale(Appearance look) => Tri(look.Height, 0.92, 1, 1.08) * HouseScale(look.Frame) * Look.YoungLook.SizeOf(look);

    static double Fit(double[] c, Appearance look) =>
        c[0] + c[1] * look.Weight + c[2] * look.Muscle + c[3] * look.Shoulders + c[4] * look.Chest + c[5] * look.Hips + c[6] * look.Waist;

    sealed class Seen
    {
        public string Frame = "", Top = "", Bottom = "";
        public double Height, Weight, Muscle, Shoulders, Chest, Waist, Hips, Legs, Radius;

        public bool Same(Appearance a) =>
            ReferenceEquals(Frame, a.Frame) && ReferenceEquals(Top, a.TopStyle) && ReferenceEquals(Bottom, a.BottomStyle) &&
            Height == a.Height && Weight == a.Weight && Muscle == a.Muscle && Shoulders == a.Shoulders &&
            Chest == a.Chest && Waist == a.Waist && Hips == a.Hips && Legs == a.Legs;

        public void Take(Appearance a, double radius)
        {
            Frame = a.Frame; Top = a.TopStyle; Bottom = a.BottomStyle;
            Height = a.Height; Weight = a.Weight; Muscle = a.Muscle; Shoulders = a.Shoulders;
            Chest = a.Chest; Waist = a.Waist; Hips = a.Hips; Legs = a.Legs; Radius = radius;
        }
    }

    /// <summary>The last radius worked out for each look object, checked against its body fields before use.</summary>
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Appearance, Seen> SEEN = new();

    /// <summary>Standing exclusion radius in metres.</summary>
    public static double BodyRadius(Appearance look)
    {
        var seen = SEEN.GetValue(look, _ => new Seen { Radius = double.NaN });
        if (!double.IsNaN(seen.Radius) && seen.Same(look)) return seen.Radius;
        var radius = KeyedRadius(look);
        seen.Take(look, radius);
        return radius;
    }

    static double KeyedRadius(Appearance look)
    {
        var key = new StringBuilder();
        key.Append(look.Frame).Append('|').Append(look.TopStyle).Append('|').Append(look.BottomStyle).Append('|');
        foreach (var slider in Appearances.BODY_SLIDERS) key.Append(look.Slider(slider).ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
        if (Look.YoungLook.YearsOf(look) is { } years) key.Append('y').Append(years.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        var text = key.ToString();
        if (RADIUS.TryGetValue(text, out var cached)) return cached;
        var masculine = look.Frame == "masculine";
        var seatHalf = Fit(masculine ? SEAT_MASCULINE : SEAT_FEMININE, look);
        var girth = Math.Max(Fit(masculine ? GIRTH_MASCULINE : GIRTH_FEMININE, look), seatHalf);
        if (look.BottomStyle == "skirt") girth = Math.Max(girth, (seatHalf + 0.014) * 1.3);
        else if (look.BottomStyle == "mini") girth = Math.Max(girth, (seatHalf + 0.014) * 1.06);
        else if (look.TopStyle == "dress") girth = Math.Max(girth, (seatHalf + 0.012) * 0.98);
        var radius = (girth + 0.01) * WorldScale(look);
        RADIUS[text] = radius;
        return radius;
    }

    public static double BodyClearance(Appearance a, Appearance b) => BodyRadius(a) + BodyRadius(b);

    public static bool BodiesOverlap(Agent agent, Agent other, double x, double z)
    {
        if (agent.Id == other.Id) return false;
        if ((agent.Story ?? 0) != (other.Story ?? 0)) return false;
        // (Asleep in bed, with a cot somewhere past it: whoever is up steps by.)
        if (other.Life?.Abed == true || agent.Life?.Abed == true) return false;
        var need = BodyClearance(agent.Appearance, other.Appearance);
        var dx = x - other.X;
        var dz = z - other.Z;
        var apart = dx * dx + dz * dz;
        // (Whoever rides is in the middle of a car, and a car is longer than a body.)
        return apart < need * need || apart < 16 && Actions.InsideCar(agent, other, x, z);
    }

    public static bool BodiesOverlap(Agent agent, Agent other) => BodiesOverlap(agent, other, agent.X, agent.Z);

    public static bool BlockedByBody(World world, Agent agent, double x, double z)
    {
        foreach (var other in world.Agents) if (BodiesOverlap(agent, other, x, z)) return true;
        return false;
    }

    public static bool TouchingBody(Agent agent, Agent other, double slack = 0.08)
    {
        if (agent.Id == other.Id) return false;
        if ((agent.Story ?? 0) != (other.Story ?? 0)) return false;
        var need = BodyClearance(agent.Appearance, other.Appearance) + slack;
        var dx = agent.X - other.X;
        var dz = agent.Z - other.Z;
        return dx * dx + dz * dz <= need * need;
    }
}
