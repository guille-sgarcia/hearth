using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;
using SimRelationship = Hearth.Core.Sim.Relationship;

namespace Hearth.Core.Creator;

/// <summary>
/// draft.ts: the creator's bridge to the look model and the world — members from a household, the
/// projection to the flat look, edits, validation and the write back on Done.
/// </summary>
public static class CreatorDraft
{
    static Catalogue Cat(Catalogue? cat) => cat ?? LookData.CATALOGUE;

    public static Appearance Project(LookV2 look, Wearing wearing, Catalogue? cat = null) => LookProject.WornLook(look, wearing, Cat(cat));

    public static LookV2 Edit(LookV2 look, LookEdit e, Catalogue? cat = null) => LookEdits.EditLook(look, e, Cat(cat));

    /// <summary>Re-roll `parts`; `keep` are the padlocked parts, which survive even inside a wider part.</summary>
    public static LookV2 Shuffle(LookV2 look, IReadOnlySet<string> parts, Wearing at, double seed, Catalogue? cat = null, IReadOnlySet<string>? keep = null)
    {
        var made = LookRandom.Randomize(look, parts, at, Cat(cat), new RngStream(seed).Next, true, keep);
        // (The dice's hair is as nature gives it, mostly: what the player picks by hand is theirs.)
        if (cat == null && parts.Any((p) => p is "hair" or "brows" or "details" or "face" or "facialHair" && keep?.Contains(p) != true)) made = Natural.Settle(made, FormattableString.Invariant($"shuffle-{seed}"), parts.Where((p) => keep?.Contains(p) != true).ToHashSet());
        bool face = parts.Contains("face") && keep?.Contains("face") != true, eyes = keep?.Contains("eyeShape") == true;
        if (!face && (!parts.Contains("eyeShape") || eyes)) return made;
        // (A new face is somebody else's, not the same head with its sliders moved.)
        var (was, salt, frame) = (look.Person.Head, FormattableString.Invariant($"shuffle-{seed}"), made.Person.Frame);
        var head = face ? Heads.New(salt, frame) : Heads.With(was, Heads.EYES, salt, frame);
        if (face && eyes && Heads.Read(was) is { } kept) { var parted = Heads.Read(head)!; parted[Heads.EYES] = kept[Heads.EYES]; head = Heads.Write(parted); }
        if (ReferenceEquals(made, look) || ReferenceEquals(made.Person, look.Person))
        {
            made = (LookV2)made.ShallowCopy();
            made.Person = (PersonLook)made.Person.ShallowCopy();
        }
        made.Person.Head = head;
        return made;
    }

    public static LookV2 FreshLook(string frame, double seed, Catalogue? cat = null, string beside = "")
    {
        var look = LookDefaults.NewLook(frame, Cat(cat), new RngStream(seed).Next);
        look.Person.Head = Heads.New(FormattableString.Invariant($"made-{seed}-{beside}"), frame);
        return look;
    }

    /// <summary>The member as the world gets it: look and wearing validated, the session's marks dropped.</summary>
    public static Member Validated(Member member, Catalogue? cat = null)
    {
        var look = LookValidate.ValidateLook(member.Look, Cat(cat)).Value;
        var wearing = LookApply.ValidateWearing(member.Wearing, look);
        return member with { Look = look, Wearing = wearing, Touched = null };
    }

    static (string First, string Family) SplitName(string name)
    {
        var parts = Regex.Split(name.Trim(), @"\s+").ToList();
        var first = parts.Count > 0 ? parts[0] : "";
        return (first, string.Join(" ", parts.Skip(1)));
    }

    static bool HasLook(Agent agent) => agent.Look.Outfits.Count > 0;

    /// <summary>The agent's saved look, or one made from its flat appearance.</summary>
    public static LookV2 LookOf(Agent agent, Catalogue? cat = null)
    {
        if (HasLook(agent)) return JsJson.CloneExact(agent.Look);
        double seed = 7;
        foreach (var ch in agent.Id) seed = JsInt.ToUint32(seed * 31 + ch);
        return LookMigrate.LookFromV1(agent.Appearance, Cat(cat), new RngStream(seed).Next);
    }

    public static Member MemberOf(Agent agent, Catalogue? cat = null)
    {
        var look = LookOf(agent, cat);
        look.Person.Head ??= Heads.FIRST.Contains(agent.Id) ? agent.Id : Heads.Of(agent.Id, look.Person.Frame);
        var (first, family) = SplitName(agent.Name);
        var wearing = agent.Wearing.Outfit != ""
            ? JsJson.CloneExact(agent.Wearing)
            : new Wearing { Occasion = "everyday", Outfit = look.Outfits.Get("everyday") is { Count: > 0 } list ? list[0].Id : "everyday-1" };
        var traits = agent.Life?.Traits ?? Disposition.Classic(agent.Id);
        return new Member { AgentId = agent.Id, First = first, Family = family, Look = look, Wearing = wearing,
            Story = new Backstory { Traits = traits.ToList() } };
    }

    /// <summary>The household's members as deep copies, in household order.</summary>
    public static List<Member> MembersOf(World world, string householdId, Catalogue? cat = null) => Believed.In(world, () => MembersNow(world, householdId, cat));

    static List<Member> MembersNow(World world, string householdId, Catalogue? cat)
    {
        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        var ids = home?.MemberIds ?? world.Agents.Where((a) => a.HouseholdId == householdId).Select((a) => a.Id).ToList();
        return ids.Select((id) => world.Agents.FirstOrDefault((a) => a.Id == id)).Where((a) => a != null).Select((a) => MemberOf(a!, cat)).ToList();
    }

    /// <summary>Give the agent its look and what it wears, through SetLook/SetWearing.</summary>
    public static void DressAgent(Agent agent, LookV2 look, Wearing wearing, Catalogue? cat = null)
    {
        LookApply.SetLook(agent, look, cat);
        LookApply.SetWearing(agent, wearing, cat);
    }

    static string FreeId(World world, string first)
    {
        var folded = first.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var bare = Regex.Replace(folded, "[^a-z0-9]+", "");
        var b = bare.Length > 0 ? bare : "person";
        var id = b;
        for (var n = 2; world.Agents.Any((a) => a.Id == id); n++) id = $"{b}-{n}";
        return id;
    }

    /// <summary>A new resident of the household, standing beside a template, wearing the member's look.</summary>
    public static Agent? AddAgent(World world, string householdId, Member member, Catalogue? cat = null)
    {
        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        var template = world.Agents.FirstOrDefault((a) => a.HouseholdId == householdId) ?? world.Agents.FirstOrDefault();
        if (home == null || template == null) return null;
        var agent = JsJson.CloneExact(template);
        agent.Wool = null;
        var offset = home.MemberIds.Count * 0.7;
        agent.Id = FreeId(world, member.First);
        var name = string.Join(" ", new[] { member.First, member.Family }.Where((s) => s.Length > 0));
        agent.Name = name.Length > 0 ? name : "New person";
        agent.Role = "resident";
        agent.HouseholdId = home.Id;
        agent.HomeChunkId = home.HomeChunkId;
        agent.X = template.X + 0.8 + offset * 0.2;
        agent.Z = template.Z + 0.6;
        agent.Action = null;
        agent.Memory = new();
        agent.SocialCooldown = 0;
        agent.ThinkAt = 0;
        agent.Money = 0;
        var appearance = Appearances.DEFAULT_APPEARANCE;
        appearance.Frame = member.Look.Person.Frame;
        agent.Appearance = appearance;
        // (Someone made in the creator is grown up, whoever they are made beside.)
        if (!Grown.Is(agent)) (agent.AgeYears, agent.LifeStage, agent.Life) = (Aging.KnownAge(agent.Id), "adult", null);
        agent.Life = null;
        if (Life.On(world)) Life.EnsureAgent(world, agent);
        // What the template wore, was doing and held is its own, not the newcomer's.
        agent.DressLock = null; JsJson.DeleteKey(agent, "dressLock");
        agent.LastWorn = null; JsJson.DeleteKey(agent, "lastWorn");
        agent.Channels = null; JsJson.DeleteKey(agent, "channels");
        agent.Queue = null; JsJson.DeleteKey(agent, "queue");
        agent.Hands = null; JsJson.DeleteKey(agent, "hands");
        agent.Carried = null; JsJson.DeleteKey(agent, "carried");
        agent.Commute = null; JsJson.DeleteKey(agent, "commute");
        agent.Goals = null; JsJson.DeleteKey(agent, "goals");
        agent.Emotion = null; JsJson.DeleteKey(agent, "emotion");
        agent.LastAct = null; JsJson.DeleteKey(agent, "lastAct");
        agent.Dawn = null; JsJson.DeleteKey(agent, "dawn");
        agent.Story = template.Story;
        world.Agents.Add(agent);
        Link.AddBondPerson(world, agent);
        home.MemberIds.Add(agent.Id);
        foreach (var other in home.MemberIds)
        {
            if (other == agent.Id) continue;
            var pair = new[] { agent.Id, other }.OrderBy((s) => s, StringComparer.Ordinal).ToArray();
            world.Relationships.Add(new SimRelationship { A = pair[0], B = pair[1], Affinity = 30, Talks = 0 });
        }
        SocialModel.EnsureSociety(world);
        member.Look.Person.Head ??= Heads.Of(agent.Id, member.Look.Person.Frame);
        DressAgent(agent, member.Look, member.Wearing, cat);
        return agent;
    }

    /// <summary>
    /// Done: every member's look, what they wear and their name go to the world. Members without an
    /// agent become new residents (returned). A failed write puts everything back before rethrowing.
    /// </summary>
    public static List<Agent> CommitMembers(World world, string householdId, IReadOnlyList<Member> members, Catalogue? cat = null)
    {
        var plans = members.Select((m) =>
        {
            var wearing = LookApply.ValidateWearing(m.Wearing, m.Look);
            LookProject.WornLook(m.Look, wearing, Cat(cat));
            return (M: m, Agent: m.AgentId != null ? world.Agents.FirstOrDefault((a) => a.Id == m.AgentId) ?? Believed.Unfound(world, m.AgentId) : null);
        }).ToList();

        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        var undo = plans.Where((p) => p.Agent != null).Select((p) =>
        {
            var a = p.Agent!;
            var (look, wearing, appearance, name) = (a.Look, a.Wearing, a.Appearance, a.Name);
            return (System.Action)(() => { a.Look = look; a.Wearing = wearing; a.Appearance = appearance; a.Name = name; });
        }).ToList();
        var counts = (Agents: world.Agents.Count, Members: home?.MemberIds.Count ?? 0, Relationships: world.Relationships.Count);
        var added = new List<Agent>();
        var ids = new string?[plans.Count];
        try
        {
            for (var index = 0; index < plans.Count; index++)
            {
                var (m, agent) = plans[index];
                if (agent == null)
                {
                    var made = AddAgent(world, householdId, m, cat);
                    if (made != null) added.Add(made);
                    ids[index] = made?.Id;
                    continue;
                }
                ids[index] = agent.Id;
                DressAgent(agent, m.Look, m.Wearing, cat);
                var name = string.Join(" ", new[] { m.First.Trim(), m.Family.Trim() }.Where((s) => s.Length > 0));
                if (name.Length > 0) agent.Name = name;
            }
        }
        catch
        {
            foreach (var put in undo) put();
            world.Agents.RemoveRange(counts.Agents, world.Agents.Count - counts.Agents);
            if (home != null) home.MemberIds.RemoveRange(counts.Members, home.MemberIds.Count - counts.Members);
            world.Relationships.RemoveRange(counts.Relationships, world.Relationships.Count - counts.Relationships);
            throw;
        }
        SeedStories(world, members, ids);
        // A bed each, and what else the house is short of.
        foreach (var _ in added) Furnish.Settle(world, householdId);
        return added;
    }

    /// <summary>A draft member's place in a backstory: <c>member:N</c>.</summary>
    public static string MemberRef(int index) => $"member:{index}";

    /// <summary>
    /// The Story tab's histories become life data once every member has an agent: draft references
    /// (<c>member:N</c>) are resolved to the agents just made, and each story is seeded in member order.
    /// </summary>
    static void SeedStories(World world, IReadOnlyList<Member> members, string?[] ids)
    {
        string? Resolve(string id)
        {
            if (id.StartsWith("member:", StringComparison.Ordinal))
            {
                return int.TryParse(id[7..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 && n < ids.Length ? ids[n] : null;
            }
            return world.Agents.Any((a) => a.Id == id) ? id : null;
        }
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i].Story is not { IsEmpty: false } story || ids[i] is not { } id) continue;
            Life.SeedBackstory(world, id, Life.ResolveBackstory(story, Resolve));
        }
    }

    /// <summary>The people a household's new person could know, for the Story tab: the household first, then the neighbours.</summary>
    public static List<StoryPerson> NeighboursOf(World world, string householdId) => Believed.In(world, () => NeighboursNow(world, householdId));

    static List<StoryPerson> NeighboursNow(World world, string householdId)
    {
        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        var order = (home?.MemberIds ?? new List<string>()).ToList();
        foreach (var agent in world.Agents) if (!order.Contains(agent.Id)) order.Add(agent.Id);
        var output = new List<StoryPerson>();
        foreach (var id in order)
        {
            var agent = world.Agents.FirstOrDefault((a) => a.Id == id);
            if (agent == null || agent.HouseholdId == "") continue;
            var (first, family) = SplitName(agent.Name);
            var homeName = world.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId)?.Name ?? "";
            output.Add(new StoryPerson(agent.Id, first, family, homeName, Aging.YearsOf(agent), agent.HouseholdId == householdId));
        }
        return output;
    }
}
