using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class Life
{
    /// <summary>One or two fears from the traits: the outgoing fear being alone, the shy being turned away, the diligent losing the job.</summary>
    static List<string> ChooseFears(World world, Agent agent)
    {
        var sociability = Needs.TraitAxis(agent.Traits.Sociability, 0.5);
        var diligence = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        var neatness = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
        var rows = new List<(string Fear, double Pull)>
        {
            ("alone", sociability - 0.45),
            ("rejection", 0.55 - sociability),
            ("job", diligence - 0.45),
            ("mess", neatness - 0.5),
            ("dark", 0.12 + (agent.Traits.NightOwl ? -0.3 : 0)),
        };
        for (var i = 0; i < rows.Count; i++) rows[i] = (rows[i].Fear, rows[i].Pull + Hash(world, agent.Id, rows[i].Fear) * 0.12);
        Hearth.Core.Js.JsMath.StableSort(rows, (a, b) => b.Pull - a.Pull);
        var fears = new List<string> { rows[0].Fear };
        if (rows[1].Pull > 0.25) fears.Add(rows[1].Fear);
        return fears;
    }

    public static string FearLabel(string fear) => fear switch
    {
        "alone" => "Being alone",
        "rejection" => "Being turned away",
        "job" => "Losing the job",
        "mess" => "A messy home",
        "dark" => "The dark",
        _ => fear,
    };
}

/// <summary>
/// Short-term wants that roll from traits, relationships and the day: talk to someone, cook something
/// good, get promoted, fix up the house, ask someone out. Meeting one gives a moodlet and purpose.
/// </summary>
public static class Wants
{
    public const int SLOTS = 3;
    /// <summary>An unmet, unpinned want is let go after a day and a half.</summary>
    const double LAPSE = 2160;

    static string Id(string kind, string? target) => target != null ? $"{kind}:{target}" : kind;

    /// <summary>Put a want in a free slot (or the weakest unpinned one, when <paramref name="urgent"/>).</summary>
    public static bool Offer(World world, Agent agent, string kind, string? target, string label, bool urgent = false)
    {
        var life = agent.Life;
        if (life == null) return false;
        var id = Id(kind, target);
        var same = life.Wants.FirstOrDefault((want) => want.Id == id);
        if (same != null)
        {
            same.Label = label;
            return false;
        }
        if (life.Wants.Count >= SLOTS)
        {
            if (!urgent) return false;
            var drop = life.Wants.FirstOrDefault((want) => !want.Pinned);
            if (drop == null) return false;
            life.Wants.Remove(drop);
        }
        life.Wants.Add(new Want { Id = id, Kind = kind, Target = target, Label = label, Since = Life.Now(world) });
        return true;
    }

    public static bool Pin(Agent agent, string wantId)
    {
        var want = agent.Life?.Wants.FirstOrDefault((item) => item.Id == wantId);
        if (want == null) return false;
        want.Pinned = !want.Pinned;
        return true;
    }

    /// <summary>Meet every want that matches: a moodlet, purpose, and a line in the journal.</summary>
    public static void Fulfil(World world, Agent agent, Func<Want, bool> match)
    {
        var life = agent.Life;
        if (life == null) return;
        foreach (var want in life.Wants.Where(match).ToList())
        {
            life.Wants.Remove(want);
            life.Recent.Add(want.Kind);
            if (life.Recent.Count > 4) life.Recent.RemoveAt(0);
            life.WantAt = Math.Max(life.WantAt, Life.Now(world) + 45);
            var value = want.Pinned ? 12 : 8;
            Life.AddMoodlet(world, agent, $"want-{want.Id}", $"Did it: {want.Label}", value, "happy", 480);
            agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + (want.Pinned ? 18 : 12));
            Life.Remember(world, agent, "want", want.Label, want.Target, 0.35, 30);
            life.Met += 1;
        }
    }

    static bool HasOffer(World world, Agent agent, string clip) =>
        world.Objects.Any((obj) => Households.MayEnter(world, agent, obj) && ObjectActions.OffersFor(obj).Any((offer) => offer.Clip == clip));

    /// <summary>The wants this person could have now, each with how much it pulls.</summary>
    static List<(string Kind, string? Target, string Label, double Score)> Candidates(World world, Agent agent)
    {
        var rows = new List<(string, string?, string, double)>();
        var life = agent.Life!;
        var sociable = Needs.TraitAxis(agent.Traits.Sociability, 0.5);
        var diligent = Needs.TraitAxis(agent.Traits.Diligence, 0.5);
        var playful = Needs.TraitAxis(agent.Traits.Playfulness, 0.5);
        var neat = Needs.TraitAxis(agent.Traits.Neatness, 0.5);
        var full = Needs.NeedSetOf(agent) == "wellbeing" || agent.Role == "player";
        var young = LifeStages.Young(life.Stage);

        // People.
        (Agent Who, double Pull)? friend = null;
        (Agent Who, double Pull)? stranger = null;
        foreach (var other in world.Agents)
        {
            if (other.Id == agent.Id) continue;
            var mine = SocialModel.Feelings(world, agent.Id, other.Id);
            var theirs = SocialModel.Feelings(world, other.Id, agent.Id);
            var romance = Life.RomanceOf(world, agent.Id, other.Id);
            var feud = Life.FeudOf(world, agent.Id, other.Id);
            var name = Life.First(other);
            var pull = mine.Friendship + mine.Closeness * 0.3 + Life.FeelingAbout(agent, other.Id) * 0.05 + Life.Hash(world, agent.Id, other.Id, world.Clock.Day) * 15;
            if (feud == "" && (friend == null || pull > friend.Value.Pull)) friend = (other, pull);
            if (mine.Familiarity < 32 && (stranger == null || mine.Familiarity < stranger.Value.Pull)) stranger = (other, mine.Familiarity);
            if (LifeStages.RomanceFits(world, agent, other) && !Life.Taken(world, agent.Id, other.Id) && !Life.Taken(world, other.Id, agent.Id))
            {
                if (romance is "" or "attracted" && mine.Attraction >= 40 && mine.Friendship >= 28) rows.Add(("date", other.Id, $"Flirt with {name}", 22 + mine.Attraction * 0.3 + sociable * 8));
                var since = Life.Now(world) - (Life.BondOf(world, agent.Id, other.Id)?.RomanceSince ?? 0);
                if (romance == "flirting" && mine.Attraction >= 50 && since >= Life.FLIRT_BEFORE_KISS) rows.Add(("kiss", other.Id, $"Kiss {name}", 38 + mine.Attraction * 0.2));
                if (romance == "dating" && since >= Life.DATING_BEFORE_PARTNERS && mine.Closeness >= 45) rows.Add(("partner", other.Id, $"Ask {name} to be partners", 40));
                if (romance == "partners" && other.HouseholdId != agent.HouseholdId && !young && since >= Life.PARTNERS_BEFORE_MOVEIN) rows.Add(("movein", other.Id, $"Move in with {name}", 40));
            }
            if ((mine.Resentment >= 32 || theirs.Resentment >= 32) && mine.Friendship >= 22 && feud != "enemies") rows.Add(("make_up", other.Id, $"Make up with {name}", 18 + mine.Friendship * 0.25));
            if (mine.Friendship >= 52 && feud == "") rows.Add(("gift", other.Id, $"Bring {name} a small gift", 10 + mine.Closeness * 0.15 + sociable * 6));
        }
        if (friend != null && full) rows.Add(("talk", friend.Value.Who.Id, $"Talk to {Life.First(friend.Value.Who)}", 16 + sociable * 18 + Math.Max(0, 50 - agent.Needs.Social) * 0.3));
        if (stranger != null && full) rows.Add(("meet_new", stranger.Value.Who.Id, $"Get to know {Life.First(stranger.Value.Who)}", 8 + sociable * 18));

        // Doing.
        if (HasOffer(world, agent, "cook")) rows.Add(("cook", null, "Cook something good", 12 + diligent * 8 + neat * 4));
        if (Life.TidyOf(world, agent.HouseholdId) < 60) rows.Add(("fix_house", null, "Fix up the house", 8 + neat * 22 + (60 - Life.TidyOf(world, agent.HouseholdId)) * 0.3));
        rows.Add(("fun", null, "Have some fun", 8 + playful * 16));
        if (HasOffer(world, agent, "read")) rows.Add(("read", null, "Read something", 6 + (1 - playful) * 14));
        if (Commute.LaneJob(world, agent) != null) rows.Add(("promotion", null, "Get promoted", 8 + diligent * 20));
        else if (!young && agent.Role != "player" && full) rows.Add(("work", null, "Get some work done", 6 + diligent * 14));
        if (full && friend != null && friend.Value.Who.HouseholdId != agent.HouseholdId) rows.Add(("visit", friend.Value.Who.HouseholdId, $"Visit {Households.HouseholdById(world, friend.Value.Who.HouseholdId)?.Name ?? "friends"}", 8 + sociable * 12));
        if (agent.Traits.NightOwl || agent.Needs.Energy < 40) rows.Add(("rest", null, "Get a proper sleep", 6 + Math.Max(0, 50 - agent.Needs.Energy) * 0.3));
        return rows;
    }

    /// <summary>Let lapsed wants go and fill an empty slot now and then.</summary>
    public static void Maintain(World world, Agent agent)
    {
        var life = agent.Life;
        if (life == null) return;
        var now = Life.Now(world);
        life.Wants.RemoveAll((want) => !want.Pinned && now - want.Since >= LAPSE);
        life.Wants.RemoveAll((want) => want.Target != null && want.Kind != "visit" && world.Agents.All((other) => other.Id != want.Target));
        if (life.Wants.Count >= SLOTS || now < life.WantAt) return;
        var held = new HashSet<string>(life.Wants.Select((want) => want.Kind));
        var best = default((string Kind, string? Target, string Label, double Score));
        var found = false;
        foreach (var row in Candidates(world, agent))
        {
            if (held.Contains(row.Kind) && row.Kind is not ("date" or "kiss" or "partner" or "movein" or "make_up")) continue;
            if (life.Wants.Any((want) => want.Id == (row.Target != null ? $"{row.Kind}:{row.Target}" : row.Kind))) continue;
            var score = row.Score + Life.Hash(world, agent.Id, row.Kind + row.Target, now) * 14;
            if (life.Recent.Contains(row.Kind)) score -= 10;
            if (!found || score > best.Score)
            {
                best = (row.Kind, row.Target, row.Label, score);
                found = true;
            }
        }
        if (found) Offer(world, agent, best.Kind, best.Target, best.Label);
        life.WantAt = now + 60 + Life.Hash(world, agent.Id, "next", now) * 120;
    }

    /// <summary>How much a want pulls a choice the resident is weighing.</summary>
    public static double Bias(World world, Agent agent, Intent intent)
    {
        var life = agent.Life;
        if (life == null || life.Wants.Count == 0) return 0;
        double total = 0;
        string? clip = null;
        if (intent.ObjectId != null && intent.Type is "work" or "fun" or "eat" or "comfort" or "wash")
        {
            var obj = world.Objects.FirstOrDefault((item) => item.Id == intent.ObjectId);
            if (obj != null)
            {
                var offers = ObjectActions.OffersFor(obj);
                clip = (offers.FirstOrDefault((offer) => offer.Id == intent.OfferId) ?? offers.FirstOrDefault())?.Clip;
            }
        }
        foreach (var want in life.Wants)
        {
            var pull = want.Pinned ? 1.4 : 1;
            switch (want.Kind)
            {
                case "talk" or "date" or "kiss" or "partner" or "movein" or "make_up" or "gift" or "meet_new":
                    if (intent.Type == "seek" && intent.PartnerId == want.Target) total += (want.Kind is "talk" or "meet_new" ? 14 : 18) * pull;
                    break;
                case "cook":
                    if (clip == "cook") total += 16 * pull;
                    break;
                case "fix_house":
                    if (clip is "tidy" or "wash" or "dry" or "dish") total += 16 * pull;
                    break;
                case "fun":
                    if (intent.Type == "fun") total += 8 * pull;
                    break;
                case "read":
                    if (clip == "read" || intent.Type == "study") total += 14 * pull;
                    break;
                case "promotion" or "work":
                    if (intent.Type == "work" && clip == "work") total += 7 * pull;
                    break;
                case "visit":
                    if (intent.Type == "visit" && intent.HostHouseholdId == want.Target) total += 18 * pull;
                    break;
                case "rest":
                    if (intent.Type == "sleep") total += 6 * pull;
                    break;
            }
        }
        return total;
    }
}
