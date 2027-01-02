using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Families (docs/families.md): the tree everyone on the lane belongs to, and the clockwork of having
/// children, raising them, growing old and being missed. This part holds the tree and who is what to whom;
/// <see cref="Expect"/> has the talk about a child and the wait for one, <see cref="Care"/> the babies and
/// toddlers, <see cref="Upbringing"/> school and home life, <see cref="Passing"/> death and grief, and
/// <see cref="Lodging"/> houses, work and newcomers. It runs in the lane the game opens, on the life layer's minute.
/// </summary>
public static partial class Family
{
    public static bool On(World world) => Life.On(world) && Rhythm.On(world);

    public static FamilyState StateOf(World world) => (world.Life ??= new LifeState()).Family ??= new FamilyState();

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    /// <summary>Everyone living here is in the tree. Called whenever the life layer makes sure of itself.</summary>
    public static void Ensure(World world)
    {
        if (!On(world) || world.Life == null) return;
        var state = StateOf(world);
        foreach (var agent in world.Agents)
        {
            var person = PersonOf(state, agent.Id);
            if (person == null)
            {
                state.People.Add(new TreePerson { Id = agent.Id, Name = agent.Name, Frame = agent.Look?.Person.Frame ?? agent.Appearance.Frame });
                continue;
            }
            if (person.Name != agent.Name) person.Name = agent.Name;
        }
    }

    public static void Tick(World world, double minute, double crossed, bool halfHour, bool newDay)
    {
        if (!On(world)) return;
        if (newDay)
        {
            Lodging.NewDay(world);
            Passing.NewDay(world);
            Upbringing.NewDay(world);
            Care.NewDay(world);
        }
        Care.Tick(world, minute, crossed);
        Upbringing.Tick(world, minute);
        if (!halfHour) return;
        Expect.Tick(world);
        Passing.Tick(world);
        Couples(world);
        Grown.Guard(world);
    }

    /// <summary>Those who made a home together are written down as each other's in the tree.</summary>
    static void Couples(World world)
    {
        foreach (var bond in world.Life!.Bonds) if (bond.Romance == "living") Pair(world, bond.A, bond.B);
    }

    public static void Pair(World world, string a, string b)
    {
        var state = StateOf(world);
        foreach (var (me, other) in new[] { (a, b), (b, a) })
        {
            if (PersonOf(state, me) is not { } person || (person.Partners?.Count > 0 && person.Partners[^1] == other)) continue;
            person.Partners ??= new();
            person.Partners.Remove(other);
            person.Partners.Add(other);
        }
    }

    internal static void Count(World world, string what, double by = 1)
    {
        var counts = StateOf(world).Counts;
        counts[what] = (counts.TryGetValue(what, out var had) ? had : 0) + by;
    }

    public static double CountOf(World world, string what) => world.Life?.Family?.Counts.TryGetValue(what, out var n) == true ? n : 0;

    // ---- the tree

    public static TreePerson? PersonOf(FamilyState? state, string? id)
    {
        if (state == null || id == null) return null;
        foreach (var person in state.People) if (person.Id == id) return person;
        return null;
    }

    public static TreePerson? PersonOf(World world, string? id) => PersonOf(world.Life?.Family, id);

    /// <summary>The first name of anyone in the tree, living, little or gone.</summary>
    public static string NameOf(World world, string? id) =>
        Find(world, id) is { } agent ? Life.First(agent) : PersonOf(world, id) is { } person ? person.Name.Split(' ')[0] : "someone";

    public static IEnumerable<TreePerson> ChildrenOf(World world, string id) =>
        world.Life?.Family?.People.Where((person) => person.Parents.Contains(id)) ?? Enumerable.Empty<TreePerson>();

    static bool Fem(TreePerson person) => person.Frame == "feminine";

    static HashSet<string> ParentsOf(FamilyState state, string id) => new(PersonOf(state, id)?.Parents ?? new());

    static bool Siblings(World world, FamilyState state, string a, string b)
    {
        if (a == b) return false;
        if (ParentsOf(state, a).Overlaps(ParentsOf(state, b))) return true;
        if (PersonOf(state, a)?.Siblings?.Contains(b) == true) return true;
        return world.Society?.Kin.Any((link) => link.Kind == "sibling" && ((link.A == a && link.B == b) || (link.A == b && link.B == a))) == true;
    }

    static IEnumerable<string> SiblingsOf(World world, FamilyState state, string id)
    {
        foreach (var person in state.People) if (Siblings(world, state, id, person.Id)) yield return person.Id;
    }

    /// <summary>
    /// What <paramref name="other"/> is to <paramref name="of"/>: "daughter", "father", "sister", "aunt",
    /// "grandson", "cousin", "partner", "relative"; empty when they are nothing to each other by family.
    /// </summary>
    public static string Relation(World world, string of, string other)
    {
        var state = world.Life?.Family;
        if (state == null || of == other || PersonOf(state, of) is not { } me || PersonOf(state, other) is not { } them) return "";
        var fem = Fem(them);
        if (them.Parents.Contains(of)) return fem ? "daughter" : "son";
        if (me.Parents.Contains(other)) return fem ? "mother" : "father";
        if (Siblings(world, state, of, other)) return fem ? "sister" : "brother";
        foreach (var parent in me.Parents)
        {
            if (PersonOf(state, parent)?.Parents.Contains(other) == true) return fem ? "grandmother" : "grandfather";
            if (Siblings(world, state, parent, other)) return fem ? "aunt" : "uncle";
        }
        foreach (var parent in them.Parents)
        {
            if (PersonOf(state, parent)?.Parents.Contains(of) == true) return fem ? "granddaughter" : "grandson";
            if (Siblings(world, state, parent, of)) return fem ? "niece" : "nephew";
        }
        foreach (var mine in me.Parents) foreach (var theirs in them.Parents) if (Siblings(world, state, mine, theirs)) return "cousin";
        if (Life.RomanceOf(world, of, other) is "partners" or "living") return "partner";
        // (Someone gone was theirs to the end.)
        if (them.Died != null && me.Partners?.Contains(other) == true || me.Died != null && them.Partners?.Contains(of) == true) return "partner";
        // Family, and which sort nobody has said.
        if (me.Kin?.Contains(other) == true || world.Society?.Kin.Any((link) => link.A == of && link.B == other || link.A == other && link.B == of) == true) return "relative";
        return "";
    }

    /// <summary>
    /// A person in a few words, for their card: what they are to the one looking ("your sister" is left to the
    /// view: this says "Mira's sister"), and whose child or partner they are.
    /// </summary>
    public static string Line(World world, string id, string? looking = null)
    {
        var parts = new List<string>();
        if (PersonOf(world, id) is not { } person) return "";
        if (looking != null && looking != id && Relation(world, looking, id) is { Length: > 0 } word) parts.Add($"{NameOf(world, looking)}'s {word}");
        var parents = person.Parents.Where((parent) => parent != looking).ToList();
        if (parents.Count > 0 && !(parts.Count > 0 && person.Parents.Contains(looking ?? ""))) parts.Add($"{Journal.And(parents.Select((parent) => NameOf(world, parent)).ToList())}'s {(Fem(person) ? "daughter" : "son")}");
        var partner = Life.PartnerOf(world, id);
        if (partner != null && partner != looking && Life.RomanceOf(world, id, partner) is "partners" or "living") parts.Add($"{NameOf(world, partner)}'s partner");
        var children = ChildrenOf(world, id).Where((child) => child.Died == null).ToList();
        if (parts.Count < 2 && children.Count > 0 && children.All((child) => child.Id != looking)) parts.Add($"parent of {Journal.And(children.Take(3).Select((child) => child.Name.Split(' ')[0]).ToList())}");
        return string.Join(" · ", parts.Take(2));
    }

    /// <summary>Write the family ties of someone new on the lane where the rest of the sim looks for them (<see cref="SocialModel.IsKin"/>).</summary>
    public static void LinkKin(World world, string id)
    {
        SocialModel.EnsureSociety(world);
        foreach (var other in world.Agents)
        {
            if (other.Id == id || SocialModel.IsKin(world, id, other.Id)) continue;
            var word = Relation(world, id, other.Id);
            if (word is "" or "partner") continue;
            world.Society.Kin.Add(new KinLink { A = id, B = other.Id, Kind = word is "sister" or "brother" ? "sibling" : word is "mother" or "father" or "daughter" or "son" ? "parent" : "family" });
        }
    }

    public static IEnumerable<Infant> InfantsAll(World world) => world.Life?.Family?.Infants ?? Enumerable.Empty<Infant>();

    /// <summary>The grown people of a household who are there for it (not one who is locked in: core/Sim/Crime).</summary>
    public static List<Agent> GrownAt(World world, string householdId) => world.Agents.Where((agent) => agent.HouseholdId == householdId && Grown.Is(agent) && !Law.Kept(world, agent.Id)).ToList();

    public static IEnumerable<Infant> InfantsAt(World world, string householdId) =>
        world.Life?.Family?.Infants.Where((infant) => infant.HouseholdId == householdId) ?? Enumerable.Empty<Infant>();

    /// <summary>The household the player plays.</summary>
    public static bool Played(World world, string householdId) => world.Agents.Exists((agent) => agent.Role == "player" && agent.HouseholdId == householdId);

    /// <summary>Everyone who eats and sleeps on the lane, the little ones and those on the way too.</summary>
    public static int Heads(World world) => world.Agents.Count + (world.Life?.Family is { } state ? state.Infants.Count + state.Expecting.Count : 0);

    /// <summary>What stays in the family: a child does not carry tales about home, and nobody carries them about a child to those who are raising it.</summary>
    internal static bool Private(World world, Agent speaker, Memory memory, IReadOnlyCollection<string> present)
    {
        if (memory.Kind is "not_ready" or "childhood" or "grief") return true;
        if (Find(world, memory.About) is not { } about) return false;
        if (!Grown.Is(speaker) && about.HouseholdId == speaker.HouseholdId) return true;
        return !Grown.Is(about) && ((memory.Slant ?? 0) < 0 || present.Any((id) => Find(world, id)?.HouseholdId == about.HouseholdId));
    }

    /// <summary>The oldest memory makes room for a new one, but never what a family is made of.</summary>
    internal static void Forget(Agent agent)
    {
        var at = agent.Memory.FindIndex((memory) => !Memories.Milestone(memory) &&
            memory.Kind is not ("childhood" or "keepsake" or "taken_in" or "expecting" or "own_home"));
        if (at >= 0) agent.Memory.RemoveAt(at);
    }

    // ---- names

    static readonly string[] FEM = { "Ada", "Wren", "Cora", "Liv", "Edith", "Nell", "Asha", "Rosa", "Mabel", "Tilda", "Ines", "Juno", "Freya", "Dalia", "Orla", "Hana", "Posy", "Selma", "Yara", "Beth", "Marta", "Iris", "Leni", "Zadie" };
    static readonly string[] MASC = { "Otis", "Theo", "Emil", "Rafi", "Idris", "Arlo", "Jasper", "Finn", "Amos", "Cato", "Milo", "Bram", "Anders", "Luca", "Tariq", "Pim", "Silas", "Osk", "Dev", "Hal", "Nico", "Joss", "Ivo", "Magnus" };
    internal static readonly string[] SURNAMES = { "Marsh", "Okafor", "Lind", "Reyes", "Tanaka", "Abara", "Novak", "Fenn", "Duarte", "Kessler", "Amin", "Thorne", "Vance", "Moreau", "Sato", "Brandt" };

    /// <summary>A first name nobody in the tree has yet, if there is one left.</summary>
    internal static string FreshName(World world, string frame, string salt)
    {
        var names = frame == "feminine" ? FEM : MASC;
        var taken = StateOf(world).People.Select((person) => person.Name.Split(' ')[0]).ToHashSet();
        var at = (int)(Life.Hash(world, salt, "name", world.Clock.Day) * names.Length);
        for (var i = 0; i < names.Length; i++) if (!taken.Contains(names[(at + i) % names.Length])) return names[(at + i) % names.Length];
        return names[at % names.Length];
    }

    internal static string FreshId(World world, string first)
    {
        var bare = new string(first.ToLowerInvariant().Where((c) => c is >= 'a' and <= 'z').ToArray());
        if (bare.Length == 0) bare = "person";
        var id = bare;
        for (var n = 2; world.Agents.Any((agent) => agent.Id == id) || PersonOf(world, id) != null; n++) id = $"{bare}-{n}";
        return id;
    }

    /// <summary>The player names a child of the household (or changes a name later).</summary>
    public static bool Rename(World world, string id, string first)
    {
        var name = new string(first.Trim().Where((c) => char.IsLetter(c) || c is ' ' or '-' or '\'').Take(18).ToArray()).Trim();
        if (name.Length == 0 || PersonOf(world, id) is not { } person) return false;
        name = char.ToUpperInvariant(name[0]) + name[1..];
        var family = person.Name.Contains(' ') ? person.Name[person.Name.IndexOf(' ')..] : "";
        person.Name = name + family;
        if (world.Life!.Family!.Infants.FirstOrDefault((infant) => infant.Id == id) is { } infant) infant.Name = person.Name;
        if (Find(world, id) is { } agent) agent.Name = person.Name;
        return true;
    }

    // ---- birthdays and other days people gather for

    internal static void OnBirthday(World world, Agent agent, double years)
    {
        if (!On(world) || !Lifespan.On(world)) return;
        // The one whose day it is has people round, or a grown-up at home does it for them.
        var host = Grown.Is(agent) ? agent : GrownAt(world, agent.HouseholdId).OrderByDescending((a) => Relation(world, agent.Id, a.Id) is "mother" or "father" ? 1 : 0).FirstOrDefault();
        if (host == null) return;
        var guests = Close(world, agent.Id, 30).Where((other) => other.Id != host.Id).Take(8).Select((other) => other.Id).ToList();
        if (guests.Count == 0) return;
        if (agent.Id != host.Id && !guests.Contains(agent.Id)) guests.Insert(0, agent.Id);
        var day = Math.Floor(world.Clock.Day) + (world.Clock.Minute < 14 * 60 ? 0 : 1);
        if (Happenings.HostGathering(world, host.Id, "birthday", $"{Life.First(agent)}'s birthday", day, 17 * 60 + 30, 20 * 60, null, guests) is { } item)
            StateOf(world).Occasions.Add(new Occasion { EventId = item.Id, Kind = "birthday", About = agent.Id, Name = Life.First(agent) });
    }

    /// <summary>How much a birthday or a farewell draws someone, by what the one it is for is (or was) to them.</summary>
    internal static double Calls(World world, TownEvent item, Agent agent)
    {
        var about = world.Life?.Family?.Occasions.FirstOrDefault((row) => row.EventId == item.Id)?.About;
        if (about == null || about == agent.Id) return about == null ? 6 : 40;
        var grief = agent.Memory.Any((memory) => memory.Kind == "grief" && memory.About == about);
        return item.Kind == "farewell" ? grief ? 60 : 26 : 14 + Fondness(world, agent, about) * 0.35;
    }

    internal static void OnStage(World world, Agent agent, string before, string stage)
    {
        if (!On(world)) return;
        if (before == "teen" && stage == "young") Upbringing.ComeOfAge(world, agent);
    }

    /// <summary>The people closest to someone: family first, then by friendship, at least this fond.</summary>
    internal static List<Agent> Close(World world, string id, double least)
    {
        var rows = new List<(Agent Who, double How)>();
        foreach (var other in world.Agents)
        {
            if (other.Id == id) continue;
            var how = Fondness(world, other, id);
            if (how >= least) rows.Add((other, how));
        }
        return rows.OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal).Select((row) => row.Who).ToList();
    }

    /// <summary>How dear someone is to a person, 0 to about 120: friendship, more for family and a partner.</summary>
    public static double Fondness(World world, Agent me, string id)
    {
        var row = world.Society?.Feelings.FirstOrDefault((item) => item.From == me.Id && item.To == id);
        var how = Math.Max(0, (row?.Friendship ?? 0) * 0.7 + (row?.Closeness ?? 0) * 0.3 - (row?.Resentment ?? 0) * 0.4);
        return how + Relation(world, me.Id, id) switch
        {
            "partner" => 45,
            "mother" or "father" or "daughter" or "son" => 45,
            "sister" or "brother" => 32,
            "grandmother" or "grandfather" or "granddaughter" or "grandson" => 28,
            "" => me.HouseholdId == Find(world, id)?.HouseholdId ? 12 : 0,
            _ => 18,
        };
    }

    /// <summary>A gathering ended: a birthday or a farewell leaves its mark on whoever came, and on whom it was for.</summary>
    internal static void OnGathered(World world, TownEvent item)
    {
        var state = world.Life?.Family;
        var occasion = state?.Occasions.FirstOrDefault((row) => row.EventId == item.Id);
        if (occasion == null) return;
        state!.Occasions.Remove(occasion);
        var here = item.Came.Distinct().Select((id) => Find(world, id)).Where((agent) => agent?.Life != null).Select((agent) => agent!).ToList();
        if (occasion.Kind == "farewell")
        {
            foreach (var agent in here)
            {
                foreach (var memory in agent.Memory) if (memory.Kind == "grief" && memory.About == occasion.About) memory.Weight = Math.Max(20, (memory.Weight ?? 0) - 16);
                Life.Remember(world, agent, "farewell", $"We said goodbye to {occasion.Name} together", null, 0.35, 52);
                Life.AddMoodlet(world, agent, "farewell", $"Remembered {occasion.Name} together", 5, "content", 1440);
            }
            if (here.Count > 0) Journal.Note(world, "farewell", 84, $"{Journal.And(here.Take(3).Select(Life.First).ToList())}{(here.Count > 3 ? $" and {here.Count - 3} more" : "")} gathered on the Green to remember {occasion.Name}", here.Take(4).Select((agent) => agent.Id).ToArray());
            return;
        }
        var star = Find(world, occasion.About);
        if (star == null) return;
        var guests = here.Where((agent) => agent.Id != star.Id && agent.HouseholdId != star.HouseholdId).ToList();
        foreach (var guest in here.Where((agent) => agent.Id != star.Id))
        {
            Life.AddMoodlet(world, guest, "party", $"{occasion.Name}'s birthday", 4, "happy", 600);
            SocialModel.Nudge(world, guest.Id, star.Id, ("friendship", 2), ("familiarity", 2));
            SocialModel.Nudge(world, star.Id, guest.Id, ("friendship", 3), ("familiarity", 2));
        }
        if (guests.Count > 0)
        {
            Life.AddMoodlet(world, star, "party", $"{Journal.And(guests.Take(3).Select(Life.First).ToList())} came for my birthday", Math.Min(10, 4 + guests.Count * 2), "happy", 1440);
            Life.Remember(world, star, "party", $"{Journal.And(guests.Take(3).Select(Life.First).ToList())} came to my birthday", guests[0].Id, 0.6, 58);
            if (star.Life!.Youth is { } youth) youth.Warm += 2;
        }
    }

    /// <summary>
    /// Someone moved house: their children go with them where nobody else who raised them stays behind, and a
    /// home left without anyone grown sends its young ones to someone who is.
    /// </summary>
    internal static void OnMoved(World world, Agent agent, string fromId)
    {
        if (!On(world) || world.Life?.Family == null || !Grown.Is(agent)) return;
        bool Stays(string child) => GrownAt(world, fromId).Any((other) => Relation(world, child, other.Id) is "mother" or "father");
        foreach (var infant in world.Life.Family.Infants.Where((infant) => infant.HouseholdId == fromId).ToList())
        {
            if (PersonOf(world, infant.Id)?.Parents.Contains(agent.Id) != true || Stays(infant.Id)) continue;
            infant.HouseholdId = agent.HouseholdId;
            Furnish.PackCot(world, fromId);
            Furnish.Cot(world, agent.HouseholdId);
        }
        foreach (var child in world.Agents.Where((other) => other.HouseholdId == fromId && !Grown.Is(other)).ToList())
            if (PersonOf(world, child.Id)?.Parents.Contains(agent.Id) == true && !Stays(child.Id)) Life.Relocate(world, child, agent.HouseholdId);
        if (Households.HouseholdById(world, fromId) is { } home) Passing.TakeIn(world, home);
    }
}
