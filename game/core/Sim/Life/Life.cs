using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// The life layer: memories that matter, moods with causes, wants and fears, bond arcs and life
/// stages. It sits on the base sim (the port of the TypeScript build) and only reads and nudges it,
/// so <see cref="World.LifeOff"/> gives back the base sim unchanged. Everything is local and cheap: it
/// runs once a sim minute (moods), every half hour (wants, bonds, drift), and on events the base sim
/// already has (a talk closing, a use finishing, a shift kept or missed). Randomness comes from a hash
/// of the seed, the people and the minute, never from the world's rng, so it leaves the base stream alone.
/// </summary>
public static partial class Life
{
    /// <summary>
    /// The lane's own calendar: a world at this speed ages by the stages of life (<see cref="Lifespan"/>) where
    /// families are on, and a year a week where they are not. Change it with <see cref="Aging.SetAgeSpeed"/>.
    /// </summary>
    public const double YEARS_PER_DAY = 1.0 / 7;
    /// <summary>How long a notable memory holds: weight lost per sim minute (60 lasts about a week).</summary>
    public const double NOTABLE_FADE = 0.0055;
    public const double HEARD_FADE = 0.011;

    public static bool On(World world) => !world.LifeOff;

    public static double Now(World world) => world.Clock.Day * 1440 + world.Clock.Minute;

    /// <summary>A number in [0, 1) from the seed and some words: the life layer's dice.</summary>
    public static double Hash(World world, string a, string b = "", double salt = 0)
    {
        var h = JsInt.ToUint32(world.Seed) ^ 2166136261u;
        if (h == 0) h = 1;
        foreach (var c in a) h = unchecked((h ^ c) * 16777619u);
        h = unchecked((h ^ '|') * 16777619u);
        foreach (var c in b) h = unchecked((h ^ c) * 16777619u);
        var s = JsInt.ToUint32(salt);
        for (var i = 0; i < 4; i++)
        {
            h = unchecked((h ^ (s & 0xff)) * 16777619u);
            s >>= 8;
        }
        h ^= h >> 13;
        h = unchecked(h * 0x5bd1e995u);
        h ^= h >> 15;
        return h / 4294967296.0;
    }

    public static string First(Agent agent)
    {
        var first = agent.Name.Split(' ')[0];
        return first.Length > 0 ? first : agent.Name;
    }

    internal static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    public static string NameOf(World world, string? id) => Family.NameOf(world, id);

    // ---- state

    /// <summary>Give the world and everyone in it a life, if they have none yet (a new world, an old save).</summary>
    public static LifeState Ensure(World world)
    {
        if (world.Life == null)
        {
            world.Life = new LifeState();
            // The base sim ages people a year a year; with lives, a lane year is a week.
            if (world.AgeYearsPerDay == Aging.DEFAULT_YEARS_PER_DAY) world.AgeYearsPerDay = YEARS_PER_DAY;
        }
        var state = world.Life;
        foreach (var home in world.Households)
        {
            if (!state.Tidy.ContainsKey(home.Id)) state.Tidy[home.Id] = 70;
        }
        foreach (var agent in world.Agents) EnsureAgent(world, agent);
        Family.Ensure(world);
        // (How they feel is kept in the save, so it is there from the first.)
        foreach (var agent in world.Agents)
        {
            if (agent.Life!.Feeling != null) continue;
            var shown = agent.Emotion;
            Moods.Refresh(world, agent);
            agent.Emotion = shown;
        }
        return state;
    }

    internal static void EnsureAgent(World world, Agent agent)
    {
        if (agent.Life != null) return;
        var years = Aging.YearsOf(agent);
        // Starting ages are whole years; spread the birthdays over the year so they do not all fall at once.
        // (They may already have aged a tick by the time the life layer first looks.)
        if (years - Math.Floor(years) < 0.01) years = Math.Floor(years) + 0.04 + Hash(world, agent.Id, "birthday") * 0.92;
        agent.AgeYears = years;
        agent.Life = new AgentLife
        {
            Years = Math.Floor(years),
            Stage = LifeStages.Of(years),
            Traits = Disposition.Classic(agent.Id),
            Fears = ChooseFears(world, agent),
            WantAt = Now(world) + Hash(world, agent.Id, "want") * 20,
            Step = JobStep(world, agent.Id),
            PromotedAt = Now(world),
        };
    }

    /// <summary>One substep of life. The work runs once per sim minute crossed.</summary>
    public static void Tick(World world, double simMinutes)
    {
        var state = Ensure(world);
        var minute = Math.Floor(Now(world));
        if (state.Minute < 0) state.Minute = minute - 1;
        if (minute <= state.Minute) return;
        var crossed = Math.Min(60, minute - state.Minute);
        var halfHour = Math.Floor(minute / 30) != Math.Floor(state.Minute / 30);
        var newDay = Math.Floor(minute / 1440) != Math.Floor(state.Minute / 1440);
        state.Minute = minute;
        foreach (var agent in world.Agents)
        {
            var life = agent.Life!;
            life.Moodlets.RemoveAll((m) => m.Until <= minute);
            Birthdays(world, agent);
            Workday.Minute(world, agent, minute);
            // A long shift has a lunch in it: nobody starves at the counter.
            if (agent.Action?.Type == "shift" && agent.Needs.Hunger < 25 && life.Lunch != world.Clock.Day)
            {
                life.Lunch = world.Clock.Day;
                agent.Needs.Hunger = Needs.ClampNeed(agent.Needs.Hunger + 45);
            }
        }
        TidyDrift(world, crossed);
        HomePurse.Tick(world);
        Works.Tick(world);
        if (newDay) PoliceDay.Recruit(world);
        Family.Tick(world, minute, crossed, halfHour, newDay);
        LifeGoals.Tick(world, halfHour);
        Crime.Tick(world, minute, halfHour);
        Director.Tick(world, halfHour);
        if (halfHour)
        {
            KeepPromises(world);
            EvaluateBonds(world);
            foreach (var agent in world.Agents)
            {
                WorkStanding(world, agent);
                Wants.Maintain(world, agent);
            }
        }
        if (newDay)
        {
            if (world.Economy != null) world.Economy = Economy.LedgerTotals.Compact(world.Economy, Link.ClockSeconds(world));
            MemoryDrift(world);
            Forgive(world);
            Journal.EndDay(world, world.Clock.Day - 1);
        }
        HomeRooms.Notice(world);
        foreach (var agent in world.Agents)
        {
            Moods.Refresh(world, agent);
            if (halfHour) Careers.Tick(world, agent);
            Careers.Pace(world, agent);
        }
        Live.Tick(world);
        Journal.Tick(world);
    }

    // ---- notable memories

    /// <summary>
    /// Keep a notable memory. A fresh one of the same kind about the same person within half a day
    /// deepens the old one instead of crowding the journal.
    /// </summary>
    public static Memory Remember(World world, Agent agent, string kind, string text, string? about, double slant, double weight, double? fade = null, string? heard = null, string? from = null, List<string>? participants = null, bool refreshReceived = false)
    {
        var now = Now(world);
        if (heard == null && (participants == null || refreshReceived))
        {
            for (var i = agent.Memory.Count - 1; i >= 0; i--)
            {
                var old = agent.Memory[i];
                if (old.Kind != kind || old.About != about || old.Heard != null || old.Repaired == true) continue;
                if (old.Text != text || old.Day != world.Clock.Day || Math.Sign(old.Slant ?? 0) != Math.Sign(slant) ||
                    now - (old.Day * 1440 + old.Minute) > 720) break;
                if (SocialStories.Known(kind))
                {
                    if (old.Text != text || old.Participants is { Count: > 2 }) break;
                    if (participants != null && old.Participants?.SequenceEqual(participants) != true) break;
                    // Refresh in chronological order: a new confidence comes after yesterday's promise.
                    agent.Memory.RemoveAt(i);
                    agent.Memory.Add(old);
                    (old.Day, old.Minute, old.Slant, old.Weight) = (world.Clock.Day, world.Clock.Minute, slant, weight);
                    return old;
                }
                old.Weight = Memories.ClampWeight(Math.Max(old.Weight ?? 0, weight) + weight * 0.25);
                old.Slant = Memories.ClampSlant(((old.Slant ?? 0) + slant) / 2 + Math.Sign(slant) * 0.05);
                old.Text = text;
                old.Day = world.Clock.Day;
                old.Minute = world.Clock.Minute;
                return old;
            }
        }
        var state = world.Life ?? Ensure(world);
        var id = $"m{JsNumber.Format(state.NextId)}";
        state.NextId += 1;
        var memory = new Memory
        {
            Minute = world.Clock.Minute,
            Day = world.Clock.Day,
            Text = text,
            Participants = participants ?? (about == null ? new() { agent.Id } :
                SocialStories.ActorFirst(kind) ? new() { about, agent.Id } : new() { agent.Id, about }),
            Place = Layout.ChunkContaining(agent.X, agent.Z)?.Id ?? agent.HomeChunkId,
            Weight = Memories.ClampWeight(weight),
            Slant = Memories.ClampSlant(slant),
            Id = id,
            Kind = kind,
            About = about,
            Heard = heard,
            From = from,
            Fade = fade ?? (heard != null ? HEARD_FADE : NOTABLE_FADE),
        };
        // So must a refusal and what led to it: "asked for space" is no reason to forget why.
        if (kind == "said_no" && world.Life?.RecentReactions?.LastOrDefault() is { Kind: "refuse" } refusal && refusal.ActorId == agent.Id && refusal.At == now)
        {
            Memories.Keep(agent, memory, refusal.Causes);
            Journal.FromMemory(world, agent, memory);
            return memory;
        }
        // A reply and its evidence must coexist at least through this exchange.
        // (So must a decision between two and what it was made on: getting back together pushed out the memory of the evening that brought it about.)
        var reaction = kind is "warn" or "apology_for" or "reconcile" or "breakup" ? world.Life?.RecentReactions?.LastOrDefault() : null;
        Memories.Keep(agent, memory, reaction?.Kind == kind && reaction.At == now ? reaction.Causes : null);
        Journal.FromMemory(world, agent, memory);
        return memory;
    }

    /// <summary>Timed event mood: a birthday, a want met, a fear touched. A same-id moodlet is refreshed.</summary>
    public static void AddMoodlet(World world, Agent agent, string id, string label, double value, string emotion, double minutes, string source = "event")
    {
        var life = agent.Life;
        if (life == null) return;
        life.Moodlets.RemoveAll((m) => m.Id == id);
        life.Moodlets.Add(new Moodlet { Id = id, Label = label, Value = value, Emotion = emotion, Source = source, Until = Now(world) + minutes });
        if (life.Moodlets.Count > 12) life.Moodlets.RemoveAt(0);
    }

    /// <summary>A line of the lane's story, told to the player as a notice when it is news.</summary>
    /// <remarks>The household journal keeps it as <paramref name="story"/> (or the text itself), by its kind and weight.</remarks>
    public static void Tell(World world, string text, List<string> about, bool notice = true, string kind = "news", double weight = 44, string? story = null, string? source = null)
    {
        Journal.Note(world, kind, weight, story ?? text, about, source);
        var state = world.Life ?? Ensure(world);
        state.Log.Add(new LifeEvent { Day = world.Clock.Day, Minute = world.Clock.Minute, Text = text, About = about });
        if (state.Log.Count > 40) state.Log.RemoveAt(0);
        // The lane's feed (Town) carries every story line, toasted or not, for the neighbourhood board.
        Town.Post(world, "life", text, about.ToList());
        if (notice && Concerns(world, about, kind)) Actions.Notify(world, text);
    }

    /// <summary>How well somebody of the household has to know them for their news to be worth a notice. (The journal and the board have all of it.)</summary>
    const double KNOWN = 22;

    /// <summary>Is this a notice for the one playing? What happens to their own is, and what happens to somebody one of them knows; who is whose friend at other people's houses is not.</summary>
    internal static bool Concerns(World world, List<string> about, string kind)
    {
        Agent? player = null;
        foreach (var agent in world.Agents) if (agent.Role == "player") { player = agent; break; }
        if (player == null || about.Count == 0) return true;
        var home = new List<Agent>();
        foreach (var agent in world.Agents) if (agent.HouseholdId == player.HouseholdId) home.Add(agent);
        foreach (var id in about) foreach (var one in home) if (one.Id == id) return true;
        if (kind is "friends" or "drift" or "rivals" or "feud") return false;
        foreach (var id in about) foreach (var one in home) if (SocialModel.Feelings(world, one.Id, id).Familiarity >= KNOWN) return true;
        return false;
    }

    /// <summary>Notable memories about another person feel like this: the sum of slant × weight, firsthand counting double.</summary>
    public static double FeelingAbout(Agent agent, string otherId)
    {
        double sum = 0;
        foreach (var memory in agent.Memory)
        {
            if (memory.About != otherId || !Settles(memory)) continue;
            var weight = memory.Weight ?? 0;
            sum += (memory.Slant ?? 0) * weight * (memory.Heard != null ? 0.5 : 1);
        }
        return sum;
    }

    // Relationship milestones describe a result. They cannot drive that same result tomorrow.
    internal static bool Settles(Memory m) => SocialStories.Settles(m);

    /// <summary>Once a day the strongest memories settle into how a person feels about the other.</summary>
    static void MemoryDrift(World world)
    {
        foreach (var agent in world.Agents)
        {
            var totals = new OrderedMap<double>();
            foreach (var memory in agent.Memory)
            {
                if (!Settles(memory) || memory.About == null || memory.About == agent.Id) continue;
                var value = (memory.Slant ?? 0) * (memory.Weight ?? 0) * (memory.Heard != null ? 0.04 : 0.08);
                totals[memory.About] = (totals.TryGetValue(memory.About, out var had) ? had : 0) + value;
            }
            foreach (var (otherId, total) in totals)
            {
                if (Find(world, otherId) == null || Math.Abs(total) < 0.75) continue;
                var delta = Math.Max(-8, Math.Min(8, total));
                if (delta > 0) BondLedger.Drift(world, agent, otherId, total, ("friendship", delta), ("trust", delta * 0.6), ("resentment", -delta * 0.5));
                else BondLedger.Drift(world, agent, otherId, total, ("friendship", delta * 0.7), ("trust", delta * 0.8), ("resentment", -delta));
            }
        }
    }

    /// <summary>Resentment eases a little each day this much (more between kin and under one roof).</summary>
    public const double FORGIVE_PER_DAY = 1.5;

    /// <summary>
    /// Once a day grudges ease: resentment drifts down unless something keeps it up (a fresh argument, a
    /// memory that still stings through <see cref="MemoryDrift"/>). Kin and housemates let go faster, the
    /// sociable faster than the rest. Without this, every slight added up for good and the lane ended in feuds.
    /// </summary>
    static void Forgive(World world)
    {
        if (world.Society == null) return;
        foreach (var row in world.Society.Feelings)
        {
            if (row.Resentment <= 0) continue;
            var me = Find(world, row.From);
            var other = Find(world, row.To);
            if (me == null || other == null) continue;
            var ease = FORGIVE_PER_DAY + Needs.TraitAxis(me.Traits.Sociability, 0.5) * 1.5;
            if (me.HouseholdId == other.HouseholdId || SocialModel.IsKin(world, me.Id, other.Id)) ease += 1.5;
            // A shared friend makes it easier to let a quarrel go. Time helps most
            // when the last fresh grievance is behind them.
            if (BondOf(world, me.Id, other.Id) is { Feud.Length: > 0 })
            {
                var hurt = me.Memory.LastOrDefault(m => m.About == other.Id && Settles(m) && m.Slant < -0.25);
                if (hurt == null || world.Clock.Day - hurt.Day >= 5) ease += 1.5;
                if (world.Agents.Any(p => p != me && p != other &&
                    world.Society.Feelings.Exists(f => f.From == me.Id && f.To == p.Id && f.Friendship >= 48) &&
                    world.Society.Feelings.Exists(f => f.From == other.Id && f.To == p.Id && f.Friendship >= 48))) ease += 0.75;
            }
            if (Perks.Has(me, "peacemaker") || Perks.Has(other, "peacemaker")) ease += Perks.PEACE_PER_DAY;
            if (BondOf(world, me.Id, other.Id) is { Feud.Length: > 0 })
                row.TimeRelief = (row.TimeRelief ?? 0) + Math.Min(row.Resentment, ease);
            BondLedger.Move(row, "resentment", row.Resentment, Math.Max(0, row.Resentment - ease), null);
            row.Resentment = Math.Max(0, row.Resentment - ease);
        }
    }

    // ---- life stages and birthdays

    static void Birthdays(World world, Agent agent)
    {
        var life = agent.Life!;
        var years = Aging.YearsOf(agent);
        var whole = Math.Floor(years);
        var marked = whole > life.Years && Lifespan.Marked(world, life.Years, whole);
        if (whole > life.Years)
        {
            life.Years = whole;
            // (Still growing: a year taller, and at eighteen drawn as themselves.)
            if (whole <= Grown.YEARS) Look.LookApply.SetLook(agent, agent.Look);
        }
        if (marked)
        {
            var name = First(agent);
            AddMoodlet(world, agent, "birthday", $"Birthday · {JsNumber.Format(whole)}", 12, "happy", 1440);
            Remember(world, agent, "birthday", $"Turned {JsNumber.Format(whole)}", null, 0.6, 55);
            Tell(world, $"It's {name}'s birthday: {JsNumber.Format(whole)} today", new List<string> { agent.Id }, true, "birthday", 40, $"{name} turned {JsNumber.Format(whole)}");
            foreach (var other in world.Agents)
            {
                if (other.Id == agent.Id || other.Life == null) continue;
                var close = SocialModel.IsKin(world, other.Id, agent.Id) || FeelingsOf(world, other.Id, agent.Id)?.Friendship >= 50 || RomanceOf(world, other.Id, agent.Id) is "dating" or "partners" or "living";
                if (close) Wants.Offer(world, other, "talk", agent.Id, $"Wish {name} a happy birthday", true);
            }
            Family.OnBirthday(world, agent, whole);
        }
        var stage = LifeStages.Of(years);
        if (stage != life.Stage)
        {
            var before = life.Stage;
            life.Stage = stage;
            if (before.Length > 0)
            {
                Family.OnStage(world, agent, before, stage);
                AddMoodlet(world, agent, "stage", $"Now {LifeStages.Article(stage)} {LifeStages.Label(stage).ToLowerInvariant()}", stage == "elder" ? -4 : 6, stage == "elder" ? "sad" : "happy", 2880);
                Tell(world, $"{First(agent)} is {LifeStages.Article(stage)} {LifeStages.Label(stage).ToLowerInvariant()} now", new List<string> { agent.Id }, true, "stage", stage == "elder" ? 64 : stage == "adult" ? 20 : 52);
            }
        }
    }

    // ---- the home: tidiness

    public static double TidyOf(World world, string householdId) =>
        world.Life != null && world.Life.Tidy.TryGetValue(householdId, out var tidy) ? tidy : 70;

    static void TidyDrift(World world, double minutes)
    {
        var state = world.Life!;
        foreach (var home in world.Households)
        {
            // About 20 points a day for one person, more for a fuller house.
            var lost = minutes * 0.014 * Math.Sqrt(Math.Max(1, home.MemberIds.Count));
            foreach (var agent in world.Agents)
            {
                if (agent.HouseholdId != home.Id || !Perks.Has(agent, "homely")) continue;
                lost *= Perks.TIDY_RATE;
                break;
            }
            state.Tidy[home.Id] = Math.Max(0, TidyOf(world, home.Id) - lost);
        }
    }

    /// <summary>A home let go a little.</summary>
    internal static void Untidy(World world, string householdId, double by) => ChangeTidy(world, householdId, -by);

    static void ChangeTidy(World world, string householdId, double delta)
    {
        if (world.Life == null) return;
        world.Life.Tidy[householdId] = Math.Max(0, Math.Min(100, TidyOf(world, householdId) + delta));
    }

    /// <summary>A use finished: chores tidy the home, cooking messes it; wants may be met.</summary>
    public static void OnUseFinished(World world, Agent agent, string verb, string clip, SimObject? obj)
    {
        if (!On(world) || agent.Life == null) return;
        var home = obj != null && obj.ChunkId == agent.HomeChunkId;
        if (home && clip is "tidy" or "wash" or "dry" or "dish") ChangeTidy(world, agent.HouseholdId, clip == "tidy" ? 14 : 9);
        if (home && clip == "cook") ChangeTidy(world, agent.HouseholdId, (Perks.Has(agent, "tidy_cook") ? -1 : -5) * HomePurse.CookMess(world, obj));
        if (clip == "cook")
        {
            var skill = Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 0.5 + Hash(world, agent.Id, "cook", Now(world)) * 0.5;
            if (skill > 0.45) Remember(world, agent, "cooked", "Cooked something good", null, 0.4, 34);
            Wants.Fulfil(world, agent, (want) => want.Kind == "cook");
        }
        if (clip is "tidy" or "wash" or "dry" or "dish") Wants.Fulfil(world, agent, (want) => want.Kind == "fix_house");
        if (clip == "read") Wants.Fulfil(world, agent, (want) => want.Kind == "read" || want.Kind == "fun");
        else if (clip is "watch" or "listen" || (clip == "work" && verb != "work")) Wants.Fulfil(world, agent, (want) => want.Kind == "fun");
        if (verb == "sleep" && agent.Needs.Energy > 80) Wants.Fulfil(world, agent, (want) => want.Kind == "rest");
        if (verb == "work" && clip == "work") Wants.Fulfil(world, agent, (want) => want.Kind == "work");
    }

    // ---- work: standing, raises and losing the job

    internal static Economy.Household? EconomyHomeOf(World world, string agentId) =>
        world.Economy?.Households.FirstOrDefault((home) => home.Employments.Any((job) => job.CharacterId == agentId));

    public static double JobStep(World world, string agentId) =>
        EconomyHomeOf(world, agentId)?.Employments.First((job) => job.CharacterId == agentId).StepIndex + Careers.Above(world, agentId) ?? -1;

    public static string WorkName(string careerId) => Workplaces.AllSites.FirstOrDefault((site) => site.CareerId == careerId)?.Name ?? "work";

    internal static void SetEmployment(World world, string agentId, Func<Employment?, Economy.Household, (Employment? Job, bool Changed)> change)
    {
        if (world.Economy == null) return;
        var agent = Find(world, agentId);
        var homes = world.Economy.Households.ToList();
        for (var i = 0; i < homes.Count; i++)
        {
            var home = homes[i];
            var held = home.Employments.FirstOrDefault((job) => job.CharacterId == agentId);
            if (held == null && home.Id != agent?.HouseholdId) continue;
            var (next, changed) = change(held, home);
            if (!changed) return;
            if (agent != null && next?.CareerId != held?.CareerId) Careers.Forget(agent);
            var jobs = home.Employments.Where((job) => job.CharacterId != agentId).ToList();
            if (next != null) jobs.Add(next);
            homes[i] = home with { Employments = jobs };
            world.Economy = world.Economy with { Households = homes };
            return;
        }
    }

    /// <summary>A resident reached work on time.</summary>
    public static void OnShiftKept(World world, Agent agent)
    {
        if (!On(world) || agent.Life == null) return;
        var life = agent.Life;
        life.Streak += 1;
        life.Standing = Math.Min(12, life.Standing + 1 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) + (Perks.Has(agent, "well_placed") ? Perks.SHIFT_STANDING : 0));
        LifeGoals.NoteShift(agent);
        Wants.Fulfil(world, agent, (want) => want.Kind == "shift");
    }

    /// <summary>
    /// The played person was paid for an hour at a workplace. They have no commute to be on time for, so the
    /// first paid hour of the day at their own job is their shift kept.
    /// </summary>
    public static void NoteWorked(World world, Agent agent, string careerId)
    {
        if (!On(world) || agent.Life == null || agent.Role != "player" || agent.Life.Worked == world.Clock.Day) return;
        if (agent.Commute?.Day == world.Clock.Day && agent.Commute.Status == "arrived") return;
        if (EconomyHomeOf(world, agent.Id)?.Employments.First((job) => job.CharacterId == agent.Id).CareerId != careerId) return;
        agent.Life.Worked = world.Clock.Day;
        OnShiftKept(world, agent);
    }

    /// <summary>The rung of the career that pays: the one the person stands on (the base sim always pays the first).</summary>
    public static CareerStep? PaidStep(World world, string agentId, Career? career)
    {
        if (career == null || career.Steps.Count == 0) return null;
        if (Careers.PaidAbove(world, agentId, career) is { } above) return above;
        var rung = On(world) && EconomyHomeOf(world, agentId)?.Employments.First((job) => job.CharacterId == agentId) is { } job && job.CareerId == career.Id ? (int)job.StepIndex : 0;
        return career.Steps[Math.Clamp(rung, 0, career.Steps.Count - 1)];
    }

    /// <summary>What an hour block pays this person: the rung's marks, and one more for someone good with money.</summary>
    public static double WageOf(Agent agent, CareerStep step) => step.Marks + (Perks.Has(agent, "good_with_money") ? 1 : 0);

    /// <summary>A resident missed the shift: standing falls, the fear of losing the job stirs, and three in a short while cost the job.</summary>
    public static void OnShiftMissed(World world, Agent agent, string workplaceName)
    {
        if (!On(world) || agent.Life == null) return;
        var life = agent.Life;
        life.Streak = 0;
        life.Standing -= 3.5;
        if (life.Fears.Contains("job")) AddMoodlet(world, agent, "fear-job", "Afraid of losing the job", -9, "tense", 360, "fear");
        if (Careers.On(world)) Careers.Missed(world, agent);
        else if (life.Standing <= -7) LoseJob(world, agent, workplaceName, "too many shifts were missed");
    }

    /// <summary>The job is gone: remembered, felt, and known at home. The place may take them back after a while.</summary>
    internal static void LoseJob(World world, Agent agent, string workplaceName, string cause)
    {
        var life = agent.Life!;
        var careerId = EconomyHomeOf(world, agent.Id)?.Employments.First((job) => job.CharacterId == agent.Id).CareerId;
        if (careerId == null) return;
        SetEmployment(world, agent.Id, (job, _) => (null, job != null));
        life.LostCareer = careerId;
        life.LostAt = Now(world);
        life.Standing = 0;
        life.Step = -1;
        Remember(world, agent, "lost_job", $"Lost the job at the {workplaceName}", null, -0.9, 85);
        AddMoodlet(world, agent, "lost-job", "Lost the job", -12, "sad", 2880);
        Tell(world, $"{First(agent)} lost the job at the {workplaceName}", new List<string> { agent.Id }, true, "work", 82, $"{First(agent)} lost the job at the {workplaceName}: {cause}");
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id || other.HouseholdId != agent.HouseholdId || other.Life == null) continue;
            Remember(world, other, "news", $"{First(agent)} lost their job", agent.Id, -0.3, 40);
        }
    }

    /// <summary>Someone well thought of, or who has made rising there their goal, is likelier to be asked.</summary>
    static double RaiseLuck(Agent agent) =>
        (Perks.Has(agent, "well_placed") ? Perks.RAISE_LUCK : 0) + (agent.Life?.Goals?.NextKind == "promotion" ? 0.2 : 0);

    static void WorkStanding(World world, Agent agent)
    {
        var life = agent.Life!;
        var now = Now(world);
        var step = JobStep(world, agent.Id);
        if (step < 0 && life.LostCareer != null && !Law.Kept(world, agent.Id) && now - life.LostAt >= 2880 && !LifeStages.Young(life.Stage))
        {
            // Taken back after two days, on the first rung.
            var careerId = life.LostCareer;
            var site = Workplaces.AllSites.FirstOrDefault((item) => item.CareerId == careerId);
            SetEmployment(world, agent.Id, (job, home) => job != null ? (job, false) : (new Employment
            {
                CharacterId = agent.Id, CareerId = careerId, WorkplacePlaceId = site?.Id ?? careerId, StepIndex = 0, BlocksOnStep = 0, BankedSimSeconds = 0,
            }, true));
            life.LostCareer = null;
            life.Step = JobStep(world, agent.Id);
            Remember(world, agent, "hired", $"Taken back at the {WorkName(careerId)}", null, 0.6, 50);
            AddMoodlet(world, agent, "hired", "Back at work", 7, "happy", 1440);
            Tell(world, $"{First(agent)} has work again at the {WorkName(careerId)}", new List<string> { agent.Id }, true, "work", 62, $"The {WorkName(careerId)} took {First(agent)} back");
            return;
        }
        if (step < 0)
        {
            life.Step = -1;
            return;
        }
        var raised = step > life.Step && life.Step >= 0;
        // A raise is earned: a run of kept shifts, good standing, a week since the last one, and some luck.
        if (!raised && Careers.On(world) && Careers.Due(world, agent, RaiseLuck(agent))) raised = Promote(world, agent, false);
        if (raised && Careers.On(world)) step = JobStep(world, agent.Id);
        var deserving = !Careers.On(world) && life.Standing >= 10 && life.Streak >= 6 && now - life.PromotedAt >= 1440 * 6;
        if (!raised && deserving && Hash(world, agent.Id, "raise", Math.Floor(now / 1440)) < 0.12 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 0.3 + RaiseLuck(agent))
        {
            var careerId = EconomyHomeOf(world, agent.Id)!.Employments.First((job) => job.CharacterId == agent.Id).CareerId;
            var steps = Careers.CareerOf(careerId)?.Steps.Count ?? 0;
            if (step + 1 < steps)
            {
                SetEmployment(world, agent.Id, (job, _) => job == null ? (null, false) : (job with { StepIndex = step + 1, BlocksOnStep = 0 }, true));
                step += 1;
                raised = true;
            }
            life.Standing = 3;
        }
        if (raised)
        {
            life.PromotedAt = now;
            LifeGoals.NoteRaise(agent);
            var careerId = EconomyHomeOf(world, agent.Id)!.Employments.First((job) => job.CharacterId == agent.Id).CareerId;
            var title = Careers.StepAt(careerId, step)?.Title;
            Remember(world, agent, "promoted", title != null ? $"Made {title} at the {WorkName(careerId)}" : $"Got a raise at the {WorkName(careerId)}", null, 0.8, 75);
            AddMoodlet(world, agent, "promoted", "Got a raise", 10, "happy", 2880);
            Tell(world, $"{First(agent)} got a raise at the {WorkName(careerId)}", new List<string> { agent.Id }, true, "raise", 64, title != null ? $"{First(agent)} was promoted to {char.ToLowerInvariant(title[0])}{title[1..]} at the {WorkName(careerId)}" : null);
            Wants.Fulfil(world, agent, (want) => want.Kind == "promotion");
        }
        life.Step = step;
    }

    /// <summary>One rung up at work. <paramref name="tell"/>: note it now, not at the half hour that asked.</summary>
    public static bool Promote(World world, Agent agent, bool tell = true)
    {
        if (agent.Life == null || !Careers.StepUp(world, agent)) return false;
        agent.Life.Standing = Math.Max(3, agent.Life.Standing - 3);
        if (tell) WorkStanding(world, agent);
        return true;
    }

    // ---- arrivals and departures (used by moving in, and open to the street's comings and goings)

    /// <summary>Someone came to live on the lane or in a home: the people there remember it.</summary>
    public static void NoteArrival(World world, Agent arrived, string householdId, string? except = null)
    {
        if (!On(world)) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == arrived.Id || other.Id == except || other.Life == null) continue;
            if (other.HouseholdId == householdId) Remember(world, other, "arrived", $"{First(arrived)} moved in", arrived.Id, 0.4, 50);
        }
    }

    public static void NoteDeparture(World world, Agent left, string householdId)
    {
        if (!On(world)) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == left.Id || other.Life == null || other.HouseholdId != householdId) continue;
            var fond = FeelingsOf(world, other.Id, left.Id)?.Friendship ?? 30;
            Remember(world, other, "left", $"{First(left)} moved out", left.Id, fond >= 40 ? -0.45 : 0.1, 45);
            if (fond >= 40) AddMoodlet(world, other, $"left-{left.Id}", $"{First(left)} moved out", -6, "sad", 1440);
        }
    }

    static DirectedFeelings? FeelingsOf(World world, string from, string to) =>
        world.Society?.Feelings.FirstOrDefault((row) => row.From == from && row.To == to);
}
