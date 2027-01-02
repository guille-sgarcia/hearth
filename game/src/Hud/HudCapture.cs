using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Sim;
using SimAction = Hearth.Core.Sim.Action;

namespace Hearth.Hud;

/// <summary>
/// Builds a <see cref="HudState"/> from a <see cref="World"/>: the reading half of hud.ts
/// (<c>paint</c>, <c>promptFor</c>, <c>householdMarks</c>, the menus) and action-menu.ts
/// (<c>paintQueue</c>, the cards). Pure Hearth.Core; call it wherever the world lives (the sim thread).
/// </summary>
public static class HudCapture
{
    public const string STAIR_PREFIX = "stair:";
    public const string GROUND = "ground:";

    /// <summary>The card target for a spot on the floor: "ground:x,y,z,story".</summary>
    public static string GroundTarget(double x, double y, double z, double story) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{GROUND}{x},{y},{z},{story}");

    static long stamps;

    sealed class LastCapture
    {
        public int Key;
        public HudState? View;
    }

    static readonly ConditionalWeakTable<World, LastCapture> Last = new();

    public static void Invalidate(World world) => Last.Remove(world);

    // The clock advances with simulation work. Commands and direct edits can also happen while paused.
    static int Key(World w, string? controlled, string? card)
    {
        var hash = new HashCode();
        hash.Add(controlled); hash.Add(card); hash.Add(w.Clock.Day); hash.Add(w.Clock.Minute);
        hash.Add(w.Clock.TimeScale); hash.Add(w.BuildRevision); hash.Add(w.Rng); hash.Add(w.LifeOff);
        hash.Add(w.Life?.Journal); hash.Add(w.Life?.Journal?.Revision);
        hash.Add(w.Life?.Question);
        if (w.Life?.RecentReactions is { } history)
            foreach (var r in history) { hash.Add(r); hash.Add(r.ResultId); }
        foreach (var a in w.Agents)
        {
            hash.Add(a); hash.Add(a.Id); hash.Add(a.Name); hash.Add(a.Role); hash.Add(a.HouseholdId);
            hash.Add(a.X); hash.Add(a.Z); hash.Add(a.Story); hash.Add(a.Action); hash.Add(a.Queue?.Count);
            hash.Add(a.Needs.Energy); hash.Add(a.Needs.Social); hash.Add(a.Needs.Hunger); hash.Add(a.Needs.Purpose);
            hash.Add(a.Life?.Autonomy); hash.Add(a.Life?.OffDay);
            hash.Add(a.Life?.Feeling?.Name); hash.Add(a.Life?.Feeling?.Strength); hash.Add(a.Money);
            foreach (var m in a.Memory)
            {
                hash.Add(m.Id); hash.Add(m.Text); hash.Add(m.Weight); hash.Add(m.Slant);
                hash.Add(m.Heard); hash.Add(m.From); hash.Add(m.About); hash.Add(m.Minute); hash.Add(m.Day);
            }
        }
        if (w.Life?.Family is { } tree)
            foreach (var person in tree.People) { hash.Add(person.Id); hash.Add(person.Name); }
        foreach (var home in w.Households) { hash.Add(home.Name); hash.Add(home.Tenure); }
        if (w.Society != null)
            foreach (var row in w.Society.Feelings)
            {
                hash.Add(row.Friendship); hash.Add(row.Trust); hash.Add(row.Closeness); hash.Add(row.Resentment);
                hash.Add(row.Familiarity); hash.Add(row.Attraction); hash.Add(row.Respect);
            }
        return hash.ToHashCode();
    }

    static readonly ConditionalWeakTable<Agent, HashSet<string>> lowNeeds = new();
    sealed class RunClock { public double Duration; }
    static readonly ConditionalWeakTable<SimAction, RunClock> durations = new();

    /// <summary>
    /// Read the world. <paramref name="controlledId"/> is the played person (null: the one whose role is
    /// "player"); <paramref name="cardTarget"/> the open action card, if any (see <see cref="IHudSession.CardTarget"/>).
    /// </summary>
    public static HudState? Capture(World world, string? controlledId = null, string? cardTarget = null)
    {
        var cached = Last.GetOrCreateValue(world);
        if (cached.View != null && cached.Key == Key(world, controlledId, cardTarget)) return cached.View;
        // (As it is believed to be: nobody on it is missing whom nobody has found. What can be seen to be empty is, though: a chair, and who is within reach.)
        var view = Believed.In(world, () => SocialModel.ReadTogether(world, () => Read(world, controlledId, cardTarget)));
        if (view != null && world.Life?.Crime?.Bodies.Count > 0 && world.Agents.Find((agent) => agent.Id == view.AgentId) is { } me)
            view = view with
            {
                Prompt = PromptFor(world, me, out var near), Reach = near,
                Card = cardTarget == null ? null : CardFor(world, me, cardTarget),
            };
        cached.Key = Key(world, controlledId, cardTarget);
        return cached.View = view;
    }

    static HudState? Read(World world, string? controlledId, string? cardTarget)
    {
        var player = (controlledId != null ? world.Agents.FirstOrDefault((a) => a.Id == controlledId) : null)
            ?? world.Agents.FirstOrDefault((a) => a.Role == "player") ?? world.Agents.FirstOrDefault();
        if (player == null) return null;

        var minute = world.Clock.Minute;
        var place = Layout.ChunkContaining(player.X, player.Z)?.Name ?? "Cinder Lane";
        var sky = Weathers.WeatherOf(world);
        var stage = player.Life != null
            ? LifeStages.Label(LifeStages.StageOf(player))
            : Aging.StageLabel(string.IsNullOrEmpty(player.LifeStage) ? Aging.LifeStageOf(Aging.YearsOf(player)) : player.LifeStage);
        var lane = world.Neighborhood != null ? $"{stage} · {BlockLife.BlockToneLabel(world.Neighborhood.Bustle)}" : stage;

        var ownJob = Careers.JobNow(world, player.Id);
        var ownDuty = ownJob != null ? Duties.DutyViewOf(world, ownJob.WorkplaceId) : null;
        var picked = ownDuty?.Choices.FirstOrDefault((c) => c.Id == ownDuty.Choice);
        var post = ownJob != null && Careers.On(world) ? Careers.StepAt(ownJob.CareerId, Life.JobStep(world, player.Id))?.Title ?? ownDuty?.Name : ownDuty?.Name;
        var jobLine = ownDuty == null ? "" : picked != null ? $"{post} · {picked.Label}" : $"{post} · choose the shift";

        var (householdName, marks) = HouseholdMarks(world, player.Id);
        var home = world.Households.FirstOrDefault((h) => h.Id == player.HouseholdId);
        var owned = home?.Tenure == "own";
        var cadence = HomeHousing.RentPeriodLabel(world.Economy?.RentPeriodSimSeconds ?? 0);
        var rent = home != null ? HomeHousing.RentMarks(home.HomeChunkId) : 0;
        var billed = world.Economy?.Households.FirstOrDefault((h) => h.Id == home?.Id)?.WeeklyRentMarks ?? rent;
        var price = home != null ? HomeHousing.PriceOf(world, home.HomeChunkId) : 0;
        var due = home != null ? HomeHousing.RentNote(world, home.Id) : "";
        var other = world.Households.FirstOrDefault((h) => h.Id != player.HouseholdId);

        var needs = Needs.ShownNeedIds(player)
            .Select((id) => new HudNeed(id, NeedLabel(id), Math.Clamp(Needs.ShownNeedValue(player, id), 0, 100)) { Seen = NeedOrder.Seen(player, id) })
            .ToList();

        var low = lowNeeds.GetOrCreateValue(player);
        foreach (var n in needs)
            if (Glass.KitRules.IsLow(n.Value, low.Contains(n.Id))) low.Add(n.Id);
            else low.Remove(n.Id);

        var bonds = Relationships.RelationshipsFor(world, player.Id).Select((row) =>
        {
            var (word, title) = SocialModel.DescribeBond(world, player.Id, row.Other.Id);
            var person = row.Other;
            var mine = SocialModel.Feelings(world, player.Id, person.Id);
            var theirs = SocialModel.Feelings(world, person.Id, player.Id);
            var activity = person.Channels is { } channels ? channels.Posture ?? channels.Hands ?? channels.Attention : person.Action;
            var run = activity == null ? null : DescribeRunning(world, person, activity,
                id => world.Objects.FirstOrDefault(o => o.Id == id)?.Label ?? "");
            var away = Believed.Out(world, person.Id);
            return new HudBond(row.Other.Id, FirstName(row.Other.Name), word, title, Life.PairLabel(world, player.Id, row.Other.Id))
                {
                    Closeness = ((int)Math.Round(mine.Closeness), (int)Math.Round(theirs.Closeness)),
                    Friend = Life.BondOf(world, player.Id, person.Id)?.Stage is "friend" or "good_friend" or "close_friend",
                    FullName = person.Name, Activity = away ?? run?.Label ?? SocialModel.PostureOf(person) switch
                    {
                        "sleep" => "Asleep", "wash" => "Washing", "eat" => "Eating", "sit" => "Sitting",
                        "walk" => "Walking", "work" => "Working", "talk" => "Talking", _ => "Free"
                    },
                    Place = away != null ? "" : run?.Place is { Length: > 0 } placeName ? placeName : Layout.ChunkContaining(person.X, person.Z)?.Name ?? "Cinder Lane",
                    Kin = Family.On(world) ? Family.Relation(world, player.Id, person.Id) : "",
                    ApologyId = SocialStories.ApologyId(world, player, person),
                    Memories = ReactionHistory.Strongest(player, row.Other.Id)
                };
        }).ToList();
        var memberIds = home?.MemberIds ?? new List<string> { player.Id };
        var members = memberIds.Select((id) => world.Agents.FirstOrDefault((a) => a.Id == id))
            .Where((a) => a != null)
            .Select((a) => new HudMember(a!.Id, a.Name, string.IsNullOrEmpty(a.Wearing?.Occasion) ? null : a.Wearing.Occasion)
            {
                Missing = a.Id == player.Id ? null : Believed.Out(world, a.Id),
                Emotion = a.Life?.Feeling?.Name ?? a.Emotion?.Name ?? "content",
                Low = Needs.ShownNeedIds(a).Select((id) => (Id: id, Value: Needs.ShownNeedValue(a, id))).OrderBy((n) => n.Value).FirstOrDefault() is { Id: { } low, Value: < 25 } ? low : "",
                Doing = bonds.FirstOrDefault((b) => b.AgentId == a.Id)?.Activity ?? "",
            })
            .ToList();
        var homes = world.Households.Select((h) => new HudHome(
            h.Id,
            h.Name,
            h.Id == player.HouseholdId,
            world.Agents.Where((a) => a.HouseholdId == h.Id)
                .Select((a) => new HudMember(a.Id, a.Name, null))
                .ToList())).ToList();

        var duties = Workplaces.AllSites.Select((site) => Duties.DutyViewOf(world, site.Id)).Where((v) => v != null).Select((v) => v!).ToList();
        var onShift = player.Action?.Type == "shift" ? player.Action.WorkplaceId : null;
        var here = onShift ?? Workplaces.InsideWorkplace(player.X, player.Z)?.Id ?? "";
        // (In a shop as a customer they are not on duty there.)
        var onDuty = onShift ?? (here.Length > 0 && Careers.JobNow(world, player.Id)?.WorkplaceId == here ? here : "");

        var people = new Dictionary<string, HudPerson>();
        foreach (var agent in world.Agents)
            people[agent.Id] = new HudPerson(FirstName(agent.Name), Hearth.Core.Sim.Look.Wools.For(world, agent).Name)
            {
                Portrait = (agent.Appearance, agent.LifeStage, agent.Emotion?.Name ?? "content")
            };

        return new HudState
        {
            Stamp = System.Threading.Interlocked.Increment(ref stamps),
            AgentId = player.Id,
            Name = player.Name,
            Mood = Needs.MoodLabel(player),
            Emotion = player.Emotion?.Name ?? "content",
            JobLine = jobLine,
            Look = player.Appearance,
            Needs = needs,
            // (Not what they are seeing to already, or have on the list.)
            Help = needs.Where(n => low.Contains(n.Id) && n.Seen.Length == 0).OrderBy(n => n.Value).Take(2).Select(n => HelpFor(world, player, n)).ToList(),
            Household = householdName,
            Marks = marks,
            PurseLabel = owned ? $"{householdName} · owns" : $"{householdName} · rents {Num(billed)} {cadence}",
            RentNote = due,
            Owned = owned,
            Rent = owned ? 0 : billed,
            TenureLabel = owned ? HomeHousing.SaleOf(world, home!.HomeChunkId) > 0 ? $"Sell · {Num(HomeHousing.SaleOf(world, home!.HomeChunkId))}" : $"Rent · {Num(rent)} {cadence}" : $"Buy · {Num(price)}",
            SwitchLabel = other != null ? $"Play {StripHouse(other.Name)}" : "",
            SwitchHomeId = other?.Id,
            MoneyMode = Jobs.MoneyModeOf(world),
            Day = world.Clock.Day,
            Minute = minute,
            TimeScale = world.Clock.TimeScale,
            Pace = Time.MatchingPace(world.Clock.TimeScale),
            Clock = Time.FormatClock(minute),
            PhaseLine = $"{Calendar.WeekdayName(world.Clock.Day)} · {Time.PhaseLabel(Time.PhaseOf(minute))} · {sky.Label}{(world.Town != null ? $" {Math.Round(Seasons.TemperatureOf(world))}°" : "")} · {(world.Town != null ? $"{Seasons.DateOf(world).Name} {Seasons.DateOf(world).DayOfSeason}" : $"Day {Num(world.Clock.Day)}")} · {place}",
            LaneLine = lane,
            Bonds = bonds,
            Life = LifeOf(world, player),
            Justice = JusticeData.Read(world, player),
            Question = SocialStories.Pending(world),
            Aims = AimsOf(world, player, memberIds, cardTarget == null),
            Reminder = SocialStories.Reminder(world),
            WorkReminder = Commute.WorkReminder(world, player),
            Hosting = LifeGoals.Hosting(world, player) is { } party ? $"{party.Title} · {(party.State == "on" ? "on now" : Happenings.When(world, party))}" : "",
            HostCost = LifeGoals.HostCost(world),
            Alerts = Attention.For(world),
            Guide = world.Life?.Guide is { } guide ? new HudGuide(Guide.STEPS.Select((step) => (step, guide.Done.Contains(step.Id))).ToList()) : null,
            Purse = world.LifeOff ? null : new HudPurse(HomePurse.EarnedToday(world, player.HouseholdId), HomePurse.CostsOf(world, player.HouseholdId), HomePurse.Offers(world, player), HomePurse.Extras(world, player)),
            Members = members,
            Homes = homes,
            Prompt = PromptFor(world, player, out var reach),
            Reach = reach,
            Phone = PhoneOf(world, player),
            Bound = NeedOrder.Bound(world, player),
            Wool = people[player.Id].Wool,
            People = people,
            Town = world.Town != null ? TownView.Of(world) : TownView.Empty,
            Sky = sky.Label,
            Celsius = world.Town != null ? Seasons.TemperatureOf(world) : double.NaN,
            Weekday = Calendar.WeekdayName(world.Clock.Day),
            Duties = duties,
            DutyHere = here,
            OnDuty = onDuty,
            OnShift = onShift != null,
            Queue = QueueOf(world, player),
            Card = cardTarget != null ? CardFor(world, player, cardTarget) : null,
            Talks = TalksNear(world, player),
            Journal = JournalCapture.Of(world),
            PersonNames = JournalCapture.PeopleOf(world),
            HouseholdReactions = memberIds.Distinct().ToDictionary(id => id, id => ReactionHistory.Recent(world, id)),
            RecentReactions = ReactionHistory.Recent(world, player.Id),
            Family = FamilyCapture.Of(world, player),
            Work = WorkCapture.Of(world, player),
            WorkAsk = WorkMoments.Waiting(world),
            Story = Director.Waiting(world),
        };
    }

    static HudPhone? PhoneOf(World world, Agent player)
    {
        var phone = world.Objects.FirstOrDefault((o) => o.Kind == "phone" && o.ChunkId == player.HomeChunkId);
        if (phone == null || ObjectActions.OffersFor(phone) is not { Count: > 0 } offers) return null;
        var why = phone.Unreachable == true ? "Nowhere to stand to use it" : ObjectActions.ReservedBy(world, phone.Id, player.Id) ? "Someone is on the telephone"
            : Actions.AlreadyListed(world, player, phone.Id) ? "Already on the list" : "";
        return new HudPhone(phone.Id, offers[0].Id, why);
    }

    /// <summary>Rank the same uses the object menu can queue, by distance to their use point.</summary>
    public static HudHelp HelpFor(World world, Agent player, HudNeed need)
    {
        var best = double.MaxValue;
        HudHelp? help = null;
        foreach (var obj in world.Objects)
        {
            if (obj.Unreachable == true) continue;
            var distance = Math.Pow(obj.UseX - player.X, 2) + Math.Pow(obj.UseZ - player.Z, 2) +
                Math.Pow(((obj.Story ?? 0) - (player.Story ?? 0)) * 2.8, 2);
            if (distance >= best) continue;
            foreach (var use in ObjectActions.OffersFor(obj))
            {
                if (use.Light != null || use.Verb == "eat" && obj.Servings <= 0) continue;
                if (need.Id == "energy" ? use.Verb != "sleep" : need.Id == "hunger" ? use.Verb != "eat" :
                    Needs.UseGain(use.Verb, use.Clip).Of(need.Id) <= 0) continue;
                if (ObjectActions.PieceTaken(world, obj.Id, player.Id) || Actions.AlreadyListed(world, player, obj.Id)) break;
                best = distance;
                help = new HudHelp(need, obj.Id, obj.Label, use.Id, use.Label, obj.X, obj.Z, obj.Story ?? 0);
                break;
            }
        }
        var missing = need.Id switch { "energy" => "No bed here", "hunger" => "No food here", "hygiene" => "No washroom here", _ => $"Build for {need.Label}" };
        return help ?? new HudHelp(need, "", "", "", missing, 0, 0, 0);
    }

    sealed class Remembered
    {
        public int Stamp;
        public HudMemory[]? Entries;
    }

    static readonly ConditionalWeakTable<Agent, Remembered> stories = new();

    // The mood contribution drops out below two points (Moods.AddRemembered).
    // A milestone can stay in the book long after that. Never predict its deletion.
    static int FadeDay(World world, Memory m)
    {
        if (m.Fade is not > 0 || m.Weight == null || m.Slant is null or 0) return -1;
        double threshold = (m.Heard == null ? 10 : 20) / Math.Abs(m.Slant.Value);
        double left = (m.Weight.Value - threshold) / m.Fade.Value;
        return left < 0 ? -1 : (int)Math.Floor((Life.Now(world) + left) / 1440);
    }

    // Only the specific offer from the other person to this holder is evidence of a repair.
    // Generic resentment, somebody else's story or an outcome alone cannot supply one.
    static Agent? CanMend(World world, Agent holder, Memory m)
    {
        if (m.Slant is not < 0 || m.Heard != null || m.About == null ||
            m.Participants is not { Count: 2 } pair || !pair.Contains(holder.Id) || !pair.Contains(m.About)) return null;
        if (m.Kind is "insult" or "caught_lie" or "betrayed_secret" && pair[0] != m.About) return null;
        var other = world.Agents.Find(a => a.Id == m.About);
        return other != null && SocialStories.ApologyId(world, other, holder) == $"apology_for:{m.Kind}" ? other : null;
    }

    // The sim keeps changing the weight of memories. Only an actual change in the story,
    // its sources or the journal needs new lines for the book.
    static HudMemory[] MemoriesOf(World world, Agent player)
    {
        var cache = stories.GetOrCreateValue(player);
        var key = new HashCode();
        key.Add(world.Life?.Journal?.Revision);
        var history = world.Life?.RecentReactions;
        if (history != null)
            foreach (var r in history)
                if (r.ActorId == player.Id || r.TargetId == player.Id)
                {
                    key.Add(r.ResultId);
                    key.Add(r.Note);
                    key.Add(r.Causes.Count);
                }
        bool hearsay = false;
        foreach (var m in player.Memory)
        {
            if (!m.Notable) continue;
            key.Add(m.Id); key.Add(m.Kind); key.Add(m.About); key.Add(m.Text); key.Add(m.Day); key.Add(m.Minute);
            key.Add(m.From); key.Add(m.Heard); key.Add(m.Place);
            key.Add(FadeDay(world, m));
            key.Add(CanMend(world, player, m)?.Name);
            hearsay |= m.Heard != null;
        }
        if (hearsay)
            foreach (var agent in world.Agents)
            {
                key.Add(agent.Id);
                foreach (var m in agent.Memory) if (m.Id != null) key.Add(m.Id);
            }
        var stamp = key.ToHashCode();
        if (cache.Entries != null && cache.Stamp == stamp) return cache.Entries;
        var entries = player.Memory.Where(m => m.Notable).OrderByDescending(m => m.Day).ThenByDescending(m => m.Minute);
        cache.Entries = entries.Select(m => new HudMemory(m.Kind!, m.Text, $"Day {m.Day} · {Time.FormatClock(m.Minute)}", m.About,
            m.Id == null ? null : ReactionHistory.Explain(world, new ReactionRecord
            {
                ActorId = player.Id, TargetId = m.About ?? "", Causes = [m.Id],
            }).Causes.FirstOrDefault())
        {
            MoodFades = FadeDay(world, m) is >= 0 and var day ? Calendar.WeekdayName(day) : null,
            Mend = CanMend(world, player, m) is { } other ? $"{Life.First(other)} can apologize to {Life.First(player)}" : null,
            Reason = m.Id != null && history?.FindLast(r => r.ResultId == m.Id && (r.ActorId == player.Id || r.TargetId == player.Id))
                is { } result ? ReactionHistory.Explain(world, result) : null
        }).ToArray();
        cache.Stamp = stamp;
        return cache.Entries;
    }

    /// <summary>The played person's inner life for the life panel, or null without one.</summary>
    public static HudLife? LifeOf(World world, Agent player)
    {
        var life = player.Life;
        if (life == null || world.LifeOff) return null;
        var feeling = life.Feeling ?? player.Emotion;
        var name = feeling?.Name ?? "content";
        var years = Aging.YearsOf(player);
        var whole = Math.Floor(years);
        var age = $"{(long)whole}";
        // (The lane's calendar runs at the pace of the stage, so the next one worth a party is told, not every year.)
        if (Lifespan.NextBirthday(world, years) is { } next)
        {
            var when = next.Days < 1 ? "today" : next.Days < 1.5 ? "tomorrow" : $"in {Math.Ceiling(next.Days)} days";
            age += next.Years > whole + 1 ? $" · turns {next.Years:0} {when}" : $" · birthday {when}";
        }
        HudCause Cause(Moodlet m)
        {
            var memory = m.Source == "memory" ? player.Memory.FirstOrDefault(a => (a.Id ?? a.Text) == m.Id) : null;
            return new HudCause(Moods.Line(m), m.Value, m.Source)
            {
                Id = m.Id,
                About = memory?.About,
                Memory = memory == null ? "" : $"Day {memory.Day} · {Time.FormatClock(memory.Minute)} · {memory.Text}",
                Evidence = memory?.Id is { } id ? ReactionHistory.Explain(world, new ReactionRecord
                {
                    ActorId = player.Id, TargetId = memory.About ?? "", Causes = [id],
                }).Causes.FirstOrDefault() : null,
            };
        }
        // Why needs every active memory, including ones below the first screen of causes.
        var causes = life.Shown.Where(m => Math.Abs(m.Value) >= 1).OrderByDescending(m => Math.Abs(m.Value)).Select(Cause).ToList();
        return new HudLife
        {
            NamedTraits = Disposition.Of(player).Select(d => d.Name).ToList(),
            Emotion = name,
            EmotionLabel = EmotionLabel(name),
            Strength = feeling?.Strength ?? 0,
            Mood = Math.Round(life.Mood),
            Causes = causes.Take(4).ToList(),
            AllCauses = causes,
            Wants = life.Wants.Select((w) => new HudWant(w.Id, w.Label, w.Pinned)).ToList(),
            Fears = life.Fears.Select(Life.FearLabel).ToList(),
            Memories = MemoriesOf(world, player),
            Stage = LifeStages.Label(LifeStages.StageOf(player)),
            Age = age,
            Met = life.Met,
            Standing = JournalCapture.StandingOf(world, player.Id),
        };
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Agent, Suggested> SUGGESTED = new();
    sealed class Suggested { public double At = -1; public string? Now; public List<GoalOffer> Offers = new(); }

    /// <summary>The household's goals; the goals on offer are worked out again once a sim minute, or when one is taken up.</summary>
    static List<HudAim> AimsOf(World world, Agent player, List<string> memberIds, bool refreshOffers)
    {
        var list = new List<HudAim>();
        if (world.LifeOff) return list;
        foreach (var id in memberIds.OrderBy((id) => id == player.Id ? 0 : 1))
        {
            var agent = world.Agents.FirstOrDefault((a) => a.Id == id);
            if (agent?.Life == null) continue;
            var key = LifeGoals.Current(agent) ?? "";
            var offers = SUGGESTED.GetValue(agent, (_) => new Suggested());
            var minute = Math.Floor(Life.Now(world));
            // A person/object card only needs the active goal. Refresh suggestions once it closes.
            if (refreshOffers && (offers.At != minute || offers.Now != key))
            {
                offers.At = minute;
                offers.Now = key;
                offers.Offers = LifeGoals.Suggest(world, agent);
            }
            list.Add(new HudAim(agent.Id, FirstName(agent.Name), key, key.Length > 0 ? LifeGoals.TitleOf(world, agent, key) : "",
                key.Length > 0 ? LifeGoals.StepsOf(world, agent, key) : new List<StepStand>(),
                agent.Life.Goals?.Perks.Select(Perks.Def).Where((perk) => perk != null).Select((perk) => perk!).ToList() ?? new List<PerkDef>(),
                offers.Offers, agent.Life.Goals?.Held.Count((held) => held.Finished != null) ?? 0));
        }
        return list;
    }

    public static string EmotionLabel(string emotion) => emotion.Length > 0 ? char.ToUpperInvariant(emotion[0]) + emotion[1..] : "Content";

    /// <summary>A person's card lines: where the pair stands, how the played person feels, and the memories of them that matter most.</summary>
    public static List<string> MemoOf(World world, Agent player, Agent person)
    {
        var lines = new List<string>();
        if (player.Life == null || world.LifeOff) return lines;
        // Live mode: what they chose to do last, and the two reasons that weighed most.
        if (!string.IsNullOrEmpty(person.Life?.WhyWhat) && !string.IsNullOrEmpty(person.Life.Why))
            lines.Add($"{person.Life.WhyWhat} — {person.Life.Why}");
        var notable = player.Memory
            .Where((m) => m.Notable && m.About == person.Id && (m.Weight ?? 0) > 0.05)
            .OrderByDescending((m) => Math.Abs(m.Slant ?? 0) * (m.Weight ?? 0))
            .ThenByDescending((m) => m.Day * 1440 + m.Minute)
            .Take(3);
        foreach (var memory in notable)
        {
            var mark = (memory.Slant ?? 0) > 0.05 ? "+" : (memory.Slant ?? 0) < -0.05 ? "−" : "·";
            var source = memory.Heard is { } teller && !memory.Text.Contains(Life.NameOf(world, teller), StringComparison.Ordinal)
                ? $"{Life.NameOf(world, teller)} told me · " : "";
            lines.Add($"{mark} {source}{memory.Text}");
        }
        return lines;
    }

    /// <summary>How long a line of conversation stays over a head, in sim minutes.</summary>
    public const double TALK_SHOWN = 2.6;
    const double TALK_REACH = 24;

    /// <summary>Fresh lines of conversation near the played person (nearest groups first, at most six).</summary>
    public static List<HudTalk> TalksNear(World world, Agent player)
    {
        var talks = new List<HudTalk>();
        if (world.LifeOff || world.Society == null) return talks;
        var now = Life.Now(world);
        if (world.Life?.Moments != null)
            foreach (var p in world.Agents)
                if (Moments.View(world, p) is { } beat)
                    talks.Add(new HudTalk(p.Id, p.X, (p.Story ?? 0) > 0 ? 4.85 : 2.05, p.Z,
                        beat.Topic, beat.Label, beat.Line, "", true, now - beat.Stamp));
        var groups = world.Society.Groups
            .Where((g) => g.Chat is { } c && c.Topic.Length > 0 && now - c.At <= TALK_SHOWN)
            .Select((g) =>
            {
                var speaker = world.Agents.FirstOrDefault((a) => a.Id == g.Chat!.SpeakerId);
                var d = speaker != null ? Hypot(speaker.X - player.X, speaker.Z - player.Z) : double.MaxValue;
                return (Group: g, Distance: d);
            })
            .Where((p) => p.Distance <= TALK_REACH)
            .OrderBy((p) => p.Distance).ThenBy((p) => p.Group.Id, StringComparer.Ordinal)
            .Take(6);
        foreach (var (group, _) in groups)
        {
            foreach (var id in group.MemberIds)
            {
                if (world.Life?.Moments?.Any(m => m.A == id || m.B == id || m.Guest == id) == true) continue;
                var agent = world.Agents.FirstOrDefault((a) => a.Id == id);
                if (agent == null) continue;
                if (Chatter.ViewOf(world, agent) is not { } view) continue;
                var y = ((agent.Story ?? 0) > 0 ? 2.8 : 0) + (SocialModel.PostureOf(agent) is "sit" or "eat" ? 1.55 : 2.05);
                talks.Add(new HudTalk(agent.Id, agent.X, y, agent.Z, view.Topic, view.Label, view.Line, view.Reaction, view.Speaker, now - view.Stamp, view.Say));
            }
        }
        return talks;
    }

    /// <summary>hud.ts NEED_ROWS labels.</summary>
    public static string NeedLabel(string id) => id switch
    {
        "hunger" => "Hunger",
        "energy" => "Energy",
        "fun" => "Fun",
        "hygiene" => "Hygiene",
        "social" => "Social",
        "purpose" => "Purpose",
        "comfort" => "Comfort",
        _ => id.Length > 0 ? char.ToUpperInvariant(id[0]) + id[1..] : id,
    };

    /// <summary>look/types.ts OCCASION_LABELS.</summary>
    public static string OccasionLabel(string occasion) => occasion switch
    {
        "everyday" => "Everyday",
        "formal" => "Dressy",
        "active" => "Active",
        "sleep" => "Sleepwear",
        "party" => "Going out",
        "swim" => "Swim",
        _ => occasion,
    };

    static string FirstName(string name)
    {
        var space = name.IndexOf(' ');
        return space < 0 ? name : name[..space];
    }
    static string StripHouse(string name) => name.EndsWith(" House") ? name[..^" House".Length] : name;
    static string Num(double value) => Math.Floor(value) == value ? ((long)value).ToString() : value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>hud.ts householdMarks: the shared purse, or the sum of the members' marks.</summary>
    public static (string Household, double Marks) HouseholdMarks(World world, string agentId)
    {
        var agent = world.Agents.FirstOrDefault((a) => a.Id == agentId);
        var home = world.Households.FirstOrDefault((h) => h.Id == agent?.HouseholdId || h.MemberIds.Contains(agentId));
        var ids = new HashSet<string>(home?.MemberIds ?? (agent != null ? new List<string> { agent.Id } : new List<string>()));
        var shared = world.Economy?.Households.FirstOrDefault((h) => h.Id == home?.Id);
        var marks = shared != null ? shared.Marks : world.Agents.Where((a) => ids.Contains(a.Id)).Sum((a) => a.Money);
        return (home?.Name ?? "Household", Math.Floor(marks));
    }

    /// <summary>hud.ts promptFor: what E does from where the person stands. Quiet while busy.</summary>
    public static string PromptFor(World world, Agent player) => PromptFor(world, player, out _);

    static string PromptFor(World world, Agent player, out HudReach? reach)
    {
        reach = null;
        var floor = (player.Story ?? 0) > 0 ? 2.8 : 0;
        double x = player.X, z = player.Z;
        var ownJob = Careers.JobNow(world, player.Id);
        if (player.Action?.Type == "shift" && player.Action.WorkplaceId != null)
        {
            var view = Duties.DutyViewOf(world, player.Action.WorkplaceId);
            if (view != null)
            {
                var picked = view.Choices.FirstOrDefault((c) => c.Id == view.Choice);
                return picked != null ? $"{view.Name} · {picked.Label}" : $"{view.Name} · {view.Demand}";
            }
        }
        if (player.Action != null || (player.Queue?.Count ?? 0) > 0) return "";
        var story = player.Story ?? 0;
        var best = Workplaces.WORK_REACH;
        var text = "";
        var site = Workplaces.NearestWorkSite(x, z, Workplaces.WORK_REACH);
        if (site != null && ownJob != null && site.Id == ownJob.WorkplaceId)
        {
            best = Hypot(site.UseX - x, site.UseZ - z);
            text = $"E · {site.Verb} · {site.Name}";
            reach = new HudReach("work", site.Id, site.Verb, site.Name, site.UseX, floor + 1.2, site.UseZ);
        }
        var door = Households.NearestHostDoor(world, player, Workplaces.WORK_REACH);
        if (door != null)
        {
            var d = Hypot(door.X - x, door.Z - z);
            if (d < best)
            {
                best = d;
                text = $"E · Visit {door.Name}";
                reach = new HudReach("door", door.Name, "Visit", door.Name, door.X, floor + 2.1, door.Z);
            }
        }
        foreach (var obj in world.Objects)
        {
            if (obj.Id.Contains("address-") || (obj.Story ?? 0) != story) continue;
            var d = Math.Min(Hypot(obj.X - x, obj.Z - z), Hypot(obj.UseX - x, obj.UseZ - z));
            if (d >= best) continue;
            var offers = ObjectActions.OffersFor(obj);
            if (offers.Count == 0) continue;
            best = d;
            var taken = ObjectActions.PieceTaken(world, obj.Id, player.Id);
            text = taken ? $"{obj.Label} is in use" : obj.Servings == 0 ? $"{obj.Label} is empty" : $"E · {offers[0].Label} · {obj.Label}";
            reach = taken || obj.Servings == 0 ? new HudReach("object", obj.Id, "", text, obj.X, floor + 1.1, obj.Z) : new HudReach("object", obj.Id, offers[0].Label, obj.Label, obj.X, floor + 1.1, obj.Z);
        }
        foreach (var agent in world.Agents)
        {
            if (agent.Id == player.Id || agent.Role == "player" || (agent.Story ?? 0) != story) continue;
            var d = Hypot(agent.X - x, agent.Z - z);
            if (d < best)
            {
                best = d;
                text = $"E · Talk with {FirstName(agent.Name)}";
                reach = new HudReach("person", agent.Id, "Talk", FirstName(agent.Name), agent.X, floor + 2.0, agent.Z);
            }
        }
        return text;
    }

    static double Hypot(double a, double b) => Math.Sqrt(a * a + b * b);

    /// <summary>
    /// What the played person is doing (Stop) and has waiting (Drop). Only theirs: action-menu.ts listed every resident's
    /// ride to work here too, a row of strangers' trips over the room. A household member's is on their own card
    /// (<see cref="DoingOf"/>).
    /// </summary>
    public static List<HudQueueItem> QueueOf(World world, Agent player)
    {
        string NameOf(string? id) => id != null ? world.Objects.FirstOrDefault((o) => o.Id == id)?.Label ?? "" : "";
        var items = new List<HudQueueItem>();
        var body = Channels.ReadChannels(player);
        foreach (var (action, channel) in new[] { (body.Posture, "posture"), (body.Hands, "hands"), (body.Attention, "attention") })
        {
            if (action == null) continue;
            var run = DescribeRunning(world, player, action, NameOf);
            if (run == null) continue;
            var leaving = run.Value.Stage == "exit";
            var hint = leaving ? "Getting up" : run.Value.Stage is "walk" or "ride" ? "Stop the trip" : run.Value.Stage == "talk" ? "End the chat" : action.Type == "shift" ? "Leave the shift" : "Stop";
            var clock = durations.GetOrCreateValue(action);
            // Timed actions count down in minutes. Walking to the piece counts down in metres.
            var left = action.Remaining ?? 0;
            if (action.Waypoints is { Count: > 0 } route)
            {
                var (x, z) = (player.X, player.Z);
                foreach (var step in route)
                {
                    var (dx, dz) = (step.X - x, step.Z - z);
                    left += Math.Sqrt(dx * dx + dz * dz);
                    (x, z) = (step.X, step.Z);
                }
            }
            clock.Duration = Math.Max(clock.Duration, left);
            items.Add(new HudQueueItem("stop", player.Id, -1, run.Value.Label, run.Value.Place, leaving, hint) { Channel = channel, Remaining = left, Duration = clock.Duration, What = action });
        }
        var queue = player.Queue ?? new List<QueuedUse>();
        for (var i = 0; i < queue.Count; i++)
        {
            items.Add(new HudQueueItem("drop", player.Id, i, queue[i].Label, NameOf(queue[i].ObjectId), false, queue[i].After is { } after ? $"Waits until {(after == "event" ? "this is over" : $"after {after}")} · press to take it off" : "Take this off the list") { Raisable = i > 0, What = queue[i] });
        }
        return items;
    }

    /// <summary>What someone of the played person's household is doing now, for their card's Stop; null for a neighbour or someone idle.</summary>
    public static HudQueueItem? DoingOf(World world, Agent player, Agent person)
    {
        if (HouseholdSay.Stoppable(player, person) is not { } action) return null;
        string NameOf(string? id) => id != null ? world.Objects.FirstOrDefault((o) => o.Id == id)?.Label ?? "" : "";
        if (DescribeRunning(world, person, action, NameOf) is not { } run) return null;
        var hint = Commute.WorkTrip(action) ? "Stop the trip. Leaving before they arrive means the shift will not pay." : $"Ask {FirstName(person.Name)} to stop";
        return new HudQueueItem("stop", person.Id, -1, run.Label, run.Place == run.Label ? "" : run.Place, false, hint) { What = action };
    }

    static (string Label, string Place, string Stage)? DescribeRunning(World world, Agent agent, SimAction action, Func<string?, string> name)
    {
        var trip = Commute.CommuteLabel(action);
        if (trip != null) return (trip, "", action.Type == "ride" ? "ride" : "walk");
        if (action.Type == "talk")
        {
            var partner = world.Agents.FirstOrDefault((a) => a.Id == action.PartnerId);
            return ("Chat", partner != null ? FirstName(partner.Name) : "", "talk");
        }
        var next = action.Next;
        if (action.Type == "go" && next?.Type == "idle")
        {
            var last = action.Waypoints is { Count: > 0 } w ? w[^1] : null;
            var story = agent.Story ?? 0;
            if (last?.Story != null && last.Story != story) return (last.Story > story ? "Go upstairs" : "Go downstairs", "", "walk");
            if (Actions.WalkOf(agent, next.Label) is { } walk) return (walk, "", "walk");
            return null;
        }
        if (action.Type == "go" && next?.Type == "use")
        {
            return (next.Label ?? Fallback(next.Verb, next.Clip), name(next.ObjectId), "walk");
        }
        if (action.Type == "use") return (action.Label ?? Fallback(action.Verb, action.Clip), name(action.ObjectId), action.Stage ?? "hold");
        // (A row of its own, or the stop on a lunch eaten at work would seem to be all there is and end the shift with it.)
        if (action.Type == "shift") return ("Working", Workplaces.WorkSiteById(action.WorkplaceId ?? "")?.Name ?? "", "hold");
        // (Over to a neighbour's, or up to somebody for a word: a resident on such a walk is walking too, and can be stopped like on any other.)
        if (action.Type == "go" && agent.Role != "player" && Actions.WalkOf(agent, null) is { } about) return (about, "", "walk");
        return null;
    }

    static string Fallback(string? verb, string? clip) =>
        clip == "nap" ? "Nap" : verb switch { "sleep" => "Sleep", "sit" => "Sit", "eat" => "Eat", "watch" => "Watch", _ => "Work" };

    /// <summary>action-menu.ts: the card for an object, a person, a stair, or the floor.</summary>
    static string Relationship(World world, Agent player, Agent person)
    {
        var word = Family.Relation(world, player.Id, person.Id);
        if (string.IsNullOrEmpty(word) && world.Society?.Kin.FirstOrDefault(k =>
            k.A == player.Id && k.B == person.Id || k.B == player.Id && k.A == person.Id) is { } kin)
            word = kin.Kind != "sibling" ? "family" : (person.Look?.Person.Frame ?? person.Appearance.Frame) == "feminine" ? "sister" : "brother";
        return string.IsNullOrEmpty(word) ? "" : char.ToUpperInvariant(word[0]) + word[1..];
    }

    public static HudCard? CardFor(World world, Agent player, string target) =>
        target.StartsWith(SocialOffers.PERSON_TARGET, StringComparison.Ordinal) ? Believed.In(world, () => CardOf(world, player, target)) : CardOf(world, player, target);

    static HudCard? CardOf(World world, Agent player, string target)
    {
        if (target.StartsWith(GROUND))
        {
            var parts = target[GROUND.Length..].Split(',');
            if (parts.Length < 4) return null;
            double P(int i) => double.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
            var here = new List<HudCardItem> { new("go", "Go here", false, "") };
            AddOverhead(world, here, P(0), P(2), P(3), 1.2);
            return new HudCard(target, "ground", "", "", here, P(0), P(1) + 0.2, P(2), 0, 0, 0, P(3));
        }
        if (target.StartsWith(STAIR_PREFIX))
        {
            var way = Actions.StairWay(player, target[STAIR_PREFIX.Length..]);
            if (way == null) return null;
            var busy = player.Action?.Type is "use" or "shift";
            var note = busy ? "Stop what you are doing first" : "";
            return new HudCard(target, "stair", "Stairs", note, new List<HudCardItem> { new("travel", way.Value.Label, busy, note) },
                way.Value.HereX, way.Value.HereY + 0.9, way.Value.HereZ, 0, 0, 0);
        }
        if (target.StartsWith(SocialOffers.PERSON_TARGET))
        {
            var person = world.Agents.FirstOrDefault((a) => a.Id == target[SocialOffers.PERSON_TARGET.Length..]);
            if (person == null) return null;
            var menu = SocialOffers.SocialMenuOf(world, player, person);
            var preview = new OfferPreview(world, player, person, menu);
            HudCardItem Item(string id, string label) => new(id, label, false, "") { Refusal = preview.Refusal(id) };
            var y = (person.Story ?? 0) > 0 ? 4.4 : 1.6;
            return new HudCard(target, "person", menu.Name, menu.Note, menu.Offers.Select((o) => Item(o.Id, o.Label)).ToList(),
                person.X, y, person.Z, 0, 0, 0)
            {
                LatestDecision = ReactionHistory.Recent(world, person.Id).FirstOrDefault(r =>
                    r.Kind is "away" or "refuse" or "door" or "argue" or "feud" or "breakup" or "rift" or "second_chance" or "reconcile" or "peace" or "triangle" or "jealous"),
                Kin = Relationship(world, player, person),
                Stage = Life.PairLabel(world, player.Id, person.Id),
                Feeling = person.Life?.Feeling?.Name ?? "",
                Traits = Disposition.Of(person).Select(d => d.Name).ToList(),
                Memories = MemoOf(world, player, person),
                Standing = JournalCapture.StandingOf(world, person.Id),
                Topics = Chatter.TopicsFor(world, player, person).Select((t) => Item(Chatter.TOPIC_PREFIX + t.Id, t.Label)).ToList(),
                Autonomy = !world.LifeOff && person.Life != null && person.HouseholdId != null && person.HouseholdId == player.HouseholdId
                    ? Autonomy.Label(Autonomy.LevelOf(person)) : "",
                Doing = DoingOf(world, player, person),
            };
        }
        var obj = world.Objects.FirstOrDefault((o) => o.Id == target);
        if (obj == null) return null;
        var taken = ObjectActions.PieceTaken(world, obj.Id, player.Id);
        var holder = taken ? ObjectActions.UsedBy(world, obj.Id, player.Id) : null;
        var offers = ObjectActions.OffersFor(obj);
        var mine = Actions.AlreadyListed(world, player, obj.Id);
        var empty = obj.Servings != null && obj.Servings <= 0;
        var unreachable = obj.Unreachable == true;
        var why = unreachable
            ? "Nowhere to stand to use it"
            : taken
                ? holder != null
                    ? $"{FirstName(holder.Name)} {HolderVerb(holder, ObjectActions.SpotMates(world, obj).Select((o) => o.Id).ToList())}"
                    : "Someone is already using it"
                : empty
                    ? "Nothing left in it for now"
                    : mine ? "Already on your list" : "";
        var items = offers.Select((offer) =>
        {
            var hungry = offer.Verb == "eat" && empty;
            var busy = (offer.Light == null && (taken || mine || unreachable)) || hungry;
            var sorry = busy ? null : Club.WhyNot(world, player, obj, offer.Label);
            var disabled = busy || sorry != null;
            var hint = sorry != null ? sorry : disabled ? (hungry && !taken ? "Nothing left in it for now" : why) : "";
            return new HudCardItem(offer.Id, Club.Priced(world, player, obj, offer.Label), disabled, hint);
        }).ToList();
        // A better one of it, for whoever lives with it.
        if (HomePurse.BetterOf(world, player, obj) is { } buy) items.Add(new HudCardItem(HomePurse.OFFER, $"{buy.Label} · {Num(buy.Marks)} marks", buy.Why.Length > 0, buy.Why.Length > 0 ? $"{buy.Effect}. {buy.Why}" : buy.Effect));
        // (A lamp hangs over a table more often than over bare floor.)
        if (obj.Fixture != "lamp") AddOverhead(world, items, obj.X, obj.Z, obj.Story ?? 0, Math.Max(.6, Math.Max(obj.Block?.Sx ?? 0, obj.Block?.Sz ?? 0) / 2));
        return new HudCard(target, "object", obj.Label, why, items, obj.X, 0.6, obj.Z,
            Math.Max(0.45, (obj.Block?.Sx ?? 0.9) / 2), Math.Max(0.45, (obj.Block?.Sz ?? 0.9) / 2), obj.Yaw);
    }

    /// <summary>An offer of the lamp over the place clicked, in that place's own card: this, the lamp's id, a bar and the offer's.</summary>
    const string OVERHEAD = "overhead:";

    /// <summary>
    /// The switch of the ceiling lamp over a spot. While one looks into a house from above its ceiling is off, and the lamps
    /// that hang from it with it, so there is no lamp to click.
    /// </summary>
    static void AddOverhead(World world, List<HudCardItem> items, double x, double z, double story, double reach)
    {
        SimObject? near = null;
        foreach (var obj in world.Objects)
        {
            if (!BuildLife.Overhead(obj) || (obj.Story ?? 0) != story) continue;
            var gap = Math.Sqrt((obj.X - x) * (obj.X - x) + (obj.Z - z) * (obj.Z - z));
            // (Not the next room's: its light is on the other side of a wall.)
            if (gap <= reach && Hearth.Core.Sim.HomeRooms.RoomAt(world, obj.X, obj.Z, story)?.RoomId == Hearth.Core.Sim.HomeRooms.RoomAt(world, x, z, story)?.RoomId) (near, reach) = (obj, gap);
        }
        if (near == null) return;
        foreach (var offer in ObjectActions.OffersFor(near).Where((offer) => offer.Light != null))
            items.Add(new HudCardItem($"{OVERHEAD}{near.Id}|{offer.Id}", $"{offer.Label} the {near.Label.ToLowerInvariant()}", false, ""));
    }

    /// <summary>The lamp and its offer, when the item chosen is for one overhead.</summary>
    public static (string ObjectId, string OfferId)? OverheadOf(string item)
    {
        if (!item.StartsWith(OVERHEAD, StringComparison.Ordinal)) return null;
        var bar = item.LastIndexOf('|');
        return (item[OVERHEAD.Length..bar], item[(bar + 1)..]);
    }

    static string HolderVerb(Agent holder, List<string> ids)
    {
        foreach (var action in Channels.ActivitiesOf(holder))
        {
            if (action.Type == "use" && action.ObjectId != null && ids.Contains(action.ObjectId)) return "is using it";
            if (action.Type == "go" && action.Next?.Type == "use" && action.Next.ObjectId != null && ids.Contains(action.Next.ObjectId)) return "is on the way to it";
        }
        if (holder.Queue?.Any((q) => ids.Contains(q.ObjectId)) == true) return "is about to use it";
        return "is using it";
    }
}
