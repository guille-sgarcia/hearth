using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The small cases: a row that comes to blows, music at midnight, a few marks gone from a tin, a stone through a window, a purse
/// left lying. None of them is made up: each is something that somebody of the lane does just then, out of how they are, how
/// they stand with each other and what is in their purse, and something is truly gone, broken or lost by it. The pace
/// (<see cref="Gap"/>) only ever holds back; where nobody has a reason, nothing happens.
/// </summary>
static class Scrapes
{
    /// <summary>The least days between two of them: where the player's own person is in the police, and where not.</summary>
    const double BUSY = 0.7, QUIET = 4;
    /// <summary>One person is not in trouble again for this many days.</summary>
    const double AGAIN = 14;
    /// <summary>A purse with less than this is a short one; a pane of glass; how near a neighbour hears music.</summary>
    const double SHORT = 60, GLASS = 12, EARSHOT = 36;
    /// <summary>Days an open small case is kept up before it is put away.</summary>
    internal const double STALE = 5;

    static double Dice(World world, string what, string who, double at) => Life.Hash(world, who, what, Math.Floor(at));

    internal static bool PlayerServes(World world) => world.Agents.Find((agent) => agent.Role == "player") is { } me && Careers.HasPoliceRank(world, me, PoliceDuty.Desk) && !Law.Kept(world, me.Id);

    /// <summary>Days before the same sort of thing comes again; a thing lost, which is nobody's fault and could be anybody's, much longer.</summary>
    static bool Fresh(World world, CrimeState state, string kind, double now)
    {
        var last = state.Cases.FindLast((item) => item.Kind == kind)?.At;
        return last == null || now - last >= (kind == "lost" ? 4 : kind == "noise" ? 3 : 2) * (PlayerServes(world) ? 1 : 2) * 1440;
    }

    static double Gap(World world) => PlayerServes(world) ? BUSY : QUIET;

    static bool Due(World world, CrimeState state, double now) => now - (state.SmallAt ?? now) >= Gap(world) * 1440
        && state.Cases.Count((item) => !Crime.IsDark(item.Kind) && item.State is "hidden" or "open" or "charged") < (PlayerServes(world) ? 3 : 2);

    /// <summary>Somebody who could be the one: grown, their own master, not in the police, and not lately in trouble.</summary>
    static bool Could(World world, CrimeState state, Agent who, double now) => Grown.Is(who) && who.Life != null && !Law.Kept(world, who.Id) && !Careers.HasPoliceRank(world, who, PoliceDuty.Desk)
        && !state.Cases.Exists((item) => !Crime.IsDark(item.Kind) && item.Doer == who.Id && now - item.At < AGAIN * 1440);

    static bool Unseen(World world, Agent who, double range = 9) => !world.Agents.Exists((other) => other.Id != who.Id && Sight.Sees(other, who, range));

    static bool Kin(World world, Agent a, Agent b) => a.HouseholdId == b.HouseholdId || Family.Relation(world, a.Id, b.Id) != "";

    static string At(double at) => Time.FormatClock(at % 1440);

    static string House(string place) => Layout.ChunkById(place)?.Name ?? "the lane";

    static string Where(string place) => place switch { "cinder-green" => "on Cinder Green", "cinder-street" => "out on the lane", _ => $"at {(Layout.ChunkById(place)?.Kind == "house" ? "" : "the ")}{House(place)}" };

    static Case Begin(World world, CrimeState state, string kind, string place, double x, double z, double story, string? victim, string? doer, string what, double now)
    {
        var item = Crime.Happened(world, kind, place, x, z, story, victim, doer, what);
        item.Stays = Trail.Around(state, now, 480);
        state.SmallAt = now;
        return item;
    }

    static Clue Left(World world, Case item, string kind, string shows, double strength, string? points, string source, string text, string? holder = null, string? reading = null, string? spot = null, string? place = null, double? fades = null)
    {
        var clue = new Clue
        {
            CaseId = item.Id, Kind = kind, Shows = shows, Strength = strength, Points = points, Maker = points ?? item.Doer, Source = source, Text = text, Holder = holder, Reading = reading, Lab = reading != null ? true : null,
            Place = place ?? item.Place, Spot = holder != null ? "" : spot ?? $"{place ?? item.Place}/ground", X = item.X, Z = item.Z, Story = item.Story, Fades = fades,
        };
        return Crime.Leave(world, clue);
    }

    // ---- time passing

    /// <summary>By the minute: a row that turns, and who is about just after something.</summary>
    internal static void Minute(World world, CrimeState state, double now)
    {
        state.SmallAt ??= now;
        // (Hard words are remembered the minute they are said, whether it was a row in the street or a talk that went wrong.)
        if (Due(world, state, now) && Fresh(world, state, "brawl", now))
            foreach (var me in world.Agents.ToList())
                if (me.Memory.FindLast((memory) => memory.Kind is "argument" or "insult" or "offended") is { Heard: null, About: { } about } words && now - (words.Day * 1440 + words.Minute) is >= 1 and < 2.5
                    && Crime.Find(world, about) is { } it && Blows(world, state, me, it, now)) break;
        foreach (var item in state.Cases)
            if (item.Kind is "theft" or "vandalism" && now - item.At is > 0 and <= 25) After(world, state, item, now);
    }

    internal static void HalfHour(World world, CrimeState state, double now)
    {
        foreach (var item in state.Cases.ToList())
        {
            if (Crime.IsDark(item.Kind)) continue;
            if (item.State == "hidden") Noticed(world, item, now);
            if (item.State is "hidden" or "open") Marks(world, state, item, now);
            if (item.State == "open" && now - item.Stirred >= STALE * 1440)
            {
                (item.State, item.Closed) = ("closed", now);
                Crime.Note(world, "closed", item, item.Kind == "lost" ? $"{Crime.Title(world, item)}: it has not turned up" : $"{Crime.Title(world, item)}: nothing came of it");
            }
        }
        if (!Due(world, state, now)) return;
        var minute = world.Clock.Minute;
        if (minute is >= 21.75 * 60 or < 4 * 60 && Fresh(world, state, "noise", now) && Noise(world, state, now)) return;
        foreach (var who in world.Agents.OrderBy((agent) => Dice(world, "turn", agent.Id, now / 30)).ToList())
        {
            if (who.Role == "player" || !Could(world, state, who, now) || SocialModel.PostureOf(who) == "sleep") continue;
            if (Fresh(world, state, "theft", now) && Theft(world, state, who, now) || Fresh(world, state, "vandalism", now) && Damage(world, state, who, now)) return;
            // (A thing lost only where it has been quiet for a good while.)
            if (now - (state.SmallAt ?? now) >= Gap(world) * 1.5 * 1440 && Fresh(world, state, "lost", now) && Lost(world, state, who, now)) return;
        }
    }

    // ---- a row that comes to blows

    static double Temper(World world, Agent me, Agent other) => (Disposition.Has(me, "hot-headed") ? 0.4 : 0) + (Disposition.Has(me, "grudge-holder") ? 0.15 : 0) + (Disposition.Has(me, "jealous") ? 0.1 : 0)
        - (Disposition.Has(me, "forgiving") ? 0.3 : 0) - (Disposition.Has(me, "anxious") ? 0.15 : 0) + SocialModel.Feelings(world, me.Id, other.Id).Resentment / 160 + (Life.FeudOf(world, me.Id, other.Id) != "" ? 0.2 : 0)
        + 0.1 + (world.Clock.Minute >= 18 * 60 && Happenings.OnNow(world).Any((item) => Happenings.There(world, item).Contains(me)) ? 0.15 : 0);

    static bool Blows(World world, CrimeState state, Agent a, Agent b, double now)
    {
        if (!Grown.Is(a) || !Grown.Is(b) || a.HouseholdId == b.HouseholdId || Sight.Gap(a, b) > 3.5 || SocialModel.PostureOf(a) == "sleep" || SocialModel.PostureOf(b) == "sleep") return false;
        // (The player's own person never raises a hand by themselves.)
        var (first, other) = new[] { (Me: a, It: b), (Me: b, It: a) }.Where((row) => row.Me.Role != "player" && Could(world, state, row.Me, now)).OrderByDescending((row) => Temper(world, row.Me, row.It)).FirstOrDefault();
        if (first == null || Temper(world, first, other) is var heat && (heat < 0.25 || Dice(world, "blows" + other.Id, first.Id, now) > heat)) return false;
        var saw = world.Agents.Where((agent) => agent.Id != first.Id && agent.Id != other.Id && Grown.Is(agent) && SocialModel.PostureOf(agent) != "sleep" && Sight.Between(agent, first, 13)).OrderBy((agent) => Sight.Gap(agent, first)).ThenBy((agent) => agent.Id, StringComparer.Ordinal).Take(4).ToList();
        if (saw.Count == 0 && Disposition.Has(other, "forgiving")) return false;
        var place = Trail.PlaceOf(first);
        var (name, hurt) = (Life.First(first), Life.First(other));
        var item = Begin(world, state, "brawl", place, first.X, first.Z, first.Story ?? 0, other.Id, first.Id, Where(place), now);
        foreach (var one in new[] { first, other }) one.Needs.Energy = Needs.ClampNeed(one.Needs.Energy - 10);
        var mine = Life.Remember(world, other, "petty_hit", $"{name} hit me, in front of {(saw.Count > 0 ? "people" : "nobody but me")}", first.Id, -0.7, 58);
        SocialModel.NudgeFrom(world, other.Id, first.Id, mine, ("resentment", 16), ("friendship", -14), ("trust", -12));
        Life.Remember(world, first, "petty_did", $"I hit {hurt}. It was over before I knew", other.Id, -0.35, 44);
        Life.AddMoodlet(world, first, "petty:blows", $"Came to blows with {hurt}", -5, "angry", 480);
        Life.AddMoodlet(world, other, "petty:blows", $"{name} hit me", -8, "angry", 720);
        Left(world, item, "seen", "chance", 0.78, first.Id, "sight", $"{name} hit me. I never raised a hand", other.Id);
        // What it was over, the one who was hit remembers.
        if (other.Memory.FindLast((memory) => memory.About == first.Id && memory.Id != null && memory.Kind is "argument" or "insult" or "offended") is { } row) Left(world, item, "quarrel", "motive", 0.5, first.Id, $"memory:{row.Id}", $"We had words first. {row.Text}", other.Id);
        foreach (var witness in saw)
        {
            // Some looked up when it was already going on.
            var whole = Sight.Facing(witness, first) || Dice(world, "whole", witness.Id, now) < 0.4;
            var clue = Left(world, item, "seen", "chance", whole ? 0.65 : 0.25, whole ? first.Id : null, "sight", whole ? $"I saw it. {name} hit {hurt} first" : $"I looked round and they were both at it, {name} and {hurt}. Who began it I could not say", witness.Id);
            if (!whole) clue.Fits = new() { first.Id, other.Id };
            Life.Remember(world, witness, "petty_saw", $"Saw {name} and {hurt} come to blows", first.Id, -0.35, 40);
        }
        Left(world, item, "cloth", "means", 0.66, first.Id, "deed", "A button on the ground, with a thread still in it", null, $"It is off {name}'s sleeve", null, null, now + 3 * 1440);
        Life.Tell(world, $"{name} and {hurt} came to blows {Where(place)}", new() { first.Id, other.Id }, true, "news", 56);
        Crime.Reported(world, item, saw.Find((agent) => !Kin(world, agent, first))?.Id ?? other.Id);
        return true;
    }

    // ---- noise at night

    static bool Noise(World world, CrimeState state, double now)
    {
        foreach (var who in world.Agents.OrderBy((agent) => agent.Id, StringComparer.Ordinal))
        {
            if (!Could(world, state, who, now) || SocialModel.PostureOf(who) == "sleep") continue;
            var place = Trail.PlaceOf(who);
            if (place != who.HomeChunkId) continue;
            // What is on: music, an instrument, or a houseful still talking.
            var loud = Channels.RunningActivities(who).Find((action) => action.Type == "use" && action.Clip is "listen" or "strum" or "dance" or "watch" or "exercise");
            var guests = world.Agents.Where((other) => other.HouseholdId != who.HouseholdId && Trail.PlaceOf(other) == place && SocialModel.PostureOf(other) != "sleep").ToList();
            if (loud == null && guests.Count == 0) continue;
            var obj = loud?.ObjectId == null ? null : world.Objects.FirstOrDefault((one) => one.Id == loud.ObjectId);
            var woken = world.Agents.Where((other) => Grown.Is(other) && other.HouseholdId != who.HouseholdId && !Kin(world, who, other) && SocialModel.PostureOf(other) == "sleep" && Trail.PlaceOf(other) == other.HomeChunkId
                && Math.Sqrt((other.X - who.X) * (other.X - who.X) + (other.Z - who.Z) * (other.Z - who.Z)) <= EARSHOT && SocialModel.Feelings(world, other.Id, who.Id).Friendship < 62)
                .OrderBy((other) => Sight.Gap(other, who)).ThenBy((other) => other.Id, StringComparer.Ordinal).ToList();
            if (woken.Count == 0 || Dice(world, "loud", who.Id, now / 30) > (loud?.Clip is "watch" or "exercise" ? 0.4 : 0.8)) continue;
            var (name, by) = (Life.First(who), woken[0]);
            var sound = loud == null ? "voices and laughing" : loud.Clip switch { "watch" => "the television", "strum" => "somebody singing", "dance" => "music, and dancing", "exercise" => "somebody jumping up and down", _ => "music" };
            var item = Begin(world, state, "noise", place, who.X, who.Z, who.Story ?? 0, by.Id, who.Id, $"{sound} from {House(place)}", now);
            foreach (var other in woken.Take(2))
            {
                other.Needs.Energy = Needs.ClampNeed(other.Needs.Energy - 8);
                Life.AddMoodlet(world, other, "petty:noise", $"Kept awake by {sound} next door", -5, "tense", 720);
                var knows = SocialModel.Feelings(world, other.Id, who.Id).Familiarity >= 25;
                // (Where only one person lives there is not much to guess.)
                var alone = world.Agents.Count((one) => one.HouseholdId == who.HouseholdId && Grown.Is(one)) == 1;
                var clue = Left(world, item, "seen", "chance", knows || alone ? 0.78 : 0.3, knows || alone ? who.Id : null, "heard", $"{Capital(sound)} from {House(place)}, gone {At(now)}" + (knows ? $". That was {name}, I know it was" : alone ? $". Only {name} lives there" : ""), other.Id);
                if (clue.Points == null) clue.Fits = world.Agents.Where((one) => one.HouseholdId == who.HouseholdId && Grown.Is(one)).Select((one) => one.Id).ToList();
                var memory = Life.Remember(world, other, "petty_noise", $"{Capital(sound)} from {House(place)} until all hours", knows ? who.Id : null, -0.35, 34);
                if (knows) SocialModel.NudgeFrom(world, other.Id, who.Id, memory, ("resentment", 5));
            }
            foreach (var other in world.Agents.Where((one) => one.Id != who.Id && Grown.Is(one) && Trail.PlaceOf(one) == place && SocialModel.PostureOf(one) != "sleep").Take(2))
                Left(world, item, "seen", "chance", 0.6, who.Id, "sight", other.HouseholdId == who.HouseholdId ? $"{name} was still up at {At(now)}. I did say something" : $"We were at {name}'s. It may have gone on a bit", other.Id);
            Left(world, item, "trace", "means", 0.5, who.Id, "deed", obj != null ? $"The {obj.Label.ToLowerInvariant()}, with the knob turned right up" : "Glasses on every shelf, and the chairs pushed back", null, null, $"{place}/ground", null, now + 2 * 1440);
            Crime.Reported(world, item, by.Id);
            if (who.Role == "player") Actions.Notify(world, $"{Life.First(by)} is at the window next door. That was too loud for this hour");
            return true;
        }
        return false;
    }

    static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    // ---- something gone

    /// <summary>Whether it is in them at all: 0.2 and over it could be, where the purse is empty enough.</summary>
    static double Light(Agent who) => 0.2 + (Disposition.Has(who, "lazy") ? 0.15 : 0) + (Disposition.Has(who, "jealous") ? 0.12 : 0) + (Disposition.Has(who, "ambitious") ? 0.08 : 0) + (Disposition.Has(who, "vain") ? 0.08 : 0) + (Disposition.Has(who, "hot-headed") ? 0.06 : 0)
        - (Disposition.Has(who, "generous") ? 0.4 : 0) - (Disposition.Has(who, "family-minded") ? 0.25 : 0) - (Disposition.Has(who, "anxious") ? 0.15 : 0) - (Disposition.Has(who, "forgiving") ? 0.1 : 0) + (0.5 - Needs.TraitAxis(who.Traits.Diligence, 0.5)) * 0.2;

    static bool Theft(World world, CrimeState state, Agent who, double now)
    {
        var purse = Life.PurseOf(world, who);
        var light = Light(who);
        if (purse >= SHORT || light < 0.2) return false;
        var place = Trail.PlaceOf(who);
        // In somebody's house; or past a door with something standing on the step.
        var step = false;
        if (Layout.ChunkById(place)?.Kind != "house" && place != Station.Id && world.Households.Find((home) => home.Id != who.HouseholdId && Selling.Goods(world, home.Id).Count > 0 && Households.DoorStep(home.HomeChunkId) is { } door && Math.Abs(door.X - who.X) + Math.Abs(door.Z - who.Z) < 14) is { } near) (place, step) = (near.HomeChunkId, true);
        if (place == who.HomeChunkId || Layout.ChunkById(place)?.Kind != "house" || !Unseen(world, who)) return false;
        var owner = world.Agents.Where((other) => other.HomeChunkId == place && Grown.Is(other) && !Kin(world, who, other)).OrderBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (owner == null || Family.Fondness(world, who, owner.Id) >= 70 || Life.PurseOf(world, owner) < 20) return false;
        if (Dice(world, "takes", who.Id, now / 30) > 3 * light * (1.9 - purse / SHORT)) return false;
        var marks = Math.Clamp(Math.Floor(Life.PurseOf(world, owner) * 0.12), 4, 14);
        // Something somebody there has made is as good as money: it is on the dealer's table by morning.
        var goods = step || Dice(world, "goods", who.Id, now) < 0.5 ? Selling.Goods(world, owner.HouseholdId).FirstOrDefault() : null;
        if (step && goods == null) return false;
        var (name, house) = (Life.First(who), House(place));
        var at = step ? Households.DoorStep(place)!.Value : new Spot(who.X, who.Z);
        // (Whoever has been in the house has been by the door, and by the shelf with the tin as like as not: where a hand has been says nothing by itself.)
        bool Shelf(Agent one) => Dice(world, "shelf", one.Id, now) < 0.6;
        string Tin(Agent one) => Shelf(one) ? "A hand print where the tin stands" : "A hand print by the door";
        string By(Agent one) => Shelf(one) ? $"{place}/ground" : $"{place}/way";
        var item = Begin(world, state, "theft", place, at.X, at.Z, step ? 0 : who.Story ?? 0, owner.Id, who.Id, goods != null ? $"{goods.Label.ToLowerInvariant()} from {house}" : FormattableString.Invariant($"{marks:0} marks from the tin at {house}"), now);
        if (goods != null)
        {
            item.Marks = Math.Max(3, Selling.DealerPrice(world, who, goods));
            goods.By = who.Id;
            Left(world, item, "bought", "means", 0.6, who.Id, "sale", $"The dealer's book has {goods.Label.ToLowerInvariant()} down, from {name}", null, null, "ellison-stall/ground", "ellison-stall");
        }
        else
        {
            item.Marks = marks;
            Life.Spend(world, owner, marks);
            Life.Spend(world, who, -marks);
            Left(world, item, "thing", "means", 0.55, who.Id, "deed", $"An envelope with “{house}” on it, torn open", null, $"The fingers on it are {name}'s", "cinder-street/ground", "cinder-street");
        }
        Life.Remember(world, who, "petty_did", goods != null ? $"I took something from {house}. Nobody saw" : FormattableString.Invariant($"I took {marks:0} marks from {house}. Nobody saw"), owner.Id, -0.3, 44);
        Left(world, item, step ? "trace" : "print", "chance", 0.66, who.Id, "deed", step ? "A shoe print beside the step" : Tin(who), null, step ? $"It is the size and the tread of {name}'s" : $"It is {name}'s", step ? $"{place}/ground" : By(who));
        // Who else has been there today, and who was at home when they were.
        foreach (var stay in item.Stays.Where((stay) => stay.Place == place && stay.Who != owner.Id && stay.Until >= now - 360 && stay.Until - stay.From >= 5 && (!step || stay.Who == who.Id)).OrderByDescending((stay) => stay.Until).DistinctBy((stay) => stay.Who).OrderBy((stay) => stay.Who == who.Id ? 0 : 1).Take(3).ToList())
        {
            if (Crime.Find(world, stay.Who) is not { } guest || !Grown.Is(guest) || guest.HomeChunkId == place) continue;
            if (guest.Id != who.Id) Left(world, item, "print", "chance", 0.3, guest.Id, "stay", Tin(guest), null, $"It is {Life.First(guest)}'s", By(guest)).Maker = guest.Id;
            var home = item.Stays.Find((one) => one.Place == place && one.Who != guest.Id && one.From <= stay.Until && one.Until >= stay.From && Crime.Find(world, one.Who) is { } host && Grown.Is(host) && host.HomeChunkId == place);
            if (home != null) Left(world, item, "seen", "chance", now - stay.Until <= 45 ? 0.5 : 0.3, guest.Id, "sight", $"{Life.First(guest)} was here at about {At(Math.Max(stay.From, now - 300))}", home.Who).Maker = guest.Id;
        }
        Short(world, item, who, purse);
        return true;
    }

    /// <summary>Those who live with them, or are close to them, know how things are in that house.</summary>
    static void Short(World world, Case item, Agent who, double purse)
    {
        var knows = world.Agents.Where((other) => other.Id != who.Id && Grown.Is(other) && (other.HouseholdId == who.HouseholdId || Family.Fondness(world, other, who.Id) >= 40)).OrderBy((other) => other.HouseholdId == who.HouseholdId ? 1 : 0).ThenByDescending((other) => Family.Fondness(world, other, who.Id)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (knows != null) Left(world, item, "quarrel", "motive", 0.5, who.Id, "purse", $"There is hardly a mark in the house at {Life.First(who)}'s. {(purse < 10 ? "It cannot have been easy" : "They have been counting them")}", knows.Id);
    }

    // ---- something broken

    static bool Damage(World world, CrimeState state, Agent who, double now)
    {
        if (!world.Life!.Bonds.Exists((bond) => bond.Feud != "" && (bond.A == who.Id || bond.B == who.Id)) && !(Disposition.Has(who, "hot-headed") || Disposition.Has(who, "grudge-holder") || Disposition.Has(who, "jealous")) || Disposition.Has(who, "forgiving")) return false;
        var here = Trail.PlaceOf(who);
        if (Layout.ChunkById(here)?.Kind == "house") return false;
        foreach (var home in world.Households)
        {
            if (home.Id == who.HouseholdId || Households.DoorStep(home.HomeChunkId) is not { } door || Math.Abs(door.X - who.X) + Math.Abs(door.Z - who.Z) > 20) continue;
            var sore = world.Agents.Where((other) => other.HouseholdId == home.Id && Grown.Is(other) && !Kin(world, who, other)).Select((other) => (other, How: SocialModel.Feelings(world, who.Id, other.Id).Resentment + (Life.FeudOf(world, who.Id, other.Id) != "" ? 25 : 0)))
                .OrderByDescending((row) => row.How).ThenBy((row) => row.other.Id, StringComparer.Ordinal).FirstOrDefault();
            if (sore.other == null || sore.How < 30 || !Unseen(world, who, 12) || Dice(world, "stone" + home.Id, who.Id, now / 30) > sore.How / 60) continue;
            var (name, owner) = (Life.First(who), sore.other);
            var house = House(home.HomeChunkId);
            var item = Begin(world, state, "vandalism", home.HomeChunkId, door.X, door.Z, 0, owner.Id, who.Id, $"the front window of {house}", now);
            item.Marks = Math.Min(GLASS, Math.Floor(Life.PurseOf(world, owner)));
            Life.Remember(world, who, "petty_did", $"I put a stone through {Life.First(owner)}'s window", owner.Id, -0.2, 40);
            Left(world, item, "thing", "chance", 0.1, null, "deed", "A stone from the lane, among the glass", null, null, $"{home.HomeChunkId}/ground");
            Left(world, item, "trace", "chance", 0.66, who.Id, "deed", "A shoe print in the flower bed under the window", null, $"It is the size and the tread of {name}'s", $"{home.HomeChunkId}/ground", null, now + (Weathers.WeatherOf(world).Wet ? 1.5 : 4) * 1440);
            var row = owner.Memory.FindLast((memory) => memory.About == who.Id && memory.Id != null && memory.Kind is "argument" or "insult" or "offended" or "petty_hit" or "betrayed_secret" or "caught_lie");
            Left(world, item, "quarrel", "motive", row != null ? 0.55 : 0.4, who.Id, row != null ? $"memory:{row.Id}" : "bond", row != null ? $"{name} has it in for me. {row.Text}" : $"{name} and I have not got on for a while", owner.Id);
            // Glass carries. Who is awake nearby knows when it was.
            var heard = world.Agents.Where((other) => other.Id != who.Id && Grown.Is(other) && SocialModel.PostureOf(other) != "sleep" && Math.Abs(other.X - door.X) + Math.Abs(other.Z - door.Z) < 26).OrderBy((other) => Sight.Gap(other, who)).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
            if (heard != null) Left(world, item, "seen", "chance", 0.1, null, "heard", $"I heard glass go at about {At(now)}, and somebody walk off quickly", heard.Id);
            return true;
        }
        return false;
    }

    // ---- something lost

    static bool Lost(World world, CrimeState state, Agent who, double now)
    {
        if (world.Clock.Minute is < 9 * 60 or >= 21 * 60 || Life.PurseOf(world, who) < 20) return false;
        var place = Trail.PlaceOf(who);
        if (Layout.ChunkById(place) is not { } chunk || chunk.Kind == "house" || place == Station.Id || who.Action?.Type is "shift") return false;
        // Tired, or with their head somewhere else.
        var absent = (who.Needs.Energy < 45 ? 0.05 : 0) + (Disposition.Has(who, "anxious") ? 0.02 : 0) + (Disposition.Has(who, "bookish") ? 0.02 : 0) + (Disposition.Has(who, "playful") ? 0.02 : 0) + (Disposition.Has(who, "lazy") ? 0.015 : 0);
        if (absent <= 0 || Dice(world, "loses", who.Id, now / 30) > absent) return false;
        var name = Life.First(who);
        // What people carry goes by who they are and what the day is like.
        var ring = Life.PartnerOf(world, who.Id) is { } loved && Life.BondOf(world, who.Id, loved)?.Union == "married";
        var thing = Weathers.WeatherOf(world).Wet ? "umbrella" : ring && Dice(world, "ring", who.Id, now) < 0.3 ? "ring" : Disposition.Has(who, "bookish") ? "book" : Seasons.TemperatureOf(world) < 6 ? "glove" : Dice(world, "keys", who.Id, now) < 0.4 ? "keys" : "purse";
        var item = Begin(world, state, "lost", place, who.X, who.Z, who.Story ?? 0, who.Id, null, $"{name}'s {thing}", now);
        if (thing == "purse")
        {
            item.Marks = Math.Clamp(Math.Floor(Life.PurseOf(world, who) * 0.06), 3, 9);
            Life.Spend(world, who, item.Marks.Value);
        }
        // It has slid down beside something near where they were.
        var spots = Detecting.Around(world, item, place).Where((row, n) => n == 0 || !Grid.BodyBlocked(row.X, row.Z)).ToList();
        var spot = spots[(int)(Dice(world, "slid", who.Id, now) * Math.Min(4, spots.Count))];
        var by = spot.Id.EndsWith("/ground", StringComparison.Ordinal) ? "in the grass" : spot.Id.EndsWith("/way", StringComparison.Ordinal) ? "by the way in" : $"down beside the {spot.Label.ToLowerInvariant()}";
        var lies = Left(world, item, "thing", "chance", 0.85, null, "deed", $"{name}'s {thing}, {by}", null, null, spot.Id);
        (lies.X, lies.Z, lies.Story) = (spot.X, spot.Z, spot.Story);
        Left(world, item, "seen", "chance", 0.1, null, "sight", $"I had {It(thing)} {Where(place)}, at about {At(now)}. When I looked again {(thing == "keys" ? "they were" : "it was")} gone", who.Id);
        // Whoever stood near it since the morning may have seen it lie.
        var saw = world.Agents.Where((other) => other.Id != who.Id && Grown.Is(other) && Trail.PlaceOf(other) == place && (other.Story ?? 0) == spot.Story && Math.Abs(other.X - spot.X) + Math.Abs(other.Z - spot.Z) < 7).OrderBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
        if (saw != null) Left(world, item, "seen", "chance", 0.1, null, "sight", $"{(thing == "keys" ? "Some keys" : $"A{(thing == "umbrella" ? "n" : "")} {thing}")}, lying {by}. I thought somebody would come back for {It(thing)}", saw.Id);
        return true;
    }

    /// <summary>"it", or "them" for keys. <paramref name="what"/> may be "Nia's keys".</summary>
    internal static string It(string? what) => what?.EndsWith("keys", StringComparison.Ordinal) == true ? "them" : "it";

    /// <summary>"purse", out of "Nia's purse".</summary>
    internal static string Thing(Case item) => item.What is { } what && what.LastIndexOf(' ') is >= 0 and var at ? what[(at + 1)..] : "thing";

    // ---- afterwards

    /// <summary>Whoever truly sees them come away from it, in the minutes after.</summary>
    static void After(World world, CrimeState state, Case item, double now)
    {
        if (Crime.Find(world, item.Doer) is not { } who || Math.Abs(who.X - item.X) + Math.Abs(who.Z - item.Z) > 30 || item.Kind == "theft" && Trail.PlaceOf(who) == item.Place && Trail.PlaceOf(who) != "cinder-street") return;
        if (state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Source == "away") >= 2) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || !Grown.Is(other) || !Sight.Sees(other, who) || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Source == "away" && clue.Holder == other.Id)) continue;
            Left(world, item, "seen", "chance", 0.6, who.Id, "away", item.Kind == "theft" ? $"I saw {Life.First(who)} come out of {House(item.Place)} at about {At(now)}" : $"I saw {Life.First(who)} come away from {House(item.Place)} at about {At(now)}, walking fast", other.Id);
            return;
        }
    }

    /// <summary>A grazed hand is there to be seen for a day.</summary>
    static void Marks(World world, CrimeState state, Case item, double now)
    {
        if (item.Kind is not ("brawl" or "vandalism") || now - item.At is < 60 or > 40 * 60 || Crime.Find(world, item.Doer) is not { } who || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Source == "hand")) return;
        var other = world.Agents.Find((one) => one.Id != who.Id && one.Id != item.Victim && Grown.Is(one) && Sight.Sees(one, who, 4));
        if (other != null) Left(world, item, "seen", "means", 0.5, who.Id, "hand", item.Kind == "brawl" ? $"{Life.First(who)} has grazed knuckles. I did not ask" : $"{Life.First(who)} has a cut across the palm. I did not ask", other.Id, null, null, "");
    }

    /// <summary>They come home to it, or reach for it, and tell the police.</summary>
    static void Noticed(World world, Case item, double now)
    {
        if (item.Kind is not ("theft" or "vandalism" or "lost")) return;
        var home = Crime.Find(world, item.Victim)?.HouseholdId;
        var who = world.Agents.Find((agent) => agent.Id == item.Victim && Notices(agent)) ?? world.Agents.Find((agent) => home != null && agent.HouseholdId == home && Grown.Is(agent) && Notices(agent));
        bool Notices(Agent agent) => SocialModel.PostureOf(agent) != "sleep" && !Law.Kept(world, agent.Id) && now - item.At >= (item.Kind == "vandalism" ? 5 : 60) && (item.Kind == "lost" ? agent.Id == item.Victim : Trail.PlaceOf(agent) == item.Place);
        if (who == null)
        {
            // (Whom it was done to is gone, or it was never missed.)
            if (now - item.At > 3 * 1440) (item.State, item.Closed) = ("closed", now);
            return;
        }
        var played = Family.Played(world, who.HouseholdId);
        if (item.Kind == "vandalism" && item.Marks is double glass)
        {
            // (What the purse truly has for it: that is what there is to make good.)
            item.Marks = Math.Min(glass, Math.Max(0, Math.Floor(Life.PurseOf(world, who))));
            Life.Spend(world, who, item.Marks.Value);
        }
        var text = item.Kind switch { "theft" => $"{Capital(item.What!.Split(" from ")[0])} gone. Somebody has been in here", "vandalism" => "Glass all over the front room", _ => $"I cannot find my {Thing(item)} anywhere" };
        foreach (var agent in world.Agents) if (agent.HouseholdId == who.HouseholdId && (item.Kind != "lost" || agent == who)) Life.AddMoodlet(world, agent, "petty:" + item.Kind, text, item.Kind == "lost" ? -4 : -6, item.Kind == "lost" ? "tense" : "angry", 1080);
        Life.Remember(world, who, "petty_" + item.Kind, text, null, -0.35, 42);
        Life.Tell(world, item.Kind switch { "theft" => $"Something has been taken from {House(item.Place)}", "vandalism" => $"Somebody has broken a window at {House(item.Place)}", _ => $"{Life.First(who)} has lost {(Thing(item) == "keys" ? "some keys" : $"a{(Thing(item) == "umbrella" ? "n" : "")} {Thing(item)}")}" }, new() { who.Id }, played, "news", 40,
            item.Kind == "lost" ? null : $"{Crime.Title(world, item)}. {Life.First(who)} has told the police");
        if (played) Actions.Notify(world, $"{Life.First(who)} has told the police about it");
        Crime.Reported(world, item, who.Id);
    }

    // ---- the switch

    /// <summary>The small cases are turned off: what was open is dropped, and whoever sat for one is free.</summary>
    internal static void Off(World world, CrimeState state)
    {
        var ids = state.Cases.Where((item) => !Crime.IsDark(item.Kind)).Select((item) => item.Id).ToHashSet();
        foreach (var agent in world.Agents)
            if (agent.Action is { PoliceOrder: { } order } shift && ids.Contains(order.File)) (shift.PoliceOrder, shift.Waypoints, shift.Label) = (null, null, null);
        foreach (var custody in state.Custody.ToList()) if (ids.Contains(custody.CaseId) && custody.State != "over") Law.End(world, custody, Life.Now(world), "released");
        // (What was lost and lay about comes back to them.)
        foreach (var item in state.Cases) if (item is { Kind: "lost", State: not ("solved" or "closed"), Marks: double marks } && Crime.Find(world, item.Victim) is { } owner) Life.Spend(world, owner, -marks);
        state.Cases.RemoveAll((item) => ids.Contains(item.Id));
        state.Custody.RemoveAll((item) => ids.Contains(item.CaseId));
        state.Events.RemoveAll((item) => ids.Contains(item.CaseId));
        state.Clues.RemoveAll((item) => ids.Contains(item.CaseId));
        state.SmallAt = null;
        foreach (var agent in world.Agents)
        {
            agent.Memory.RemoveAll((memory) => (memory.Kind ?? "").StartsWith("petty_", StringComparison.Ordinal) || (memory.Told ?? "").StartsWith("petty_", StringComparison.Ordinal));
            agent.Life?.Moodlets.RemoveAll((moodlet) => moodlet.Id.StartsWith("petty:", StringComparison.Ordinal));
        }
    }

    /// <summary>A memory of this in somebody else's words, or null.</summary>
    internal static string? Phrase(string kind, string teller, string about) => kind switch
    {
        "petty_hit" => $"{teller} says {about} hit them",
        "petty_saw" => $"{teller} saw {about} come to blows with somebody",
        "petty_noise" => $"{teller} cannot sleep for {about}'s noise",
        "petty_broke" => $"{teller} says {about} broke their window",
        "robbed" => $"{teller} says {about} took from them",
        _ => null,
    };
}
