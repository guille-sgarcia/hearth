using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Building;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>Saved with the town: who is in, who has paid and until when, who comes how often.</summary>
public sealed class ClubState
{
    /// <summary>Members, and the last day it holds.</summary>
    public Dictionary<string, double> Members { get; set; } = new();
    /// <summary>The day each person last paid at the door.</summary>
    public Dictionary<string, double> Paid { get; set; } = new();
    /// <summary>The day each person last came to train.</summary>
    public Dictionary<string, double> Last { get; set; } = new();
    /// <summary>How often each has come.</summary>
    public Dictionary<string, double> Times { get; set; } = new();
    public Dictionary<string, ClubVisit> In { get; set; } = new();
    public Dictionary<string, ClubAsk> Asked { get; set; } = new();
    /// <summary>Who is in their training things, and what they had on before: that exactly is what they change back into.</summary>
    public Dictionary<string, ClubKit> Kit { get; set; } = new();
}

public sealed class ClubKit
{
    public string Occasion { get; set; } = "";
    public string Outfit { get; set; } = "";
}

public sealed class ClubVisit
{
    /// <summary>Minutes since day 0 (<see cref="Life.Now"/>).</summary>
    public double Since { get; set; }
    public string Why { get; set; } = "";
    /// <summary>Sets they mean to do, and have done.</summary>
    public double Goal { get; set; }
    public double Done { get; set; }
    /// <summary>The pieces trained on, so the next set is on another.</summary>
    public List<string> On { get; set; } = new();
    public bool Changed { get; set; }
    /// <summary>Paid at the door on this visit (no member, no club evening).</summary>
    public bool Paid { get; set; }
    /// <summary>Something there was used, if only for a moment: the day is not given back.</summary>
    public bool Used { get; set; }
    public bool Drank { get; set; }
    public bool Showered { get; set; }
    public bool Lounged { get; set; }
    /// <summary>Minutes spent waiting for a piece.</summary>
    public double Waited { get; set; }
    public string? By { get; set; }
    /// <summary>Who trained alongside.</summary>
    public List<string> With { get; set; } = new();
}

public sealed class ClubAsk
{
    public string By { get; set; } = "";
    public double Until { get; set; }
}

/// <summary>
/// The Bellows: a gym and a social club on the lane (docs/swarm/CLUB.md). Residents go when they feel like it and have
/// the time (<see cref="Offer"/>), pay at the door, change, do a few sets, drink, shower, sit a while and go. Every step
/// is an ordinary choice weighed against their needs, so hunger, sleep and work still come first. All rolls are hashes
/// of the seed and the day: nothing is taken from the world's rng.
/// </summary>
public static class Club
{
    public const string ID = "bellows-club", NAME = "the Bellows";
    public const string GO = "To the Bellows", GO_ID = "club-go", WAIT = "Wait for a free machine", WAIT_ID = "club-wait", OUT = "Out of the Bellows", ASK = "club";
    public const string PAY = "Pay for the day", JOIN = "Join the Bellows", WATER = "Drink some water", DRINK = "Have a drink", SNACK = "Have a snack",
        CHANGE = "Get changed", BACK = "Change back", CHESS = "Play chess", DANCE = "Dance to the records", PERCH = "Sit at the counter", NOTICES = "Read the notice board";
    /// <summary>Whoever minds the desk: drawn there, not one of the residents.</summary>
    public const string MINDER = "Dilys";
    public const double DAY_MARKS = 3, WEEK_MARKS = 10, DRINK_MARKS = 1, SNACK_MARKS = 2, MEMBER_DAYS = 7;
    /// <summary>Nobody sets out with less than this left, nor waits longer than that for a machine.</summary>
    public const double LAST_ENTRY = 45, WAIT_MOST = 10;
    const double STEP_WAIT = 3, VISIT = 115, VISIT_MOST = 135, AT_HOME = 30, TRAIN_NEEDS = 32, SET_OUT_NEEDS = 50, SET_OUT_FED = 40, PECKISH = 50, PRESSING = 22;
    /// <summary>A first look is one set and no more: shorter, and nobody need be at their freshest for it.</summary>
    const double LOOK = 75, LOOK_NEEDS = 42, LOOK_FED = 36;
    /// <summary>At closing time they get to the street before they think of anything else.</summary>
    const double OUT_FIRST = 12;
    const double GOOD_SESSION = 25;
    /// <summary>How far from the middle of the lounge guests of the club evening stand, at most: ten find a place.</summary>
    internal const double ROOMY = 2.7;

    public static bool On(World world) => world.Town?.Club != null && Rhythm.On(world);
    public static bool Is(SimObject? obj) => obj?.ChunkId == ID;

    // ---- hours

    public static (double Opens, double Closes) Hours(double day) => Calendar.WeekdayIndex(day) == 6 ? (9 * 60, 18 * 60) : (7 * 60, 21.5 * 60);

    public static bool IsOpen(World world)
    {
        var (opens, closes) = Hours(world.Clock.Day);
        return world.Clock.Minute >= opens && world.Clock.Minute < closes;
    }

    static double Left(World world) => IsOpen(world) ? Hours(world.Clock.Day).Closes - world.Clock.Minute : 0;

    /// <summary>The club evening, every Thursday: free to come in.</summary>
    public static TownEvent? EveningOn(World world, double day) => !On(world) || Calendar.WeekdayIndex(day) != 3 ? null : new TownEvent
    {
        Kind = "club", Title = "Club evening", Place = NAME, Venue = ID, X = ClubPlan.Lounge.X, Z = ClubPlan.Lounge.Z, Radius = ROOMY,
        Day = day, Start = 18.5 * 60, End = 21 * 60, Indoors = true,
    };

    static bool Evening(World world) => Calendar.WeekdayIndex(world.Clock.Day) == 3 && world.Clock.Minute >= 18 * 60 && world.Clock.Minute < 21 * 60;

    // ---- the building on this lane

    /// <summary>The club on a played lane, new or from a save before it: its pieces, its evenings, and nobody inside a wall.</summary>
    public static void Ensure(World world)
    {
        if (world.Town is not { } town || !Rhythm.On(world)) return;
        var fresh = town.Club == null;
        var club = town.Club ??= new ClubState();
        Clean(world, club);
        var have = world.Objects.Where(Is).Select((obj) => obj.Id).ToHashSet();
        foreach (var piece in ClubPlan.PIECES) if (!have.Contains(piece.Id)) world.Objects.Add(ClubPlan.ObjectOf(piece));
        OffTheTree(world);
        if (!fresh)
        {
            if (have.Count < ClubPlan.PIECES.Count) MakeRoom(world);
            return;
        }
        for (var day = Math.Floor(world.Clock.Day); day <= town.PlannedThrough; day++)
            if (EveningOn(world, day) is { } evening && world.Clock.Day * 1440 + world.Clock.Minute < evening.StartsAt) Happenings.Add(world, evening);
        // Whoever stood on the grass here, or was crossing it, starts from the pavement.
        var slot = 0;
        foreach (var agent in world.Agents)
        {
            if ((agent.Story ?? 0) > 0) continue;
            var inside = ClubPlan.Within(agent.X, agent.Z, 0.5);
            if (!inside && !Crosses(agent)) continue;
            Actions.CancelAction(world, agent);
            if (inside) (agent.X, agent.Z) = (ClubPlan.Outside.X - 3 + slot++ * 0.9, ClubPlan.Outside.Z);
        }
    }

    /// <summary>A street tree stands elsewhere than when this was saved (<see cref="Layout.MOVED_TO"/>): nobody is in its trunk, or on a way through it.</summary>
    static void OffTheTree(World world)
    {
        var tree = Layout.MOVED_TO;
        var slot = 0;
        foreach (var agent in world.Agents)
        {
            if ((agent.Story ?? 0) > 0) continue;
            var inside = JsMath.Hypot(agent.X - tree.X, agent.Z - tree.Z) < 0.32 + Grid.BODY_RADIUS;
            if (!inside && !Through(agent, (x, z) => JsMath.Hypot(x - tree.X, z - tree.Z) < 0.32)) continue;
            Actions.CancelAction(world, agent);
            if (inside) (agent.X, agent.Z) = (tree.X - 1 + slot++ * 0.9, ClubPlan.Outside.Z);
        }
    }

    /// <summary>More has been set down in it since this was saved: whoever stands where it is now, or was on their way through, starts from the door.</summary>
    static void MakeRoom(World world)
    {
        foreach (var agent in world.Agents)
        {
            if ((agent.Story ?? 0) > 0 || !ClubPlan.Within(agent.X, agent.Z) && !Crosses(agent)) continue;
            if (agent.Channels?.Posture is { Type: "go" }) Actions.CancelAction(world, agent);
            if (!ClubPlan.Blocks(new Vec2(agent.X, agent.Z), Grid.PINCH_RADIUS) || agent.Action?.Type == "use") continue;
            Actions.CancelAction(world, agent);
            (agent.X, agent.Z) = (ClubPlan.Inside.X, ClubPlan.Inside.Z);
        }
    }

    static bool Crosses(Agent agent) => Through(agent, (x, z) => ClubPlan.Within(x, z, 0.3));

    static bool Through(Agent agent, Func<double, double, bool> there)
    {
        if (agent.Channels?.Posture is not { Type: "go", Waypoints: { } points }) return false;
        var (x, z) = (agent.X, agent.Z);
        foreach (var point in points)
        {
            for (var t = 0.0; t <= 1; t += 0.05)
                if (there(x + (point.X - x) * t, z + (point.Z - z) * t)) return true;
            (x, z) = (point.X, point.Z);
        }
        return false;
    }

    static void Clean(World world, ClubState club)
    {
        var ids = world.Agents.Select((agent) => agent.Id).ToHashSet();
        Dictionary<string, double> Days(Dictionary<string, double>? rows) =>
            (rows ?? new()).Where((row) => ids.Contains(row.Key) && double.IsFinite(row.Value)).ToDictionary();
        (club.Members, club.Paid, club.Last, club.Times) = (Days(club.Members), Days(club.Paid), Days(club.Last), Days(club.Times));
        club.In = (club.In ?? new()).Where((row) => ids.Contains(row.Key) && row.Value != null && double.IsFinite(row.Value.Since)).ToDictionary();
        foreach (var visit in club.In.Values)
        {
            visit.Why ??= "";
            visit.On ??= new();
            visit.With = (visit.With ?? new()).Where(ids.Contains).ToList();
            if (!double.IsFinite(visit.Goal)) visit.Goal = 0;
            if (!double.IsFinite(visit.Done)) visit.Done = 0;
            if (!double.IsFinite(visit.Waited)) visit.Waited = 0;
        }
        club.Kit = (club.Kit ?? new()).Where((row) => ids.Contains(row.Key) && row.Value is { Occasion: not null, Outfit: not null }).ToDictionary();
        club.Asked = (club.Asked ?? new()).Where((row) => ids.Contains(row.Key) && row.Value?.By != null && double.IsFinite(row.Value.Until)).ToDictionary();
    }

    // ---- the door

    public static ClubVisit? VisitOf(World world, Agent agent) => world.Town?.Club?.In.GetValueOrDefault(agent.Id);

    public static bool Member(World world, Agent agent) => world.Town?.Club?.Members.TryGetValue(agent.Id, out var until) == true && until >= Works.Today(world);

    static bool PaidUp(World world, Agent agent) => Member(world, agent) || Evening(world) || world.Town!.Club!.Paid.GetValueOrDefault(agent.Id, -1) == Works.Today(world);

    /// <summary>Why the door stays shut for them now, or null.</summary>
    internal static string? Refuses(World world, Agent agent)
    {
        if (!On(world)) return null;
        if (!IsOpen(world)) return $"The Bellows opens at {Time.FormatClock(Hours(world.Clock.Day).Opens)}";
        if (Little(agent) && !Evening(world)) return "The Bellows is for those of twelve and up";
        return PaidUp(world, agent) || Upkeep.Purse(world, agent.HouseholdId) >= DAY_MARKS ? null : $"A day at the Bellows costs {JsNumber.Format(DAY_MARKS)} marks";
    }

    static bool Little(Agent agent) => LifeStages.StageOf(agent) == "child" && Aging.YearsOf(agent) < 12;

    /// <summary>The lounge: all there is for the youngest, who may come in on the club evening.</summary>
    static bool InLounge(SimObject obj) => obj.Kind is "sofa" or "clubchair" or "clubbar" or "clubstool" or "clubfloor" or "clubboard";

    /// <summary>Why this one thing, there or at home, is not for them now, or null: said in the offer, to the order, and again at the piece.</summary>
    public static string? WhyNot(World world, Agent agent, SimObject obj, string? label)
    {
        if (!On(world) || !Is(obj)) return Workouts.WhyNot(agent, label);
        var purse = Upkeep.Purse(world, agent.HouseholdId);
        if (label == JOIN && purse < WEEK_MARKS && IsOpen(world) && !Little(agent)) return $"A week at the Bellows costs {JsNumber.Format(WEEK_MARKS)} marks";
        if (Refuses(world, agent) is { } sorry) return sorry;
        if (Little(agent) && !InLounge(obj)) return "Under twelve there is only the lounge, on the club evening";
        if (label == JOIN && Member(world, agent)) return "A member already";
        if (label == PAY && PaidUp(world, agent)) return "Nothing to pay today";
        var door = PaidUp(world, agent) ? 0 : DAY_MARKS;
        if (label == DRINK && purse < door + DRINK_MARKS) return $"A drink costs {JsNumber.Format(DRINK_MARKS)} mark" + (door > 0 ? $", and the day {JsNumber.Format(door)}" : "");
        if (label == SNACK && purse < door + SNACK_MARKS) return $"A snack costs {JsNumber.Format(SNACK_MARKS)} marks" + (door > 0 ? $", and the day {JsNumber.Format(door)}" : "");
        if (label == CHANGE && agent.Wearing.Occasion == "active") return "In their training things already";
        if (label == BACK && !InKit(world, agent)) return "In their own clothes already";
        return Workouts.WhyNot(agent, label);
    }

    /// <summary>The offer as the card shows it: with what it costs them now, if anything.</summary>
    public static string Priced(World world, Agent agent, SimObject obj, string label)
    {
        if (!On(world) || !Is(obj)) return label;
        var marks = label switch { PAY => PaidUp(world, agent) ? 0 : DAY_MARKS, JOIN => Member(world, agent) ? 0 : WEEK_MARKS, DRINK => DRINK_MARKS, SNACK => SNACK_MARKS, _ => 0 };
        return marks > 0 ? $"{label} · {JsNumber.Format(marks)} {(marks == 1 ? "mark" : "marks")}" : label;
    }

    // ---- clothes

    internal static bool InKit(World world, Agent agent) => world.Town?.Club?.Kit.ContainsKey(agent.Id) == true;

    /// <summary>They have put on something else (by the player's choice, or for bed): there is nothing to change back into.</summary>
    internal static void Forget(World world, Agent agent) => world.Town?.Club?.Kit.Remove(agent.Id);

    static void Change(World world, Agent agent)
    {
        var (occasion, outfit) = (agent.Wearing.Occasion, agent.Wearing.Outfit);
        if (occasion == "active" || !Dress.ChangeInto(world, agent, "active", "context", null, () => Life.Hash(world, agent.Id, "club-dress", world.Clock.Day))) return;
        world.Town!.Club!.Kit[agent.Id] = new ClubKit { Occasion = occasion, Outfit = outfit };
    }

    /// <summary>Out of their training things and into what they came in, the very same; a choice the player made holds as long as it did.</summary>
    internal static void ChangeBack(World world, Agent agent)
    {
        if (world.Town?.Club is not { } club || !club.Kit.Remove(agent.Id, out var was) || agent.Wearing.Occasion != "active") return;
        if (was.Occasion != "sleep" && agent.Look.Outfits.TryGetValue(was.Occasion, out var list) && list.Any((outfit) => outfit.Id == was.Outfit))
            LookApply.SetWearing(agent, new Wearing { Occasion = was.Occasion, Outfit = was.Outfit });
        else Dress.ChangeInto(world, agent, "everyday", "context", null, () => Life.Hash(world, agent.Id, "club-dress", world.Clock.Day));
    }

    /// <summary>A plate from home, empty or not, is left at the counter: nobody carries it about the lounge, to the shower or to the weights.</summary>
    internal static void PutDown(Agent agent)
    {
        if (agent.Carried?.Kind is not ("dish" or "food")) return;
        agent.Carried = null;
        JsJson.DeleteKey(agent, "carried");
    }

    /// <summary>At a piece, or at the desk: let in and paid for, once a day, or the reason why not.</summary>
    internal static string? TurnedAway(World world, Agent agent, SimObject obj, string? label)
    {
        if (WhyNot(world, agent, obj, label) is { } sorry) return sorry;
        if (!On(world) || label is PAY or JOIN) return null;
        if (VisitOf(world, agent) == null) Enter(world, agent, null);
        PutDown(agent);
        VisitOf(world, agent)!.Used = true;
        return null;
    }

    static void Enter(World world, Agent agent, ClubAsk? ask)
    {
        var club = world.Town!.Club!;
        var why = Reason(world, agent);
        var paid = false;
        PutDown(agent);
        if (!PaidUp(world, agent))
        {
            // Whoever keeps coming saves by joining.
            var often = !Played(agent) && club.Times.GetValueOrDefault(agent.Id) >= 2 && Works.Today(world) - club.Last.GetValueOrDefault(agent.Id, -99) <= 4;
            if (!often || Upkeep.Purse(world, agent.HouseholdId) < 60 || !Join(world, agent)) paid = PayDay(world, agent);
        }
        var social = Evening(world);
        club.In[agent.Id] = new ClubVisit
        {
            Since = Life.Now(world), Why = why, By = ask?.By, Paid = paid,
            // (With under an hour and a quarter left there is no time to train: they come for the company.)
            Goal = Played(agent) || social || Left(world) < 75 ? 0 : New(world, agent) ? 1 : 2 + Math.Floor(Life.Hash(world, agent.Id, "club-sets", world.Clock.Day) * 1.6),
        };
        club.Asked.Remove(agent.Id);
        if (social && !Played(agent)) return;
        if (club.Last.GetValueOrDefault(agent.Id, -1) != Works.Today(world)) club.Times[agent.Id] = club.Times.GetValueOrDefault(agent.Id) + 1;
        club.Last[agent.Id] = Works.Today(world);
    }

    static bool PayDay(World world, Agent agent)
    {
        if (!Link.SpendPurse(world, agent, DAY_MARKS, ID, "club-day")) return false;
        world.Town!.Club!.Paid[agent.Id] = Works.Today(world);
        if (agent.Role == "player") Actions.Notify(world, $"Paid {JsNumber.Format(DAY_MARKS)} marks for a day at the Bellows");
        return true;
    }

    static bool Join(World world, Agent agent)
    {
        if (!Link.SpendPurse(world, agent, WEEK_MARKS, ID, "club-join")) return false;
        world.Town!.Club!.Members[agent.Id] = Works.Today(world) + MEMBER_DAYS - 1;
        Keep(world, agent, "Joined the Bellows for the week", null, 20, 0.3);
        if (agent.Role == "player") Actions.Notify(world, $"A member of the Bellows for {JsNumber.Format(MEMBER_DAYS)} days");
        return true;
    }

    static bool Played(Agent agent) => agent.Role == "player" && !Autonomy.Acts(agent);

    static void Keep(World world, Agent agent, string text, List<string>? with, double weight, double slant) =>
        Memories.RecordMemory(world, agent, new MemoryInput { Text = text, Participants = with, Place = ID, Weight = weight, Slant = slant });

    // ---- going

    static double Walk(Agent agent) => (Math.Abs(agent.X - ClubPlan.Inside.X) + Math.Abs(agent.Z - ClubPlan.Inside.Z)) * Time.DEFAULT_TIMESCALE / Actions.WALK_SPEED;

    /// <summary>What character has to say about an evening among weights and company.</summary>
    static readonly (string Trait, double More)[] TASTE =
    {
        ("hot-headed", 0.14), ("vain", 0.2), ("ambitious", 0.06), ("playful", 0.12), ("gossip", 0.1), ("jealous", 0.06),
        ("lazy", -0.2), ("bookish", -0.16), ("loner", -0.14), ("anxious", -0.12), ("family-minded", -0.12), ("romantic", -0.1), ("outdoorsy", -0.1), ("generous", -0.06),
    };

    /// <summary>
    /// In the evening a character has its own idea of what to do, and that comes before weights: a book, the desk, whoever is at home.
    /// (They still go straight from the shift, on a free morning, or when nothing of their own is waiting.)
    /// </summary>
    internal static double Pull(string trait) => trait switch
    {
        "ambitious" => -45, "playful" or "anxious" => -36, "loner" or "romantic" => -32, "outdoorsy" or "bookish" => -26,
        "family-minded" or "generous" or "gossip" => -20, "lazy" => -15, _ => 0,
    };

    /// <summary>How taken they are with it, 0..1: a day's chance of wanting to go.</summary>
    static double Keen(World world, Agent agent)
    {
        var keen = 0.14 + Math.Min(0.16, Skills.Level(agent, "fitness") * 0.05) + agent.Traits.Sociability * 0.12 + (Life.Hash(world, agent.Id, "club-keen") - 0.5) * 0.24;
        foreach (var (trait, more) in TASTE) if (Disposition.Has(agent, trait)) keen += more;
        return Math.Clamp(keen, 0.03, 0.5);
    }

    /// <summary>Fit to go: fed, awake, of age, with the time for it before work, bed or an appointment, and the money.</summary>
    static bool Fits(World world, Agent agent)
    {
        if (Little(agent) || agent.Needs.Energy < LOOK_NEEDS || agent.Needs.Hunger < LOOK_FED) return false;
        var look = New(world, agent);
        if (!look && (agent.Needs.Hunger < SET_OUT_FED || agent.Needs.Energy < SET_OUT_NEEDS)) return false;
        var walk = Walk(agent);
        if (walk > 45 || Left(world) < LAST_ENTRY + walk) return false;
        if (!PaidUp(world, agent) && Upkeep.Purse(world, agent.HouseholdId) < DAY_MARKS * 5) return false;
        // (After work the evening is theirs at home too: supper, the plants, whoever is there.)
        return Spare(world, agent, (look ? LOOK : VISIT) + walk * 2 + (Commute.Today(world, agent) != null || !Grown.Is(agent) ? AT_HOME : 0));
    }

    /// <summary>Whether so many minutes are free before work, bed or an appointment.</summary>
    static bool Spare(World world, Agent agent, double minutes)
    {
        var now = world.Clock.Minute;
        if (Commute.Today(world, agent) is { } job && now < job.End)
        {
            if (now >= job.Start) return false;
            if (Commute.Plan(world, agent, job).LeaveBy - now < minutes) return false;
        }
        // (A school day is the pupils' work.)
        if (!Grown.Is(agent) && Upbringing.SchoolDay(world.Clock.Day) && now < 15.5 * 60) return false;
        return Rhythm.BedMinute(world, agent) - now >= minutes && !SocialStories.ReservedHour(world, agent);
    }

    /// <summary>The days most of them come (Tuesday, Thursday and Saturday), so that there is somebody to meet.</summary>
    static bool Regulars(double day) => Calendar.WeekdayIndex(day) is 1 or 3 or 5;

    /// <summary>Whoever has never trained there is curious, whatever day it is: a first visit each, and after that the usual days.</summary>
    static bool New(World world, Agent agent) => !world.Town!.Club!.Last.ContainsKey(agent.Id);

    /// <summary>Something on the lane they are welcome at is on or soon will be: that comes before an ordinary visit.</summary>
    static bool Expected(World world, Agent agent) => world.Town!.Events.Any((item) =>
        item.Day == world.Clock.Day && (item.State is "planned" or "on") && item.Kind is not ("club" or "school") &&
        (item.Invited == null || item.HostId == agent.Id || item.Invited.Contains(agent.Id)) &&
        world.Clock.Minute > item.Start - VISIT - 30 && world.Clock.Minute < item.End - 30);

    /// <summary>Today is a day they feel like it, and this is their time for it: the morning, or after work.</summary>
    static bool Wish(World world, Agent agent)
    {
        var club = world.Town!.Club!;
        var today = Works.Today(world);
        var last = club.Last.GetValueOrDefault(agent.Id, -9);
        if (last >= today) return false;
        var first = New(world, agent);
        var chance = Keen(world, agent) * (last == today - 1 ? 0.3 : 1) * (Regulars(today) || first ? 5.2 : 1.6);
        // Even someone with little taste for training may want a first look.
        if (first) chance = Math.Max(chance, 0.3);
        if (Life.Hash(world, agent.Id, "club-day", today) >= chance + (Weathers.WeatherOf(world).Wet ? 0.06 : 0)) return false;
        var minute = world.Clock.Minute;
        var job = Commute.Today(world, agent);
        var early = job != null ? job.Start >= 12 * 60 : Life.Hash(world, agent.Id, "club-hour", today) < (Disposition.Of(agent).Any((d) => Pull(d.Id) < -25) ? 0.8 : 0.35);
        return (early ? minute < 11.5 * 60 : minute >= (job != null ? 15 : 16.5) * 60 && minute < 19.5 * 60) && !Expected(world, agent);
    }

    /// <summary>What takes them there today, said to whoever asks. The same line is kept as why they chose it.</summary>
    static string Reason(World world, Agent agent)
    {
        if (AskOf(world, agent) is { } ask) return $"{Life.NameOf(world, ask.By)} asked them along";
        if (Evening(world)) return "The club evening is on";
        if (New(world, agent)) return "Curious what the Bellows is like";
        if (Weathers.WeatherOf(world).Wet) return "Somewhere dry to stretch their legs";
        if (Needs.MotiveLevelsOf(agent).Fun < 45) return "Wants to do something lively";
        if (Skills.Level(agent, "fitness") >= 2) return "Likes to keep fit";
        return agent.Needs.Social < 55 ? "Good company to train in" : "Feels like moving";
    }

    static ClubAsk? AskOf(World world, Agent agent) =>
        world.Town!.Club!.Asked.TryGetValue(agent.Id, out var ask) && ask.Until >= Life.Now(world) ? ask : null;

    /// <summary>Straight from the shift, rather than home and out again.</summary>
    internal static bool AfterWork(World world, Agent agent) =>
        On(world) && !world.LifeOff && agent.Life != null && Autonomy.Full(agent) && IsOpen(world) && Wish(world, agent) && Fits(world, agent) && !Wilting(world, agent);

    /// <summary>The plant at home comes first: it is seen to on a quiet evening, and this would take that evening. (Asked only of someone about to go.)</summary>
    static bool Wilting(World world, Agent agent) => world.Objects.Any((obj) => obj.ChunkId == agent.HomeChunkId && Plants.Thirsty(world, obj));

    /// <summary>On the way there, or in.</summary>
    internal static bool Bound(World world, Agent agent) =>
        On(world) && (VisitOf(world, agent) != null || agent.Channels?.Posture is { Type: "go", Next.Label: GO });

    /// <summary>Nobody strolls in by chance.</summary>
    internal static bool OffLimits(Agent agent, double x, double z) =>
        ClubPlan.Stands && ClubPlan.Within(x, z, 0.3) && !ClubPlan.Within(agent.X, agent.Z);

    internal static void Begin(World world, Agent agent, Intent intent)
    {
        if (!On(world)) return;
        if (intent.OfferId == WAIT_ID)
        {
            if (VisitOf(world, agent) is { } visit) visit.Waited += STEP_WAIT;
            Actions.StandBy(world, agent, STEP_WAIT, WAIT);
            return;
        }
        if (Actions.WalkIn(world, agent, ClubPlan.Inside, GO) && !Played(agent) && AskOf(world, agent) == null) BringSomeone(world, agent);
    }

    /// <summary>Now and then they ask a friend along, who weighs it like anything else.</summary>
    static void BringSomeone(World world, Agent agent)
    {
        if (Life.Hash(world, agent.Id, "club-ask", world.Clock.Day) >= 0.4 + agent.Traits.Sociability * 0.5) return;
        Agent? friend = null;
        var most = 15.0;
        foreach (var other in world.Agents)
        {
            if (other == agent || Played(other) || Bound(world, other) || !Autonomy.Full(other) || Relationships.IsBusy(other)) continue;
            var fond = SocialModel.Feelings(world, other.Id, agent.Id).Friendship;
            if (fond <= most || world.Town!.Club!.Last.GetValueOrDefault(other.Id, -1) == Works.Today(world)) continue;
            if (SocialStories.NeedsSpace(world, other, agent) || !Fits(world, other)) continue;
            (friend, most) = (other, fond);
        }
        if (friend != null) world.Town!.Club!.Asked[friend.Id] = new ClubAsk { By = agent.Id, Until = Life.Now(world) + 40 };
    }

    /// <summary>In at the door.</summary>
    internal static void Arrived(World world, Agent agent)
    {
        if (!On(world) || VisitOf(world, agent) != null || !ClubPlan.Within(agent.X, agent.Z)) return;
        if (Refuses(world, agent) is { } sorry)
        {
            Keep(world, agent, sorry, null, 12, -0.1);
            return;
        }
        Enter(world, agent, AskOf(world, agent));
    }

    // ---- choosing

    /// <summary>From <see cref="Decisions.ChooseIntent"/>: going there, or inside, the next thing to do.</summary>
    internal static void Offer(World world, Agent agent, Action<double, Intent> consider)
    {
        if (!On(world) || world.LifeOff || agent.Life == null || !IsOpen(world)) return;
        if (VisitOf(world, agent) is { } visit)
        {
            if (ClubPlan.Within(agent.X, agent.Z, 0.4) && (!Little(agent) || Evening(world))) Next(world, agent, visit, consider);
            return;
        }
        if (Little(agent) && !Evening(world)) return;
        if (Evening(world) && ClubPlan.Within(agent.X, agent.Z))
        {
            Sit(world, agent, 58, consider);
            return;
        }
        if (Left(world) < LAST_ENTRY || !Autonomy.Full(agent)) return;
        var asked = AskOf(world, agent) != null;
        if (!asked && !Wish(world, agent) || !Fits(world, agent) || Wilting(world, agent)) return;
        consider(asked ? 104 : (New(world, agent) ? 100 : 88) + (100 - Needs.MotiveLevelsOf(agent).Fun) * 0.15, new Intent { Type = "fun", OfferId = GO_ID });
    }

    static IEnumerable<SimObject> Free(World world, Agent agent) => world.Objects.Where((obj) =>
        Is(obj) && obj.Unreachable != true && (string.IsNullOrEmpty(obj.OccupantId) || obj.OccupantId == agent.Id) &&
        !ObjectActions.ReservedBy(world, obj.Id, agent.Id) && !Headway.Avoids(world, agent, obj.Id));

    static void Next(World world, Agent agent, ClubVisit visit, Action<double, Intent> consider)
    {
        var left = Left(world);
        var hurried = left < 20 || Life.Now(world) - visit.Since > VISIT_MOST || !Spare(world, agent, 20 + Walk(agent));
        var fit = agent.Needs.Energy >= TRAIN_NEEDS && agent.Needs.Hunger >= TRAIN_NEEDS;
        var free = Free(world, agent).ToList();
        if (visit.Done < visit.Goal && fit && !hurried && visit.Waited < WAIT_MOST)
        {
            // (Straight from the shift: a bite at the counter first.)
            if (visit.Done == 0 && agent.Needs.Hunger < PECKISH && Upkeep.Purse(world, agent.HouseholdId) >= 30 && free.FirstOrDefault((obj) => obj.Kind == "clubbar") is { } counter)
            {
                consider(130, Intent.Use("fun", counter.Id, "club-snack"));
                return;
            }
            // (Both lockers taken: they train in what they have on. Waiting for one cost some the whole visit.)
            if (!visit.Changed && visit.Done == 0 && agent.Wearing.Occasion != "active" && free.FirstOrDefault((obj) => obj.Kind == "clublocker") is { } locker)
            {
                consider(128, Intent.Use("fun", locker.Id, "club-change"));
                return;
            }
            if (visit.Done >= 1 && !visit.Drank)
            {
                var snack = agent.Needs.Hunger < 55 && Upkeep.Purse(world, agent.HouseholdId) >= 30;
                // (Water is at hand beside the machines too.)
                var drink = snack ? null : free.FirstOrDefault((obj) => obj.Kind == "clubcooler");
                if ((drink ?? free.FirstOrDefault((obj) => obj.Kind == "clubbar")) is { } at)
                {
                    consider(122, Intent.Use("fun", at.Id, snack ? "club-snack" : "club-water"));
                    return;
                }
            }
            // The one they like best today of those free and not done yet, beside a friend if there is one.
            var set = Workouts.ALL.Where((row) => !visit.On.Contains(row.Fixture) && Workouts.Suits(agent, row))
                .SelectMany((row) => free.Where((obj) => ObjectActions.FixtureOf(obj) == row.Fixture).Select((obj) => (Row: row, Obj: obj)))
                .OrderByDescending((pair) => Life.Hash(world, agent.Id, pair.Row.OfferId, world.Clock.Day) + (Beside(world, agent, visit, pair.Obj) ? 0.35 : 0))
                .ThenBy((pair) => pair.Obj.Id, StringComparer.Ordinal).FirstOrDefault();
            if (set.Obj != null) consider(120, Intent.Use("fun", set.Obj.Id, set.Row.OfferId));
            else consider(116, new Intent { Type = "fun", OfferId = WAIT_ID });
            return;
        }
        if (visit.Done > 0 && !visit.Showered)
        {
            if (free.FirstOrDefault((obj) => obj.Kind == "shower") is { } shower)
                consider(124, Intent.Use("wash", shower.Id, ObjectActions.OffersFor(shower)[0].Id));
            else if (visit.Waited < WAIT_MOST * 2 && left > 25) consider(116, new Intent { Type = "fun", OfferId = WAIT_ID });
            return;
        }
        // Back into their own things before they sit down or go. (With no time for it, or nowhere, they change on the way out.)
        if (InKit(world, agent) && left > 6)
        {
            if (free.FirstOrDefault((obj) => obj.Kind == "clublocker") is { } locker)
            {
                consider(126, Intent.Use("fun", locker.Id, "club-back"));
                return;
            }
            if (visit.Waited < WAIT_MOST * 2 && !hurried)
            {
                consider(116, new Intent { Type = "fun", OfferId = WAIT_ID });
                return;
            }
        }
        if (visit.Lounged || hurried || !fit) return;
        if (visit.With.Count == 0 && Life.Hash(world, agent.Id, "club-stay", world.Clock.Day) > agent.Traits.Sociability) return;
        Sit(world, agent, 74, consider);
    }

    /// <summary>
    /// Someone who has paid and begun carries it through to the shower. The steps of the visit are all they weigh then,
    /// unless they are really hungry or worn out (a promise to be somewhere is asked before this). Null: weigh everything.
    /// </summary>
    internal static List<ScoredIntent>? Steps(World world, Agent agent, List<ScoredIntent> options)
    {
        if (!On(world) || VisitOf(world, agent) is not { } visit || !ClubPlan.Within(agent.X, agent.Z, 0.4)) return null;
        if (agent.Needs.Hunger < PRESSING || agent.Needs.Energy < PRESSING || visit.Done >= visit.Goal && visit.Showered && !InKit(world, agent)) return null;
        var steps = options.Where((option) => (option.Intent.OfferId == WAIT_ID || option.Intent.ObjectId?.StartsWith("club-", StringComparison.Ordinal) == true)).ToList();
        return steps.Count > 0 ? steps : null;
    }

    static bool Beside(World world, Agent agent, ClubVisit visit, SimObject obj) => world.Agents.Any((other) =>
        other != agent && (other.Id == visit.By || VisitOf(world, other)?.By == agent.Id) && Math.Abs(other.X - obj.X) + Math.Abs(other.Z - obj.Z) < 3);

    /// <summary>In the lounge: one of the things to do there, or somebody to talk to.</summary>
    static void Sit(World world, Agent agent, double score, Action<double, Intent> consider)
    {
        var purse = Upkeep.Purse(world, agent.HouseholdId);
        foreach (var obj in Free(world, agent))
        {
            var id = obj.Kind switch
            {
                "sofa" => ObjectActions.OffersFor(obj).FirstOrDefault((offer) => offer.Verb == "sit")?.Id,
                "clubchair" => "club-chess",
                "clubfloor" => "club-dance",
                "clubstool" => "club-perch",
                "clubboard" => "club-notices",
                "clubbar" => purse < 30 ? "club-water" : agent.Needs.Hunger < 62 ? "club-snack" : "club-drink",
                _ => null,
            };
            // (Nobody comes in for the board alone: it is read in passing, on a day when little else calls.)
            if (id != null) consider((id == "club-notices" ? score - 8 : score) + Life.Hash(world, agent.Id, id, world.Clock.Day) * 14 - Decisions.Staleness(world, agent, obj.Id), Intent.Use("fun", obj.Id, id));
        }
        foreach (var other in world.Agents)
        {
            if (other == agent || agent.SocialCooldown > 0 || !ClubPlan.Within(other.X, other.Z) || Relationships.IsBusy(other) || SocialStories.NeedsSpace(world, agent, other)) continue;
            consider(score + (100 - agent.Needs.Social) * 0.2, new Intent { Type = "seek", PartnerId = other.Id });
        }
    }

    /// <summary>Why they chose it, where it is the club's to say.</summary>
    internal static string? WhyOf(World world, Agent agent, Intent intent, SimObject? piece)
    {
        if (!On(world)) return null;
        if (intent.OfferId == GO_ID) return Reason(world, agent);
        if (intent.OfferId == WAIT_ID) return "Somebody else is on it";
        if (!Is(piece)) return null;
        return intent.OfferId switch
        {
            "club-change" => "Changing before the first set",
            "club-back" => "Back into their own clothes",
            "club-water" => "Thirsty",
            "club-snack" => "Peckish",
            "club-notices" => "Seeing what is on this week",
            "club-drink" or "club-chess" or "club-dance" or "club-perch" => "Staying a while in good company",
            _ => piece!.Kind switch { "shower" => "Washing off the workout", "sofa" => "Catching their breath", _ => VisitOf(world, agent)?.Why ?? "Feels like moving" },
        };
    }

    // ---- inside

    /// <summary>At one of its pieces in their training things: they keep them on until they change back.</summary>
    internal static bool Active(World world, Agent agent, Action action) =>
        action.ObjectId?.StartsWith("club-", StringComparison.Ordinal) == true && agent.Wearing.Occasion == "active";

    /// <summary>A use of one of its pieces is over (a set's own effect is <see cref="Workouts.Done"/>).</summary>
    internal static void Finished(World world, Agent agent, SimObject obj, string clip, string? label)
    {
        if (label == NOTICES && agent.Role == "player") Actions.Notify(world, Notices(world, agent));
        if (label == BACK && On(world)) ChangeBack(world, agent);
        if (!On(world) || VisitOf(world, agent) is not { } visit)
        {
            if (label == JOIN) Join(world, agent);
            else if (label == PAY && !PaidUp(world, agent)) PayDay(world, agent);
            return;
        }
        if ((Workouts.Of(label)?.Fixture ?? (label == Crafts.EXERCISE ? "mat" : null)) is { } trained)
        {
            visit.Done += 1;
            visit.Showered = false;
            if (!visit.On.Contains(trained)) visit.On.Add(trained);
            Alongside(world, agent, visit);
            if (visit.Done >= 2 && !visit.Drank) Life.AddMoodlet(world, agent, "thirsty", "Thirsty", -2, "tense", 60);
            return;
        }
        var side = agent.Motives ??= Needs.StartingMotives(agent.Needs);
        switch (label)
        {
            case PAY:
                if (!PaidUp(world, agent)) PayDay(world, agent);
                break;
            case JOIN:
                if (!Member(world, agent)) Join(world, agent);
                break;
            case CHANGE:
                visit.Changed = true;
                Change(world, agent);
                break;
            case BACK:
                break;
            case WATER or DRINK or SNACK:
                visit.Drank = visit.Done > 0;
                agent.Life!.Moodlets.RemoveAll((mood) => mood.Id == "thirsty");
                side.Comfort = Needs.ClampNeed((side.Comfort ?? 50) + 4);
                if (label == DRINK && Link.SpendPurse(world, agent, DRINK_MARKS, ID, "club-drink")) side.Fun = Needs.ClampNeed(side.Fun + 5);
                if (label == SNACK && Link.SpendPurse(world, agent, SNACK_MARKS, ID, "club-snack")) agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + 16);
                visit.Lounged |= visit.Done > 0 && (label != WATER || visit.Done >= visit.Goal) || visit.Goal == 0;
                break;
            case PERCH or NOTICES:
                visit.Lounged = true;
                break;
            case CHESS or DANCE:
                visit.Lounged = true;
                if (label == CHESS) side.Fun = Needs.ClampNeed(side.Fun + 12);
                Alongside(world, agent, visit);
                break;
            default:
                if (obj.Kind == "shower") visit.Showered = true;
                if (obj.Kind == "sofa") visit.Lounged = true;
                break;
        }
    }

    /// <summary>What the board has to say: what is on in the days to come, for anybody or for them.</summary>
    internal static string Notices(World world, Agent agent)
    {
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var on = world.Town!.Events.Where((item) => item.State is "planned" or "on" && item.Day < world.Clock.Day + 7 && item.Day * 1440 + item.End > now &&
                (item.Invited == null || item.HostId == agent.Id || item.Invited.Contains(agent.Id)))
            .OrderBy((item) => item.StartsAt).Take(3).Select((item) => item.State == "on" ? $"{item.Title}, on now" : $"{item.Title} {Happenings.When(world, item)}").ToList();
        return on.Count > 0 ? "On the board: " + string.Join("; ", on) : "Nothing new on the board";
    }

    /// <summary>Those at it close by, get to know each other: a little each set, and a memory the first time.</summary>
    static void Alongside(World world, Agent agent, ClubVisit visit)
    {
        foreach (var other in world.Agents)
        {
            if (other == agent || VisitOf(world, other) is not { } theirs || other.Action?.Type != "use" || JsMath.Hypot(other.X - agent.X, other.Z - agent.Z) > 7) continue;
            var before = SocialModel.Feelings(world, agent.Id, other.Id).Familiarity;
            SocialModel.Nudge(world, agent.Id, other.Id, ("familiarity", 2), ("friendship", 1.5));
            SocialModel.Nudge(world, other.Id, agent.Id, ("familiarity", 2), ("friendship", 1.5));
            if (!visit.With.Contains(other.Id)) Relationships.ShiftAffinity(world, agent.Id, other.Id, 5);
            agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 3);
            if (visit.With.Contains(other.Id)) continue;
            visit.With.Add(other.Id);
            if (!theirs.With.Contains(agent.Id)) theirs.With.Add(agent.Id);
            Link.NoteMeeting(world, agent.Id, other.Id);
            var met = before < 12;
            foreach (var (me, them) in new[] { (agent, other), (other, agent) })
                Keep(world, me, met ? $"Got to know {Life.First(them)} at the Bellows" : $"Trained at the Bellows with {Life.First(them)}", new List<string> { them.Id }, met ? 30 : 18, 0.4);
        }
    }

    /// <summary>Once a sim minute: visits that are over, and closing time.</summary>
    internal static void Tick(World world)
    {
        if (!On(world)) return;
        var club = world.Town!.Club!;
        if (club.In.Count > 0)
        {
            foreach (var id in club.In.Keys.ToList())
            {
                var agent = Life.Find(world, id);
                if (agent == null || !ClubPlan.Within(agent.X, agent.Z, 0.4) && agent.Channels?.Posture is not { Type: "go", Next.ObjectId: { } to } ||
                    agent.Channels?.Posture is { Type: "go", Next.ObjectId: { } far } && !ClubPlan.Within(agent.X, agent.Z, 0.4) && !far.StartsWith("club-", StringComparison.Ordinal))
                    Left(world, club, id, agent);
            }
        }
        // Whoever left in their training things has changed by the time they are in the street, wherever they go next.
        if (club.Kit.Count > 0)
            foreach (var id in club.Kit.Keys.ToList())
            {
                if (Life.Find(world, id) is not { } agent || agent.Wearing.Occasion != "active") club.Kit.Remove(id);
                else if (!club.In.ContainsKey(id) && !ClubPlan.Within(agent.X, agent.Z, 0.4)) ChangeBack(world, agent);
            }
        if (club.Asked.Count > 0)
            foreach (var id in club.Asked.Where((row) => row.Value.Until < Life.Now(world)).Select((row) => row.Key).ToList()) club.Asked.Remove(id);
        var past = world.Clock.Minute - Hours(world.Clock.Day).Closes;
        if (past is < 0 or > 60) return;
        foreach (var agent in world.Agents)
            if (ClubPlan.Within(agent.X, agent.Z) && (agent.Story ?? 0) == 0) SeeOut(world, agent);
    }

    static void SeeOut(World world, Agent agent)
    {
        // (Already on the way out, or home.)
        if (agent.Channels?.Posture is { Type: "go", Next.Type: not "talk" } walk && (walk.Next?.ObjectId == null || !walk.Next.ObjectId.StartsWith("club-", StringComparison.Ordinal))) return;
        if (agent.Role == "player") Actions.Notify(world, "The Bellows is closing for the night");
        SocialModel.DropMember(world, agent.Id);
        Drop(world, agent);
        // (Nobody led them out by hand, even if they had not yet chosen what to do next.)
        if (agent.Role == "player" && agent.Life != null && Autonomy.Acts(agent)) agent.Life.SelfDirected = true;
        Actions.WalkIn(world, agent, ClubPlan.Outside, OUT);
        // (A walk to nowhere in particular is thought over at once. Whoever had a friend beside them turned back to them, was
        // seen out again the next minute, and turned back again, for the whole hour.)
        agent.ThinkAt = Math.Max(agent.ThinkAt, Life.Now(world) + OUT_FIRST);
        agent.SocialCooldown = Math.Max(agent.SocialCooldown, OUT_FIRST);
    }

    /// <summary>Whatever they were at ends. Someone living their own day still does: led by hand they would walk at the hand's pace, an hour and a half to the door at full speed.</summary>
    internal static void Drop(World world, Agent agent)
    {
        var self = agent.Life?.SelfDirected;
        Actions.CancelAction(world, agent);
        if (agent.Life != null) agent.Life.SelfDirected = self;
    }

    static void Left(World world, ClubState club, string id, Agent? agent)
    {
        var visit = club.In[id];
        club.In.Remove(id);
        if (agent == null) return;
        // (They came to train and used nothing at all there: the day is not charged.)
        if (visit is { Used: false, Done: 0, Goal: > 0, Paid: true } && !Member(world, agent) && club.Paid.Remove(id)) Link.DepositWage(world, agent, DAY_MARKS);
        if (visit.Done == 0) return;
        // (It took their evening, and an evening at home would have left them content.)
        if (visit.Done >= visit.Goal) (agent.Motives ??= Needs.StartingMotives(agent.Needs)).Fun = Needs.ClampNeed(agent.Motives.Fun + GOOD_SESSION);
        var with = visit.With.Count > 0 ? $" with {string.Join(" and ", visit.With.Take(2).Select((other) => Life.NameOf(world, other)))}" : "";
        Keep(world, agent, $"A good session at the Bellows{with}", visit.With.Count > 0 ? visit.With.Take(3).ToList() : null, 20, 0.4);
        if (visit.With.Count > 0) Town.Post(world, "life", $"{Life.First(agent)} trained at the Bellows{with}", visit.With.Prepend(id).Take(4).ToList());
    }

    // ---- asking somebody along

    internal static bool MayAsk(World world, Agent actor, Agent target) =>
        On(world) && !world.LifeOff && actor.Life != null && target.Life != null && Left(world) >= LAST_ENTRY && !Little(actor) && !Little(target) &&
        VisitOf(world, target) == null && SocialModel.PostureOf(target) is not ("sleep" or "wash" or "work") && target.Action?.Type is not ("shift" or "ride") &&
        SocialModel.Feelings(world, target.Id, actor.Id).Friendship >= 15;

    internal static SocialReply Answer(World world, Agent target)
    {
        var name = Life.First(target);
        if (target.Needs.Energy < SET_OUT_NEEDS) return SocialReply.Refuse($"{name} is too tired to train.") with { Busy = true };
        if (target.Needs.Hunger < SET_OUT_NEEDS) return SocialReply.Refuse($"{name} needs to eat first.") with { Busy = true };
        return Fits(world, target) ? SocialReply.Accept($"{name} fetches their things.") : SocialReply.Refuse($"{name} hasn't the time today.") with { Busy = true };
    }

    /// <summary>They said yes: both walk there.</summary>
    internal static SocialResult SetOut(World world, Agent actor, Agent target, string line)
    {
        world.Town!.Club!.Asked[target.Id] = new ClubAsk { By = actor.Id, Until = Life.Now(world) + 60 };
        foreach (var agent in new[] { actor, target })
        {
            SocialModel.DropMember(world, agent.Id);
            if (ClubPlan.Within(agent.X, agent.Z)) continue;
            Drop(world, agent);
            Begin(world, agent, new Intent { Type = "fun", OfferId = GO_ID });
        }
        return new SocialResult(line, actor.Role == "player", false, new List<string>(), new List<SocialMove>());
    }
}
