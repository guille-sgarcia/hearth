using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// Everything that was somebody's in the minute they were killed, as the lane's lists had it. Nobody knows yet, so every list a player can read goes on
/// having it (<see cref="Believed"/>); it goes when they are found.
/// </summary>
public sealed class Left : JsObject
{
    public Agent Who { get; set; } = new();
    /// <summary>Their place among everybody, and in their household.</summary>
    public double At { get; set; }
    public double Seat { get; set; }
    public Economy.Employment? Job { get; set; }
    /// <summary>The other side of a private conversation in the instant before it ended.</summary>
    public Action? Reply { get; set; }
    /// <summary>People the household could see through this member in that instant, for the HUD only.</summary>
    public List<string>? InView { get; set; }
    /// <summary>What they chose to do last, and why: a line on their card that no save has.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public string? Why { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public string? WhyWhat { get; set; }
    public List<Relationship> Relationships { get; set; } = new();
    public List<DirectedFeelings> Feelings { get; set; } = new();
    public List<KinLink> Kin { get; set; } = new();
    public List<PairBond> Bonds { get; set; } = new();
    public List<Promise> Promises { get; set; } = new();
    public List<LeftWant> Wants { get; set; } = new();
    public List<LeftEvent> Events { get; set; } = new();
}

/// <summary>What somebody else wished for with them.</summary>
public sealed class LeftWant : JsObject
{
    public string Of { get; set; } = "";
    public double At { get; set; }
    public Want Want { get; set; } = new();
}

/// <summary>Something they had asked others to, or were asked to.</summary>
public sealed class LeftEvent : JsObject
{
    public string Id { get; set; } = "";
    public string State { get; set; } = "";
    public double? Invited { get; set; }
}

/// <summary>
/// The lane as anybody takes it to be: with those in it who have been killed and not been found. What is read for a screen is read through this, so
/// that nothing on any screen changes in the minute somebody dies. The sim itself never does: for it they are gone.
/// </summary>
public static class Believed
{
    [ThreadStatic] static World? _now;

    /// <summary>What is theirs, before the lane lets go of it.</summary>
    internal static Left Of(World world, Agent agent)
    {
        var id = agent.Id;
        var left = new Left
        {
            Who = JsJson.CloneExact(agent), At = world.Agents.IndexOf(agent), Seat = Households.HouseholdById(world, agent.HouseholdId)?.MemberIds.IndexOf(id) ?? 0,
            Job = world.Economy?.Households.SelectMany((home) => home.Employments).FirstOrDefault((job) => job.CharacterId == id),
            Relationships = world.Relationships.Where((row) => row.A == id || row.B == id).ToList(),
            Feelings = world.Society?.Feelings.Where((row) => row.From == id || row.To == id).ToList() ?? new(),
            Kin = world.Society?.Kin.Where((row) => row.A == id || row.B == id).ToList() ?? new(),
            Bonds = world.Life?.Bonds.Where((row) => row.A == id || row.B == id).ToList() ?? new(),
            Promises = world.Life?.Promises.Where((row) => row.From == id || row.To == id).ToList() ?? new(),
        };
        // (Whoever is played when it happens: it is not them any more.)
        left.Who.Role = "resident";
        // Keep the other cards steady when a housemate disappears between checks.
        // Do not write a new sighting or reveal anybody's position at that moment.
        if (world.Life?.Crime?.SeenBy == agent.HouseholdId && Family.Played(world, agent.HouseholdId))
            left.InView = world.Agents.Where(other => Sees(agent, other, Trail.PlaceOf(other))).Select(other => other.Id).ToList();
        if (Channels.LiveTalk(agent)?.PartnerId is { } partner &&
            Life.Find(world, partner)?.Action is { Type: "talk" } reply && reply.PartnerId == id)
            left.Reply = JsJson.CloneExact(reply);
        // (How they felt is worked out by the minute and never saved: kept here, and worked out once more after a load.)
        if (left.Who.Life is { } theirs && agent.Life is { } was) (theirs.Mood, theirs.Shown, theirs.Feeling) = (was.Mood, was.Shown, was.Feeling);
        if (agent.Life is { } last) (left.Why, left.WhyWhat) = (last.Why, last.WhyWhat);
        LookApply.SetLook(left.Who, left.Who.Look);
        foreach (var other in world.Agents)
            if (other.Id != id && other.Life is { } life)
                for (var n = 0; n < life.Wants.Count; n++) if (life.Wants[n].Target == id) left.Wants.Add(new LeftWant { Of = other.Id, At = n, Want = life.Wants[n] });
        var meetings = left.Bonds.Select((bond) => bond.MeetingId).OfType<string>().ToHashSet();
        foreach (var item in world.Town?.Events ?? new())
            if (item.State is "planned" or "on" && (item.HostId == id || item.Invited?.Contains(id) == true || meetings.Contains(item.Id)))
                left.Events.Add(new LeftEvent { Id = item.Id, State = item.State, Invited = item.Invited?.IndexOf(id) is >= 0 and var at ? at : null });
        return left;
    }

    /// <summary>Somebody is asked round whom nobody knows to be dead: they stand on the list, until they are found.</summary>
    internal static void Asked(World world, TownEvent item, List<string> guests)
    {
        foreach (var body in world.Life?.Crime?.Bodies ?? new())
            if (body.Left is { } left && guests.IndexOf(body.Who) is >= 0 and var at) left.Events.Add(new LeftEvent { Id = item.Id, State = item.State, Invited = at });
    }

    /// <summary>Somebody who has been killed and not been found, as they were; null for anybody else.</summary>
    public static Agent? Unfound(World world, string? id) => id == null ? null : world.Life?.Crime?.Bodies.Find((body) => body.Who == id)?.Left?.Who;

    /// <summary>
    /// Read something as it is believed to be. What is put back is taken out again before anything else runs; nothing that <paramref name="read"/> adds to
    /// those lists stays.
    /// </summary>
    public static T In<T>(World world, Func<T> read)
    {
        if (ReferenceEquals(_now, world) || world.Life?.Crime?.Bodies is not { Count: > 0 } bodies || !bodies.Exists((body) => body.Left != null)) return read();
        var undo = new List<System.Action>();
        var before = _now;
        _now = world;
        try
        {
            var (agents, relationships, economy) = (world.Agents, world.Relationships, world.Economy);
            undo.Add(() => (world.Agents, world.Relationships, world.Economy) = (agents, relationships, economy));
            (world.Agents, world.Relationships) = (agents.ToList(), relationships.ToList());
            if (world.Society is { } society)
            {
                var (feelings, kin, index) = (society.Feelings, society.Kin, society.Index);
                undo.Add(() => (society.Feelings, society.Kin, society.Index) = (feelings, kin, index));
                (society.Feelings, society.Kin, society.Index) = (feelings.ToList(), kin.ToList(), null);
            }
            var life = world.Life!;
            var (bonds, promises) = (life.Bonds, life.Promises);
            undo.Add(() => (life.Bonds, life.Promises) = (bonds, promises));
            (life.Bonds, life.Promises) = (bonds.ToList(), promises.ToList());
            foreach (var body in bodies) if (body.Left is { } left) Back(world, left, undo);
            // Cancellation ends both sides in the simulation. Until the clock advances,
            // show the same conversation on both cards, without restarting it.
            foreach (var body in bodies)
                if (body.At == Life.Now(world) && body.Left is { Reply: { Type: "talk" } reply } left &&
                    reply.PartnerId == body.Who && Channels.LiveTalk(left.Who)?.PartnerId is { } partner &&
                    Life.Find(world, partner) is { Action: null } other)
                {
                    undo.Add(() => other.Action = null);
                    other.Action = reply;
                }
            foreach (var body in bodies) if (body.Left?.Who is { Life: { Feeling: null } } who) Moods.Refresh(world, who);
            return read();
        }
        finally
        {
            for (var n = undo.Count - 1; n >= 0; n--) undo[n]();
            _now = before;
        }
    }

    static void Back(World world, Left left, List<System.Action> undo)
    {
        static int At(double at, int count) => (int)Math.Clamp(at, 0, count);
        var id = left.Who.Id;
        if (world.Agents.Exists((agent) => agent.Id == id)) return;
        world.Agents.Insert(At(left.At, world.Agents.Count), left.Who);
        if (left.Who.Life is { } life) (life.Why, life.WhyWhat) = (left.Why ?? "", left.WhyWhat ?? "");
        if (Households.HouseholdById(world, left.Who.HouseholdId) is { } home && !home.MemberIds.Contains(id))
        {
            var members = home.MemberIds;
            undo.Add(() => home.MemberIds = members);
            home.MemberIds = members.ToList();
            home.MemberIds.Insert(At(left.Seat, members.Count), id);
        }
        if (world.Economy != null)
            world.Economy = world.Economy with
            {
                Households = world.Economy.Households.Select((item) => item.Id != left.Who.HouseholdId ? item : item with
                {
                    MemberIds = item.MemberIds.Contains(id) ? item.MemberIds : item.MemberIds.Append(id).ToList(),
                    Employments = left.Job == null ? item.Employments : item.Employments.Append(left.Job).ToList(),
                }).ToList(),
            };
        // (Only between them and whoever is still there: somebody else may have gone since.)
        var here = world.Agents.Select((agent) => agent.Id).ToHashSet();
        world.Relationships.AddRange(left.Relationships.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Society?.Feelings.AddRange(left.Feelings.Where((row) => here.Contains(row.From) && here.Contains(row.To)));
        world.Society?.Kin.AddRange(left.Kin.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Life!.Bonds.AddRange(left.Bonds.Where((row) => here.Contains(row.A) && here.Contains(row.B)));
        world.Life.Promises.AddRange(left.Promises.Where((row) => here.Contains(row.From) && here.Contains(row.To)));
        foreach (var of in left.Wants.GroupBy((row) => row.Of))
        {
            if (world.Agents.Find((agent) => agent.Id == of.Key)?.Life is not { } other) continue;
            var wants = other.Wants;
            undo.Add(() => other.Wants = wants);
            other.Wants = wants.ToList();
            foreach (var row in of) if (!other.Wants.Exists((want) => want.Id == row.Want.Id)) other.Wants.Insert(At(row.At, other.Wants.Count), row.Want);
        }
        foreach (var row in left.Events)
        {
            // (Until its hour has come and gone: then it has not taken place, and that is so.)
            if (world.Town?.Events.Find((one) => one.Id == row.Id) is not { } item || item.Day * 1440 + item.Start <= Life.Now(world)) continue;
            var (state, invited) = (item.State, item.Invited);
            undo.Add(() => (item.State, item.Invited) = (state, invited));
            if (state == "off") item.State = row.State;
            if (row.Invited is not { } seat || invited == null || invited.Contains(id)) continue;
            item.Invited = invited.ToList();
            item.Invited.Insert(At(seat, invited.Count), id);
        }
    }

    // ---- where somebody is taken to be

    /// <summary>Hours after which it is said when somebody was last seen, whoever it is and for whatever reason.</summary>
    public const double UNSEEN = 6 * 60;

    /// <summary>It matters what the house knows: dark stories are on, or somebody lies unfound. Else everybody is where they are.</summary>
    static bool Matters(World world) => world.Life?.Crime is { } state && (state.Bodies.Count > 0 || Crime.DarkOf(world) != "off");

    static bool Sees(Agent eye, Agent other, string place) => eye.Id != other.Id && (place != "cinder-street" && Trail.PlaceOf(eye) == place || Sight.Sees(eye, other, Sight.RANGE));

    // Between sighting records, trust what the household sees now. A saved copy
    // temporarily on the HUD can neither see nor be seen.
    static bool Visible(World world, Agent other)
    {
        if (Unfound(world, other.Id) != null || world.Agents.Find(agent => agent.Role == "player") is not { } me) return false;
        var place = Trail.PlaceOf(other);
        return world.Agents.Exists(eye => eye.HouseholdId == me.HouseholdId && Unfound(world, eye.Id) == null && Sees(eye, other, place));
    }

    /// <summary>
    /// Every ten minutes, while dark stories are on: whom those of the played house have before their eyes, and where. Of whoever was killed it goes on
    /// saying when that was, as of somebody who is only out.
    /// </summary>
    internal static void Look(World world, CrimeState state, double now)
    {
        if (Math.Floor(now) % 10 != 0) return;
        if (Crime.DarkOf(world) == "off" || world.Agents.Find((agent) => agent.Role == "player") is not { } me)
        {
            if (state.LastSeen.Count > 0) (state.LastSeen, state.LastSpot) = (new(), new());
            state.SeenBy = null;
            return;
        }
        // (Another house is played: what this one has seen nobody has written down.)
        if (state.SeenBy != me.HouseholdId) (state.SeenBy, state.LastSeen, state.LastSpot) = (me.HouseholdId, new(), new());
        var eyes = world.Agents.Where((agent) => agent.HouseholdId == me.HouseholdId).ToList();
        foreach (var other in world.Agents)
        {
            var place = Trail.PlaceOf(other);
            if (!eyes.Exists((eye) => Sees(eye, other, place))) continue;
            state.LastSeen[other.Id] = now;
            if (!state.LastSpot.TryGetValue(other.Id, out var spot)) state.LastSpot[other.Id] = spot = new();
            (spot.X, spot.Z, spot.Story) = (other.X, other.Z, other.Story ?? 0);
        }
        foreach (var (id, _) in state.LastSeen.ToList())
            if (!world.Agents.Exists((agent) => agent.Id == id) && !state.Bodies.Exists((body) => body.Who == id)) { state.LastSeen.Remove(id); state.LastSpot.Remove(id); }
    }

    /// <summary>When they stop work today, if it is their hours now: by their timetable, which the house knows, and not by where they are.</summary>
    static CommuteJob? AtWork(World world, Agent agent) => Commute.Today(world, agent) is { } job && world.Clock.Minute >= job.Start && world.Clock.Minute < job.End ? job : null;

    /// <summary>"20:00", "20:00 yesterday", "20:00 on Tuesday": the half hour before.</summary>
    static string When(World world, double at)
    {
        var half = Math.Floor((at - 1) / 30) * 30;
        var day = Math.Floor(half / 1440);
        return $"{Time.FormatClock(half % 1440)}{(Math.Floor(world.Clock.Day) - day) switch { <= 0 => "", 1 => " yesterday", < 7 => $" on {Calendar.WeekdayName(day)}", _ => ", days ago" }}";
    }

    /// <summary>
    /// What the house can say of somebody who is not before their eyes: "At work until 13:00" in their hours, or, after some hours out of sight, "Last seen
    /// at 20:00". Null: they are here, or were until lately, or nobody has kept count. The same of the living and of whoever lies unfound.
    /// </summary>
    public static string? Out(World world, string id)
    {
        if (world.Life?.Crime is not { SeenBy: not null } state || Law.Kept(world, id)) return null;
        var now = Life.Now(world);
        var seen = state.LastSeen.TryGetValue(id, out var at) ? at : (double?)null;
        if (now - seen <= 10) return null;
        if (state.Bodies.Count > 0 && state.Bodies.Exists(body => body.At == now && body.HouseholdId == state.SeenBy &&
            body.Left?.InView?.Contains(id) == true)) return null;
        return In(world, () =>
        {
            if (world.Agents.Find((agent) => agent.Id == id) is { } agent)
            {
                var job = AtWork(world, agent);
                if ((job != null || now - seen >= UNSEEN) && Visible(world, agent)) return null;
                if (job != null) return $"At work until {Time.FormatClock(job.End)}";
            }
            return now - seen >= UNSEEN ? $"Last seen at {When(world, seen!.Value)}" : null;
        });
    }

    /// <summary>Where to look for somebody. <paramref name="Line"/>: why there; null: they are there, and can be followed.</summary>
    public sealed record Spotted(double X, double Z, double Story, string? Line);

    /// <summary>
    /// Somebody of the house is asked to show where they are. Whom one of them has before their eyes they go to. Anybody else, living or not, they look for
    /// where a housemate would: at work in their hours, else where they were last seen, else at their door.
    /// </summary>
    public static Spotted? Seek(World world, string id)
    {
        Spotted Here(Agent agent) => new(agent.X, agent.Z, agent.Story ?? 0, null);
        var there = world.Agents.Find((agent) => agent.Id == id);
        if (!Matters(world) || there != null && (there.Role == "player" || Law.Kept(world, id))) return there == null ? null : Here(there);
        if (there != null && Visible(world, there)) return Here(there);
        return In(world, () =>
        {
            if (world.Agents.Find((agent) => agent.Id == id) is not { } agent) return null;
            if (AtWork(world, agent) is { } job) return new Spotted(job.Site.UseX, job.Site.UseZ, 0, $"{Life.First(agent)} is at work here until {Time.FormatClock(job.End)}");
            if (world.Life!.Crime!.LastSeen.TryGetValue(id, out var at) && world.Life.Crime.LastSpot.TryGetValue(id, out var spot)) return new Spotted(spot.X, spot.Z, spot.Story, $"{Life.First(agent)} was last seen here at {When(world, at)}");
            return Households.DoorStep(agent.HomeChunkId) is { } door ? new Spotted(door.X, door.Z, 0, $"{Life.First(agent)} lives here") : null;
        });
    }

    // ---- who comes to the door

    /// <summary>
    /// Somebody who lives alone is wanted, to be played. Null: they come to the door. Else what is said, and it is said of the living as well: asleep, at work,
    /// out, in the bath or with a guest more often than not, and otherwise now and then, for two hours at a time. Often enough at every hour that it means
    /// nothing, and seldom enough that a house of one can be played. Only where somebody could lie dead in there without the player knowing.
    /// </summary>
    public static string? NobodyAnswers(World world, string householdId)
    {
        if (world.Life?.Crime is not { } state || state.Bodies.Count == 0 && Crime.DarkOf(world) != "everyone" || Households.HouseholdById(world, householdId) is not { } home) return null;
        var here = world.Agents.Where((agent) => home.MemberIds.Contains(agent.Id)).ToList();
        if (here.Exists((agent) => agent.Role == "player") || In(world, () => world.Agents.Count((agent) => agent.HouseholdId == home.Id)) != 1) return null;
        return here.Count == 1 && Comes(world, here[0]) ? null : $"Nobody answers at {home.Name} just now. Try again later";
    }

    static bool Comes(World world, Agent agent)
    {
        if (Law.Kept(world, agent.Id)) return true;
        var busy = !Commute.AtHome(agent) || SocialModel.PostureOf(agent) == "sleep" || SocialModel.GroupOf(world, agent.Id) != null || AtWork(world, agent) != null
            || Channels.RunningActivities(agent).Exists((action) => action.Type is "shift" or "ride" || action.Clip is "wash" or "bathe" or "soak" or "toilet");
        return Life.Hash(world, agent.HouseholdId, "door", Math.Floor(Life.Now(world) / 120)) >= (busy ? 0.65 : 0.45);
    }
}
