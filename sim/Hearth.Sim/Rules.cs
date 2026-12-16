namespace Hearth.Sim;

/// <summary>
/// Clock, needs, bonds, jobs, and floor heights shared with the earlier TypeScript simulation.
/// Weather, the city relationship graph, and the grid router are not in this library.
/// </summary>
public static class Rules
{
    public const double Substep = 0.05;
    public const double DefaultTimescale = 1.5;
    public const double WalkSpeed = 1.65;
    public const int SchemaVersion = 2;

    public static double Hypot(double x, double z) => Math.Sqrt(x * x + z * z);
    public const string Runtime = "godot";

    public const double StoryHeight = 2.4;
    public const double FinishedFloor = 0.34;
    public const double ExteriorGround = 0;
    public const double SlabThickness = 0.18;
    public const double GroundWallTop = 2.7;
    public const double UpperSlabTop = GroundWallTop + SlabThickness;
    public const int MaxStory = 2;
    public const double BuildGrid = 0.25;
    public const double RestockMinutes = 40;
    public const double TalkAffinity = 7;
    public const double WelcomeAffinity = 8;
    public const double CloseAffinity = 55;
    public const int EconomySecondsPerSimMinute = 60;
    public const int HourSimSeconds = 60 * 60;
    public const double YearsPerDay = 1.0 / 365.0;
    public const double GoalCap = 12;

    public static readonly double[] PaceScale = [0, DefaultTimescale, DefaultTimescale * 3, DefaultTimescale * 6];

    public static readonly IReadOnlyDictionary<string, double> NeedDecay = new Dictionary<string, double>
    {
        ["hunger"] = 0.16,
        ["energy"] = 0.1,
        ["social"] = 0.07,
        ["purpose"] = 0.08,
    };

    public static readonly IReadOnlyDictionary<string, double> MotiveDecay = new Dictionary<string, double>
    {
        ["fun"] = 0.09,
        ["hygiene"] = 0.06,
        ["comfort"] = 0.045,
    };

    public static double ClampNeed(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(0, Math.Min(100, value));
    }

    public static double Trait(double value, double fallback)
    {
        if (!double.IsFinite(value)) return fallback;
        return Math.Max(0, Math.Min(1, value));
    }

    public static (double Value, uint State) NextRng(uint state)
    {
        uint a = unchecked(state + 0x6D2B79F5);
        uint t = Imul(a ^ (a >> 15), 1u | a);
        t = unchecked(t + Imul(t ^ (t >> 7), 61u | t)) ^ t;
        double value = (t ^ (t >> 14)) / 4294967296.0;
        return (value, a);
    }

    public static uint Imul(uint left, uint right) => unchecked((uint)((int)left * (int)right));

    public static void AdvanceClock(Clock clock, double realSeconds)
    {
        clock.Minute += realSeconds * clock.TimeScale;
        while (clock.Minute >= 1440)
        {
            clock.Minute -= 1440;
            clock.Day += 1;
        }
        while (clock.Minute < 0)
        {
            clock.Minute += 1440;
            clock.Day = Math.Max(1, clock.Day - 1);
        }
    }

    public static int HourOf(double minute) => (int)Math.Floor(minute / 60) % 24;

    public static string FormatClock(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var h = (int)Math.Floor(m / 60);
        var min = (int)Math.Floor(m % 60);
        return $"{h:00}:{min:00}";
    }

    public static string PhaseOf(double minute)
    {
        var h = HourOf(minute) + (minute % 60) / 60.0;
        if (h >= 5 && h < 7) return "dawn";
        if (h >= 7 && h < 12) return "morning";
        if (h >= 12 && h < 17) return "afternoon";
        if (h >= 17 && h < 20) return "dusk";
        return "night";
    }

    public static string PhaseLabel(string phase) => phase switch
    {
        "dawn" => "Dawn",
        "morning" => "Morning",
        "afternoon" => "Afternoon",
        "dusk" => "Dusk",
        _ => "Night",
    };

    public static bool IsNight(double minute)
    {
        var phase = PhaseOf(minute);
        return phase is "night" or "dusk";
    }

    public static bool IsDayWork(double minute)
    {
        var phase = PhaseOf(minute);
        return phase is "morning" or "afternoon";
    }

    public static double SunAltitude(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var turns = (m / 1440) * Math.PI * 2;
        return Math.Sin(turns - Math.PI / 2);
    }

    public static (double X, double Y, double Z) SunDirection(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        var alt = Math.Asin(Math.Max(-1, Math.Min(1, SunAltitude(m))));
        var az = (m / 1440 - 0.25) * Math.PI * 2;
        var y = Math.Sin(alt);
        var r = Math.Cos(alt);
        return (Math.Cos(az) * r, y, Math.Sin(az) * r);
    }

    public static double FinishedFloorY(int story, double groundTop = StoryHeight)
    {
        if (story <= 0) return FinishedFloor + story * StoryHeight;
        var y = groundTop + SlabThickness;
        for (var level = 1; level < story; level++) y += StoryHeight + SlabThickness;
        return y;
    }

    public static double CanonicalFloorY(int story)
    {
        if (story <= 0) return FinishedFloor + story * StoryHeight;
        return FinishedFloorY(story, GroundWallTop);
    }

    public static (double X, double Z) Snap(double x, double z)
    {
        return (Math.Round(x / BuildGrid) * BuildGrid, Math.Round(z / BuildGrid) * BuildGrid);
    }

    public static int WeekdayIndex(int day) => ((day - 1) % 7 + 7) % 7;

    public static string WeekdayName(int day)
    {
        string[] names = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
        return names[WeekdayIndex(day)];
    }

    public static double HourClock(double minute)
    {
        var m = ((minute % 1440) + 1440) % 1440;
        return m / 60.0;
    }

    public static DayPlan DayPlan(int day, double minute)
    {
        var weekend = WeekdayIndex(day) >= 5;
        var h = HourClock(minute);
        var deepNight = h >= 22 || h < 6;
        var evening = h >= 17 && h < 22;
        var shift = !weekend && h >= 7 && h < 17;
        if (deepNight)
            return new DayPlan(weekend, weekend ? 26 : 36, -24, -16, -8, -14, 10, 0);
        if (evening && weekend)
            return new DayPlan(weekend, -8, -22, 20, 16, 14, -2, 0);
        if (evening)
            return new DayPlan(weekend, 12, -10, 6, 8, 2, 6, 8);
        if (!weekend && h >= 7 && h < 9)
            return new DayPlan(weekend, 0, -8, -4, -4, -10, 8, 14);
        if (!weekend && h >= 12 && h < 13.5)
            return new DayPlan(weekend, 0, -6, 2, 0, 2, 4, 16);
        if (shift)
            return new DayPlan(weekend, 0, 0, 0, 0, 0, 0, 0);
        if (weekend)
        {
            var breakfast = h >= 7 && h < 10;
            return new DayPlan(weekend, 0, -16, 8, 10, 8, breakfast ? 6 : 2, breakfast ? 12 : 0);
        }
        return new DayPlan(weekend, 0, 0, 0, 0, 0, 0, 0);
    }

    public static bool MorningWindow(double minute)
    {
        var h = HourClock(minute);
        return h >= 5 && h < 11;
    }

    static readonly string[] MorningKinds = ["eat", "wash", "fun", "work", "social", "comfort"];

    static uint MixId(uint n)
    {
        var x = Imul(n, 0x9E3779B1);
        x ^= x >> 16;
        x = Imul(x, 0x85EBCA6B);
        return x ^ (x >> 13);
    }

    public static (string Up, string Down) MorningLean(int seed, int day, string personId)
    {
        var h = unchecked((uint)(seed ^ (int)Imul((uint)(day == 0 ? 1 : day), 0x045D9F3B)));
        foreach (var ch in personId)
            h = Imul(h ^ ch, 16777619);
        var roll = MixId(h);
        var up = MorningKinds[roll % MorningKinds.Length];
        var down = MorningKinds[(roll >> 8) % MorningKinds.Length];
        if (down == up) down = MorningKinds[(Array.IndexOf(MorningKinds, up) + 1) % MorningKinds.Length];
        return (up, down);
    }

    public static Motives StartingMotives(Needs needs) => new()
    {
        Fun = ClampNeed(68 + (needs.Hunger % 17)),
        Hygiene = ClampNeed(74 - (needs.Purpose % 13)),
        Comfort = ClampNeed(76 - (needs.Energy % 11)),
    };

    public static string NeedSetOf(Person person)
    {
        if (person.NeedSet is "simple" or "wellbeing") return person.NeedSet;
        return person.Role == "player" ? "simple" : "wellbeing";
    }

    public static Dictionary<string, double> UseGain(string verb, string clip)
    {
        var gain = new Dictionary<string, double>();
        switch (clip)
        {
            case "eat":
            case "dish":
                gain["hunger"] = 8.4;
                break;
            case "snack":
                break;
            case "cook":
                gain["purpose"] = 1.8;
                break;
            case "sleep":
                if (verb == "sleep") { gain["energy"] = 2.2; gain["comfort"] = 0.35; }
                else { gain["energy"] = 0.4; gain["comfort"] = 0.2; }
                break;
            case "nap":
                gain["energy"] = 1.4;
                gain["comfort"] = 0.5;
                break;
            case "recline":
                if (verb == "sleep") { gain["energy"] = 1.4; gain["comfort"] = 0.8; }
                else { gain["fun"] = 1.4; gain["energy"] = 0.3; gain["comfort"] = 1.1; }
                break;
            case "tidy":
                gain["purpose"] = 1.6;
                break;
            case "work":
                if (verb == "work") gain["purpose"] = 2.4;
                else { gain["fun"] = 2.3; gain["purpose"] = 0.4; }
                break;
            case "wash":
            case "dry":
                gain["purpose"] = 1.6;
                break;
            case "rinse":
                gain["hygiene"] = 4.5;
                break;
            case "bathe":
                gain["hygiene"] = 7;
                break;
            case "soak":
                gain["hygiene"] = 5.5;
                gain["fun"] = 1;
                gain["energy"] = 0.3;
                gain["comfort"] = 1.2;
                break;
            case "toilet":
                gain["hygiene"] = 0.6;
                break;
            case "watch":
                gain["fun"] = 2.6;
                break;
            case "listen":
                gain["fun"] = 2.4;
                break;
            case "read":
                gain["fun"] = 1.6;
                gain["purpose"] = 1.2;
                break;
            case "call":
                gain["social"] = 3.2;
                gain["fun"] = 0.5;
                break;
            case "answer":
                gain["social"] = 1.2;
                break;
            case "sit":
                gain["fun"] = 1.1;
                gain["energy"] = 0.2;
                gain["comfort"] = 0.7;
                break;
            default:
                if (verb == "eat") gain["hunger"] = 8.4;
                else if (verb == "sleep") gain["energy"] = 2.2;
                else if (verb == "work") gain["purpose"] = 2.4;
                else gain["fun"] = 1.1;
                break;
        }
        return gain;
    }

    public static void ApplyUseNeeds(Person person, string verb, string clip, double simMinutes, bool outside)
    {
        var gain = UseGain(verb, clip);
        if (outside && verb == "sit") gain["social"] = 1.3;
        void Add(string key, Action<double> write, Func<double> read)
        {
            if (gain.TryGetValue(key, out var amount)) write(ClampNeed(read() + amount * simMinutes));
        }
        Add("hunger", v => person.Needs.Hunger = v, () => person.Needs.Hunger);
        Add("energy", v => person.Needs.Energy = v, () => person.Needs.Energy);
        Add("social", v => person.Needs.Social = v, () => person.Needs.Social);
        Add("purpose", v => person.Needs.Purpose = v, () => person.Needs.Purpose);
        Add("fun", v => person.Motives.Fun = v, () => person.Motives.Fun);
        Add("hygiene", v => person.Motives.Hygiene = v, () => person.Motives.Hygiene);
        Add("comfort", v => person.Motives.Comfort = v, () => person.Motives.Comfort);
    }

    public static void DecayNeeds(Person person, double simMinutes)
    {
        var use = person.Action?.Type == "use" ? person.Action : null;
        var talking = person.Action?.Type == "talk";
        Dictionary<string, double>? gain = null;
        if (use != null && (string.IsNullOrEmpty(use.Stage) || use.Stage == "hold"))
            gain = UseGain(use.Verb, string.IsNullOrEmpty(use.Clip) ? use.Verb : use.Clip);
        foreach (var (need, rate) in NeedDecay)
        {
            var paused = (gain != null && gain.ContainsKey(need)) || (need == "social" && talking);
            if (paused) continue;
            SetNeed(person, need, ClampNeed(GetNeed(person, need) - rate * simMinutes));
        }
        if (gain == null || !gain.ContainsKey("fun"))
            person.Motives.Fun = ClampNeed(person.Motives.Fun - MotiveDecay["fun"] * simMinutes);
        if (gain == null || !gain.ContainsKey("hygiene"))
            person.Motives.Hygiene = ClampNeed(person.Motives.Hygiene - MotiveDecay["hygiene"] * simMinutes);
        if (gain == null || !gain.ContainsKey("comfort"))
            person.Motives.Comfort = ClampNeed(person.Motives.Comfort - MotiveDecay["comfort"] * simMinutes);
        person.Emotion = ReadEmotion(person);
    }

    public static double GetNeed(Person person, string id) => id switch
    {
        "hunger" => person.Needs.Hunger,
        "energy" => person.Needs.Energy,
        "social" => person.Needs.Social,
        "purpose" => person.Needs.Purpose,
        "fun" => person.Motives.Fun,
        "hygiene" => person.Motives.Hygiene,
        "comfort" => person.Motives.Comfort,
        _ => 0,
    };

    public static void SetNeed(Person person, string id, double value)
    {
        switch (id)
        {
            case "hunger": person.Needs.Hunger = value; break;
            case "energy": person.Needs.Energy = value; break;
            case "social": person.Needs.Social = value; break;
            case "purpose": person.Needs.Purpose = value; break;
            case "fun": person.Motives.Fun = value; break;
            case "hygiene": person.Motives.Hygiene = value; break;
            case "comfort": person.Motives.Comfort = value; break;
        }
    }

    public static Emotion ReadEmotion(Person person)
    {
        var full = NeedSetOf(person) == "wellbeing";
        var rows = new List<(string Name, double Value)>
        {
            ("hungry", person.Needs.Hunger),
            ("tired", person.Needs.Energy),
            ("bored", person.Motives.Fun),
            ("grubby", person.Motives.Hygiene),
        };
        if (full)
        {
            rows.Add(("lonely", person.Needs.Social));
            rows.Add(("restless", person.Needs.Purpose));
            rows.Add(("uneasy", person.Motives.Comfort));
        }
        var name = "content";
        var worst = 100.0;
        foreach (var (candidate, value) in rows)
        {
            if (value < worst)
            {
                worst = value;
                name = candidate;
            }
        }
        if (worst >= 62) return new Emotion("content", Math.Max(0, Math.Min(1, (worst - 62) / 38)));
        return new Emotion(name, Math.Max(0, Math.Min(1, (62 - worst) / 40)));
    }

    public static string MoodLabel(Person person)
    {
        if (person.Needs.Hunger < 28) return "Hungry";
        if (person.Needs.Energy < 24) return "Worn out";
        if (person.Motives.Hygiene < 22) return "Grubby";
        if (NeedSetOf(person) == "wellbeing" && person.Needs.Social < 28) return "Lonely";
        if (person.Motives.Fun < 22) return "Bored";
        if (NeedSetOf(person) == "wellbeing" && person.Needs.Purpose < 26) return "Restless";
        if (NeedSetOf(person) == "wellbeing" && person.Motives.Comfort < 24) return "Unsettled";
        var average = (person.Needs.Hunger + person.Needs.Energy + person.Needs.Social + person.Needs.Purpose
            + person.Motives.Fun + person.Motives.Hygiene + person.Motives.Comfort) / 7;
        return average > 72 ? "Content" : "Steady";
    }

    public static string BondLabel(double affinity)
    {
        if (affinity < 8) return "Distant";
        if (affinity < 28) return "Acquaintance";
        if (affinity < 52) return "Familiar";
        if (affinity < 74) return "Friendly";
        return "Close";
    }

    public static double MinutesInShift(double start, double elapsed, double open, double close)
    {
        if (!(elapsed > 0) || !(close > open)) return 0;
        double total = 0;
        var cursor = start;
        var left = elapsed;
        var guard = 0;
        while (left > 1e-6 && guard < 64)
        {
            guard++;
            var day = Math.Floor(cursor / 1440);
            var openAt = day * 1440 + open;
            var closeAt = day * 1440 + close;
            if (cursor >= closeAt)
            {
                var skip = Math.Min(left, openAt + 1440 - cursor);
                cursor += skip;
                left -= skip;
                continue;
            }
            if (cursor < openAt)
            {
                var skip = Math.Min(left, openAt - cursor);
                cursor += skip;
                left -= skip;
                continue;
            }
            var slice = Math.Min(left, closeAt - cursor);
            total += slice;
            cursor += slice;
            left -= slice;
        }
        return total;
    }

    public static bool CareerWindowOpen(double minuteOfDay, Career career)
    {
        var minute = ((minuteOfDay % 1440) + 1440) % 1440;
        var open = career.ShiftStartSeconds / 60.0;
        var close = career.ShiftEndSeconds / 60.0;
        return minute >= open && minute < close;
    }

    public static int KnownAge(string id) => id switch
    {
        "mira" => 29,
        "jonah" => 31,
        "adele" => 44,
        "ren" => 27,
        "soren" => 36,
        "maren" => 41,
        "tess" => 33,
        "hugo" => 52,
        _ => 32,
    };

    public static string LifeStage(double years)
    {
        if (years < 18) return "child";
        if (years < 65) return "adult";
        return "elder";
    }

    public static string FixtureFor(string id, string kind)
    {
        if (id.Contains("bookcase", StringComparison.Ordinal)) return "bookcase";
        if (id.Contains("stereo", StringComparison.Ordinal)) return "stereo";
        if (id.Contains("seat", StringComparison.Ordinal) || id.Contains("chair", StringComparison.Ordinal)) return "seat";
        if (id.Contains("table", StringComparison.Ordinal)) return "table";
        return kind switch
        {
            "bed" => "bed",
            "fridge" => "larder",
            "desk" => "desk",
            "grill" => "grill",
            "bench" => "bench",
            "cupboard" => "cupboard",
            "washer" => "washer",
            "dryer" => "dryer",
            "toilet" => "toilet",
            "sink" => "sink",
            "shower" => "shower",
            "tub" => "tub",
            "phone" => "phone",
            "bookcase" => "bookcase",
            "sofa" => "lounge",
            "lamp" => "lamp",
            "television" => "television",
            _ => "counter",
        };
    }

    public static IReadOnlyList<Offer> OffersFor(string fixture) => fixture switch
    {
        "bed" =>
        [
            new Offer("sleep", "Sleep", "sleep", "sleep", 36),
            new Offer("nap", "Nap", "sleep", "nap", 8),
            new Offer("tidy", "Make bed", "work", "tidy", 3),
        ],
        "seat" or "bench" => [new Offer("sit", "Sit", "sit", "sit", 12)],
        "lounge" =>
        [
            new Offer("sit", "Sit", "sit", "sit", 14),
            new Offer("nap", "Nap", "sleep", "recline", 10),
        ],
        "table" => [new Offer("eat", "Eat", "eat", "eat", 6)],
        "desk" =>
        [
            new Offer("sit", "Sit", "sit", "sit", 12),
            new Offer("work", "Work", "work", "work", 16),
            new Offer("computer", "Use computer", "sit", "work", 16),
        ],
        "larder" => [new Offer("snack", "Get a snack", "eat", "snack", 4)],
        "counter" => [new Offer("cook", "Prepare a meal", "work", "cook", 8)],
        "cupboard" => [new Offer("dish", "Grab a dish", "eat", "dish", 4)],
        "washer" => [new Offer("wash", "Wash clothes", "work", "wash", 6)],
        "dryer" => [new Offer("dry", "Dry clothes", "work", "dry", 6)],
        "toilet" => [new Offer("toilet", "Use toilet", "sit", "toilet", 3)],
        "sink" => [new Offer("rinse", "Wash up", "work", "rinse", 3)],
        "shower" => [new Offer("bathe", "Shower", "work", "bathe", 8)],
        "tub" => [new Offer("soak", "Take a bath", "sit", "soak", 12)],
        "television" => [new Offer("watch", "Watch", "sit", "watch", 14)],
        "phone" => [new Offer("call", "Call", "work", "call", 6)],
        "bookcase" => [new Offer("read", "Read", "work", "read", 12)],
        "stereo" => [new Offer("listen", "Listen", "sit", "listen", 10)],
        "grill" => [new Offer("cook", "Grill", "work", "cook", 8)],
        _ => [new Offer("use", "Use", "sit", "sit", 6)],
    };

    public static double GoalBias(Person person, string kind)
    {
        if (person.Goals.Count == 0) return 0;
        double sum = 0;
        foreach (var goal in person.Goals)
        {
            var matches = goal.Action == kind || (goal.Action == "social" && kind == "seek");
            if (!matches) continue;
            var progress = Math.Max(0, Math.Min(1, goal.Progress));
            sum += goal.Weight * (1 - progress) * Pull(goal.Horizon);
        }
        return Math.Min(GoalCap, sum);
    }

    static double Pull(string horizon) => horizon switch
    {
        "now" => 0.85,
        "today" => 0.7,
        "week" => 0.55,
        "month" => 0.4,
        "year" => 0.3,
        "life" => 0.2,
        _ => 0,
    };

    static double Weight(string horizon) => horizon switch
    {
        "now" => 12,
        "today" => 9,
        "week" => 8,
        "month" => 6,
        "year" => 5,
        "life" => 4,
        _ => 4,
    };

    public static void SeedGoals(Person person, double now)
    {
        var preference = Leans(person);
        var chosen = new Dictionary<string, string>
        {
            ["now"] = Pressing(person),
            ["today"] = preference[0],
            ["week"] = preference.Length > 1 ? preference[1] : "fun",
            ["month"] = preference.Length > 2 ? preference[2] : "wash",
            ["year"] = preference.Length > 3 ? preference[3] : "sleep",
            ["life"] = preference[0],
        };
        person.Goals = new[] { "now", "today", "week", "month", "year", "life" }
            .Select(horizon => new Goal
            {
                Id = $"{person.Id}:{horizon}",
                Horizon = horizon,
                Action = chosen[horizon],
                Progress = 0,
                Weight = Weight(horizon),
                Since = now,
            })
            .ToList();
    }

    public static void MaintainGoals(World world)
    {
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        foreach (var person in world.Agents)
        {
            if (person.Goals.Count == 0)
            {
                SeedGoals(person, now);
                continue;
            }
            foreach (var goal in person.Goals)
            {
                var span = goal.Horizon switch
                {
                    "now" => 30.0,
                    "today" => 1440,
                    "week" => 1440 * 7,
                    "month" => 1440 * 30,
                    "year" => 1440 * 365,
                    _ => double.PositiveInfinity,
                };
                var expired = double.IsFinite(span) && now - goal.Since >= span;
                var done = goal.Horizon == "now" && goal.Progress >= 1;
                if (!expired && !done) continue;
                goal.Progress = 0;
                goal.Since = now;
                if (goal.Horizon == "now") goal.Action = Pressing(person);
            }
        }
    }

    public static void CreditGoal(Person person, string kind)
    {
        foreach (var goal in person.Goals)
        {
            var matches = goal.Action == kind || (goal.Action == "social" && kind == "seek");
            if (!matches) continue;
            var step = goal.Horizon switch
            {
                "life" => 0.08,
                "now" => 1,
                "year" => 0.12,
                _ => 0.35,
            };
            goal.Progress = Math.Min(1, goal.Progress + step);
        }
    }

    static string[] Leans(Person person)
    {
        var ranked = new (string Action, double Value)[]
        {
            ("social", Trait(person.Traits.Sociability, 0.5)),
            ("work", Trait(person.Traits.Diligence, 0.5)),
            ("fun", Trait(person.Traits.Playfulness, 0.5)),
            ("wash", Trait(person.Traits.Neatness, 0.5)),
        };
        return ranked.OrderByDescending(row => row.Value).ThenBy(row => row.Action, StringComparer.Ordinal).Select(row => row.Action).ToArray();
    }

    static string Pressing(Person person)
    {
        var rows = new List<(string Action, double Urge)>
        {
            ("eat", 100 - person.Needs.Hunger),
            ("sleep", 100 - person.Needs.Energy),
            ("fun", 100 - person.Motives.Fun),
            ("wash", 100 - person.Motives.Hygiene),
        };
        if (NeedSetOf(person) == "wellbeing")
        {
            rows.Add(("social", 100 - person.Needs.Social));
            rows.Add(("work", 100 - person.Needs.Purpose));
            rows.Add(("comfort", 100 - person.Motives.Comfort));
        }
        rows.Sort((a, b) => b.Urge.CompareTo(a.Urge));
        if (rows.Count == 1 || rows[0].Urge - rows[1].Urge > 12) return rows[0].Action;
        return Leans(person)[0];
    }

    public static (double X, double Z)? DoorStep(House house)
    {
        if (house.Kind != "house" || house.DoorX is null) return null;
        var northOfLane = house.MinZ > 0;
        return (house.DoorX.Value, northOfLane ? house.MinZ - 1.15 : house.MaxZ + 1.15);
    }

    public static bool InsideHouse(House house, double x, double z) =>
        x >= house.MinX && x <= house.MaxX && z >= house.MinZ && z <= house.MaxZ;

    public static double StandingY(World world, Person person)
    {
        if (person.Story > 0) return CanonicalFloorY(person.Story);
        foreach (var house in Catalog.Houses)
        {
            if (house.Kind == "house" && InsideHouse(house, person.X, person.Z)) return FinishedFloor;
        }
        return ExteriorGround;
    }
}

public sealed class Clock
{
    public int Day { get; set; } = 1;
    public double Minute { get; set; }
    public double TimeScale { get; set; } = Rules.DefaultTimescale;
    public double Accumulator { get; set; }
}

public sealed class Needs
{
    public double Hunger { get; set; }
    public double Energy { get; set; }
    public double Social { get; set; }
    public double Purpose { get; set; }
}

public sealed class Motives
{
    public double Fun { get; set; }
    public double Hygiene { get; set; }
    public double Comfort { get; set; }
}

public sealed class Traits
{
    public double Sociability { get; set; }
    public double Diligence { get; set; }
    public bool NightOwl { get; set; }
    public double Playfulness { get; set; }
    public double Neatness { get; set; }
}

public sealed class Emotion
{
    public Emotion() { }
    public Emotion(string name, double strength) { Name = name; Strength = strength; }
    public string Name { get; set; } = "content";
    public double Strength { get; set; }
}

public readonly record struct DayPlan(
    bool Weekend,
    double NightRest,
    double Work,
    double Social,
    double Fun,
    double Outing,
    double Home,
    double Meal);

public sealed class Offer
{
    public Offer() { }
    public Offer(string id, string label, string verb, string clip, double hold)
    {
        Id = id;
        Label = label;
        Verb = verb;
        Clip = clip;
        Hold = hold;
    }
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Verb { get; set; } = "";
    public string Clip { get; set; } = "";
    public double Hold { get; set; }
}

public sealed class Goal
{
    public string Id { get; set; } = "";
    public string Horizon { get; set; } = "now";
    public string Action { get; set; } = "fun";
    public double Progress { get; set; }
    public double Weight { get; set; }
    public double Since { get; set; }
}

public sealed class MemoryNote
{
    public double Minute { get; set; }
    public int Day { get; set; }
    public string Text { get; set; } = "";
    public List<string> Participants { get; set; } = [];
    public string Place { get; set; } = "";
    public double Weight { get; set; } = 40;
    public double Slant { get; set; }
}

public sealed class Act
{
    public string Type { get; set; } = "go";
    public List<Point> Waypoints { get; set; } = [];
    public string Next { get; set; } = "idle";
    public string ObjectId { get; set; } = "";
    public string Verb { get; set; } = "";
    public string Clip { get; set; } = "";
    public string Label { get; set; } = "";
    public string PartnerId { get; set; } = "";
    public string WorkplaceId { get; set; } = "";
    public string HostHouseholdId { get; set; } = "";
    public double Remaining { get; set; }
    public double Banked { get; set; }
    public string Stage { get; set; } = "hold";
    public int Story { get; set; }
}

public sealed class Point
{
    public double X { get; set; }
    public double Z { get; set; }
    public int Story { get; set; }
}

public sealed class Intent
{
    public string Type { get; set; } = "wander";
    public string ObjectId { get; set; } = "";
    public string OfferId { get; set; } = "";
    public string PartnerId { get; set; } = "";
    public string WorkplaceId { get; set; } = "";
    public string HostHouseholdId { get; set; } = "";
}

public sealed class DawnNote
{
    public int Day { get; set; }
    public string Kind { get; set; } = "";
    public string ObjectId { get; set; } = "";
}
