using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// Whether to have a child, and the days until it comes. A couple talks about it like anything else: an
/// offer in a conversation ("child", "adopt"), answered from who the other is and how things stand at home.
/// For the household being played the player answers (<see cref="FamilyState.Ask"/>).
/// </summary>
public static class Expect
{
    /// <summary>At most this many people on the lane before the neighbours stop having children (the player may go a little past it).</summary>
    public const int ROOM = 18, ROOM_PLAYED = 22;
    /// <summary>Babies, toddlers and those on the way at once.</summary>
    const int LITTLE = 2, LITTLE_PLAYED = 4;
    public const double PREGNANCY = 3 * 1440, ADOPTION = 2 * 1440;
    /// <summary>Someone longs for a child from here up, and will say yes from here.</summary>
    public const double LONGS = 0.46, WILLING = 0.38;
    /// <summary>How long after a "not now", and between the lane's own births.</summary>
    const double AFTER_NO = 6 * 1440, BETWEEN = 4 * 1440;

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    static string Key(string a, string b) => string.CompareOrdinal(a, b) < 0 ? $"{a}|{b}" : $"{b}|{a}";

    static double Axis(double? trait) => Needs.TraitAxis(trait, 0.5);

    public static Expecting? Of(World world, string id) => world.Life?.Family?.Expecting.FirstOrDefault((row) => row.A == id || row.B == id);

    /// <summary>How much a person wants a child with this partner now, about 0 to 1: their nature, their home, and the two of them.</summary>
    public static double Leaning(World world, Agent me, Agent partner)
    {
        var mine = SocialModel.Feelings(world, me.Id, partner.Id);
        var value = 0.33 + Life.Hash(world, me.Id, "children") * 0.42 + Axis(me.Traits.Sociability) * 0.12 + Axis(me.Traits.Playfulness) * 0.12 - Axis(me.Traits.Neatness) * 0.06;
        value += (mine.Closeness - 50) / 100 * 0.3;
        if (mine.Resentment > 30) value -= 0.15;
        value -= Family.ChildrenOf(world, me.Id).Count((child) => child.Died == null) * 0.12;
        var purse = world.Economy?.Households.FirstOrDefault((home) => home.Id == me.HouseholdId)?.Marks ?? me.Money;
        if (purse < 30) value -= 0.12;
        if (Lodging.BedRoom(world, me.HomeChunkId) <= 0) value -= 0.3;
        var years = Aging.YearsOf(me);
        if (years > 52) value -= (years - 52) * 0.03;
        if (me.Life?.Fears.Contains("child") == true) value -= 0.12;
        return Math.Max(0, Math.Min(1, value));
    }

    /// <summary>Why it cannot be talked about between these two now, or null when it can.</summary>
    public static string? Hindrance(World world, Agent a, Agent b)
    {
        if (!Family.On(world)) return "Not here";
        if (!Grown.Is(a) || !Grown.Is(b)) return "Adults only";
        if (Law.Kept(world, a.Id) || Law.Kept(world, b.Id)) return "Not from a cell";
        if (Life.RomanceOf(world, a.Id, b.Id) is not ("partners" or "living")) return "Not a couple";
        if (Of(world, a.Id) != null || Of(world, b.Id) != null) return "Already expecting";
        var state = Family.StateOf(world);
        if (state.Ask != null && (state.Ask.From == a.Id || state.Ask.To == a.Id)) return "Already asked";
        if (state.Wait.TryGetValue(Key(a.Id, b.Id), out var until) && until > Life.Now(world)) return "They need a little time";
        var played = Family.Played(world, a.HouseholdId) || Family.Played(world, b.HouseholdId);
        if (Family.Heads(world) >= (played ? ROOM_PLAYED : ROOM)) return "The lane is full";
        if (state.Infants.Count + state.Expecting.Count >= (played ? LITTLE_PLAYED : LITTLE)) return "The lane has its hands full";
        if (!played && state.Wait.TryGetValue("lane", out var next) && next > Life.Now(world)) return "Not yet";
        // (The same roof for the neighbours; the player's couple may each have their own.)
        if (!played && a.HouseholdId != b.HouseholdId) return "They live apart";
        return null;
    }

    static bool PrefersAdoption(World world, Agent a, Agent b) =>
        Math.Max(Aging.YearsOf(a), Aging.YearsOf(b)) >= 46 || Life.Hash(world, Key(a.Id, b.Id), "adopt") < 0.3;

    /// <summary>A want to talk about it, for whoever longs for a child (or null).</summary>
    internal static (string Kind, string Target, string Label, double Score)? Want(World world, Agent agent)
    {
        if (!Family.On(world) || Life.PartnerOf(world, agent.Id) is not { } id || Find(world, id) is not { } partner) return null;
        if (Hindrance(world, agent, partner) != null || Leaning(world, agent, partner) is var longs && longs < LONGS) return null;
        if (Life.Now(world) - (Life.BondOf(world, agent.Id, id)?.RomanceSince ?? 0) < 4 * 1440) return null;
        return ("child", id, $"Talk to {Life.First(partner)} about a child", 30 + longs * 20);
    }

    internal static void Offers(World world, Agent actor, Agent target, List<SocialOffer> offers)
    {
        if (Life.RomanceOf(world, actor.Id, target.Id) is not ("partners" or "living") || Hindrance(world, actor, target) != null) return;
        offers.Add(new("child", "Talk about having a baby"));
        offers.Add(new("adopt", "Talk about adopting"));
    }

    /// <summary>What a resident who wants to talk about it says (a baby, or adopting); the other of the two scores nothing.</summary>
    internal static double OfferScore(World world, Agent actor, Agent target, string offer, bool wants) =>
        wants && (offer == "adopt") == PrefersAdoption(world, actor, target) ? 38 : double.NegativeInfinity;

    public static SocialReply Answer(World world, Agent actor, Agent target, string offer, string emotion)
    {
        var name = Life.First(target);
        if (Hindrance(world, actor, target) is { } reason) return SocialReply.Refuse($"{name} shakes their head: \"Not now.\"") with { Note = reason };
        if (Family.Played(world, target.HouseholdId) && actor.Role != "player")
        {
            // The player answers for the household they play.
            Family.StateOf(world).Ask = new ChildAsk { From = actor.Id, To = target.Id, Since = Life.Now(world), Kind = offer == "adopt" ? "adoption" : "pregnancy" };
            Actions.Notify(world, $"{Life.First(actor)} would like {(offer == "adopt" ? "to adopt a child" : "a baby")} with {name}. What do you say?");
            return SocialReply.Accept($"{name} wants to think about it.");
        }
        if (emotion is "angry" or "sad" or "tense") return SocialReply.Refuse($"{name} can't think about that today.") with { FromMood = true };
        return Leaning(world, target, actor) >= WILLING
            ? SocialReply.Accept(offer == "adopt" ? $"{name} takes your hand: \"Let's give someone a home.\"" : $"{name} takes your hand: \"Let's.\"")
            : SocialReply.Refuse($"{name} isn't ready: \"Not yet.\"") with { ReasonKind = "nothing" };
    }

    public static void Accepted(World world, Agent actor, Agent target, string offer)
    {
        if (Family.StateOf(world).Ask is { } ask && ask.From == actor.Id && ask.To == target.Id) return;
        Begin(world, actor, target, offer == "adopt" ? "adoption" : "pregnancy");
    }

    public static void Refused(World world, Agent actor, Agent target)
    {
        if (!Family.On(world)) return;
        Family.StateOf(world).Wait[Key(actor.Id, target.Id)] = Life.Now(world) + AFTER_NO;
        Wants.Drop(actor, "child");
        var memory = Life.Remember(world, actor, "not_ready", $"{Life.First(target)} isn't ready for a child", target.Id, -0.25, 44);
        ReactionHistory.Result(world, target, actor, "refuse", memory);
        Life.AddMoodlet(world, actor, "not-ready", $"{Life.First(target)} said not yet", -6, "sad", 960);
        if (target.Life is { } life && !life.Fears.Contains("child") && life.Fears.Count < 2 && Leaning(world, target, actor) < 0.3) life.Fears.Add("child");
        Journal.Note(world, "child_no", 58, $"{Life.First(actor)} talked to {Life.First(target)} about a child, and {Life.First(target)} wasn't ready", new[] { actor.Id, target.Id }, memory.Id);
    }

    /// <summary>The player's answer for the household: "pregnancy" or "adoption" (yes, this way), "later" or "no".</summary>
    public static bool Reply(World world, string answer)
    {
        var state = world.Life?.Family;
        if (state?.Ask is not { } ask) return false;
        state.Ask = null;
        var from = Find(world, ask.From);
        var to = Find(world, ask.To);
        if (from == null || to == null) return false;
        if (answer is "pregnancy" or "adoption")
        {
            if (Hindrance(world, from, to) != null) return false;
            Begin(world, from, to, answer);
            return true;
        }
        if (answer == "later")
        {
            state.Wait[Key(from.Id, to.Id)] = Life.Now(world) + 2 * 1440;
            return true;
        }
        Refused(world, from, to);
        return true;
    }

    /// <summary>They have decided: a pregnancy or an adoption begins.</summary>
    public static Expecting Begin(World world, Agent a, Agent b, string kind)
    {
        var state = Family.StateOf(world);
        if (kind == "pregnancy" && a.Look?.Person.Frame != "feminine" && b.Look?.Person.Frame == "feminine") (a, b) = (b, a);
        var now = Life.Now(world);
        var row = new Expecting { A = a.Id, B = b.Id, Kind = kind, Since = now, Due = now + (kind == "adoption" ? ADOPTION : PREGNANCY) + Math.Floor(Life.Hash(world, a.Id, "due", now) * 480), Told = new() { a.Id, b.Id } };
        state.Expecting.Add(row);
        state.Wait["lane"] = row.Due + BETWEEN;
        Family.Pair(world, a.Id, b.Id);
        foreach (var (me, other) in new[] { (a, b), (b, a) })
        {
            Life.Remember(world, me, "expecting", kind == "adoption" ? $"{Life.First(other)} and I are going to adopt" : $"{Life.First(other)} and I are having a baby", other.Id, 0.9, 88);
            Life.AddMoodlet(world, me, "expecting", kind == "adoption" ? "Going to be a parent" : "Expecting a baby", 9, "happy", 1440);
            Wants.Fulfil(world, me, (want) => want.Kind == "child");
            Wants.Drop(me, "child");
            LifeGoals.Touch(me);
        }
        if (kind == "pregnancy" && a.Life != null) a.Life.Expecting = now;
        if (Family.Relation(world, a.Id, b.Id) == "partner") Reactions.Stage(world, "kiss", a, b);
        Journal.Note(world, "expecting", 90, kind == "adoption" ? $"{Life.First(a)} and {Life.First(b)} have decided to adopt" : $"{Life.First(a)} and {Life.First(b)} are going to have a baby", a.Id, b.Id);
        if (Family.Played(world, a.HouseholdId) || Family.Played(world, b.HouseholdId))
            Actions.Notify(world, kind == "adoption" ? $"{Life.First(a)} and {Life.First(b)} are adopting" : $"{Life.First(a)} and {Life.First(b)} are expecting a baby");
        return row;
    }

    // ---- who is told

    /// <summary>A good talk ended: the parents-to-be tell family and friends; the news is theirs to give until the last day.</summary>
    internal static void OnTalk(World world, IReadOnlyList<string> members)
    {
        var state = world.Life?.Family;
        if (state == null || state.Expecting.Count == 0) return;
        foreach (var row in state.Expecting)
        {
            var teller = members.FirstOrDefault((id) => id == row.A || id == row.B);
            if (teller == null) continue;
            foreach (var id in members)
            {
                if (row.Told.Contains(id) || Find(world, id) is not { } listener || Find(world, teller) is not { } parent) continue;
                if (row.Known != true && SocialModel.Feelings(world, teller, id).Friendship < 42 && Family.Relation(world, teller, id) == "") continue;
                Tell(world, row, listener, parent);
            }
        }
    }

    static void Tell(World world, Expecting row, Agent listener, Agent? by)
    {
        row.Told.Add(listener.Id);
        var a = Family.NameOf(world, row.A);
        var b = Family.NameOf(world, row.B);
        var kin = Family.Relation(world, row.A, listener.Id) != "" || Family.Relation(world, row.B, listener.Id) != "";
        var text = row.Kind == "adoption" ? $"{a} and {b} are adopting a child" : $"{a} and {b} are having a baby";
        Life.Remember(world, listener, "baby_news", by != null ? $"{Life.First(by)} told me {text}" : text, row.A == listener.Id ? row.B : row.A, kin ? 0.7 : 0.4, kin ? 58 : 36);
        if (kin) Life.AddMoodlet(world, listener, "baby-news", "A baby in the family", 7, "happy", 960);
        if (by != null) Journal.Note(world, "baby_news", 46, $"{Life.First(by)} told {Life.First(listener)} about the {(row.Kind == "adoption" ? "adoption" : "baby")}", by.Id, listener.Id);
    }

    // ---- the wait

    /// <summary>Every half hour: how the wait feels, the lane finding out, and the day itself.</summary>
    internal static void Tick(World world)
    {
        var state = Family.StateOf(world);
        var now = Life.Now(world);
        if (state.Ask is { } ask && (now - ask.Since > 1440 || Find(world, ask.From) == null || Find(world, ask.To) == null))
        {
            state.Ask = null;
            state.Wait[Key(ask.From, ask.To)] = now + 2 * 1440;
        }
        foreach (var row in state.Expecting.ToList())
        {
            var a = Find(world, row.A);
            var b = Find(world, row.B);
            if (a == null && b == null || (a == null && row.Kind == "pregnancy"))
            {
                state.Expecting.Remove(row);
                continue;
            }
            var share = Math.Max(0, Math.Min(1, (now - row.Since) / Math.Max(1, row.Due - row.Since)));
            if (row.Kind == "pregnancy" && a != null)
            {
                var (label, value, emotion) = share < 0.35 ? ("A little queasy", -4.0, "tense") : share < 0.75 ? ("The baby kicked", 5.0, "happy") : ("Nearly time", -2.0, "tired");
                Life.AddMoodlet(world, a, "carrying", label, value, emotion, 45);
            }
            if (row.Known != true && (share >= 0.72 || row.Told.Count >= 6))
            {
                row.Known = true;
                foreach (var agent in world.Agents) if (!row.Told.Contains(agent.Id) && agent.Life != null) Tell(world, row, agent, null);
                Life.Tell(world, row.Kind == "adoption" ? $"{Family.NameOf(world, row.A)} and {Family.NameOf(world, row.B)} are adopting a child" : $"{Family.NameOf(world, row.A)} and {Family.NameOf(world, row.B)} are having a baby any day now", new List<string> { row.A, row.B }, true, "baby_news", 66);
            }
            if (now < row.Due) continue;
            // (A little one comes when there is somebody at home, for a day at the most.)
            if (now - row.Due < 1440 && (a ?? b)?.HouseholdId is { } to && Family.GrownAt(world, to).All((agent) => !Commute.AtHome(agent))) continue;
            state.Expecting.Remove(row);
            Arrive(world, row, (a ?? b)!, a != null ? b : null);
        }
        foreach (var agent in world.Agents) if (agent.Life?.Expecting != null && !state.Expecting.Any((row) => row.A == agent.Id && row.Kind == "pregnancy")) agent.Life.Expecting = null;
        foreach (var key in state.Wait.Where((row) => row.Value <= now).Select((row) => row.Key).ToList()) state.Wait.Remove(key);
    }

    static string Surname(World world, Agent a, Agent? b)
    {
        string Last(string name) => name.Contains(' ') ? name[(name.LastIndexOf(' ') + 1)..] : "";
        // Brothers and sisters share a name.
        foreach (var child in Family.ChildrenOf(world, a.Id)) if (b == null || child.Parents.Contains(b.Id)) return Last(child.Name);
        return Last(b == null || Life.Hash(world, Key(a.Id, b.Id), "surname") < 0.5 ? a.Name : b.Name);
    }

    static double Mixed(World world, string id, string axis, double? one, double? two)
    {
        // Half from the parents, half their own.
        var t = Life.Hash(world, id, axis + "-share");
        var from = Axis(one) * t + Axis(two) * (1 - t);
        return Math.Round(Math.Max(0.05, Math.Min(0.95, from * 0.5 + Life.Hash(world, id, axis) * 0.5)), 2);
    }

    /// <summary>A child's nature: half theirs and half their own.</summary>
    internal static Traits Nature(World world, string id, Traits? one, Traits? two) => new()
    {
        Sociability = Mixed(world, id, "sociability", one?.Sociability, two?.Sociability), Diligence = Mixed(world, id, "diligence", one?.Diligence, two?.Diligence),
        Playfulness = Mixed(world, id, "playfulness", one?.Playfulness, two?.Playfulness), Neatness = Mixed(world, id, "neatness", one?.Neatness, two?.Neatness),
        NightOwl = Life.Hash(world, id, "owl") < (one?.NightOwl == true || two?.NightOwl == true ? 0.4 : 0.12),
    };

    /// <summary>The child is here: born, or come home.</summary>
    static void Arrive(World world, Expecting row, Agent a, Agent? b, string? called = null, string? framed = null)
    {
        var state = Family.StateOf(world);
        var now = Life.Now(world);
        var adopted = row.Kind == "adoption";
        var salt = FormattableString.Invariant($"{row.A}{row.B}{row.Since}"); // (A child's looks and name come from it: the same in every language.)
        var next = new RngStream((uint)(Life.Hash(world, salt, "look") * uint.MaxValue)).Next;
        var frame = framed ?? (Life.Hash(world, salt, "frame") < 0.5 ? "feminine" : "masculine");
        LookV2 look;
        if (!adopted && a.Look != null && (b ?? a).Look != null) look = Genetics.ChildOf(a.Look.Person, (b ?? a).Look!.Person, LookData.CATALOGUE, next, frame);
        else look = Natural.Settle(LookRandom.RandomLook(LookData.CATALOGUE, next, frame), salt);
        var first = called ?? Family.FreshName(world, frame, salt);
        var id = Family.FreshId(world, first);
        var last = Surname(world, a, b);
        // They live where whoever carried or asked for them lives.
        var home = a.HouseholdId;
        var one = adopted ? null : a.Traits;
        var two = adopted ? null : (b ?? a).Traits;
        var infant = new Infant
        {
            Id = id, Name = last.Length > 0 ? $"{first} {last}" : first, HouseholdId = home, Look = look,
            Years = adopted ? Math.Round(0.4 + Life.Hash(world, salt, "years") * 3, 1) : 0,
            Fed = 85, Comfort = 90, Clean = 90, Rest = 60, CaredAt = now,
            Traits = Nature(world, id, one, two),
        };
        state.Infants.Add(infant);
        var parents = new List<string> { a.Id };
        if (b != null) parents.Add(b.Id);
        state.People.Add(new TreePerson { Id = id, Name = infant.Name, Frame = frame, Born = world.Clock.Day, Parents = parents, Adopted = adopted ? true : null });
        Heads.Fill(world, id, look, true);
        Family.Count(world, adopted ? "adopted" : "born");
        Furnish.Cot(world, home);
        var word = frame == "feminine" ? "daughter" : "son";
        var names = b != null ? $"{Life.First(a)} and {Life.First(b)}" : Life.First(a);
        foreach (var parent in new[] { a, b })
        {
            if (parent?.Life == null) continue;
            Life.Remember(world, parent, "child", adopted ? $"{first} came home to us" : $"{first} was born", null, 1, 100);
            Life.AddMoodlet(world, parent, "new-child", adopted ? $"{first} is home" : $"{first} is here", 14, "happy", 2880);
            parent.Life.OffDay = world.Clock.Day + 1;
            infant.Dear[parent.Id] = 10;
        }
        Care.Came(world, home);
        if (a.Life != null) a.Life.Expecting = null;
        foreach (var other in world.Agents)
        {
            if (other.Life == null || parents.Contains(other.Id)) continue;
            var relation = Family.Relation(world, id, other.Id);
            if (relation == "") continue;
            Life.Remember(world, other, "child", $"I have a {(frame == "feminine" ? relation is "aunt" or "uncle" ? "niece" : relation is "sister" or "brother" ? "sister" : relation is "cousin" ? "cousin" : "granddaughter" : relation is "aunt" or "uncle" ? "nephew" : relation is "sister" or "brother" ? "brother" : relation is "cousin" ? "cousin" : "grandson")}, {first}", null, 0.8, 72);
            Life.AddMoodlet(world, other, "new-child", $"{first} is in the family", 8, "happy", 1440);
        }
        Life.Tell(world, adopted ? $"{first} has come home to {names}" : $"{names} {(b == null ? "has" : "have")} a {word}, {first}", parents, true, "born", 98,
            adopted ? $"{names} brought home {first}, {Age(infant.Years)}, their {word}" : $"{first} was born to {names}: a {word}");
        LifeGoals.Touch(a);
        if (b != null) LifeGoals.Touch(b);
    }

    /// <summary>A child of theirs, this old, here now: for setting a scene up (tests, previews, scripts). Its id, or null.</summary>
    public static string? Give(World world, string a, string? b, double years, string? called = null, string? frame = null)
    {
        if (!Family.On(world) || Find(world, a) is not { } one) return null;
        Family.Ensure(world);
        var other = Find(world, b);
        if (!Grown.Is(one) || other != null && (!Grown.Is(other) || SocialModel.IsKin(world, one.Id, other.Id))) return null;
        Arrive(world, new Expecting { A = a, B = b ?? "", Since = Life.Now(world) + Family.StateOf(world).People.Count, Due = Life.Now(world) }, one, other, called, frame);
        var infant = Family.StateOf(world).Infants[^1];
        infant.Years = Math.Min(4.99, years);
        if (years < 5) return infant.Id;
        foreach (var parent in new[] { one, other }) if (parent != null) infant.Dear[parent.Id] = 40;
        Upbringing.Join(world, infant);
        var agent = Find(world, infant.Id)!;
        agent.AgeYears = years;
        agent.LifeStage = Aging.LifeStageOf(years);
        if (agent.Life != null) agent.Life.Stage = LifeStages.Of(years);
        if (years >= 18 && agent.Life != null) agent.Life.Youth = null;
        LookApply.SetLook(agent, agent.Look);
        if (Family.PersonOf(world, agent.Id) is { } person) person.Born = null;
        return agent.Id;
    }

    public static string Age(double years) => years < 1 ? "a few months old" : years < 2 ? "one" : years < 3 ? "two" : years < 4 ? "three" : "four";
}
