using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// After it: somebody finds them, the lane mourns, and is afraid, and guesses; the one who did it carries it or does not, may
/// be pressed by somebody who saw, and may one day say so.
/// </summary>
public static class Aftermath
{
    /// <summary>Nobody lies unfound longer than this (minutes): then the constable looks in.</summary>
    const double UNFOUND = 14 * 60;
    /// <summary>Days the lane is uneasy while nobody has been made to answer for it.</summary>
    const double UNEASY = 8;
    /// <summary>Days before a resident nobody has charged may leave the lane over it.</summary>
    const double LONG = 16;
    public const double HUSH_PRICE = 12;

    // ---- it went through

    internal static void Killed(World world, CrimeState state, Case item, Agent target, double now)
    {
        var body = new Body { Who = target.Id, CaseId = item.Id, Name = target.Name, HouseholdId = target.HouseholdId, Years = Math.Floor(Aging.YearsOf(target)), At = now, Place = item.Place, X = item.X, Z = item.Z, Story = item.Story };
        var career = Careers.JobOf(world, target.Id)?.CareerId;
        body.Career = career;
        (body.Seat, body.Wool, body.Look, body.Stage) = (Households.HouseholdById(world, target.HouseholdId)?.MemberIds.IndexOf(target.Id), Look.Wools.For(world, target).Name, target.Appearance, target.LifeStage);
        // (As far as anybody knows they are still about: they stay on the list of whoever knew them.)
        foreach (var other in world.Agents)
            if (other.Id != target.Id && Relationships.RelationshipsFor(world, other.Id).Any((row) => row.Other.Id == target.Id))
            {
                var (word, title) = SocialModel.DescribeBond(world, other.Id, target.Id);
                body.Known.Add(new Known { Who = other.Id, Word = word, Title = title, Stage = Life.PairLabel(world, other.Id, target.Id),
                    Mine = SocialModel.Feelings(world, other.Id, target.Id).Closeness, Theirs = SocialModel.Feelings(world, target.Id, other.Id).Closeness, Friend = Life.BondOf(world, other.Id, target.Id)?.Stage is "friend" or "good_friend" or "close_friend" ? true : null });
            }
        body.Close = Passing.Depart(world, target, body).Select((row) => new Near { Who = row.Who.Id, How = row.How, Relation = row.Relation }).ToList();
        state.Bodies.Add(body);
        // (Nor does the family tree say so until they are found.)
        if (Family.PersonOf(world, target.Id) is { } person) (person.Died, person.Aged) = (null, null);
    }

    /// <summary>By the minute: does somebody come upon them? Somebody grown: before a child could, whoever is nearest does.</summary>
    internal static void Minute(World world, CrimeState state, double now)
    {
        foreach (var body in state.Bodies.ToList())
        {
            var doer = Crime.CaseOf(world, body.CaseId)?.Doer;
            Agent? finder = null, nearest = null;
            double least = double.PositiveInfinity;
            var child = false;
            foreach (var other in world.Agents)
            {
                var far = Math.Sqrt((other.X - body.X) * (other.X - body.X) + (other.Z - body.Z) * (other.Z - body.Z));
                if (!Grown.Is(other)) { child |= far < 12; continue; }
                if (other.Id == doer || other.Life == null || Law.Kept(world, other.Id) || SocialModel.PostureOf(other) == "sleep" || Channels.RunningActivities(other).Exists((action) => action.Type is "shift" or "ride")) continue;
                if (far < least) (nearest, least) = (other, far);
                if (finder == null && now - body.At >= 6 && far < 7 && Math.Abs((other.Story ?? 0) - body.Story) < 0.4 && !Sight.Blocked(other.X, other.Z, body.X, body.Z, body.Story)) finder = other;
            }
            if (finder == null && child) finder = nearest;
            if (finder == null && now - body.At < UNFOUND) continue;
            Found(world, state, body, finder, now);
        }
    }

    static void Found(World world, CrimeState state, Body body, Agent? finder, double now)
    {
        var item = Crime.CaseOf(world, body.CaseId);
        var name = body.Name.Split(' ')[0];
        LaidToRest(world, body, true);
        state.Bodies.Remove(body);
        if (item == null) return;
        (item.Found, item.FoundBy) = (now, finder?.Id);
        if (finder != null)
        {
            Life.Remember(world, finder, "dark_found", $"I found {name}", null, -0.9, 84);
            Life.AddMoodlet(world, finder, "dark:shock", $"I was the one who found {name}", -14, "sad", 2880);
            Actions.StopAction(world, finder);
        }
        Crime.Reported(world, item, finder?.Id);
        Crime.Say(world, finder != null ? $"{Life.First(finder)} found {name}. The police have been called" : $"Nobody had seen {name}, so the constable looked in", new() { finder?.Id ?? body.Who, body.Who }, 98, null);
        Mourning.Found(world, item, body.Career);
        Fear(world, item, now);
    }

    /// <summary>The player's person "finds" the one they killed. It is as good as any other finding, and it puts them there.</summary>
    internal static void Alarm(World world, Case item, Agent me, double now)
    {
        var state = Crime.StateOf(world);
        if (state.Bodies.Find((body) => body.CaseId == item.Id) is { } body) Found(world, state, body, me, now);
    }

    /// <summary>The lane knows that they are dead (<see cref="Passing.Mourn"/>).</summary>
    internal static void LaidToRest(World world, Body body, bool killed)
    {
        if (Family.PersonOf(world, body.Who) is { } person) (person.Died, person.Aged) = (Math.Floor(body.At / 1440), body.Years);
        var close = new List<(Agent, double, string)>();
        foreach (var row in body.Close) if (Crime.Find(world, row.Who) is { Life: not null } who) close.Add((who, row.How, row.Relation));
        Passing.Mourn(world, body.Who, body.Name, body.HouseholdId, body.Years, close, killed);
        Passing.Inherit(world, body.Heir, body.Name.Split(' ')[0], body.Marks ?? 0);
        (body.Heir, body.Marks) = (null, null);
        Passing.Closed(world, body.HouseholdId);
    }

    // ---- it did not

    internal static void Escaped(World world, Case item, Agent who, Agent target, bool knew, double now)
    {
        var name = Life.First(who);
        var memory = Life.Remember(world, target, "dark_attack", knew ? $"{name} tried to kill me" : "Somebody tried to kill me", knew ? who.Id : null, -0.95, 90, 0.003);
        if (knew) SocialModel.NudgeFrom(world, target.Id, who.Id, memory, ("resentment", 60), ("friendship", -60), ("trust", -80));
        Life.AddMoodlet(world, target, "dark:shock", "Got away with my life", -12, "tense", 2880);
        Danger.Lock(world, target.HouseholdId, 5);
        Crime.Report(world, item.Id, target.Id);
        var played = target.Role == "player";
        if (played) Actions.Notify(world, knew ? $"{Life.First(target)} got away. It was {name}, and the police have been told" : $"{Life.First(target)} got away, and did not see who it was. The police have been told");
        Crime.Say(world, $"Somebody went for {Life.First(target)}, who got away", new() { target.Id }, 92, knew ? $"{Life.First(target)} got away with their life, and says it was {name}" : $"{Life.First(target)} got away with their life, and did not see who it was", !played);
        Fear(world, item, now);
    }

    // ---- fear and rumours

    static void Fear(World world, Case item, double now)
    {
        foreach (var agent in world.Agents)
        {
            // (Children are told no more than they must be: they miss who is gone, and that is enough.)
            // (Whoever did it says so with the others: that they alone are not afraid would tell on them. Only somebody who is played knows better.)
            if (agent.Life == null || !Grown.Is(agent) || agent.Id == item.Doer && agent.Role == "player" || agent.Id == item.Victim) continue;
            var days = (now - item.At) / 1440;
            var worth = Math.Max(2, 7 - days) + (Disposition.Has(agent, "anxious") ? 3 : 0);
            Life.AddMoodlet(world, agent, "dark:fear", item.Kind == "killing" ? "Somebody on this lane did it" : "It could have been any of us", -Math.Round(worth), "tense", 1500);
        }
    }

    /// <summary>Everybody has a name in mind. It is whoever they would like it to be, or have seen the victim quarrel with; it may well be wrong.</summary>
    static void Guess(World world, Case item)
    {
        foreach (var me in world.Agents)
        {
            // (The one who did it has somebody else in mind as well, or says they have.)
            if (me.Life == null || !Grown.Is(me) || me.Role == "player" || me.Id == item.Victim && item.Kind == "attempt" && me.Memory.Exists((memory) => memory.Kind == "dark_attack" && memory.About != null)) continue;
            Agent? best = null;
            double most = 24;
            foreach (var other in world.Agents)
            {
                if (other.Id == me.Id || other.Id == item.Victim || !Grown.Is(other)) continue;
                var row = SocialModel.Feelings(world, me.Id, other.Id);
                var score = row.Resentment * 0.35 - row.Friendship * 0.3 + Life.Hash(world, me.Id + other.Id, "guess" + item.Id) * 14;
                foreach (var memory in me.Memory)
                    if (memory.About == other.Id && item.Victim != null && memory.Kind is "saw_row" or "insult" or "dark_saw" or "heard" && (memory.Participants?.Contains(item.Victim!) == true || memory.Text.Contains(Family.NameOf(world, item.Victim), StringComparison.Ordinal))) score += 22;
                if (score > most) (most, best) = (score, other);
            }
            if (best == null) continue;
            var thought = Life.Remember(world, me, "dark_guess", $"I think {Life.First(best)} had a hand in it", best.Id, -0.45, 46);
            SocialModel.NudgeFrom(world, me.Id, best.Id, thought, ("trust", -10), ("friendship", -4));
        }
    }

    // ---- by the half hour

    internal static void HalfHour(World world, CrimeState state, double now)
    {
        if (state.Cases.Count == 0) return;
        var morning = world.Clock.Minute is >= 10 * 60 and < 10.5 * 60;
        var light = world.Clock.Minute is >= 7 * 60 and < 20 * 60;
        foreach (var item in state.Cases.ToList())
        {
            Traces.CameToo(world, item, now);
            if (item.Kind is not ("killing" or "attempt") || item.State == "hidden") continue;
            var known = item.Found ?? item.At;
            var solved = item.State == "solved";
            if (light && item.State is "open" or "charged") Traces.HandedIn(world, item, now);
            if (light && item.Torn == true && Crime.Find(world, item.Doer) is { } wears) Traces.Worn(world, item, wears, now);
            if (morning)
            {
                Mourning.Morning(world, state, item, now);
                if (!solved && now - known < UNEASY * 1440) { Fear(world, item, now); Traces.Shaken(world, item, now); }
                // By the next day but one everybody has a theory.
                if (now - known is >= 1440 and < 2880 && !solved) Guess(world, item);
            }
            // (When another sits for it, it is not over for the one who knows better.)
            var other = solved && item.PutRight != true && item.Hearing?.Who != item.Doer;
            if (item.Doer == null || Crime.Find(world, item.Doer) is not { Life: not null } who || solved && !other) continue;
            if (morning) Carries(world, state, item, who, now, other);
        }
    }

    /// <summary>What it does to the one who did it: a little lighter by the day for some, heavier for others; and what may come of that.</summary>
    static void Carries(World world, CrimeState state, Case item, Agent who, double now, bool other)
    {
        Hush(world, state, item, who, now);
        if (item.Guilt is not double guilt) return;
        guilt = Math.Clamp(guilt + (Life.Hash(world, item.Id, "guilt", Math.Floor(now / 1440)) - (other ? 0.1 : 0.45)) * 8, 0, 100);
        item.Guilt = guilt;
        if (guilt >= 20) Life.AddMoodlet(world, who, "dark:guilt", guilt >= 60 ? "I see it whenever I close my eyes" : "What I did will not leave me", -Math.Round(2 + guilt / 9), "sad", 1500);
        // Nobody has come for them, and still they cannot stay: weeks after it, somebody it weighs on may go for good.
        if (who.Role != "player" && Autonomy.Full(who) && !other && now - item.At > LONG * 1440 && guilt >= 40 && Flight.MayGo(world, who) == null && Life.Hash(world, item.Id, "leaves", Math.Floor(now / 1440)) < 0.03)
        {
            Flight.Go(world, who, item);
            return;
        }
        Traces.Manner(world, item, who, guilt, now);
        if (who.Role != "player") Traces.Slip(world, item, who, guilt, now);
        if (who.Role == "player" || !Autonomy.Full(who) || now - item.At < 3 * 1440 || guilt < 62) return;
        if (Life.Hash(world, item.Id, "confess", Math.Floor(now / 1440)) < (other ? 0.1 : 0.05) + (guilt - 62) / 400) Confess(world, item.Id, who);
    }

    /// <summary>"It was me." The police write it down; the rest is the law's.</summary>
    public static bool Confess(World world, string caseId, Agent who)
    {
        if (Crime.CaseOf(world, caseId) is not { State: not "hidden" } item || item.Doer != who.Id) return false;
        if (item.State == "solved" && item.Hearing?.Who == who.Id) return false;
        // Somebody else is made to answer for it, or has been: they go free, and it begins again.
        var again = item.Statements.Exists((row) => row.Who == who.Id && row.Topic == "confess");
        if (again && item.State is "open" or "cold") return false;
        Law.SetRight(world, item, who.Id, Crime.TOWN);
        if (item.State is "cold" or "solved" or "closed") Crime.Reopen(world, item.Id, Crime.TOWN);
        if (again) return true;
        var said = new Statement { Id = Crime.StatementId(world), Who = who.Id, TakenBy = item.Lead ?? Crime.TOWN, At = Life.Now(world), Topic = "confess", Way = "calm", Text = "It was me", Claims = item.Place };
        item.Statements.Add(said);
        item.Stirred = said.At;
        Crime.Note(world, "statement", item, $"{Life.First(who)}: “It was me”", who.Id, null, said.Id);
        Crime.Say(world, $"{Life.First(who)} went to the police and said it was them", new() { who.Id }, 90);
        if (item.Guilt != null) item.Guilt *= 0.6;
        return true;
    }

    // ---- kept quiet for marks

    /// <summary>Somebody who saw them and has not said so may ask for something to keep it that way. As long as it is paid, they say nothing.</summary>
    static void Hush(World world, CrimeState state, Case item, Agent who, double now)
    {
        if (item.Hush != null)
        {
            var keeper = Crime.Find(world, item.Hush);
            if (keeper == null || Math.Floor(now / 1440) % 3 != 0 || Law.Kept(world, keeper.Id) || Law.Kept(world, who.Id)) return;
            // (The player's person has the marks taken from them too: they agreed to it, or it was never begun.)
            if (Life.PurseOf(world, who) >= HUSH_PRICE)
            {
                Life.Spend(world, who, HUSH_PRICE);
                Life.Spend(world, keeper, -HUSH_PRICE);
                Life.AddMoodlet(world, who, "dark:hush", $"Paying {Life.First(keeper)} to keep quiet", -5, "tense", 1440);
                if (who.Role == "player") Actions.Notify(world, FormattableString.Invariant($"{Life.First(keeper)} has been for the {HUSH_PRICE:0} marks again"));
                return;
            }
            item.Hush = null;
            if (who.Role != "player") return;
            Actions.Notify(world, $"There was nothing in the purse for {Life.First(keeper)} this time");
            After.Turned(world, who, item, keeper);
            return;
        }
        if (item.Press != null || item.Asked == true || now - item.At > 9 * 1440 || now - item.At < 1440) return;
        foreach (var clue in state.Clues)
        {
            if (clue.CaseId != item.Id || clue.State != "there" || clue.Holder == null || clue.Points != who.Id || clue.Shows != "chance") continue;
            if (Crime.Find(world, clue.Holder) is not { Role: not "player" } saw || Law.Kept(world, saw.Id) || saw.Id == item.Victim || !Greedy(world, saw, who, item)) continue;
            // (The player's person is asked, and answers for themselves.)
            if (who.Role == "player") { item.Asked = true; After.Press(world, item, saw, now); return; }
            item.Hush = saw.Id;
            Life.Remember(world, saw, "dark_hush", $"{Life.First(who)} pays me to have seen nothing", who.Id, -0.2, 60);
            return;
        }
    }

    static bool Greedy(World world, Agent saw, Agent who, Case item) =>
        !Disposition.Has(saw, "generous") && !Disposition.Has(saw, "forgiving") && !Disposition.Has(saw, "anxious") && (item.Victim == null || Family.Fondness(world, saw, item.Victim) < 40)
        && Life.Hash(world, item.Id, "hush" + saw.Id) < (Disposition.Has(saw, "ambitious") ? 0.3 : 0.1);
}
