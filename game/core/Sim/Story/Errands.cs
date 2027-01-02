using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Building;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>Something a story has somebody go and do: who has to be there, where, how long it takes, and what they carry. It is done when it has been done, and not before.</summary>
public sealed class StoryErrand : JsObject
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    /// <summary>Which of the situation's errands (<see cref="Situation.Errands"/>).</summary>
    public string Key { get; set; } = "";
    public string Me { get; set; } = "";
    public string? Other { get; set; }
    public string? Third { get; set; }
    public string? What { get; set; }
    public string? Ref { get; set; }
    /// <summary>When the situation came up, and when this began.</summary>
    public double Since { get; set; }
    public List<string> Who { get; set; } = new();
    /// <summary>"person:id", "home:house", "door:house", "piece:object", "event:id" or "spot".</summary>
    public string At { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    /// <summary>What they say they are doing: "Taking a loaf to Nia".</summary>
    public string Label { get; set; } = "";
    /// <summary>"talk" (with its <see cref="Tone"/>), "work" (hands on the piece), "bed" (asleep in it) or "stay".</summary>
    public string Act { get; set; } = "talk";
    public string Tone { get; set; } = "chat";
    public double Minutes { get; set; }
    public double From { get; set; }
    public double Until { get; set; }
    /// <summary>The minute everybody was there.</summary>
    public double? Met { get; set; }
    public bool? Carry { get; set; }
    /// <summary>Not to be done this minute (whoever it is to is at work, or asleep): they get on with their day until it can be.</summary>
    public bool? Later { get; set; }
    /// <summary>Whoever it is to has seen them coming, and waits.</summary>
    public bool? Seen { get; set; }
    /// <summary>Minutes some of them have stood there waiting for one who is asleep or at work.</summary>
    public double? Waited { get; set; }
    /// <summary>The player's own person has been sent once.</summary>
    public double? Sent { get; set; }
    /// <summary>When the player last had one of them at something else (optional: older saves have none).</summary>
    public double? Held { get; set; }
    /// <summary>The player has answered that they go (optional: older saves do not say).</summary>
    public bool? Asked { get; set; }
    /// <summary>Marks paid for what they carry, and the household that paid (<see cref="StoryAnswer.Price"/>). Gone once it is given, or taken back.</summary>
    public double? Paid { get; set; }
    public string? PaidBy { get; set; }
}

/// <summary>Where and when an errand is, as a situation asks for it.</summary>
public sealed record Going(string At, string Label, double Minutes, params Agent[] Who)
{
    public string Act { get; init; } = "talk";
    public string Tone { get; init; } = "chat";
    /// <summary>Absolute sim minutes; null: now, and for the next four hours.</summary>
    public double? From { get; init; }
    public double? Until { get; init; }
    public bool Carry { get; init; }
    public Spot? Spot { get; init; }
}

/// <summary>
/// What a situation does in the world: <c>Go</c> says where (null: it cannot be done as things are), <c>Then</c> what it
/// comes to once they have been there together, <c>Missed</c> what is said when it did not happen.
/// </summary>
public sealed record StoryDoing(string Key, Func<StoryView, Going?> Go, Func<StoryView, Told> Then, Func<StoryView, string> Missed)
{
    /// <summary>What has to be so all the while for there to be anything to do (the first errand of an answer also needs what the situation came of, until they are there), and what is said when it is not.</summary>
    public Func<StoryView, bool>? While { get; init; }
    public Func<StoryView, string>? Moot { get; init; }
    /// <summary>Gone to all the same when what it came of has eased (a call on somebody lonely who has had company since is still a call).</summary>
    public bool Anyway { get; init; }
    /// <summary>The hours it can be done in, where it cannot be done at any.</summary>
    public Func<StoryView, bool>? Open { get; init; }
}

/// <summary>
/// What came of being there. To have met is one thing, to have done it another, and what follows a third: a loan that was
/// not paid out, for want of the marks, is a visit, and no debt. A plain sentence is something done that has its results.
/// </summary>
/// <param name="Done">It came off.</param>
/// <param name="Follows">What was to come of it comes.</param>
/// <param name="Well">How it went, for whoever tells what came of it (<see cref="StoryView.Well"/>): as it was then, whatever has happened since.</param>
/// <param name="Ref">The very thing that came of it (an evening put on the calendar), for whoever tells what came of that.</param>
/// <param name="As">What comes of it is another answer's (one nobody is offered).</param>
public readonly record struct Told(string Line, bool Done = true, bool Follows = true, bool? Well = null, string? As = null, string? Ref = null)
{
    public static implicit operator Told(string line) => new(line);
}

/// <summary>
/// The errands of the lane's stories. Each sim minute whoever is wanted somewhere walks there, unless they are asleep, at
/// work, starving or at school; when all of them are there they do it, for as long as it takes, and only then has it
/// happened. Those who are not left to the game's own ways are sent once and may be called off by the player, and what was
/// not done is said not to have been.
/// </summary>
public static class Errands
{
    const double NEAR = 1.7, ROOM = 3.2, PATIENCE = 45;
    /// <summary>Minutes the player's person is left where they were sent before an errand takes them on.</summary>
    const double GRACE = 10;

    static IEnumerable<StoryErrand> All(World world) => world.Life?.Story?.Errands ?? Enumerable.Empty<StoryErrand>();

    static bool Sleeping(Agent agent) => SocialModel.PostureOf(agent) == "sleep";

    /// <summary>What comes before anybody's errand.</summary>
    static bool Kept(World world, Agent agent)
    {
        // (The played one walks slowly for how fast the day goes, and eats before setting out.)
        // (A cell, a hearing, or what a dark plan has them do: two things never pull at the same person.)
        if (Plots.Holds(world, agent)) return true;
        if (Sleeping(agent) || agent.Needs.Hunger < Meal(agent) || agent.Needs.Energy < 7 || Hunger.Eating(world, agent) || Hunger.Calls(world, agent)) return true;
        if (Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board" or "arrive" || action.Clip is "toilet" or "bathe" or "wash" || Care.LABELS.Contains(action.Label ?? action.Next?.Label ?? ""))) return true;
        return Upbringing.InClass(world, agent) != null || SocialStories.Appointment(world, agent) != null || Director.Engaged(world, agent);
    }

    /// <summary>Not to be had for hours, or till the player lets them do as they like again.</summary>
    static bool Away(World world, Agent agent) => Sleeping(agent) || agent.Role != "player" && !Autonomy.Acts(agent) || Upbringing.InClass(world, agent) != null || Channels.RunningActivities(agent).Any((action) => action.Type is "shift" or "ride" || action.Next?.Type is "shift" or "board");

    /// <summary>
    /// At something the player told them to do, or being walked about by hand, or with more of it to come: that is done first, whatever
    /// they have promised, and an errand waits for it or lapses.
    /// </summary>
    static bool Ordered(World world, StoryErrand errand, Agent agent)
    {
        if (Consent.Told(agent)) return true;
        if (agent.Role != "player" || Autonomy.PlayingSelf(agent)) return false;
        if (agent.Queue is { Count: > 0 } || world.Control is { } input && Math.Abs(input.WishX) + Math.Abs(input.WishZ) > 0.2) return true;
        return Channels.RunningActivities(agent).Any((action) => (action.Label ?? action.Next?.Label) != errand.Label && action.Next?.Label != errand.Label);
    }

    static double Meal(Agent agent) => agent.Role == "player" && Autonomy.Acts(agent) ? 28 : Hunger.STARVING;

    /// <summary>They are on one, or in the middle of one: nothing else is chosen meanwhile.</summary>
    public static bool Holds(World world, Agent agent)
    {
        if (world.Life?.Story?.Errands is not { Count: > 0 } list) return false;
        var now = Life.Now(world);
        foreach (var errand in list)
            if (now >= errand.From && errand.Later != true && (errand.Who.Contains(agent.Id) || (errand.Met != null || errand.Seen == true) && errand.At == "person:" + agent.Id)) return !Kept(world, agent);
        return false;
    }

    /// <summary>On the way to one, or at it: what the player has them do next comes first.</summary>
    internal static bool At(World world, Agent agent)
    {
        foreach (var errand in All(world)) if (errand.Who.Contains(agent.Id) && Channels.RunningActivities(agent).Any((action) => (action.Label ?? action.Next?.Label) == errand.Label)) return true;
        return false;
    }

    /// <summary>What somebody is about now, for whoever asks why: "Taking a loaf to Nia".</summary>
    public static string? Of(World world, string id) => All(world).FirstOrDefault((errand) => Life.Now(world) >= errand.From && errand.Who.Contains(id))?.Label;

    /// <summary>Set one going. False when it cannot be as things are.</summary>
    internal static bool Begin(StoryView view, string key, double paid = 0, bool asked = false)
    {
        if (view.Def.Doing(key) is not { } doing || doing.Go(view) is not { } going) return false;
        var now = Life.Now(view.World);
        var from = going.From ?? now;
        var errand = new StoryErrand
        {
            Id = view.Id, Kind = view.Def.Id, Key = key, Me = view.Me.Id, Other = view.Other?.Id, Third = view.Third?.Id, What = view.What, Ref = view.Ref, Since = view.Since,
            Who = going.Who.Select((agent) => agent.Id).Distinct().ToList(), At = going.At, Label = going.Label, Act = going.Act, Tone = going.Tone, Minutes = going.Minutes,
            // (After a person, until they are to be had: today, or tomorrow.)
            From = from, Until = going.Until ?? from + (going.At.StartsWith("person:", StringComparison.Ordinal) ? 1900 : 600), Carry = going.Carry ? true : null,
        };
        if (asked || LifeGoals.Played(view.World, view.Me)) errand.Asked = true;
        if (paid > 0) (errand.Paid, errand.PaidBy) = (paid, view.Me.HouseholdId);
        if (going.Spot is { } spot) (errand.X, errand.Z) = (spot.X, spot.Z);
        Director.StateOf(view.World).Errands.Add(errand);
        return true;
    }

    /// <summary>Each life minute.</summary>
    public static void Tick(World world, StoryState state)
    {
        if (state.Errands.Count == 0) return;
        var now = Life.Now(world);
        // One errand at a time each, the one begun first: called to two places at once, somebody stood between them till dark.
        var taken = new HashSet<string>();
        foreach (var errand in state.Errands.Count == 1 ? new List<StoryErrand>(state.Errands) : state.Errands.OrderBy((item) => item.Met == null).ToList())
        {
            // (Nobody knows yet why one of them is not to be had: the others get on with their day.)
            if (Director.Unfound(world, errand.Me, errand.Other, errand.Third)) { errand.Later = true; continue; }
            if (Director.See(world, errand) is not { } view || view.Def.Doing(errand.Key) is not { } doing)
            {
                Settle(world, errand);
                state.Errands.Remove(errand);
                continue;
            }
            // (Mended by somebody else, say, or paid, or made up meanwhile: there is nothing left to go for, and it is said why.)
            if (doing.While?.Invoke(view) == false || now >= errand.From && errand.Met == null && !doing.Anyway && view.Def.Answers.Any((answer) => answer.Goes == errand.Key) && (view.Other != null || Situations.Complete(errand.Kind, null, null)) && !view.Def.Still(view))
            {
                End(state, errand, view, new Told((doing.Moot ?? view.Def.Past)(view), false, false));
                continue;
            }
            if (now < errand.From) continue;
            var people = errand.Who.Select((id) => Director.Find(world, id)).Where((agent) => agent != null).Select((agent) => agent!).ToList();
            var place = Place(world, errand);
            if (errand.Met is not { } met)
            {
                if (now > errand.Until || people.Count < errand.Who.Count) { End(state, errand, view, new Told(doing.Missed(view), false, false)); continue; }
                errand.Later = place == null || doing.Open?.Invoke(view) == false || Host(world, errand) is { } busy && !errand.Who.Contains(busy.Id) && Kept(world, busy) ? true : null;
                if (people.Any((agent) => taken.Contains(agent.Id)) || Host(world, errand) is { } wanted && taken.Contains(wanted.Id)) errand.Later = true;
                if (errand.Later == true || place is not { } to) continue;
                if (errand.Act == "bed" && people.All((agent) => Sleeping(agent) && Commute.AtHome(agent))) { errand.Met = now; continue; }
                var there = people.Where((agent) => There(errand, agent, to)).ToList();
                // (One of them asleep, or at work: the others wait a while, and no longer. Once somebody waited up all night.)
                if (people.Any((agent) => Away(world, agent)))
                {
                    if (errand.Waited > PATIENCE) { errand.Later = true; continue; }
                    if (there.Count > 0) errand.Waited = (errand.Waited ?? 0) + 1;
                }
                // (Nobody's to send: they get on with their day, and what cannot be is said when its time is up.)
                if (people.Any((agent) => !Consent.Told(agent) && !Consent.Moves(world, errand.Me, agent, errand.Asked == true))) { errand.Later = true; continue; }
                // (The player has them at something: that comes first. They go when it is done and they have stood a while.)
                var held = false;
                foreach (var agent in Host(world, errand) is { } called ? people.Append(called).Distinct() : people)
                    if (Ordered(world, errand, agent)) held = true;
                if (held) errand.Held = now;
                if (errand.Held is { } since && now - since < GRACE) { errand.Later = true; continue; }
                Take(errand);
                if (there.Count == people.Count)
                {
                    errand.Met = now;
                    Together(world, errand, people);
                    continue;
                }
                // (Hungry on the way, or promised elsewhere by now: that first. Whoever is steered is the player's to turn round.)
                foreach (var agent in people)
                    if (Autonomy.PlayingSelf(agent) && agent.Action?.Next?.Label == errand.Label && Kept(world, agent)) { Actions.CancelAction(world, agent); agent.ThinkAt = now; }
                Wait(world, errand, people, to);
                foreach (var agent in people) if (!there.Contains(agent)) Send(world, errand, agent, to, people.IndexOf(agent), now);
                continue;
            }
            Take(errand);
            // (Called away before half of it was done, it was not done.)
            var left = place is { } at && people.Any((agent) => Math.Abs(agent.X - at.X) + Math.Abs(agent.Z - at.Z) > 9) || errand.Act == "bed" && now > met + 12 && !people.All(Sleeping);
            // (Up because they had slept enough is not up too soon.)
            var enough = errand.Act == "bed" && people.All((agent) => agent.Needs.Energy >= 85);
            if (left && !enough && now - met < errand.Minutes / 2) End(state, errand, view, new Told(doing.Missed(view), false, false));
            else if (left || now - met >= errand.Minutes) End(state, errand, view, doing.Then(view));
        }

        void Take(StoryErrand errand)
        {
            taken.UnionWith(errand.Who);
            if (Host(world, errand) is { } host) taken.Add(host.Id);
        }
    }

    /// <summary>However an errand ends without what was bought for it being given (nobody to give it to, no time left, a save with a hole in it): it goes back to the shop, once. What to say of that, or nothing.</summary>
    internal static string Settle(World world, StoryErrand errand)
    {
        var (marks, by) = (errand.Paid ?? 0, errand.PaidBy);
        (errand.Paid, errand.PaidBy) = (null, null);
        return Return(world, by ?? Director.Find(world, errand.Me)?.HouseholdId, marks);
    }

    internal static string Return(World world, string? householdId, double marks)
    {
        if (!(marks > 0) || !double.IsFinite(marks) || world.Economy?.Households.FirstOrDefault((home) => home.Id == householdId) is not { } home) return "";
        var paid = home with { Marks = home.Marks + marks, Envelopes = Money.AddEnvelopes(home.Envelopes, Money.Allocate(marks, home.BudgetShares)) };
        world.Economy = world.Economy with { Households = world.Economy.Households.Select((one) => one.Id == home.Id ? paid : one).ToList() };
        Link.MirrorPurse(world);
        return $". What was bought went back to the shop, for {marks.Written()} marks";
    }

    static void End(StoryState state, StoryErrand errand, StoryView view, Told told)
    {
        // (Given is given; anything else is paid back.)
        if (told.Done) (errand.Paid, errand.PaidBy) = (null, null);
        if (Drop(view.World, state, errand) is { Length: > 0 } back) told = told with { Line = told.Line + back };
        Director.Done(view, errand.Key, told);
    }

    /// <summary>It is off: what was bought goes back, and whoever is on their way about it turns round. What to say of the marks, or nothing.</summary>
    internal static string Drop(World world, StoryState state, StoryErrand errand)
    {
        state.Errands.Remove(errand);
        var back = Settle(world, errand);
        foreach (var id in errand.Who)
            if (Director.Find(world, id) is { Life: { } life } agent)
            {
                if (errand.Carry == true && life.Carry == "groceries") (life.Carry, life.CarryUntil) = (null, null);
                // (What the player has told them to do next is still to be done.)
                if (Channels.RunningActivities(agent).Any((action) => action.Label == errand.Label)) Consent.Ended(world, agent);
            }
        return back;
    }

    static Agent? Host(World world, StoryErrand errand) => errand.At.StartsWith("person:", StringComparison.Ordinal) ? Director.Find(world, errand.At[7..]) : null;

    static bool There(StoryErrand errand, Agent agent, (double X, double Z, double Story) to) =>
        (agent.Story ?? 0) == to.Story && agent.Action?.Type is not ("go" or "ride" or "shift") && JsMath.Hypot(agent.X - to.X, agent.Z - to.Z) <= (errand.At.StartsWith("home:", StringComparison.Ordinal) || errand.At.StartsWith("event:", StringComparison.Ordinal) ? ROOM : NEAR);

    /// <summary>Where it is now: a person is where they are. Null while there is no going there (they are at work, or on the ferry).</summary>
    static (double X, double Z, double Story)? Place(World world, StoryErrand errand)
    {
        var rest = errand.At.Contains(':') ? errand.At[(errand.At.IndexOf(':') + 1)..] : "";
        switch (errand.At.Split(':')[0])
        {
            case "person":
                if (Director.Find(world, rest) is not { } other || Channels.RunningActivities(other).Any((action) => action.Type is "shift" or "ride") || Upbringing.InClass(world, other) != null) return null;
                return (other.X, other.Z, other.Story ?? 0);
            case "home":
                return Occupy.WalkField().Entries.TryGetValue(rest, out var door) ? (door.Inside.X, door.Inside.Z, 0) : Happenings.Room(rest) is { } room ? (room.X, room.Z, 0) : null;
            case "door":
                return Households.DoorStep(rest) is { } step ? (step.X, step.Z, 0) : null;
            case "piece":
                return world.Objects.FirstOrDefault((obj) => obj.Id == rest) is { } piece ? (piece.UseX, piece.UseZ, piece.Story ?? 0) : null;
            case "event":
                return Happenings.EventById(world, rest) is { State: not "off" } item ? (item.X, item.Z, 0) : null;
            default:
                return (errand.X, errand.Z, 0);
        }
    }

    /// <summary>Somebody making straight for them, a few steps off: they stop for it, unless they are at something that is not left.</summary>
    static void Wait(World world, StoryErrand errand, List<Agent> people, (double X, double Z, double Story) to)
    {
        if (Host(world, errand) is not { } host || people.Contains(host)) return;
        var near = people.Any((agent) => (agent.Story ?? 0) == to.Story && agent.Action?.Next?.Label == errand.Label && JsMath.Hypot(agent.X - to.X, agent.Z - to.Z) < 9);
        errand.Seen = near ? true : null;
        if (!near || Autonomy.LevelOf(host) == "off" || Consent.Told(host) || host.Role == "player" && !Autonomy.PlayingSelf(host)) return;
        if (host.Action?.Type == "go" && host.Action.Next?.Type is "idle" or "use" or "talk") { Actions.CancelAction(world, host); host.ThinkAt = Life.Now(world) + 2; }
    }

    static void Send(World world, StoryErrand errand, Agent agent, (double X, double Z, double Story) to, int at, double now)
    {
        if (Kept(world, agent)) return;
        // The player's person goes when told, and again only once they have nothing else on: the player may have changed their mind.
        var steered = agent.Role == "player" && !Autonomy.PlayingSelf(agent);
        if (steered && (Ordered(world, errand, agent) || errand.Sent is { } sent && now - sent < GRACE)) return;
        var alone = errand.Who.Count == 1;
        // Beside a person, or round the middle of a room, each a little to their own side.
        var person = errand.At.StartsWith("person:", StringComparison.Ordinal);
        var turn = person ? Math.Atan2(agent.X - to.X, agent.Z - to.Z) : at * 2.1;
        var far = person ? 0.95 : alone ? 0 : 0.75;
        var spot = Clear(to.X + Math.Sin(turn) * far, to.Z + Math.Cos(turn) * far, to.Story) ?? Clear(to.X, to.Z, to.Story) ?? new Spot(to.X, to.Z);
        if (agent.Action is { Type: "go", Next.Type: "idle" } going && going.Next.Label == errand.Label && going.Waypoints is { Count: > 0 } way)
        {
            if (JsMath.Hypot(way[^1].X - spot.X, way[^1].Z - spot.Z) < 1.2) return;
            // A moving host changed the destination. Measure progress from the new route
            // while still counting time spent stuck in the same spot.
            if (person && agent.Life?.Walk is { } watch && watch.Key == errand.Label)
                watch.Key = "";
        }
        // They are expected: nobody is left on the step.
        if (Layout.InsideClosedHouse(to.X, to.Z)?.Id is { } house && world.Households.FirstOrDefault((home) => home.HomeChunkId == house) is { } host && host.Id != agent.HouseholdId && !Households.IsGuest(world, agent.Id, host.Id))
        {
            Households.LeaveGuest(world, agent.Id);
            world.Visits.Add(new Visit { GuestId = agent.Id, HostHouseholdId = host.Id, Since = now });
        }
        Actions.SendAbout(world, agent, spot.X, spot.Z, to.Story, errand.Label);
        errand.Sent = now;
        if (errand.Carry == true && agent.Life is { } life) (life.Carry, life.CarryUntil) = ("groceries", errand.Until + errand.Minutes);
    }

    static Spot? Clear(double x, double z, double story)
    {
        for (var ring = 0; ring < 5; ring++)
            for (var step = 0; step < (ring == 0 ? 1 : 8); step++)
            {
                var (px, pz) = (x + Math.Cos(step * Math.PI / 4) * ring * 0.3, z + Math.Sin(step * Math.PI / 4) * ring * 0.3);
                if (!Grid.BodyBlocked(px, pz, Grid.BODY_RADIUS, story)) return new Spot(px, pz);
            }
        return null;
    }

    static void Together(World world, StoryErrand errand, List<Agent> people)
    {
        var all = Host(world, errand) is { } host && !people.Contains(host) ? people.Append(host).ToList() : people;
        if (errand.Act == "talk" && all.Count > 1) Actions.TalkTogether(world, all, errand.Tone, errand.Minutes);
        else if (errand.Act == "bed") Actions.QueueUse(world, people[0], errand.At[6..], "sleep");
        else if (errand.Act == "work" && errand.At.StartsWith("piece:", StringComparison.Ordinal)) Actions.WorkAt(world, people[0], errand.At[6..], errand.Minutes, errand.Label);
    }
}
