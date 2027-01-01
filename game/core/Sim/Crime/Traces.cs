using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>
/// What a deed and its making leave behind. Every clue here is of something that has just truly happened: a sale that was
/// made, somebody who stood in plain sight of somebody, a hand on a door, a row that others remember. That goes for those
/// which point the wrong way too: whoever was in the house that day has left a print there, and the victim's other enemies
/// were heard quarrelling as well.
/// </summary>
static class Traces
{
    static string Name(World world, string id) => Family.NameOf(world, id);

    static string About(double at) => Time.FormatClock(at % 1440);

    static double Dice(World world, Plan plan, string what) => Life.Hash(world, plan.Id, what);

    /// <summary>
    /// Of several who know the same thing, who is the one to tell of it. The one who did it is somewhat sooner it than another: much of what the others have
    /// to tell is about them, and that they cannot tell themselves. Only so does it come out about even, and telling or not telling says nothing.
    /// </summary>
    static double Turn(World world, Plan plan, string who, string what) => Dice(world, plan, what + who) * (who == plan.Who ? 0.35 : 1);

    static Clue Clue(string kind, string shows, double strength, string points, string maker, string source, string text, string place, double x, double z, double story, string spot) =>
        new() { Kind = kind, Shows = shows, Strength = strength, Points = points, Maker = maker, Source = source, Text = text, Place = place, X = x, Z = z, Story = story, Spot = spot };

    // ---- beforehand

    /// <summary>The thing was paid for: the stall writes its sales down, and whoever was serving may remember.</summary>
    internal static void Bought(World world, Plan plan, Agent who, double now)
    {
        var thing = Way.Of(plan.Way)?.Thing ?? "something";
        var book = Clue("bought", "means", 0.55, who.Id, who.Id, "sale", $"The stall's book has {thing} down, sold to {Life.First(who)}", "ellison-stall", who.X, who.Z, 0, "ellison-stall/ground");
        book.PlanId = plan.Id;
        Crime.Leave(world, book);
        foreach (var keeper in world.Agents)
        {
            if (keeper.Id == who.Id || !Grown.Is(keeper) || keeper.Action is not { Type: "shift", WorkplaceId: "ellison-stall" }) continue;
            var told = Clue("bought", "means", 0.6, who.Id, who.Id, "sale", $"I sold {Life.First(who)} {thing} at the stall", "ellison-stall", who.X, who.Z, 0, "");
            (told.PlanId, told.Holder) = (plan.Id, keeper.Id);
            Crime.Leave(world, told);
            break;
        }
    }

    /// <summary>Somebody who thinks on paper leaves paper.</summary>
    internal static void Page(World world, Plan plan, Agent who, double now)
    {
        if (Dice(world, plan, "page") > 0.75 - Plots.Care(world, plan) * 0.6) return;
        var page = Clue("thing", "motive", 0.6, who.Id, who.Id, "step", $"A page of times, with {Name(world, plan.Target)}'s name at the top", who.HomeChunkId, who.X, who.Z, who.Story ?? 0, $"{who.HomeChunkId}/ground");
        (page.PlanId, page.Reading) = (plan.Id, $"It is in {Life.First(who)}'s hand");
        Crime.Leave(world, page);
    }

    /// <summary>Somebody saw them at it, and will remember it if it comes to that.</summary>
    internal static void Noticed(World world, Plan plan, Agent who, Agent other, string step, double now)
    {
        var target = Name(world, plan.Target);
        var text = step == "habits" ? $"I saw {Life.First(who)} standing about across from {target}'s house, for no reason I could see" : $"I saw {Life.First(who)} buying {Way.Of(plan.Way)?.Thing ?? "something"} at the stall";
        var clue = Clue("seen", step == "habits" ? "motive" : "means", 0.45, who.Id, who.Id, "sight", text, Trail.PlaceOf(who), who.X, who.Z, 0, "");
        (clue.PlanId, clue.Holder) = (plan.Id, other.Id);
        Crime.Leave(world, clue);
        Life.Remember(world, other, "dark_saw", text.Replace("I saw", "Saw", StringComparison.Ordinal), who.Id, -0.3, 40);
        if (other.Role == "player" && other.Id != plan.Target) Actions.Notify(world, step == "habits" ? $"{Life.First(who)} has been standing across from {target}'s house for a while" : $"{Life.First(who)} is buying {Way.Of(plan.Way)?.Thing ?? "something"}, and looks round while doing it");
    }

    // ---- the deed

    /// <summary>
    /// What a hand print by the door and a shoe print weigh: the same whoever left them, for they look the same and the lab says the same. Else the
    /// points on the board would say what the words do not.
    /// </summary>
    const double HAND = 0.5, SHOE = 0.38;

    /// <summary>"Tall, and broad": what shows of anybody in the dark.</summary>
    static string Tall(Agent who) => who.Appearance.Height > 0.58 ? "Tall" : who.Appearance.Height < 0.42 ? "Small" : "Neither tall nor small";

    static string Look(Agent who)
    {
        var look = who.Appearance;
        return Tall(who) + (look.Weight > 0.55 ? ", and heavily built" : look.Weight < 0.4 ? ", and slight" : "");
    }

    /// <summary>Everybody grown it could have been, by that: themselves among them.</summary>
    static List<Agent> Alike(World world, Agent who, string? victim) => world.Agents.Where((other) => other.Id != victim && Grown.Is(other) && Look(other) == Look(who)).ToList();

    /// <summary>Close enough to it to be told of as there.</summary>
    static bool Near(Case item, string place, double x, double z) => place == item.Place || Math.Abs(x - item.X) + Math.Abs(z - item.Z) < 16;

    /// <summary>"by Orchard House", "near there", "out on the lane": where somebody was seen, in the same words whoever it was.</summary>
    static string Where(World world, Case item, bool near) => !near ? "out on the lane" : item.Place == Crime.Find(world, item.Victim)?.HomeChunkId || Layout.ChunkById(item.Place)?.Kind == "house" ? $"by {Layout.ChunkById(item.Place)?.Name ?? "the house"}" : "near there";

    /// <summary>What it says that somebody was seen there: the nearer to it in place and hour, the more. That is all a witness has to go by, so it goes for everybody.</summary>
    static double Told(Case item, bool near, double at) => Math.Abs(item.At - at) switch { <= 12 => near ? 0.78 : 0.45, <= 25 => near ? 0.55 : 0.4, _ => near ? 0.4 : 0.3 };

    /// <summary>One more who truly saw them, coming or going.</summary>
    internal static void Seen(World world, Case item, Plan plan, Sighting seen)
    {
        if (Crime.Find(world, seen.Who) is not { } witness || !Grown.Is(witness) || seen.Who == plan.Who || seen.Who == item.Victim) return;
        var near = Near(item, seen.Place, seen.X, seen.Z);
        if (Crime.StateOf(world).Clues.Exists((clue) => clue.CaseId == item.Id && clue.Holder == seen.Who && clue.Source == "sight" && clue.Shows == "chance")) return;
        var where = Where(world, item, near);
        var clue = Clue("seen", "chance", Told(item, near, seen.At), plan.Who, plan.Who, "sight", $"I saw {Name(world, plan.Who)} {where} at about {About(seen.At)}", near ? item.Place : seen.Place, seen.X, seen.Z, seen.Story, "");
        (clue.CaseId, clue.Holder, clue.At) = (item.Id, seen.Who, seen.At);
        // In the dark, somebody they do not know well is a shape. Most say so; now and then one is sure, and wrong.
        if (seen.Dark == true && Crime.Find(world, plan.Who) is { } who && SocialModel.Feelings(world, witness.Id, who.Id).Familiarity < 55 && Dice(world, plan, "dark" + witness.Id) < 0.6)
        {
            var alike = Alike(world, who, item.Victim);
            var took = alike.Where((other) => other.Id != who.Id && other.Id != witness.Id && SocialModel.Feelings(world, witness.Id, other.Id).Familiarity >= 30).OrderByDescending((other) => SocialModel.Feelings(world, witness.Id, other.Id).Resentment + SocialModel.Feelings(world, witness.Id, other.Id).Familiarity * 0.3).ThenBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
            // Who knows of a quarrel sees the one they expect to see: of about that height, and it was dark.
            var expected = world.Agents.Where((other) => other.Id != who.Id && other.Id != witness.Id && other.Id != item.Victim && Grown.Is(other) && item.Victim != null && Tall(other) == Tall(who)
                && (Life.FeudOf(world, other.Id, item.Victim) != "" || witness.Memory.Exists((memory) => memory.Heard == null && (memory.Slant ?? 0) < 0 && memory.Participants is { Count: >= 3 } people && people.Contains(other.Id) && people.Contains(item.Victim))))
                .OrderBy((other) => other.Id, StringComparer.Ordinal).FirstOrDefault();
            took = expected ?? took;
            if (took != null && Dice(world, plan, "mistaken" + witness.Id) < (expected != null ? 0.65 : 0.4)) (clue.Points, clue.Mistaken, clue.Strength, clue.Text) = (took.Id, true, near ? 0.6 : 0.35, $"I saw somebody {where} at about {About(seen.At)}. I took it for {Life.First(took)}");
            else (clue.Points, clue.Fits, clue.Strength, clue.Text) = (null, alike.Select((other) => other.Id).ToList(), 0.3, $"I saw somebody {where} at about {About(seen.At)}. {Look(who)}, more I could not make out");
        }
        Crime.Leave(world, clue);
    }

    /// <summary>All that the deed itself leaves. <paramref name="dead"/>: it went through.</summary>
    internal static void Deed(World world, Plan plan, Case item, Agent who, Agent target, Way way, bool dead, bool knew, double now)
    {
        var state = Crime.StateOf(world);
        foreach (var clue in state.Clues) if (clue.PlanId == plan.Id) clue.CaseId = item.Id;
        foreach (var seen in plan.Seen) if (seen.Of == null) Seen(world, item, plan, seen);
        var care = Plots.Care(world, plan);
        var indoors = Layout.ChunkById(item.Place)?.Kind == "house";
        var name = Life.First(who);
        string At(double x, double z, double story) => Detecting.SpotFor(world, item, item.Place, x, z, story);
        void Here(Clue clue, string? reading, bool lab, double? fades = null)
        {
            (clue.CaseId, clue.Reading, clue.Lab, clue.Fades) = (item.Id, reading, lab ? true : null, fades);
            Crime.Leave(world, clue);
        }
        if (!dead) Account(world, plan, item, who, target, way, knew);
        // A hand on the door. (Of somebody who lives there it says nothing, and nobody writes it down: of them as little as of anybody else who does.)
        if (indoors && who.HomeChunkId != item.Place && Dice(world, plan, "print") > care * 0.75)
            Here(Clue("print", "chance", HAND, who.Id, who.Id, "deed", "A hand print by the door", item.Place, item.X, item.Z, 0, $"{item.Place}/way"), $"It is {name}'s", true);
        if (way.Struggle && Dice(world, plan, "cloth") > 0.2 + care * 0.45)
            Here(Clue("cloth", "means", 0.62, who.Id, who.Id, "deed", "A torn bit of cloth, caught on something", item.Place, item.X, item.Z, item.Story, At(item.X + 0.6, item.Z, item.Story)), $"It is from something of {name}'s", true);
        if (way.Struggle) Torn(world, plan, item, who, care);
        if (way.Id == "stairs") Light(world, plan, item, who, care);
        if (way.Thing != null)
        {
            // Left behind in a hurry, or got rid of on the way.
            var left = Dice(world, plan, "thing") > 0.25 + care * 0.6;
            var (place, spot, text) = left ? (item.Place, At(item.X - 0.8, item.Z + 0.6, item.Story), $"{char.ToUpperInvariant(way.Thing[0])}{way.Thing[1..]}, where it does not belong") : ("cinder-street", "cinder-street/ground", $"{char.ToUpperInvariant(way.Thing[0])}{way.Thing[1..]}, thrown into the hedge by the lane");
            Here(Clue("thing", "means", 0.66, who.Id, who.Id, "deed", text, place, item.X, left ? item.Z : item.Z > -6 ? -2 : -10, left ? item.Story : 0, spot), way.Own ? $"It has stood on {name}'s shelf for years" : $"The prints on it are {name}'s", true);
        }
        if (way.Own) Missing(world, plan, item, who, way);
        var sky = Weathers.WeatherOf(world);
        double gone = now + (sky.Wet ? 10 : 36) * 60;
        if (!indoors || sky.Wet && who.HomeChunkId != item.Place)
            Here(Clue("trace", "chance", SHOE, who.Id, who.Id, "deed", "A shoe print in the soft ground", item.Place, item.X, item.Z, 0, $"{item.Place}/way"), $"It is the size and the tread of {name}'s", true, gone);
        WentOut(world, plan, item, who);
        OutToo(world, plan, item, who);
        if (way.Struggle && indoors) Voice(world, plan, item, who);
        Around(world, plan, item);
        // Whoever else was truly there that day has left as much, from when they were.
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || other.Id == target.Id || !Grown.Is(other) || other.HomeChunkId == item.Place) continue;
            if (item.Stays.FindLast((stay) => stay.Who == other.Id && stay.Place == item.Place && stay.Until - stay.From >= 4) is not { } was) continue;
            void Theirs(string kind, string text, string reading, double? fades)
            {
                var left = Clue(kind, "chance", kind == "print" ? HAND : SHOE, other.Id, other.Id, "stay", text, item.Place, item.X, item.Z, 0, $"{item.Place}/way");
                left.At = Math.Min(was.Until, now);
                Here(left, reading, true, fades);
            }
            if (indoors && Dice(world, plan, "other" + other.Id) >= 0.45) Theirs("print", "A hand print by the door", $"It is {Life.First(other)}'s", null);
            // (The ground before a door is as soft for them, on a wet day.)
            if ((!indoors || sky.Wet) && Dice(world, plan, (indoors ? "tread" : "other") + other.Id) >= 0.45) Theirs("trace", "A shoe print in the soft ground", $"It is the size and the tread of {Life.First(other)}'s", gone);
        }
        Quarrels(world, plan, item, who, target);
        // Time to put things straight, for a careful one whom nobody disturbed.
        if (dead && care > 0.62)
            foreach (var clue in state.Clues)
                if (clue.CaseId == item.Id && clue.State == "there" && clue.Source == "deed" && clue.Kind is "print" or "trace" && Dice(world, plan, "clean" + clue.Kind) < care - 0.25) clue.State = "cleaned";
    }

    /// <summary>
    /// The one who got away says what they truly saw: a face, a voice they know, whoever had brought the cup; or, in the dark and
    /// from behind, a shape, and that it was no more than that.
    /// </summary>
    static void Account(World world, Plan plan, Case item, Agent who, Agent target, Way way, bool knew)
    {
        var name = Life.First(who);
        var told = Clue("seen", "chance", 0.95, who.Id, who.Id, "sight", $"It was {name}. I looked {name} in the face", item.Place, item.X, item.Z, item.Story, "");
        if (way.Id == "cup") (told.Strength, told.Text) = knew ? (0.9, $"{name} brought me that cup, and watched me lift it") : (0.6, $"I set it down after a sip, it was that bitter. {name} had been here just before");
        else if (!knew) (told.Points, told.Fits, told.Strength, told.Text) = (null, Alike(world, who, target.Id).Select((other) => other.Id).ToList(), 0.35, $"{(way.Places[0] == "out" ? "It was dark, and they came from behind" : "It all went so fast, and the light was out")}. I never saw the face. {Look(who)}, that is all I can say");
        else if (way.Id == "dark") (told.Strength, told.Text) = (0.8, $"It was dark, but I know that voice. It was {name}");
        (told.CaseId, told.Holder) = (item.Id, target.Id);
        Crime.Leave(world, told);
    }

    /// <summary>
    /// It was not quiet, and it shows on them: a button gone, a sleeve torn. The button lies where it came off; the coat is at the
    /// back of their own wardrobe; and whoever meets them the next day may see it (<see cref="Worn"/>).
    /// </summary>
    static void Torn(World world, Plan plan, Case item, Agent who, double care)
    {
        if (Dice(world, plan, "torn") > 1 - care * 0.42) return;
        item.Torn = true;
        var name = Life.First(who);
        if (Dice(world, plan, "button") > 0.3 + care * 0.35)
        {
            var button = Clue("cloth", "means", 0.55, who.Id, who.Id, "deed", "A button, with a thread still in it", item.Place, item.X, item.Z, item.Story, Detecting.SpotFor(world, item, item.Place, item.X - 0.4, item.Z - 0.4, item.Story));
            (button.CaseId, button.Lab, button.Reading) = (item.Id, true, $"It is off {name}'s coat");
            Crime.Leave(world, button);
        }
        // (Somebody who thinks of everything has burnt the coat by morning.)
        if (Dice(world, plan, "coat") < care - 0.4) return;
        var coat = Clue("cloth", "means", 0.5, who.Id, who.Id, "deed", "A coat with a torn sleeve, pushed to the back of the wardrobe", who.HomeChunkId, who.X, who.Z, 0, $"{who.HomeChunkId}/ground");
        coat.CaseId = item.Id;
        Crime.Leave(world, coat);
    }

    /// <summary>A fall wants the dark: whoever has thought about it puts the lamp out first. It is truly out then, and a hand has been on it.</summary>
    static void Light(World world, Plan plan, Case item, Agent who, double care)
    {
        if (care < 0.4) return;
        var lamp = world.Objects.Where((obj) => obj.Kind == "lamp" && obj.ChunkId == item.Place && obj.Lit != false).OrderBy((obj) => Math.Abs(obj.X - item.X) + Math.Abs(obj.Z - item.Z) + Math.Abs((obj.Story ?? 0) - item.Story) * 9).ThenBy((obj) => obj.Id, StringComparer.Ordinal).FirstOrDefault();
        if (lamp == null) return;
        lamp.Lit = false;
        if (Dice(world, plan, "lamp") < care * 0.45) return;
        var clue = Clue("print", "means", 0.55, who.Id, who.Id, "deed", "The lamp by it had been put out, and there are fingers on it", item.Place, lamp.X, lamp.Z, lamp.Story ?? 0, Detecting.SpotFor(world, item, item.Place, lamp.UseX, lamp.UseZ, lamp.Story ?? 0));
        (clue.CaseId, clue.Lab, clue.Reading) = (item.Id, true, $"The fingers on it are {Life.First(who)}'s");
        Crime.Leave(world, clue);
    }

    /// <summary>In the days after it, somebody who truly stands before them in daylight sees what the night has done to their clothes.</summary>
    internal static void Worn(World world, Case item, Agent who, double now)
    {
        var state = Crime.StateOf(world);
        if (item.Torn != true || now - item.At is < 300 or > 2.5 * 1440 || state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Source == "worn") >= 2) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || !Grown.Is(other) || !Sight.Sees(other, who, 4) || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Source == "worn" && clue.Holder == other.Id) || Life.Hash(world, item.Id + other.Id, "worn", Math.Floor(now / 30)) > 0.12) continue;
            var clue = Clue("cloth", "means", 0.5, who.Id, who.Id, "worn", $"{Life.First(who)} had a sleeve torn and a button gone, the day after. Said it was the gate", "", 0, 0, 0, "");
            (clue.CaseId, clue.Holder) = (item.Id, other.Id);
            Crime.Leave(world, clue);
            return;
        }
    }

    /// <summary>Who was at home with them knows when they went out: it is in the lane's own record.</summary>
    static void WentOut(World world, Plan plan, Case item, Agent who)
    {
        var last = item.Stays.FindLast((stay) => stay.Who == who.Id && stay.Place == who.HomeChunkId && stay.Until < item.At - 2 && item.At - stay.Until < 100);
        // (Somebody who has thought about it sees to it that nobody notices.)
        if (last == null || who.HomeChunkId == item.Place || Dice(world, plan, "out") < Plots.Care(world, plan) * 0.6) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || !Grown.Is(other) || !item.Stays.Exists((stay) => stay.Who == other.Id && stay.Place == who.HomeChunkId && stay.From <= last.Until && stay.Until >= last.Until)) continue;
            var clue = Clue("seen", "chance", 0.45, who.Id, who.Id, "sight", $"{Life.First(who)} went out at about {About(last.Until)}, and did not say where", who.HomeChunkId, 0, 0, 0, "");
            (clue.CaseId, clue.Holder, clue.At) = (item.Id, other.Id, last.Until);
            Crime.Leave(world, clue);
            return;
        }
    }

    /// <summary>Others were out that evening too, and those at home with them know it as well: the same words, and as true.</summary>
    static void OutToo(World world, Plan plan, Case item, Agent who)
    {
        var told = 0;
        foreach (var other in world.Agents.Where((other) => other.Id != who.Id && other.Id != item.Victim && Grown.Is(other) && other.HomeChunkId != item.Place).OrderBy((other) => Dice(world, plan, "out" + other.Id)))
        {
            if (told >= 2) return;
            if (item.Stays.Exists((stay) => stay.Who == other.Id && stay.Place == other.HomeChunkId && stay.From <= item.At && stay.Until >= item.At - 2)) continue;
            if (item.Stays.FindLast((stay) => stay.Who == other.Id && stay.Place == other.HomeChunkId && stay.Until < item.At - 2 && item.At - stay.Until < 100) is not { } last) continue;
            // (Somebody who only went to work, and said so, is no riddle to anybody.)
            if (Channels.RunningActivities(other).Exists((action) => action.Type == "shift")) continue;
            // (Whoever did it has been on the way for a while. Only now and then is it told of somebody who had just gone out, or that alone would clear them.)
            if (item.At - last.Until < 30 && Dice(world, plan, "just" + other.Id) < 0.75) continue;
            if (world.Agents.Find((one) => one.Id != other.Id && Grown.Is(one) && item.Stays.Exists((stay) => stay.Who == one.Id && stay.Place == other.HomeChunkId && stay.From <= last.Until && stay.Until >= last.Until)) is not { } mate) continue;
            var clue = Clue("seen", "chance", 0.45, other.Id, other.Id, "sight", $"{Life.First(other)} went out at about {About(last.Until)}, and did not say where", other.HomeChunkId, 0, 0, 0, "");
            (clue.CaseId, clue.Holder, clue.At) = (item.Id, mate.Id, last.Until);
            Crime.Leave(world, clue);
            told++;
        }
    }

    /// <summary>
    /// Two and a half hours after it, when the one who did it is in by any reckoning: who else has come in since, with somebody there who saw them do it. (The one who did it is seen to by
    /// <see cref="CameIn"/>, when they do.)
    /// </summary>
    internal static void CameToo(World world, Case item, double now)
    {
        if (item.Kind is not ("killing" or "attempt") || item.Evening == true || now - item.At is < 150 or > 180) return;
        item.Evening = true;
        var told = 0;
        var trail = Crime.StateOf(world).Trail;
        foreach (var other in world.Agents.Where((other) => other.Id != item.Doer && other.Id != item.Victim && Grown.Is(other)).OrderBy((other) => Life.Hash(world, item.Id + other.Id, "came in")))
        {
            if (told >= 2) return;
            if (trail.FindLast((stay) => stay.Who == other.Id && stay.From > item.At + 1 && stay.From <= item.At + 150 && Layout.ChunkById(stay.Place)?.Kind == "house" && stay.Until - stay.From >= 3) is not { } came) continue;
            if (world.Agents.Find((one) => one.Id != other.Id && one.Id != item.Doer && Grown.Is(one) && trail.Exists((stay) => stay.Who == one.Id && stay.Place == came.Place && stay.From <= item.At && stay.Until >= came.From)) is not { } there) continue;
            var clue = Clue("seen", "chance", 0.5, other.Id, other.Id, "sight", $"{Life.First(other)} came in at about {About(came.From)}, and not before", came.Place, 0, 0, 0, "");
            (clue.CaseId, clue.Holder, clue.At) = (item.Id, there.Id, came.From);
            Crime.Leave(world, clue);
            told++;
        }
    }

    /// <summary>A thing like that is on others' nerves too: whoever has been afraid since is not right either, and those near to them see it.</summary>
    internal static void Shaken(World world, Case item, double now)
    {
        var state = Crime.StateOf(world);
        if (state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Source == "fear") >= 2) return;
        foreach (var who in world.Agents)
        {
            if (who.Id == item.Doer || who.Id == item.Victim || !Grown.Is(who) || who.Life?.Moodlets.Exists((mood) => mood.Id is "dark:fear" or "dark:shock" && mood.Value <= -5) != true || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Points == who.Id)) continue;
            foreach (var other in world.Agents)
            {
                if (other.Id == who.Id || !Grown.Is(other) || other.HouseholdId != who.HouseholdId && !Spoke(other, who, item.At) || Life.Hash(world, item.Id + who.Id + other.Id, "shaken", Math.Floor(now / 1440)) > 0.16) continue;
                var clue = Clue("manner", "chance", 0.34, who.Id, who.Id, "fear", $"{Life.First(who)} has not been right since that night. Jumps at every knock", "", 0, 0, 0, "");
                (clue.CaseId, clue.Holder) = (item.Id, other.Id);
                Crime.Leave(world, clue);
                Life.Remember(world, other, "dark_manner", $"{Life.First(who)} has not been right since that night", who.Id, -0.1, 30);
                return;
            }
        }
    }

    static bool Spoke(Agent other, Agent who, double since) => other.Memory.Exists((memory) => memory.About == who.Id && memory.Heard == null && memory.Kind is "good_talk" or "confided" or "meal" or "argument" && memory.Day * 1440 + memory.Minute > since);

    /// <summary>It carries on a still evening: whoever is awake next door hears it, and knows a voice they know.</summary>
    static void Voice(World world, Plan plan, Case item, Agent who)
    {
        foreach (var other in world.Agents.OrderBy((other) => Math.Abs(other.X - item.X) + Math.Abs(other.Z - item.Z)).ThenBy((other) => other.Id, StringComparer.Ordinal))
        {
            if (other.Id == who.Id || other.Id == item.Victim || !Grown.Is(other) || SocialModel.PostureOf(other) == "sleep") continue;
            if (Math.Abs(other.X - item.X) + Math.Abs(other.Z - item.Z) > 30) return;
            if (Dice(world, plan, "voice" + other.Id) > 0.4) continue;
            var knows = SocialModel.Feelings(world, other.Id, who.Id).Familiarity >= 50;
            var clue = Clue("seen", "chance", knows ? 0.55 : 0.2, who.Id, who.Id, "heard", knows ? $"I heard voices from {Layout.ChunkById(item.Place)?.Name ?? "over there"} at about {About(item.At)}, and a crash. One of them was {Life.First(who)}'s" : $"There was a crash from {Layout.ChunkById(item.Place)?.Name ?? "over there"} at about {About(item.At)}. Then it was quiet", item.Place, item.X, item.Z, 0, "");
            (clue.CaseId, clue.Holder) = (item.Id, other.Id);
            if (!knows) clue.Points = null;
            Crime.Leave(world, clue);
            return;
        }
    }

    /// <summary>
    /// Whoever else was truly seen about that evening (<see cref="Sighting.Of"/>), and had nothing to do with it: at any hour of it, as the one who did
    /// it is, or the hour alone would say who that was.
    /// </summary>
    static void Around(World world, Plan plan, Case item)
    {
        var told = 0;
        foreach (var of in plan.Seen.Where((row) => row.Of != null).GroupBy((row) => row.Of!).OrderBy((of) => Dice(world, plan, "about" + of.Key) * (of.Any((row) => row.Who == plan.Who) ? 0.5 : 1)))
        {
            if (told >= 2) return;
            var seen = of.OrderBy((row) => Life.Hash(world, plan.Id + row.Of, "when", row.At) * (row.Who == plan.Who ? 0.5 : 1)).First();
            if (AlsoSeen(world, item, of.Key, seen.Who, seen.Place, seen.X, seen.Z, seen.At)) told++;
        }
    }

    static bool AlsoSeen(World world, Case item, string who, string witness, string place, double x, double z, double at)
    {
        if (Crime.Find(world, who) is not { } other || Crime.Find(world, witness) is not { } saw || !Grown.Is(other) || !Grown.Is(saw) || Crime.StateOf(world).Clues.Exists((had) => had.CaseId == item.Id && had.Source == "sight" && had.Points == who && had.Holder == witness)) return false;
        var near = Near(item, place, x, z);
        var clue = Clue("seen", "chance", Told(item, near, at), who, who, "sight", $"I saw {Life.First(other)} {Where(world, item, near)} at about {About(at)}", near ? item.Place : place, x, z, 0, "");
        (clue.CaseId, clue.Holder, clue.At) = (item.Id, saw.Id, at);
        Crime.Leave(world, clue);
        return true;
    }

    /// <summary>Just after it others are out there too, and are seen: by the minute, for as long as the one who did it may be (<see cref="Deed.Away"/>).</summary>
    internal static void AboutAfter(World world, Case item, double now)
    {
        var since = now - item.At;
        if (item.Kind is not ("killing" or "attempt") || item.PlanId == null || since < 1 || since >= Sim.Deed.AFTER) return;
        var had = Crime.StateOf(world).Clues.Count((clue) => clue.CaseId == item.Id && clue.Source == "sight" && clue.Points != item.Doer && clue.At > item.At && clue.Text.StartsWith("I saw ", StringComparison.Ordinal));
        if (had >= 1) return;
        foreach (var other in world.Agents.OrderBy((other) => Life.Hash(world, item.Id + other.Id, "after")).ToList())
        {
            // (Each at a minute of their own: not all in the first one.)
            if (other.Id == item.Doer || other.Id == item.Victim || !Grown.Is(other) || !Trail.Outdoors(other.X, other.Z) || since < 1 + Life.Hash(world, item.Id + other.Id, "minute") * (Sim.Deed.AFTER - 6)) continue;
            if (Sim.Deed.Witness(world, other, item.Doer, item.Victim, item.Id) is { } saw && AlsoSeen(world, item, other.Id, saw.Id, Trail.PlaceOf(other), other.X, other.Z, now)) return;
        }
    }

    /// <summary>It stood on their own shelf, and it does not any more. Whoever lives there or has called there knows it.</summary>
    static void Missing(World world, Plan plan, Case item, Agent who, Way way)
    {
        var (name, what) = (Life.First(who), way.Thing!.StartsWith("a ", StringComparison.Ordinal) ? way.Thing[2..] : way.Thing);
        var gap = Clue("thing", "means", 0.5, who.Id, who.Id, "gap", $"A ring in the dust on the shelf, where a {what} stood", who.HomeChunkId, who.X, who.Z, 0, $"{who.HomeChunkId}/ground");
        gap.CaseId = item.Id;
        Crime.Leave(world, gap);
        var told = 0;
        foreach (var other in world.Agents)
        {
            if (told >= 2 || other.Id == who.Id || !Grown.Is(other)) continue;
            var calls = other.HouseholdId == who.HouseholdId || other.Memory.Exists((memory) => memory.About == who.Id && memory.Kind is "visited" or "hosted" or "meal") || (Life.BondOf(world, other.Id, who.Id)?.Stage is "good_friend" or "close_friend");
            if (!calls || Dice(world, plan, "missed" + other.Id) < 0.35) continue;
            var clue = Clue("thing", "means", 0.52, who.Id, who.Id, "gap", $"There was {way.Thing} on {name}'s shelf. It is not there now", "", 0, 0, 0, "");
            (clue.CaseId, clue.Holder) = (item.Id, other.Id);
            Crime.Leave(world, clue);
            told++;
        }
    }

    /// <summary>They have got to where they mean to have been, or home. Whoever was there already knows when they came in.</summary>
    internal static void CameIn(World world, Plan plan, Case item, Agent who, double now)
    {
        var place = Trail.PlaceOf(who);
        if (Layout.ChunkById(place)?.Kind != "house") return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || !Grown.Is(other) || SocialModel.PostureOf(other) == "sleep" || Trail.PlaceOf(other) != place) continue;
            if (!item.Stays.Exists((stay) => stay.Who == other.Id && stay.Place == place && stay.From <= item.At)) continue;
            var clue = Clue("seen", "chance", 0.5, who.Id, who.Id, "sight", $"{Life.First(who)} came in at about {About(now)}, and not before", place, who.X, who.Z, 0, "");
            (clue.CaseId, clue.Holder, clue.At) = (item.Id, other.Id, now);
            Crime.Leave(world, clue);
            return;
        }
    }

    /// <summary>
    /// How they have been since: those who live with them or have truly spoken with them since that night notice what it does to
    /// them. Somebody cold gives nothing away.
    /// </summary>
    internal static void Manner(World world, Case item, Agent who, double guilt, double now)
    {
        var state = Crime.StateOf(world);
        // (Others are frightened, and seen to be. That is theirs, and takes nothing away from this.)
        if (guilt < 34 || state.Clues.Count((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Source == "guilt") >= 2) return;
        foreach (var other in world.Agents)
        {
            if (other.Id == who.Id || !Grown.Is(other) || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Kind == "manner" && clue.Source == "guilt" && clue.Holder == other.Id)) continue;
            var close = other.HouseholdId == who.HouseholdId || Spoke(other, who, item.At);
            if (!close || Life.Hash(world, item.Id + other.Id, "manner", Math.Floor(now / 1440)) > 0.1 + guilt / 260) continue;
            var clue = Clue("manner", "chance", 0.34, who.Id, who.Id, "guilt", $"{Life.First(who)} has not been right since that night. Jumps at every knock", "", 0, 0, 0, "");
            (clue.CaseId, clue.Holder) = (item.Id, other.Id);
            Crime.Leave(world, clue);
            Life.Remember(world, other, "dark_manner", $"{Life.First(who)} has not been right since that night", who.Id, -0.1, 30);
            return;
        }
    }

    /// <summary>In an open talk with somebody close it slips out: a thing only one who was there could know.</summary>
    internal static void Slip(World world, Case item, Agent who, double guilt, double now)
    {
        var state = Crime.StateOf(world);
        if (guilt < 44 || state.Clues.Exists((clue) => clue.CaseId == item.Id && clue.Kind == "slip")) return;
        var talk = who.Memory.FindLast((memory) => memory.Heard == null && memory.Id != null && memory.About != null && memory.Kind is "confided" or "good_talk" or "comforted" && memory.Day * 1440 + memory.Minute > Math.Max(item.At, now - 1440));
        if (talk == null || Crime.Find(world, talk.About) is not { } other || !Grown.Is(other) || Life.Hash(world, item.Id, "slip", Math.Floor(now / 1440)) > (guilt - 30) / 180) return;
        var clue = Clue("slip", "chance", 0.62, who.Id, who.Id, $"talk:{talk.Id}", $"{Life.First(who)} said a thing about that night that nobody could know who was not there", "", 0, 0, 0, "");
        (clue.CaseId, clue.Holder) = (item.Id, other.Id);
        Crime.Leave(world, clue);
        Life.Remember(world, who, "dark_slip", $"I said too much to {Life.First(other)}", other.Id, -0.3, 50);
        Life.Remember(world, other, "dark_slip", $"{Life.First(who)} let something slip about that night", who.Id, -0.3, 50);
    }

    /// <summary>What was thrown away by the lane is by the lane: in daylight somebody may truly come upon it, and take it to the police.</summary>
    internal static void HandedIn(World world, Case item, double now)
    {
        foreach (var clue in Crime.StateOf(world).Clues)
        {
            if (clue.CaseId != item.Id || clue.State != "there" || clue.Kind != "thing" || clue.Place != "cinder-street" || clue.Holder != null) continue;
            foreach (var other in world.Agents)
            {
                if (other.Id == item.Doer || !Grown.Is(other) || Math.Abs(other.X - clue.X) + Math.Abs(other.Z - clue.Z) > 9 || Life.Hash(world, clue.Id + other.Id, "find", Math.Floor(now / 30)) > 0.06) continue;
                Detecting.Take(world, item, clue, other.Id);
                if (other.Role == "player") Actions.Notify(world, $"{Life.First(other)} has found something by the lane, and takes it to the police");
                return;
            }
        }
    }

    /// <summary>Who had something against the victim, as others remember it: the one who did it, and the ones who did not.</summary>
    static void Quarrels(World world, Plan plan, Case item, Agent who, Agent target)
    {
        var state = Crime.StateOf(world);
        foreach (var enemy in world.Agents)
        {
            if (enemy.Id == target.Id || !Grown.Is(enemy)) continue;
            var feud = Life.FeudOf(world, enemy.Id, target.Id);
            if (enemy.Id != who.Id && feud != "") (item.Rows ??= new()).Add(enemy.Id);
            if (enemy.Id != who.Id && feud == "" && (Brooding.GrudgeOf(world, enemy.Id, target.Id)?.Heat ?? 0) < Brooding.SHOWS) continue;
            var told = 0;
            foreach (var other in world.Agents.OrderBy((other) => Turn(world, plan, other.Id, "row")).ToList())
            {
                if (told >= 2 || other.Id == enemy.Id || other.Id == target.Id || !Grown.Is(other)) continue;
                var memory = other.Memory.FindLast((row) => row.Heard == null && row.Id != null && row.Participants is { Count: >= 3 } people && (row.Slant ?? 0) < 0
                    && (row.Kind is "saw_row" or "insult" or "betrayed_secret" or "saw_breakup" && people.Contains(enemy.Id) && people.Contains(target.Id)
                        || row.Kind == "saw_couple" && people.Contains(target.Id) && people.Exists((id) => id != enemy.Id && Loved(world, enemy.Id, id))));
                if (memory == null) continue;
                var text = memory.Text.StartsWith("Saw ", StringComparison.Ordinal) ? $"I s{memory.Text[1..]}" : memory.Text;
                if (memory.Kind == "saw_couple") text += $". {Life.First(enemy)} took it badly";
                var clue = Clue("quarrel", "motive", 0.62, enemy.Id, enemy.Id, $"memory:{memory.Id}", text, memory.Place ?? "", 0, 0, 0, "");
                (clue.CaseId, clue.Holder) = (item.Id, other.Id);
                Crime.Leave(world, clue);
                told++;
            }
            // Or they have said themselves what they think of them, to somebody who will remember it.
            if (told < 2)
                foreach (var other in world.Agents.OrderBy((other) => Turn(world, plan, other.Id, "word")).ToList())
                {
                    if (other.Id == enemy.Id || other.Id == target.Id || !Grown.Is(other) || state.Clues.Exists((row) => row.CaseId == item.Id && row.Holder == other.Id && row.Points == enemy.Id && row.Shows == "motive")) continue;
                    if (other.Memory.FindLast((row) => row.Heard == enemy.Id && row.About == target.Id && row.Id != null && (row.Slant ?? 0) < -0.1) is not { } heard) continue;
                    var clue = Clue("quarrel", "motive", 0.5, enemy.Id, enemy.Id, $"memory:{heard.Id}", $"{Life.First(enemy)} told me what to think of {Life.First(target)}. There was no love lost", "", 0, 0, 0, "");
                    (clue.CaseId, clue.Holder) = (item.Id, other.Id);
                    Crime.Leave(world, clue);
                    told++;
                    break;
                }
            // The one who got away knows best who has it in for them.
            if (item.Kind == "attempt" && (feud != "" || Brooding.GrudgeOf(world, target.Id, enemy.Id)?.Heat >= Brooding.SHOWS))
            {
                var clue = Clue("quarrel", "motive", 0.55, enemy.Id, enemy.Id, "bond", $"{Life.First(enemy)} and I have been at odds for a long while", "", 0, 0, 0, "");
                (clue.CaseId, clue.Holder) = (item.Id, target.Id);
                Crime.Leave(world, clue);
                told++;
            }
            // What is between two open enemies the whole lane has been told.
            if (told > 0 || feud != "enemies") continue;
            var knows = world.Agents.Where((other) => other.Id != enemy.Id && other.Id != target.Id && Grown.Is(other)).OrderBy((other) => Turn(world, plan, other.Id, "everybody")).FirstOrDefault();
            if (knows == null) continue;
            var known = Clue("quarrel", "motive", 0.5, enemy.Id, enemy.Id, "bond", $"{Life.First(enemy)} and {Life.First(target)} could not stand each other. Everybody knows that", "", 0, 0, 0, "");
            (known.CaseId, known.Holder) = (item.Id, knows.Id);
            Crime.Leave(world, known);
        }
    }

    static bool Loved(World world, string who, string other) => Life.RomanceOf(world, who, other) is "dating" or "partners" or "living" or "ex";
}
