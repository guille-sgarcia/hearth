using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hearth.Sim;

public sealed class Person
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "resident";
    public string HouseholdId { get; set; } = "";
    public string HomeChunkId { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }
    public int Story { get; set; }
    public Needs Needs { get; set; } = new();
    public Motives Motives { get; set; } = new();
    public string NeedSet { get; set; } = "wellbeing";
    public Traits Traits { get; set; } = new();
    public double Money { get; set; }
    public double AgeYears { get; set; }
    public string LifeStage { get; set; } = "adult";
    public List<MemoryNote> Memory { get; set; } = [];
    public double SocialCooldown { get; set; }
    public double ThinkAt { get; set; }
    public Act? Action { get; set; }
    public string LastAct { get; set; } = "";
    public DawnNote? Dawn { get; set; }
    public List<Goal> Goals { get; set; } = [];
    public Emotion Emotion { get; set; } = new();
    public string Carried { get; set; } = "";
    public Dictionary<string, double> RecentUse { get; set; } = [];
    public Look Look { get; set; } = new();
    public List<Skill> Skills { get; set; } = [];
    public CommuteTrip? Commute { get; set; }
}

public sealed class Bond
{
    public string A { get; set; } = "";
    public string B { get; set; } = "";
    public double Affinity { get; set; }
    public int Talks { get; set; }
}

public sealed class Home
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string HomeChunkId { get; set; } = "";
    public List<string> MemberIds { get; set; } = [];
    public string Tenure { get; set; } = "rent";
}

public sealed class Visit
{
    public string GuestId { get; set; } = "";
    public string HostHouseholdId { get; set; } = "";
}

public sealed class Control
{
    public double WishX { get; set; }
    public double WishZ { get; set; }
    public int WishStory { get; set; }
    public bool Interact { get; set; }
    public bool HasWish { get; set; }
    public int UseIndex { get; set; }
    public string UseTarget { get; set; } = "";
    public string Notice { get; set; } = "";
}

public sealed record PlayerOffer(string TargetId, string TargetLabel, string OfferId, string Label);

public sealed class FloorSpan
{
    public string Id { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public double Ax { get; set; }
    public double Az { get; set; }
    public double Bx { get; set; }
    public double Bz { get; set; }
    public int Story { get; set; }
    public string Finish { get; set; } = "oak";
}

public sealed class WallSpan
{
    public string Id { get; set; } = "";
    public string HouseholdId { get; set; } = "";
    public double Ax { get; set; }
    public double Az { get; set; }
    public double Bx { get; set; }
    public double Bz { get; set; }
    public double Height { get; set; } = Rules.StoryHeight;
    public int Story { get; set; }
}

public sealed class BuildEdit
{
    public string Kind { get; set; } = "";
    public FloorSpan? Floor { get; set; }
    public WallSpan? Wall { get; set; }
}

public sealed class BuildingState
{
    public List<FloorSpan> Floors { get; set; } = [];
    public List<WallSpan> Walls { get; set; } = [];
    public List<BuildEdit> Undo { get; set; } = [];
    public List<BuildEdit> Redo { get; set; } = [];
    public int Revision { get; set; }
}

public sealed class World
{
    public int SchemaVersion { get; set; } = Rules.SchemaVersion;
    public int Seed { get; set; } = 1;
    public uint Rng { get; set; } = 1;
    public Clock Clock { get; set; } = new();
    public double AgeYearsPerDay { get; set; } = Rules.YearsPerDay;
    public List<Person> Agents { get; set; } = [];
    public List<Prop> Objects { get; set; } = [];
    public List<Bond> Relationships { get; set; } = [];
    public List<Home> Households { get; set; } = [];
    public List<Visit> Visits { get; set; } = [];
    public Control Control { get; set; } = new();
    public string MoneyMode { get; set; } = "simple";
    public List<string> ShiftRun { get; set; } = [];
    public Dictionary<string, double> ShiftBank { get; set; } = [];
    public BuildingState Building { get; set; } = new();
    public List<DutyPost> Duties { get; set; } = [];
    public List<Feeling> Feelings { get; set; } = [];
    public double ShopBank { get; set; }
}

public static class Lane
{
    public static World Create(int seed = 1)
    {
        var world = new World
        {
            Seed = seed,
            Rng = (uint)seed == 0 ? 1 : (uint)seed,
            Clock = new Clock { Day = 1, Minute = 9 * 60 + 24, TimeScale = Rules.DefaultTimescale },
            Households =
            [
                new Home { Id = "ash", Name = "Ash House", HomeChunkId = "ash-house", MemberIds = ["mira", "jonah"], Tenure = "rent" },
                new Home { Id = "birch", Name = "Birch House", HomeChunkId = "birch-house", MemberIds = ["adele", "ren"], Tenure = "rent" },
                new Home { Id = "maple", Name = "Maple House", HomeChunkId = "maple-house", MemberIds = ["nia"], Tenure = "own" },
                new Home { Id = "cedar", Name = "Cedar House", HomeChunkId = "cedar-house", MemberIds = ["soren"], Tenure = "own" },
                new Home { Id = "willow", Name = "Willow House", HomeChunkId = "willow-house", MemberIds = ["maren"], Tenure = "own" },
                new Home { Id = "moss", Name = "Moss House", HomeChunkId = "moss-house", MemberIds = ["tess"], Tenure = "own" },
                new Home { Id = "orchard", Name = "Orchard House", HomeChunkId = "orchard-house", MemberIds = ["hugo"], Tenure = "own" },
            ],
            Objects = Catalog.TemplateObjects(),
            Relationships =
            [
                Bond("adele", "mira", 18, 1),
                Bond("jonah", "mira", 46, 4),
                Bond("mira", "ren", 14, 0),
                Bond("adele", "jonah", 22, 1),
                Bond("jonah", "ren", 16, 0),
                Bond("adele", "ren", 11, 0),
                Bond("nia", "soren", 14, 1),
                Bond("maren", "soren", 11, 0),
                Bond("maren", "tess", 18, 1),
                Bond("hugo", "tess", 9, 0),
                Bond("hugo", "nia", 16, 1),
            ],
            Visits =
            [
                new Visit { GuestId = "adele", HostHouseholdId = "ash" },
                new Visit { GuestId = "ren", HostHouseholdId = "ash" },
            ],
        };
        world.Agents =
        [
            Person(world, "mira", "Mira Ellison", "player", "ash", 12.9, 6.45, -1.752, 72, 78, 64, 70, 0.55, 0.62, false, 0.58, 0.5, 24),
            Person(world, "jonah", "Jonah Ellison", "resident", "ash", 24.0, 1.05, -0.87, 38, 74, 58, 66, 0.86, 0.34, false, 0.88, 0.24, 18),
            Person(world, "adele", "Adele Voss", "resident", "birch", 7.1, 10.05, 0, 70, 76, 62, 34, 0.36, 0.92, false, 0.2, 0.9, 42),
            Person(world, "ren", "Ren Park", "resident", "birch", 21.15, 4.55, 0.9, 64, 68, 36, 60, 0.48, 0.4, true, 0.74, 0.36, 15),
            Person(world, "nia", "Nia Calder", "resident", "maple", 10, -16, Math.PI, 70, 74, 52, 64, 0.42, 0.58, false, 0.4, 0.66, 22),
            Person(world, "soren", "Soren Hale", "resident", "cedar", -27.2, 9.2, Math.PI, 62, 70, 48, 40, 0.35, 0.72, false, 0.55, 0.4, 18),
            Person(world, "maren", "Maren Holt", "resident", "willow", -13.2, -16.5, 0, 66, 58, 44, 36, 0.28, 0.8, true, 0.33, 0.7, 27),
            Person(world, "tess", "Tess Quinn", "resident", "moss", -29.2, -15.2, 0, 74, 72, 40, 48, 0.7, 0.64, false, 0.36, 0.78, 31),
            Person(world, "hugo", "Hugo Pell", "resident", "orchard", 25.2, -15.4, 0, 68, 66, 55, 32, 0.22, 0.84, false, 0.48, 0.6, 16),
        ];
        var opened = world.Clock.Day * 1440 + world.Clock.Minute;
        foreach (var person in world.Agents)
        {
            person.Motives = Rules.StartingMotives(person.Needs);
            person.NeedSet = person.Role == "player" ? "simple" : "wellbeing";
            Rules.SeedGoals(person, opened);
            person.Emotion = Rules.ReadEmotion(person);
        }
        LookOf(world, "mira", 0.48, "#e2ab85", "long", "#b5522a", "#c8202c", "#4a5a7a");
        LookOf(world, "jonah", 0.72, "#efc4a4", "sidepart", "#d9a860", "#2f6f8f", "#4b4f44");
        LookOf(world, "adele", 0.30, "#94603c", "bob", "#17120f", "#f4f1ec", "#2c3e6b");
        LookOf(world, "ren", 0.50, "#e8c4a4", "crop", "#3a2619", "#f0c94a", "#4a5a7a");
        LookOf(world, "nia", 0.58, "#c48862", "pony", "#1c140f", "#6e8f72", "#3d342c");
        LookOf(world, "soren", 0.62, "#d7a57a", "crop", "#3a2618", "#6a8f4a", "#4a4034");
        LookOf(world, "maren", 0.44, "#e8c4a4", "long", "#6b3a28", "#c47a52", "#3d342c");
        LookOf(world, "tess", 0.36, "#c48862", "bob", "#1c140f", "#f4f1ea", "#5e8a84");
        LookOf(world, "hugo", 0.55, "#efc4a4", "sidepart", "#2a241c", "#3e4c66", "#c4a574");
        var jonah = world.Agents.First(agent => agent.Id == "jonah");
        jonah.Action = new Act
        {
            Type = "go",
            Waypoints = [new Point { X = 21.2, Z = 3.3 }],
            Next = "idle",
        };
        jonah.ThinkAt = 1 * 1440 + 9 * 60 + 80;
        var adele = world.Agents.First(agent => agent.Id == "adele");
        adele.Action = new Act
        {
            Type = "use", ObjectId = "ash-sofa", Verb = "sit", Clip = "sit", Label = "Sit", Remaining = 40, Stage = "hold",
        };
        var sofa = world.Objects.FirstOrDefault(item => item.Id == "ash-sofa");
        if (sofa != null) sofa.OccupantId = adele.Id;
        var ren = world.Agents.First(agent => agent.Id == "ren");
        ren.Action = new Act { Type = "talk", PartnerId = "adele", Remaining = 25, Label = "Talk" };
        return world;
    }

    public static double Affinity(World world, string a, string b)
    {
        var bond = FindBond(world, a, b);
        return bond?.Affinity ?? 0;
    }

    public static double ShiftAffinity(World world, string a, string b, double delta)
    {
        var (lo, hi) = a.CompareTo(b) <= 0 ? (a, b) : (b, a);
        var bond = world.Relationships.FirstOrDefault(item => item.A == lo && item.B == hi);
        if (bond == null)
        {
            bond = new Bond { A = lo, B = hi };
            world.Relationships.Add(bond);
        }
        bond.Affinity = Math.Max(-100, Math.Min(100, bond.Affinity + delta));
        if (delta > 0) bond.Talks += 1;
        return bond.Affinity;
    }

    public static bool WillAcceptTalk(World world, Person guest, Person host) =>
        TalkBlock(world, guest, host) == null;

    public static string? TalkBlock(World world, Person guest, Person host)
    {
        if (IsBusy(host)) return "busy";
        if (host.Needs.Energy < 18) return "energy under 18";
        if (host.Needs.Hunger < 16) return "hunger under 16";
        var affinity = Affinity(world, guest.Id, host.Id);
        if (affinity >= 48) return null;
        if (host.Needs.Social < 48) return null;
        if (affinity < 8 && host.Needs.Social > 55) return "affinity under 8 with social above 55";
        return host.Needs.Social < 70 ? null : "social at least 70";
    }

    public static Person? SwitchPlayed(World world)
    {
        var current = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (current == null) return null;
        var home = world.Households.FirstOrDefault(item => item.Id == current.HouseholdId);
        if (home == null) return current;
        var members = new List<Person>();
        foreach (var id in home.MemberIds)
        {
            var member = world.Agents.FirstOrDefault(agent => agent.Id == id);
            if (member != null) members.Add(member);
        }
        var index = members.FindIndex(agent => agent.Id == current.Id);
        if (index < 0 || members.Count < 2) return current;
        var next = members[(index + 1) % members.Count];
        FreeSeat(world, current);
        current.Role = "resident";
        current.NeedSet = "wellbeing";
        BeginIntent(world, current, ChooseIntent(world, current));
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        if (current.Action is { Type: "go", Next: "idle" }) current.ThinkAt = now + 3;
        FreeSeat(world, next);
        next.Action = null;
        next.Role = "player";
        next.NeedSet = "simple";
        next.ControlClear(world);
        return next;
    }

    public static bool IsBusy(Person person)
    {
        var action = person.Action;
        if (action == null) return false;
        if (action.Type is "use" or "shift" or "talk") return true;
        if (action.Type == "go" && action.Next is "use" or "shift" or "visit" or "talk") return true;
        return false;
    }

    public static bool MayEnter(World world, Person person, Prop prop)
    {
        if (!prop.ChunkId.EndsWith("-house", StringComparison.Ordinal)) return true;
        if (prop.ChunkId == person.HomeChunkId) return true;
        var host = world.Households.FirstOrDefault(home => home.HomeChunkId == prop.ChunkId);
        return host != null && world.Visits.Any(visit => visit.GuestId == person.Id && visit.HostHouseholdId == host.Id);
    }

    public static Intent ChooseIntent(World world, Person person)
    {
        if (person.Role == "player") return new Intent { Type = "wander" };
        if (person.Carried == "food")
            return new Intent { Type = "eat", ObjectId = TableFor(world, person)?.Id ?? "", OfferId = "eat" };
        var plan = Rules.DayPlan(world.Clock.Day, world.Clock.Minute);
        var night = Rules.IsNight(world.Clock.Minute);
        var workHours = !plan.Weekend && Rules.IsDayWork(world.Clock.Minute);
        var full = Rules.NeedSetOf(person) == "wellbeing";
        var emotion = Rules.ReadEmotion(person);
        person.Emotion = emotion;
        var lean = Rules.MorningWindow(world.Clock.Minute) ? Rules.MorningLean(world.Seed, world.Clock.Day, person.Id) : default;
        var options = new List<(double Score, Intent Intent)>();

        double Adjust(double score, Intent intent)
        {
            var total = score + Personality(person, intent.Type, night) + EmotionBias(emotion, intent.Type) + Rules.GoalBias(person, intent.Type);
            if (person.LastAct == intent.Type) total -= 9;
            if (lean.Up != null && intent.Type == lean.Up) total += 4;
            if (lean.Down != null && intent.Type == lean.Down) total -= 3;
            return total;
        }

        void Consider(double score, Intent intent)
        {
            var stop = StopOf(intent);
            if (stop != null) score -= RepeatedMorning(world, person, intent.Type, stop);
            var at = AimOf(world, person, intent);
            if (at != null) score -= Weather.OutdoorCost(world, at.Value.X, at.Value.Z, person.X, person.Z);
            options.Add((Adjust(score, intent), intent));
        }

        Consider(9, new Intent { Type = "wander" });
        foreach (var prop in Usable(world, person, "fridge", "cupboard"))
        {
            if (prop.Fixture == "bookcase") continue;
            var hunger = 100 - person.Needs.Hunger;
            var score = hunger * 1.35 - Dist(person, prop.UseX, prop.UseZ) * 0.45 - Stale(world, person, prop.Id);
            if (person.Needs.Hunger < 35) score += 25;
            if (person.Needs.Hunger < 45) score -= 10;
            if (prop.ChunkId == person.HomeChunkId) score += 4;
            score += plan.Meal;
            if (plan.Meal == 0 && person.Needs.Hunger > 56) score -= 26;
            score += prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing;
            Consider(score, new Intent { Type = "eat", ObjectId = prop.Id });
        }
        if (person.Needs.Energy <= 88)
        {
            foreach (var prop in Usable(world, person, "bed"))
            {
                var score = (100 - person.Needs.Energy) * 1.2 - Dist(person, prop.UseX, prop.UseZ) * 0.35;
                if (night) score += plan.NightRest;
                if (person.Traits.NightOwl && night) score += 16;
                if (!night && person.Needs.Energy > 45) score -= 22;
                if (prop.ChunkId == person.HomeChunkId) score += 10;
                score += prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing;
                Consider(score, new Intent { Type = "sleep", ObjectId = prop.Id, OfferId = night || person.Needs.Energy < 25 ? "sleep" : "nap" });
            }
        }
        if (full)
        {
            foreach (var prop in Usable(world, person, "desk"))
            {
                var score = (100 - person.Needs.Purpose) * (0.55 + person.Traits.Diligence) - Dist(person, prop.UseX, prop.UseZ) * 0.3;
                score += workHours ? 12 : -8;
                score += plan.Work + (prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing);
                Consider(score, new Intent { Type = "work", ObjectId = prop.Id, OfferId = "work" });
            }
        }
        var job = Catalog.JobFor(person.Id);
        var career = job == null ? null : Catalog.CareerById(job.CareerId);
        var site = job == null ? null : Catalog.SiteById(job.WorkplaceId);
        if (job != null && career != null && site != null && Rules.CareerWindowOpen(world.Clock.Minute, career))
        {
            var score = (100 - person.Needs.Purpose) * (0.4 + person.Traits.Diligence * 0.4) - Dist(person, site.UseX, site.UseZ) * 0.25;
            if (workHours) score += 18;
            score += plan.Work;
            Consider(score, new Intent { Type = "job", WorkplaceId = site.Id });
        }
        foreach (var (prop, offer, gain) in Feeding(world, person, "fun", 1.5))
        {
            var score = (100 - person.Motives.Fun) * (0.7 + gain * 0.15) - Dist(person, prop.UseX, prop.UseZ) * 0.35 - Stale(world, person, prop.Id);
            if (person.Motives.Fun < 30) score += 18;
            if (night && !person.Traits.NightOwl) score -= 10;
            score += plan.Fun + (prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing);
            Consider(score, new Intent { Type = "fun", ObjectId = prop.Id, OfferId = offer.Id });
        }
        foreach (var (prop, offer, gain) in Feeding(world, person, "hygiene", 4))
        {
            var score = (100 - person.Motives.Hygiene) * (0.75 + gain * 0.05) - Dist(person, prop.UseX, prop.UseZ) * 0.35 - Stale(world, person, prop.Id) * 0.5;
            if (person.Motives.Hygiene < 30) score += 20;
            score += prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing;
            Consider(score, new Intent { Type = "wash", ObjectId = prop.Id, OfferId = offer.Id });
        }
        if (full && person.Motives.Comfort < 62)
        {
            foreach (var (prop, offer, _) in Feeding(world, person, "comfort", 0.6))
            {
                var score = (100 - person.Motives.Comfort) * 0.8 - Dist(person, prop.UseX, prop.UseZ) * 0.35 - Stale(world, person, prop.Id);
                if (person.Motives.Comfort < 30) score += 16;
                score += prop.ChunkId == person.HomeChunkId ? plan.Home : plan.Outing;
                Consider(score, new Intent { Type = "comfort", ObjectId = prop.Id, OfferId = offer.Id });
            }
        }
        if (full && person.SocialCooldown <= 0)
        {
            foreach (var other in world.Agents)
            {
                if (other.Id == person.Id || IsBusy(other)) continue;
                var affinity = Affinity(world, person.Id, other.Id);
                var score = (100 - person.Needs.Social) * (0.45 + person.Traits.Sociability) + affinity * 0.35 - Dist(person, other.X, other.Z) * 0.32;
                if (affinity >= Rules.CloseAffinity) score += 22;
                score += plan.Social;
                Consider(score, new Intent { Type = "seek", PartnerId = other.Id });
            }
        }
        var study = Study.Offer(world, person);
        if (study is not null) Consider(study.Value, new Intent { Type = "study" });
        var tend = Shop.TendOffer(world, person);
        if (tend is not null) Consider(tend.Value, new Intent { Type = "tend" });
        var mind = Mind.Decide(person, (world.Clock.Day * 1440 + world.Clock.Minute) * 60, LaneAffordances(world, person));
        if (mind == "study" && study is not null) Consider(study.Value + 1, new Intent { Type = "study" });
        return Pick(world, options);
    }

    public static void BeginIntent(World world, Person person, Intent intent)
    {
        person.LastAct = intent.Type;
        Rules.CreditGoal(person, intent.Type);
        if (Rules.MorningWindow(world.Clock.Minute) && person.Dawn?.Day != world.Clock.Day)
        {
            var stop = StopOf(intent);
            if (stop != null) person.Dawn = new DawnNote { Day = world.Clock.Day, Kind = intent.Type, ObjectId = stop };
        }
        switch (intent.Type)
        {
            case "eat" when person.Carried == "food":
                person.Action = new Act { Type = "use", Verb = "eat", Clip = "eat", Label = "Eat", Remaining = 6, Stage = "hold", ObjectId = intent.ObjectId };
                return;
            case "eat":
            case "sleep":
            case "work":
            case "fun":
            case "wash":
            case "comfort":
                var prop = world.Objects.FirstOrDefault(item => item.Id == intent.ObjectId);
                if (prop == null) { Wander(world, person); return; }
                var offer = OfferOf(prop, intent.OfferId);
                Go(person, prop.UseX, prop.UseZ, prop.Story, "use", prop.Id, offer);
                return;
            case "job":
                var site = Catalog.SiteById(intent.WorkplaceId);
                if (site == null) { Wander(world, person); return; }
                StartCommute(world, person, site);
                return;
            case "study":
                Go(person, Study.X, Study.Z, 0, "idle", "ash-bookcase", new Offer("read", "Read", "work", "read", 12));
                return;
            case "tend":
                var stall = Catalog.SiteById(Shop.StallId);
                if (stall == null) { Wander(world, person); return; }
                StartCommute(world, person, stall);
                return;
            case "seek":
                var partner = world.Agents.FirstOrDefault(item => item.Id == intent.PartnerId);
                if (partner == null || !WillAcceptTalk(world, person, partner)) { Wander(world, person); return; }
                person.Action = new Act
                {
                    Type = "go",
                    Waypoints = [new Point { X = partner.X, Z = partner.Z, Story = partner.Story }],
                    Next = "talk",
                    PartnerId = partner.Id,
                };
                return;
            default:
                Wander(world, person);
                return;
        }
    }

    public static void QueueWalk(World world, Person person, double x, double z, int story)
    {
        person.Action = new Act
        {
            Type = "go",
            Waypoints = Route(person, x, z, story),
            Next = "idle",
        };
    }

    static List<Point> Route(Person person, double x, double z, int story) =>
        Nav.Route(person.X, person.Z, person.Story, x, z, story).ToList();

    public static bool StartPlayerUse(World world)
    {
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (player == null)
        {
            world.Control.Notice = "Out of reach";
            return false;
        }
        if (player.Carried == "food") return StartCarriedEat(world, player);
        var (person, prop) = Closest(world, player);
        if (person != null)
        {
            if (!WillAcceptTalk(world, player, person))
            {
                world.Control.Notice = "The other person declined";
                return false;
            }
            world.Control.Notice = "";
            player.Action = new Act { Type = "talk", PartnerId = person.Id, Remaining = 8, Label = "Talk" };
            return true;
        }
        var offers = OffersInReach(world);
        if (prop == null || offers.Count == 0)
        {
            world.Control.Notice = "Out of reach";
            return false;
        }
        AlignOffer(world, offers);
        var chosen = offers[world.Control.UseIndex];
        var offer = Rules.OffersFor(prop.Fixture).First(item => item.Id == chosen.OfferId);
        if (prop.Servings is <= 0 && offer.Clip is "snack" or "dish")
        {
            world.Control.Notice = "No servings left";
            return false;
        }
        world.Control.Notice = "";
        BeginUse(world, player, prop, offer);
        return true;
    }

    public static IReadOnlyList<PlayerOffer> OffersInReach(World world)
    {
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (player == null) return [];
        if (player.Carried == "food")
        {
            var table = TableFor(world, player);
            if (table == null) return [];
            var eat = Rules.OffersFor(table.Fixture).FirstOrDefault(item => item.Clip == "eat");
            if (eat == null) return [];
            return [new PlayerOffer(table.Id, table.Label, eat.Id, eat.Label)];
        }
        var (person, prop) = Closest(world, player);
        if (person != null || prop == null) return [];
        return Rules.OffersFor(prop.Fixture)
            .Select(offer => new PlayerOffer(prop.Id, prop.Label, offer.Id, offer.Label))
            .ToList();
    }

    public static void CycleOffer(World world, int delta)
    {
        var offers = OffersInReach(world);
        if (offers.Count == 0) return;
        AlignOffer(world, offers);
        var count = offers.Count;
        world.Control.UseIndex = ((world.Control.UseIndex + delta) % count + count) % count;
    }

    public static string ActionBar(World world)
    {
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (player == null) return "";
        var lines = new List<string>();
        if (player.Carried == "food") lines.Add("Carrying food");
        var offers = OffersInReach(world);
        if (offers.Count > 0)
        {
            AlignOffer(world, offers);
            var labels = string.Join("  ", offers.Select((offer, index) =>
                index == world.Control.UseIndex ? $"[{offer.Label}]" : offer.Label));
            lines.Add($"{offers[0].TargetLabel}: {labels}");
        }
        else
        {
            var (person, _) = Closest(world, player);
            if (person != null) lines.Add($"Talk with {person.Name.Split(' ')[0]}");
        }
        if (!string.IsNullOrEmpty(world.Control.Notice)) lines.Add(world.Control.Notice);
        return string.Join("\n", lines);
    }

    static bool StartCarriedEat(World world, Person player)
    {
        var table = TableFor(world, player);
        var offer = table == null ? null : Rules.OffersFor(table.Fixture).FirstOrDefault(item => item.Clip == "eat");
        if (table == null || offer == null || Dist(player, table.UseX, table.UseZ) > 1.8)
        {
            world.Control.Notice = "Out of reach";
            return false;
        }
        world.Control.Notice = "";
        BeginUse(world, player, table, offer);
        return true;
    }

    static (Person? Person, Prop? Prop) Closest(World world, Person player)
    {
        Person? person = null;
        var best = 1.8;
        foreach (var other in world.Agents)
        {
            if (other.Id == player.Id) continue;
            var distance = Dist(player, other.X, other.Z);
            if (distance < best) { best = distance; person = other; }
        }
        Prop? prop = null;
        var objectDistance = best;
        foreach (var item in world.Objects)
        {
            if (!MayEnter(world, player, item)) continue;
            var distance = Dist(player, item.UseX, item.UseZ);
            if (distance < objectDistance) { objectDistance = distance; prop = item; }
        }
        if (person != null && best <= objectDistance) return (person, null);
        return (null, prop);
    }

    static void AlignOffer(World world, IReadOnlyList<PlayerOffer> offers)
    {
        if (offers.Count == 0) return;
        if (world.Control.UseTarget != offers[0].TargetId)
        {
            world.Control.UseTarget = offers[0].TargetId;
            world.Control.UseIndex = 0;
        }
        if (world.Control.UseIndex < 0 || world.Control.UseIndex >= offers.Count)
            world.Control.UseIndex = 0;
    }

    static void ChargeRent(World world)
    {
        foreach (var home in world.Households)
        {
            if (home.Tenure != "rent") continue;
            var rent = RentMarks(home);
            foreach (var id in home.MemberIds)
            {
                var person = world.Agents.FirstOrDefault(agent => agent.Id == id);
                if (person != null) person.Money -= rent;
            }
        }
    }

    static double RentMarks(Home home)
    {
        var house = Catalog.HouseById(home.HomeChunkId);
        if (house == null || house.Kind != "house") return 1;
        var span = Math.Round((house.MaxX - house.MinX) * (house.MaxZ - house.MinZ));
        if (span <= 0) return 1;
        return Math.Max(1, Math.Round(span / 12.0));
    }

    public static void Simulate(World world, double realSeconds)
    {
        if (realSeconds <= 0) return;
        if (world.Clock.TimeScale <= 0)
        {
            world.Clock.Accumulator = 0;
            world.Control.Interact = false;
            return;
        }
        world.Clock.Accumulator += realSeconds;
        var guard = 0;
        var guardMax = (int)Math.Ceiling(realSeconds / Rules.Substep) + 2;
        while (world.Clock.Accumulator >= Rules.Substep - 1e-9 && guard < guardMax)
        {
            Substep(world, Rules.Substep);
            world.Clock.Accumulator -= Rules.Substep;
            guard++;
        }
    }

    public static string Serialize(World world, string savedAt)
    {
        var envelope = new SaveEnvelope { SavedAt = savedAt, World = world };
        return JsonSerializer.Serialize(envelope, JsonOptions);
    }

    public static World Deserialize(string json)
    {
        var envelope = JsonSerializer.Deserialize<SaveEnvelope>(json, JsonOptions)
            ?? throw new InvalidDataException("Save is empty.");
        if (envelope.Runtime != Rules.Runtime || envelope.SchemaVersion != Rules.SchemaVersion)
            throw new InvalidDataException($"Unsupported save {envelope.Runtime} schema {envelope.SchemaVersion}.");
        var world = envelope.World ?? throw new InvalidDataException("Save has no world.");
        foreach (var person in world.Agents)
        {
            person.Needs ??= new Needs();
            person.Motives ??= Rules.StartingMotives(person.Needs);
            person.Traits ??= new Traits();
            person.Memory ??= [];
            person.Goals ??= [];
            person.Emotion ??= Rules.ReadEmotion(person);
        person.RecentUse ??= [];
        person.Skills ??= [];
        person.Look ??= new Look();
        person.Needs.Hunger = Rules.ClampNeed(person.Needs.Hunger);
            person.Needs.Energy = Rules.ClampNeed(person.Needs.Energy);
            person.Needs.Social = Rules.ClampNeed(person.Needs.Social);
            person.Needs.Purpose = Rules.ClampNeed(person.Needs.Purpose);
            if (person.Action?.Type == "go") person.ControlClear(world);
        }
        world.Building ??= new BuildingState();
        world.ShiftBank ??= [];
        world.ShiftRun ??= [];
        world.Duties ??= [];
        world.Feelings ??= [];
        world.Control ??= new Control();
        world.Control.Interact = false;
        world.Control.HasWish = false;
        return world;
    }

    public static FloorSpan AddFloor(World world, string householdId, double x, double z, int story, string finish = "oak")
    {
        story = Math.Clamp(story, 0, Rules.MaxStory);
        var snapped = Rules.Snap(x, z);
        var floor = new FloorSpan
        {
            Id = $"floor-{world.Building.Revision + 1}",
            HouseholdId = householdId,
            Ax = snapped.X,
            Az = snapped.Z,
            Bx = snapped.X + 2,
            Bz = snapped.Z + 2,
            Story = story,
            Finish = finish is "oak" or "tile" or "painted" or "brick" ? finish : "oak",
        };
        world.Building.Floors.Add(floor);
        Push(world, new BuildEdit { Kind = "add-floor", Floor = Clone(floor) });
        return floor;
    }

    public static WallSpan AddWall(World world, string householdId, double ax, double az, double bx, double bz, int story)
    {
        var a = Rules.Snap(ax, az);
        var b = Rules.Snap(bx, bz);
        var wall = new WallSpan
        {
            Id = $"wall-{world.Building.Revision + 1}",
            HouseholdId = householdId,
            Ax = a.X, Az = a.Z, Bx = b.X, Bz = b.Z,
            Height = story <= 0 ? Rules.GroundWallTop : Rules.StoryHeight,
            Story = Math.Clamp(story, 0, Rules.MaxStory),
        };
        world.Building.Walls.Add(wall);
        Push(world, new BuildEdit { Kind = "add-wall", Wall = Clone(wall) });
        return wall;
    }

    public static bool UndoBuild(World world)
    {
        if (world.Building.Undo.Count == 0) return false;
        var edit = world.Building.Undo[^1];
        world.Building.Undo.RemoveAt(world.Building.Undo.Count - 1);
        ApplyInverse(world, edit);
        world.Building.Redo.Add(edit);
        world.Building.Revision++;
        return true;
    }

    public static bool RedoBuild(World world)
    {
        if (world.Building.Redo.Count == 0) return false;
        var edit = world.Building.Redo[^1];
        world.Building.Redo.RemoveAt(world.Building.Redo.Count - 1);
        Apply(world, edit);
        world.Building.Undo.Add(edit);
        world.Building.Revision++;
        return true;
    }

    public static double FloorTop(FloorSpan floor) => Rules.CanonicalFloorY(floor.Story);

    static void Substep(World world, double realSeconds)
    {
        var pace = world.Clock.TimeScale;
        if (pace <= 0) return;
        using var blockers = Nav.Rebuild(world.Building.Walls);
        var simMinutes = realSeconds * pace;
        var residentMotion = realSeconds * (pace / Rules.DefaultTimescale);
        var before = world.Clock.Day * 1440 + world.Clock.Minute;
        var day = world.Clock.Day;
        Rules.AdvanceClock(world.Clock, realSeconds);
        if (world.Clock.Day != day)
        {
            foreach (var post in world.Duties) post.Choice = null;
            var mornings = world.Clock.Day - day;
            for (var i = 0; i < mornings; i++) ChargeRent(world);
        }
        foreach (var person in world.Agents)
        {
            person.AgeYears += simMinutes / 1440.0 * world.AgeYearsPerDay;
            person.LifeStage = Rules.LifeStage(person.AgeYears);
        }
        Rules.MaintainGoals(world);
        Restock(world, before);
        var player = world.Agents.FirstOrDefault(agent => agent.Role == "player");
        if (player != null && world.Control.Interact)
        {
            world.Control.Interact = false;
            StartPlayerUse(world);
        }
        if (player != null && world.Control.HasWish)
        {
            world.Control.HasWish = false;
            QueueWalk(world, player, world.Control.WishX, world.Control.WishZ, world.Control.WishStory);
        }
        foreach (var person in world.Agents)
        {
            if (person.SocialCooldown > 0) person.SocialCooldown = Math.Max(0, person.SocialCooldown - simMinutes);
            MaybeDecide(world, person);
            var step = person.Role == "player" ? realSeconds : residentMotion;
            if (person.Action != null) Progress(world, person, step, simMinutes);
            Rules.DecayNeeds(person, simMinutes);
        }
        SettleRunningShifts(world, simMinutes);
        Shop.Operate(world, simMinutes);
        Study.Practice(world, simMinutes);
        Duty.Advance(world, simMinutes);
    }

    static void MaybeDecide(World world, Person person)
    {
        if (person.Role != "resident") return;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var running = person.Action;
        var stroll = running is { Type: "go", Next: "idle" } ? running : null;
        var due = now >= person.ThinkAt;
        if (running != null && !(stroll != null && (due || MotivePull(world, person)))) return;
        var intent = ChooseIntent(world, person);
        if (stroll != null && !due && intent.Type is not ("eat" or "sleep" or "fun"))
        {
            person.ThinkAt = now + 3;
            return;
        }
        BeginIntent(world, person, intent);
        if (person.Action?.Type == "go" && person.Action.Next == "idle") person.ThinkAt = now + 3;
    }

    static bool MotivePull(World world, Person person)
    {
        if (person.Needs.Hunger < 35) return true;
        if (person.Motives.Fun < 30) return true;
        if (person.Needs.Energy > 88) return false;
        if (Rules.IsNight(world.Clock.Minute)) return true;
        return person.Needs.Energy < 45;
    }

    static void Progress(World world, Person person, double realSeconds, double simMinutes)
    {
        var action = person.Action;
        if (action == null) return;
        if (action.Type == "go")
        {
            if (action.Waypoints.Count == 0) { FinishGo(world, person, action); return; }
            var point = action.Waypoints[0];
            var dx = point.X - person.X;
            var dz = point.Z - person.Z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            var step = Rules.WalkSpeed * Math.Max(0, realSeconds);
            if (distance <= step || distance < 0.08)
            {
                person.X = point.X;
                person.Z = point.Z;
                person.Story = point.Story;
                action.Waypoints.RemoveAt(0);
                if (action.Waypoints.Count == 0) FinishGo(world, person, action);
            }
            else
            {
                person.X += dx / distance * step;
                person.Z += dz / distance * step;
                person.Yaw = Math.Atan2(dx, dz);
            }
            return;
        }
        if (action.Type == "use")
        {
            var prop = world.Objects.FirstOrDefault(item => item.Id == action.ObjectId);
            var outside = prop != null && !prop.ChunkId.EndsWith("-house", StringComparison.Ordinal);
            if (action.Stage == "hold")
                Rules.ApplyUseNeeds(person, action.Verb, string.IsNullOrEmpty(action.Clip) ? action.Verb : action.Clip, simMinutes, outside);
            action.Remaining -= simMinutes;
            if (action.Remaining > 0 && !(action.Clip == "sleep" && person.Needs.Energy >= 99)) return;
            if (prop != null)
            {
                person.RecentUse[prop.Id] = world.Clock.Day * 1440 + world.Clock.Minute;
                if (prop.OccupantId == person.Id) prop.OccupantId = null;
                if (action.Clip is "snack" or "dish")
                {
                    if (prop.Servings is > 0) prop.Servings -= 1;
                    person.Carried = "food";
                }
            }
            if (action.Clip == "eat" && person.Carried == "food") person.Carried = "";
            person.Action = null;
            person.ThinkAt = world.Clock.Day * 1440 + world.Clock.Minute;
            return;
        }
        if (action.Type == "talk")
        {
            action.Remaining -= simMinutes;
            if (action.Remaining > 0) return;
            var affinity = ShiftAffinity(world, person.Id, action.PartnerId, Rules.TalkAffinity);
            Bonds.Apply(world, person.Id, action.PartnerId, "pleasant_talk");
            Remember(world, person, $"Spoke together ({Rules.BondLabel(affinity)})", action.PartnerId);
            var partner = world.Agents.FirstOrDefault(item => item.Id == action.PartnerId);
            if (partner != null)
            {
                Remember(world, partner, $"Spoke with {person.Name}", person.Id);
                partner.SocialCooldown = Math.Max(partner.SocialCooldown, 8);
            }
            person.SocialCooldown = 8;
            person.Action = null;
            return;
        }
        if (action.Type == "ride")
        {
            if (action.Waypoints.Count == 0)
            {
                var site = Catalog.SiteById(action.WorkplaceId);
                if (site != null)
                {
                    person.Action = new Act
                    {
                        Type = "go",
                        Waypoints = Route(person, site.UseX, site.UseZ, 0),
                        Next = "shift",
                        WorkplaceId = site.Id,
                    };
                }
                else person.Action = null;
                return;
            }
            var point = action.Waypoints[0];
            var dx = point.X - person.X;
            var dz = point.Z - person.Z;
            var distance = Math.Sqrt(dx * dx + dz * dz);
            var step = Commute.RideSpeed * Math.Max(0, realSeconds);
            if (distance <= step || distance < 0.08)
            {
                person.X = point.X;
                person.Z = point.Z;
                action.Waypoints.RemoveAt(0);
            }
            else
            {
                person.X += dx / distance * step;
                person.Z += dz / distance * step;
            }
            return;
        }
        if (action.Type == "shift")
        {
            AccrueShift(world, person, simMinutes);
        }
    }

    static void FinishGo(World world, Person person, Act action)
    {
        if (action.Next == "use")
        {
            var prop = world.Objects.FirstOrDefault(item => item.Id == action.ObjectId);
            var offer = prop == null ? null : OfferOf(prop, action.Label);
            if (prop == null || offer == null) { person.Action = null; return; }
            BeginUse(world, person, prop, offer);
            return;
        }
        if (action.Next == "shift")
        {
            Commute.MarkArrived(person, world.Clock.Day, action.WorkplaceId, person.Commute?.By ?? "walk");
            if (!Commute.WageAllowed(person, world.Clock.Day, action.WorkplaceId))
            {
                person.Action = null;
                return;
            }
            person.Action = new Act { Type = "shift", WorkplaceId = action.WorkplaceId, Banked = 0, Label = "Shift" };
            return;
        }
        if (action.Next == "ride")
        {
            var site = Catalog.SiteById(action.WorkplaceId);
            person.Action = new Act
            {
                Type = "ride",
                WorkplaceId = action.WorkplaceId,
                Waypoints = site == null ? [] : Commute.RideStops(person.X, site.DoorX),
                Label = "Ride",
            };
            return;
        }
        if (action.Next == "talk")
        {
            var partner = world.Agents.FirstOrDefault(item => item.Id == action.PartnerId);
            if (partner == null || !WillAcceptTalk(world, person, partner)) { person.Action = null; return; }
            person.Action = new Act { Type = "talk", PartnerId = partner.Id, Remaining = 8, Label = "Talk" };
            return;
        }
        person.Action = null;
    }

    static void BeginUse(World world, Person person, Prop prop, Offer offer)
    {
        if (prop.Servings is <= 0 && offer.Clip is "snack" or "dish") { person.Action = null; return; }
        prop.OccupantId = person.Id;
        person.X = prop.UseX;
        person.Z = prop.UseZ;
        person.Story = prop.Story;
        person.Action = new Act
        {
            Type = "use",
            ObjectId = prop.Id,
            Verb = offer.Verb,
            Clip = offer.Clip,
            Label = offer.Id,
            Remaining = offer.Hold,
            Stage = "hold",
            Story = prop.Story,
        };
    }

    static void AccrueShift(World world, Person person, double simMinutes)
    {
        var action = person.Action;
        if (action?.Type != "shift") return;
        person.Needs.Purpose = Rules.ClampNeed(person.Needs.Purpose + 2.4 * simMinutes);
        if (world.MoneyMode == "tracked" || world.ShiftRun.Contains(person.Id)) return;
        if (!Commute.WageAllowed(person, world.Clock.Day, action.WorkplaceId)) return;
        var site = Catalog.SiteById(action.WorkplaceId);
        var career = site == null ? null : Catalog.CareerById(site.CareerId);
        if (site == null || career == null) return;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var worked = Rules.MinutesInShift(now - simMinutes, simMinutes, career.ShiftStartSeconds / 60.0, career.ShiftEndSeconds / 60.0);
        Pay(world, person, career, site, worked);
    }

    static void SettleRunningShifts(World world, double simMinutes)
    {
        if (world.MoneyMode != "simple" || !(simMinutes > 0)) return;
        foreach (var person in world.Agents)
        {
            if (!world.ShiftRun.Contains(person.Id)) continue;
            var job = Catalog.JobFor(person.Id);
            var site = job == null ? null : Catalog.SiteById(job.WorkplaceId);
            var career = job == null ? null : Catalog.CareerById(job.CareerId);
            if (job == null || site == null || career == null) continue;
            var now = world.Clock.Day * 1440 + world.Clock.Minute;
            var worked = Rules.MinutesInShift(now - simMinutes, simMinutes, career.ShiftStartSeconds / 60.0, career.ShiftEndSeconds / 60.0);
            if (person.Action?.Type != "shift" && worked > 0)
                person.Needs.Purpose = Rules.ClampNeed(person.Needs.Purpose + 1.2 * worked);
            if (worked <= 0) continue;
            Pay(world, person, career, site, worked);
        }
    }

    static void Pay(World world, Person person, Career career, WorkSite site, double worked)
    {
        var banked = (world.ShiftBank.TryGetValue(person.Id, out var held) ? held : 0) + worked * Rules.EconomySecondsPerSimMinute;
        var paid = 0;
        while (banked + 1e-2 >= career.BlockSimSeconds)
        {
            banked -= career.BlockSimSeconds;
            paid += career.Marks;
            person.Money += career.Marks;
        }
        world.ShiftBank[person.Id] = Math.Max(0, banked);
        if (paid > 0) Remember(world, person, $"Earned {paid} marks from the {site.Name}", "");
    }

    static void Restock(World world, double before)
    {
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var crossed = Math.Floor(now / Rules.RestockMinutes) - Math.Floor(before / Rules.RestockMinutes);
        if (crossed <= 0) return;
        foreach (var prop in world.Objects)
        {
            if (prop.Servings is null || prop.Capacity is null) continue;
            if (prop.Servings < prop.Capacity) prop.Servings = Math.Min(prop.Capacity.Value, prop.Servings.Value + crossed);
        }
    }

    static void Wander(World world, Person person)
    {
        var roll = Rules.NextRng(world.Rng);
        world.Rng = roll.State;
        var house = Catalog.HouseById(person.HomeChunkId) ?? Catalog.Houses[0];
        var x = house.MinX + 1 + roll.Value * Math.Max(1, house.MaxX - house.MinX - 2);
        var next = Rules.NextRng(world.Rng);
        world.Rng = next.State;
        var z = house.MinZ + 1 + next.Value * Math.Max(1, house.MaxZ - house.MinZ - 2);
        person.Action = new Act
        {
            Type = "go",
            Waypoints = Nav.FindPath(person.X, person.Z, x, z, person.Story).ToList(),
            Next = "idle",
        };
    }

    static void Go(Person person, double x, double z, int story, string next, string objectId, Offer offer)
    {
        person.Action = new Act
        {
            Type = "go",
            Waypoints = Route(person, x, z, story),
            Next = next,
            ObjectId = objectId,
            Label = offer.Id,
            Verb = offer.Verb,
            Clip = offer.Clip,
            Story = story,
        };
    }

    public static void StartCommute(World world, Person person, WorkSite site)
    {
        var wet = Weather.Wet(Weather.At(world.Seed, world.Clock.Day, world.Clock.Minute));
        var meters = Rules.Hypot(site.UseX - person.X, site.UseZ - person.Z);
        var career = Catalog.CareerById(site.CareerId);
        var late = career != null && Rules.HourClock(world.Clock.Minute) > career.ShiftStartSeconds / 3600.0 + 0.1;
        var mode = Commute.Choose(meters, wet, late);
        Commute.MarkGoing(person, world.Clock.Day, site.Id, mode);
        if (mode == "ride")
        {
            person.Action = new Act
            {
                Type = "go",
                Waypoints = Route(person, person.X, Nav.LaneZ, 0),
                Next = "ride",
                WorkplaceId = site.Id,
            };
            return;
        }
        person.Action = new Act
        {
            Type = "go",
            Waypoints = Route(person, site.UseX, site.UseZ, 0),
            Next = "shift",
            WorkplaceId = site.Id,
        };
    }

    static (double X, double Z)? AimOf(World world, Person person, Intent intent)
    {
        if (!string.IsNullOrEmpty(intent.ObjectId))
        {
            var prop = world.Objects.FirstOrDefault(item => item.Id == intent.ObjectId);
            if (prop != null) return (prop.UseX, prop.UseZ);
        }
        if (!string.IsNullOrEmpty(intent.PartnerId))
        {
            var other = world.Agents.FirstOrDefault(item => item.Id == intent.PartnerId);
            if (other != null) return (other.X, other.Z);
        }
        if (!string.IsNullOrEmpty(intent.WorkplaceId))
        {
            var site = Catalog.SiteById(intent.WorkplaceId);
            if (site != null) return (site.UseX, site.UseZ);
        }
        if (intent.Type == "study") return (Study.X, Study.Z);
        return null;
    }

    static List<MindAction> LaneAffordances(World world, Person person)
    {
        var list = new List<MindAction>();
        foreach (var prop in world.Objects.Where(item => item.Kind is "fridge" or "bed" or "desk" && MayEnter(world, person, item)))
        {
            list.Add(new MindAction
            {
                Id = prop.Id,
                Need = prop.Kind == "fridge" ? "appetite" : prop.Kind == "bed" ? "stamina" : "purpose",
                Effect = prop.Kind == "fridge" ? 1.2 : 1,
                X = prop.UseX,
                Z = prop.UseZ,
            });
        }
        return list;
    }

    static Offer OfferOf(Prop prop, string offerId)
    {
        var offers = Rules.OffersFor(prop.Fixture);
        return offers.FirstOrDefault(item => item.Id == offerId) ?? offers[0];
    }

    static Prop? TableFor(World world, Person person) =>
        world.Objects.FirstOrDefault(item => item.ChunkId == person.HomeChunkId && item.Fixture == "table");

    static IEnumerable<Prop> Usable(World world, Person person, params string[] kinds) =>
        world.Objects.Where(prop => kinds.Contains(prop.Kind) && MayEnter(world, person, prop) && Free(world, person, prop));

    static bool Free(World world, Person person, Prop prop)
    {
        if (!string.IsNullOrEmpty(prop.OccupantId) && prop.OccupantId != person.Id) return false;
        if (prop.Servings is <= 0) return false;
        return true;
    }

    static IEnumerable<(Prop Prop, Offer Offer, double Gain)> Feeding(World world, Person person, string motive, double least)
    {
        foreach (var prop in world.Objects)
        {
            if (!MayEnter(world, person, prop) || !Free(world, person, prop)) continue;
            Offer? best = null;
            var bestGain = least;
            foreach (var offer in Rules.OffersFor(prop.Fixture))
            {
                var gain = Rules.UseGain(offer.Verb, offer.Clip).TryGetValue(motive, out var amount) ? amount : 0;
                if (gain >= bestGain) { best = offer; bestGain = gain; }
            }
            if (best != null) yield return (prop, best, bestGain);
        }
    }

    static double Personality(Person person, string kind, bool night)
    {
        var sociability = Rules.Trait(person.Traits.Sociability, 0.5);
        var diligence = Rules.Trait(person.Traits.Diligence, 0.5);
        var play = Rules.Trait(person.Traits.Playfulness, 1 - diligence * 0.45);
        var neat = Rules.Trait(person.Traits.Neatness, 0.5);
        return kind switch
        {
            "work" or "job" => (diligence - 0.5) * 26,
            "fun" => (play - 0.5) * 26,
            "wash" => (neat - 0.5) * 26,
            "social" or "seek" => (sociability - 0.5) * 18,
            "sleep" when person.Traits.NightOwl && night => 6,
            "sleep" when person.Traits.NightOwl => -4,
            _ => 0,
        };
    }

    static double EmotionBias(Emotion emotion, string kind)
    {
        if (emotion.Strength < 0.35) return 0;
        var amount = (emotion.Name, kind) switch
        {
            ("hungry", "eat") => 6,
            ("tired", "sleep") => 6,
            ("lonely", "social") or ("lonely", "seek") => 6,
            ("bored", "fun") => 6,
            ("grubby", "wash") => 6,
            ("restless", "work") or ("restless", "job") => 6,
            ("uneasy", "comfort") => 6,
            ("cheerful", "fun") => 3,
            ("cheerful", "work") => -2,
            _ => 0,
        };
        return amount * emotion.Strength;
    }

    static double Stale(World world, Person person, string objectId)
    {
        if (!person.RecentUse.TryGetValue(objectId, out var at)) return 0;
        var ago = world.Clock.Day * 1440 + world.Clock.Minute - at;
        return ago >= 150 ? 0 : 14 * (1 - ago / 150);
    }

    static double RepeatedMorning(World world, Person person, string kind, string objectId)
    {
        if (!Rules.MorningWindow(world.Clock.Minute)) return 0;
        var dawn = person.Dawn;
        if (dawn == null || dawn.Day != world.Clock.Day - 1) return 0;
        if (dawn.Kind != kind || dawn.ObjectId != objectId) return 0;
        return 18;
    }

    static string? StopOf(Intent intent) => intent.Type switch
    {
        "seek" => intent.PartnerId,
        "job" => intent.WorkplaceId,
        "visit" => intent.HostHouseholdId,
        "wander" => null,
        _ => string.IsNullOrEmpty(intent.ObjectId) ? null : intent.ObjectId,
    };

    static Intent Pick(World world, List<(double Score, Intent Intent)> options)
    {
        if (options.Count == 0) return new Intent { Type = "wander" };
        var best = options.Max(option => option.Score);
        var band = options.Where(option => best - option.Score <= 3).ToList();
        var acted = band.Where(option => option.Intent.Type != "wander" && option.Score > 9).ToList();
        if (acted.Count > 0) band = acted;
        if (band.Count == 1) return band[0].Intent;
        var roll = Rules.NextRng(world.Rng);
        world.Rng = roll.State;
        var index = Math.Min(band.Count - 1, (int)Math.Floor(roll.Value * band.Count));
        return band[index].Intent;
    }

    static void FreeSeat(World world, Person person)
    {
        foreach (var prop in world.Objects)
            if (prop.OccupantId == person.Id) prop.OccupantId = null;
    }

    static void Remember(World world, Person person, string text, string otherId)
    {
        person.Memory.Add(new MemoryNote
        {
            Minute = world.Clock.Minute,
            Day = world.Clock.Day,
            Text = text,
            Participants = string.IsNullOrEmpty(otherId) ? [person.Id] : [person.Id, otherId],
            Weight = 40,
        });
        if (person.Memory.Count > 10) person.Memory.RemoveAt(0);
    }

    static double Dist(Person person, double x, double z)
    {
        var dx = person.X - x;
        var dz = person.Z - z;
        return Math.Sqrt(dx * dx + dz * dz);
    }

    static Bond Bond(string a, string b, double affinity, int talks)
    {
        var (lo, hi) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
        return new Bond { A = lo, B = hi, Affinity = affinity, Talks = talks };
    }

    static Bond? FindBond(World world, string a, string b)
    {
        var (lo, hi) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
        return world.Relationships.FirstOrDefault(item => item.A == lo && item.B == hi);
    }

    static void LookOf(World world, string id, double height, string skin, string hair, string hairColor, string top, string bottom)
    {
        var person = world.Agents.First(agent => agent.Id == id);
        person.Look = new Look { Height = height, Skin = skin, Hair = hair, HairColor = hairColor, Top = top, Bottom = bottom };
    }

    static Person Person(World world, string id, string name, string role, string homeId, double x, double z, double yaw,
        double hunger, double energy, double social, double purpose,
        double sociability, double diligence, bool nightOwl, double play, double neat, double money)
    {
        var home = world.Households.First(item => item.Id == homeId);
        var years = Rules.KnownAge(id);
        return new Person
        {
            Id = id, Name = name, Role = role, HouseholdId = home.Id, HomeChunkId = home.HomeChunkId,
            X = x, Z = z, Yaw = yaw,
            Needs = new Needs { Hunger = hunger, Energy = energy, Social = social, Purpose = purpose },
            Traits = new Traits { Sociability = sociability, Diligence = diligence, NightOwl = nightOwl, Playfulness = play, Neatness = neat },
            Money = money, AgeYears = years, LifeStage = Rules.LifeStage(years),
        };
    }

    static void Push(World world, BuildEdit edit)
    {
        world.Building.Undo.Add(edit);
        world.Building.Redo.Clear();
        world.Building.Revision++;
    }

    static void Apply(World world, BuildEdit edit)
    {
        if (edit.Kind == "add-floor" && edit.Floor != null) world.Building.Floors.Add(Clone(edit.Floor));
        if (edit.Kind == "add-wall" && edit.Wall != null) world.Building.Walls.Add(Clone(edit.Wall));
    }

    static void ApplyInverse(World world, BuildEdit edit)
    {
        if (edit.Kind == "add-floor" && edit.Floor != null)
            world.Building.Floors.RemoveAll(item => item.Id == edit.Floor.Id);
        if (edit.Kind == "add-wall" && edit.Wall != null)
            world.Building.Walls.RemoveAll(item => item.Id == edit.Wall.Id);
    }

    static FloorSpan Clone(FloorSpan floor) => new()
    {
        Id = floor.Id, HouseholdId = floor.HouseholdId, Ax = floor.Ax, Az = floor.Az, Bx = floor.Bx, Bz = floor.Bz,
        Story = floor.Story, Finish = floor.Finish,
    };

    static WallSpan Clone(WallSpan wall) => new()
    {
        Id = wall.Id, HouseholdId = wall.HouseholdId, Ax = wall.Ax, Az = wall.Az, Bx = wall.Bx, Bz = wall.Bz,
        Height = wall.Height, Story = wall.Story,
    };

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
    };
}

public sealed class SaveEnvelope
{
    public string Runtime { get; set; } = Rules.Runtime;
    public int SchemaVersion { get; set; } = Rules.SchemaVersion;
    public string SavedAt { get; set; } = "";
    public World? World { get; set; }
}

static class PersonSave
{
    public static void ControlClear(this Person person, World world)
    {
        world.Control.HasWish = false;
        world.Control.Interact = false;
    }
}
