using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>Someone to be put on the lane: who they are, and what they come with. What is null is made up for them from their name and the seed.</summary>
public sealed record CastPerson(string First, string Family, double Years, string Frame)
{
    public Traits? Nature { get; init; }
    public LookV2? Look { get; init; }
    /// <summary>A career id, or null: no work.</summary>
    public string? Career { get; init; }
    /// <summary>The post they hold there, 0 for the first.</summary>
    public int Rung { get; init; }
    /// <summary>Skill → points (twenty to a level).</summary>
    public IReadOnlyList<(string Skill, double Points)> Skills { get; init; } = Array.Empty<(string, double)>();
    /// <summary>Fears, memories and a want of their own. Ties go in <see cref="CastHousehold.Ties"/>.</summary>
    public Backstory? Story { get; init; }
}

/// <summary>
/// What two people of a household are to each other, by their places in its list. <c>Kind</c> is "partners",
/// "parent" (the first is a parent of the second), "siblings", or any other of <see cref="Life.TIES"/>.
/// </summary>
public sealed record CastTie(int A, int B, string Kind);

/// <summary>A household to be put in a house.</summary>
public sealed record CastHousehold
{
    public string House { get; init; } = "";
    /// <summary>"rent" or "own".</summary>
    public string Tenure { get; init; } = "rent";
    public double Marks { get; init; } = 40;
    public IReadOnlyList<CastPerson> People { get; init; } = Array.Empty<CastPerson>();
    public IReadOnlyList<CastTie> Ties { get; init; } = Array.Empty<CastTie>();
    /// <summary>Just come to the lane, as the player's own household is; else they have been here for years.</summary>
    public bool New { get; init; }
}

/// <summary>
/// Putting people on the lane before its first morning: a household into a house, a house emptied, a lane with
/// nobody on it. Everyone is made whole from their own particulars (<see cref="Lodging.NewPerson"/>): nobody is a copy.
/// </summary>
public static class Casting
{
    /// <summary>
    /// The ids of the lane's first nine. Some of the base sim knows them by name (the stall Jonah minds, Adele's reading,
    /// Mira and Jonah being brother and sister), so nobody else is ever given one.
    /// </summary>
    static readonly HashSet<string> KEPT = new() { "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" };

    /// <summary>An id for someone new called this.</summary>
    public static string IdFor(World world, string first)
    {
        var id = Family.FreshId(world, first);
        if (!KEPT.Contains(id)) return id;
        for (var n = 2; ; n++)
            if (world.Agents.All((agent) => agent.Id != $"{id}-{n}") && Family.PersonOf(world, $"{id}-{n}") == null) return $"{id}-{n}";
    }

    /// <summary>A nature of their own, from who they are and nothing else.</summary>
    public static Traits NatureOf(World world, string id)
    {
        double Of(string axis) => Math.Round(0.15 + Life.Hash(world, id, axis) * 0.75, 2);
        return new Traits { Sociability = Of("sociability"), Diligence = Of("diligence"), Playfulness = Of("playfulness"), Neatness = Of("neatness"), NightOwl = Life.Hash(world, id, "owl") < 0.2 };
    }

    /// <summary>How many a house sleeps, with every bed there is a place for.</summary>
    public static int Sleeps(World world, string house)
    {
        var home = world.Households.FirstOrDefault((item) => item.HomeChunkId == house);
        // (Fitted out from the start, a house has walls of its own, and beds are set down where there is room: as many as in the same house
        // with its set places, and not just the one more that a house somebody is living in is counted for.)
        if (world.Buildings.TryGetValue(house, out var shell) && shell.Walls.Count > 0)
            return world.Objects.Count((obj) => obj.ChunkId == house && obj.Unreachable != true && ObjectActions.FixtureOf(obj) == "bed")
                + Furnish.PIECES.Concat(Furnish.SPARES).Count((piece) => piece.ChunkId == house && piece.Kind == "bed" && !world.Objects.Any((obj) => obj.Id == piece.Id));
        return Lodging.BedRoom(world, house) + (home?.MemberIds.Count ?? 0) + (home == null ? 0 : Family.InfantsAt(world, home.Id).Count());
    }

    /// <summary>
    /// Put this household in its house, which must be empty. Returns each person's id, in the order they were given (a
    /// little one under five is an infant of the house, not yet a resident).
    /// </summary>
    public static List<string> Place(World world, CastHousehold cast)
    {
        Life.Ensure(world);
        var state = Family.StateOf(world);
        var home = Lodging.Found(world, cast.House, Math.Max(0, Math.Floor(cast.Marks)));
        if (cast.Tenure == "own") Own(world, home);
        var ids = new List<string>();
        var today = Math.Floor(world.Clock.Day);
        // The tree first: a person is born knowing their family.
        for (var i = 0; i < cast.People.Count; i++)
        {
            var person = cast.People[i];
            var id = IdFor(world, person.First);
            ids.Add(id);
            state.People.Add(new TreePerson { Id = id, Name = NameOf(person), Frame = person.Frame, Came = cast.New ? today : null });
        }
        foreach (var tie in cast.Ties.Where((tie) => tie.Kind == "parent"))
        {
            var child = Family.PersonOf(state, ids[tie.B])!;
            if (child.Parents.Count < 2 && !child.Parents.Contains(ids[tie.A])) child.Parents.Add(ids[tie.A]);
        }
        // And everything that follows from it: a sister's brother, a grandmother's sister, the little ones too.
        var family = new Kinship(ids.Count, cast.Ties);
        void Both(int a, int b, Func<TreePerson, List<string>> list)
        {
            foreach (var (me, other) in new[] { (a, b), (b, a) }) if (!list(Family.PersonOf(state, ids[me])!).Contains(ids[other])) list(Family.PersonOf(state, ids[me])!).Add(ids[other]);
        }
        for (var i = 0; i < ids.Count; i++) for (var j = i + 1; j < ids.Count; j++) if (family.Siblings(i, j)) Both(i, j, (person) => person.Siblings ??= new());
        for (var i = 0; i < ids.Count; i++) for (var j = i + 1; j < ids.Count; j++) if (family.Kin(i, j) && Family.Relation(world, ids[i], ids[j]) == "") Both(i, j, (person) => person.Kin ??= new());
        // The grown ones, then the children, who take after them.
        foreach (var i in Enumerable.Range(0, cast.People.Count).OrderByDescending((i) => cast.People[i].Years))
        {
            var person = cast.People[i];
            var next = new RngStream((uint)(Life.Hash(world, ids[i], "made") * uint.MaxValue)).Next;
            var parents = Family.PersonOf(state, ids[i])!.Parents;
            var look = person.Look != null ? JsJson.CloneExact(person.Look) : LookFor(world, parents, person.Frame, person.Years, next);
            if (person.Years < 5)
            {
                var nature = person.Nature ?? NatureOf(world, ids[i]);
                state.Infants.Add(new Infant { Id = ids[i], Name = NameOf(person), HouseholdId = home.Id, Years = Math.Max(0, person.Years), Look = look, Traits = nature, Fed = 85, Comfort = 85, Clean = 85, Rest = 80, CaredAt = Life.Now(world) });
                Furnish.Cot(world, home.Id);
                continue;
            }
            var agent = Lodging.NewPerson(world, home, ids[i], NameOf(person), look, person.Years, person.Nature ?? NatureOf(world, ids[i]));
            Life.EnsureAgent(world, agent);
            foreach (var (skill, points) in person.Skills) SetSkill(agent, skill, points);
            if (person.Career != null && Grown.Is(agent)) Employ(world, agent, person.Career, person.Rung);
        }
        foreach (var id in ids) if (world.Agents.Any((agent) => agent.Id == id)) Family.LinkKin(world, id);
        Know(world, home, ids, cast.Ties);
        for (var i = 0; i < ids.Count; i++)
            if (cast.People[i].Story is { IsEmpty: false } story && world.Agents.Any((agent) => agent.Id == ids[i])) Life.SeedBackstory(world, ids[i], story);
        Stand(world, home);
        foreach (var id in ids) Lifespan.Settle(world, id);
        return ids;
    }

    static string NameOf(CastPerson person) => string.Join(" ", new[] { person.First.Trim(), person.Family.Trim() }.Where((part) => part.Length > 0));

    static readonly string[] GREY = { "#8c8c92", "#d8d4cc" };

    /// <summary>A look for somebody nobody has drawn: after their parents, if those are here, with hair as old as they are.</summary>
    static LookV2 LookFor(World world, List<string> parents, string frame, double years, Func<double> next)
    {
        var look = Drawn(world, parents, frame, next);
        var hair = look.Person.HairColor;
        var natural = LookData.NATURAL_HAIR.Contains(hair.Base);
        // (Green is for the young, and grey is not; between fifty and seventy it goes, for most.)
        if (next() < (years - 48) / 20) hair.Base = GREY[next() < 0.5 ? 0 : 1];
        else if (!natural && years is < 15 or > 36 || GREY.Contains(hair.Base))
        {
            var others = LookData.NATURAL_HAIR.Where((hex) => !GREY.Contains(hex)).OrderBy((hex) => hex, StringComparer.Ordinal).ToList();
            hair.Base = others[Math.Min(others.Count - 1, (int)(next() * others.Count))];
        }
        if (!LookData.NATURAL_HAIR.Contains(hair.Tips ?? hair.Base)) hair.Tips = null;
        return look;
    }

    static LookV2 Drawn(World world, List<string> parents, string frame, Func<double> next)
    {
        var looks = parents.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)?.Look?.Person).Where((look) => look != null).ToList();
        return looks.Count > 0 ? Genetics.ChildOf(looks[0]!, looks[^1]!, LookData.CATALOGUE, next, frame) : LookRandom.RandomLook(LookData.CATALOGUE, next, frame);
    }

    static void Own(World world, Household home)
    {
        home.Tenure = "own";
        world.Economy = world.Economy with
        {
            Households = world.Economy.Households.Select((item) => item.Id == home.Id ? item with { WeeklyRentMarks = 0 } : item).ToList(),
            Leases = world.Economy.Leases.Select((lease) => lease.PlaceId == home.HomeChunkId ? lease with { WeeklyRentMarks = 0 } : lease).ToList(),
        };
    }

    static void SetSkill(Agent agent, string id, double points)
    {
        if (!Skills.Known(id) || !(points > 0)) return;
        var kept = (agent.Skills ?? new List<Skill>()).Where((skill) => skill.Id != id || skill.Part != Skills.PART);
        agent.Skills = kept.Append(new Skill { Id = id, Part = Skills.PART, Tick = Math.Clamp(points, 0, 100) }).ToList();
    }

    /// <summary>Leave no more than this many of a workplace's posts with whoever is on the lane now; the rest never had one.</summary>
    internal static void Spare(World world, string careerId, int most)
    {
        var holders = world.Economy.Households.SelectMany((home) => home.Employments).Where((job) => job.CareerId == careerId).OrderByDescending((job) => job.StepIndex).ThenBy((job) => job.CharacterId, StringComparer.Ordinal).Select((job) => job.CharacterId).ToList();
        foreach (var id in holders.Skip(Math.Max(0, most)))
        {
            Life.SetEmployment(world, id, (had, _) => (null, had != null));
            if (world.Agents.FirstOrDefault((agent) => agent.Id == id) is not { Life: { } life } agent) continue;
            (life.Step, life.Standing, life.Work) = (-1, 0, null);
            if (agent.Action?.Type is "shift" or "ride" || agent.Action?.Next?.Type is "shift" or "board") (agent.Action, agent.Channels) = (null, null);
        }
    }

    /// <summary>They have held this post a good while: nothing is told, and nobody remembers being taken on.</summary>
    static void Employ(World world, Agent agent, string careerId, int rung)
    {
        if (Workplaces.WORK_SITES.FirstOrDefault((site) => site.CareerId == careerId) is not { } site) return;
        rung = Math.Clamp(rung, 0, Careers.Rungs(careerId) - 1);
        var top = Catalog.CAREERS.First((career) => career.Id == careerId).Steps.Count - 1;
        Life.SetEmployment(world, agent.Id, (_, _) => (new Employment { CharacterId = agent.Id, CareerId = careerId, WorkplacePlaceId = site.Id, StepIndex = Math.Min(rung, top), BlocksOnStep = 0, BankedSimSeconds = 0 }, true));
        var life = agent.Life!;
        life.Work = new WorkBook { Since = Math.Floor(world.Clock.Day), Above = Math.Max(0, rung - top) };
        life.Step = Life.JobStep(world, agent.Id);
        life.Standing = 2;
        if (rung > 0) WorkWear.On(agent, careerId, rung);
    }

    /// <summary>What the people of a house are to each other: the ties given, and the ordinary knowing of those who share a roof.</summary>
    static void Know(World world, Household home, List<string> ids, IReadOnlyList<CastTie> ties)
    {
        Agent? At(int i) => i >= 0 && i < ids.Count ? world.Agents.FirstOrDefault((agent) => agent.Id == ids[i]) : null;
        var told = new HashSet<(int, int)>();
        foreach (var tie in ties)
        {
            if (tie.Kind == "parent")
            {
                told.Add((Math.Min(tie.A, tie.B), Math.Max(tie.A, tie.B)));
                if (At(tie.A) is not { } parent) continue;
                if (At(tie.B) is { } child) Upbringing.Dear(world, child, parent, 0.75);
                else if (Family.StateOf(world).Infants.FirstOrDefault((infant) => infant.Id == ids[tie.B]) is { } infant) infant.Dear[parent.Id] = 18;
                continue;
            }
            if (tie.Kind == "partners") Family.Pair(world, ids[tie.A], ids[tie.B]);
            if (At(tie.A) is not { } a || At(tie.B) is not { } b) continue;
            told.Add((Math.Min(tie.A, tie.B), Math.Max(tie.A, tie.B)));
            Life.SeedBackstory(world, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, tie.Kind) } });
        }
        for (var i = 0; i < ids.Count; i++)
            for (var j = i + 1; j < ids.Count; j++)
            {
                if (told.Contains((i, j)) || At(i) is not { } a || At(j) is not { } b) continue;
                var word = Family.Relation(world, a.Id, b.Id);
                if (word is "sister" or "brother") { Life.SeedBackstory(world, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, "siblings") } }); continue; }
                if (word is "grandmother" or "grandfather") { Upbringing.Dear(world, a, b, 0.6); continue; }
                if (word is "granddaughter" or "grandson") { Upbringing.Dear(world, b, a, 0.6); continue; }
                Life.SeedBackstory(world, a.Id, new Backstory { Ties = new[] { new BackstoryTie(b.Id, word.Length > 0 ? "family" : "neighbours") } });
            }
        // (A partner of a parent who is not one themselves has still helped at the cot.)
        foreach (var infant in Family.InfantsAt(world, home.Id))
            foreach (var grown in Family.GrownAt(world, home.Id)) if (!infant.Dear.ContainsKey(grown.Id)) infant.Dear[grown.Id] = 6;
    }

    /// <summary>About the house, each at something of its own, not all of them on the doormat.</summary>
    static void Stand(World world, Household home)
    {
        // (The walk field may still be of whatever was played before this.)
        BuildLife.PublishHousehold(world);
        var people = world.Agents.Where((agent) => agent.HouseholdId == home.Id).ToList();
        var spots = world.Objects.Where((obj) => obj.ChunkId == home.HomeChunkId && (obj.Story ?? 0) == 0 && obj.Unreachable != true && !Grid.BodyBlocked(obj.UseX, obj.UseZ) && Layout.InsideClosedHouse(obj.UseX, obj.UseZ)?.Id == home.HomeChunkId)
            .OrderBy((obj) => Life.Hash(world, home.Id, obj.Id)).ToList();
        var taken = new List<Spot>();
        foreach (var agent in people)
        {
            var spot = spots.FirstOrDefault((obj) => taken.All((at) => JsMath.Hypot(at.X - obj.UseX, at.Z - obj.UseZ) > 0.9));
            if (spot == null) continue;
            spots.Remove(spot);
            taken.Add(new Spot(spot.UseX, spot.UseZ));
            (agent.X, agent.Z, agent.Yaw) = (spot.UseX, spot.UseZ, Math.Atan2(spot.X - spot.UseX, spot.Z - spot.UseZ));
        }
    }

    /// <summary>How two people of different houses know each other already ("old_friends", "exes", "rivals"... of <see cref="Life.TIES"/>).</summary>
    public static void Tie(World world, string a, string b, string kind) =>
        Life.SeedBackstory(world, a, new Backstory { Ties = new[] { new BackstoryTie(b, kind) } });

    // ---- an empty lane, and an emptied house

    /// <summary>The lane with its houses, workplaces and Green, and nobody living on it.</summary>
    internal static World Empty(double seed)
    {
        var world = Worlds.CreateWorld(seed);
        world.Agents.Clear();
        world.Households.Clear();
        world.Relationships.Clear();
        world.Visits.Clear();
        world.ActiveChunks = new List<string>();
        foreach (var obj in world.Objects) obj.OccupantId = null;
        (world.Life, world.Town, world.Society) = (null, null, null!);
        Link.AttachModules(world);
        world.Economy = world.Economy with { Households = new(), Leases = new() };
        SocialModel.EnsureSociety(world);
        var town = Town.Ensure(world);
        (town.Rhythm, town.AshBath, town.Costs) = (true, true, true);
        Life.Ensure(world);
        return world;
    }

    /// <summary>The houses have their people: furnish them, and open the lane on them. Nothing that was done to set them up is news.</summary>
    internal static void Open(World world, string? player = null)
    {
        Furnish.Ensure(world);
        Furnish.Enjoy(world);
        BuildLife.SettleBath(world);
        var opened = Life.Now(world);
        foreach (var agent in world.Agents)
        {
            agent.Role = "resident";
            agent.NeedSet = "wellbeing";
            agent.Goals ??= Goals.SeedGoals(agent, opened);
        }
        var first = world.Agents.FirstOrDefault((agent) => agent.Id == player) ?? world.Agents.First((agent) => Grown.Is(agent));
        (first.Role, first.NeedSet) = ("player", "simple");
        world.Neighborhood = BlockLife.FreshNeighborhood(world);
        Streams.ApplyStream(world);
        Quiet(world);
        foreach (var agent in world.Agents) Moods.Refresh(world, agent);
    }

    /// <summary>A household has come to the lane this morning: the first line of its story.</summary>
    public static void MovedIn(World world, IReadOnlyList<string> ids)
    {
        var people = ids.Select((id) => world.Agents.FirstOrDefault((agent) => agent.Id == id)).Where((agent) => agent?.Life != null).Select((agent) => agent!).ToList();
        if (people.Count == 0 || Households.HouseholdById(world, people[0].HouseholdId) is not { } home) return;
        foreach (var agent in people)
        {
            Life.Remember(world, agent, "moved_in", $"Moved into {home.Name}, all boxes and no kettle", null, 0.5, 60);
            Life.AddMoodlet(world, agent, "new-home", "A new front door", 6, "happy", 1440);
        }
        var names = ids.Select((id) => Family.NameOf(world, id)).ToList();
        Life.Tell(world, $"{Journal.And(names)} {(names.Count == 1 ? "has" : "have")} moved into {home.Name}", people.Select((agent) => agent.Id).ToList(), false, "moved", 80);
    }

    static void Quiet(World world)
    {
        world.Life!.Log.Clear();
        world.Life.Journal = null;
        world.Town!.Notes.Clear();
        Actions.TakeNotices(world);
        world.Town.Seen.Steps.Clear();
        foreach (var home in world.Economy.Households) foreach (var job in home.Employments) world.Town.Seen.Steps[job.CharacterId] = job.StepIndex;
    }

    /// <summary>
    /// Whoever lives in this house lives somewhere else, and always did: for a new game that wants the house. Nobody
    /// is mourned, and nobody left behind remembers them.
    /// </summary>
    public static void Vacate(World world, string house)
    {
        Life.Ensure(world);
        foreach (var home in world.Households.Where((home) => home.HomeChunkId == house).ToList())
        {
            var gone = home.MemberIds.ToHashSet();
            // (The day was set going with some of them in it: whoever is left begins it afresh.)
            foreach (var agent in world.Agents) if (agent.Action != null) (agent.Action, agent.Channels, agent.ThinkAt) = (null, null, 0);
            world.Agents.RemoveAll((agent) => gone.Contains(agent.Id));
            world.Households.Remove(home);
            foreach (var obj in world.Objects) obj.OccupantId = null;
            world.Economy = world.Economy with { Households = world.Economy.Households.Where((item) => item.Id != home.Id).ToList(), Leases = world.Economy.Leases.Where((lease) => lease.PlaceId != house).ToList() };
            world.Visits.RemoveAll((visit) => visit.HostHouseholdId == home.Id || gone.Contains(visit.GuestId));
            world.Relationships.RemoveAll((row) => gone.Contains(row.A) || gone.Contains(row.B));
            world.Society.Feelings.RemoveAll((row) => gone.Contains(row.From) || gone.Contains(row.To));
            world.Society.Kin.RemoveAll((row) => gone.Contains(row.A) || gone.Contains(row.B));
            var life = world.Life!;
            life.Bonds.RemoveAll((bond) => gone.Contains(bond.A) || gone.Contains(bond.B));
            life.Promises.RemoveAll((row) => gone.Contains(row.From) || gone.Contains(row.To));
            life.Tidy.Remove(home.Id);
            if (life.Family is { } family)
            {
                foreach (var infant in family.Infants.Where((infant) => infant.HouseholdId == home.Id).ToList()) { family.Infants.Remove(infant); gone.Add(infant.Id); }
                world.Objects = world.Objects.Where((obj) => obj.Kind != "cot" || obj.ChunkId != house).ToList();
                family.People.RemoveAll((person) => gone.Contains(person.Id));
                foreach (var person in family.People)
                {
                    person.Parents.RemoveAll(gone.Contains);
                    person.Partners?.RemoveAll(gone.Contains);
                    person.Siblings?.RemoveAll(gone.Contains);
                    person.Kin?.RemoveAll(gone.Contains);
                }
            }
            foreach (var other in world.Agents)
            {
                other.Memory.RemoveAll((memory) => memory.About != null && gone.Contains(memory.About) || memory.Participants?.Any(gone.Contains) == true);
                other.Life?.Wants.RemoveAll((want) => want.Target != null && gone.Contains(want.Target));
            }
            if (world.BondCity is { } city)
            {
                city.People.RemoveAll((row) => gone.Contains(row.Id));
                city.Bonds.RemoveAll((row) => gone.Contains(row.FromId) || gone.Contains(row.ToId));
                city.Memories.RemoveAll((row) => gone.Contains(row.ActorId) || gone.Contains(row.ParticipantA) || gone.Contains(row.ParticipantB));
            }
            SocialModel.EnsureSociety(world);
        }
        // Newcomers' beds go with the newcomers; the house keeps what it always had.
        world.Objects = world.Objects.Where((obj) => obj.ChunkId != house || !Furnish.IsSpare(obj.Id)).ToList();
    }
}
