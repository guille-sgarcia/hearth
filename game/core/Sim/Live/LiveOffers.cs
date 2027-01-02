using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// Richer things to do with the common pieces (Live mode), on top of each piece's base offers
/// (<see cref="ObjectActions.OffersFor"/>, which the parity sim keeps as they were). Some show only in
/// a mood or with a trait ("Cook angrily", "Cry it out"). Cooking, writing and studying practise
/// <see cref="Skills"/>, and the cooking skill sets how good a meal is; a meal cooked for the
/// household waits on the table (<see cref="SharedMeal"/>) for the others, who get a moodlet from it,
/// while the cook gets a memory of how it went down. Labels are unique: an action carries its offer's
/// label from the queue to the finish, and that is how the finish knows which offer it was.
/// </summary>
public static class LiveOffers
{
    /// <summary>One extra offer: the base <see cref="ObjectOffer"/> plus who may see it.</summary>
    sealed record Extra(string Fixture, ObjectOffer Offer, Func<World, Agent, SimObject, bool> Shows);

    static string Feeling(Agent agent) => agent.Life?.Feeling is { Strength: >= 0.35 } feeling ? feeling.Name : "content";
    static double Strength(Agent agent) => agent.Life?.Feeling?.Strength ?? 0;

    static bool Always(World w, Agent a, SimObject o) => true;
    static bool Angry(World w, Agent a, SimObject o) => Feeling(a) == "angry";
    static bool Low(World w, Agent a, SimObject o) => Feeling(a) is "sad" or "angry" or "tense";
    static bool Sad(World w, Agent a, SimObject o) => Feeling(a) == "sad" && Strength(a) >= 0.45;
    static bool Family(World w, Agent a, SimObject o) => o.ChunkId == a.HomeChunkId && (w.Households.FirstOrDefault((h) => h.Id == a.HouseholdId)?.MemberIds.Count ?? 1) >= 2;
    static bool Diligent(World w, Agent a, SimObject o) => Needs.TraitAxis(a.Traits.Diligence, 0.5) >= 0.65;
    static bool NightOwl(World w, Agent a, SimObject o) => a.Traits.NightOwl;
    static bool Little(World w, Agent a, SimObject o) => LifeStages.StageOf(a) != "child" && w.Households.FirstOrDefault((h) => h.HomeChunkId == o.ChunkId) is { } home && Care.Neediest(w, home.Id) != null;
    static bool Schoolwork(World w, Agent a, SimObject o) => o.ChunkId == a.HomeChunkId && Upbringing.HasHomework(w, a);
    static bool Partnered(World w, Agent a, SimObject o) => CuddlePartner(w, a, o) != null;
    // A remodel can remove the last place to eat. The lane keeps a cold supper on the
    // Green for that case; otherwise starvation interrupts every other choice indefinitely.
    static bool NeedsSupper(World w, Agent a, SimObject o) =>
        o.Id == "green-bench" && a.Needs.Hunger < 25 && !w.Objects.Any(piece =>
            piece.ChunkId == a.HomeChunkId && piece.Unreachable != true &&
            ObjectActions.FixtureOf(piece) is "larder" or "cupboard" or "table" && !Headway.Avoids(w, a, piece.Id));

    public const string COOK_QUICK = "Cook something quick";
    public const string COOK_MEAL = "Cook a proper meal";
    public const string COOK_FAMILY = "Cook for the household";
    public const string COOK_ANGRY = "Cook angrily";
    public const string RELAX = "Relax";
    public const string BROOD = "Brood";
    public const string CRY = "Cry it out";
    public const string CUDDLE = "Cuddle";
    public const string SOFA_CHAT = "Sit and chat";
    public const string STUDY = "Study";
    public const string WRITE = "Write";
    public const string PLAN = "Plan the week";
    public const string BROWSE = "Browse the shelves";
    public const string COOKBOOK = "Read a cookbook";
    public const string POETRY = "Read poetry";

    static readonly Extra[] EXTRAS =
    {
        new("counter", new("cafe-snack", "Have a bite at the café", "eat", "eat", 6),
            (w, a, o) => o.Id == "green-counter" && Calendar.PlaceOpen(o.ChunkId, w.Clock.Day, w.Clock.Minute)),
        new("bench", new("lane-supper", "Eat a packed supper on the Green", "eat", "eat", 9), NeedsSupper),
        new("larder", new("cook-quick", COOK_QUICK, "work", "cook", 5), Always),
        new("larder", new("cook-meal", COOK_MEAL, "work", "cook", 12), Always),
        new("larder", new("cook-family", COOK_FAMILY, "work", "cook", 16), Family),
        new("larder", new("cook-angry", COOK_ANGRY, "work", "cook", 6), Angry),
        new("counter", new("wash-dishes", "Wash the dishes", "work", "rinse", 5),
            (w, a, o) => a.Carried?.Kind == "dish" && o.ChunkId == a.HomeChunkId && w.Buildings.ContainsKey(o.ChunkId)),
        new("counter", new("cook-meal", COOK_MEAL, "work", "cook", 12), Always),
        new("counter", new("cook-family", COOK_FAMILY, "work", "cook", 16), Family),
        new("counter", new("cook-angry", COOK_ANGRY, "work", "cook", 6), Angry),
        // The newer houses keep their food in a cupboard; it is their kitchen.
        new("cupboard", new("cook-meal", COOK_MEAL, "work", "cook", 12), Always),
        new("cupboard", new("cook-family", COOK_FAMILY, "work", "cook", 16), Family),
        new("cupboard", new("cook-angry", COOK_ANGRY, "work", "cook", 6), Angry),
        new("bed", new("relax", RELAX, "sit", "recline", 10), Always),
        new("bed", new("cuddle", CUDDLE, "sit", "recline", 10), Partnered),
        new("bed", new("brood", BROOD, "sit", "recline", 8), Low),
        new("bed", new("cry", CRY, "sleep", "nap", 6), Sad),
        new("lounge", new("sofa-chat", SOFA_CHAT, "sit", "sit", 16), Always),
        new("lounge", new("cry", CRY, "sit", "sit", 6), Sad),
        new("lounge", new("sofa-bed", Makeshift.SOFA, "sleep", "recline", 60, true), Makeshift.Shows),
        new("seat", new("chair-bed", Makeshift.CHAIR, "sleep", "sit", 60, true), Makeshift.Shows),
        new("desk", new("study", STUDY, "work", "work", 14), Always),
        new("desk", new("write", WRITE, "work", "work", 16), Always),
        new("desk", new("plan", PLAN, "work", "work", 8), Diligent),
        // Families (core/Sim/Family).
        new("cot", new("baby-feed", Care.FEED, "care", "admire", 14), Little),
        new("cot", new("baby-comfort", Care.COMFORT, "care", "admire", 12), Little),
        new("cot", new("baby-change", Care.CHANGE, "care", "work", 7), Little),
        new("cot", new("baby-bed", Care.BED, "care", "admire", 6), Little),
        new("cot", new("baby-play", Care.PLAY, "care", "admire", 12), Little),
        new("cot", new("baby-days", Care.ARRANGE, "care", "admire", 2), (world, agent, obj) => Little(world, agent, obj) && Grown.Is(agent) && LifeGoals.Played(world, agent)),
        new("desk", new("homework", Upbringing.HOMEWORK, "work", "work", 35), Schoolwork),
        new("table", new("homework", Upbringing.HOMEWORK, "work", "sit", 35), Schoolwork),
        new("bed", new("homework", Upbringing.HOMEWORK, "work", "recline", 35), Schoolwork),
        new("mat", Workouts.ALL.First((row) => row.OfferId == "yoga").Offer, Always),
        new("mat", Workouts.ALL.First((row) => row.OfferId == "stretch").Offer, Always),
        new("bookcase", new("browse", BROWSE, "work", "read", 5), Always),
        new("bookcase", new("cookbook", COOKBOOK, "work", "read", 10), Always),
        new("bookcase", new("poetry", POETRY, "work", "read", 10), NightOwl),
    };

    /// <summary>Every extra offer there is, whoever may see it.</summary>
    public static IEnumerable<(string Fixture, ObjectOffer Offer)> EveryOffer => EXTRAS.Select((extra) => (extra.Fixture, extra.Offer))
        .Concat(Crafts.EveryOffer).Concat(Disposition.All.Select(d => (d.Fixture, d.Offer)));

    /// <summary>The extra offers this person sees on this piece now (none without a life).</summary>
    public static List<ObjectOffer> For(World world, Agent agent, SimObject obj)
    {
        var list = new List<ObjectOffer>();
        if (world.LifeOff || agent.Life == null) return list;
        var fixture = ObjectActions.FixtureOf(obj);
        foreach (var extra in EXTRAS)
        {
            if (extra.Fixture != fixture || !extra.Shows(world, agent, obj)) continue;
            var offer = extra.Offer;
            if (offer.Id == "cuddle" && CuddlePartner(world, agent, obj) is { } partner) offer = offer with { Label = $"Cuddle with {Life.First(partner)}" };
            list.Add(offer);
        }
        Crafts.For(world, agent, obj, list);
        foreach (var d in Disposition.Of(agent)) if (d.Fixture == fixture) list.Add(d.Offer);
        return list;
    }

    /// <summary>An extra offer by id, if this person may use it here now.</summary>
    public static ObjectOffer? Find(World world, Agent agent, SimObject obj, string? offerId) =>
        offerId == null ? null : For(world, agent, obj).FirstOrDefault((o) => o.Id == offerId);

    static ObjectOffer? ByLabel(string? label)
    {
        if (label == null) return null;
        if (label.StartsWith("Cuddle with ", StringComparison.Ordinal)) return EXTRAS.First((e) => e.Offer.Id == "cuddle").Offer;
        return EXTRAS.FirstOrDefault((e) => e.Offer.Label == label)?.Offer;
    }

    /// <summary>A partner (dating or more) at home in the same house, awake and free enough to come over.</summary>
    public static Agent? CuddlePartner(World world, Agent agent, SimObject obj)
    {
        var id = Life.PartnerOf(world, agent.Id);
        var partner = id != null ? world.Agents.FirstOrDefault((a) => a.Id == id) : null;
        if (partner == null || !Grown.Is(agent) || !Grown.Is(partner) || obj.ChunkId != Layout.ChunkContaining(partner.X, partner.Z)?.Id) return null;
        var pose = SocialModel.PostureOf(partner);
        return pose is "sleep" or "wash" or "work" || partner.Action?.Type is "shift" or "ride" ? null : partner;
    }

    // ---- a use finished

    /// <summary>The extra offer's effect, and the meal and skill side of any cooking. Called from the finish of a use.</summary>
    public static void OnFinished(World world, Agent agent, string verb, string clip, SimObject? obj, string? label, string? pantryId = null)
    {
        if (world.LifeOff || agent.Life == null) return;
        Crafts.Finished(world, agent, clip, obj, label);
        Disposition.Finished(world, agent, label);
        var offer = ByLabel(label);
        var id = offer?.Id;
        if (clip == "cook") Cooked(world, agent, obj, id ?? "cook", pantryId);
        if (verb == "eat" && clip is "eat" or "dish" or "snack" && obj != null) AteAtHome(world, agent, obj);
        if (clip == "water" && obj != null) Plants.Watered(world, agent, obj);
        switch (id)
        {
            case "baby-feed" or "baby-comfort" or "baby-change" or "baby-bed" or "baby-play":
                Care.Finished(world, agent, id);
                break;
            case "baby-days":
                Care.Arrange(world, agent);
                break;
            case "homework":
                Upbringing.HomeworkDone(world, agent);
                break;
            case "relax":
                Life.AddMoodlet(world, agent, "relaxed", "Took it easy", 3, "happy", 120);
                break;
            case "cuddle":
                break;
            case "brood":
                Life.AddMoodlet(world, agent, "brooded", "Mulled it over", 3, "content", 180);
                break;
            case "cry":
                Life.AddMoodlet(world, agent, "cried", "Had a good cry", 7, "content", 240);
                Life.Remember(world, agent, "cried", "Cried it out", null, 0.1, 22);
                break;
            case "study":
                Crafts.Learn(world, agent, "logic", 4 * HomePurse.Practice(world, obj));
                Wants.Fulfil(world, agent, (want) => want.Kind == "study");
                LifeGoals.NoteStudied(world, agent);
                agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 6);
                break;
            case "write":
                Crafts.Learn(world, agent, "writing", 4 * HomePurse.Practice(world, obj));
                Wants.Fulfil(world, agent, (want) => want.Kind == "write");
                LifeGoals.NoteWrote(world, agent);
                var level = Skills.Level(agent, "writing");
                Life.AddMoodlet(world, agent, "wrote", level >= 3 ? "Wrote something good" : "Wrote a few pages", 2 + level, "happy", 180);
                break;
            case "plan":
                Life.AddMoodlet(world, agent, "planned", "The week is planned", 4, "content", 360);
                agent.Needs.Purpose = Needs.ClampNeed(agent.Needs.Purpose + 8);
                break;
            case "browse":
                Life.AddMoodlet(world, agent, "browsed", "Found a good book", 2, "happy", 120);
                break;
            case "cookbook":
                Crafts.Learn(world, agent, "cooking", 3);
                break;
            case "poetry":
                Life.AddMoodlet(world, agent, "poetry", "Lost in a poem", 4, "happy", 180);
                break;
        }
    }

    internal static void LevelUp(World world, Agent agent, string skill)
    {
        var level = Skills.Level(agent, skill);
        Life.AddMoodlet(world, agent, $"skill-{skill}", $"{Skills.Label(skill)} {level}", 5, "happy", 360);
        Life.Remember(world, agent, "skill", $"Got better at {Skills.Label(skill).ToLowerInvariant()}", null, 0.5, 34);
        Feedback.Skill(world, agent, skill);
        if (agent.Role == "player") Actions.Notify(world, $"{Life.First(agent)}'s {Skills.Label(skill).ToLowerInvariant()} is level {level}");
    }

    static readonly string[] DISHES = { "stew", "soup", "roast vegetables", "pie", "risotto", "curry", "pancakes", "dumplings" };

    /// <summary>How a meal came out (0..1): the cooking skill, care, mood and a hashed roll.</summary>
    public static double Quality(World world, Agent agent, string offerId, SimObject? at = null)
    {
        var level = Skills.Level(agent, "cooking");
        var care = offerId switch { "cook-meal" or "cook-family" => 0.12, "cook-quick" => -0.1, "cook-angry" => -0.18, _ => 0 };
        var mood = Feeling(agent) is "happy" or "cheerful" ? 0.05 : Feeling(agent) is "tired" or "sad" ? -0.06 : 0;
        var roll = Life.Hash(world, agent.Id, "meal", Life.Now(world));
        return Math.Clamp(0.22 + level * 0.11 + care + mood + (Perks.Has(agent, "sure_hand") ? Perks.COOK_QUALITY : 0) + HomePurse.CookQuality(world, at) - Upkeep.CookLoss(world, at) + (roll - 0.5) * 0.4, 0, 1);
    }

    public static string QualityWord(double quality) => quality switch
    {
        < 0.25 => "burnt",
        < 0.55 => "decent",
        < 0.82 => "tasty",
        _ => "superb",
    };

    static void Cooked(World world, Agent agent, SimObject? obj, string offerId, string? pantryId)
    {
        var quality = Quality(world, agent, offerId, obj);
        LifeGoals.NoteCooked(world, agent);
        var practice = offerId switch { "cook-quick" => 2, "cook-meal" => 5, "cook-family" => 6, "cook-angry" => 2, _ => 3 };
        Crafts.Learn(world, agent, "cooking", practice);
        // A fridge or cupboard supplies the meal even when the cook works at a stove.
        var pantry = pantryId == null ? obj : world.Objects.FirstOrDefault(o => o.Id == pantryId && o.ChunkId == obj?.ChunkId);
        if (pantry?.Servings is > 0 && offerId is "cook-meal" or "cook-family" or "cook-quick")
            pantry.Servings = Math.Max(0, pantry.Servings.Value - (offerId == "cook-family" ? 2 : 1));
        if (offerId == "cook-angry")
        {
            Life.AddMoodlet(world, agent, "vent-cook", "Took it out on the onions", 5, "content", 180);
        }
        var home = world.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId);
        if (home == null || obj == null || obj.ChunkId != home.HomeChunkId) return;
        var dish = DISHES[(int)Math.Floor(Life.Hash(world, agent.Id, "dish", Life.Now(world)) * DISHES.Length) % DISHES.Length];
        var state = world.Life ?? Life.Ensure(world);
        state.Meals ??= new List<SharedMeal>();
        state.Meals.RemoveAll((m) => m.HouseholdId == home.Id);
        var family = offerId == "cook-family";
        state.Meals.Add(new SharedMeal
        {
            HouseholdId = home.Id,
            CookId = agent.Id,
            Dish = dish,
            Quality = quality,
            Servings = family ? Math.Max(2, home.MemberIds.Count) : 1,
            Until = Life.Now(world) + (family ? 360 : 120),
        });
        if (family)
        {
            Life.Tell(world, $"{Life.First(agent)} cooked {dish} for {home.Name}", new List<string> { agent.Id }, agent.Role == "player", "cooking", 22);
            // The others hear dinner is ready: a hungry-ish resident goes to the table.
            foreach (var id in home.MemberIds)
            {
                var member = world.Agents.FirstOrDefault((a) => a.Id == id);
                if (member == null || member.Id == agent.Id || member.Role == "player" || !Autonomy.Acts(member)) continue;
                if (member.Needs.Hunger < 80 && Channels.RunningActivities(member).Count == 0) member.ThinkAt = Life.Now(world);
            }
        }
    }

    /// <summary>The household's meal waiting on the table, if any is left and still warm.</summary>
    public static SharedMeal? MealFor(World world, string householdId)
    {
        var meals = world.Life?.Meals;
        if (meals == null) return null;
        var now = Life.Now(world);
        return meals.FirstOrDefault((m) => m.HouseholdId == householdId && m.Servings > 0 && m.Until > now);
    }

    /// <summary>How long a household meal keeps in the larder once it has gone cold (sim minutes).</summary>
    public const double LEFTOVER_MINUTES = 1440;

    static bool Stores(string fixture) => fixture is "larder" or "cupboard";

    static void AteAtHome(World world, Agent agent, SimObject obj)
    {
        var home = world.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId);
        if (home == null || obj.ChunkId != home.HomeChunkId) return;
        var meal = MealFor(world, home.Id);
        if (meal == null || meal.Ate.Contains(agent.Id)) return;
        var fixture = ObjectActions.FixtureOf(obj);
        var leftover = meal.Leftover == true;
        // A snack from the larder is the meal only once it has been put away there.
        if (!leftover && fixture == "larder") return;
        if (leftover && !Stores(fixture) && fixture != "table") return;
        meal.Servings -= 1;
        meal.Ate.Add(agent.Id);
        var word = QualityWord(meal.Quality);
        var cook = world.Agents.FirstOrDefault((a) => a.Id == meal.CookId);
        var whose = cook == null || cook.Id == agent.Id ? "my" : $"{Life.First(cook)}'s";
        var (value, emotion) = word switch { "burnt" => (-4.0, "sad"), "decent" => (2.0, "content"), "tasty" => (5.0, "happy"), _ => (8.0, "happy") };
        if (leftover) value = value > 0 ? Math.Max(1, Math.Round(value * 0.6)) : value / 2;
        Life.AddMoodlet(world, agent, "meal", leftover ? $"Ate {whose} leftover {meal.Dish}" : $"Ate {whose} {word} {meal.Dish}", value, emotion, 240);
        if (cook == null || cook.Id == agent.Id) return;
        var liked = meal.Quality >= 0.4;
        if (liked) LifeGoals.NoteFed(cook);
        var mealMemory = Life.Remember(world, agent, "meal",
            liked ? (leftover ? $"Had {Life.First(cook)}'s {meal.Dish} cold from the larder" : $"{Life.First(cook)} cooked us {meal.Dish}") : $"{Life.First(cook)} burnt the {meal.Dish}",
            cook.Id, liked ? (leftover ? 0.3 : 0.45) : -0.2, leftover ? 24 : 30);
        SocialModel.NudgeFrom(world, agent.Id, cook.Id, mealMemory, ("friendship", liked ? (leftover ? 1 : 2) : -1), ("closeness", liked && !leftover ? 1 : 0));
        // The cook remembers how it went down (once a meal: the first to eat it says so).
        if (meal.Ate.Count == 1 || (meal.Ate.Count == 2 && meal.Ate[0] == cook.Id))
        {
            Life.Remember(world, cook, "cooked", liked ? $"{Life.First(agent)} loved my {meal.Dish}" : $"{Life.First(agent)} pushed my {meal.Dish} away", agent.Id, liked ? 0.55 : -0.3, 38);
            Life.AddMoodlet(world, cook, "fed", liked ? "Fed the household" : "Dinner flopped", liked ? 5 : -3, liked ? "happy" : "sad", 240);
        }
    }

    /// <summary>
    /// Once a sim minute: a household meal that goes cold with servings left, and a member who has not
    /// eaten, is put away in the larder for a day (<see cref="SharedMeal.Leftover"/>); the rest are cleared.
    /// </summary>
    public static void Tidy(World world)
    {
        var meals = world.Life?.Meals;
        if (meals == null || meals.Count == 0) return;
        var now = Life.Now(world);
        foreach (var meal in meals)
        {
            if (meal.Until > now || meal.Servings <= 0 || meal.Leftover == true) continue;
            var home = world.Households.FirstOrDefault((h) => h.Id == meal.HouseholdId);
            if (home == null || !home.MemberIds.Any((id) => !meal.Ate.Contains(id))) continue;
            if (!world.Objects.Any((o) => o.ChunkId == home.HomeChunkId && Stores(ObjectActions.FixtureOf(o)))) continue;
            meal.Leftover = true;
            meal.Until = now + LEFTOVER_MINUTES;
        }
        meals.RemoveAll((m) => m.Until <= now || m.Servings <= 0);
    }

    // ---- choosing them on one's own

    /// <summary>A shared meal on the table draws the household to it.</summary>
    public static double IntentBias(World world, Agent agent, Intent intent)
    {
        if (intent.Type != "eat" || intent.ObjectId == null) return 0;
        var meal = MealFor(world, agent.HouseholdId);
        if (meal == null || meal.Ate.Contains(agent.Id) || agent.Needs.Hunger >= 85) return 0;
        var obj = world.Objects.FirstOrDefault((o) => o.Id == intent.ObjectId);
        if (obj == null || obj.ChunkId != agent.HomeChunkId) return 0;
        var fixture = ObjectActions.FixtureOf(obj);
        // Leftovers come out of the larder (or the cupboard).
        if (meal.Leftover == true) return Stores(fixture) && agent.Needs.Hunger < 70 ? 14 : 0;
        // At the table where there is one; from the cupboard in a house without.
        if (fixture == "table") return 22;
        return fixture == "cupboard" && !world.Objects.Any((o) => o.ChunkId == obj.ChunkId && ObjectActions.FixtureOf(o) == "table") ? 18 : 0;
    }

    /// <summary>Extra choices a resident may make on their own: cook for the household, write, study, cry it out.</summary>
    public static void Offer(World world, Agent agent, Calendar.DayPlan plan, Action<double, Intent> consider)
    {
        if (world.LifeOff || agent.Life == null) return;
        if (agent.Needs.Hunger < 25 && world.Objects.FirstOrDefault(o => o.Id == "green-bench") is { } bench &&
            NeedsSupper(world, agent, bench) && !ObjectActions.ReservedBy(world, bench.Id, agent.Id))
            consider(220, Intent.Use("eat", bench.Id, "lane-supper"));
        Crafts.Offer(world, agent, consider);
        Disposition.Consider(world, agent, consider);
        var feeling = Feeling(agent);
        var home = world.Households.FirstOrDefault((h) => h.Id == agent.HouseholdId);
        var family = home != null && home.MemberIds.Count >= 2;
        var cookSkill = Skills.Level(agent, "cooking");
        foreach (var obj in world.Objects)
        {
            if (obj.ChunkId != agent.HomeChunkId || obj.Unreachable == true) continue;
            var fixture = ObjectActions.FixtureOf(obj);
            if (fixture is not ("larder" or "counter" or "cupboard" or "desk" or "bed" or "lounge" or "bookcase" or "plant")) continue;
            if (ObjectActions.ReservedBy(world, obj.Id, agent.Id)) continue;
            var far = Math.Sqrt(Sq(agent.X - obj.UseX) + Sq(agent.Z - obj.UseZ)) * 0.35;
            if (fixture == "plant")
            {
                var want = Plants.Want(world, agent, obj);
                if (double.IsFinite(want)) consider(want - far, Intent.Use("work", obj.Id, "water"));
                continue;
            }
            if (fixture is "larder" or "counter" or "cupboard")
            {
                if (obj.Servings is <= 0) continue;
                // Supper for everyone: the meal hour, someone who likes to cook, nothing on the table yet.
                var cookingForOthers = family && plan.Meal > 0 && (Disposition.Has(agent, "family-minded") || Disposition.Has(agent, "generous")) &&
                    world.Agents.Any(p => p.Id != agent.Id && p.HouseholdId == agent.HouseholdId && p.Needs.Hunger < 75);
                if (family && plan.Meal > 0 && (agent.Needs.Hunger < 70 || cookingForOthers) && agent.Needs.Energy > 30 && MealFor(world, agent.HouseholdId) == null)
                {
                    var care = Needs.TraitAxis(agent.Traits.Neatness, 0.5) * 8 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 6 + cookSkill * 3;
                    consider(26 + plan.Meal + care - far, Intent.Use("work", obj.Id, "cook-family"));
                }
                if (feeling == "angry" && agent.Needs.Hunger < 60) consider(34 - far, Intent.Use("work", obj.Id, "cook-angry"));
            }
            else if (fixture == "desk")
            {
                var restless = 100 - agent.Needs.Purpose;
                consider(restless * 0.35 + Needs.TraitAxis(agent.Traits.Diligence, 0.5) * 10 - far - 6 + plan.Work * 0.5, Intent.Use("work", obj.Id, "write"));
            }
            else if ((fixture == "bed" || fixture == "lounge") && feeling == "sad" && Strength(agent) >= 0.6)
            {
                consider(14 + Strength(agent) * 20 - far, Intent.Use("comfort", obj.Id, "cry"));
            }
        }
    }

    static double Sq(double v) => v * v;

    // ---- sitting down to chat

    /// <summary>Someone sat on the sofa "to chat" asks a free person nearby to talk. Once a sim minute.</summary>
    public static void SofaChats(World world)
    {
        foreach (var agent in world.Agents)
        {
            var use = agent.Action;
            if (use?.Type != "use" || use.Label != SOFA_CHAT || use.Stage != "hold" || SocialModel.GroupOf(world, agent.Id) != null) continue;
            Agent? best = null;
            var bestD = 6.0;
            foreach (var other in world.Agents)
            {
                if (other.Id == agent.Id || Math.Abs((other.Story ?? 0) - (agent.Story ?? 0)) > 0.1 || Relationships.IsBusy(other)) continue;
                if (other.Role == "player" && agent.Role != "player") continue;
                var d = Math.Sqrt(Sq(other.X - agent.X) + Sq(other.Z - agent.Z));
                if (d < bestD) { bestD = d; best = other; }
            }
            if (best == null) continue;
            Actions.OfferSocial(world, agent, best.Id, "chat");
            if (SocialModel.GroupOf(world, agent.Id) == null) use.Label = "Sit";
        }
    }

    /// <summary>A cuddle is asked of the partner: they come to sit together, and both feel it.</summary>
    public static bool Cuddle(World world, Agent agent, SimObject bed)
    {
        var partner = CuddlePartner(world, agent, bed);
        if (partner == null) return false;
        Actions.OfferSocial(world, agent, partner.Id, "fond");
        if (SocialModel.SharedGroup(world, agent.Id, partner.Id) == null) return false;
        Life.AddMoodlet(world, agent, $"cuddle", $"Cuddled with {Life.First(partner)}", 6, "flirty", 240);
        Life.AddMoodlet(world, partner, $"cuddle", $"Cuddled with {Life.First(agent)}", 6, "flirty", 240);
        SocialModel.Nudge(world, agent.Id, partner.Id, ("closeness", 3), ("attraction", 2));
        SocialModel.Nudge(world, partner.Id, agent.Id, ("closeness", 3), ("attraction", 2));
        return true;
    }
}
