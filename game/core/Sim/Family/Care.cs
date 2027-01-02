using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Looking after a baby or a toddler. Their needs run down like anyone's; they cry when one is low, and the
/// grown-ups at home answer (whoever did it last leans back). A night's cry wakes a parent. When nobody at
/// home can, a relative or a friend comes over: a little one is always seen to in the end, and a family that
/// leans on that too often is offered a day's rest from it.
/// </summary>
public static partial class Care
{
    public const string FEED = "Feed the baby", COMFORT = "Hold and comfort", CHANGE = "Change and wash", BED = "Put to bed", PLAY = "Play with the little one";
    public static readonly string[] LABELS = { FEED, COMFORT, CHANGE, BED, PLAY };

    /// <summary>A need below this makes them cry; crying stops once every need is above the second.</summary>
    const double CRIES = 28, CONTENT = 36;
    /// <summary>Minutes of crying before a sleeping parent wakes, before an outsider sets out, and before one is simply there.</summary>
    const double WAKES = 6, HELP = 40, HERE = 80;
    /// <summary>So many times an outsider had to step in before the little one goes to stay with someone for a day.</summary>
    const double TOO_OFTEN = 2.5;
    /// <summary>A need as low as this will not wait for whoever is at home to notice.</summary>
    const double DIRE = 12;

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    static double Clamp(double value) => Math.Max(0, Math.Min(100, value));

    public static bool Away(World world, Infant infant) => infant.StaysWith != null && (infant.StaysUntil ?? 0) > Life.Now(world);

    public static double Lowest(Infant infant) => Math.Min(infant.Fed, Math.Min(infant.Comfort, infant.Clean));

    public static SimObject? CotOf(World world, string householdId)
    {
        var house = Households.HouseholdById(world, householdId)?.HomeChunkId;
        return house == null ? null : world.Objects.FirstOrDefault((obj) => obj.Kind == "cot" && obj.ChunkId == house);
    }

    /// <summary>What they need most right now: an offer's id.</summary>
    public static string NeedOf(Infant infant)
    {
        if (infant.Fed <= infant.Comfort && infant.Fed <= infant.Clean && infant.Fed < 55) return "baby-feed";
        if (infant.Clean <= infant.Comfort && infant.Clean < 45) return "baby-change";
        if (infant.Comfort < 55) return "baby-comfort";
        return infant.Rest < 45 ? "baby-bed" : "baby-play";
    }

    /// <summary>A use of the cot in words.</summary>
    public static string LabelOf(string need) => need switch { "baby-feed" => FEED, "baby-change" => CHANGE, "baby-bed" => BED, "baby-play" => PLAY, "baby-comfort" => COMFORT, _ => "" };

    public static string Word(Infant infant) =>
        infant.Asleep ? "asleep" : infant.Crying != null ? NeedOf(infant) switch { "baby-feed" => "crying, hungry", "baby-change" => "crying, needs changing", "baby-bed" => "crying, overtired", _ => "crying for company" }
        : Lowest(infant) < 50 ? "fretful" : "content";

    static bool HomeNow(Agent agent, Infant infant) => agent.HouseholdId == infant.HouseholdId && Commute.AtHome(agent);

    static bool AsleepNow(Agent agent) => SocialModel.PostureOf(agent) == "sleep";

    /// <summary>The household's little one who most needs someone, at home in the cot (or in arms).</summary>
    public static Infant? Neediest(World world, string householdId)
    {
        Infant? best = null;
        double low = 1000;
        foreach (var infant in Family.InfantsAt(world, householdId))
        {
            if (Away(world, infant)) continue;
            var at = Math.Min(Lowest(infant), infant.Asleep ? 100 : infant.Rest + 10) - (infant.Crying != null ? 100 : 0);
            if (at < low) { low = at; best = infant; }
        }
        return best;
    }

    // ---- the minute

    internal static void Tick(World world, double minute, double crossed)
    {
        var state = world.Life?.Family;
        if (state == null) return;
        // A sleeper is in the bed and out of the way of whoever gets up, or goes to the bed beside it. (Left standing at the
        // bedside for a body to walk round, one kept another from the next bed for two hours of the night.)
        foreach (var agent in world.Agents) if (agent.Life != null) agent.Life.Abed = AsleepNow(agent) ? true : null;
        if (state.Infants.Count == 0) return;
        var now = Life.Now(world);
        Mind(world, state, now, crossed);
        Given(world, state, now);
        var ofDay = ((minute % 1440) + 1440) % 1440;
        foreach (var infant in state.Infants.ToList())
        {
            if (Households.HouseholdById(world, infant.HouseholdId) == null) Rehome(world, infant);
            var tot = infant.Years >= 1 ? 0.72 : 1;
            var was = infant.Years;
            infant.Years += crossed / 1440 * Lifespan.PaceOf(world, infant.Years);
            if (Math.Floor(infant.Years) > Math.Floor(was)) Milestone(world, infant);
            if (infant.Years >= 5)
            {
                if (infant.Held != null) PutDown(world, infant);
                Upbringing.Join(world, infant);
                continue;
            }
            if (infant.StaysWith != null)
            {
                (infant.Fed, infant.Comfort, infant.Clean, infant.Crying) = (80, 80, 80, null);
                // (Or whoever has them is no longer on the lane.)
                if (infant.Day == true) { if (!Away(world, infant) || infant.StaysWith != MINDER && Find(world, infant.StaysWith) == null) Back(infant); }
                else if (!Away(world, infant) || Find(world, infant.StaysWith) == null) ComeHome(world, infant);
                continue;
            }
            Hold(world, infant, now);
            var night = ofDay >= 19.5 * 60 || ofDay < 6 * 60;
            if (infant.Asleep)
            {
                infant.Fed = Clamp(infant.Fed - 0.145 * tot * crossed);
                infant.Clean = Clamp(infant.Clean - 0.09 * tot * crossed);
                infant.Comfort = Clamp(infant.Comfort - 0.02 * crossed);
                infant.Rest = Clamp(infant.Rest + (night ? 0.2 : 0.55) * crossed);
                // (Worn out and hungry they sleep a little before the hunger wakes them.)
                if ((infant.Fed < 26 || infant.Clean < 16) && infant.Rest > 10 || (!night && infant.Rest >= 97)) infant.Asleep = false;
            }
            else
            {
                infant.Fed = Clamp(infant.Fed - 0.26 * tot * crossed);
                infant.Clean = Clamp(infant.Clean - 0.17 * tot * crossed);
                infant.Comfort = Clamp(infant.Comfort + (infant.Held != null ? 0.8 : -0.16 * tot) * crossed);
                infant.Rest = Clamp(infant.Rest - 0.32 * tot * crossed);
                if (infant.Crying == null && (night ? infant.Rest < 82 : infant.Rest < 24) && infant.Fed > 40 && infant.Comfort > 40) infant.Asleep = true;
                // Worn out, they drop off by themselves in the end.
                // A hungry baby wakes again immediately. Toggling asleep
                // every other minute reset the cry before help could arrive.
                if (infant.Rest < 3 && infant.Fed >= 26 && infant.Clean >= 16) infant.Asleep = true;
            }
            if (infant.Asleep) infant.Crying = null;
            else if (infant.Crying == null && (Lowest(infant) < CRIES || infant.Rest < 8)) infant.Crying = now;
            else if (infant.Crying != null && Lowest(infant) >= CONTENT && infant.Rest >= 12) infant.Crying = null;
            // Being left is counted by the need and not by the noise: dropping off hungry, over and over, is no comfort.
            // (Asleep and only wanting a change is not being left: nobody is got up for it, and it wakes them when it is time.)
            if (Lowest(infant) >= CRIES || infant.Asleep && infant.Fed >= CRIES && infant.Comfort >= CRIES) infant.Low = null;
            else infant.Low ??= infant.Crying ?? now;
            if ((infant.Low ?? infant.Crying) is { } since) Hear(world, infant, now, now - since, crossed);
        }
    }

    /// <summary>Who has them in arms: whoever feeds or comforts them now, and for a while after, until something else needs both hands.</summary>
    static void Hold(World world, Infant infant, double now)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || agent.Action is not { Type: "use", Stage: "hold" } use || use.Label is not (FEED or COMFORT)) continue;
            if (CotOf(world, infant.HouseholdId)?.Id != use.ObjectId || Neediest(world, infant.HouseholdId) != infant) continue;
            infant.Held = agent.Id;
            infant.Asleep = false;
            agent.Life.Carry = "baby";
            agent.Life.CarryUntil = now + 4;
        }
        if (infant.Held == null) return;
        var holder = Find(world, infant.Held);
        var busy = holder?.Channels?.Posture ?? holder?.Action;
        var ok = holder?.Life?.Carry == "baby" && (holder.Life.CarryUntil ?? 0) > now && Commute.AtHome(holder) && holder.HomeChunkId == Households.HouseholdById(world, infant.HouseholdId)?.HomeChunkId
            && (busy == null || busy.Type is "go" or "talk" or "idle" || busy.Type == "use" && (busy.Label is FEED or COMFORT || busy.Clip is "sit" or "watch" or "listen"));
        if (!ok) PutDown(world, infant);
    }

    /// <summary>They have a baby in arms, not someone who walks beside them by the hand.</summary>
    internal static bool InArms(World world, Agent agent) =>
        world.Life?.Family?.Infants.Any((infant) => infant.Held == agent.Id && infant.Years < LittleView.STANDS) == true;

    static void PutDown(World world, Infant infant)
    {
        if (Find(world, infant.Held)?.Life is { Carry: "baby" } life) (life.Carry, life.CarryUntil) = (null, null);
        infant.Held = null;
    }

    /// <summary>They are crying: whoever is home hears it, a parent wakes, someone else comes in the end.</summary>
    static void Hear(World world, Infant infant, double now, double crying, double crossed)
    {
        var home = world.Agents.Where((agent) => HomeNow(agent, infant)).ToList();
        var first = infant.Name.Split(' ')[0];
        foreach (var agent in home)
            if (infant.Crying != null && agent.Life != null && !AsleepNow(agent)) Life.AddMoodlet(world, agent, "crying", $"{first} is crying", -4, "tense", 12);
        var grown = home.Where((agent) => Grown.Is(agent)).ToList();
        // Too far gone to wait, whoever is at the cot with another of them, or on the way to it and held up.
        if (Lowest(infant) < DIRE && crying >= HELP && infant.Held == null || infant.Fed < 6 && crying >= WAKES * 2)
        {
            SeenTo(world, infant, Helper(world, infant));
            return;
        }
        var coming = grown.Any((agent) => Tending(world, agent, infant));
        if (coming) return;
        var played = grown.FirstOrDefault((agent) => agent.Role == "player");
        if (played != null && crying - crossed < 1 && crying >= 0 && crying <= crossed + 1) Actions.Notify(world, $"{first} is {Word(infant)}");
        if (crying >= WAKES)
        {
            // (Nobody is woken who is worn right out, nor twice in half an hour: they would lie down again, be
            // got up again, and never sleep nor come. Somebody else hears it then.)
            // Whoever did not go last goes now. The played person gets up only when there is nobody else.
            // (At what the player told them, they are called from it only when nobody else has come, and go back to it after.)
            var able = grown.Where((agent) => agent.Role != "player" && (Consent.Yields(agent, Consent.Breaks.Wish) || crying >= HELP / 2) && (Autonomy.MayThink(world, agent) || Unasked(world, agent)) && agent.Needs.Hunger > 8 && agent.Needs.Energy > 6 && !(agent.Life?.Tend > now))
                .OrderBy((agent) => (Consent.Told(agent) ? 8 : 0) + (agent.Id == infant.Carer ? 1 : 0) + (Family.PersonOf(world, infant.Id)?.Parents.Contains(agent.Id) == true ? 0 : 2) + (AsleepNow(agent) ? 0.5 : 0))
                .ThenBy((agent) => agent.Id, StringComparer.Ordinal).FirstOrDefault();
            if (able != null)
            {
                Rouse(world, able, first);
                return;
            }
            if (played != null && Autonomy.PlayingSelf(played) && played.Needs.Energy > 18 &&
                AsleepNow(played) && crying >= WAKES * 3) Rouse(world, played, first);
        }
        // Someone awake at home is trusted to come (the player too), for a good while.
        var patience = grown.Any((agent) => !AsleepNow(agent)) ? 50 : 0;
        if (crying < HELP + patience) return;
        var helper = Helper(world, infant);
        if (helper == null)
        {
            if (crying >= HERE + patience) SeenTo(world, infant, null);
            return;
        }
        if (crying >= HERE + patience) SeenTo(world, infant, helper);
    }

    static bool Tending(World world, Agent agent, Infant infant)
    {
        var cot = CotOf(world, infant.HouseholdId)?.Id;
        if (cot == null) return false;
        foreach (var action in Channels.RunningActivities(agent))
            if (action.ObjectId == cot || action.Next?.ObjectId == cot) return true;
        return false;
    }

    /// <summary>Up out of bed, or out of a chair: the next thing chosen is the cot.</summary>
    static void Rouse(World world, Agent agent, string first)
    {
        var posture = agent.Channels?.Posture ?? agent.Action;
        var asleep = AsleepNow(agent);
        if (posture?.Type is "shift" or "ride" || posture is { Type: "use", Clip: "cook" or "toilet" } && !asleep) return;
        if (asleep)
        {
            Life.AddMoodlet(world, agent, "broken-night", $"Up in the night with {first}", -5, "tired", 540);
            agent.Needs.Energy = Needs.ClampNeed(agent.Needs.Energy - 3);
        }
        if (posture != null) Actions.CancelAction(world, agent);
        if (SocialModel.GroupOf(world, agent.Id) != null) Actions.LeaveTalk(world, agent);
        if (agent.Role != "player") agent.Life!.Tend = Life.Now(world) + 30;
        agent.ThinkAt = 0;
    }

    /// <summary>Who would come: family first, then the parents' closest friends, grown, awake and not at work.</summary>
    static Agent? Helper(World world, Infant infant)
    {
        var parents = Family.PersonOf(world, infant.Id)?.Parents ?? new();
        Agent? best = null;
        double most = 14;
        foreach (var agent in world.Agents)
        {
            if (agent.HouseholdId == infant.HouseholdId || !Grown.Is(agent) || agent.Role == "player" || SocialModel.PostureOf(agent) == "work" || Law.Kept(world, agent.Id)) continue;
            double how = parents.Contains(agent.Id) ? 200 : 0;
            foreach (var parent in parents) how = Math.Max(how, Family.Fondness(world, agent, parent));
            if (Family.Relation(world, agent.Id, infant.Id) != "") how += 40;
            if (AsleepNow(agent)) how -= 15;
            if (how > most) { most = how; best = agent; }
        }
        return best ?? world.Agents.Where((agent) => agent.HouseholdId != infant.HouseholdId && Grown.Is(agent) && agent.Role != "player" && !Law.Kept(world, agent.Id)).OrderBy((agent) => agent.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>Nobody at home came: a relative or a neighbour looked in and saw to them. It is noticed.</summary>
    static void SeenTo(World world, Infant infant, Agent? helper)
    {
        (infant.Fed, infant.Comfort, infant.Clean) = (88, 78, 88);
        (infant.Crying, infant.Low) = (null, null);
        infant.CaredAt = Life.Now(world);
        var first = infant.Name.Split(' ')[0];
        if (helper == null) return;
        infant.Carer = helper.Id;
        var parents = Family.GrownAt(world, infant.HouseholdId);
        // (At the player's own home it is counted only where it was the player's doing.)
        var played = Family.Played(world, infant.HouseholdId);
        var counts = !played || ByThePlayer(world, infant);
        // (What was missed in a house while nobody played it, and while somebody did, are not counted together.)
        if (counts && infant.Missed > 0 && infant.Elsewhere == played) infant.Missed = 0;
        if (counts) (infant.Missed, infant.Elsewhere) = (infant.Missed + 1, !played);
        infant.Dear[helper.Id] = (infant.Dear.TryGetValue(helper.Id, out var dear) ? dear : 0) + 2;
        Life.Remember(world, helper, "helped", $"Looked in on {first}, who was crying", null, 0.3, 40);
        foreach (var parent in parents)
        {
            if (parent.Life == null) continue;
            Life.Remember(world, parent, "helped", $"{Life.First(helper)} looked in on {first} when I couldn't", helper.Id, 0.2, 44);
            Life.AddMoodlet(world, parent, "stretched", "Stretched thin", -5, "tense", 480);
            SocialModel.Nudge(world, parent.Id, helper.Id, ("friendship", 3), ("trust", 3));
        }
        Journal.Note(world, "helped", 58, $"{Life.First(helper)} heard {first} crying and looked in", helper.Id, parents.FirstOrDefault()?.Id ?? helper.Id);
        if (Family.Played(world, infant.HouseholdId)) Actions.Notify(world, $"{Life.First(helper)} looked in on {first}");
        if (counts) Left(world, infant, helper, parents);
    }

    /// <summary>The talk with the family: "let me have them for a day, and sleep".</summary>
    static void TakenIn(World world, Infant infant, Agent helper, List<Agent> parents)
    {
        if (infant.Held != null) PutDown(world, infant);
        infant.StaysWith = helper.Id;
        infant.StaysUntil = Life.Now(world) + 1440;
        infant.Missed = 0;
        infant.Asleep = false;
        var first = infant.Name.Split(' ')[0];
        foreach (var parent in parents)
        {
            if (parent.Life == null) continue;
            Life.Remember(world, parent, "helped", $"{Life.First(helper)} sat us down and took {first} for a day so we could rest", helper.Id, -0.15, 60);
            Life.AddMoodlet(world, parent, "stretched", $"Misses {first}, and slept", -3, "sad", 720);
        }
        Life.Tell(world, $"{first} is staying with {Life.First(helper)} for a day", parents.Select((parent) => parent.Id).Append(helper.Id).ToList(), true, "helped", 70,
            $"{Life.First(helper)} had a talk with the family and took {first} for a day, so everyone could sleep");
    }

    static void ComeHome(World world, Infant infant)
    {
        infant.StaysWith = null;
        infant.StaysUntil = null;
        (infant.Fed, infant.Comfort, infant.Clean, infant.Rest) = (85, 80, 85, 70);
        var first = infant.Name.Split(' ')[0];
        foreach (var parent in Family.GrownAt(world, infant.HouseholdId)) if (parent.Life != null) Life.AddMoodlet(world, parent, "home-again", $"{first} is home again", 7, "happy", 720);
        if (Family.Played(world, infant.HouseholdId)) Actions.Notify(world, $"{first} is home again");
    }

    /// <summary>Their home is gone from the lane: to a parent, or whoever is closest.</summary>
    static void Rehome(World world, Infant infant)
    {
        var parents = Family.PersonOf(world, infant.Id)?.Parents ?? new();
        var parent = parents.Select((id) => Find(world, id)).FirstOrDefault((agent) => agent != null) ?? Passing.Guardian(world, infant.Id, null);
        if (parent == null) return;
        infant.HouseholdId = parent.HouseholdId;
        Furnish.Cot(world, parent.HouseholdId);
    }

    static void Milestone(World world, Infant infant)
    {
        var first = infant.Name.Split(' ')[0];
        var text = Math.Floor(infant.Years) switch { 1 => $"{first} took a first few steps", 2 => $"{first} is putting words together", 3 => $"{first} wants to do everything alone", 4 => $"{first} asks why about everything", _ => null };
        if (text == null) return;
        foreach (var parent in Family.GrownAt(world, infant.HouseholdId))
        {
            if (parent.Life == null) continue;
            Life.AddMoodlet(world, parent, "milestone", text, 7, "happy", 720);
            if (Math.Floor(infant.Years) == 1) Life.Remember(world, parent, "child", text, null, 0.8, 66);
        }
        Journal.Note(world, "milestone", Math.Floor(infant.Years) == 1 ? 72 : 52, text, Family.GrownAt(world, infant.HouseholdId).Select((parent) => parent.Id).Take(2).ToArray());
        if (Math.Floor(infant.Years) == 1 && Family.Played(world, infant.HouseholdId)) Actions.Notify(world, text);
    }

    // ---- choosing to, and having done it

    /// <summary>What a grown-up at home may do about their little ones, as one more choice among the rest.</summary>
    internal static void Offer(World world, Agent agent, Action<double, Intent> consider)
    {
        if (world.Life?.Family is not { Infants.Count: > 0 } || LifeStages.StageOf(agent) == "child") return;
        if (agent.Needs.Energy <= 18 || agent.Needs.Hunger <= 12) return;
        var infant = Neediest(world, agent.HouseholdId);
        if (infant == null || infant.Held != null && infant.Held != agent.Id) return;
        var cot = CotOf(world, agent.HouseholdId);
        if (cot == null || ObjectActions.ReservedBy(world, cot.Id, agent.Id)) return;
        var want = NeedOf(infant);
        // Asleep and fine: let them sleep. (Dropped off hungry, whoever is got up for it can feed them.)
        if (infant.Asleep && infant.Low == null) return;
        var low = want == "baby-bed" ? infant.Rest : want == "baby-play" ? 62 : Lowest(infant);
        var score = 20 + (100 - low) * 0.85 + (infant.Crying != null ? 60 : 0);
        var relation = Family.Relation(world, agent.Id, infant.Id);
        score += relation is "daughter" or "son" ? 8 : relation is "" ? -14 : -4;
        if (!Grown.Is(agent)) score -= 24;
        if (infant.Carer == agent.Id && Life.Now(world) - infant.CaredAt < 300) score -= infant.Crying != null ? 8 : 16;
        if ((agent.Life?.Tend ?? 0) > Life.Now(world)) score += 120;
        if (want == "baby-play") score += Needs.TraitAxis(agent.Traits.Playfulness, 0.5) * 14 - 12;
        consider(score, new Intent { Type = "care", ObjectId = cot.Id, OfferId = want });
    }

    internal static void Finished(World world, Agent agent, string offer)
    {
        if (agent.Life == null) return;
        agent.Life.Tend = null;
        var cot = world.Objects.FirstOrDefault((obj) => obj.Kind == "cot" && Math.Abs(obj.X - agent.X) + Math.Abs(obj.Z - agent.Z) < 4);
        var home = cot == null ? null : world.Households.FirstOrDefault((item) => item.HomeChunkId == cot.ChunkId);
        var infant = home == null ? null : Family.InfantsAt(world, home.Id).FirstOrDefault((one) => one.Held == agent.Id) ?? Neediest(world, home.Id);
        if (infant == null) return;
        var now = Life.Now(world);
        var first = infant.Name.Split(' ')[0];
        switch (offer)
        {
            case "baby-feed": infant.Fed = 100; infant.Comfort = Clamp(infant.Comfort + 20); break;
            case "baby-change": infant.Clean = 100; infant.Comfort = Clamp(infant.Comfort + 6); break;
            case "baby-comfort": infant.Comfort = Clamp(infant.Comfort + 65); break;
            case "baby-play":
                infant.Comfort = Clamp(infant.Comfort + 35);
                infant.Rest = Clamp(infant.Rest - 8);
                if (agent.Motives is { } motives) motives.Fun = Needs.ClampNeed(motives.Fun + 14);
                break;
            case "baby-bed":
                infant.Comfort = Clamp(infant.Comfort + 12);
                if (infant.Fed > 32 && infant.Clean > 24 && infant.Rest < 90) infant.Asleep = true;
                break;
        }
        infant.Carer = agent.Id;
        infant.CaredAt = now;
        infant.Dear[agent.Id] = Math.Min(400, (infant.Dear.TryGetValue(agent.Id, out var dear) ? dear : 0) + 1);
        if (Lowest(infant) >= CONTENT && infant.Rest >= 12) infant.Crying = null;
        agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 5);
        agent.Needs.Social = Needs.ClampNeed(agent.Needs.Social + 4);
        if (offer is "baby-comfort" or "baby-feed" or "baby-play")
        {
            Life.AddMoodlet(world, agent, "tender", offer == "baby-play" ? $"{first} laughed and laughed" : $"Held {first} close", 6, "happy", 240);
            if (infant.Dear[agent.Id] == 6) Life.Remember(world, agent, "child", $"{first} fell quiet in my arms", null, 0.7, 50);
        }
        if (offer == "baby-comfort" && agent.HouseholdId == infant.HouseholdId && !infant.Asleep)
        {
            // Stay a while in arms.
            infant.Held = agent.Id;
            agent.Life.Carry = "baby";
            agent.Life.CarryUntil = now + 35;
        }
        else if (infant.Held == agent.Id) PutDown(world, infant);
        LifeGoals.NoteCared(world, agent);
        Wants.Fulfil(world, agent, (want) => want.Kind == "care");
    }

    // ---- the day

    /// <summary>Each midnight: who stays home from work tomorrow, and what is forgiven.</summary>
    internal static void NewDay(World world)
    {
        var state = Family.StateOf(world);
        foreach (var infant in state.Infants) infant.Missed = Math.Max(0, infant.Missed - 0.4);
        var day = Math.Floor(world.Clock.Day);
        foreach (var row in state.Expecting)
            if (row.Kind == "pregnancy" && Find(world, row.A)?.Life is { } carrying && row.Due - Life.Now(world) < 1440) carrying.OffDay = day;
        state.MindedDay = day;
        Today(world, state, day);
    }
}
