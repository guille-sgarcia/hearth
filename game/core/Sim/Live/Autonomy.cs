using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One part of why an intent scored as it did: a label and the points it gave.</summary>
public readonly record struct WhyPart(string Label, double Points);

/// <summary>
/// How much a person does on their own (Live mode), when something urgent breaks into what they are
/// doing, and why they chose what they chose. Per person, saved in <see cref="AgentLife.Autonomy"/>:
/// "full" (the default), "low" (only pressing needs) or "off" (nothing self-started: they answer when
/// spoken to, but choose nothing else). All local scoring; no calls out.
/// </summary>
public static class Autonomy
{
    public static readonly string[] LEVELS = { "full", "low", "off" };

    public static string LevelOf(Agent agent) => agent.Life?.Autonomy is "low" or "off" ? agent.Life.Autonomy : "full";

    public static string Label(string level) => level switch { "low" => "Low", "off" => "Off", _ => "Full" };

    /// <summary>Chooses things for themselves at all.</summary>
    public static bool Acts(Agent agent) => LevelOf(agent) != "off";

    public static bool Full(Agent agent) => LevelOf(agent) == "full";

    public static bool Set(World world, Agent agent, string level)
    {
        if (Array.IndexOf(LEVELS, level) < 0) return false;
        Life.Ensure(world);
        if (agent.Life == null) return false;
        if (level != LevelOf(agent)) Ordered(world, agent);
        agent.Life.Autonomy = level == "full" ? null : level;
        if (level == "off") agent.Life.Why = "";
        return true;
    }

    /// <summary>The next level round: full → low → off → full.</summary>
    public static string Next(string level) => level switch { "full" => "low", "low" => "off", _ => "full" };

    // ---- the decision gate (SimLoop.MaybeDecide)

    public const double GRACE = 3;

    public static bool PlayingSelf(Agent agent) => agent.Role == "player" && agent.Life?.SelfDirected == true;

    // Only discard an automatic chain. A second click after this one still appends to the player's list.
    internal static void Ordered(World world, Agent agent)
    {
        if (agent.Role != "player" || agent.Life is not { } life) return;
        life.IdleSince = null;
        // An order for the child under direct control takes priority over sitting in class.
        var inClass = agent.Action is { Type: "linger", EventId: { } eventId } &&
            Happenings.EventById(world, eventId)?.Kind == "school";
        // (Sent about by a story, also with autonomy off, they turn round for the player.)
        if (!inClass && !PlayingSelf(agent) && !(agent.Action?.Type == "go" && Errands.At(world, agent)) && !WeddingReception.Here(world, agent) && !TouchPause.Active(agent) &&
            agent.Action is not { Type: "go", EventId: not null }) return;
        life.SelfDirected = null;
        life.Why = life.WhyWhat = "";
        SocialModel.DropMember(world, agent.Id);
        Actions.CancelAction(world, agent);
    }

    internal static bool Ready(World world, Agent agent)
    {
        if (world.LifeOff || agent.Life is not { } life || !Acts(agent)) return false;
        if (world.Control is { } input && Math.Abs(input.WishX) + Math.Abs(input.WishZ) > 0.2)
        {
            Ordered(world, agent);
            return false;
        }
        if (agent.Action != null || agent.Queue is { Count: > 0 } || SocialModel.GroupOf(world, agent.Id) != null)
        {
            life.IdleSince = null;
            return false;
        }
        life.SelfDirected = null;
        var now = Life.Now(world);
        if (life.IdleSince == null || life.IdleSince > now) life.IdleSince = now;
        return now - life.IdleSince >= GRACE;
    }

    // Played shifts are paid by Shift.AccrueShift, not by a resident's commute/arrival record.
    internal static string? OfferWork(World world, Agent agent, Action<double, Intent> consider, out double? leaveIn)
    {
        leaveIn = null;
        if (agent.Role != "player" || !Grown.Is(agent) || agent.Life?.OffDay == world.Clock.Day || agent.Life?.LeftWork == world.Clock.Day ||
            Jobs.LettingShiftRun(world, agent.Id) || Careers.JobNow(world, agent.Id) is not { } job ||
            !Town.WorkDay(job.CareerId, world.Clock.Day)) return null;
        if (!Shift.CareerWindowOpen(world.Clock.Minute, job.CareerId))
        {
            if (Commute.Today(world, agent) is not { } duty || world.Clock.Minute >= duty.Start ||
                world.Clock.Minute < duty.Start - 150) return null;
            leaveIn = Commute.Plan(world, agent, duty).LeaveBy - world.Clock.Minute;
            if (leaveIn > 0)
            {
                // When nothing useful fits before departure, head out a
                // little early instead of starting an unbounded stroll.
                if (leaveIn <= Commute.COMMUTE_LEAD_MINUTES)
                    consider(12, new Intent { Type = "job", WorkplaceId = job.WorkplaceId });
                return null;
            }
        }
        // A fresh shift starts with an empty wage block. A trip that cannot earn
        // even one block before closing is not a useful commute.
        if (Rhythm.On(world) && Workplaces.WorkSiteById(job.WorkplaceId) is { } site &&
            Duties.DutyWindow(job.WorkplaceId, false) is { } hours)
        {
            var career = Careers.CareerOf(job.CareerId)!;
            var block = Life.PaidStep(world, agent.Id, career)!.BlockSimSeconds / Shift.ECONOMY_SECONDS_PER_SIM_MINUTE;
            var travel = Commute.Today(world, agent) is { } today ? Commute.Plan(world, agent, today).Minutes
                : Decisions.WalkMinutes(agent, site.UseX, site.UseZ);
            var arrival = Commute.MinuteOfDay(world.Clock.Minute) + travel;
            if (arrival + block > hours.Close) return $"Too late to earn an hour's pay at {site.Name} after the trip";
        }
        consider(155, new Intent { Type = "job", WorkplaceId = job.WorkplaceId });
        return null;
    }

    // Lived shifts have wash breaks. Exhaustion still means going home.
    internal static bool NeedsBreak(World world, Agent agent) =>
        agent.Needs.Energy < 26 || !Rhythm.On(world) && Needs.MotiveLevelsOf(agent).Hygiene < 18;

    /// <summary>May this resident think about what to do next now?</summary>
    public static bool MayThink(World world, Agent agent) => world.LifeOff || Acts(agent);

    /// <summary>
    /// With low autonomy a person takes only choices that answer a pressing need (or their work).
    /// False means stay put and think again in a few minutes.
    /// </summary>
    public static bool Allows(World world, Agent agent, Intent intent)
    {
        if (world.LifeOff) return true;
        var level = LevelOf(agent);
        // (With a little one, in a house nobody plays: that, and what they need themselves to be able to.)
        if (level == "off" && (!Care.Unasked(world, agent) || intent.Type is not ("care" or "eat" or "sleep" or "wash"))) return false;
        if (level == "full") return true;
        var motives = Needs.MotiveLevelsOf(agent);
        var night = Time.IsNight(world.Clock.Minute);
        return intent.Type switch
        {
            "eat" => agent.Needs.Hunger < 40,
            "sleep" => agent.Needs.Energy < 30 || (night && agent.Needs.Energy < 65),
            "wash" => motives.Hygiene < 30,
            "comfort" => motives.Comfort < 25,
            "fun" => motives.Fun < 20,
            "seek" or "social" or "visit" => agent.Needs.Social < 22,
            "job" or "care" => true,
            _ => false,
        };
    }

    // ---- why

    static string TraitWhy(string type) => type switch
    {
        "work" => "Diligent",
        "fun" => "Playful",
        "wash" => "Neat",
        "social" or "seek" => "Sociable",
        "sleep" => "Night owl",
        _ => "Their nature",
    };

    static string NeedWhy(World world, Agent agent, Intent intent)
    {
        var motives = Needs.MotiveLevelsOf(agent);
        string Level(double v, string strong, string mild) => v < 30 ? strong : mild;
        return intent.Type switch
        {
            "eat" => Level(agent.Needs.Hunger, "Starving", "Hungry"),
            "sleep" => Level(agent.Needs.Energy, "Exhausted", "Tired"),
            "work" => Level(agent.Needs.Purpose, "Restless", "Wants to get things done"),
            "fun" => Level(motives.Fun, "Bored stiff", "Bored"),
            "wash" => Level(motives.Hygiene, "Feels grubby", "Wants to freshen up"),
            "comfort" => "Wants comfort",
            "seek" => agent.Needs.Social < 30 ? "Lonely" : "Fancies a chat",
            "social" => agent.Needs.Social < 30 ? "Lonely" : "Wants company",
            "visit" => "Wants to visit",
            "event" => Happenings.EventById(world, intent.EventId)?.Title ?? "Something on in town",
            "job" => "Time for work",
            "study" => "Studying",
            "care" => "The little one needs someone",
            "tend" => "Minding the shop",
            "wander" => "Nothing pressing",
            _ => "Needs it",
        };
    }

    /// <summary>"Eat", "Talk to Jonah": what was chosen, said short.</summary>
    public static string What(World world, Intent intent)
    {
        if (intent.OfferId?.StartsWith("trait:", StringComparison.Ordinal) == true &&
            Disposition.All.FirstOrDefault(d => d.Id == intent.OfferId[6..]) is { } activity) return activity.Activity;
        if (intent.OfferId == Actions.WAIT_FOR_KITCHEN) return "Wait for the kitchen";
        if (intent.OfferId == Club.GO_ID) return "Go to the Bellows";
        if (intent.OfferId == Club.WAIT_ID) return Club.WAIT;
        if (intent.OfferId == Actions.WAIT_FOR_SHOWER) return Actions.WAIT_FOR_SHOWER;
        var obj = intent.ObjectId != null ? world.Objects.FirstOrDefault((o) => o.Id == intent.ObjectId) : null;
        return intent.Type switch
        {
            "eat" => obj != null ? $"Eat · {obj.Label}" : "Eat",
            "sleep" => intent.OfferId == "nap" ? "Nap" : "Sleep",
            "work" => obj != null ? $"Work · {obj.Label}" : "Work",
            "fun" => obj != null ? $"Have fun · {obj.Label}" : "Have fun",
            "wash" => "Wash",
            "comfort" => obj != null ? $"Rest · {obj.Label}" : "Rest",
            "seek" => $"Talk to {Life.NameOf(world, intent.PartnerId)}",
            "social" => "Find company",
            "visit" => $"Visit {Households.HouseholdById(world, intent.HostHouseholdId ?? "")?.Name ?? "a neighbor"}",
            "event" => "Go out",
            "job" => "Go to work",
            "care" => Care.LabelOf(intent.OfferId ?? ""),
            "wander" => "Wander",
            "study" => "Study",
            "tend" => obj != null ? $"Tend · {obj.Label}" : "Tend the garden",
            _ => (intent.Type.Length > 0 ? char.ToUpperInvariant(intent.Type[0]) + intent.Type[1..].Replace('_', ' ') : "Something") + (obj != null ? $" · {obj.Label}" : ""),
        };
    }

    /// <summary>
    /// The top two reasons for a choice, from the parts its score was made of (<see cref="Decisions"/>):
    /// the need, the person's nature, their mood, a want or a memory, the time of day, distance and repeats.
    /// </summary>
    public static string Explain(World world, Agent agent, Intent intent, double need, double trait, double emotion, double goal, double life, double other)
    {
        var piece = intent.ObjectId == null ? null : world.Objects.FirstOrDefault(o => o.Id == intent.ObjectId);
        if (Club.WhyOf(world, agent, intent, piece) is { } club) return club;
        var person = intent.PartnerId == null ? null : world.Agents.FirstOrDefault(p => p.Id == intent.PartnerId);
        if (person != null && Life.BondOf(world, agent.Id, person.Id)?.Partnership is { } history)
        {
            if (history.Hurt != null)
                return agent.Memory.LastOrDefault(m => m.Id == history.ReasonId || m.Kind == "rift" && m.About == person.Id)?.Text
                    ?? $"Time to talk after taking space from {Life.First(person)}";
            if (history.Admirer != null && history.Approached == agent.Id)
                return $"Wants to be honest about {Life.NameOf(world, history.Admirer)}'s feelings";
        }
        var influences = Disposition.Of(agent).Where(d => d.Preference(world, agent, intent, piece, person) > 0).ToList();
        var named = new List<string>();
        if (influences.Count > 0) named.Add(string.Join(", ", influences.Select(d => d.Name)));
        if (intent.OfferId?.StartsWith("trait:", StringComparison.Ordinal) == true && influences.Count > 0)
            return $"{influences[0].Name} · {influences[0].Motive}";
        var memory = intent.Type == "seek" && intent.PartnerId is { } partner
            ? SocialStories.Reason(agent, partner) ?? agent.Memory.Where(m => m.About == partner && m.Slant > 0 && !Secrets.Is(m))
                .OrderByDescending(m => m.Weight * m.Slant).FirstOrDefault() : null;
        if (intent.Type == "event" && Happenings.EventById(world, intent.EventId) is { Kind: "plan_date" or "wedding" } meeting)
            named.Add($"Invited: {meeting.Title}");
        if (memory != null) named.Add(memory.Text);
        var parts = new List<WhyPart>
        {
            new(intent.OfferId?.StartsWith("trait:", StringComparison.Ordinal) == true ? What(world, intent) : NeedWhy(world, agent, intent), need),
            new(TraitWhy(intent.Type), named.Count == 0 ? trait : 0),
            new($"Feeling {agent.Emotion?.Name ?? "content"}", emotion),
            new("A goal", goal),
            new(LifeWhy(agent, intent), life),
            new("Time of day", other),
        };
        var top = parts.Where((p) => p.Points > 0.5).OrderByDescending((p) => p.Points).Take(2).Select((p) => p.Label).ToList();
        if (top.Count == 0) top.Add(NeedWhy(world, agent, intent));
        return string.Join(" · ", named.Concat(top.Take(Math.Max(0, 2 - named.Count))).Distinct());
    }

    static string LifeWhy(Agent agent, Intent intent)
    {
        var want = agent.Life?.Wants.FirstOrDefault((w) => intent.Type == "seek" && w.Target == intent.PartnerId || w.Kind == intent.Type);
        if (want != null) return $"Wants: {want.Label}";
        return intent.Type == "seek" ? "Fond memories" : "Wants it";
    }

    /// <summary>Store the why of a choice for the HUD (life worlds only).</summary>
    public static void Note(World world, Agent agent, Intent intent, string why)
    {
        if (agent.Life == null || world.LifeOff) return;
        agent.Life.Why = why;
        agent.Life.WhyWhat = What(world, intent);
    }

    // ---- interruptions

    /// <summary>
    /// Once a sim minute: an urgent need or a strong feeling breaks into what a resident is doing. A polite
    /// person in a conversation finishes the line first (they leave at the next beat); others go at once.
    /// The player's person is not overruled; they get a notice instead, once.
    /// </summary>
    public static void Interrupts(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null) continue;
            var urge = Urgent(agent);
            var talk = Channels.LiveTalk(agent);
            var group = SocialModel.GroupOf(world, agent.Id);
            var feeling = agent.Life.Feeling;
            var stormy = feeling != null && feeling.Strength >= 0.8 && feeling.Name is "angry" or "sad" && group != null && group.Tone is not ("fight" or "confide" or "apology");
            if (agent.Role == "player")
            {
                // The player decides; a notice says so once (Leaving keeps which need was told).
                if (urge != null && agent.Life.Leaving != urge)
                {
                    agent.Life.Leaving = urge;
                    Actions.Notify(world, $"{Life.First(agent)} is {urge.ToLowerInvariant()}");
                }
                else if (urge == null && agent.Life.Leaving != null) agent.Life.Leaving = null;
                continue;
            }
            if (urge == null && agent.Life.Urged != null) agent.Life.Urged = null;
            if (urge == null && !stormy) continue;
            if (!Acts(agent) || !Consent.Yields(agent, Consent.Breaks.Need)) continue;
            // Someone who went to bed before the shared kitchen was free
            // can wake for food once rested. Finish the get-up normally.
            if (urge == "Starving" && Rhythm.On(world) && agent.Needs.Energy >= 80 &&
                agent.Action is { Verb: "sleep", UntilRested: false, Type: "use" or "linger" } sleep)
            {
                if (Decisions.FoodAvailable(world, agent)) sleep.Remaining = 0;
                continue;
            }
            var reason = urge ?? (feeling!.Name == "angry" ? "Too angry to talk" : "Needs to be alone");
            if (talk != null || group != null)
            {
                if (urge != null && talk?.Stage is "touch" or "greeting")
                {
                    Chatter.Leave(world, agent);
                    var next = agent.Action?.Next;
                    if (next != null && next.Verb != (urge == "Starving" ? "eat" : "sleep") &&
                        next.Clip != "cook" && !Commute.WorkTrip(agent.Action))
                        Actions.StopAction(world, agent);
                    continue;
                }
                // A dissolved group has no next beat to release a polite speaker.
                if (agent.Life.Leaving != null && group != null) continue;
                if (Polite(agent) && group?.Chat != null)
                {
                    agent.Life.Leaving = reason;
                    continue;
                }
                // Cut off whoever was speaking.
                if (group?.Chat is { } chat && chat.SpeakerId.Length > 0 && chat.SpeakerId != agent.Id && Life.Now(world) - chat.At < Chatter.BEAT_MINUTES)
                {
                    var speaker = world.Agents.FirstOrDefault((a) => a.Id == chat.SpeakerId);
                    if (speaker != null) Life.AddMoodlet(world, speaker, $"cut-{agent.Id}", $"{Life.First(agent)} cut me off", -2, "tense", 90);
                }
                Chatter.Leave(world, agent);
                continue;
            }
            if (urge == null) continue;
            var running = Channels.RunningActivities(agent);
            if (running.Count == 0) continue;
            if (running.Any((a) => !Breakable(a, urge))) continue;
            // Once for each time it comes on. What they take up after that was the best to be had (no food in, and the
            // café shut), and stopping that every minute would leave them doing nothing at all.
            if (agent.Life.Urged == urge) continue;
            agent.Life.Urged = urge;
            Actions.StopAction(world, agent);
            agent.ThinkAt = Life.Now(world);
        }
    }

    /// <summary>Finishes the sentence before going: the sociable and the diligent.</summary>
    public static bool Polite(Agent agent) =>
        Needs.TraitAxis(agent.Traits.Sociability, 0.5) >= 0.5 || Needs.TraitAxis(agent.Traits.Diligence, 0.5) >= 0.6;

    /// <summary>"Starving", "Exhausted", or null when nothing is urgent.</summary>
    public static string? Urgent(Agent agent)
    {
        if (agent.Needs.Hunger < 10) return "Starving";
        if (agent.Needs.Energy < 6) return "Exhausted";
        return null;
    }

    /// <summary>
    /// Whether an urgent need may stop this activity: only a use in progress (a trip may well be the way to
    /// the bed or the food, upstairs or across the lane), and not sleep, eating or cooking, or one already
    /// ending.
    /// </summary>
    static bool Breakable(Action action, string urge)
    {
        if (action.Type != "use") return false;
        if (action.Stage == "exit") return false;
        if (action.Verb is "sleep" or "eat") return false;
        if (action.Clip is "cook" or "snack" or "dish" or "eat" or "nap") return false;
        return true;
    }
}
