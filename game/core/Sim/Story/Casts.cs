using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// A lane of other people: the same houses and workplaces, and a cast made from the seed. Households of different
/// shapes (a couple with small children, brothers under one roof, a widow and her grown son), ages from the cot to the
/// seventies, one post each or none, and a few old ties between the houses, good and bad. The same seed is always the
/// same lane. The nine the game has always had are <see cref="Worlds.CreateLane"/>, "Cinder Lane classic".
/// </summary>
public static class Casts
{
    /// <summary>Fewest and most people on a new lane, the little ones counted.</summary>
    public const int FEWEST = 11, MOST = 16;

    // (None of these is anyone at a workplace: Careers.CrewOf. A boss and a neighbour of one name would be a muddle.)
    static readonly string[] FEM =
    {
        "Alma", "Bettina", "Cass", "Delphine", "Elke", "Farah", "Greta", "Hettie", "Imke", "Jessamy", "Kaya", "Lotte", "Marisol", "Noor", "Oona", "Perpetua", "Ruth", "Saoirse", "Thea", "Ulla",
        "Vesna", "Winnie", "Xenia", "Ysolde", "Zora", "Agnes", "Bridie", "Celeste", "Dorrit", "Esme", "Flora", "Gwen", "Honor", "Ingrid", "Joan", "Kirsten", "Leda", "Miriam", "Nadia", "Olive",
        "Pilar", "Roisin", "Sunniva", "Talia", "Una", "Vera", "Wilma", "Yasmin", "Aisha", "Clemence",
    };
    static readonly string[] MASC =
    {
        "Abel", "Bastian", "Conrad", "Dimitri", "Edmund", "Farid", "Gideon", "Hamish", "Ivor", "Johan", "Kit", "Leif", "Matteo", "Niall", "Oren", "Piers", "Quentin", "Rufus", "Stellan", "Tobias",
        "Umar", "Viktor", "Walter", "Yusuf", "Zeb", "Alasdair", "Benedikt", "Casimir", "Dougal", "Ezra", "Felix", "Gabriel", "Henrik", "Isak", "Jonas", "Kasper", "Laszlo", "Mungo", "Nathaniel", "Oskar",
        "Patrick", "Rowan", "Samir", "Tomas", "Ulrich", "Vincent", "Wilfred", "Ambrose", "Bertil", "Cormac",
    };
    static readonly string[] FAMILIES =
    {
        "Adeyemi", "Ashdown", "Barlow", "Bergstrom", "Calloway", "Castellan", "Dunmore", "Eklund", "Farrow", "Fontaine", "Garrick", "Haldane", "Hassan", "Ibarra", "Jarvis", "Keane", "Kowalski", "Larkin", "Lindqvist", "Marchetti",
        "Merrow", "Nakamura", "Nettles", "Oduya", "Osborne", "Penhallow", "Quist", "Rahman", "Redfern", "Sallow", "Sandoval", "Strand", "Tallis", "Thackeray", "Underhill", "Varga", "Wetherby", "Whitlock", "Yarrow", "Zielinski",
    };

    /// <summary>A household's shape: its people as (years from, years to), and who they are to each other.</summary>
    sealed record Shape(string Id, (int From, int To)[] People, CastTie[] Ties, bool Young = false, bool Old = false, bool OneName = true);

    static readonly Shape[] SHAPES =
    {
        new("couple", new[] { (24, 38), (24, 38) }, new CastTie[] { new(0, 1, "partners") }, OneName: false),
        new("settled", new[] { (42, 60), (42, 60) }, new CastTie[] { new(0, 1, "partners") }),
        new("old pair", new[] { (64, 74), (62, 74) }, new CastTie[] { new(0, 1, "partners") }, Old: true),
        new("young family", new[] { (27, 38), (27, 38), (1, 7) }, new CastTie[] { new(0, 1, "partners"), new(0, 2, "parent"), new(1, 2, "parent") }, Young: true),
        new("full house", new[] { (33, 44), (33, 44), (11, 15), (5, 9) }, new CastTie[] { new(0, 1, "partners"), new(0, 2, "parent"), new(1, 2, "parent"), new(0, 3, "parent"), new(1, 3, "parent") }, Young: true),
        new("one and a child", new[] { (28, 42), (6, 13) }, new CastTie[] { new(0, 1, "parent") }, Young: true),
        new("one and two", new[] { (36, 47), (13, 17), (6, 11) }, new CastTie[] { new(0, 1, "parent"), new(0, 2, "parent") }, Young: true),
        new("three ages", new[] { (62, 73), (32, 42), (5, 12) }, new CastTie[] { new(0, 1, "parent"), new(1, 2, "parent") }, Young: true, Old: true),
        new("grown child", new[] { (55, 68), (22, 30) }, new CastTie[] { new(0, 1, "parent") }),
        new("siblings", new[] { (25, 41), (22, 38) }, new CastTie[] { new(0, 1, "siblings") }),
        new("old siblings", new[] { (60, 72), (58, 70) }, new CastTie[] { new(0, 1, "siblings") }, Old: true),
        new("sharers", new[] { (21, 30), (21, 30) }, new CastTie[] { new(0, 1, "friends") }, OneName: false),
        new("three sharers", new[] { (20, 28), (20, 28), (20, 28) }, new CastTie[] { new(0, 1, "old_friends"), new(1, 2, "friends") }, OneName: false),
        new("alone", new[] { (28, 58) }, Array.Empty<CastTie>()),
        new("alone and old", new[] { (66, 76) }, Array.Empty<CastTie>(), Old: true),
        new("uncle and niece", new[] { (46, 62), (15, 19) }, new CastTie[] { new(0, 1, "family") }),
    };

    /// <summary>What may lie between two people of different houses, and how often.</summary>
    static readonly (string Kind, double Weight)[] BETWEEN =
    {
        ("old_friends", 3), ("friends", 4), ("best_friends", 1), ("neighbours", 3), ("exes", 3), ("rivals", 2.6), ("enemies", 0.8), ("secret_crush", 3.4), ("siblings", 1.4), ("dating", 0.8), ("acquaintances", 2),
    };

    /// <summary>A lane from this seed, played by its first household's first grown person until somebody is chosen.</summary>
    public static World CreateLane(double seed) => CreateLane(seed, Array.Empty<string>());

    /// <inheritdoc cref="CreateLane(double)"/>
    /// <param name="not">First names that are spoken for, by a household of the player's own: whoever would have had one has another, and the lane is else the seed's.</param>
    public static World CreateLane(double seed, IReadOnlyCollection<string> not)
    {
        var world = Casting.Empty(seed);
        var next = new RngStream(Salt(seed, "cast")).Next;
        var homes = Draw(world, next, not);
        var ids = homes.Select((home) => Casting.Place(world, home)).ToList();
        Between(world, next, homes, ids);
        Casting.Open(world);
        return world;
    }

    static double Salt(double seed, string what)
    {
        var h = (uint)(long)seed ^ 2166136261u;
        foreach (var c in what) h = unchecked((h ^ c) * 16777619u);
        h ^= h >> 13;
        h = unchecked(h * 0x5bd1e995u);
        return h ^ (h >> 15);
    }

    static T Pick<T>(IReadOnlyList<T> list, Func<double> next) => list[Math.Min(list.Count - 1, (int)(next() * list.Count))];

    static double Between(double from, double to, Func<double> next) => Math.Floor(from + next() * (to - from + 1));

    /// <summary>The households: five or six houses lived in, a mix that has children, somebody old and enough hands for the work.</summary>
    static List<CastHousehold> Draw(World world, Func<double> next, IReadOnlyCollection<string> not)
    {
        // (Ash House, in the middle of everything, is always lived in; one or two others stand empty, and may not for long.)
        var houses = Lodging.HOUSES.Where((house) => house != "ash-house").OrderBy((_) => next()).Prepend("ash-house").Take(next() < 0.55 ? 6 : 5).ToList();
        var shapes = Shapes(houses.Count, next);
        // The big households to the houses with the beds.
        shapes = shapes.OrderByDescending((shape) => shape.People.Count((ages) => ages.To >= 5)).ToList();
        var room = houses.OrderByDescending((house) => Casting.Sleeps(world, house)).ToList();
        var careers = Workplaces.WORK_SITES.Select((site) => site.CareerId).OrderBy((_) => next()).ToList();
        var (fem, masc, families) = (FEM.OrderBy((_) => next()).ToList(), MASC.OrderBy((_) => next()).ToList(), FAMILIES.OrderBy((_) => next()).ToList());
        string Taken(List<string> names) { var name = names[0]; names.RemoveAt(0); return name; }
        var list = new List<CastHousehold>();
        var idle = 0;
        for (var i = 0; i < shapes.Count; i++)
        {
            var shape = shapes[i];
            var family = Taken(families);
            var people = new List<CastPerson>();
            var years = Ages(shape, next);
            for (var k = 0; k < shape.People.Length; k++)
            {
                var frame = next() < 0.5 ? "feminine" : "masculine";
                var last = k == 0 || shape.OneName ? family : Taken(families);
                var nature = new Traits { Sociability = Spread(next), Diligence = Spread(next), Playfulness = Spread(next), Neatness = Spread(next), NightOwl = next() < 0.2 };
                string? career = null;
                var skills = new List<(string, double)>();
                if (years[k] >= Grown.YEARS && years[k] < Lodging.RETIRES - 2 && careers.Count > 0)
                {
                    // Most have work. A few are between jobs, which is a story of its own.
                    if (idle < 2 && next() < 0.14) idle++;
                    else career = Taken(careers);
                }
                var been = Math.Clamp((years[k] - 18) / 40, 0, 1);
                if (career != null && Careers.CrewOf(career) is { } crew)
                {
                    skills.Add((crew.Main, Math.Floor(4 + been * 30 + next() * 14)));
                    skills.Add((crew.Second, Math.Floor(next() * 22)));
                }
                if (years[k] >= 12 && next() < 0.7) skills.Add((Pick(Skills.IDS.Where((id) => skills.All((had) => had.Item1 != id)).ToList(), next), Math.Floor(6 + next() * (14 + been * 34))));
                var pool = frame == "feminine" ? fem : masc;
                var first = Taken(pool);
                // (The last of the list, or everybody after them would be called something else.)
                if (not.Contains(first) && pool.FindLastIndex((name) => !not.Contains(name)) is >= 0 and var spare) { first = pool[spare]; pool.RemoveAt(spare); }
                people.Add(new CastPerson(first, last, years[k], frame) { Nature = nature, Career = career, Rung = career != null && been > 0.4 && next() < 0.45 ? 1 : 0, Skills = skills, Story = Past(years[k], next) });
            }
            var grown = years.Count((age) => age >= Grown.YEARS);
            var own = years.Max() >= 40 ? next() < 0.7 : next() < 0.2;
            list.Add(new CastHousehold { House = room[i], Tenure = own ? "own" : "rent", Marks = Math.Floor(14 + next() * 26 + grown * 6 + (years.Max() >= 50 ? next() * 40 : 0)), People = people, Ties = shape.Ties });
        }
        return list;
    }

    /// <summary>A first name nobody in this list has, for someone being made.</summary>
    public static string NameFor(string frame, Func<double> next, IReadOnlyCollection<string> not)
    {
        var names = (frame == "feminine" ? FEM : MASC).Where((name) => !not.Contains(name)).ToList();
        return Pick(names, next);
    }

    /// <summary>The body a first name of ours goes with.</summary>
    public static string FrameOf(string first) => Array.IndexOf(MASC, first) >= 0 ? "masculine" : "feminine";

    public static string FamilyFor(Func<double> next) => Pick(FAMILIES, next);

    static double Spread(Func<double> next) => Math.Round(0.12 + next() * 0.78, 2);

    static List<Shape> Shapes(int count, Func<double> next)
    {
        List<Shape> best = new();
        for (var tries = 0; tries < 60; tries++)
        {
            var drawn = SHAPES.OrderBy((_) => next()).Take(count).ToList();
            best = drawn;
            var heads = drawn.Sum((shape) => shape.People.Length);
            var grown = drawn.Sum((shape) => shape.People.Count((ages) => ages.From >= 18));
            if (heads is >= FEWEST and <= MOST && grown is >= 8 and <= 12 && drawn.Any((shape) => shape.Young) && drawn.Any((shape) => shape.Old) && drawn.Count((shape) => shape.Young) <= 3) return drawn;
        }
        return best;
    }

    /// <summary>Ages that fit together: partners near each other, a parent old enough, a brother not a generation off.</summary>
    static List<double> Ages(Shape shape, Func<double> next)
    {
        List<double> years = new();
        for (var tries = 0; tries < 80; tries++)
        {
            years = shape.People.Select((ages) => Between(ages.From, ages.To, next)).ToList();
            var fits = shape.Ties.All((tie) =>
            {
                var gap = years[tie.A] - years[tie.B];
                return tie.Kind switch { "partners" => Math.Abs(gap) <= 11 && Grown.Fits(years[tie.A], years[tie.B]), "parent" => gap is >= 20 and <= 46, "siblings" => Math.Abs(gap) is >= 1 and <= 12, _ => true };
            });
            if (fits) return years;
        }
        return years;
    }

    /// <summary>What they are afraid of, and what they would like next. What they remember comes with their ties.</summary>
    static Backstory? Past(double years, Func<double> next)
    {
        if (years < 13) return null;
        var story = Backstory.EMPTY;
        if (next() < 0.5) story = story.WithFear(Pick(Life.FEAR_KINDS.Where((fear) => years >= 18 || fear != "job").ToList(), next), true);
        var memories = years >= 18 && next() < 0.4
            ? new[] { next() < 0.5 ? new BackstoryMemory("moved_in", Pick(new[] { "Came to Cinder Lane with two suitcases", "Painted the kitchen the week we came", "Slept on the floor here the first night, and well" }, next), null, 20)
                : next() < 0.5 ? new BackstoryMemory("promoted", Pick(new[] { "Trusted with the keys at work", "Was kept on when others were not" }, next), null, 12)
                : new BackstoryMemory("lost_job", Pick(new[] { "Let go from the old place across the water", "The mill shut, and that was that" }, next), null, 26) }
            : Array.Empty<BackstoryMemory>();
        return story with { Memories = memories };
    }

    /// <summary>The ties between houses, four to seven of them, and no two of the same house pair for pair.</summary>
    static void Between(World world, Func<double> next, List<CastHousehold> homes, List<List<string>> ids)
    {
        var people = homes.SelectMany((home, h) => home.People.Select((person, p) => (Home: h, Person: person, Id: ids[h][p]))).Where((row) => row.Person.Years >= 13).ToList();
        var close = new HashSet<(int, int)>();
        static (int, int) Houses(int a, int b) => a < b ? (a, b) : (b, a);
        var made = new HashSet<string>();
        var wanted = Between(4, 7, next);
        for (var tries = 0; tries < 200 && made.Count < wanted; tries++)
        {
            var (a, b) = (Pick(people, next), Pick(people, next));
            if (a.Home == b.Home || made.Contains(a.Id + b.Id) || made.Contains(b.Id + a.Id)) continue;
            var at = next() * BETWEEN.Sum((row) => row.Weight);
            var kind = BETWEEN.First((row) => (at -= row.Weight) < 0).Kind;
            var gap = Math.Abs(a.Person.Years - b.Person.Years);
            var (one, two) = (world.Agents.First((agent) => agent.Id == a.Id), world.Agents.First((agent) => agent.Id == b.Id));
            var romantic = kind is "exes" or "secret_crush" or "dating";
            if (romantic && (!LifeStages.RomanceFits(world, one, two) || kind != "exes" && (Life.Taken(world, one.Id, two.Id) || Life.Taken(world, two.Id, one.Id)))) continue;
            if (romantic && (SocialModel.IsKin(world, one.Id, two.Id) || Family.Relation(world, one.Id, two.Id) != "")) continue;
            if (kind == "siblings" && (gap > 14 || a.Person.Years < 18 || b.Person.Years < 18 || Life.PartnerOf(world, one.Id) == two.Id || SocialModel.IsKin(world, one.Id, two.Id))) continue;
            // (A brother in the one house makes an aunt or an uncle of somebody in the other: not where two of the same houses have been close.)
            if (kind == "siblings" && close.Contains(Houses(a.Home, b.Home))) continue;
            if (kind is "rivals" or "enemies" && (gap > 20 || !Grown.Is(one) || !Grown.Is(two))) continue;
            if (!Grown.Is(one) != !Grown.Is(two) && kind is not ("neighbours" or "acquaintances")) continue;
            Casting.Tie(world, one.Id, two.Id, kind);
            made.Add(a.Id + b.Id);
            if (romantic) close.Add(Houses(a.Home, b.Home));
        }
        // Everyone else has at least nodded over a hedge, some more than others: nobody starts among strangers only.
        foreach (var a in people)
            foreach (var b in people)
            {
                if (a.Home >= b.Home || made.Contains(a.Id + b.Id) || made.Contains(b.Id + a.Id) || next() > 0.3) continue;
                Casting.Tie(world, a.Id, b.Id, next() < 0.75 ? "acquaintances" : "neighbours");
            }
    }
}
