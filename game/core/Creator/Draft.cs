using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Hearth.Core.Js;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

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

    /// <summary>
    /// A new resident of the household, wearing the member's look: a person of their own (<see cref="Lodging.NewPerson"/>),
    /// with their own nature, no skills yet, rested and fed, and nothing of anybody else's life. They stand beside
    /// whoever of the household is there.
    /// </summary>
    public static Agent? AddAgent(World world, string householdId, Member member, Catalogue? cat = null)
    {
        var home = world.Households.FirstOrDefault((h) => h.Id == householdId);
        if (home == null || world.Agents.Count == 0) return null;
        var beside = world.Agents.FirstOrDefault((a) => a.HouseholdId == householdId && (a.Story ?? 0) == 0 && Layout.InsideClosedHouse(a.X, a.Z)?.Id == home.HomeChunkId);
        var first = member.First.Trim().Length > 0 ? member.First.Trim() : "Person";
        var name = string.Join(" ", new[] { member.First.Trim(), member.Family.Trim() }.Where((s) => s.Length > 0));
        var id = Casting.IdFor(world, first);
        // (Someone made in the creator is grown up, whoever they are made beside.)
        var years = 21 + Math.Floor(Life.Hash(world, id, "age") * 20);
        // (Kept in the member's look, so the one dressed below is the one who came.)
        member.Look.Person.Head ??= Heads.Of(id, member.Look.Person.Frame);
        var known = home.MemberIds.ToList();
        var agent = Lodging.NewPerson(world, home, id, name.Length > 0 ? name : "New person", JsJson.CloneExact(member.Look), years, Casting.NatureOf(world, id));
        if (beside != null && !Grid.BodyBlocked(beside.X + 0.8, beside.Z + 0.6)) (agent.X, agent.Z) = (beside.X + 0.8, beside.Z + 0.6);
        agent.NeedSet = "wellbeing";
        agent.Goals = Goals.SeedGoals(agent, world.Clock.Day * 1440 + world.Clock.Minute);
        agent.Money = world.Economy?.Households.FirstOrDefault((h) => h.Id == home.Id)?.Marks ?? 0;
        if (Life.On(world) && world.Life != null) Life.EnsureAgent(world, agent);
        foreach (var other in known) Sim.Relationships.ShiftAffinity(world, id, other, 30 - Sim.Relationships.AffinityBetween(world, id, other));
        DressAgent(agent, JsJson.CloneExact(member.Look), JsJson.CloneExact(member.Wearing), cat);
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
        var counts = (Agents: world.Agents.Count, Members: home?.MemberIds.Count ?? 0, Relationships: world.Relationships.Count, Kin: world.Society?.Kin.Count ?? 0);
        // (These are replaced whole when somebody comes, never edited: the old ones are put back as they were.)
        var (economy, city, objects) = (world.Economy, world.BondCity, world.Objects);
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
            (world.Economy, world.BondCity, world.Objects) = (economy, city, objects);
            if (world.Society is { } society && added.Count > 0)
            {
                var gone = added.Select((a) => a.Id).ToHashSet();
                society.Feelings.RemoveAll((row) => gone.Contains(row.From) || gone.Contains(row.To));
                society.Kin.RemoveRange(counts.Kin, society.Kin.Count - counts.Kin);
                world.Life?.Family?.People.RemoveAll((person) => gone.Contains(person.Id));
            }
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
