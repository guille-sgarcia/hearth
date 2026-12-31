using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public sealed record GroupMove(string AgentId, double X, double Z, double Story, string PartnerId, double Yaw, bool Hold, double Revision);

public sealed record GroupPair(string A, string B, double Delta, bool Pleasant);

public sealed record GroupClose(List<string> MemberIds, List<GroupPair> Pairs, string Tone)
{
    /// <summary>Who began the talk, and who it was aimed at.</summary>
    public List<BondChange>? Changes { get; init; }
    public string StartedBy { get; init; } = "";
    public string FocusId { get; init; } = "";
}

public sealed class NewsInput
{
    public string Kind = "";
    public string Text = "";
    public List<string> About = new();
    public string FromId = "";
    public string? OpeningId;
}

/// <summary>social/model.ts: feelings, kin, openings, news and conversation groups.</summary>
public static class SocialModel
{
    const double RING = 0.95;

    sealed class Flag { }
    static readonly ConditionalWeakTable<Agent, Flag> SPEAKING = new();

    public static bool IsSpeaking(Agent agent) => SPEAKING.TryGetValue(agent, out _);

    public static void MarkSpeaking(World world)
    {
        var groups = world.Society?.Groups;
        foreach (var agent in world.Agents)
        {
            var voiced = false;
            if (groups != null) foreach (var group in groups) if (group.MemberIds.Contains(agent.Id)) { voiced = true; break; }
            var was = SPEAKING.TryGetValue(agent, out _);
            if (voiced == was) continue;
            if (voiced) SPEAKING.AddOrUpdate(agent, new Flag());
            else SPEAKING.Remove(agent);
        }
    }

    static double Clamp(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(0, Math.Min(100, JsMath.Round(value)));
    }

    static double Mix(string from, string to, double salt)
    {
        var h = JsInt.ToUint32(salt);
        if (h == 0) h = 1;
        var text = $"{from}>{to}:{JsNumber.Format(salt)}";
        foreach (var c in text) h = unchecked((uint)((int)(h ^ c) * 16777619));
        return h / 4294967296.0;
    }

    static Society Blank() => new()
    {
        Feelings = new(), Kin = new(), Openings = new(), News = new(), Groups = new(), Marks = new(), Gatherings = new(), NextId = 1,
    };

    static readonly (string Id, string Place, string Detail)[] OPENINGS =
    {
        ("harbor-hands", "the harbor desk", "The harbor desk wants another pair of hands in the morning."),
        ("print-morning", "the print shop", "The print shop has a morning opening."),
    };

    static string[] OpeningSeed(string id) => id switch
    {
        "harbor-hands" => new[] { "jonah" },
        "print-morning" => new[] { "adele" },
        _ => Array.Empty<string>(),
    };

    /// <summary>"stand", "sit", "eat", "walk", "work", "sleep", "wash" or "talk".</summary>
    public static string PostureOf(Agent agent)
    {
        var action = agent.Action;
        if (action == null) return "stand";
        if (action.Type == "talk") return "talk";
        if (action.Type == "go") return "walk";
        if (action.Type == "shift") return "work";
        if (action.Type == "linger" && action.Verb == "sleep") return "sleep";
        if (action.Type == "use")
        {
            if (action.Verb == "sleep") return "sleep";
            if (action.Verb == "eat") return "eat";
            if (action.Verb == "work") return "work";
            var clip = action.Clip;
            if (clip is "wash" or "bathe" or "soak" or "toilet" or "rinse" or "dry") return "wash";
            if (clip is "cook" or "dish" or "tidy") return "work";
            if (action.Verb == "sit") return "sit";
        }
        return "stand";
    }

    public static bool HeldPose(Agent agent)
    {
        var pose = PostureOf(agent);
        return pose is "sit" or "eat" or "sleep" or "wash" or "work";
    }

    static (double Affinity, double Talks) AffinityOf(World world, string a, string b)
    {
        var rel = Relationships.FindRelationship(world, a, b);
        return (rel?.Affinity ?? 0, rel?.Talks ?? 0);
    }

    static DirectedFeelings Grow(World world, Agent from, Agent to)
    {
        var (affinity, talks) = AffinityOf(world, from.Id, to.Id);
        double bias = string.CompareOrdinal(from.Id, to.Id) < 0 ? 4 : -4;
        var lean = (from.Traits.Sociability - 0.5) * 8;
        var tilt = (Mix(from.Id, to.Id, 3) - 0.5) * 12;
        var friendship = Clamp(affinity + lean + tilt + bias);
        var respect = Clamp(42 + from.Traits.Diligence * 24 + (Mix(from.Id, to.Id, 5) - 0.5) * 14 + bias);
        var trust = Clamp(friendship * 0.72 + respect * 0.18 + bias);
        var attraction = Grown.Is(from) && Grown.Is(to) ? Clamp(6 + Mix(from.Id, to.Id, 9) * 22) : 0;
        var familiarity = Clamp(10 + talks * 12 + Mix(from.Id, to.Id, 4) * 8);
        var closeness = Clamp(friendship * 0.62 + familiarity * 0.15 + bias * 0.5);
        var resentment = Clamp(affinity < 14 ? 14 + Mix(from.Id, to.Id, 6) * 10 : Mix(from.Id, to.Id, 6) * 6);
        return new DirectedFeelings
        {
            From = from.Id, To = to.Id, Friendship = friendship, Trust = trust, Respect = respect, Attraction = attraction,
            Familiarity = familiarity, Closeness = closeness, Resentment = resentment,
        };
    }

    static void PullApart(DirectedFeelings a, DirectedFeelings b, bool grown)
    {
        foreach (var axis in DirectedFeelings.FEELINGS)
        {
            if (a[axis] == b[axis] && (grown || axis != "attraction")) a[axis] = Clamp(a[axis] + 1);
        }
    }

    [ThreadStatic] static World? reading;

    /// <summary>Normalise the table once for a batch of read-only queries on the sim thread.</summary>
    public static T ReadTogether<T>(World world, Func<T> read)
    {
        EnsureSociety(world);
        var previous = reading;
        reading = world;
        try { return read(); }
        finally { reading = previous; }
    }

    /// <summary>Fill in anyone the society does not know yet. Existing rows are kept.</summary>
    public static void EnsureSociety(World world)
    {
        if (ReferenceEquals(reading, world) || (world.PreviewingOffer && world.Society != null)) return;
        if (world.Society == null || world.Society.Feelings == null) world.Society = Blank();
        var society = world.Society;
        society.Kin ??= new();
        society.News ??= new();
        society.Groups ??= new();
        society.Marks ??= new();
        society.Gatherings ??= new();
        society.Openings ??= new();
        if (!double.IsFinite(society.NextId)) society.NextId = 1;
        if (Settled(world, society)) return;
        society.Feelings = society.Feelings.FindAll((row) => row != null && row.From != null && row.To != null && row.From != row.To);
        foreach (var row in society.Feelings)
        {
            foreach (var axis in DirectedFeelings.FEELINGS) row[axis] = Clamp(row[axis]);
        }
        var ids = new HashSet<string>(world.Agents.Select((agent) => agent.Id));
        foreach (var spec in OPENINGS)
        {
            var opening = society.Openings.FirstOrDefault((item) => item.Id == spec.Id);
            if (opening == null)
            {
                opening = new SocialOpening { Id = spec.Id, Place = spec.Place, Detail = spec.Detail, KnownBy = OpeningSeed(spec.Id).Where(ids.Contains).ToList() };
                society.Openings.Add(opening);
            }
            else
            {
                opening.Place = spec.Place;
                opening.Detail = spec.Detail;
                opening.KnownBy = opening.KnownBy.FindAll(ids.Contains);
            }
        }
        if (ids.Contains("mira") && ids.Contains("jonah") && !society.Kin.Any((link) => link.Kind == "sibling" && SamePair(link.A, link.B, "mira", "jonah")))
        {
            society.Kin.Add(new KinLink { A = "mira", B = "jonah", Kind = "sibling" });
        }
        society.Kin = society.Kin.FindAll((link) => ids.Contains(link.A) && ids.Contains(link.B) && link.A != link.B);
        society.Groups = society.Groups.FindAll((group) => group.MemberIds.Count(ids.Contains) >= 2);
        foreach (var group in society.Groups) group.MemberIds = group.MemberIds.FindAll(ids.Contains);
        // Index the rows once; the pairs are looked up n² times. (Kept for the next calls: see Settled.)
        var rows = new Dictionary<(string, string), DirectedFeelings>();
        foreach (var row in society.Feelings) rows.TryAdd((row.From, row.To), row);
        foreach (var from in world.Agents)
        {
            foreach (var to in world.Agents)
            {
                if (from.Id == to.Id) continue;
                if (rows.ContainsKey((from.Id, to.Id))) continue;
                var grown = Grow(world, from, to);
                society.Feelings.Add(grown);
                rows[(from.Id, to.Id)] = grown;
            }
        }
        var pairs = new List<(DirectedFeelings, DirectedFeelings, int, int)>();
        for (var i = 0; i < world.Agents.Count; i++)
        {
            for (var j = 0; j < world.Agents.Count; j++)
            {
                var (from, to) = (world.Agents[i], world.Agents[j]);
                if (string.CompareOrdinal(from.Id, to.Id) >= 0) continue;
                if (rows.TryGetValue((from.Id, to.Id), out var ab) && rows.TryGetValue((to.Id, from.Id), out var ba))
                {
                    PullApart(ab, ba, Grown.Is(from) && Grown.Is(to));
                    pairs.Add((ab, ba, i, j));
                }
            }
        }
        var agentIds = new string[world.Agents.Count];
        for (var i = 0; i < agentIds.Length; i++) agentIds[i] = world.Agents[i].Id;
        society.Index = new SocietyIndex { Feelings = society.Feelings, Count = society.Feelings.Count, AgentIds = agentIds, Ids = ids, Rows = rows, Pairs = pairs };
    }

    /// <summary>
    /// The society was whole at the last call and has the same people and rows: do what the full pass would
    /// (clamp every feeling, keep each pair a step apart, drop anyone gone from the lists) without building
    /// its tables again. It is asked tens of times a substep.
    /// </summary>
    static bool Settled(World world, Society society)
    {
        if (society.Index is not { } index || !ReferenceEquals(index.Feelings, society.Feelings) || index.Count != society.Feelings.Count || index.AgentIds.Length != world.Agents.Count) return false;
        for (var i = 0; i < index.AgentIds.Length; i++) if (!string.Equals(index.AgentIds[i], world.Agents[i].Id, StringComparison.Ordinal)) return false;
        if (society.Openings.Count < OPENINGS.Length) return false;
        var ids = index.Ids;
        foreach (var spec in OPENINGS)
        {
            SocialOpening? opening = null;
            foreach (var item in society.Openings) if (item.Id == spec.Id) { opening = item; break; }
            if (opening == null) return false;
            opening.Place = spec.Place;
            opening.Detail = spec.Detail;
            foreach (var id in opening.KnownBy) if (!ids.Contains(id)) return false;
        }
        var siblings = !ids.Contains("mira") || !ids.Contains("jonah");
        foreach (var link in society.Kin)
        {
            if (link.Kind == "sibling" && SamePair(link.A, link.B, "mira", "jonah")) siblings = true;
            if (link.A == link.B || !ids.Contains(link.A) || !ids.Contains(link.B)) return false;
        }
        if (!siblings) return false;
        foreach (var row in society.Feelings)
        {
            if (!Whole(row.Friendship)) row.Friendship = Clamp(row.Friendship);
            if (!Whole(row.Trust)) row.Trust = Clamp(row.Trust);
            if (!Whole(row.Respect)) row.Respect = Clamp(row.Respect);
            if (!Whole(row.Attraction)) row.Attraction = Clamp(row.Attraction);
            if (!Whole(row.Familiarity)) row.Familiarity = Clamp(row.Familiarity);
            if (!Whole(row.Closeness)) row.Closeness = Clamp(row.Closeness);
            if (!Whole(row.Resentment)) row.Resentment = Clamp(row.Resentment);
        }
        // (Whoever is walking the groups holds the old list, as before: talks end while they are walked.)
        if (society.Groups.Count > 0)
        {
            var groups = new List<Conversation>(society.Groups.Count);
            foreach (var group in society.Groups)
            {
                var here = 0;
                foreach (var id in group.MemberIds) if (ids.Contains(id)) here++;
                if (here < 2) continue;
                var members = new List<string>(group.MemberIds.Count);
                foreach (var id in group.MemberIds) if (ids.Contains(id)) members.Add(id);
                group.MemberIds = members;
                groups.Add(group);
            }
            society.Groups = groups;
        }
        foreach (var (a, b, i, j) in index.Pairs)
        {
            if (a.Friendship == b.Friendship) a.Friendship = Clamp(a.Friendship + 1);
            if (a.Trust == b.Trust) a.Trust = Clamp(a.Trust + 1);
            if (a.Respect == b.Respect) a.Respect = Clamp(a.Respect + 1);
            // (Attraction is for the grown: between any others both stay at nothing.)
            if (a.Attraction == b.Attraction && Grown.Is(world.Agents[i]) && Grown.Is(world.Agents[j])) a.Attraction = Clamp(a.Attraction + 1);
            if (a.Familiarity == b.Familiarity) a.Familiarity = Clamp(a.Familiarity + 1);
            if (a.Closeness == b.Closeness) a.Closeness = Clamp(a.Closeness + 1);
            if (a.Resentment == b.Resentment) a.Resentment = Clamp(a.Resentment + 1);
        }
        return true;
    }

    /// <summary>Already as <see cref="Clamp"/> leaves it (a whole number over 0 and up to 100).</summary>
    static bool Whole(double value) => value > 0 && value <= 100 && value == Math.Floor(value);

    public static DirectedFeelings Feelings(World world, string from, string to)
    {
        EnsureSociety(world);
        if (world.PreviewFeelings is { } test && test.From == from && test.To == to) return test;
        if (world.Society.Index is { } index && ReferenceEquals(index.Feelings, world.Society.Feelings) && index.Count == index.Feelings.Count && index.Rows.TryGetValue((from, to), out var known)) return known;
        return UnindexedFeelings(world, from, to);
    }

    // Keep the lookup closures off the indexed path used for every person on the HUD.
    static DirectedFeelings UnindexedFeelings(World world, string from, string to)
    {
        var found = world.Society.Feelings.FirstOrDefault((row) => row.From == from && row.To == to);
        if (found != null) return found;
        if (world.PreviewingOffer && world.Agents.FirstOrDefault(a => a.Id == from) is { } a &&
            world.Agents.FirstOrDefault(b => b.Id == to) is { } b) return Grow(world, a, b);
        var row = new DirectedFeelings { From = from, To = to };
        if (!world.PreviewingOffer) world.Society.Feelings.Add(row);
        return row;
    }

    public static void Nudge(World world, string from, string to, params (string Axis, double Delta)[] delta) =>
        NudgeFrom(world, from, to, null, delta);

    public static void NudgeFrom(World world, string from, string to, Memory? memory, params (string Axis, double Delta)[] delta)
    {
        var row = Feelings(world, from, to);
        var entry = BondLedger.For(world, row, memory);
        ApplyNudge(world, row, entry, delta);
    }

    internal static double AfterNudge(World world, DirectedFeelings row, string axis, double value)
    {
        var warm = !world.LifeOff && row.Familiarity < Perks.HELLO_BELOW && value > 0 && axis is "friendship" or "trust"
            && Perks.Has(world.Agents.FirstOrDefault(agent => agent.Id == row.To), "warm_hello");
        return Clamp(row[axis] + (warm ? value * Perks.HELLO_RATE : value));
    }

    internal static void ApplyNudge(World world, DirectedFeelings row, BondChange? entry, (string Axis, double Delta)[] delta)
    {
        var (from, to) = (row.From, row.To);
        // (Attraction is for the grown: toward or from anyone younger it stays at nothing.)
        var grown = false;
        foreach (var (name, _) in delta) if (name == "attraction") { grown = world.Agents.Exists((agent) => agent.Id == from && Grown.Is(agent)) && world.Agents.Exists((agent) => agent.Id == to && Grown.Is(agent)); break; }
        foreach (var axis in DirectedFeelings.FEELINGS)
        {
            foreach (var (name, value) in delta)
            {
                if (axis == "attraction" && !grown) continue;
                if (name != axis) continue;
                var before = row[axis];
                row[axis] = AfterNudge(world, row, axis, value);
                BondLedger.Move(row, axis, before, row[axis], entry);
            }
        }
        BondLedger.Trim(row);
        Feedback.Bond(world, from, to, delta, entry);
    }

    public static string BondWord(DirectedFeelings row)
    {
        if (row.Resentment >= 48 && row.Resentment >= row.Friendship - 8) return "Sore";
        if (row.Attraction >= 64 && row.Friendship >= 36) return "Fond";
        if (row.Closeness >= 68 && row.Friendship >= 55) return "Dear";
        if (row.Friendship >= 58) return "Warm";
        if (row.Trust < 28 && row.Familiarity >= 22) return "Guarded";
        if (row.Familiarity < 20) return "New";
        if (row.Friendship >= 34) return "Known";
        return "Distant";
    }

    public static (string Word, string Title) DescribeBond(World world, string from, string to)
    {
        var mine = BondWord(Feelings(world, from, to));
        var theirs = BondWord(Feelings(world, to, from));
        return (mine, mine == theirs ? mine : $"You: {mine}. Them: {theirs}.");
    }

    static bool SamePair(string a, string b, string c, string d) => (a == c && b == d) || (a == d && b == c);

    public static bool IsKin(World world, string a, string b, string? kind = null)
    {
        EnsureSociety(world);
        foreach (var link in world.Society.Kin) if (SamePair(link.A, link.B, a, b) && (kind == null || link.Kind == kind)) return true;
        return false;
    }

    public static List<string> KinIds(World world, string id)
    {
        EnsureSociety(world);
        var output = new List<string>();
        foreach (var link in world.Society.Kin)
        {
            if (link.A == id) output.Add(link.B);
            else if (link.B == id) output.Add(link.A);
        }
        return output;
    }

    public static void Recall(World world, Agent agent, string text) => RecallLine(world, agent, text);

    static Memory RecallLine(World world, Agent agent, string text)
    {
        var line = new Memory { Minute = world.Clock.Minute, Day = world.Clock.Day, Text = text };
        agent.Memory.Add(line);
        if (agent.Memory.Count > 10)
        {
            // The oldest plain line goes; a life's notable memories are kept apart and never pushed out here.
            var oldest = agent.Memory.FindIndex((item) => !item.Notable);
            if (oldest >= 0 && agent.Memory.Count((item) => !item.Notable) > 10) agent.Memory.RemoveAt(oldest);
            else if (agent.Life == null) agent.Memory.RemoveAt(0);
        }
        return line;
    }

    public static bool KnowsOpening(World world, string personId, string openingId)
    {
        EnsureSociety(world);
        return world.Society.Openings.FirstOrDefault((item) => item.Id == openingId)?.KnownBy.Contains(personId) ?? false;
    }

    public static void LearnOpening(World world, string personId, string openingId)
    {
        EnsureSociety(world);
        var opening = world.Society.Openings.FirstOrDefault((item) => item.Id == openingId);
        if (opening != null && !opening.KnownBy.Contains(personId)) opening.KnownBy.Add(personId);
    }

    public static List<SocialOpening> OpeningsFor(World world, string from, string to)
    {
        EnsureSociety(world);
        return world.Society.Openings.Where((item) => item.KnownBy.Contains(from) && !item.KnownBy.Contains(to)).ToList();
    }

    /// <summary>Slots on a ring around one centre. A new member changes every slot.</summary>
    public static List<TalkSlot> RingSlots(Point2 center, IReadOnlyList<string> ids, double radius = RING)
    {
        var n = ids.Count;
        if (n == 0) return new List<TalkSlot>();
        if (n == 1) return new List<TalkSlot> { new() { Id = ids[0], X = center.X, Z = center.Z } };
        var slots = new List<TalkSlot>(n);
        for (var index = 0; index < n; index++)
        {
            var angle = Math.PI / n + ((double)index / n) * Math.PI * 2;
            slots.Add(new TalkSlot { Id = ids[index], X = center.X + JsTrig.Sin(angle) * radius, Z = center.Z + JsTrig.Cos(angle) * radius });
        }
        return slots;
    }

    public static Conversation? GroupOf(World world, string id)
    {
        if (world.Society == null) return null;
        foreach (var group in world.Society.Groups)
            if (group.MemberIds.Contains(id)) return group;
        return null;
    }

    public static Conversation? SharedGroup(World world, string a, string b) =>
        world.Society?.Groups.FirstOrDefault((group) => group.MemberIds.Contains(a) && group.MemberIds.Contains(b));

    static List<Agent> Members(World world, Conversation group)
    {
        var list = new List<Agent>();
        foreach (var id in group.MemberIds)
        {
            var agent = world.Agents.FirstOrDefault((item) => item.Id == id);
            if (agent != null) list.Add(agent);
        }
        return list;
    }

    /// <summary>Lay the ring out again from where people are. Seated people anchor it.</summary>
    public static void PlaceGroup(World world, Conversation group, Point2? center = null)
    {
        var people = Members(world, group);
        // A newcomer can arrive between beats, while the last line is still on screen.
        if (group.Chat?.Topic == "flirt" && people.Any(p => !Grown.Is(p))) group.Chat = null;
        // Retire the line, not the conversation's history or its next beat.
        if (group.Chat is { Topic: "gossip", About: { } subject } chat && group.MemberIds.Contains(subject))
            chat.Topic = chat.Line = "";
        var seated = people.Where((agent) => PostureOf(agent) == "sit" || PostureOf(agent) == "eat").ToList();
        var basis = seated.Count > 0 ? seated : people;
        if (center == null)
        {
            if (basis.Count == 0) return;
            double sx = 0, sz = 0;
            foreach (var agent in basis) sx += agent.X;
            foreach (var agent in basis) sz += agent.Z;
            center = new Point2(sx / basis.Count, sz / basis.Count);
        }
        group.Center = new Point2(center.X, center.Z);
        var anchor = basis.Count > 0 ? basis[0] : people.Count > 0 ? people[0] : null;
        group.Story = anchor?.Story ?? group.Story;
        group.Slots = RingSlots(group.Center, group.MemberIds);
        group.Revision += 1;
    }

    public static Conversation FormGroup(World world, List<string> memberIds, string mode, string tone, string startedBy, string focusId, double minutes)
    {
        EnsureSociety(world);
        var unique = memberIds.Distinct().ToList();
        var id = world.Society.NextId;
        world.Society.NextId += 1;
        var group = new Conversation
        {
            Id = $"talk-{JsNumber.Format(id)}",
            MemberIds = unique,
            Center = new Point2(0, 0),
            Story = 0,
            Mode = mode,
            Tone = tone,
            Remaining = minutes,
            Revision = 0,
            LeadId = mode == "walk" ? focusId : null,
            StartedBy = startedBy,
            FocusId = focusId,
            Slots = new List<TalkSlot>(),
        };
        world.Society.Groups.Add(group);
        PlaceGroup(world, group);
        return group;
    }

    /// <summary>Take someone out. Whoever is left shifts onto a smaller ring, or the talk ends.</summary>
    public static void DropMember(World world, string id)
    {
        var group = GroupOf(world, id);
        if (group == null) return;
        group.MemberIds = group.MemberIds.FindAll((member) => member != id);
        // The remaining people keep the next beat and the conversation history.
        // The last speaker may already be starting a different conversation.
        if (group.Chat is { } chat && chat.SpeakerId == id)
            chat.Topic = chat.Line = "";
        if (group.LeadId == id) group.LeadId = group.MemberIds.Count > 0 ? group.MemberIds[0] : null;
        if (group.MemberIds.Count < 2)
        {
            var last = group.MemberIds.Count > 0 ? group.MemberIds[0] : null;
            world.Society.Groups = world.Society.Groups.FindAll((item) => item.Id != group.Id);
            var person = last != null ? world.Agents.FirstOrDefault((agent) => agent.Id == last) : null;
            if (person != null) Actions.EndTalk(world, person);
            return;
        }
        foreach (var memberId in group.MemberIds)
        {
            var person = world.Agents.FirstOrDefault((agent) => agent.Id == memberId);
            var talk = person != null ? Channels.LiveTalk(person) : null;
            if (talk != null && !group.MemberIds.Contains(talk.PartnerId!))
            {
                var other = group.MemberIds.FirstOrDefault((item) => item != memberId);
                if (other != null) talk.PartnerId = other;
            }
        }
        PlaceGroup(world, group);
    }

    public static List<GroupMove> ConversationMoves(World world)
    {
        if (world.Society == null) return new List<GroupMove>();
        var moves = new List<GroupMove>();
        foreach (var group in world.Society.Groups)
        {
            if (group.Mode == "walk" && !string.IsNullOrEmpty(group.LeadId))
            {
                var lead = world.Agents.FirstOrDefault((agent) => agent.Id == group.LeadId);
                if (lead != null && JsMath.Hypot(lead.X - group.Center.X, lead.Z - group.Center.Z) > 2.2)
                {
                    PlaceGroup(world, group, new Point2(lead.X, lead.Z));
                }
            }
            foreach (var slot in group.Slots)
            {
                var agent = world.Agents.FirstOrDefault((item) => item.Id == slot.Id);
                if (agent == null) continue;
                var pose = PostureOf(agent);
                var hold = pose is "sit" or "eat" or "sleep" or "wash" or "work" || (group.Mode == "walk" && agent.Id == group.LeadId);
                var partnerId = group.MemberIds.FirstOrDefault((id) => id != agent.Id) ?? agent.Id;
                moves.Add(new GroupMove(agent.Id, slot.X, slot.Z, group.Story, partnerId, Math.Atan2(group.Center.X - agent.X, group.Center.Z - agent.Z), hold, group.Revision));
            }
        }
        return moves;
    }

    static bool Gathered(World world, Conversation group)
    {
        var people = Members(world, group);
        if (people.Count < 2) return false;
        if (people.All((agent) => PostureOf(agent) == "sit" || PostureOf(agent) == "eat")) return true;
        return group.Slots.All((slot) =>
        {
            var agent = people.FirstOrDefault((item) => item.Id == slot.Id);
            return agent != null && JsMath.Hypot(agent.X - slot.X, agent.Z - slot.Z) < 1.15;
        });
    }

    /// <summary>Company that is not its own action. Returns groups whose time is up.</summary>
    public static List<string> TickConversations(World world, double simMinutes)
    {
        if (world.Society == null) return new List<string>();
        var ended = new List<string>();
        foreach (var group in world.Society.Groups)
        {
            var people = Members(world, group);
            var talking = people.Any((agent) => agent.Channels?.Attention?.Type == "talk" || agent.Action?.Type == "talk");
            foreach (var agent in people)
            {
                var onTalk = agent.Channels?.Attention?.Type == "talk" || agent.Action?.Type == "talk";
                if (!onTalk) agent.Needs.Social = Math.Min(100, agent.Needs.Social + 1.6 * simMinutes);
            }
            if (!talking && Gathered(world, group))
            {
                group.Remaining -= simMinutes;
                if (group.Remaining <= 0) ended.Add(group.Id);
            }
        }
        return ended;
    }

    /// <summary>End a group and write the directional result.</summary>
    public static GroupClose? CloseGroup(World world, string groupId)
    {
        var group = world.Society?.Groups.FirstOrDefault((item) => item.Id == groupId);
        if (group == null) return null;
        var changes = group.PendingFeelings ?? new List<BondChange>();
        var memberIds = group.MemberIds.ToList();
        world.Society!.Gatherings.Add(new GatheringMark { Day = world.Clock.Day, MemberIds = memberIds.ToList(), Tone = group.Tone });
        if (world.Society.Gatherings.Count > 40) world.Society.Gatherings.RemoveAt(0);
        var pleasant = group.Tone != "fight" && group.Tone != "apology" && group.Tone != "opening" && group.Tone != "breakup";
        double delta = !pleasant ? 0 : memberIds.Count <= 2 ? 7 : 4;
        var pairs = new List<GroupPair>();
        for (var i = 0; i < memberIds.Count; i++)
        {
            for (var j = i + 1; j < memberIds.Count; j++)
            {
                var a = memberIds[i];
                var b = memberIds[j];
                if (group.Tone == "fight")
                {
                    Nudge(world, a, b, ("familiarity", 2));
                    Nudge(world, b, a, ("familiarity", 2));
                }
                else if (group.Tone == "confide")
                {
                    BondLedger.Pending(world, changes, a, b, ("friendship", 4), ("closeness", 8), ("trust", 5), ("familiarity", 6), ("resentment", -4));
                    BondLedger.Pending(world, changes, b, a, ("friendship", 3), ("closeness", 5), ("trust", 3), ("familiarity", 6), ("resentment", -3));
                }
                else if (pleasant)
                {
                    var listener = group.FocusId;
                    BondLedger.Pending(world, changes, a, b, ("friendship", b == listener ? 6 : 3), ("closeness", 4), ("familiarity", 6), ("resentment", -3), ("respect", group.Tone == "kind" ? 3 : 1));
                    BondLedger.Pending(world, changes, b, a, ("friendship", a == listener ? 6 : 3), ("closeness", 4), ("familiarity", 5), ("resentment", -3), ("respect", 1));
                }
                pairs.Add(new GroupPair(a, b, group.Tone == "opening" ? 2 : delta, pleasant));
            }
        }
        world.Society.Groups = world.Society.Groups.FindAll((item) => item.Id != group.Id);
        return new GroupClose(memberIds, pairs, group.Tone) { Changes = changes, StartedBy = group.StartedBy, FocusId = group.FocusId };
    }

    /// <summary>News walks the network.</summary>
    public static NewsItem SpreadNews(World world, NewsInput input)
    {
        EnsureSociety(world);
        var id = world.Society.NextId;
        world.Society.NextId += 1;
        var heard = new List<string> { input.FromId };
        heard.AddRange(input.About);
        var item = new NewsItem
        {
            Id = $"news-{JsNumber.Format(id)}",
            Kind = input.Kind,
            Text = input.Text,
            About = input.About,
            FromId = input.FromId,
            HeardBy = heard.Distinct().ToList(),
            OpeningId = input.OpeningId,
            Minute = world.Clock.Minute,
            Day = world.Clock.Day,
        };
        foreach (var person in world.Agents)
        {
            // Life's witnesses and conversations carry a fight beyond its participants.
            if (!world.LifeOff && world.Life != null && input.Kind == "fight") break;
            if (item.HeardBy.Contains(person.Id)) continue;
            var family = input.About.Any((other) => IsKin(world, person.Id, other));
            var friend = Feelings(world, input.FromId, person.Id).Friendship >= 64;
            if (!family && !friend) continue;
            item.HeardBy.Add(person.Id);
            var line = input.About.Contains(person.Id) ? null : RecallLine(world, person, input.Text);
            if (input.Kind == "fight")
            {
                var aggressor = input.About[0];
                var other = input.About.Count > 1 ? input.About[1] : null;
                if (person.Id != aggressor && !string.IsNullOrEmpty(other) && (IsKin(world, person.Id, other) || Feelings(world, person.Id, other).Friendship >= 50))
                {
                    if (line != null && !world.LifeOff) line.Id = $"{item.Id}/{person.Id}";
                    NudgeFrom(world, person.Id, aggressor, line, ("trust", -8), ("resentment", 10), ("friendship", -4));
                }
            }
            if (input.Kind == "opening" && !string.IsNullOrEmpty(input.OpeningId) && (family || friend)) LearnOpening(world, person.Id, input.OpeningId);
        }
        world.Society.News.Add(item);
        if (world.Society.News.Count > 24) world.Society.News.RemoveAt(0);
        return item;
    }
}

/// <summary>social/day.ts: yesterday's offers, refusals and conversations, read on the next day.</summary>
public static class SocialDay
{
    public sealed record OfferLabel(string Id, string Label);

    public static void RecordOffer(World world, string from, string to, string offerId, string result, string? instead = null)
    {
        SocialModel.EnsureSociety(world);
        world.Society.Marks.Add(new SocialMark { Day = world.Clock.Day, From = from, To = to, OfferId = offerId, Result = result, Instead = instead });
        if (world.Society.Marks.Count > 80) world.Society.Marks.RemoveAt(0);
    }

    static string BaseId(string offerId) => offerId.StartsWith("opening:", StringComparison.Ordinal) ? "opening" : offerId;

    static bool RefusedYesterday(World world, string from, string to, string offerId) =>
        PreviousRefusal(world, from, to, offerId) != null;

    internal static SocialMark? PreviousRefusal(World world, string from, string to, string offerId)
    {
        var yesterday = world.Clock.Day - 1;
        var b = BaseId(offerId);
        return world.Society.Marks.LastOrDefault((mark) =>
            mark.Day == yesterday && mark.From == from && mark.To == to && mark.Result == "refused" &&
            (mark.OfferId == offerId || BaseId(mark.OfferId) == b));
    }

    public static OfferLabel? LaterOffer(World world, string from, string to, OfferLabel offer)
    {
        SocialModel.EnsureSociety(world);
        var b = BaseId(offer.Id);
        if (!RefusedYesterday(world, from, to, offer.Id))
        {
            if (b == "chat" && world.Society.Marks.Any((mark) => mark.Day == world.Clock.Day - 1 && mark.From == from && mark.To == to && mark.Result == "refused" && BaseId(mark.OfferId) != "chat"))
            {
                return new OfferLabel("chat", "A short word");
            }
            return offer;
        }
        if (b is "chat" or "leave" or "join" or "apology") return null;
        return new OfferLabel("chat", "A short word");
    }

    public static double SeekBias(World world, string actorId, string otherId)
    {
        if (actorId == otherId) return 0;
        SocialModel.EnsureSociety(world);
        var mine = SocialModel.Feelings(world, actorId, otherId);
        var theirs = SocialModel.Feelings(world, otherId, actorId);
        var score = (mine.Friendship - theirs.Friendship) * 0.04 + (mine.Closeness - theirs.Closeness) * 0.03 - mine.Resentment * 0.08;
        var yesterday = world.Clock.Day - 1;
        foreach (var mark in world.Society.Marks)
        {
            if (mark.Day != yesterday) continue;
            var asked = mark.From == actorId && mark.To == otherId;
            var askedBack = mark.From == otherId && mark.To == actorId;
            if (!asked && !askedBack) continue;
            if (mark.Result == "refused") score += asked ? -26 : -14;
            else score += 12;
        }
        foreach (var gathering in world.Society.Gatherings)
        {
            if (gathering.Day != yesterday) continue;
            if (!gathering.MemberIds.Contains(actorId) || !gathering.MemberIds.Contains(otherId)) continue;
            score += gathering.Tone == "fight" ? -36 : 14;
        }
        return score;
    }

    public static bool RefusedYesterdayOffer(World world, string from, string to, string offerId)
    {
        SocialModel.EnsureSociety(world);
        return RefusedYesterday(world, from, to, offerId);
    }
}
