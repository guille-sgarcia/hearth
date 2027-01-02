using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>
/// Marks from what people can do: what a household has made goes to a dealer for part of its worth or over the
/// Saturday stall on the green for all of it, and neighbours pay for a broken thing put right. The lane has only so
/// much use for baskets: the more of one kind it has bought lately, the less it gives for the next.
/// </summary>
public static class Selling
{
    /// <summary>What a dealer gives of a thing's worth; the stall gives all of it.</summary>
    public const double DEALER = 0.6;
    /// <summary>Minutes between buyers at the stall.</summary>
    const double BUYER = 20;
    /// <summary>Days before a basket is past selling.</summary>
    const double KEEPS = 3;
    const int SHELF = 30;

    public static string Word(double quality) => quality switch { < 0.3 => "rough", < 0.55 => "fair", < 0.8 => "fine", _ => "masterly" };

    static double Worth(string kind, double q) => kind switch
    {
        "painting" => 10 + q * q * 60, "story" => 7 + q * q * 40, "carving" => 4 + q * q * 24, "preserve" => 5 + q * 9, _ => 5 + q * 8,
    };

    /// <summary>What it would fetch now from a buyer at the stall.</summary>
    public static double Price(World world, Agent seller, Made made)
    {
        var glut = world.Life?.Works is { } works && works.Sold.TryGetValue(made.Kind, out var sold) ? sold : 0;
        var rate = Works.Did(world, "stall:premium") ? 1.15 : Works.Did(world, "stall:discount") ? .9 : 1;
        if (Works.Did(world, "stall:" + made.Kind)) rate *= 1.1;
        return Math.Max(1, Math.Round(rate * Worth(made.Kind, made.Quality) * (1 + 0.05 * Skills.Level(seller, "charisma")) / (1 + 0.25 * glut)));
    }

    public static double DealerPrice(World world, Agent seller, Made made) => Math.Max(1, Math.Floor(Price(world, seller, made) * DEALER));

    // The household can still sell a piece while its maker is missing.
    static Agent? Maker(World world, Made made) => Life.Find(world, made.By) ?? Believed.Unfound(world, made.By);

    /// <summary>What this household has made and not sold.</summary>
    public static List<Made> Goods(World world, string householdId) =>
        world.Life?.Works is { } works ? works.Made.Where((made) => Maker(world, made)?.HouseholdId == householdId).ToList() : new();

    internal static Made Make(World world, Agent agent, string kind, string label, double quality)
    {
        var works = Works.State(world);
        var made = new Made { Id = $"made-{JsNumber.Format(works.Serial)}", Kind = kind, Label = label, By = agent.Id, Quality = Math.Round(Math.Clamp(quality, 0, 1), 3), Day = Works.Today(world) };
        works.Serial += 1;
        works.Made.Add(made);
        if (Goods(world, agent.HouseholdId) is { Count: > SHELF } full) works.Made.Remove(full[0]);
        return made;
    }

    static double Sale(World world, Agent seller, Made made, double marks)
    {
        var works = Works.State(world);
        works.Made.Remove(made);
        works.Sold[made.Kind] = (works.Sold.TryGetValue(made.Kind, out var sold) ? sold : 0) + 1;
        Link.DepositWage(world, seller, marks);
        Feedback.Money(world, seller.Id, marks, made.Label);
        return marks;
    }

    /// <summary>Sell one thing to the dealer, now.</summary>
    public static (bool Ok, string Line) Sell(World world, Agent agent, string id)
    {
        if (!Works.On(world) || Goods(world, agent.HouseholdId).FirstOrDefault((item) => item.Id == id) is not { } made) return (false, "That is gone already");
        var marks = Sale(world, agent, made, DealerPrice(world, agent, made));
        return (true, $"{made.Label} sold for {JsNumber.Format(marks)}");
    }

    static bool AtMarket(World world, Agent agent) =>
        agent.Action?.Type == "linger" && Happenings.OnNow(world).Any((item) => item.Kind == "market" && Happenings.There(world, item).Contains(agent));

    /// <summary>Whether they are at the market with something to sell.</summary>
    public static bool AtStall(World world, Agent agent) => Works.On(world) && Goods(world, agent.HouseholdId).Count > 0 && AtMarket(world, agent);

    /// <summary>Each life minute: whoever stands at the market with something made finds a buyer now and then.</summary>
    internal static void Tick(World world)
    {
        if (world.Life?.Works is not { Made.Count: > 0 } || Life.Now(world) % BUYER >= 1) return;
        foreach (var agent in world.Agents)
        {
            if (agent.Life == null || LifeStages.Young(agent.Life.Stage) || !AtStall(world, agent)) continue;
            var goods = Goods(world, agent.HouseholdId);
            var chance = 0.6 + 0.08 * Skills.Level(agent, "charisma");
            if (Life.Hash(world, agent.Id, "buyer", Life.Now(world)) > chance) continue;
            var made = goods.OrderByDescending((item) => Price(world, agent, item)).First();
            var marks = Sale(world, agent, made, Price(world, agent, made));
            if (Skills.Practice(agent, "charisma", 1)) LiveOffers.LevelUp(world, agent, "charisma");
            Life.AddMoodlet(world, agent, "sold", $"Sold {Low(made.Label)} at the stall", 5, "happy", 480);
            if (agent.Role == "player") Actions.Notify(world, $"{made.Label} sold on the green for {JsNumber.Format(marks)}");
        }
    }

    static string Low(string text) => text.Length > 0 ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    // ---- a neighbour's broken things ---------------------------------------------------------------

    /// <summary>What neighbours want mended that this person may take on or has.</summary>
    public static List<Repair> Asked(World world, Agent agent) =>
        world.Life?.Works is { } works && Works.On(world) ? works.Repairs.Where((job) => job.HomeId != agent.HouseholdId && (job.TakenBy == null || job.TakenBy == agent.Id)).ToList() : new();

    public static (bool Ok, string Line) Take(World world, Agent agent, string id)
    {
        if (Asked(world, agent).FirstOrDefault((job) => job.Id == id) is not { } job) return (false, "Somebody else has seen to it");
        if (job.TakenBy != null) return (false, "They have said they will already");
        if (LifeStages.Young(LifeStages.StageOf(agent)) || Skills.Level(agent, "handiness") < 1) return (false, "Handiness level 1 is wanted for that");
        job.TakenBy = agent.Id;
        job.Until = Life.Now(world) + 2880;
        return (true, $"Go over and mend the {job.Label}");
    }

    internal static Repair? TakenJob(World world, Agent agent, string objectId) => world.Life?.Works?.Repairs.FirstOrDefault((job) => job.ObjectId == objectId && job.TakenBy == agent.Id);

    internal static void Paid(World world, Agent agent, Repair job)
    {
        var payer = Life.Find(world, job.For);
        var purse = Upkeep.Purse(world, job.HomeId);
        // A thin purse pays what it can, and is the more grateful.
        var marks = Math.Min(job.Marks, Math.Floor(purse));
        if (payer != null && marks > 0 && Link.SpendPurse(world, payer, marks, payer.HomeChunkId, "mend"))
        {
            Link.DepositWage(world, agent, marks);
            Feedback.Money(world, agent.Id, marks, "A repair");
        }
        if (payer == null) return;
        SocialModel.Nudge(world, payer.Id, agent.Id, ("friendship", marks < job.Marks ? 9 : 6), ("familiarity", 4));
        SocialModel.Nudge(world, agent.Id, payer.Id, ("friendship", 3), ("familiarity", 4));
        Life.Remember(world, payer, "helped", $"{Life.First(agent)} came and mended the {job.Label}", agent.Id, 0.6, 40);
    }

    internal static void Morning(World world, WorksState works, double today)
    {
        works.Made.RemoveAll((made) => made.Kind == "basket" && today - made.Day >= KEEPS || Maker(world, made) == null);
        var played = world.Agents.FirstOrDefault((agent) => agent.Role == "player")?.HouseholdId;
        foreach (var made in works.Made.ToList())
            if (Life.Find(world, made.By) is { } maker && maker.HouseholdId != played) Sale(world, maker, made, DealerPrice(world, maker, made));
        works.Repairs.RemoveAll((job) => job.Until <= Life.Now(world) || job.ObjectId != null && !works.Broken.ContainsKey(job.ObjectId));
        foreach (var home in world.Households)
        {
            if (home.Id == played) continue;
            var head = world.Agents.FirstOrDefault((agent) => agent.HouseholdId == home.Id && agent.Life != null && !LifeStages.Young(agent.Life.Stage) && !Law.Kept(world, agent.Id));
            if (head == null) continue;
            foreach (var obj in world.Objects)
            {
                if (obj.ChunkId != home.HomeChunkId || !Upkeep.Broken(world, obj.Id) || works.Repairs.Any((job) => job.ObjectId == obj.Id)) continue;
                works.Repairs.Add(new Repair
                {
                    Id = $"job-{JsNumber.Format(works.Serial)}", HomeId = home.Id, For = head.Id, ObjectId = obj.Id, Label = Upkeep.Bare(obj),
                    Marks = Math.Max(4, Math.Round(Upkeep.Price(world, obj) * 0.7)), Until = Life.Now(world) + 2880,
                });
                works.Serial += 1;
            }
        }
    }
}
