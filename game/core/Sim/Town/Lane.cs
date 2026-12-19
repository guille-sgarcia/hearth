using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// The whole of Cinder Lane: <see cref="CreateWorld"/>'s five people in Ash, Birch and Maple (the
/// TypeScript's starting lane, which the golden traces replay), plus a resident in each of the other
/// four houses (Cedar, Willow, Moss and Orchard), each with a job on the lane. The game opens this.
/// </summary>
public static partial class Worlds
{
    /// <summary>One newcomer: who, where they wake, their household and their starting bonds.</summary>
    sealed record Newcomer(
        string Id, string Name, string HouseholdId, string HouseName, string HomeChunkId, double X, double Z, double Yaw,
        double Hunger, double Energy, double Social, double Purpose,
        double Sociability, double Diligence, bool NightOwl, double Playfulness, double Neatness,
        double Money, double Age, (string, object)[] Look);

    static readonly Newcomer[] NEWCOMERS =
    {
        new("soren", "Soren Hale", "cedar", "Cedar House", "cedar-house", -27.2, 9.2, System.Math.PI, 62, 70, 48, 40, 0.35, 0.72, false, 0.55, 0.4, 18, 36, new (string, object)[]
        {
            ("frame", "masculine"), ("height", 0.62), ("weight", 0.46), ("muscle", 0.6), ("shoulders", 0.62), ("chest", 0.55), ("waist", 0.5), ("hips", 0.45),
            ("skin", "#b57a4f"), ("eye", "#4a2c17"), ("hair", "curls"), ("hairColor", "#2a1c14"),
            ("jaw", 0.58), ("chin", 0.55), ("browWeight", 0.55), ("noseSize", 0.5), ("lips", 0.55), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05),
            ("topStyle", "sweater"), ("top", "#b0623a"), ("topAccent", "#f4f1ec"), ("bottomStyle", "jeans"), ("bottom", "#2c3e6b"), ("shoeStyle", "boots"), ("shoes", "#5a3a22"),
        }),
        new("maren", "Maren Holt", "willow", "Willow House", "willow-house", -13.2, -16.5, 0, 66, 58, 44, 36, 0.28, 0.8, true, 0.33, 0.7, 27, 41, new (string, object)[]
        {
            ("frame", "feminine"), ("height", 0.55), ("weight", 0.4), ("muscle", 0.4), ("shoulders", 0.45), ("chest", 0.48), ("waist", 0.44), ("hips", 0.52),
            ("skin", "#f6d7c3"), ("eye", "#7f8e9c"), ("hair", "waves"), ("hairColor", "#8a5a34"),
            ("jaw", 0.4), ("cheeks", 0.5), ("eyeSize", 0.52), ("lips", 0.5), ("blush", 0.3), ("lipTint", 0.4), ("liner", 0.35), ("lipColor", "#b8615c"), ("freckles", 0.45),
            ("topStyle", "cardigan"), ("top", "#3f8a5c"), ("topAccent", "#d9cdb8"), ("bottomStyle", "skirt"), ("bottom", "#8a7a66"), ("shoeStyle", "flats"), ("shoes", "#1f1d22"),
            ("earrings", "studs"),
        }),
        new("tess", "Tess Quinn", "moss", "Moss House", "moss-house", -29.2, -15.2, 0, 74, 72, 40, 48, 0.7, 0.64, false, 0.36, 0.78, 31, 33, new (string, object)[]
        {
            ("frame", "feminine"), ("height", 0.44), ("weight", 0.5), ("muscle", 0.45), ("shoulders", 0.44), ("chest", 0.52), ("waist", 0.5), ("hips", 0.58),
            ("skin", "#6f432b"), ("eye", "#4a2c17"), ("hair", "tie"), ("hairColor", "#120d0b"),
            ("jaw", 0.42), ("cheeks", 0.55), ("eyeSize", 0.6), ("lips", 0.64), ("blush", 0.25), ("lipTint", 0.55), ("liner", 0.5), ("lipColor", "#a8323a"),
            ("topStyle", "collar"), ("top", "#d9cdb8"), ("topAccent", "#2f6f8f"), ("bottomStyle", "trousers"), ("bottom", "#1f1d22"), ("shoeStyle", "sneakers"), ("shoes", "#f4f1ec"),
            ("necklace", "pendant"),
        }),
        new("hugo", "Hugo Pell", "orchard", "Orchard House", "orchard-house", 25.2, -15.4, 0, 68, 66, 55, 32, 0.22, 0.84, false, 0.48, 0.6, 16, 52, new (string, object)[]
        {
            ("frame", "masculine"), ("height", 0.58), ("weight", 0.6), ("muscle", 0.42), ("shoulders", 0.55), ("chest", 0.58), ("waist", 0.62), ("hips", 0.52),
            ("skin", "#efc4a4"), ("eye", "#6b4a26"), ("hair", "sidepart"), ("hairColor", "#8f8a84"),
            ("jaw", 0.55), ("chin", 0.5), ("browWeight", 0.62), ("noseSize", 0.6), ("lips", 0.42), ("blush", 0.05), ("lipTint", 0.05), ("liner", 0.05),
            ("topStyle", "collar"), ("top", "#4a5a7a"), ("topAccent", "#f4f1ec"), ("belt", "brown"), ("bottomStyle", "trousers"), ("bottom", "#8a7a66"), ("shoeStyle", "boots"), ("shoes", "#2a2420"),
        }),
    };

    /// <summary>Starting bonds among the newcomers and with Nia (affinity, talks).</summary>
    static readonly (string A, string B, double Affinity, double Talks)[] NEWCOMER_BONDS =
    {
        ("nia", "soren", 14, 1),
        ("maren", "soren", 11, 0),
        ("maren", "tess", 18, 1),
        ("hugo", "tess", 9, 0),
        ("hugo", "nia", 16, 1),
        ("jonah", "tess", 12, 1),
        ("adele", "hugo", 15, 1),
    };

    /// <summary>A look dressed the way a resident's is (for people who are drawn but not simulated).</summary>
    internal static Appearance DressedLook(double seed, string id, Appearance flat) => Dressed(seed, id, flat).Appearance;

    /// <summary>The ids of the people <see cref="CreateLane"/> adds to <see cref="CreateWorld"/>.</summary>
    public static IReadOnlyList<string> NewcomerIds => NEWCOMERS.Select((item) => item.Id).ToList();

    /// <summary>createWorld(seed) with all seven houses lived in. Deterministic per seed.</summary>
    public static World CreateLane(double seed = 1)
    {
        var world = CreateWorld(seed);
        var opened = world.Clock.Day * 1440 + world.Clock.Minute;
        foreach (var item in NEWCOMERS)
        {
            var home = new Household { Id = item.HouseholdId, Name = item.HouseName, HomeChunkId = item.HomeChunkId, MemberIds = new() { item.Id }, Tenure = "own" };
            world.Households.Add(home);
            var agent = Resident(seed, item.Id, item.Name, null, item.X, item.Z, item.Yaw,
                Needs4(item.Hunger, item.Energy, item.Social, item.Purpose),
                T(item.Sociability, item.Diligence, item.NightOwl, item.Playfulness, item.Neatness),
                item.Money, Look(item.Look), home);
            agent.AgeYears = item.Age;
            agent.LifeStage = Aging.LifeStageOf(item.Age);
            agent.Motives = Needs.StartingMotives(agent.Needs);
            agent.NeedSet = "wellbeing";
            agent.Goals = Goals.SeedGoals(agent, opened);
            // Stagger their first thoughts so the four do not all choose in the same substep.
            agent.ThinkAt = opened + 2 + world.Agents.Count;
            world.Agents.Add(agent);
        }
        foreach (var (a, b, affinity, talks) in NEWCOMER_BONDS)
        {
            var (lo, hi) = string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);
            world.Relationships.Add(new Relationship { A = lo, B = hi, Affinity = affinity, Talks = talks });
        }
        Furnish.Ensure(world);
        world.Neighborhood = BlockLife.FreshNeighborhood(world);
        Link.AttachModules(world);
        SocialModel.EnsureSociety(world);
        Town.Ensure(world).Rhythm = true;
        return world;
    }
}
