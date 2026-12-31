using System;
using System.Collections.Generic;

namespace Hearth.Core.Sim;

/// <summary>Someone passing along Cinder Lane who does not live on it: which look, where, which way.</summary>
public readonly record struct Passer(string Id, int Look, double X, double Z, double Yaw, bool Pausing);

/// <summary>
/// People passing through: walkers who come along the lane from one end and leave by the other, more
/// of them in the morning and evening, fewer at night, in rain, in snow or in hard cold, and a few
/// stopping to look in at the Green when something is on there.
///
/// They are not agents and keep no state: <see cref="At"/> works out who is where from the date alone
/// (a hash of the seed, the day and a slot of time), so they cost nothing to the sim, never touch its
/// rng and are the same on every machine and after a load. The view draws them from a fixed pool of
/// looks (<see cref="Looks"/>), at most <see cref="CAP"/> at once.
/// </summary>
public static class Townsfolk
{
    /// <summary>Most passers on the lane at once.</summary>
    public const int CAP = 10;
    /// <summary>A new walker may set out in each slot of this many sim minutes; a few candidates per slot.</summary>
    const double SLOT = 12;
    const int TRIES = 3;
    /// <summary>The ends of the walk, west and east, and the sidewalks: the north walk (z -2.8 to -1.0)
    /// for walkers heading east and the narrower south walk (z -10.55 to -9.9) for those heading west.</summary>
    public const double WEST = -50, EAST = 62;
    const double EASTBOUND_Z = -1.9, WESTBOUND_Z = -10.22;
    static readonly double[] SPREAD = { 0.6, 0.25 };
    const double GREEN_X = 25.6;

    static uint Hash(double seed, double a, double b, int salt)
    {
        uint h = 2166136261;
        void Mix(uint v) { h = unchecked((h ^ v) * 16777619); h ^= h >> 13; }
        Mix((uint)(long)seed);
        Mix((uint)(long)a);
        Mix((uint)(long)b);
        Mix((uint)salt);
        h = unchecked(h * 2246822519);
        h ^= h >> 16;
        return h;
    }

    static double Unit(uint h) => (h & 0xffffff) / (double)0x1000000;

    /// <summary>New walkers an hour at this hour of a working day or a weekend.</summary>
    public static double RateAt(double minute, bool weekend)
    {
        var hour = ((minute % 1440) + 1440) % 1440 / 60;
        double rate = hour switch
        {
            < 5.5 => 0.15,
            < 7 => 0.8,
            < 9.5 => weekend ? 1.4 : 3.2,
            < 12 => weekend ? 2.6 : 1.6,
            < 14 => 2.2,
            < 16.5 => weekend ? 2.4 : 1.4,
            < 19 => weekend ? 2.2 : 3,
            < 21.5 => 1.2,
            < 23 => 0.5,
            _ => 0.2,
        };
        return rate;
    }

    /// <summary>How the sky and the air thin the street: rain and snow keep people in, a fine warm day brings them out.</summary>
    public static double WeatherShare(string sky, double celsius)
    {
        var share = sky switch { "storm" => 0.08, "rain" => 0.4, "snow" => 0.55, "fog" => 0.75, _ => 1.0 };
        if (celsius < 0) share *= 0.6;
        else if (celsius > 18 && sky == "clear") share *= 1.25;
        return share;
    }

    /// <summary>Everyone passing at this minute, in a stable order. `busy` is a happening on at the Green.</summary>
    public static List<Passer> At(double seed, double day, double minute, double seasonDays, bool busy = false, double timeScale = Time.DEFAULT_TIMESCALE, bool fairStart = false)
    {
        var list = new List<Passer>();
        var now = Math.Floor(day) * 1440 + minute;
        // Metres a walker covers each sim minute at the game's pace (they walk in real seconds, as residents do).
        var pace = Math.Max(0.1, timeScale);
        var longest = (EAST - WEST) / (1.1 / pace) + 40;
        var first = Math.Floor((now - longest) / SLOT);
        var last = Math.Floor(now / SLOT);
        for (var slot = first; slot <= last && list.Count < CAP; slot++)
        {
            var start = slot * SLOT;
            var d = Math.Floor(start / 1440);
            if (d < 1) continue;
            var m = start - d * 1440;
            var weekday = Calendar.WeekdayIndex(d);
            var sky = Weathers.WeatherAt(seed, d, m, seasonDays, fairStart);
            var share = WeatherShare(sky.Kind, Seasons.TemperatureAt(seed, d, m, seasonDays, fairStart));
            var chance = RateAt(m, weekday >= 5) * share * SLOT / 60 / TRIES;
            for (var k = 0; k < TRIES && list.Count < CAP; k++)
            {
                var h = Hash(seed, slot, k, 71);
                if (Unit(h) >= chance) continue;
                var h2 = Hash(seed, slot, k, 113);
                var eastward = (h2 & 1) == 0;
                var speed = (0.95 + Unit(h2 >> 1) * 0.5) / pace;
                var setOff = start + Unit(Hash(seed, slot, k, 7)) * SLOT;
                if (setOff > now) continue;
                // Some look in at the Green on the way past while something is on there.
                var pause = busy && eastward && Unit(Hash(seed, slot, k, 29)) < 0.4 ? 6 + Unit(Hash(seed, slot, k, 31)) * 14 : 0;
                var walked = (now - setOff) * speed;
                var toGreen = eastward ? GREEN_X - WEST : EAST - GREEN_X;
                var pausing = false;
                if (pause > 0 && walked > toGreen)
                {
                    var past = walked - toGreen;
                    if (past < pause * speed)
                    {
                        walked = toGreen;
                        pausing = true;
                    }
                    else walked -= pause * speed;
                }
                if (walked > EAST - WEST) continue;
                var x = eastward ? WEST + walked : EAST - walked;
                // A little sideways wander so two walkers never share a line.
                var lane = (eastward ? EASTBOUND_Z : WESTBOUND_Z) + (Unit(Hash(seed, slot, k, 3)) - 0.5) * SPREAD[eastward ? 0 : 1];
                var yaw = pausing ? 0 : eastward ? Math.PI / 2 : -Math.PI / 2;
                var look = (int)(Hash(seed, slot, k, 17) % (uint)LOOKS.Length);
                list.Add(new Passer($"passer-{(long)slot}-{k}", look, x, pausing ? -1.15 : lane, yaw, pausing));
            }
        }
        return list;
    }

    // ---- the pool of looks

    static readonly (string, object)[][] LOOKS =
    {
        new (string, object)[] { ("frame", "feminine"), ("height", 0.5), ("skin", "#d9a27c"), ("hair", "waves"), ("hairColor", "#3a2418"), ("topStyle", "hoodie"), ("top", "#6b4a3a"), ("bottomStyle", "trousers"), ("bottom", "#2a2a30"), ("shoeStyle", "boots"), ("shoes", "#2a2420") },
        new (string, object)[] { ("frame", "masculine"), ("height", 0.6), ("skin", "#8a5a3c"), ("hair", "curls"), ("hairColor", "#141010"), ("topStyle", "sweater"), ("top", "#3f5f7a"), ("bottomStyle", "jeans"), ("bottom", "#26324f"), ("shoeStyle", "sneakers"), ("shoes", "#e8e4dc") },
        new (string, object)[] { ("frame", "feminine"), ("height", 0.42), ("skin", "#f2d0bc"), ("hair", "tie"), ("hairColor", "#b07a44"), ("topStyle", "cardigan"), ("top", "#9a4a5a"), ("bottomStyle", "skirt"), ("bottom", "#3a3440"), ("shoeStyle", "flats"), ("shoes", "#3a2a22") },
        new (string, object)[] { ("frame", "masculine"), ("height", 0.52), ("skin", "#efc4a4"), ("hair", "sidepart"), ("hairColor", "#5a4030"), ("topStyle", "collar"), ("top", "#d9cdb8"), ("bottomStyle", "trousers"), ("bottom", "#4a4436"), ("shoeStyle", "boots"), ("shoes", "#4a3020") },
        new (string, object)[] { ("frame", "feminine"), ("height", 0.6), ("skin", "#5a3624"), ("hair", "bob"), ("hairColor", "#0e0a08"), ("topStyle", "sweater"), ("top", "#c9973a"), ("bottomStyle", "jeans"), ("bottom", "#30384a"), ("shoeStyle", "sneakers"), ("shoes", "#2a2a2a") },
        new (string, object)[] { ("frame", "masculine"), ("height", 0.46), ("skin", "#c08a62"), ("hair", "crop"), ("hairColor", "#a9a39a"), ("topStyle", "sweater"), ("top", "#2f4a3a"), ("bottomStyle", "trousers"), ("bottom", "#2a2622"), ("shoeStyle", "boots"), ("shoes", "#1e1a18") },
    };

    static Appearance[]? looks;

    /// <summary>The passers' looks, dressed the way residents are (built once).</summary>
    public static IReadOnlyList<Appearance> Looks => looks ??= BuildLooks();

    static Appearance[] BuildLooks()
    {
        var built = new Appearance[LOOKS.Length];
        for (var i = 0; i < LOOKS.Length; i++)
        {
            built[i] = Worlds.DressedLook(11, $"passer-look-{i}", Appearances.MakeAppearance(LOOKS[i]));
            built[i].Set(Look.Heads.KEY, Look.Heads.Of($"passer-look-{i}", i % 2 == 0 ? "feminine" : "masculine"));
        }
        return built;
    }
}
