using System;
using Hearth.Core.Js;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// How someone who is not grown up yet is drawn: the body of their age, and ordinary clothes for it.
/// It is laid over the finished look in one place (<see cref="LookApply"/>), so whatever is picked for a
/// young person, by the game or in the creator, comes out as something a child would wear. Their own
/// look underneath, the one they grow into, is never changed.
/// </summary>
public static class YoungLook
{
    /// <summary>What childhood does to a face, slider by slider, at its fullest (a sculpted child's head has it already).</summary>
    public const double FACE_SHARE = 0.95;
    public static readonly (string Key, double To)[] FACE = { ("cheeks", 0.8), ("jaw", 0.2), ("chin", 0.25), ("noseSize", 0.12), ("noseWidth", 0.42), ("eyeSize", 0.72), ("faceFat", 0.72), ("chinLength", 0.2), ("bridgeProfile", 0.25), ("tipLift", 0.68), ("foreheadHeight", 0.75), ("eyeHeight", 0.36), ("browWeight", 0.3), ("mouthWidth", 0.4), ("cheekHollow", 0.65), ("outlineRound", 0.6), ("outlineSquare", 0), ("outlineLong", 0) };

    /// <summary>The render key that carries a young person's whole years. Grown people do not have it.</summary>
    public const string YEARS = "years";

    // Height beside the grown body's, and the head's size beside the grown head's, by age. (Plain growth
    // charts, with the head a little under life because the drawn style already has large heads.)
    static readonly double[] AT = { 0, 2, 5, 7, 9, 11, 13, 15, 18 };
    static readonly double[] BODY = { 0.4, 0.52, 0.65, 0.72, 0.785, 0.85, 0.915, 0.965, 1 };
    static readonly double[] HEAD = { 0.75, 0.86, 0.91, 0.925, 0.94, 0.955, 0.97, 0.985, 1 };

    static double Along(double[] values, double years)
    {
        if (!(years > AT[0])) return values[0];
        for (var i = 1; i < AT.Length; i++)
            if (years <= AT[i]) return values[i - 1] + (values[i] - values[i - 1]) * (years - AT[i - 1]) / (AT[i] - AT[i - 1]);
        return 1;
    }

    /// <summary>How tall someone this old stands beside the grown person they will be.</summary>
    public static double Size(double years) => Along(BODY, years);

    /// <summary>How large their head is for their body.</summary>
    public static double Head(double years) => Along(HEAD, years) / Along(BODY, years);

    /// <summary>How much of a child they still are: 1 at five and under, 0 at eighteen.</summary>
    public static double Youth(double years) => Math.Clamp((Grown.YEARS - years) / (Grown.YEARS - 5.0), 0, 1);

    /// <summary>The years a look is drawn at, or null for a grown person.</summary>
    public static double? YearsOf(Appearance look) => look.Extras.Get(YEARS) is double years ? years : null;

    /// <summary>The size of a look's body beside the grown one.</summary>
    public static double SizeOf(Appearance look) => YearsOf(look) is { } years ? Size(years) : 1;

    static void Toward(Appearance look, string key, double to, double much)
    {
        if (look.Get(key) is double now) look.Set(key, now + (to - now) * Math.Clamp(much, 0, 1));
    }

    static void Limit(Appearance look, string key, params (string From, string To)[] swaps)
    {
        foreach (var (from, to) in swaps) if (Equals(look.Get(key), from)) { look.Set(key, to); return; }
    }

    /// <summary>Lay their age over a finished look. Grown people pass through untouched.</summary>
    public static Appearance Apply(Appearance look, double years)
    {
        if (!double.IsFinite(years) || years >= Grown.YEARS) return look;
        var whole = Math.Max(0, Math.Floor(years));
        look.Extras[YEARS] = whole;
        var young = Youth(whole);
        var small = whole < 13;

        // The body: straight and slight, and nothing of a grown figure before they are one.
        if (look.Frame != "masculine") look.Chest = small ? 0 : Math.Min(look.Chest, 0.3);
        foreach (var (key, to) in new[] { ("muscle", 0.3), ("shoulders", 0.4), ("hips", 0.3), ("waist", 0.62), ("buttocks", 0.3), ("vShape", 0.4), ("thighFat", 0.28), ("thighMuscle", 0.3), ("calfMuscle", 0.35), ("calfFat", 0.4), ("upperArmMuscle", 0.35), ("neckWidth", 0.3) })
            Toward(look, key, to, small ? 1 : young * 1.6);
        Toward(look, "weight", 0.4, young * 0.5);
        // The face: round cheeks, a small jaw and nose, a high forehead and large eyes.
        foreach (var (key, to) in FACE)
            Toward(look, key, to, young * FACE_SHARE);

        // Clothes for school, play and Sundays.
        Limit(look, "topStyle", ("croptop", "tee"), ("tank", "tee"));
        Limit(look, "bottomStyle", ("mini", "skirt"), ("leggings", small ? "leggings" : "jeans"));
        Limit(look, "shoeStyle", ("heels", "flats"));
        Limit(look, "topNeck", ("scoop", "crew"), ("vee", "crew"), ("deep-vee", "crew"), ("boat", "crew"), ("square", "crew"));
        Limit(look, "topLength", ("crop", "std"), ("waist", "std"));
        Limit(look, "topFit", ("fitted", "regular"));
        Limit(look, "topSleeve", ("none", "short"), ("cap", "short"));
        Limit(look, "bottomLength", ("micro", "bermuda"), ("short", "bermuda"));
        Limit(look, "bottomCut", ("skinny", "straight"));
        if (Equals(look.Get("bottomStyle"), "shorts")) look.Set("bottomLength", "bermuda");
        Limit(look, "tights", ("sheer", "opaque"));
        Limit(look, "socks", ("over", "knee"));
        Limit(look, "hair", ("bald", "buzz"));

        // A clean face, and no jewellery past a pair of studs.
        (look.LipTint, look.Liner, look.Blush) = (0, 0, Math.Min(look.Blush, 0.3));
        foreach (var key in new[] { "shadowAmount", "faceArtAmount", "contour", "nailToes" }) if (look.Extras.ContainsKey(key)) look.Extras[key] = 0.0;
        foreach (var key in new[] { "facialHair", "shadowStyle", "faceArt", "earUpL", "earUpR", "noseL", "noseR", "septum", "browPierceL", "browPierceR", "lipPierce", "ringL", "ringR" })
            if (look.Extras.ContainsKey(key)) look.Extras[key] = "none";
        foreach (var key in new[] { "tattoos", "nailColor" }) if (look.Extras.ContainsKey(key)) look.Extras[key] = "";
        if (look.Extras.ContainsKey("linerStyle")) look.Extras["linerStyle"] = "none";
        if (look.Earrings != "none") look.Earrings = "studs";
        foreach (var ear in new[] { "earL", "earR" }) Limit(look, ear, ("hoop", "stud"), ("drop", "stud"), ("huggie", "stud"), ("chain", "stud"));
        return look;
    }
}
