using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The end of a long life: in sleep, of old age. (Another way there is only where the player has allowed dark stories: core/Sim/Crime.) Whoever loved them grieves, more
/// the closer they were, for days that slowly lighten; the lane gathers; their things and their marks go to
/// family. Nobody young is left on their own.
/// </summary>
public static class Passing
{
    static readonly string[] THINGS = { "reading glasses", "recipe book", "old wristwatch", "garden gloves", "woollen scarf", "box of letters", "tea caddy", "walking stick", "record collection", "darned blanket", "sketchbook", "brass compass" };

    static Agent? Find(World world, string? id) => id == null ? null : world.Agents.FirstOrDefault((agent) => agent.Id == id);

    /// <summary>In the small hours: has someone very old come to the end?</summary>
    internal static void Tick(World world)
    {
        var minute = world.Clock.Minute;
        if (minute < 3 * 60 || minute >= 3.5 * 60 || Lifespan.Of(world) == "off" || !(world.AgeYearsPerDay > 0)) return;
        foreach (var agent in world.Agents.Where((agent) => Aging.YearsOf(agent) >= Lifespan.LastYear(world, agent.Id)).ToList()) Die(world, agent);
    }

    internal static void NewDay(World world)
    {
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null) continue;
            // Grief that has worn thin turns into being glad of them.
            foreach (var memory in agent.Memory.Where((memory) => memory.Kind == "grief" && (memory.Weight ?? 0) < 24).ToList())
            {
                memory.Kind = "death";
                memory.Weight = 1;
                var name = Family.NameOf(world, memory.About);
                Life.Remember(world, agent, "fond", $"Thinks of {name}, and smiles", memory.About, 0.5, 60, 0.0012);
                Life.AddMoodlet(world, agent, "fond", $"Remembering {name} fondly", 4, "content", 1440);
            }
            // The last days are slower, and those close by see it.
            if (Aging.YearsOf(agent) >= Lifespan.LastYear(world, agent.Id) - 1.5 && Lifespan.Of(world) != "off")
                Life.AddMoodlet(world, agent, "winding-down", "Taking things slowly now", 1, "content", 1440);
        }
    }

    /// <summary>They died peacefully, in their sleep.</summary>
    public static void Die(World world, Agent agent) => Mourn(world, agent.Id, agent.Name, agent.HouseholdId, Math.Floor(Aging.YearsOf(agent)), Depart(world, agent));

    /// <summary>
    /// Off the lane, with everything of theirs passed on; returns who they were close to. The rest (<see cref="Mourn"/>) comes when
    /// it is known: at once for a death at home in bed, later for one nobody has found yet (core/Sim/Crime).
    /// </summary>
    internal static List<(Agent Who, double How, string Relation)> Depart(World world, Agent agent, Body? unfound = null)
    {
        var life = Life.Ensure(world);
        var id = agent.Id;
        var close = new List<(Agent Who, double How, string Relation)>();
        foreach (var other in world.Agents)
            if (other.Id != id && other.Life != null) close.Add((other, Family.Fondness(world, other, id), Family.Relation(world, id, other.Id)));
        close = close.OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal).ToList();

        // Written in the tree before anything of theirs is taken off the lane.
        var state = Family.StateOf(world);
        var person = Family.PersonOf(state, id);
        if (person == null)
        {
            // Older worlds can have no family tree until their first death.
            person = new TreePerson { Id = id, Name = agent.Name, Frame = agent.Look?.Person.Frame ?? agent.Appearance.Frame };
            state.People.Add(person);
        }
        (person.Died, person.Aged) = (world.Clock.Day, Math.Floor(Aging.YearsOf(agent)));
        if (Life.PartnerOf(world, id) is { } partner) Family.Pair(world, id, partner);
        Family.Count(world, "died");
        // Check before the bonds are removed. An undiscovered death stays private.
        if (unfound == null && Life.Concerns(world, new List<string> { id }.Concat(close.Take(2).Select((row) => row.Who.Id)).ToList(), "died"))
            Actions.Notify(world, FormattableString.Invariant($"{Life.First(agent)} died peacefully at {Math.Floor(Aging.YearsOf(agent)):0}"));
        if (agent.Role == "player") HandOver(world, agent, close);
        Leave(world, agent, close, unfound);
        return close;
    }

    /// <summary>What somebody left goes to whoever is theirs elsewhere, and they are told so.</summary>
    internal static void Inherit(World world, string? heirId, string name, double marks)
    {
        if (world.Economy == null || marks <= 0 || Find(world, heirId) is not { } heir) return;
        var homes = world.Economy.Households.ToList();
        var to = homes.FindIndex((item) => item.Id == heir.HouseholdId);
        if (to < 0) return;
        homes[to] = homes[to] with { Marks = homes[to].Marks + marks, Envelopes = Economy.Money.AddEnvelopes(homes[to].Envelopes, Economy.Money.Allocate(marks, homes[to].BudgetShares)) };
        world.Economy = world.Economy with { Households = homes };
        if (heir.Life != null) Life.Remember(world, heir, "left_marks", FormattableString.Invariant($"{name} left us {marks:0} marks"), null, 0.3, 44);
    }

    /// <summary>Off the lane alive, for good: everything lets go of them as it would, and the tree says that they went. Returns who they were close to.</summary>
    internal static List<(Agent Who, double How, string Relation)> MoveAway(World world, Agent agent)
    {
        var close = world.Agents.Where((other) => other.Id != agent.Id && other.Life != null).Select((other) => (Who: other, How: Family.Fondness(world, other, agent.Id), Relation: Family.Relation(world, agent.Id, other.Id)))
            .OrderByDescending((row) => row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal).ToList();
        if (Life.PartnerOf(world, agent.Id) is { } partner) Family.Pair(world, agent.Id, partner);
        if (Family.PersonOf(Family.StateOf(world), agent.Id) is { } person) person.Left = world.Clock.Day;
        Family.Count(world, "left");
        if (agent.Role == "player") HandOver(world, agent, close);
        Leave(world, agent, close);
        return close;
    }

    /// <summary>
    /// The lane knows they are dead: grief, a keepsake, the farewell. <paramref name="killed"/>: not of old age but by somebody's
    /// hand, which is told as it is.
    /// </summary>
    internal static void Mourn(World world, string id, string fullName, string householdId, double years, List<(Agent Who, double How, string Relation)> close, bool killed = false)
    {
        var state = Family.StateOf(world);
        var name = fullName.Split(' ')[0] is { Length: > 0 } first ? first : fullName;
        foreach (var (who, how, relation) in close)
        {
            // (The words are this one's to the one who died: "my mother".)
            var word = Family.Relation(world, who.Id, id);
            if (how < 22 && word == "")
            {
                // (A child is told that they are gone, and no more. The rest is of the dark kind, and goes with it when that is turned off.)
                var spared = killed && !Grown.Is(who);
                Life.Remember(world, who, killed && !spared ? "dark_news" : "heard_death", spared ? $"{name} is gone" : killed ? $"{name} was killed" : FormattableString.Invariant($"{name} died in their sleep, at {years:0}"), null, killed && !spared ? -0.45 : -0.2, killed && !spared ? 52 : 34);
                continue;
            }
            var weight = Math.Min(96, 42 + how * 0.5);
            var days = Math.Min(16, 5 + how / 9);
            var memory = Life.Remember(world, who, "grief", word is "" or "partner" ? $"{name} is gone" : $"My {word} {name} is gone", id, -0.95, weight, (weight - 20) / (days * 1440));
            memory.About = id;
            Life.AddMoodlet(world, who, "grief", $"Missing {name}", -Math.Round(5 + how / 9), "sad", 1440 * (how >= 45 ? 3 : 1.5));
            if (how >= 60 || who.HouseholdId == householdId) who.Life!.OffDay = Math.Floor(world.Clock.Day);
        }
        // Friends go to those hit hardest.
        foreach (var (who, how, _) in close.Where((row) => row.How >= 50).Take(3))
            foreach (var friend in Family.Close(world, who.Id, 35).Where((other) => other.HouseholdId != who.HouseholdId).Take(2))
                Wants.Offer(world, friend, "talk", who.Id, $"Be there for {Life.First(who)}", true);
        // Something of theirs, for whoever was closest.
        var heir = close.FirstOrDefault((row) => row.Relation != "").Who ?? close.FirstOrDefault((row) => row.How >= 40).Who;
        if (heir != null)
        {
            var what = THINGS[(int)(Life.Hash(world, id, "keepsake") * THINGS.Length)];
            state.Keepsakes.Add(new Keepsake { From = id, Holder = heir.Id, What = what, Day = world.Clock.Day });
            Life.Remember(world, heir, "keepsake", $"I have {name}'s {what} now", null, 0.35, 62, 0.0015);
        }
        var about = new List<string> { id }.Concat(close.Take(2).Select((row) => row.Who.Id)).ToList();
        if (killed) Crime.Say(world, $"{name} has been killed", about, 100, FormattableString.Invariant($"{fullName} was killed, at {years:0}"));
        else Life.Tell(world, FormattableString.Invariant($"{name} died peacefully at {years:0}"), about, false, "died", 100, FormattableString.Invariant($"{fullName} died peacefully in their sleep, at {years:0}"));
        // The lane gathers the next afternoon.
        var today = Math.Floor(world.Clock.Day);
        var guests = close.Where((row) => row.How >= 8 || row.Relation != "").Select((row) => row.Who.Id).ToList();
        foreach (var host in close.Where((row) => Grown.Is(row.Who) && !Law.Kept(world, row.Who.Id)).Take(4))
        {
            if (Happenings.HostGathering(world, host.Who.Id, "farewell", $"Remembering {name}", today + 1, 17 * 60, 19 * 60, "cinder-green", guests) is not { } item) continue;
            state.Occasions.Add(new Occasion { EventId = item.Id, Kind = "farewell", About = id, Name = name });
            break;
        }
    }

    /// <summary>The played person has died: play passes to family, at home first, or to whoever was closest.</summary>
    static void HandOver(World world, Agent agent, List<(Agent Who, double How, string Relation)> close)
    {
        // (Never to whoever did it, or is known to nobody to have done something of the kind, while there is anybody else.)
        var next = close.OrderByDescending((row) => (Crime.Unanswered(world, row.Who.Id) ? -4000 : 0) + (Grown.Is(row.Who) ? 1000 : 0) - (Law.Kept(world, row.Who.Id) ? 700 : 0) + (row.Who.HouseholdId == agent.HouseholdId ? 400 : 0) + (row.Relation != "" ? 200 : 0) + row.How).ThenBy((row) => row.Who.Id, StringComparer.Ordinal).FirstOrDefault().Who;
        if (next == null) return;
        // (What the player had told them before is still theirs to do.)
        var told = Consent.Told(next);
        Consent.Control(world, next);
        if (!told)
        {
            Actions.CancelAction(world, next);
            next.Queue = null;
        }
        Actions.Notify(world, $"{Life.First(agent)} is gone. You carry on as {Life.First(next)}");
    }

    /// <summary>Take someone off the lane: every list that has them lets go, and their home and marks pass on.</summary>
    static void Leave(World world, Agent agent, List<(Agent Who, double How, string Relation)> close, Body? unfound = null)
    {
        var id = agent.Id;
        Actions.CancelAction(world, agent);
        if (SocialModel.GroupOf(world, id) != null) Actions.LeaveTalk(world, agent);
        SocialModel.DropMember(world, id);
        foreach (var obj in world.Objects) if (obj.OccupantId == id) obj.OccupantId = null;
        var home = Households.HouseholdById(world, agent.HouseholdId);
        world.Agents.Remove(agent);
        home?.MemberIds.Remove(id);
        // Anyone young still at home, with nobody grown: someone who loves them takes them in, first of all.
        if (home != null) TakeIn(world, home);
        var last = home != null && home.MemberIds.Count == 0;
        if (world.Economy != null)
        {
            var homes = world.Economy.Households.ToList();
            var at = homes.FindIndex((item) => item.Id == agent.HouseholdId);
            if (at >= 0)
            {
                var mine = homes[at] with { MemberIds = homes[at].MemberIds.Where((member) => member != id).ToList(), Employments = homes[at].Employments.Where((job) => job.CharacterId != id).ToList() };
                homes[at] = mine;
                if (last)
                {
                    var heir = close.FirstOrDefault((row) => row.Relation != "" && row.Who.HouseholdId != mine.Id).Who;
                    // (Of somebody nobody has found yet, nobody inherits: it waits until they are.)
                    if (unfound != null && heir != null)
                    {
                        (unfound.Heir, unfound.Marks) = (heir.Id, mine.Marks);
                        homes[at] = mine = mine with { Marks = 0, Envelopes = Economy.Money.Allocate(0, mine.BudgetShares) };
                    }
                    var to = heir == null || unfound != null ? -1 : homes.FindIndex((item) => item.Id == heir.HouseholdId);
                    if (to >= 0)
                    {
                        homes[to] = homes[to] with { Marks = homes[to].Marks + mine.Marks, Envelopes = Economy.Money.AddEnvelopes(homes[to].Envelopes, mine.Envelopes) };
                        homes[at] = mine with { Marks = 0, Envelopes = Economy.Money.Allocate(0, mine.BudgetShares) };
                        if (mine.Marks > 0) Life.Remember(world, heir!, "left_marks", FormattableString.Invariant($"{Life.First(agent)} left us {mine.Marks:0} marks"), null, 0.3, 44);
                    }
                }
                world.Economy = world.Economy with { Households = homes };
            }
        }
        if (last && home!.Id != "ash") world.Visits.RemoveAll((visit) => visit.HostHouseholdId == home.Id);
        // (As long as nobody knows that nobody lives there any more, it is their house on every list: see Crime.Unfound.)
        if (last && unfound == null) Closed(world, home!.Id);
        world.Visits.RemoveAll((visit) => visit.GuestId == id);
        world.Relationships.RemoveAll((row) => row.A == id || row.B == id);
        world.Society?.Feelings.RemoveAll((row) => row.From == id || row.To == id);
        world.Society?.Kin.RemoveAll((row) => row.A == id || row.B == id);
        if (world.Life is { } life)
        {
            foreach (var bond in life.Bonds.Where(b => b.MeetingId != null && (b.A == id || b.B == id)))
                if (Happenings.EventById(world, bond.MeetingId) is { } meeting) meeting.State = "off";
            life.Bonds.RemoveAll((bond) => bond.A == id || bond.B == id);
            life.Promises.RemoveAll((row) => row.From == id || row.To == id);
            life.Scenes?.RemoveAll((scene) => scene.A == id || scene.B == id);
            life.Family?.Wait.Where((row) => row.Key.Split('|').Contains(id)).Select((row) => row.Key).ToList().ForEach((key) => life.Family.Wait.Remove(key));
        }
        if (world.BondCity is { } city)
        {
            city.People.RemoveAll((row) => row.Id == id);
            city.Bonds.RemoveAll((row) => row.FromId == id || row.ToId == id);
            city.Memories.RemoveAll((row) => row.ActorId == id || row.ParticipantA == id || row.ParticipantB == id);
        }
        foreach (var item in world.Town?.Events ?? new())
        {
            item.Invited?.Remove(id);
            if (item.HostId == id && item.State is "planned" or "on" && item.HostId == id) item.State = "off";
        }
        foreach (var other in world.Agents) other.Life?.Wants.RemoveAll((want) => want.Target == id);
        LifeSave.LetGo(world);
        Crime.Gone(world, id);
    }

    /// <summary>Nobody lives there any more: the household is no more, and the house is free. (Ash House stays on the list, empty.)</summary>
    internal static void Closed(World world, string id)
    {
        if (Households.HouseholdById(world, id) is not { MemberIds.Count: 0 } home) return;
        if (world.Economy != null && id != "ash")
            world.Economy = world.Economy with
            {
                Households = world.Economy.Households.Where((item) => item.Id != id).ToList(),
                Leases = world.Economy.Leases.Select((lease) => lease.OccupantHouseholdId == id ? lease with { OccupantHouseholdId = null } : lease).ToList(),
            };
        HomePlots.Release(world, home);
        if (id == "ash") return;
        world.Households.Remove(home);
        world.Life?.Tidy.Remove(id);
        world.Life?.Works?.Table?.Remove(id);
    }

    /// <summary>Children and little ones in a home with nobody grown go to live with someone who is.</summary>
    internal static void TakeIn(World world, Household home)
    {
        if (Family.GrownAt(world, home.Id).Count > 0) return;
        // (Whoever is grown, of this home and in a cell, has them back when they come out.)
        var waits = home.MemberIds.Where((id) => Law.Kept(world, id)).Select((id) => Law.CustodyOf(world, id)!).ToList();
        void Until(string child) { foreach (var custody in waits) if (!custody.Children.Contains(child)) custody.Children.Add(child); }
        foreach (var id in home.MemberIds.ToList())
        {
            // (Somebody grown is still of this home, and locked in: the house waits for them.)
            if (Find(world, id) is not { } child || Grown.Is(child) || Guardian(world, id, home.Id) is not { } guardian) continue;
            Life.Relocate(world, child, guardian.HouseholdId);
            Until(id);
            Life.Remember(world, child, "taken_in", $"{Life.First(guardian)} took me in", guardian.Id, 0.6, 80);
            Life.AddMoodlet(world, guardian, "taken-in", $"{Life.First(child)} has a home here", 6, "happy", 1440);
            Life.Tell(world, $"{Life.First(child)} lives with {Life.First(guardian)} now", new List<string> { child.Id, guardian.Id }, true, "moved", 84, $"{Life.First(guardian)} took {Life.First(child)} in");
        }
        foreach (var infant in Family.InfantsAt(world, home.Id).ToList())
        {
            if (Guardian(world, infant.Id, home.Id) is not { } guardian) continue;
            infant.HouseholdId = guardian.HouseholdId;
            Until(infant.Id);
            Furnish.Cot(world, guardian.HouseholdId);
            Life.Tell(world, $"{infant.Name.Split(' ')[0]} lives with {Life.First(guardian)} now", new List<string> { guardian.Id }, true, "moved", 84, $"{Life.First(guardian)} took little {infant.Name.Split(' ')[0]} in");
        }
    }

    /// <summary>Who would raise them: a parent living elsewhere, then family, then whoever is fondest, with a bed to spare if anyone has.</summary>
    internal static Agent? Guardian(World world, string id, string? notHome)
    {
        var parents = Family.PersonOf(world, id)?.Parents ?? new();
        Agent? best = null;
        var most = double.NegativeInfinity;
        foreach (var agent in world.Agents)
        {
            if (!Grown.Is(agent) || agent.HouseholdId == notHome || agent.Id == id || Law.Kept(world, agent.Id)) continue;
            var how = Family.Fondness(world, agent, id) + (parents.Contains(agent.Id) ? 500 : Family.Relation(world, id, agent.Id) != "" ? 100 : 0);
            foreach (var parent in parents) how += Family.Fondness(world, agent, parent) * 0.3;
            if (Lodging.BedRoom(world, agent.HomeChunkId) <= 0) how -= 120;
            if (how > most) { most = how; best = agent; }
        }
        return best;
    }
}
