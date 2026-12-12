namespace Hearth.Sim;

public static class Weather
{
    public static string At(int seed, int day, double minute)
    {
        var band = (int)Math.Floor(Rules.HourClock(minute) / 3);
        var roll = Mix(unchecked((int)seed * 1315423911 ^ day * unchecked((int)2654435761) ^ band * 97531)) % 100;
        if (roll >= 92) return "storm";
        if (roll >= 82) return "fog";
        if (roll >= 64) return "rain";
        if (roll >= 40) return "cloudy";
        return "clear";
    }

    public static bool Wet(string kind) => kind is "rain" or "storm";

    public static string Label(string kind) => kind switch
    {
        "cloudy" => "Cloudy",
        "rain" => "Rain",
        "storm" => "Storm",
        "fog" => "Fog",
        _ => "Clear",
    };

    public static bool Sheltered(double x, double z)
    {
        foreach (var house in Catalog.Houses)
        {
            if (house.Kind == "house" && x > house.MinX + 0.2 && x < house.MaxX - 0.2 && z > house.MinZ + 0.28 && z < house.MaxZ - 0.2)
                return true;
            if (house.Id == "cinder-green" && x > house.MinX && x < house.MaxX && z > house.MinZ && z < house.MaxZ)
                return true;
        }
        return Catalog.Sites.Any(site => x > site.MinX + 0.25 && x < site.MaxX - 0.25 && z > site.MinZ + 0.28 && z < site.MaxZ - 0.2);
    }

    public static double OutdoorCost(World world, double x, double z, double fromX, double fromZ)
    {
        var kind = At(world.Seed, world.Clock.Day, world.Clock.Minute);
        var wet = kind == "storm" ? 28 : kind == "rain" ? 22 : 0;
        var far = Rules.Hypot(fromX - x, fromZ - z) > 2;
        if (!far) return 0;
        if (wet > 0 && !Sheltered(x, z)) return wet;
        if (kind == "clear" && !Sheltered(x, z)) return -8;
        return 0;
    }

    static uint Mix(int n)
    {
        var x = unchecked((uint)n);
        x = Rules.Imul(x ^ (x >> 16), 0x7FEB352D);
        x = Rules.Imul(x ^ (x >> 15), 0x846CA68B);
        return x ^ (x >> 16);
    }
}

public static class Commute
{
    public const double WalkAlways = 8;
    public const double WalkWhenPressed = 16;
    public const double WalkWhenFair = 42;
    public const double RideSpeed = 5.4;

    public static string Choose(double meters, bool wet, bool late)
    {
        meters = Math.Max(0, meters);
        if (!(meters > WalkAlways)) return "walk";
        if (wet || late) return meters > WalkWhenPressed ? "ride" : "walk";
        return meters > WalkWhenFair ? "ride" : "walk";
    }

    public static List<Point> RideStops(double fromX, double toX)
    {
        return [new Point { X = toX, Z = Nav.LaneZ }];
    }

    public static bool WageAllowed(Person person, int day, string workplaceId)
    {
        var trip = person.Commute;
        if (trip == null || trip.WorkplaceId != workplaceId || trip.Day != day) return true;
        return trip.Status == "arrived";
    }

    public static void MarkGoing(Person person, int day, string workplaceId, string by)
    {
        var trip = person.Commute;
        if (trip != null && trip.Day == day && trip.WorkplaceId == workplaceId) return;
        person.Commute = new CommuteTrip { Day = day, WorkplaceId = workplaceId, Status = "going", By = by };
    }

    public static void MarkArrived(Person person, int day, string workplaceId, string by)
    {
        var trip = person.Commute;
        if (trip != null && trip.Day == day && trip.WorkplaceId == workplaceId && trip.Status is "left" or "missed") return;
        person.Commute = new CommuteTrip { Day = day, WorkplaceId = workplaceId, Status = "arrived", By = by };
    }

    public static bool MarkLeft(Person person)
    {
        if (person.Commute == null || person.Commute.Status != "going") return false;
        person.Commute.Status = "left";
        return true;
    }
}

public sealed class CommuteTrip
{
    public int Day { get; set; }
    public string WorkplaceId { get; set; } = "";
    public string Status { get; set; } = "going";
    public string By { get; set; } = "walk";
}

public static class Study
{
    public const string StudentId = "adele";
    public const double X = 5.35;
    public const double Z = 9.3;

    public static bool BookcaseOpen(int day, double minute) => Shop.Open("reading-room", day, minute);

    public static double? Offer(World world, Person person)
    {
        if (person.Id != StudentId || !BookcaseOpen(world.Clock.Day, world.Clock.Minute)) return null;
        if (person.Needs.Hunger < 40 || person.Needs.Energy < 35) return null;
        var distance = Rules.Hypot(X - person.X, Z - person.Z);
        if (distance <= 1.6) return null;
        return 64 - distance * 0.2;
    }

    public static void Practice(World world, double simMinutes)
    {
        if (!(simMinutes > 0)) return;
        var teaching = BookcaseOpen(world.Clock.Day, world.Clock.Minute);
        foreach (var person in world.Agents)
        {
            var present = person.Id == StudentId && Rules.Hypot(person.X - X, person.Z - Z) <= 1.6 && teaching;
            var skill = person.Skills.FirstOrDefault(item => item.Id == "reading" && item.Part == "page");
            if (!present && skill == null) continue;
            skill ??= new Skill { Id = "reading", Part = "page" };
            if (!person.Skills.Contains(skill)) person.Skills.Add(skill);
            skill.Tick = present ? Math.Min(100, skill.Tick + simMinutes) : Math.Max(0, skill.Tick - simMinutes * 0.04);
        }
    }
}

public sealed class Skill
{
    public string Id { get; set; } = "";
    public string Part { get; set; } = "";
    public double Tick { get; set; }
}

public static class Shop
{
    public const string StallId = "ellison-stall";
    public const string KeeperId = "jonah";

    public static bool Open(string id, int day, double minuteOfDay)
    {
        var span = Hours(id, day);
        if (span == null) return false;
        var minute = ((minuteOfDay % 1440) + 1440) % 1440;
        return minute >= span.Value.From * 60 && minute < span.Value.To * 60;
    }

    public static (int From, int To)? Hours(string id, int day)
    {
        var weekday = Rules.WeekdayIndex(day);
        if (weekday == 6) return null;
        var table = new Dictionary<string, (int From, int To, int? SatFrom, int? SatTo)>
        {
            ["harbor"] = (8, 17, null, null),
            ["bakery"] = (5, 13, 9, 13),
            ["ferry"] = (8, 17, null, null),
            ["dye-works"] = (8, 17, null, null),
            ["orchard-rows"] = (8, 17, null, null),
            ["kiln-market"] = (8, 17, 9, 16),
            ["ellison-stall"] = (8, 17, 9, 16),
            ["press"] = (8, 17, null, null),
            ["clinic"] = (8, 17, null, null),
            ["reading-room"] = (8, 17, null, null),
        };
        if (!table.TryGetValue(id, out var row)) return null;
        if (weekday == 5)
        {
            if (row.SatFrom is null) return null;
            return (row.SatFrom.Value, row.SatTo!.Value);
        }
        return (row.From, row.To);
    }

    public static double? TendOffer(World world, Person person)
    {
        if (person.Id != KeeperId || !Open(StallId, world.Clock.Day, world.Clock.Minute)) return null;
        if (person.Needs.Hunger < 36 || person.Needs.Energy < 30) return null;
        var site = Catalog.SiteById(StallId);
        if (site == null) return null;
        var distance = Rules.Hypot(site.UseX - person.X, site.UseZ - person.Z);
        if (distance < 1.4) return null;
        return 46 - distance * 0.02;
    }

    public static int Operate(World world, double simMinutes)
    {
        if (!(simMinutes > 0)) return 0;
        var keeper = world.Agents.FirstOrDefault(agent => agent.Id == KeeperId);
        var career = Catalog.CareerById("stall-keeper");
        if (keeper == null || career == null) return 0;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var worked = Rules.MinutesInShift(now - simMinutes, simMinutes, 0, 0);
        var span = Hours(StallId, world.Clock.Day);
        if (span == null) return 0;
        worked = Rules.MinutesInShift(now - simMinutes, simMinutes, span.Value.From * 60, span.Value.To * 60);
        if (world.Agents.Any(agent => agent.Action?.Type == "shift" && agent.Action.WorkplaceId == StallId))
            worked = 0;
        if (worked <= 0) return 0;
        var banked = world.ShopBank + worked * Rules.EconomySecondsPerSimMinute;
        var paid = 0;
        while (banked + 1e-2 >= career.BlockSimSeconds)
        {
            banked -= career.BlockSimSeconds;
            keeper.Money += career.Marks;
            paid += career.Marks;
        }
        world.ShopBank = Math.Max(0, banked);
        return paid;
    }
}

public static class Duty
{
    public static readonly string[] Attendance = ["follow", "assign", "alone", "watch"];

    public static DutyCard? View(World world, string workplaceId)
    {
        var site = Catalog.SiteById(workplaceId);
        var post = Post(world, workplaceId);
        var board = Board(workplaceId);
        if (site == null || post == null || board == null) return null;
        var career = Catalog.CareerById(site.CareerId);
        var open = career != null && Rules.CareerWindowOpen(world.Clock.Minute, career);
        if (post.Late && career != null)
        {
            var minute = ((world.Clock.Minute % 1440) + 1440) % 1440;
            open = minute >= career.ShiftStartSeconds / 60.0 && minute < Math.Min(1440, career.ShiftEndSeconds / 60.0 + 90);
        }
        return new DutyCard
        {
            WorkplaceId = workplaceId,
            Name = site.Name,
            Routine = board.Routine,
            Demand = board.Demand(post.Carried),
            Choices = board.Choices,
            Choice = post.Choice,
            Attendance = post.Attendance,
            RoutineDone = post.RoutineDone,
            Open = open,
            Late = post.Late,
        };
    }

    public static void Choose(World world, string workplaceId, string choiceId)
    {
        var post = Post(world, workplaceId);
        var board = Board(workplaceId);
        if (post == null || board == null || post.Choice != null) return;
        if (!board.Choices.Any(choice => choice.Id == choiceId)) return;
        post.Choice = choiceId;
        post.Carried = choiceId;
        if (choiceId is "hold" or "late") post.Late = true;
    }

    public static void Skip(World world, string workplaceId)
    {
        var post = Post(world, workplaceId);
        if (post != null) post.RoutineDone = true;
    }

    public static void Attend(World world, string workplaceId, string attendance)
    {
        var post = Post(world, workplaceId);
        if (post == null || !Attendance.Contains(attendance)) return;
        post.Attendance = attendance;
    }

    public static void Advance(World world, double simMinutes)
    {
        if (!(simMinutes > 0)) return;
        foreach (var post in world.Duties)
        {
            var card = View(world, post.WorkplaceId);
            if (card == null || !card.Open) { post.Running = false; continue; }
            post.Running = true;
            post.Worked += simMinutes;
            if (!post.RoutineDone && post.Worked >= 4) post.RoutineDone = true;
            if (post.Attendance == "alone" && post.Choice == null && post.Worked >= 8)
            {
                var board = Board(post.WorkplaceId);
                if (board != null) Choose(world, post.WorkplaceId, board.Alone);
            }
        }
    }

    static DutyPost? Post(World world, string workplaceId)
    {
        var post = world.Duties.FirstOrDefault(item => item.WorkplaceId == workplaceId);
        if (post != null || Catalog.SiteById(workplaceId) == null) return post;
        post = new DutyPost { WorkplaceId = workplaceId };
        world.Duties.Add(post);
        return post;
    }

    static BoardSpec? Board(string id) => id switch
    {
        "harbor" => new BoardSpec("Copy the slips", "clear", "A slip from the morning boat is on the desk.",
            [("clear", "Clear the slip"), ("hold", "Stay for the late boat")]),
        "bakery" => new BoardSpec("Keep the oven", "ludo", "Ludo is asking for a loaf. Sera wants the tart.",
            [("ludo", "Serve Ludo"), ("sera", "Serve Sera")]),
        "press" => new BoardSpec("Run the edition", "print", "The edition is on the press.",
            [("print", "Print the edition"), ("hold", "Hold the late page")]),
        "dye-works" => new BoardSpec("Stir the vats", "stir", "The vats are up to heat.",
            [("stir", "Stir the vats"), ("late", "Stay late")]),
        "ellison-stall" => new BoardSpec("Tend the stall", "broth", "The stall is open.",
            [("broth", "Serve broth"), ("late", "Stay late")]),
        _ => Catalog.SiteById(id) == null ? null : new BoardSpec("Keep the place", "stay", "The place is open.",
            [("stay", "Keep it running"), ("late", "Stay late")]),
    };

    sealed class BoardSpec
    {
        public BoardSpec(string routine, string alone, string demand, (string Id, string Label)[] choices)
        {
            Routine = routine;
            Alone = alone;
            DemandText = demand;
            Choices = choices.Select(choice => new DutyChoice { Id = choice.Id, Label = choice.Label }).ToList();
        }
        public string Routine { get; }
        public string Alone { get; }
        public string DemandText { get; }
        public List<DutyChoice> Choices { get; }
        public string Demand(string? carried) => string.IsNullOrEmpty(carried) ? DemandText : $"Yesterday's choice was {carried}. {DemandText}";
    }
}

public sealed class DutyPost
{
    public string WorkplaceId { get; set; } = "";
    public string Attendance { get; set; } = "follow";
    public string? Carried { get; set; }
    public bool RoutineDone { get; set; }
    public string? Choice { get; set; }
    public bool Running { get; set; }
    public double Worked { get; set; }
    public bool Late { get; set; }
}

public sealed class DutyChoice
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
}

public sealed class DutyCard
{
    public string WorkplaceId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Routine { get; set; } = "";
    public string Demand { get; set; } = "";
    public List<DutyChoice> Choices { get; set; } = [];
    public string? Choice { get; set; }
    public string Attendance { get; set; } = "follow";
    public bool RoutineDone { get; set; }
    public bool Open { get; set; }
    public bool Late { get; set; }
}

public static class Bonds
{
    public static Feeling Between(World world, string from, string to)
    {
        var feeling = world.Feelings.FirstOrDefault(item => item.From == from && item.To == to);
        if (feeling != null) return feeling;
        feeling = new Feeling { From = from, To = to, Affection = 20, Trust = 25, Respect = 35 };
        world.Feelings.Add(feeling);
        return feeling;
    }

    public static void Apply(World world, string actor, string target, string kind)
    {
        var (affection, trust, familiarity, respect, resentment) = kind switch
        {
            "pleasant_talk" => (20.0, 14.0, 10.0, 4.0, 0.0),
            "deep_talk" => (18.0, 16.0, 12.0, 8.0, -3.0),
            "argument" => (-6.0, -4.0, 5.0, -3.0, 10.0),
            "greet" => (1.0, 0.5, 4.0, 0.0, 0.0),
            _ => (1.0, 0.0, 2.0, 0.0, 0.0),
        };
        Nudge(Between(world, actor, target), affection, trust, familiarity, respect, resentment);
        Nudge(Between(world, target, actor), affection, trust, familiarity, respect, resentment);
    }

    public static string Label(Feeling feeling)
    {
        if (feeling.Resentment >= 60) return "hostile";
        if (feeling.Resentment >= 35) return "strained";
        if (feeling.Affection >= 70 && feeling.Familiarity >= 40) return "close";
        if (feeling.Affection >= 45) return "friendly";
        if (feeling.Familiarity >= 8) return "acquaintance";
        return "stranger";
    }

    static void Nudge(Feeling feeling, double affection, double trust, double familiarity, double respect, double resentment)
    {
        feeling.Affection = Clamp(feeling.Affection + affection);
        feeling.Trust = Clamp(feeling.Trust + trust);
        feeling.Familiarity = Clamp(feeling.Familiarity + familiarity);
        feeling.Respect = Clamp(feeling.Respect + respect);
        feeling.Resentment = Clamp(feeling.Resentment + resentment);
    }

    static double Clamp(double value) => Math.Max(0, Math.Min(100, value));
}

public sealed class Feeling
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public double Affection { get; set; }
    public double Trust { get; set; }
    public double Attraction { get; set; }
    public double Respect { get; set; }
    public double Familiarity { get; set; }
    public double Resentment { get; set; }
    public double Compatibility { get; set; }
}

public static class Mind
{
    public static string Decide(Person person, double simSecond, IReadOnlyList<MindAction> actions)
    {
        string? bestId = null;
        var best = double.NegativeInfinity;
        foreach (var action in actions)
        {
            var urge = action.Need switch
            {
                "appetite" => 100 - person.Needs.Hunger,
                "stamina" => 100 - person.Needs.Energy,
                "company" => 100 - person.Needs.Social,
                "purpose" => 100 - person.Needs.Purpose,
                _ => 0,
            };
            var distance = Rules.Hypot(action.X - person.X, action.Z - person.Z);
            var score = urge * action.Effect - distance * 0.35 + action.SocialBias;
            if (action.Id != null && (bestId == null || score > best || (score == best && string.CompareOrdinal(action.Id, bestId) < 0)))
            {
                best = score;
                bestId = action.Id;
            }
        }
        var idle = 8.0;
        return bestId != null && best > idle ? bestId : "";
    }
}

public sealed class MindAction
{
    public string Id { get; set; } = "";
    public string Need { get; set; } = "";
    public double Effect { get; set; }
    public double X { get; set; }
    public double Z { get; set; }
    public double SocialBias { get; set; }
}

public sealed class Look
{
    public double Height { get; set; } = 0.5;
    public string Skin { get; set; } = "#e2ab85";
    public string Hair { get; set; } = "long";
    public string HairColor { get; set; } = "#b5522a";
    public string Top { get; set; } = "#c8202c";
    public string Bottom { get; set; } = "#4a5a7a";
}
