using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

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
        new("note", "An unsigned love note", 5, (v) =>
            {
                var other = One(v, Romance(v, "attracted").Where((a) => F(v, a, v.Me).Attraction >= F(v, v.Me, a).Attraction && a.HouseholdId != v.Me.HouseholdId && Life.PartnerOf(v.World, v.Me.Id) == null && Life.PartnerOf(v.World, a.Id) == null));
                // (Nobody says of the one being played that they wrote it.)
                return other == null || Unasked(v with { Other = other }) ? null : new(other);
            },
            (v) => $"Somebody on the lane is attracted to {v.M}, and has written to say so.",
            (v) => $"There was a love note under the door, with no name on it. {v.M} thinks {v.O} may have written it.",
            A("answer", "Leave an answer at the pavilion", "The note asked for that. It takes a day or two, and you may meet there", (v) => 0.2 + Fun(v) * 0.35 + F(v, v.Me, v.Other!).Attraction / 160, (v) => $"{v.M} is taking an answer to the pavilion").Goes("leave").Then(1, 2, (v) => Free(v) ? Off(v, "bench") : $"Things have changed since {v.M} left the answer, and nothing more came of the note"),
            A("ask", (v) => $"Ask {v.O} whether they wrote it", "You will know at once, and it may be awkward", (v) => 0.1 + Soc(v) * 0.45, (v) => $"{v.M} is going to ask {v.O} about the note").Goes("ask").Then(2, 4, (v) =>
            {
                var warm = F(v, v.Other!, v.Me).Attraction >= 30;
                Recall(v, v.Other!, "story", warm ? $"{v.M} asked me to my face, and I was glad" : $"{v.M} asked me to my face, and it was embarrassing", v.Me, warm ? 0.6 : -0.25, 58);
                if (warm && Free(v)) Wants.Offer(v.World, v.Other!, "date", v.Me.Id, $"Ask {v.M} out", true);
                return warm ? $"{v.O} is glad that {v.M} asked about the note" : $"{v.O} is embarrassed that {v.M} asked about the note";
            }),
            A("keep", "Keep it, and say nothing", "Nothing awkward, and it may still grow into something", (v) => 0.45 - Soc(v) * 0.15, (v) =>
            {
                Mood(v, v.Me, "Somebody likes me", 7, "content", 48);
                return $"{v.M} kept the note, and told nobody";
            }).Then(4, 6, (v) =>
            {
                if (!Free(v)) return $"Things have changed since the note came, and {v.M} has put it away";
                Feel(v, v.Me, v.Other!, ("attraction", 6), ("closeness", 5));
                Recall(v, v.Other!, "story", $"{v.M} never said a word about the note, and is kinder than before", v.Me, 0.2, 48);
                Recall(v, v.Me, "story", $"I think {v.O} wrote that note", v.Other, 0.45, 54);
                return $"{v.M} is more and more sure that {v.O} wrote the note, and likes the idea";
            }))
        {
            Still = Free,
            Past = (v) => $"Things have changed, and the note needs no answer now",
            Errands = new[]
            {
                D("leave", (v) => new Going("spot", "To the pavilion, with a reply", 4, v.Me) { Act = "stay", Spot = Happenings.PAVILION, Until = Now(v) + 600 }, (v) => { Mood(v, v.Me, "Answered a love note", 6, "flirty", 24); Feel(v, v.Other!, v.Me, ("attraction", 4)); return $"{v.M} left an answer at the pavilion"; }, (v) => $"{v.M} never got the answer to the pavilion"),
                D("bench", (v) => new Going("spot", "At the pavilion, where the note was", 40, v.Me, v.Other!) { Spot = Happenings.PAVILION, Tone = "confide", From = Evening(v), Until = Evening(v) + 180 }, (v) =>
                {
                    Both(v, v.Me, v.Other!, ("attraction", 12), ("friendship", 8), ("closeness", 10), ("trust", 5));
                    Recall(v, v.Other!, "story", $"{v.M} answered my note", v.Me, 0.7, 66);
                    Recall(v, v.Me, "story", $"It was {v.O} who wrote me that note", v.Other, 0.6, 62);
                    Wants.Offer(v.World, v.Other!, "date", v.Me.Id, $"Ask {v.M} out", true);
                    return $"{v.M} and {v.O} met at the pavilion. It was {v.O} who had written the note";
                }, (v) => "They missed each other at the pavilion"),
                D("ask", (v) => To(v.Me, v.Other!, $"To ask {v.O} about a note", 8, "confide"), (v) =>
                {
                    var warm = F(v, v.Other!, v.Me).Attraction >= 30;
                    Both(v, v.Me, v.Other!, warm ? ("attraction", 8) : ("attraction", -8), ("trust", 4), ("respect", 5));
                    return warm ? $"{v.M} asked {v.O} about the note. {v.O} had written it, and said so" : $"{v.M} asked {v.O} about the note. {v.O} had written it, and was sorry to be asked";
                }, (v) => $"{v.M} never got to ask {v.O} about the note"),
            },
        },

        new("ex", "An ex wants to talk", 5, (v) =>
            {
                var other = One(v, Romance(v, "ex"));
                return other == null ? null : new(other, Life.PartnerOf(v.World, v.Me.Id) is { } with && with != other.Id ? Who(v, with) : null);
            },
            (v) => $"{v.M} and {v.O} used to be a couple.",
            (v) => Say(v.Other, $"\"Could we talk some time?\" asks {v.O}.", ("gruff", $"\"There's something I want to say,\" says {v.O}. \"It won't take long.\""), ("keen", $"\"I'd like to talk about how it ended,\" says {v.O}."), ("shy", $"\"Could we talk? Only if you want to,\" says {v.O}."), ("wag", $"\"Can we talk?\" asks {v.O}. \"No jokes this time.\"")),
            A("meet", "Meet them on the Green", "It may clear the air between you", (v) => 0.3 + Soc(v) * 0.3, (v) => { if (Couple(v, v.Me, v.Third)) Feel(v, v.Third!, v.Me, ("trust", -4)); return $"{v.M} is to meet {v.O} on the Green {EveningWord(v)}"; }).Goes("meet").Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -8), ("friendship", 6), ("trust", 6));
                Recall(v, v.Other!, "kind", $"{v.M} listened to what I had to say", v.Me, 0.5, 60);
                Recall(v, v.Me, "story", $"{v.O} and I are on good terms again", v.Other, 0.45, 56);
                if (Couple(v, v.Me, v.Third)) Recall(v, v.Third!, "story", $"{v.M} went to talk to {v.O}", v.Me, 0.15, 44);
                return $"{v.O} and {v.M} are on better terms since they talked";
            }),
            A("tell", (v) => $"Tell {v.T}, and go together", "Your partner will trust you more, though the talk will be less private", (v) => 0.35 + Dil(v) * 0.25 + Fond(v, v.Third) * 0.2, (v) => { Feel(v, v.Third!, v.Me, ("trust", 12), ("closeness", 6)); return $"{v.M} has told {v.T}, and both of them are to meet {v.O} on the Green {EveningWord(v)}"; }).Goes("three").When((v) => Couple(v, v.Me, v.Third)).Then(2, 4, (v) =>
            {
                if (!Couple(v, v.Me, v.Third)) return $"{v.M} and {v.T} have parted since, and what was said to {v.O} makes no difference to it";
                Recall(v, v.Third!, "kind", $"{v.M} was open with me about {v.O}", v.Me, 0.65, 66);
                Recall(v, v.Other!, "story", $"{v.M} brought {v.T} along, and we talked", v.Me, 0.15, 48);
                return $"{v.T} trusts {v.M} more for having been open about {v.O}";
            }),
            A("no", "Say no", "You keep your evening. They may be hurt", (v) => 0.35 + F(v, v.Me, v.Other!).Resentment / 160, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 4), ("respect", 4));
                Mood(v, v.Me, "Said no, and meant it", 5, "content", 30);
                if (Couple(v, v.Me, v.Third)) Feel(v, v.Third!, v.Me, ("trust", 7), ("closeness", 4));
                return $"{v.M} told {v.O} there was nothing to talk about";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"Said no to {v.O}, and feel fine about it", v.Other, 0.35, 50);
                Recall(v, v.Other!, "story", $"{v.M} did not want to talk, and I have accepted it", v.Me, 0.05, 48);
                Both(v, v.Me, v.Other!, ("attraction", -6), ("resentment", -4));
                return $"{v.O} has accepted that {v.M} does not want to talk";
            }))
        {
            Still = (v) => Tie(v, v.Me, v.Other!) == "ex",
            Past = (v) => $"Things have changed between {v.M} and {v.O} since, and there is no need for that talk",
            Errands = new[]
            {
                D("meet", (v) => new Going("spot", $"On the Green, to talk to {v.O}", 35, v.Me, v.Other!) { Spot = GREEN, Tone = "apology", From = Evening(v), Until = Evening(v) + 180 }, (v) => { Both(v, v.Me, v.Other!, ("resentment", -18), ("familiarity", 2), ("friendship", 4)); return $"{v.M} and {v.O} talked things over on the Green"; }, (v) => $"{v.M} and {v.O} did not get to talk on the Green"),
                D("three", (v) => new Going("spot", $"On the Green, to talk to {v.O}", 35, v.Me, v.Other!, v.Third!) { Spot = GREEN, From = Evening(v), Until = Evening(v) + 180 }, (v) => { Both(v, v.Me, v.Other!, ("resentment", -10)); Both(v, v.Third!, v.Other!, ("familiarity", 12), ("resentment", -4)); return $"{v.M}, {v.T} and {v.O} talked things over on the Green"; }, (v) => $"The three of them did not manage to be on the Green together") with { While = (v) => Couple(v, v.Me, v.Third), Moot = (v) => $"{v.M} and {v.T} have parted, and the talk with {v.O} did not happen" },
            },
        },

        new("jealous", "A jealous partner", 0.5, (v) =>
            {
                if (Life.PartnerOf(v.World, v.Me.Id) is not { } id || Who(v, id) is not { } partner) return null;
                // (Friends who really do talk, and often.)
                var friend = One(v, GrownOf(Neighbours(v)).Where((a) => a.Id != id && !SocialModel.IsKin(v.World, a.Id, v.Me.Id) && LifeStages.RomanceFits(v.World, v.Me, a) && Warm(v, v.Me, a) >= 48 && Talks(v, a) >= 4));
                return friend == null ? null : new(partner, friend);
            },
            (v) => $"{v.M} and {v.T} spend a lot of time together, and {v.O} has noticed.",
            (v) => Say(v.Other, $"\"You're always so cheerful after seeing {v.T},\" says {v.O}.", ("gruff", $"\"You see a lot of {v.T},\" says {v.O}."), ("old", $"\"Should I be worried about {v.T}?\" asks {v.O}."), ("keen", $"\"I'd like to know where I stand,\" says {v.O}."), ("shy", $"\"It's silly. I just feel left out,\" says {v.O}."), ("wag", $"\"Shall we just let {v.T} move in?\" says {v.O}, not quite joking.")),
            A("less", (v) => $"See less of {v.T}", "Your partner will be reassured, and your friend will be hurt", (v) => 0.25 + Fond(v, v.Other) * 0.3 - Fond(v, v.Third) * 0.2, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 8), ("closeness", 8), ("resentment", -8));
                Feel(v, v.Third!, v.Me, ("friendship", -5), ("closeness", -8));
                if (v.Me.Life is { } life) (life.Avoid ??= new())[v.Third!.Id] = Now(v) + 3 * 1440;
                return $"{v.M} has decided to see less of {v.T} for a while";
            }).Then(3, 5, (v) =>
            {
                if (!Couple(v, v.Me, v.Other)) return Parted(v);
                Recall(v, v.Third!, "let_down", $"{v.M} hardly sees me any more", v.Me, -0.4, 54);
                Recall(v, v.Me, "story", $"I miss the company of {v.T}, and feel bad about it", v.Third, -0.2, 48);
                Recall(v, v.Other!, "kind", $"{v.M} understood that I felt left out", v.Me, 0.5, 54);
                return $"{v.O} feels more sure of {v.M} now, and {v.T} feels neglected";
            }),
            A("supper", (v) => $"Ask {v.T} to supper with the two of you", "They may become friends, or not get on at all", (v) => 0.2 + Soc(v) * 0.4, (v) => $"{v.T} is coming to supper {EveningWord(v)}").Goes("supper").Then(2, 4, (v) =>
            {
                if (!Couple(v, v.Me, v.Other)) return Parted(v);
                var took = v.Well ?? F(v, v.Other!, v.Third!).Friendship > F(v, v.Other!, v.Third!).Resentment + 12;
                Feel(v, v.Other!, v.Me, took ? ("trust", 10) : ("trust", -4));
                Recall(v, v.Other!, took ? "kind" : "story", took ? $"{v.M} invited {v.T}, and we got on" : $"Sat through a supper with {v.T}, for {v.M}'s sake", took ? v.Me : v.Third, took ? 0.55 : -0.3, 56);
                return took ? $"{v.O} likes {v.T} now, and is not jealous any more" : $"{v.O} still does not like {v.T} much";
            }),
            A("no", "Say you choose your own friends", "It means a row, and they may respect you for it", (v) => 0.3 + (1 - Soc(v)) * 0.15 + Fond(v, v.Third) * 0.2, (v) => $"{v.M} is going to have it out with {v.O}").Goes("say").Then(2, 4, (v) =>
            {
                if (!Couple(v, v.Me, v.Other)) return Parted(v);
                Feel(v, v.Other!, v.Me, ("respect", 10), ("resentment", -10), ("trust", 6));
                Recall(v, v.Other!, "story", $"{v.M} chooses their own friends, and is right about that", v.Me, 0.25, 52);
                Recall(v, v.Me, "story", $"{v.O} and I had it out, and it is all right again", v.Other, 0.4, 52);
                return $"{v.O} has accepted that {v.M} and {v.T} are friends";
            }))
        {
            Still = (v) => Couple(v, v.Me, v.Other) && !Together(v.Me, v.Third),
            Past = (v) => Couple(v, v.Me, v.Other) ? $"{v.T} lives at {HomeName(v, v.Me)} now, and {v.O} has got used to it" : $"{v.O} and {v.M} are not together any more",
            Errands = new[]
            {
                D("supper", (v) => Round(v, v.Me, $"Supper at {HomeName(v, v.Me)}", 50, "meal", v.Me, v.Other!, v.Third!), (v) =>
                {
                    if (TakeFood(v, v.Me)) foreach (var one in new[] { v.Me, v.Other!, v.Third! }) Feed(one, 25);
                    var took = Luck(v, "supper", 0.65);
                    Both(v, v.Other!, v.Third!, took ? ("friendship", 18) : ("resentment", 8), ("familiarity", 14));
                    return Went(took ? $"{v.T} came to supper at {HomeName(v, v.Me)}. {v.O} and {v.T} got on well" : $"{v.T} came to supper at {HomeName(v, v.Me)}. {v.O} and {v.T} did not get on", took);
                }, (v) => $"The supper did not happen: {Absent(v.Me.HomeChunkId, v.Third!, v.Other!)} was not there"),
                D("say", (v) => To(v.Me, v.Other!, $"A word with {v.O}", 12, "fight"), (v) => { Both(v, v.Me, v.Other!, ("resentment", 8), ("respect", 3)); Reactions.Stage(v.World, "row", v.Me, v.Other!); return $"{v.M} and {v.O} had a row about {v.T}"; }, (v) => $"{v.M} and {v.O} never got to talk about it"),
            },
        },

        new("borrowed_arms", "Exhausted parents", 1.3, (v) =>
            {
                if (Family.InfantsAt(v.World, v.Me.HouseholdId).Any()) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => a.Needs.Energy < 60 && Family.InfantsAt(v.World, a.HouseholdId).Any((one) => !Care.Away(v.World, one)) && F(v, a, v.Me).Friendship >= 24));
                if (other == null) return null;
                var little = Family.InfantsAt(v.World, other.HouseholdId).First((one) => !Care.Away(v.World, one));
                return new(other, null, little.Name.Split(' ')[0], little.Id);
            },
            (v) => $"{v.O} has a little one at home, and has not slept much.",
            (v) => Say(v.Other, $"\"I can't remember when I last slept,\" says {v.O}.", ("gruff", $"\"We're fine,\" says {v.O}, and yawns."), ("keen", $"\"I have a schedule,\" says {v.O}. \"{v.What} doesn't.\""), ("shy", $"\"I'm managing,\" says {v.O}, very quietly."), ("wag", $"\"I've met somebody new,\" says {v.O}. \"Up all night together.\"")),
            A("take", (v) => $"Have {v.What} at yours for a day", "A tiring day for you, and a night's sleep for them", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.3, (v) => $"{v.M} is going to {v.O}'s to fetch {v.What}").Asking().Goes("take").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} took {v.What}, and I slept", v.Me, 0.8, 74);
                Recall(v, v.Me, "story", $"Looked after {v.What} for a day", v.Other, 0.5, 54);
                return $"{v.O} is still grateful to {v.M} for that night's sleep";
            }),
            A("soup", "Leave some soup at their door", "A meal from your larder, and one less for them to cook", (v) => 0.35 + Dil(v) * 0.2, (v) => $"{v.M} is taking a pot of soup to {v.O}'s").Goes("soup").When((v) => HasFood(v, v.Me)).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} left soup at my door when I was worn out", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 6));
                return $"{v.O} has thanked {v.M} for the soup";
            }),
            A("sink", "Do their washing-up", "Most of an hour's work, and they can rest", (v) => 0.2 + Neat(v) * 0.3 + Dil(v) * 0.15, (v) => $"{v.M} has gone across to {v.O}'s, to do the washing-up").Goes("sink").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came and did my washing-up", v.Me, 0.7, 66);
                Feel(v, v.Other!, v.Me, ("closeness", 8), ("trust", 6));
                return $"{v.O} has told people how much {v.M} helped";
            }))
        {
            Still = (v) => Little(v) is { } one && one.HouseholdId == v.Other!.HouseholdId && !Care.Away(v.World, one),
            Past = (v) => $"{v.O} has help with {v.What} already",
            Errands = new[]
            {
                D("take", (v) => new Going("home:" + v.Other!.HomeChunkId, $"Fetching {v.What}", 12, v.Me, v.Other!) { Until = Math.Max(Now(v) + 400, Evening(v) + 200) }, (v) =>
                {
                    if (Little(v) is not { } one || Care.Away(v.World, one)) return Fell($"{v.M} came for {v.What}, but {v.What} was already being looked after elsewhere");
                    (one.StaysWith, one.StaysUntil, one.Crying, one.Low) = (v.Me.Id, Now(v) + 1440, null, null);
                    Tire(v.Me, 10); Cheer(v.Me, 8);
                    Both(v, v.Me, v.Other!, ("friendship", 8), ("trust", 9), ("closeness", 5));
                    Mood(v, v.Other!, "A whole night", 8, "content", 24);
                    return $"{v.M} is looking after {v.What} until tomorrow, so that {v.O} can sleep";
                }, (v) => $"{v.M} and {v.O} did not meet, and {v.What} stayed at home"),
                D("soup", (v) => new Going("door:" + v.Other!.HomeChunkId, $"Soup for {v.O}", 2, v.Me) { Act = "stay", Carry = true, Until = Now(v) + 400 }, (v) => { if (!TakeFood(v, v.Me)) return Fell($"{v.M} meant to take {v.O} some soup, but there was nothing left at home to make it with"); Feed(v.Other!, 30); Feel(v, v.Other!, v.Me, ("friendship", 7), ("trust", 5)); return $"{v.M} left a pot of soup at {v.O}'s door"; }, (v) => $"{v.M} never got to {v.O}'s with the soup"),
                D("sink", (v) => Sink(v, v.Other!.HomeChunkId) is { } sink ? At(sink, $"Washing up at {v.O}'s", 40, v.Me) : null, (v) => { Tire(v.Me, 7); Life.Untidy(v.World, v.Other!.HouseholdId, -40); Feel(v, v.Other, v.Me, ("friendship", 8)); Mood(v, v.Other, "Somebody did the washing-up", 7, "happy", 24); return $"{v.M} did the washing-up at {v.O}'s"; }, (v) => $"{v.M} did not get to {v.O}'s sink"),
            },
        },
    };

    static string Parted(StoryView v) => $"{v.M} and {v.O} have parted since, and it no longer matters how much {v.M} sees of {v.T}";

    static Infant? Little(StoryView v) => v.World.Life?.Family?.Infants.FirstOrDefault((one) => one.Id == v.Ref);
    /// <summary>The school day it is about is not over yet: nobody knows how it went.</summary>
    static bool BeforeTheBell(StoryView v) => Upbringing.SchoolDay(Today(v)) && v.World.Clock.Minute < 14.6 * 60;
    static string After(StoryView v, string answer) { Next(v, answer, 0, 0); return ""; }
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
        new("orchard", "Stolen apples", 1.2, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => Aging.YearsOf(a) is >= 6 and < 15 && Loose(v, a) && Family.Relation(v.World, v.Me.Id, a.Id) is "son" or "daughter" or "grandson" or "granddaughter" or "nephew" or "niece" or "brother" or "sister"));
                var keeper = One(v, GrownOf(Neighbours(v)).Where((a) => Career(v, a) == "orchard"));
                return other == null || keeper == null || Seasons.SeasonIndex(v.World.Clock.Day, Seasons.SeasonDaysOf(v.World)) == 3 ? null : new(other, keeper);
            },
            (v) => $"{v.T} works at the orchard, and says that {v.O} has been taking apples.",
            (v) => $"{v.M} has found five apples in {v.O}'s bed. " + Say(v.Third, $"\"There were six,\" says {v.T}.", ("gruff", $"\"Six,\" says {v.T}. \"I count them.\""), ("old", $"\"It was six,\" says {v.T}. \"At that age I managed ten.\""), ("wag", $"\"Six. And I'd like my ladder back,\" says {v.T}."), ("shy", $"\"I'm not cross,\" says {v.T}. \"It's only that it was six.\"")) + " " + Say(v.Other, $"\"They were on the ground,\" says {v.O}.", ("child", $"\"They fell,\" says {v.O}. \"All of them. On me.\""), ("teen", $"\"It's only apples,\" says {v.O}.")),
            A("march", (v) => $"Take {v.O} to {v.T}, to say sorry", "They will hate it, and learn from it", (v) => 0.3 + Dil(v) * 0.4, (v) => $"{v.M} and {v.O} are going to see {v.T} about the apples").Goes("march").Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "gardening", 10);
                Recall(v, v.Other!, "story", $"{v.M} made me go back, and say sorry to {v.T}", v.Me, 0.45, 60);
                Recall(v, v.Third!, "kind", $"{v.M} brought {v.O} to say sorry for the apples", v.Me, 0.45, 52);
                return $"{v.O} has learned something from saying sorry to {v.T}";
            }),
            A("pay", "Pay for them yourself", "Three marks, and no fuss at home", (v) => 0.4, (v) => $"{v.M} is going to pay {v.T} three marks for the apples").Goes("pay").When((v) => Purse(v, v.Me) >= 3).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} paid for the apples, and did not shout at me", v.Me, 0.55, 60);
                Both(v, v.Me, v.Other!, ("trust", 8), ("closeness", 5));
                Life.Untidy(v.World, v.Me.HouseholdId, -20);
                return $"{v.O} has been tidying up, to make up for the apples";
            }),
            A("laugh", "Laugh about it with them", "Fun for the two of you, and it annoys your neighbour", (v) => 0.05 + Fun(v) * 0.55, (v) =>
            {
                Cheer(v.Me, 14); Cheer(v.Other!, 10);
                Both(v, v.Me, v.Other!, ("friendship", 8), ("closeness", 7));
                Feel(v, v.Third!, v.Me, ("respect", -6), ("resentment", 6));
                return $"{v.M} laughed about the apples with {v.O}, and {v.T} is not amused";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} was on my side about the apples", v.Me, 0.7, 68);
                Recall(v, v.Third!, "story", $"{v.M} thinks stealing my apples is funny", v.Me, -0.3, 48);
                Learn(v, v.Other!, "fitness", 5);
                return $"{v.O} trusts {v.M} with more now, and {v.T} is still annoyed";
            }))
        {
            Still = (v) => Together(v.Me, v.Other) && Career(v, v.Third!) == "orchard",
            Past = (v) => !Together(v.Me, v.Other) ? $"{v.O} does not live with {v.M} any more, and it is not for {v.M} to settle" : $"{v.T} does not work at the orchard any more, and nobody is counting apples",
            Errands = new[]
            {
                D("march", (v) => new Going("person:" + v.Third!.Id, $"To {v.T}, about some apples", 12, v.Me, v.Other!) { Tone = "apology" }, (v) => { Feel(v, v.Other!, v.Me, ("resentment", 4), ("respect", 8)); Both(v, v.Me, v.Third!, ("respect", 7), ("friendship", 4)); Feel(v, v.Third!, v.Other!, ("friendship", 6), ("familiarity", 8)); return $"{v.O} said sorry to {v.T} for the apples, with {v.M} there"; }, (v) => $"{v.M} and {v.O} never got to {v.T} to say sorry"),
                D("pay", (v) => To(v.Me, v.Third!, $"To pay {v.T} for some apples", 10), (v) => { if (!Hand(v, v.Me, v.Third!, 3, "Six apples")) return Fell($"{v.M} went to pay {v.T} for the apples, and did not have three marks"); Both(v, v.Me, v.Third!, ("respect", 5), ("friendship", 3)); return $"{v.M} paid {v.T} three marks for the apples"; }, (v) => $"{v.M} never got to pay {v.T} for the apples"),
            },
        },

        new("report", "Trouble at school", 1.3, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => a.Life?.Youth is { SchoolDays: >= 2, Grade: < 58 }));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} is finding school hard going.",
            (v) => $"There is a note from Petra, the teacher: {v.O} is good company, but does not pay attention in class. " + Say(v.Other, $"\"I meant to show you,\" says {v.O}.", ("child", $"\"It says I'm good company,\" says {v.O}."), ("teen", $"\"Everybody gets those,\" says {v.O}.")),
            A("sit", "Help with the homework", "A dull evening for both of you, and it does help", (v) => 0.3 + Dil(v) * 0.4, (v) => $"{v.M} is going to help {v.O} with homework {EveningWord(v)}").Goes("sums").Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, "logic", 6);
                Recall(v, v.Other!, "kind", $"{v.M} sat with me until it made sense", v.Me, 0.6, 66);
                var up = v.Other!.Life?.Youth?.Grade >= 55;
                return up ? $"{v.O} is doing better at school, thanks to {v.M}'s help" : $"{v.O} understands more now, but is still behind at school";
            }),
            A("window", "Ask what they are thinking about", "It will not help at school, but you will know each other better", (v) => 0.2 + Fun(v) * 0.4, (v) => $"{v.M} is going to ask {v.O} what is more interesting than school").Goes("window").Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, "painting", 16);
                Recall(v, v.Other!, "kind", $"{v.M} asked what I like, and listened", v.Me, 0.75, 72);
                return $"{v.O} has been drawing a lot since that talk with {v.M}. School is going no better";
            }),
            A("stern", "Keep them in to study", "They will not like it, and it may not work", (v) => 0.3 + Neat(v) * 0.2 - Fun(v) * 0.15, (v) =>
            {
                if (v.Other!.Life?.Youth is { } youth) youth.Hard += 1;
                return $"{v.M} has told {v.O} to stay in and study";
            }).Goes("kept").Then(4, 6, (v) =>
            {
                var took = Axis(v.Other!.Traits.Diligence) > 0.42;
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Clamp(youth.Grade + (took ? 16 : 2), 0, 100);
                Feel(v, v.Other, v.Me, ("respect", took ? 12 : 3), ("resentment", took ? -6 : 0));
                Recall(v, v.Other!, "story", took ? $"{v.M} made me study, and it helped" : $"{v.M} made me stay in, and it was no use", v.Me, took ? 0.3 : -0.4, 58);
                return took ? $"{v.O} is doing better at school after studying at home" : $"{v.O} stayed in, but is doing no better at school";
            }))
        {
            Still = (v) => v.Other!.HouseholdId == v.Me.HouseholdId && v.Other.Life?.Youth is { Grade: < 70 },
            Past = (v) => !Together(v.Me, v.Other) ? $"{v.O} does not live with {v.M} any more, and somebody else sees to the homework" : v.Other!.Life?.Youth == null ? $"{v.O} has finished with school" : $"{v.O} has caught up at school without help",
            Errands = new[]
            {
                D("sums", (v) => Round(v, v.Me, $"Homework, {v.M} and {v.O}", 60, "kind", v.Me, v.Other!), (v) =>
                {
                    Tire(v.Me, 6); Cheer(v.Me, -8);
                    if (v.Other!.Life?.Youth is { } youth) { youth.Grade = Math.Min(100, youth.Grade + 18); youth.Helped += 1; youth.Warm += 1; }
                    Learn(v, v.Me, "logic", 3);
                    Both(v, v.Me, v.Other!, ("closeness", 6), ("trust", 5));
                    return $"{v.M} and {v.O} did the homework together";
                }, (v) => $"The homework evening did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("window", (v) => To(v.Me, v.Other!, $"To talk to {v.O} about school", 40, "confide") with { Until = Now(v) + 600 }, (v) => { if (v.Other!.Life?.Youth is { } youth) youth.Warm += 2; Both(v, v.Me, v.Other!, ("closeness", 10), ("friendship", 6)); Cheer(v.Me, 8); return $"{v.M} and {v.O} talked about school, and about what {v.O} would rather be doing"; }, (v) => $"{v.M} and {v.O} never got to talk about it"),
                D("kept", (v) => new Going("home:" + v.Me.HomeChunkId, "Kept in, with the books", 180, v.Other!) { Act = "stay", Until = Now(v) + 600 }, (v) => { Feel(v, v.Other!, v.Me, ("resentment", 8), ("closeness", -4)); Cheer(v.Other!, -15); return $"{v.O} stayed in for three hours to study, and did not like it"; }, (v) => $"{v.O} did not stay in to study"),
            },
        },

        Child(new("dare", "A dare", 1.2, (v) => Playmate(v) is { } other && Loose(v, v.Me) && Loose(v, other) ? new(other) : null,
            (v) => $"{v.O} says that {v.M} would never dare.",
            (v) => $"The dare is to walk along the whole harbour wall. " + Say(v.Other, $"\"I did it last year,\" says {v.O}.", ("teen", $"\"Whatever,\" says {v.O}. \"I'm only saying nobody has.\""), ("child", $"\"I did it with my eyes shut,\" says {v.O}. \"Nearly.\"")),
            A("do", "Do it", "They will be impressed, unless you fall in", (v) => 0.2 + Fun(v) * 0.45, (v) => $"{v.M} and {v.O} are going to the harbour wall").Goes("wall", "walk").Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} dared to walk the harbour wall", v.Me, 0.5, 58);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("trust", 6));
                return $"{v.O} has admitted to {v.M} that they never walked the wall themselves";
            }),
            A("no", (v) => $"Tell {v.O} to go first", "They may back down, and nobody gets wet", (v) => 0.3 + Dil(v) * 0.35, (v) => $"{v.M} said: after you. They are going to the harbour wall").Goes("after").Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} knew I was bluffing, and told nobody", v.Me, 0.4, 54);
                Both(v, v.Me, v.Other!, ("trust", 10), ("friendship", 8));
                return $"{v.O} has admitted to {v.M} that they never walked the wall";
            })))
        with
        {
            Still = (v) => true,
            Hours = (9, 18.5),
            Waits = 300,
            Errands = new[]
            {
                D("wall", (v) => new Going("spot", "To the harbour wall", 5, v.Me, v.Other!) { Spot = WALL, Until = Now(v) + 420 }, (v) => On(v, "walk"), (v) => $"{v.M} and {v.O} did not get to the harbour wall together"),
                D("walk", (v) => new Going("spot", "Along the harbour wall", 2, v.Me) { Act = "stay", Spot = WALL_END, Until = Now(v) + 120 }, (v) =>
                {
                    var saw = GrownOf(Others(v)).Where((a) => Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z) < 14 && SocialModel.PostureOf(a) != "sleep").OrderBy((a) => Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z)).FirstOrDefault();
                    if (saw != null) Recall(v, saw, "story", $"Saw {v.M} up on the harbour wall, and could not look", v.Me, -0.15, 44);
                    Learn(v, v.Me, "fitness", 5); Feel(v, v.Other!, v.Me, ("respect", 12), ("friendship", 6));
                    var fell = Luck(v, "slip", 0.35 - Skills.Level(v.Me, "fitness") * 0.1);
                    if (fell) { if (v.Me.Motives is { } side) side.Hygiene = Needs.ClampNeed(side.Hygiene - 45); Tire(v.Me, 15); return $"{v.M} walked most of the harbour wall, and then fell in{(saw != null ? $". {Life.First(saw)} saw it happen" : "")}"; }
                    Cheer(v.Me, 25);
                    return $"{v.M} walked the whole harbour wall{(saw != null ? $", and {Life.First(saw)} saw it" : "")}";
                }, (v) => $"{v.M} did not walk the harbour wall after all"),
                D("after", (v) => new Going("spot", "To the harbour wall", 15, v.Me, v.Other!) { Spot = WALL, Until = Now(v) + 420 }, (v) => { Feel(v, v.Other!, v.Me, ("respect", 5)); Cheer(v.Me, 10); return $"{v.M} and {v.O} stood at the harbour wall, and neither of them dared to go first"; }, (v) => $"{v.M} and {v.O} did not get to the harbour wall together"),
            },
        },

        Child(new("den", "The best den on the lane", 1.1, (v) => Playmate(v) is { } other && Warm(v, v.Me, other) >= 18 && Loose(v, v.Me) && Loose(v, other) ? new(other) : null,
            (v) => $"{v.M} and {v.O} have found a good place for a den, behind the pavilion.",
            (v) => Say(v.Other, $"\"I make the rules here,\" says {v.O}.", ("child", $"\"I'm the captain,\" says {v.O}. \"You can be the other captain. After me.\""), ("teen", $"\"It's my place,\" says {v.O}. \"You can come if I say so.\"")),
            A("share", "Share the den and let them lead", "You get to play there together", (v) => 0.3 + Soc(v) * 0.4, (v) => $"{v.M} and {v.O} are going to play in the den").Goes("den").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} and I have a den, and nobody is to know", v.Me, 0.7, 66);
                Recall(v, v.Me, "story", $"Playing in the den with {v.O}", v.Other, 0.7, 66);
                return $"{v.O} and {v.M} are both in charge of the den now";
            }),
            A("war", "Say the den is yours", "It means a quarrel, and it may end in a deal", (v) => 0.35 - Soc(v) * 0.15 + Fun(v) * 0.1, (v) => $"{v.M} is going to have it out with {v.O} about the den").Goes("war").Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -12), ("friendship", 8), ("respect", 8));
                Recall(v, v.Other!, "story", $"{v.M} and I fought over the den, and then made a deal", v.Me, 0.45, 58);
                Recall(v, v.Me, "story", $"Made a deal with {v.O} about the den", v.Other, 0.55, 60);
                return $"{v.M} and {v.O} have agreed to take turns with the den";
            })))
        with
        {
            Hours = (9, 18.5),
            Waits = 300,
            Errands = new[]
            {
                D("den", (v) => new Going("spot", "Playing in the den", 60, v.Me, v.Other!) { Spot = DEN, Tone = "joke", Until = Now(v) + 420 }, (v) =>
                {
                    var had = new[] { v.Me, v.Other! }.Count((one) => TakeFood(v, one));
                    foreach (var one in new[] { v.Me, v.Other! }) { Cheer(one, 18); if (had > 0) Feed(one, 12); }
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 7), ("familiarity", 6));
                    return had > 0 ? $"{v.M} and {v.O} played in the den for an hour, with food from home" : $"{v.M} and {v.O} played in the den for an hour";
                }, (v) => $"{v.M} and {v.O} did not get to play in the den"),
                D("war", (v) => To(v.Me, v.Other!, $"To see {v.O} about the den", 12, "fight"), (v) => { Both(v, v.Me, v.Other!, ("resentment", 8), ("respect", 4)); return $"{v.M} and {v.O} quarrelled about whose den it is"; }, (v) => $"{v.M} and {v.O} never got to quarrel about the den"),
            },
        },

        Child(new("answers", "A chance to cheat", 1, (v) => v.Me.Life?.Youth is { SchoolDays: >= 2, Grade: < 70 } && Playmate(v) is { } other && Upbringing.SchoolDay(Today(v) + 1) ? new(other, null, $"{v.Me.Life!.Youth!.SchoolDays.Written()}") : null,
            (v) => $"There is school tomorrow, and {v.M} has not been doing as well as {v.M} lets on.",
            (v) => $"Petra will be asking questions tomorrow, and {v.O} has seen the answers. " + Say(v.Other, $"\"I could tell you,\" says {v.O}.", ("child", $"\"I know them ALL,\" says {v.O}. \"I could say. If somebody asked.\""), ("teen", $"\"Want them or not? I don't care,\" says {v.O}.")),
            A("ask", "Ask for the answers", "A better mark without studying, unless you are caught", (v) => 0.4 - Dil(v) * 0.35, (v) => $"{v.M} is going to ask {v.O} for the answers").Goes("ask").Between(15, 19.5).Then(1, 1, (v) =>
            {
                if (v.Me.Life?.Youth is not { } youth) return $"{v.M} has left school, and has no use for the answers";
                if (youth.SchoolDays <= Marks(v)) { if (BeforeTheBell(v)) return After(v, "ask"); return $"{v.M} was not at school that day, and the answers were no use"; }
                var caught = Luck(v, "order", 0.5);
                youth.Grade = Math.Clamp(youth.Grade + (caught ? -8 : 14), 0, 100);
                Recall(v, v.Me, "story", caught ? "Cheated at school, and got caught" : "Cheated at school, and got away with it", v.Other, caught ? -0.45 : -0.05, 56);
                if (Elder(v) is { } elder && caught) { Recall(v, elder, "story", $"Petra had a word about {v.M}'s answers", v.Me, -0.35, 52); Feel(v, elder, v.Me, ("trust", -6)); }
                return caught ? $"Petra had changed the questions, and caught {v.M} cheating" : $"{v.M} got every question right by cheating, and does not feel proud of it";
            }),
            A("learn", "Go home and study", "Hard work, and you earn your own mark", (v) => 0.25 + Dil(v) * 0.55, (v) => { Feel(v, v.Other!, v.Me, ("respect", 6), ("friendship", -2)); return $"{v.M} said no to {v.O}, and is going home to study"; }).Goes("learn").Between(15, 19.5).Then(1, 1, (v) =>
            {
                if (v.Me.Life?.Youth is not { } youth) return $"{v.M} has left school, but the studying was not wasted";
                if (youth.SchoolDays <= Marks(v)) { if (BeforeTheBell(v)) return After(v, "learn"); return $"{v.M} studied, but was not at school that day"; }
                youth.Grade = Math.Min(100, youth.Grade + 8);
                Mood(v, v.Me, "Earned a good mark", 8, "happy", 24);
                Recall(v, v.Me, "story", "Studied hard, and earned a good mark", null, 0.6, 62);
                Recall(v, v.Other!, "story", $"{v.M} did it without me", v.Me, 0.2, 46);
                return $"{v.M} got most of Petra's questions right, without cheating";
            })))
        with
        {
            Hours = (14.6, 20),
            Waits = 240,
            Errands = new[]
            {
                D("ask", (v) => To(v.Me, v.Other!, $"To ask {v.O} something", 12) with { Until = (Math.Floor(v.Since / 1440) + 1) * 1440 + 8 * 60 }, (v) => { Both(v, v.Me, v.Other!, ("closeness", 6)); Mood(v, v.Me, "Going to cheat tomorrow", -2, "tense", 18); return $"{v.O} told {v.M} the answers"; }, (v) => $"{v.M} never got the answers from {v.O}"),
                D("learn", (v) => new Going("home:" + v.Me.HomeChunkId, "Studying for school", 90, v.Me) { Act = "stay", Until = Now(v) + 420 }, (v) => { Tire(v.Me, 6); Cheer(v.Me, -6); Learn(v, v.Me, "logic", 6); return $"{v.M} studied for an hour and a half"; }, (v) => $"{v.M} did not get round to studying"),
            },
        },
    };
}
