using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Sim;

namespace Hearth.Hud;

/// <summary>One pill of a ring: an offer, or the way to another ring.</summary>
/// <param name="Item">The offer; null when it opens a ring.</param>
/// <param name="Opens">The ring it leads to; empty for the first.</param>
/// <param name="Page">Which part of that ring.</param>
/// <param name="Back">It leads back.</param>
public sealed record RingEntry(string Label, HudCardItem? Item, string Opens = "", int Page = 0, bool Back = false);

/// <summary>
/// Sorts what there is to do with a thing or a person into rings of at most eight: the likeliest first; for a person the rest under
/// Friendly, Talk about, Romance and Mean; what is refused stands at the end of its ring, with its reason. Nothing is left out.
/// No engine here (tests: game/tests/Hud/RingOffersTests.cs).
/// </summary>
public sealed class RingOffers
{
    public const int Most = 8;
    public const string FRIENDLY = "Friendly", TALK = "Talk about", ROMANCE = "Romance", MEAN = "Mean";
    public static readonly string[] Groups = [FRIENDLY, TALK, ROMANCE, MEAN];
    public const string LEAVE = "leave";
    const int Quick = 3;

    readonly Dictionary<string, List<RingEntry>> rings = new();

    static bool Can(HudCardItem item) => string.IsNullOrEmpty(item.Refusal) && !item.Disabled;

    static string GroupOf(HudCardItem item) => item.Id switch
    {
        _ when item.Id.StartsWith(Chatter.TOPIC_PREFIX) => TALK,
        "fond" or "flirt" or "plan_date" or "kiss" or "partner" or "movein" or "breakup" or "propose" or "wedding" or "child" or "adopt" => ROMANCE,
        "argue" or "insult" or "tease" or "lie" or "challenge_lie" or "warn" or "betray_secret" => MEAN,
        _ when item.Id.StartsWith("betray_secret") || item.Id.StartsWith("lie") || item.Id.StartsWith("insult") || item.Id.StartsWith("challenge_lie") => MEAN,
        _ => FRIENDLY,
    };

    /// <summary>How likely an offer is wanted at once; 0 is not on the first ring.</summary>
    static int Weight(HudCardItem item, bool topics) => item.Id switch
    {
        "join" => 9,
        Chatter.TOPIC_PREFIX + "small_talk" => 8,
        "apology" => 7,
        _ when item.Id.StartsWith("apology_for:") => 7,
        "sit" or "meal" or "play" => 6,
        "chat" => topics ? 0 : 8,
        "kind" => 5,
        "joke" => 4,
        "walk" => 3,
        _ => 0,
    };

    public RingOffers(HudCard card)
    {
        var all = card.Items.Concat(card.Topics).ToList();
        if (card.Kind != "person")
        {
            rings[""] = all.OrderBy((i) => Can(i) ? 0 : 1).Select((i) => new RingEntry(i.Label, i)).ToList();
            return;
        }
        var topics = card.Topics.Count > 0;
        var first = all.Where((i) => Can(i) && Weight(i, topics) > 0).OrderByDescending((i) => Weight(i, topics)).Take(Quick).ToList();
        var root = first.Select((i) => new RingEntry(i.Label, i)).ToList();
        foreach (var group in Groups)
        {
            var ring = all.Where((i) => !first.Contains(i) && i.Id != LEAVE && GroupOf(i) == group).OrderBy((i) => Can(i) ? 0 : 1).Select((i) => new RingEntry(i.Label, i)).ToList();
            // (A ring for one offer is a press too many.)
            if (ring.Count == 1 && Can(ring[0].Item!)) root.Add(ring[0]);
            else if (ring.Count > 0)
            {
                rings[group] = ring;
                root.Add(new RingEntry(group + "…", null, group));
            }
        }
        // (The one plain way to end it, last, whatever else there is.)
        root.AddRange(all.Where((i) => i.Id == LEAVE).Select((i) => new RingEntry(i.Label, i)));
        rings[""] = root;
    }

    /// <summary>Whether there is such a ring now.</summary>
    public bool Has(string ring) => rings.ContainsKey(ring);

    /// <summary>The first ring, and its part, that shows something refused; null when nothing is.</summary>
    public (string Ring, int Page)? Refused()
    {
        foreach (var ring in Groups.Prepend("").Where(Has))
            for (var page = 0; ; page++)
            {
                var pills = Ring(ring, page);
                if (pills.Exists((e) => !string.IsNullOrEmpty(e.Item?.Refusal))) return (ring, page);
                if (!pills.Exists((e) => e.Item == null && !e.Back && e.Opens == ring && e.Page == page + 1)) break;
            }
        return null;
    }

    /// <summary>The pills of a ring, the likeliest first, and at the end the way on and the way back.</summary>
    public List<RingEntry> Ring(string ring, int page = 0)
    {
        var all = rings.GetValueOrDefault(ring) ?? [];
        var from = 0;
        for (var p = 0; ; p++)
        {
            // Back takes a place everywhere but on the first ring, More… wherever there is more.
            var back = ring.Length > 0 || p > 0;
            var room = Most - (back ? 1 : 0);
            var more = all.Count - from > room;
            var take = more ? room - 1 : all.Count - from;
            if (p < page && more) { from += take; continue; }
            var made = all.GetRange(from, take);
            if (more) made.Add(new RingEntry("More…", null, ring, p + 1));
            if (back) made.Add(p > 0 ? new RingEntry("Back", null, ring, p - 1, true) : new RingEntry("Back", null, "", 0, true));
            return made;
        }
    }

    /// <summary>What a pill says for an offer, when the ring has a shorter word for it.</summary>
    public static string Title(HudCardItem item, bool topics) => item.Id switch
    {
        "chat" => topics ? "Let them choose" : "Small talk",
        "lie" => "Tell a lie",
        "favour" => "Ask for help",
        "present" => item.Label.Replace("Give a real present", "Give a present"),
        "keep_secret" => "Keep a secret",
        "betray_secret" => "Tell their secret",
        _ => item.Label,
    };
}
