using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

// Between two people, and with children. Everything romantic asks the one gate (LifeStages.RomanceFits, Grown). Asking out, vows
// and partings are not here: they are the social stories' (Social/SocialStories).
public static partial class Situations
{
    /// <summary>The romance between two of them, if there is one and there may be.</summary>
    static string Tie(StoryView v, Agent a, Agent b) => LifeStages.RomanceFits(v.World, a, b) ? Life.RomanceOf(v.World, a.Id, b.Id) : "";

    static IEnumerable<Agent> Romance(StoryView v, params string[] kinds) => Others(v).Where((a) => kinds.Contains(Tie(v, v.Me, a)));
    static bool Free(StoryView v) => Tie(v, v.Me, v.Other!) == "attracted" && Life.PartnerOf(v.World, v.Me.Id) == null && Life.PartnerOf(v.World, v.Other!.Id) == null;

    static readonly Spot GREEN = new(35.2, 17.6);
    static Situation[] Heart() => new Situation[]
    {
        new("note", "A note with no name", 1.3, (v) =>
            {
                var other = One(v, Romance(v, "attracted").Where((a) => F(v, a, v.Me).Attraction >= F(v, v.Me, a).Attraction && a.HouseholdId != v.Me.HouseholdId && Life.PartnerOf(v.World, v.Me.Id) == null && Life.PartnerOf(v.World, a.Id) == null));
                return other == null ? null : new(other);
            },
            (v) => $"Somebody on the lane has a soft spot for {v.M}, and has gone and written it down.",
            (v) => $"It came under the door: four lines, no name, and a full stop so firm it went through the paper. {v.M} thinks it may be {v.O}'s hand.",
            A("answer", "Leave an answer at the pavilion", "It said that was where. Slow, and rather sweet", (v) => 0.2 + Fun(v) * 0.35 + F(v, v.Me, v.Other!).Attraction / 160, (v) => $"{v.M} has gone to the pavilion with four lines of {v.M}'s own").Goes("leave").Then(1, 2, (v) => Free(v) ? On(v, "bench") : $"The answer {v.M} left at the pavilion has gone from under the bench. Things are different now, and nobody has asked who took it"),
            A("ask", (v) => $"Ask {v.O} whether it was them", "It will be over in a minute, one way or the other", (v) => 0.1 + Soc(v) * 0.45, (v) => $"{v.M} has gone to {v.O} with the note in a pocket").Goes("ask").Then(2, 4, (v) =>
            {
                var warm = F(v, v.Other!, v.Me).Attraction >= 30;
                Recall(v, v.Other!, "story", warm ? $"{v.M} asked me to my face, and I said yes" : $"{v.M} asked me to my face, and I have not got over it", v.Me, warm ? 0.6 : -0.25, 58);
                if (warm && Free(v)) Wants.Offer(v.World, v.Other!, "date", v.Me.Id, $"Say it to {v.M} without paper", true);
                return warm ? $"{v.O} has asked for the note back, to correct the second line" : $"{v.O} has changed the way they cross a seven, a day too late";
            }),
            A("keep", "Put it in a book", "Say nothing, and wait. Some things keep", (v) => 0.45 - Soc(v) * 0.15, (v) =>
            {
                Mood(v, v.Me, "Four lines, no name", 7, "content", 48);
                return $"{v.M} put the note in a book, and has read a good deal of the book since";
            }).Then(4, 6, (v) =>
            {
                Feel(v, v.Me, v.Other!, ("attraction", 6), ("closeness", 5));
                Recall(v, v.Other!, "story", $"{v.M} never said a word about the note, and is kinder than before", v.Me, 0.2, 48);
                Recall(v, v.Me, "story", $"I think it was {v.O}", v.Other, 0.45, 54);
                return $"{v.O} asked {v.M}, very casually, whether the post had been reliable lately. {v.M} said it had";
            }))
        {
            Still = Free,
            Past = (v) => $"{v.M} knows who wrote the note, and it does not want an answer now",
            Errands = new[]
            {
                D("leave", (v) => new Going("spot", "To the pavilion, with a reply", 4, v.Me) { Act = "stay", Spot = Happenings.PAVILION, Until = Now(v) + 600 }, (v) => { Mood(v, v.Me, "Four lines, no name", 6, "flirty", 24); Feel(v, v.Other!, v.Me, ("attraction", 4)); return $"{v.M} left an answer under the pavilion bench, and walked away from it twice"; }, (v) => $"{v.M} got as far as the gate with it"),
                D("bench", (v) => new Going("spot", "At the pavilion, where the note was", 40, v.Me, v.Other!) { Spot = Happenings.PAVILION, Tone = "confide", From = Evening(v), Until = Evening(v) + 180 }, (v) =>
                {
                    Both(v, v.Me, v.Other!, ("attraction", 12), ("friendship", 8), ("closeness", 10), ("trust", 5));
                    Recall(v, v.Other!, "story", $"{v.M} answered", v.Me, 0.7, 66);
                    Recall(v, v.Me, "story", $"It was {v.O}, all along", v.Other, 0.6, 62);
                    Wants.Offer(v.World, v.Other!, "date", v.Me.Id, $"Say it to {v.M} without paper", true);
                    return $"{v.O} was at the pavilion bench when {v.M} came by. {v.O} moved up";
                }, (v) => $"One of them was at the pavilion bench, and then the other. {v.M} and {v.O} missed each other by an hour"),
                D("ask", (v) => To(v.Me, v.Other!, $"To ask {v.O} about a note", 8, "confide"), (v) =>
                {
                    var warm = F(v, v.Other!, v.Me).Attraction >= 30;
                    Both(v, v.Me, v.Other!, warm ? ("attraction", 8) : ("attraction", -8), ("trust", 4), ("respect", 5));
                    return Say(v.Other, $"{v.M} asked {v.O} about the note. {v.O} went the colour of a brick, and nodded", ("shy", $"{v.M} asked {v.O} about the note. {v.O} said \"what note\" before {v.M} had got to the word"), ("wag", $"{v.M} asked {v.O} about the note. {v.O} asked whether the spelling was good"), ("keen", $"{v.M} asked {v.O} about the note. {v.O} had been over it four times, and wanted to know which line"), ("gruff", $"{v.M} asked {v.O} about the note. \"Well,\" said {v.O}, \"somebody had to\""), ("old", $"{v.M} asked {v.O} about the note. {v.O} said that at {v.O}'s age one signs nothing"));
                }, (v) => $"{v.M} did not catch {v.O}, and the note is getting soft at the folds"),
            },
        },

        new("ex", "Somebody you used to know by heart", 1.3, (v) =>
            {
                var other = One(v, Romance(v, "ex"));
                return other == null ? null : new(other, Life.PartnerOf(v.World, v.Me.Id) is { } with && with != other.Id ? Who(v, with) : null);
            },
            (v) => $"{v.M} and {v.O} were together once, and it is a short lane.",
            (v) => Say(v.Other, $"{v.O} has asked to talk. Only that.", ("gruff", $"\"There's a thing or two to say,\" {v.O} has written. \"Won't take long.\""), ("keen", $"{v.O} has asked to talk, and has suggested an hour, and what about."), ("shy", $"{v.O} has asked to talk, and then sent word that it does not matter, and then that it does."), ("wag", $"{v.O} has asked to talk. \"No jokes,\" it says, which is how {v.M} knows.")),
            A("meet", "Meet, on the Green", "Some things want finishing", (v) => 0.3 + Soc(v) * 0.3, (v) => { if (v.Third != null) Feel(v, v.Third, v.Me, ("trust", -4)); return $"{v.M} is to meet {v.O} on the Green {EveningWord(v)}"; }).Goes("meet").Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -8), ("friendship", 6), ("trust", 6));
                Recall(v, v.Other!, "kind", $"{v.M} let me say it, at last", v.Me, 0.5, 60);
                Recall(v, v.Me, "story", $"{v.O} and I can stand in the same queue now", v.Other, 0.45, 56);
                if (v.Third != null) Recall(v, v.Third, "story", $"{v.M} went to talk to {v.O}, and came home", v.Me, 0.15, 44);
                return $"{v.O} and {v.M} stood in the same queue and discussed the price of eggs. It has taken them this long";
            }),
            A("tell", (v) => $"Tell {v.T}, and go together", "Nothing hidden. It will be a stranger talk for it", (v) => 0.35 + Dil(v) * 0.25 + Fond(v, v.Third) * 0.2, (v) => { Feel(v, v.Third!, v.Me, ("trust", 12), ("closeness", 6)); return $"{v.M} has told {v.T}, and both of them are to meet {v.O} on the Green {EveningWord(v)}"; }).Goes("three").When((v) => v.Third != null).Then(2, 4, (v) =>
            {
                Recall(v, v.Third!, "kind", $"{v.M} told me about {v.O} before I could wonder", v.Me, 0.65, 66);
                Recall(v, v.Other!, "story", $"{v.M} brought {v.T}. It was better, in the end", v.Me, 0.15, 48);
                return $"{v.T} and {v.O} have discovered a shared opinion of {v.M}'s singing. {v.M} is not sure this was the idea";
            }),
            A("no", "No", "It is a whole answer, and the evening is yours", (v) => 0.35 + F(v, v.Me, v.Other!).Resentment / 160, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 4), ("respect", 4));
                Mood(v, v.Me, "Said no, and meant it", 5, "content", 30);
                if (v.Third != null) Feel(v, v.Third, v.Me, ("trust", 7), ("closeness", 4));
                return $"{v.M} sent {v.O} one word";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"Said no to {v.O}, and slept", v.Other, 0.35, 50);
                Recall(v, v.Other!, "story", $"{v.M} said no, and I did not die of it", v.Me, 0.05, 48);
                Both(v, v.Me, v.Other!, ("attraction", -6), ("resentment", -4));
                return $"{v.O} has stopped asking. {v.M} noticed it on the third day, and not on the first";
            }))
        {
            Still = (v) => Tie(v, v.Me, v.Other!) == "ex",
            Past = (v) => $"{v.M} and {v.O} are not what they were to each other, nor what they were after that",
            Errands = new[]
            {
                D("meet", (v) => new Going("spot", $"On the Green, to talk to {v.O}", 35, v.Me, v.Other!) { Spot = GREEN, Tone = "apology", From = Evening(v), Until = Evening(v) + 180 }, (v) => { Both(v, v.Me, v.Other!, ("resentment", -18), ("familiarity", 2), ("friendship", 4)); return $"{v.M} and {v.O} talked on the Green for a good half hour, a little further apart than people do"; }, (v) => $"{v.M} and {v.O} were to talk on the Green, and did not"),
                D("three", (v) => new Going("spot", $"On the Green, to talk to {v.O}", 35, v.Me, v.Other!, v.Third!) { Spot = GREEN, From = Evening(v), Until = Evening(v) + 180 }, (v) => { Both(v, v.Me, v.Other!, ("resentment", -10)); Both(v, v.Third!, v.Other!, ("familiarity", 12), ("resentment", -4)); return $"{v.M}, {v.T} and {v.O} stood on the Green and talked, and {v.T} did most of it"; }, (v) => $"The three of them did not manage to be on the Green together"),
            },
        },

        new("jealous", "Someone asks you to choose a little", 1.2, (v) =>
            {
                if (Life.PartnerOf(v.World, v.Me.Id) is not { } id || Who(v, id) is not { } partner) return null;
                // (Friends who really do talk, and often.)
                var friend = One(v, GrownOf(Others(v)).Where((a) => a.Id != id && !SocialModel.IsKin(v.World, a.Id, v.Me.Id) && LifeStages.RomanceFits(v.World, v.Me, a) && Warm(v, v.Me, a) >= 48 && Talks(v, a) >= 4));
                return friend == null ? null : new(partner, friend);
            },
            (v) => $"{v.M} and {v.T} talk a good deal, and {v.O} has counted.",
            (v) => Say(v.Other, $"\"It is only that you come home so cheerful,\" says {v.O}, folding something that was folded already.", ("gruff", $"\"You see a lot of {v.T},\" says {v.O}, and goes on reading."), ("old", $"\"I was young once,\" says {v.O}, apropos of nothing."), ("keen", $"{v.O} would like to know where {v.O} stands, and has asked it like that."), ("shy", $"\"It doesn't matter,\" says {v.O}, who had not been asked anything."), ("wag", $"\"Shall I lay a place for {v.T}?\" says {v.O}. It is nearly a joke.")),
            A("less", (v) => $"See less of {v.T}", "One of them eased, and one of them not told why", (v) => 0.25 + Fond(v, v.Other) * 0.3 - Fond(v, v.Third) * 0.2, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 8), ("closeness", 8), ("resentment", -8));
                Feel(v, v.Third!, v.Me, ("friendship", -5), ("closeness", -8));
                if (v.Me.Life is { } life) (life.Avoid ??= new())[v.Third!.Id] = Now(v) + 3 * 1440;
                return $"{v.M} has decided to be busy, for a while, when {v.T} looks in";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Third!, "let_down", $"{v.M} is always busy now", v.Me, -0.4, 54);
                Recall(v, v.Me, "story", $"I miss the company of {v.T}, and have not said so", v.Third, -0.2, 48);
                Recall(v, v.Other!, "kind", $"{v.M} stayed home, and did not make a thing of it", v.Me, 0.5, 54);
                return $"{v.O} said how quiet it was, and then asked {v.M} what {v.T} was doing these days";
            }),
            A("supper", (v) => $"Ask {v.T} to supper with the two of you", "They may like each other. Or it may be a long evening", (v) => 0.2 + Soc(v) * 0.4, (v) => $"{v.T} is coming to supper {EveningWord(v)}. {v.O} has been told").Goes("supper").Then(2, 4, (v) =>
            {
                var took = F(v, v.Other!, v.Third!).Friendship > F(v, v.Other!, v.Third!).Resentment + 12;
                Feel(v, v.Other!, v.Me, took ? ("trust", 10) : ("trust", -4));
                Recall(v, v.Other!, took ? "kind" : "story", took ? $"{v.M} let me in on the joke" : $"Sat through a whole supper of {v.T}, for {v.M}'s sake", took ? v.Me : v.Third, took ? 0.55 : -0.3, 56);
                return took ? $"{v.O} laughed at something, and when {v.M} asked what, {v.O} said it was {v.T}'s, and they would have had to be there" : $"{v.O} says {v.T} is very nice, in the voice kept for weather";
            }),
            A("no", "Say it is not a thing to be asked", "Loud tonight. It clears the air, or most of it", (v) => 0.3 + (1 - Soc(v)) * 0.15 + Fond(v, v.Third) * 0.2, (v) => $"{v.M} has gone to say so to {v.O}").Goes("say").Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 10), ("resentment", -10), ("trust", 6));
                Recall(v, v.Other!, "story", $"{v.M} would not be told who to like, and was right", v.Me, 0.25, 52);
                Recall(v, v.Me, "story", $"{v.O} said sorry about the folding", v.Other, 0.4, 52);
                return $"{v.O} has taken {v.T} a jar of something, by way of saying nothing about it";
            }))
        {
            Still = (v) => Life.PartnerOf(v.World, v.Me.Id) == v.Other!.Id,
            Past = (v) => $"{v.O} and {v.M} are not together now, and it is nobody's business who {v.M} talks to",
            Errands = new[]
            {
                D("supper", (v) => Round(v, v.Me, $"Supper at {HomeName(v, v.Me)}", 50, "meal", v.Me, v.Other!, v.Third!), (v) =>
                {
                    TakeFood(v, v.Me);
                    foreach (var one in new[] { v.Me, v.Other!, v.Third! }) Feed(one, 25);
                    var took = Luck(v, "supper", 0.65);
                    Both(v, v.Other!, v.Third!, took ? ("friendship", 18) : ("resentment", 8), ("familiarity", 14));
                    return took ? $"{v.T} came to supper at {HomeName(v, v.Me)}. By the end {v.O} and {v.T} were telling stories about {v.M}, to {v.M}" : $"{v.T} came to supper at {HomeName(v, v.Me)}. {v.O} was extremely polite";
                }, (v) => $"The supper for three was not. {Absent(v.Me.HomeChunkId, v.Third!, v.Other!)} did not come to it"),
                D("say", (v) => To(v.Me, v.Other!, $"A word with {v.O}", 12, "fight"), (v) => { Both(v, v.Me, v.Other!, ("resentment", 8), ("respect", 3)); Reactions.Stage(v.World, "row", v.Me, v.Other!); return $"{v.M} told {v.O} that friends were not to be rationed. They were both still at it when the tea was cold"; }, (v) => $"{v.M} had it all ready for {v.O}, and the moment went"),
            },
        },

        new("borrowed_arms", "Next door has a baby", 1.3, (v) =>
            {
                if (Family.InfantsAt(v.World, v.Me.HouseholdId).Any()) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => a.Needs.Energy < 60 && Family.InfantsAt(v.World, a.HouseholdId).Any((one) => !Care.Away(v.World, one)) && F(v, a, v.Me).Friendship >= 24));
                if (other == null) return null;
                var little = Family.InfantsAt(v.World, other.HouseholdId).First((one) => !Care.Away(v.World, one));
                return new(other, null, little.Name.Split(' ')[0], little.Id);
            },
            (v) => $"{v.O} has a little one at home, and has not slept much.",
            (v) => Say(v.Other, $"{v.O} answered \"good morning\" with \"thank you\", and could not say what for.", ("gruff", $"\"Fine,\" says {v.O}. \"We're fine.\" There is a boot in {v.O}'s other hand."), ("keen", $"{v.O} has a system. It is on the wall. {v.What} has not read it."), ("shy", $"{v.O} says they are managing, and has said it three times, more quietly each time."), ("wag", $"\"I've met somebody new,\" says {v.O}. \"Up all night together.\"")),
            A("take", (v) => $"Have {v.What} at yours for a day", "Arms ache in places you did not have", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.3, (v) => $"{v.M} has gone round to {v.O}'s to fetch {v.What}").Goes("take").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} took {v.What}, and I slept", v.Me, 0.8, 74);
                Recall(v, v.Me, "story", $"{v.What} knows my nose now", v.Other, 0.5, 54);
                return $"{v.What} reaches for {v.M}'s nose whenever they meet. {v.O} says it is an honour, and rare";
            }),
            A("soup", "Leave soup on the step", "A meal out of your larder. It need not be answered", (v) => 0.35 + Dil(v) * 0.2, (v) => { TakeFood(v, v.Me); return $"{v.M} is carrying a pot across to {v.O}'s with both hands"; }).Goes("soup").When((v) => HasFood(v, v.Me)).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"There was soup on the step, and I knew the pot. It was {v.M}'s", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 6));
                return $"{v.O} has returned the pot to {v.M}, clean, with a drawing in it that {v.What} is said to have done";
            }),
            A("sink", "Go in and do their washing-up", "Not a word about babies. Just the sink", (v) => 0.2 + Neat(v) * 0.3 + Dil(v) * 0.15, (v) => $"{v.M} has gone across to {v.O}'s, and straight to the sink").Goes("sink").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} did the washing-up and asked me nothing", v.Me, 0.7, 66);
                Feel(v, v.Other!, v.Me, ("closeness", 8), ("trust", 6));
                return $"{v.O} has told people about {v.M} and the washing-up, and wept a bit, and blamed {v.What}";
            }))
        {
            Still = (v) => Little(v) is { } one && one.HouseholdId == v.Other!.HouseholdId && !Care.Away(v.World, one),
            Past = (v) => $"{v.O} has help with {v.What} already",
            Errands = new[]
            {
                D("take", (v) => new Going("home:" + v.Other!.HomeChunkId, $"Fetching {v.What}", 12, v.Me, v.Other!) { Until = Math.Max(Now(v) + 400, Evening(v) + 200) }, (v) =>
                {
                    if (Little(v) is not { } one || Care.Away(v.World, one)) return $"{v.M} came for {v.What}, and somebody had been before";
                    (one.StaysWith, one.StaysUntil, one.Crying, one.Low) = (v.Me.Id, Now(v) + 1440, null, null);
                    Tire(v.Me, 10); Cheer(v.Me, 8);
                    Both(v, v.Me, v.Other!, ("friendship", 8), ("trust", 9), ("closeness", 5));
                    Mood(v, v.Other!, "A whole night", 8, "content", 24);
                    return $"{v.M} has {v.What} until tomorrow, with a bag that is bigger than {v.What}";
                }, (v) => $"{v.O} was not in when {v.M} came for {v.What}"),
                D("soup", (v) => new Going("door:" + v.Other!.HomeChunkId, $"Soup for {v.O}", 2, v.Me) { Act = "stay", Carry = true, Until = Now(v) + 400 }, (v) => { Feed(v.Other!, 30); Feel(v, v.Other!, v.Me, ("friendship", 7), ("trust", 5)); return $"{v.M} left a pot of soup on {v.O}'s step, knocked, and went, fast"; }, (v) => $"{v.M} set out with soup for {v.O}, and it was cold, and then it was supper"),
                D("sink", (v) => Sink(v, v.Other!.HomeChunkId) is { } sink ? At(sink, $"Washing up at {v.O}'s", 40, v.Me) : null, (v) => { Tire(v.Me, 7); Life.Untidy(v.World, v.Other!.HouseholdId, -40); Feel(v, v.Other, v.Me, ("friendship", 8)); Mood(v, v.Other, "Somebody did the washing-up", 7, "happy", 24); return $"{v.M} did the washing-up at {v.O}'s, all of it, and some of it had been there since {v.What} had"; }, (v) => $"{v.M} did not get to {v.O}'s sink"),
            },
        },
    };

    static Infant? Little(StoryView v) => v.World.Life?.Family?.Infants.FirstOrDefault((one) => one.Id == v.Ref);
    static double Talks(StoryView v, Agent a) => v.World.Relationships.FirstOrDefault((row) => row.A == a.Id && row.B == v.Me.Id || row.A == v.Me.Id && row.B == a.Id)?.Talks ?? 0;

    // ---- children

    static Agent? Playmate(StoryView v) => One(v, Others(v).Where((a) => !Grown.Is(a) && Aging.YearsOf(a) >= 7 && Math.Abs(Aging.YearsOf(a) - Aging.YearsOf(v.Me)) <= 5));
    static Agent? Elder(StoryView v) => GrownOf(Mates(v)).OrderByDescending((a) => Fond(v, a)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();
    static bool Loose(StoryView v, Agent child) => Upbringing.InClass(v.World, child) == null && !Channels.RunningActivities(child).Any((action) => action.Type == "ride");

    static Situation Child(Situation def) => def with { Young = true };

    /// <summary>Along the harbour wall, and the far end of it.</summary>
    static readonly Spot WALL = new(48.2, 10.4), WALL_END = new(58.4, 10.6);
    /// <summary>Behind the pavilion.</summary>
    static readonly Spot DEN = new(20.6, 12.6);

    static Situation[] Children() => new Situation[]
    {
        new("orchard", "Apples, and whose they were", 1.2, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => Aging.YearsOf(a) is >= 6 and < 15 && Loose(v, a) && Family.Relation(v.World, v.Me.Id, a.Id) is "son" or "daughter" or "grandson" or "granddaughter" or "nephew" or "niece" or "brother" or "sister"));
                var keeper = One(v, GrownOf(Neighbours(v)).Where((a) => Career(v, a) == "orchard"));
                return other == null || keeper == null || Seasons.SeasonIndex(v.World.Clock.Day, Seasons.SeasonDaysOf(v.World)) == 3 ? null : new(other, keeper);
            },
            (v) => $"{v.O} is {Aging.YearsOf(v.Other!):0}, and {v.T} keeps the orchard.",
            (v) => $"There are five apples in {v.O}'s bed. " + Say(v.Third, $"{v.T} has sent word that it was six.", ("gruff", $"\"Six,\" says {v.T}. \"I count them.\""), ("old", $"{v.T} says that it was six, and that at that age {v.T} could manage ten."), ("wag", $"{v.T} would like the ladder back, too, when convenient."), ("shy", $"{v.T} is not cross. {v.T} only thought somebody ought to know, about the apples, that it was six.")) + " " + Say(v.Other, $"{v.O} says they were on the ground.", ("child", $"\"They fell,\" says {v.O}. \"All of them. On me.\""), ("teen", $"{v.O} says it is only apples.")),
            A("march", (v) => $"Take {v.O} to {v.T}, to say sorry", "The longest walk there is. It will be remembered both ways", (v) => 0.3 + Dil(v) * 0.4, (v) => $"{v.M} and {v.O} have set out for {v.T}, with five apples in a cloth").Goes("march").Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "gardening", 10);
                Recall(v, v.Other!, "story", $"{v.M} made me go back, and {v.T} showed me how to pick", v.Me, 0.45, 60);
                Recall(v, v.Third!, "kind", $"{v.M} brought {v.O} back to say it properly", v.Me, 0.45, 52);
                return $"{v.T} has shown {v.O} how to pick an apple so that the tree does not mind. {v.O} says they do not taste the same";
            }),
            A("pay", "Go and pay for them yourself", "Three marks, and a word at home", (v) => 0.4, (v) => $"{v.M} has gone to {v.T} with three marks, for six apples").Goes("pay").When((v) => Purse(v, v.Me) >= 3).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} paid for the apples, and never shouted", v.Me, 0.55, 60);
                Both(v, v.Me, v.Other!, ("trust", 8), ("closeness", 5));
                Life.Untidy(v.World, v.Me.HouseholdId, -20);
                return $"{v.O} has been tidying, unasked, and will not say what it is for. {v.M} thinks it is about three marks' worth";
            }),
            A("laugh", "Ask to be shown how the wall is done", (string)"A great deal of fun, and one neighbour the less amused", (v) => 0.05 + Fun(v) * 0.55, (v) =>
            {
                Cheer(v.Me, 14); Cheer(v.Other!, 10);
                Both(v, v.Me, v.Other!, ("friendship", 8), ("closeness", 7));
                Feel(v, v.Third!, v.Me, ("respect", -6), ("resentment", 6));
                return $"{v.M} asked {v.O} which foot goes first";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} was on my side about the apples", v.Me, 0.7, 68);
                Recall(v, v.Third!, "story", $"{v.M} thinks it is funny", v.Me, -0.3, 48);
                Learn(v, v.Other!, "fitness", 5);
                return $"{v.O} tells {v.M} things now. Some of them {v.M} would rather not have known";
            }))
        {
            Errands = new[]
            {
                D("march", (v) => new Going("person:" + v.Third!.Id, $"To {v.T}, about some apples", 12, v.Me, v.Other!) { Tone = "apology" }, (v) => { Feel(v, v.Other!, v.Me, ("resentment", 4), ("respect", 8)); Both(v, v.Me, v.Third!, ("respect", 7), ("friendship", 4)); Feel(v, v.Third!, v.Other!, ("friendship", 6), ("familiarity", 8)); return Say(v.Other, $"{v.O} said sorry to {v.T}, with {v.M} standing behind", ("child", $"{v.O} said sorry to {v.T}, and that it was only five, and then that it was six"), ("teen", $"{v.O} said sorry to {v.T}, to {v.T}'s boots")); }, (v) => $"{v.M} and {v.O} did not find {v.T}, and {v.O} took this as a judgement in {v.O}'s favour"),
                D("pay", (v) => To(v.Me, v.Third!, $"To pay {v.T} for some apples", 10), (v) => { if (!Hand(v, v.Me, v.Third!, 3, "Six apples")) return $"{v.M} went to pay {v.T} for the apples, and had not the three marks"; Both(v, v.Me, v.Third!, ("respect", 5), ("friendship", 3)); return $"{v.M} paid {v.T} three marks for six apples, one of them already eaten"; }, (v) => $"{v.M} has three marks for {v.T}, and has not found {v.T}"),
            },
        },

        new("report", "A note from the reading room", 1.3, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => a.Life?.Youth is { SchoolDays: >= 2, Grade: < 58 }));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} is finding school hard going.",
            (v) => $"There is a note from Petra. {v.O} is \"a pleasure to have in the room\". {v.O} \"looks out of the window with real attention\". " + Say(v.Other, $"{v.O} had left it in a coat.", ("child", $"\"It's not a bad note,\" says {v.O}. \"It says pleasure.\""), ("teen", $"{v.O} says everybody gets one.")),
            A("sit", "Sit down with them and the sums", "An evening of long division. It works, and nobody enjoys it", (v) => 0.3 + Dil(v) * 0.4, (v) => $"It is to be sums {EveningWord(v)}, {v.M} and {v.O} both").Goes("sums").Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, "logic", 6);
                Recall(v, v.Other!, "kind", $"{v.M} sat with me until it made sense", v.Me, 0.6, 66);
                var up = v.Other!.Life?.Youth?.Grade >= 55;
                return up ? $"Petra has sent another note about {v.O}. It is three words long, and {v.M} has it where people can see it" : $"{v.O} can do the first page of the sums now. There are other pages";
            }),
            A("window", "Ask what is out of the window", "No sums get done. It might be worth knowing", (v) => 0.2 + Fun(v) * 0.4, (v) => $"{v.M} has put the note down, and gone to ask {v.O} about the window").Goes("window").Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, "painting", 16);
                Recall(v, v.Other!, "kind", $"{v.M} asked what I was looking at", v.Me, 0.75, 72);
                return $"{v.O} has drawn every heron on the harbour, with the times. The sums are where they were";
            }),
            A("stern", "No going out until it is better", "It works on some. It will not be popular", (v) => 0.3 + Neat(v) * 0.2 - Fun(v) * 0.15, (v) =>
            {
                if (v.Other!.Life?.Youth is { } youth) youth.Hard += 1;
                return $"{v.M} has put {v.O} in with the books";
            }).Goes("kept").Then(4, 6, (v) =>
            {
                var took = Axis(v.Other!.Traits.Diligence) > 0.42;
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Clamp(youth.Grade + (took ? 16 : 2), 0, 100);
                Feel(v, v.Other, v.Me, ("respect", took ? 12 : 3), ("resentment", took ? -6 : 0));
                Recall(v, v.Other!, "story", took ? $"{v.M} shut me in with the books, and I did it" : $"{v.M} shut me in, and I looked at the wall instead", v.Me, took ? 0.3 : -0.4, 58);
                return took ? $"{v.O} came top in spelling, and handed {v.M} the paper without a word" : $"{v.O} now looks out of the bedroom window with real attention";
            }))
        {
            Still = (v) => v.Other!.HouseholdId == v.Me.HouseholdId && v.Other.Life?.Youth is { Grade: < 70 },
            Past = (v) => $"{v.O} has caught up without anybody's help, and has said so",
            Errands = new[]
            {
                D("sums", (v) => Round(v, v.Me, $"Sums, {v.M} and {v.O}", 60, "kind", v.Me, v.Other!), (v) =>
                {
                    Tire(v.Me, 6); Cheer(v.Me, -8);
                    if (v.Other!.Life?.Youth is { } youth) { youth.Grade = Math.Min(100, youth.Grade + 18); youth.Helped += 1; youth.Warm += 1; }
                    Learn(v, v.Me, "logic", 3);
                    Both(v, v.Me, v.Other!, ("closeness", 6), ("trust", 5));
                    return $"{v.M} and {v.O} did the sums together, and got the first four wrong in the same way";
                }, (v) => $"The sums did not get done. {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was out"),
                D("window", (v) => To(v.Me, v.Other!, $"To ask {v.O} about the window", 40, "confide") with { Until = Now(v) + 600 }, (v) => { if (v.Other!.Life?.Youth is { } youth) youth.Warm += 2; Both(v, v.Me, v.Other!, ("closeness", 10), ("friendship", 6)); Cheer(v.Me, 8); return $"{v.M} asked {v.O} what was out of the window. It took until the tea was cold, and there were herons in it"; }, (v) => $"{v.M} never did ask {v.O} about the window"),
                D("kept", (v) => new Going("home:" + v.Me.HomeChunkId, "Kept in, with the books", 180, v.Other!) { Act = "stay", Until = Now(v) + 600 }, (v) => { Feel(v, v.Other!, v.Me, ("resentment", 8), ("closeness", -4)); Cheer(v.Other!, -15); return $"{v.O} was in all day with the books, and could be heard being in"; }, (v) => $"{v.O} was to be kept in, and was not in"),
            },
        },

        Child(new("dare", "A dare", 1.2, (v) => Playmate(v) is { } other && Loose(v, v.Me) && Loose(v, other) ? new(other) : null,
            (v) => $"{v.O} says that {v.M} would never.",
            (v) => $"It is the harbour wall, from one end to the other. " + Say(v.Other, $"{v.O} did it last year, or says so.", ("teen", $"\"Whatever,\" says {v.O}. \"I'm only saying nobody has.\""), ("child", $"\"I did it with my eyes shut,\" says {v.O}. \"Nearly.\"")),
            A("do", "Do it", "It is a long wall, and it is wet on one side", (v) => 0.2 + Fun(v) * 0.45, (v) => $"{v.M} and {v.O} have gone to look at the wall").Goes("wall", "walk").Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} got up on the harbour wall. I have only looked at it", v.Me, 0.5, 58);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("trust", 6));
                return $"{v.O} has told {v.M}, in strict secrecy, that nobody has ever done the whole wall before. Not even {v.O}";
            }),
            A("no", (v) => $"Tell {v.O} to go first", "It is easy to say \"never\" from down here", (v) => 0.3 + Dil(v) * 0.35, (v) => $"{v.M} said: after you. They have gone to look at the wall").Goes("after").Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} saw through it, and did not tell", v.Me, 0.4, 54);
                Both(v, v.Me, v.Other!, ("trust", 10), ("friendship", 8));
                return $"{v.O} has admitted to {v.M} that it was a different wall, and lower, and that somebody was holding on";
            })))
        with
        {
            Still = (v) => true,
            Hours = (9, 18.5),
            Waits = 300,
            Errands = new[]
            {
                D("wall", (v) => new Going("spot", "To the harbour wall", 5, v.Me, v.Other!) { Spot = WALL, Until = Now(v) + 420 }, (v) => On(v, "walk"), (v) => $"The harbour wall was there. {v.M} and {v.O} were not, both at once"),
                D("walk", (v) => new Going("spot", "Along the harbour wall", 2, v.Me) { Act = "stay", Spot = WALL_END, Until = Now(v) + 120 }, (v) =>
                {
                    var saw = GrownOf(Others(v)).Where((a) => Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z) < 14 && SocialModel.PostureOf(a) != "sleep").OrderBy((a) => Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z)).FirstOrDefault();
                    if (saw != null) Recall(v, saw, "story", $"Saw {v.M} up on the harbour wall, and could not look", v.Me, -0.15, 44);
                    Learn(v, v.Me, "fitness", 5); Feel(v, v.Other!, v.Me, ("respect", 12), ("friendship", 6));
                    var fell = Luck(v, "slip", 0.35 - Skills.Level(v.Me, "fitness") * 0.1);
                    if (fell) { if (v.Me.Motives is { } side) side.Hygiene = Needs.ClampNeed(side.Hygiene - 45); Tire(v.Me, 15); return $"{v.M} did most of the harbour wall, and the last of it by water{(saw != null ? $". {Life.First(saw)} saw" : "")}"; }
                    Cheer(v.Me, 25);
                    return $"{v.M} walked the harbour wall, the whole of it{(saw != null ? $", and {Life.First(saw)} saw" : ", and nobody saw but one")}";
                }, (v) => $"{v.M} got up on the harbour wall, and looked along it, and got down"),
                D("after", (v) => new Going("spot", "To the harbour wall", 15, v.Me, v.Other!) { Spot = WALL, Until = Now(v) + 420 }, (v) => { Feel(v, v.Other!, v.Me, ("respect", 5)); Cheer(v.Me, 10); return $"{v.M} and {v.O} stood at the end of the harbour wall and each said \"after you\" until it was time to go home"; }, (v) => $"{v.M} and {v.O} did not get as far as the wall, and each says it was the other"),
            },
        },

        Child(new("den", "The best den on the lane", 1.1, (v) => Playmate(v) is { } other && Warm(v, v.Me, other) >= 18 && Loose(v, v.Me) && Loose(v, other) ? new(other) : null,
            (v) => $"There is a place behind the pavilion where the hedge is hollow. {v.M} found it first, and {v.O} found it second.",
            (v) => Say(v.Other, $"{v.O} has made a list of rules. {v.M} is on it, at number two.", ("child", $"\"I'm the captain,\" says {v.O}. \"You can be the other captain. After me.\""), ("teen", $"{v.O} says it is not a den, it is a place. {v.M} can come, if {v.M} does not call it a den.")),
            A("share", "Be number two", "It is a good hedge", (v) => 0.3 + Soc(v) * 0.4, (v) => $"{v.M} and {v.O} have gone off somewhere, and have not said where").Goes("den").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} and I have a den, and nobody is to know", v.Me, 0.7, 66);
                Recall(v, v.Me, "story", $"The den, and {v.O}, and the biscuits", v.Other, 0.7, 66);
                return $"{v.O} and {v.M} have changed the rules. There are two number ones";
            }),
            A("war", "Say it was yours", "It was. It may cost you number two", (v) => 0.35 - Soc(v) * 0.15 + Fun(v) * 0.1, (v) => $"{v.M} has gone to tell {v.O} whose hedge it is").Goes("war").Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -12), ("friendship", 8), ("respect", 8));
                Recall(v, v.Other!, "story", $"{v.M} and I had a war about a hedge, and then a treaty", v.Me, 0.45, 58);
                Recall(v, v.Me, "story", $"The treaty of the hedge, with {v.O}", v.Other, 0.55, 60);
                return $"There is a treaty about the hedge. {v.M} has the mornings, and {v.O} the rest, and it is in writing";
            })))
        with
        {
            Hours = (9, 18.5),
            Waits = 300,
            Errands = new[]
            {
                D("den", (v) => new Going("spot", "Somewhere behind the pavilion", 60, v.Me, v.Other!) { Spot = DEN, Tone = "joke", Until = Now(v) + 420 }, (v) =>
                {
                    var had = new[] { v.Me, v.Other! }.Count((one) => TakeFood(v, one));
                    foreach (var one in new[] { v.Me, v.Other! }) { Cheer(one, 18); if (had > 0) Feed(one, 12); }
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 7), ("familiarity", 6));
                    return had > 0 ? $"{v.M} and {v.O} were behind the pavilion for an hour, and there is less in the larder than there was" : $"{v.M} and {v.O} were behind the pavilion for an hour, making rules";
                }, (v) => $"{v.M} waited behind the pavilion, or {v.O} did. They do not agree on it"),
                D("war", (v) => To(v.Me, v.Other!, $"To see {v.O} about a hedge", 12, "fight"), (v) => { Both(v, v.Me, v.Other!, ("resentment", 8), ("respect", 4)); return Say(v.Me, $"{v.M} told {v.O} whose hedge it was, and {v.O} told {v.M}", ("child", $"{v.M} told {v.O} it was {v.M}'s hedge, for ever, no going back"), ("teen", $"{v.M} told {v.O} to have the hedge, then, in a way that meant the opposite")); }, (v) => $"{v.M} could not find {v.O} to be at war with"),
            },
        },

        Child(new("answers", "The page with the answers on", 1, (v) => v.Me.Life?.Youth is { SchoolDays: >= 2, Grade: < 70 } && Playmate(v) is { } other && Upbringing.SchoolDay(Today(v) + 1) ? new(other, null, $"{v.Me.Life!.Youth!.SchoolDays:0}") : null,
            (v) => $"There is school tomorrow, and {v.M} has not been doing as well as {v.M} lets on.",
            (v) => $"Petra asks questions round the room. {v.O} has seen the page they come from. " + Say(v.Other, $"{v.O} would like to be asked.", ("child", $"\"I know them ALL,\" says {v.O}. \"I could say. If somebody asked.\""), ("teen", $"{v.O} says it is nothing to {v.O} either way.")),
            A("ask", "Ask", "Quick, and it may work. It is not exactly stealing", (v) => 0.4 - Dil(v) * 0.35, (v) => $"{v.M} has gone to ask {v.O}").Goes("ask").Then(1, 1, (v) =>
            {
                if (v.Me.Life?.Youth is not { } youth) return $"{v.M} is too old for Petra's questions now, and still knows the answers to them";
                if (youth.SchoolDays <= Marks(v)) return $"{v.M} did not go to school, and has twelve answers left over";
                var caught = Luck(v, "order", 0.5);
                youth.Grade = Math.Clamp(youth.Grade + (caught ? -8 : 14), 0, 100);
                Recall(v, v.Me, "story", caught ? "Petra changed the order" : "Got them all right, and none of them mine", v.Other, caught ? -0.45 : -0.05, 56);
                if (Elder(v) is { } elder && caught) { Recall(v, elder, "story", $"Petra had a word about {v.M}'s answers", v.Me, -0.35, 52); Feel(v, elder, v.Me, ("trust", -6)); }
                return caught ? $"Petra had changed the order of the questions. {v.M} answered every one of them perfectly, one place along" : $"{v.M} got every question right, was held up as an example, and did not know where to look";
            }),
            A("learn", "Go home and learn it", "Hours of it, and it stays learned", (v) => 0.25 + Dil(v) * 0.55, (v) => { Feel(v, v.Other!, v.Me, ("respect", 6), ("friendship", -2)); return $"{v.M} said no to {v.O}, and has gone to look for the book"; }).Goes("learn").Then(1, 1, (v) =>
            {
                if (v.Me.Life?.Youth is not { } youth) return $"{v.M} is too old for Petra's questions now. It was a good book";
                if (youth.SchoolDays <= Marks(v)) return $"{v.M} learned it all, and was not at school to be asked";
                youth.Grade = Math.Min(100, youth.Grade + 8);
                Mood(v, v.Me, "Most of them, and all mine", 8, "happy", 24);
                Recall(v, v.Me, "story", "Most of them right, and all mine", null, 0.6, 62);
                Recall(v, v.Other!, "story", $"{v.M} did it without me", v.Me, 0.2, 46);
                return $"{v.M} got most of Petra's questions right, and argued about one, and was right about that as well";
            })))
        with
        {
            Hours = (14.6, 20),
            Waits = 240,
            Errands = new[]
            {
                D("ask", (v) => To(v.Me, v.Other!, $"To ask {v.O} something", 12), (v) => { Both(v, v.Me, v.Other!, ("closeness", 6)); Mood(v, v.Me, "Knows all the answers", -2, "tense", 18); return $"{v.O} told {v.M} the answers, in order, twice"; }, (v) => $"{v.M} did not find {v.O}, and will have to go to school with what {v.M} knows"),
                D("learn", (v) => new Going("home:" + v.Me.HomeChunkId, "Learning it", 90, v.Me) { Act = "stay", Until = Now(v) + 420 }, (v) => { Tire(v.Me, 6); Cheer(v.Me, -6); Learn(v, v.Me, "logic", 6); return $"{v.M} sat up with the book until the end of the chapter, which was not the end of the evening"; }, (v) => $"{v.M} meant to learn it, and the book was in one place and {v.M} in another"),
            },
        },
    };
}
