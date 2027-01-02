using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One way to go on. <paramref name="Not"/>: why it cannot be done now, or null.</summary>
public sealed record CrimeChoice(string Id, string? To, string Label, string Hint, string? Not = null);

/// <summary>
/// A card of this part, in the shape the stories' cards have (docs/story.md): what it came of, what it is, the ways to answer,
/// and by when. <paramref name="Until"/> is 0 and <paramref name="By"/> empty when it can wait.
/// </summary>
public sealed record CrimeCard(string Id, string Kind, string Title, string Cause, string Text, IReadOnlyList<CrimeChoice> Choices, string Me, string? Other, double Until, string By);

/// <summary>
/// After the deed, for the player's own person: put things straight, say something, tell a friend, answer somebody who saw, go to
/// the police, or go for good. Whatever takes doing is an errand they walk to, and whoever truly sees them there remembers it.
/// </summary>
public static class After
{
    /// <summary>How long somebody who saw waits for an answer (minutes), and the errands there are.</summary>
    const double WAITS = 1440;
    static readonly string[] GOES = { "clean", "burn", "plant", "alarm" };
    internal static bool Goes(string? id) => id != null && Array.IndexOf(GOES, id) >= 0;

    /// <summary>The deed the player's person carries, if it is not over: neither proved against them nor given up on.</summary>
    static List<Case> Owns(World world, Agent me) => world.Life?.Crime?.Cases.FindAll((item) => item.Kind is "killing" or "attempt" && item.Doer == me.Id && !(item.State == "solved" && item.Hearing?.Who == me.Id)) ?? new();

    /// <summary>The one meant by <paramref name="caseId"/>; without it the latest.</summary>
    static Case? Own(World world, Agent me, string? caseId = null) => Owns(world, me).FindLast((item) => caseId == null || item.Id == caseId);

    /// <summary>Whichever of them somebody has come about, the first who came first.</summary>
    static Case? Pressed(World world, Agent me) => Owns(world, me).Where((item) => item.Press != null).MinBy((item) => item.Press!.Until);

    // ---- the cards

    /// <summary>What wants an answer now: somebody saw, and has come to say so. Null when nobody has.</summary>
    public static CrimeCard? Waiting(World world)
    {
        if (Player(world) is not { } me || Pressed(world, me) is not { Press: { } press } item || Crime.Find(world, press.From) is not { } from) return null;
        var name = SocialStories.StoryName(world, from);
        var poor = Life.PurseOf(world, me) < Aftermath.HUSH_PRICE ? "There is not enough in the purse" : null;
        return new($"{item.Id}/press", "press", "Somebody saw", $"{name} was about that night", FormattableString.Invariant($"{name} takes {Life.First(me)} aside. “I know what I saw. It would be easy to forget, for {Aftermath.HUSH_PRICE:0} marks now and then.”"),
            new CrimeChoice[] { new("pay", null, FormattableString.Invariant($"Pay {Aftermath.HUSH_PRICE:0} marks"), "It will not be the last time", poor), new("refuse", null, "Refuse", "They may go to the police with it, or may not dare") },
            me.Id, from.Id, press.Until, $"Without an answer by {Time.FormatClock(press.Until % 1440)}{(Math.Floor(press.Until / 1440) > world.Clock.Day ? " tomorrow" : "")}, it counts as a no");
    }

    /// <summary>What there is to be done about it, at any time. Null when there is nothing on this one's conscience. With more than one it is the latest: <see cref="All"/> has them all.</summary>
    public static CrimeCard? Of(World world, Agent me) => All(world, me).FirstOrDefault();

    /// <summary>One card for each, the latest first. <see cref="CrimeCard.Id"/> begins with the case, which <see cref="Do"/> takes.</summary>
    public static IReadOnlyList<CrimeCard> All(World world, Agent me) => me.Role != "player" || Law.Kept(world, me.Id) ? Array.Empty<CrimeCard>() : Enumerable.Reverse(Owns(world, me)).Select((item) => CardOf(world, me, item)).ToList();

    static CrimeCard CardOf(World world, Agent me, Case item)
    {
        var victim = Family.NameOf(world, item.Victim);
        var list = new List<CrimeChoice>();
        void Add(string id, string label, string hint, string? to = null) => list.Add(new(id, to, label, hint, May(world, me, item, id, to)));
        if (world.Life!.Crime!.Bodies.Exists((body) => body.CaseId == item.Id)) Add("alarm", $"Go there and “find” {victim}", "Somebody has to. The police will ask what you were doing there");
        Add("clean", "Go back and put things straight", "Whoever sees you there will remember it. Nobody can say what you have missed");
        Add("burn", "Go through your own things", "At home, where nobody looks over your shoulder");
        foreach (var rival in Rivals(world, me, item).Take(3)) Add("plant", $"Leave something of {Life.First(rival)}'s there", "They had their own quarrel. If it is believed, they pay for it", rival.Id);
        foreach (var friend in Friends(world, me).Take(3)) Add("tell", $"Tell {Life.First(friend)}", "It is a weight off. What they do with it is up to them", friend.Id);
        Add("confess", "Go to the police", "It ends there, and it counts for you");
        Add("flee", "Leave the lane tonight", "For good. Everybody will know why, and you go on as somebody else");
        var state = item.State switch { "hidden" => "Nobody knows yet", "cold" => "The police have no way forward", "charged" => $"{Family.NameOf(world, item.Hearing?.Who)} is to answer for it", "solved" => $"{Family.NameOf(world, item.Hearing?.Who)} sits for it", _ => "The police are looking" };
        return new($"{item.Id}/after", "after", item.Kind == "killing" ? $"What you did to {victim}" : $"That night with {victim}", state, Weighs(item.Guilt), list, me.Id, item.Victim, 0, "");
    }

    static string Weighs(double? guilt) => guilt switch { null => "It does not keep you awake", >= 60 => "You see it whenever you close your eyes", >= 30 => "It comes back when it is quiet", _ => "There are hours now when you do not think of it" };

    static Agent? Player(World world) => world.Agents.Find((agent) => agent.Role == "player");

    /// <summary>Others who had something against the victim, and whose door this one has been through: how else would one have a thing of theirs?</summary>
    static IEnumerable<Agent> Rivals(World world, Agent me, Case item) => item.Victim == null ? Enumerable.Empty<Agent>() : world.Agents
        .Where((other) => other.Id != me.Id && other.Id != item.Victim && Grown.Is(other) && Been(me, other) && (item.Rows?.Contains(other.Id) == true || Life.FeudOf(world, other.Id, item.Victim) != ""))
        .OrderBy((other) => other.Id, StringComparer.Ordinal);

    static bool Been(Agent me, Agent other) => me.HouseholdId == other.HouseholdId || me.Memory.Exists((memory) => memory.About == other.Id && memory.Heard == null && memory.Kind is "visited" or "hosted" or "meal");

    static IEnumerable<Agent> Friends(World world, Agent me) => world.Agents.Where((other) => other.Id != me.Id && Grown.Is(other) && Family.Fondness(world, other, me.Id) >= 45)
        .OrderByDescending((other) => Family.Fondness(world, other, me.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal);

    /// <summary>May this be done now? The reason why not, or null.</summary>
    static string? May(World world, Agent me, Case item, string id, string? to)
    {
        if (item.Errand != null) return "One thing at a time";
        switch (id)
        {
            case "alarm": return null;
            case "clean": return Did(item, "clean") >= 2 ? "There is nothing more you can see" : null;
            case "burn": return Did(item, "burn") >= 1 ? "It is done" : null;
            case "plant": return Did(item, "plant") >= 1 ? "Once is as much as anybody would believe" : Crime.Find(world, to) is { } rival && Rivals(world, me, item).Contains(rival) ? null : "There is nothing of theirs to leave";
            case "tell":
                if (Crime.Find(world, to) is not { } friend || !Friends(world, me).Contains(friend)) return "Not to them";
                return Did(item, "tell:" + to) >= 1 ? "They know" : SocialModel.PostureOf(friend) == "sleep" || !Sight.Between(me, friend, 4) ? $"Go to {Life.First(friend)} first" : null;
            case "confess": return item.State == "hidden" ? "They do not know of it yet. Wait until they are found, or raise the alarm" : null;
            case "flee": return Flight.MayGo(world, me);
            default: return "That cannot be done";
        }
    }

    static double Did(Case item, string id) => item.Done != null && item.Done.TryGetValue(id, out var n) ? n : 0;
    static void Mark(Case item, string id) => (item.Done ??= new())[id] = Did(item, id) + 1;

    // ---- answering

    /// <summary>The player answers or sets about something: the card's choice, and whom it is about where it is about somebody. Null: done or on the way; else why not.</summary>
    public static string? Do(World world, Agent me, string id, string? to = null, string? caseId = null)
    {
        if (me.Role != "player" || Own(world, me, caseId) is not { } item) return "There is nothing to be done";
        if (id is "pay" or "refuse") return Pressed(world, me) is { } pressed ? Answer(world, me, pressed, id) : "Nobody has asked";
        if (Law.Kept(world, me.Id)) return "Not from in here";
        if (May(world, me, item, id, to) is { } why) return why;
        var now = Life.Now(world);
        switch (id)
        {
            case "alarm" when Math.Abs(me.X - item.X) + Math.Abs(me.Z - item.Z) <= 12: Aftermath.Alarm(world, item, me, now); return null;
            case "confess": return Aftermath.Confess(world, item.Id, me) ? null : "There is nothing to say";
            case "flee": Flight.Go(world, me, item); return null;
            case "tell": Tell(world, me, item, Crime.Find(world, to)!); return null;
        }
        var home = id == "burn";
        var door = home ? Commute.HomeDoor(me) : new Spot(item.X, item.Z);
        item.Errand = new PlanErrand { For = id, Place = home ? me.HomeChunkId : item.Place, X = home ? me.X : door.X, Z = home ? me.Z : door.Z, Story = home ? me.Story ?? 0 : item.Story, Need = home ? 8 : id == "alarm" ? 1 : 10, Until = now + 300 };
        // (At home wherever they are in it; else to the front door first.)
        if (home && Trail.PlaceOf(me) != me.HomeChunkId) (item.Errand.X, item.Errand.Z, item.Errand.Story) = (door.X, door.Z, 0);
        item.ErrandTo = to;
        Plots.Go(world, me, item.Errand, now);
        return null;
    }

    static string? Answer(World world, Agent me, Case item, string id)
    {
        if (item.Press is not { } press) return "Nobody has asked";
        if (id == "pay" && Life.PurseOf(world, me) < Aftermath.HUSH_PRICE) return "There is not enough in the purse";
        item.Press = null;
        if (Crime.Find(world, press.From) is not { } from) return null;
        if (id == "pay")
        {
            Life.Spend(world, me, Aftermath.HUSH_PRICE);
            Life.Spend(world, from, -Aftermath.HUSH_PRICE);
            item.Hush = from.Id;
            Life.Remember(world, from, "dark_hush", $"{Life.First(me)} pays me to have seen nothing", me.Id, -0.2, 60);
            Life.AddMoodlet(world, me, "dark:hush", $"Paying {Life.First(from)} to keep quiet", -5, "tense", 1440);
            return null;
        }
        Turned(world, me, item, from);
        return null;
    }

    /// <summary>They said no. Most go to the police with what they truly saw; some never meant to.</summary>
    internal static void Turned(World world, Agent me, Case item, Agent from)
    {
        SocialModel.Nudge(world, from.Id, me.Id, ("resentment", 12), ("trust", -12));
        if (Life.Hash(world, item.Id + from.Id, "dares") < 0.3 || item.State is not ("open" or "charged" or "cold")) return;
        if (item.State == "cold") Crime.Reopen(world, item.Id, Crime.TOWN);
        foreach (var clue in Crime.StateOf(world).Clues.Where((clue) => clue.CaseId == item.Id && clue.Holder == from.Id && clue.State == "there" && clue.Points == me.Id).ToList())
            Detecting.Take(world, item, clue, from.Id);
        Actions.Notify(world, $"{Life.First(from)} has been to see the police");
    }

    /// <summary>It is said, to one who loves them. They carry it too now: they keep it, or they cannot.</summary>
    static void Tell(World world, Agent me, Case item, Agent friend)
    {
        Mark(item, "tell:" + friend.Id);
        if (item.Guilt is double guilt) item.Guilt = Math.Max(0, guilt - 22);
        var (name, victim) = (Life.First(me), Family.NameOf(world, item.Victim));
        Life.Remember(world, friend, "dark_told", $"{name} told me what happened to {victim}", me.Id, -0.35, 70, 0.002);
        Life.AddMoodlet(world, me, "dark:told", $"{Life.First(friend)} knows, and stayed", 5, "content", 1440);
        Life.AddMoodlet(world, friend, "dark:told", $"What {name} told me", -9, "tense", 2880);
        var clue = new Clue { CaseId = item.Id, Kind = "slip", Shows = "chance", Strength = 0.7, Points = me.Id, Maker = me.Id, Holder = friend.Id, Source = "told", Text = $"{name} told me what they did to {victim}", Place = item.Place };
        Crime.Leave(world, clue);
        // Love keeps it. Without enough of that, or for somebody who was dear to the dead, it cannot be kept.
        var keeps = Family.Fondness(world, friend, me.Id) - (friend.Memory.Exists((memory) => memory.Kind == "grief" && memory.About == item.Victim) ? 45 : 0);
        if (Life.Hash(world, item.Id + friend.Id, "keeps") * 100 < keeps || item.State is not ("open" or "charged")) return;
        Detecting.Take(world, item, clue, friend.Id);
        Actions.Notify(world, $"{Life.First(friend)} could not keep it, and has told the police");
    }

    // ---- by the minute, while they are at it

    internal static void Minute(World world, CrimeState state, double now)
    {
        foreach (var item in state.Cases)
        {
            if (item.Press is { } press && (now > press.Until || Crime.Find(world, press.From) == null))
            {
                item.Press = null;
                if (Crime.Find(world, item.Doer) is { } asked && Crime.Find(world, press.From) is { } from) Turned(world, asked, item, from);
            }
            if (item.Errand is not { } errand) continue;
            // (Somebody else is played now, they are locked in, or gone: it is let be.)
            if (Crime.Find(world, item.Doer) is not { Role: "player" } me || Law.Kept(world, item.Doer) || !Goes(errand.For)) { (item.Errand, item.ErrandTo) = (null, null); continue; }
            Plots.OnFoot(me, errand, now);
            if (now > errand.Until)
            {
                (item.Errand, item.ErrandTo) = (null, null);
                Actions.Notify(world, "Nothing came of it");
                continue;
            }
            var there = errand.For == "burn" ? Trail.PlaceOf(me) == me.HomeChunkId && Channels.LiveTalk(me) == null : Plots.There(me, errand);
            if (errand.For != "burn" && Math.Abs(me.X - item.X) + Math.Abs(me.Z - item.Z) < 18) Seen(world, state, item, me, now);
            if (!there) { Plots.Go(world, me, errand, now); continue; }
            errand.Stood += 1;
            if (errand.Stood >= errand.Need) Finish(world, state, item, me, errand.For, now);
        }
    }

    /// <summary>Whoever truly sees them back there says so, if it is asked.</summary>
    static void Seen(World world, CrimeState state, Case item, Agent me, double now)
    {
        foreach (var other in world.Agents)
        {
            if (other.Id == me.Id || other.Id == item.Victim || !Grown.Is(other) || !Sight.Sees(other, me) || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Holder == other.Id && clue.Source == "back")) continue;
            var where = Layout.ChunkById(item.Place)?.Kind == "house" ? $"at {Layout.ChunkById(item.Place)!.Name}" : "at the place";
            Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.45, Points = me.Id, Maker = me.Id, Holder = other.Id, Source = "back", At = now, Place = item.Place, X = me.X, Z = me.Z, Text = $"I saw {Life.First(me)} {where} afterwards, at about {Time.FormatClock(now % 1440)}, by themselves" });
        }
    }

    static void Finish(World world, CrimeState state, Case item, Agent me, string id, double now)
    {
        var to = item.ErrandTo;
        (item.Errand, item.ErrandTo) = (null, null);
        Mark(item, id);
        if (id == "alarm") { Aftermath.Alarm(world, item, me, now); return; }
        if (id == "plant")
        {
            if (Crime.Find(world, to) is not { } rival) return;
            var clue = new Clue { CaseId = item.Id, Kind = "thing", Shows = "means", Strength = 0.6, Points = rival.Id, Maker = me.Id, Planted = true, Source = "planted", At = now, Place = item.Place, X = item.X, Z = item.Z, Story = item.Story, Lab = true, Text = "A glove, half under something", Reading = $"It is {Life.First(rival)}'s", Spot = Detecting.SpotFor(world, item, item.Place, item.X + 0.5, item.Z + 0.5, item.Story) };
            Crime.Leave(world, clue);
            if (item.Guilt is double guilt) item.Guilt = Math.Min(100, guilt + 12);
            Actions.Notify(world, "It lies there as if it had been dropped");
            return;
        }
        // What one can see oneself, and not all of it: nobody finds everything they have left.
        foreach (var clue in state.Clues)
            if (clue.CaseId == item.Id && clue.State == "there" && clue.Holder == null && clue.Maker == me.Id && clue.Planted != true && (id == "burn" ? clue.Place == me.HomeChunkId : clue.Place == item.Place)
                && Life.Hash(world, clue.Id, id + Hearth.Core.Js.JsNumber.Format(Did(item, id))) < (id == "burn" ? 0.85 : 0.4 + Needs.TraitAxis(me.Traits.Diligence, 0.5) * 0.35)) clue.State = "cleaned";
        Actions.Notify(world, id == "burn" ? "Whatever was in the house is in the stove" : "It looks as it always did. As far as you can see");
    }

    /// <summary>The errand still stands: they wait where they were sent.</summary>
    internal static bool Holds(World world, CrimeState state, Agent me) => me.Role == "player" && state.Cases.Exists((item) => item.Errand is { } errand && item.Doer == me.Id && Plots.There(me, errand));

    /// <summary>Somebody who saw comes to the player's person with it (<see cref="Aftermath"/> decides who and when).</summary>
    internal static void Press(World world, Case item, Agent from, double now)
    {
        item.Press = new HushAsk { From = from.Id, Until = now + WAITS };
        Actions.Notify(world, $"{Life.First(from)} saw something that night, and wants a word");
    }
}
