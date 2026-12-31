using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What comes of an ordinary week: an evening alone, a neighbour's good or bad news, a fine day, some money put by.
public static partial class Situations
{
    const double SAVED = 110;

    /// <summary>A neighbour this one gets on with, the same all day.</summary>
    static Agent? Friendly(StoryView v, double warm) => One(v, GrownOf(Neighbours(v)).Where((a) => Warm(v, v.Me, a) >= warm && !BadBlood(v, v.Me, a)));

    /// <summary>What weighs on somebody, as they would put it themselves: the worst of it, if it will last the day.</summary>
    static Moodlet? Weight(StoryView v, Agent a) => a.Life?.Moodlets.Where((mood) => mood.Value <= -6 && mood.Until > Now(v) + 240 && mood.Label.Length > 0 && mood.Id is not ("sting" or "jealous-trait" or "work-day" or "stung-door") && Shown(mood.Id)).OrderBy((mood) => mood.Value).ThenBy((mood) => mood.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>
    /// What a neighbour may notice and put into words. Of a dark story only what the whole lane knows: what somebody did, plans, pays to have forgotten
    /// or has been told in confidence is theirs, and a card that quoted it would give it away.
    /// </summary>
    static bool Shown(string id) => !id.StartsWith("dark:", StringComparison.Ordinal) || id is "dark:shock" or "dark:fear" or "dark:post" or "dark:justice" or "dark:fled" or "dark:parole" or "dark:taken" or "dark:hearing";

    static readonly string[] NEWS = { "promoted", "goal_done", "hired" };

    static string News(StoryView v) => v.What switch { "promoted" => $"{v.O} has moved up at work", "hired" => $"{v.O} has a new job", _ => $"{v.O} has done something they had set their heart on" };

    /// <summary>Whoever is by somebody now, out of doors: the nearest, awake.</summary>
    static Agent? Beside(StoryView v) => Others(v).Where((a) => (a.Story ?? 0) == 0 && SocialModel.PostureOf(a) != "sleep" && a.Action?.Type is not ("shift" or "ride") && Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z) < 9)
        .OrderBy((a) => Math.Abs(a.X - v.Me.X) + Math.Abs(a.Z - v.Me.Z)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();

    static bool Fine(StoryView v) => Sky(v) == "clear" && !Weathers.WeatherOf(v.World).Wet && Seasons.TemperatureOf(v.World) >= 8;

    /// <summary>Nobody grown to spend the evening with at home, and nothing to go to.</summary>
    static bool Quiet(StoryView v)
    {
        var day = Math.Floor(Evening(v) / 1440);
        return !GrownOf(Mates(v)).Any() && v.World.Town?.Events.Any((item) => item.Day == day && item.State is "planned" or "on" && item.End > 17 * 60 && (item.HostId == v.Me.Id || item.Invited?.Contains(v.Me.Id) == true)) != true;
    }

    /// <summary>Free the rest of the day.</summary>
    static bool DayOff(StoryView v, Agent a) => Commute.Schedule(v.World, a) is not { } job || !Town.WorkDay(job.Site.CareerId, Today(v)) || a.Life?.OffDay == Today(v);

    static Situation[] Everyday() => new Situation[]
    {
        new("own_company", "An evening alone", 1.2, (v) => v.Me.Needs.Social < 45 && Quiet(v) && Friendly(v, 12) is { } other ? new(other) : null,
            (v) => $"{v.M} has not had much company lately.",
            (v) => $"There is nothing planned for {EveningWord(v)}.",
            A("ask", (v) => $"Ask {v.O} over", "An evening with company, and none of it to yourself", (v) => 0.25 + Soc(v) * 0.5, (v) => $"{v.M} has asked {v.O} over {EveningWord(v)}").Goes("over").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} asked me over for the evening", v.Me, 0.5, 50);
                Feel(v, v.Other!, v.Me, ("friendship", 5), ("closeness", 4));
                return $"{v.O} enjoyed the evening at {v.M}'s, and has said so";
            }),
            A("green", "Go and sit on the Green", "You may meet somebody, or nobody", (v) => 0.3 + Fun(v) * 0.2, (v) => $"{v.M} is going to sit on the Green for a while").Goes("green").Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", v.Well == true ? "Sat on the Green, and had company" : "Sat on the Green by myself for a while", null, v.Well == true ? 0.4 : 0.1, 42);
                return v.Well == true ? $"{v.M} is glad to have gone out to the Green that day" : $"{v.M} liked the quiet on the Green, though nobody else was about";
            }),
            A("home", "Have a quiet evening at home", "Restful, and no company", (v) => 0.5 - Soc(v) * 0.35, (v) => $"{v.M} is staying at home {EveningWord(v)}").Goes("home").Then(2, 4, (v) =>
            {
                var low = v.Me.Needs.Social < 30;
                Recall(v, v.Me, "story", low ? "Too many evenings by myself" : "A quiet evening at home did me good", null, low ? -0.25 : 0.3, 42);
                return low ? $"{v.M} is lonelier than before" : $"{v.M} felt better for the quiet evening";
            }))
        {
            Still = (v) => v.Me.Needs.Social < 65 && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since, and nobody is asked over" : $"{v.M} has had company since, and the evening is no longer empty",
            Errands = new[]
            {
                D("over", (v) => Round(v, v.Me, $"An evening at {v.M}'s", 45, "chat", v.Me, v.Other!), (v) =>
                {
                    foreach (var one in new[] { v.Me, v.Other! }) Company(one, 22);
                    Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 7));
                    return $"{v.O} spent the evening at {v.M}'s";
                }, (v) => $"The evening at {v.M}'s did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there") with { Anyway = true },
                D("green", (v) => new Going("spot", "To sit on the Green", 35, v.Me) { Act = "stay", Spot = new Spot(25.2, 8.6), Until = Now(v) + 900 }, (v) =>
                {
                    Cheer(v.Me, 8);
                    if (Beside(v) is not { } by) return Went($"{v.M} sat on the Green for a while. Nobody else was about", false);
                    Company(v.Me, 14); Company(by, 6);
                    Both(v, v.Me, by, ("familiarity", 5), ("friendship", 3));
                    return Went($"{v.M} sat on the Green, and {SocialStories.StoryName(v.World, by)} was there too", true);
                }, (v) => $"{v.M} did not get to the Green after all") with { Anyway = true },
                D("home", (v) => new Going("home:" + v.Me.HomeChunkId, "A quiet evening at home", 60, v.Me) { Act = "stay", From = Evening(v), Until = Evening(v) + 260 }, (v) =>
                {
                    v.Me.Needs.Energy = Needs.ClampNeed(v.Me.Needs.Energy + 8);
                    Mood(v, v.Me, "An evening to myself", 4, "content", 14);
                    return $"{v.M} had a quiet evening at home";
                }, (v) => $"{v.M} did not have that quiet evening after all") with { Anyway = true },
            },
        },

        new("good_news", "Good news next door", 2, (v) =>
            {
                foreach (var a in GrownOf(Neighbours(v)).Where((a) => F(v, v.Me, a).Familiarity >= 12 && !BadBlood(v, v.Me, a)).OrderBy((a) => Life.Hash(v.World, v.Me.Id, a.Id + "news", Today(v))))
                    if (a.Memory.LastOrDefault((m) => NEWS.Contains(m.Kind) && m.Id != null && Today(v) - m.Day <= 4) is { } row) return new(a, null, row.Kind, row.Id);
                return null;
            },
            (v) => $"{News(v)}.",
            (v) => $"{v.M} has heard, and could let {v.O} know it.",
            A("tell", (v) => $"Go and congratulate {v.O}", "A short visit, and it costs nothing", (v) => 0.35 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} is going to congratulate {v.O}").Goes("tell").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} came to congratulate me", v.Me, 0.5, 52);
                Feel(v, v.Other!, v.Me, ("friendship", 5));
                return $"{v.O} was pleased that {v.M} came by to congratulate them";
            }),
            A("flowers", "Take them flowers for five marks", "It costs a little, and they will remember it longer", (v) => 0.2 + Fond(v, v.Other) * 0.45, (v) => $"{v.M} has bought flowers for {v.O}").Costs(5).Goes("flowers").When((v) => Purse(v, v.Me) >= 5).Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "gift", $"{v.M} brought me flowers when I had good news", v.Me, 0.65, 58);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("closeness", 4));
                return $"{v.O} was very pleased with the flowers from {v.M}";
            }),
            A("nothing", "Say nothing", "No visit to make. They may not notice", (v) => 0.45 - Soc(v) * 0.25, (v) => $"{v.M} has not said anything to {v.O} about the news").Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"{v.O} had good news, and I said nothing", v.Other, -0.05, 40);
                return $"{v.O} did not notice that {v.M} said nothing";
            }))
        {
            Still = (v) => !BadBlood(v, v.Me, v.Other!),
            Past = (v) => $"{v.M} and {v.O} have fallen out since, and there are no congratulations",
            Errands = new[]
            {
                D("tell", (v) => To(v.Me, v.Other!, $"To congratulate {v.O}", 12, "kind"), (v) =>
                {
                    Mood(v, v.Other!, "People are glad for me", 4, "happy", 20); Company(v.Me, 8);
                    Both(v, v.Me, v.Other!, ("friendship", 4), ("familiarity", 5));
                    return $"{v.M} went to {v.O} with congratulations";
                }, (v) => $"{v.M} did not get to congratulate {v.O}"),
                D("flowers", (v) => To(v.Me, v.Other!, $"Taking {v.O} flowers", 12, "kind", true), (v) =>
                {
                    Mood(v, v.Other!, "Flowers", 6, "happy", 24); Company(v.Me, 8);
                    Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 5));
                    return $"{v.M} gave {v.O} flowers";
                }, (v) => $"{v.M} did not get to {v.O} with the flowers"),
            },
        },

        new("hard_time", "A neighbour having a hard time", 2.5, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => F(v, v.Me, a).Familiarity >= 12 && !BadBlood(v, v.Me, a) && Weight(v, a) != null));
                return other == null ? null : new(other, null, Weight(v, other)!.Label, Weight(v, other)!.Id);
            },
            (v) => $"Something is weighing on {v.O}: \"{v.What}\".",
            (v) => $"{v.M} has noticed that {v.O} is not happy.",
            A("listen", (v) => $"Go and listen to {v.O}", "It may take most of an hour, and it will not be cheerful", (v) => 0.25 + Soc(v) * 0.3 + Fond(v, v.Other) * 0.35, (v) => $"{v.M} is going to see how {v.O} is").Goes("listen").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} listened when I was having a hard time", v.Me, 0.7, 64);
                Feel(v, v.Other!, v.Me, ("trust", 8), ("closeness", 6));
                return $"{v.O} is grateful that {v.M} came and listened";
            }),
            A("food", "Take them something to eat", "It uses up a meal from your kitchen", (v) => 0.25 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} is taking {v.O} something to eat").Goes("food").When((v) => HasFood(v, v.Me)).Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} brought me something to eat when I was having a hard time", v.Me, 0.6, 58);
                Feel(v, v.Other!, v.Me, ("friendship", 6), ("trust", 4));
                return $"{v.O} was glad of the food {v.M} brought";
            }),
            A("space", "Leave them in peace", "They may want that, or they may not", (v) => 0.45 - Fond(v, v.Other) * 0.3, (v) => $"{v.M} is leaving {v.O} in peace").Then(2, 4, (v) =>
            {
                var still = v.Other!.Life?.Moodlets.Any((mood) => mood.Id == v.Ref) == true;
                Recall(v, v.Me, "story", still ? $"{v.O} was having a hard time, and I kept away" : $"{v.O} got over it without my help", v.Other, still ? -0.2 : 0.1, 44);
                return still ? $"{v.O} is still unhappy" : $"{v.O} has got over it without {v.M}'s help";
            }))
        {
            Still = (v) => !BadBlood(v, v.Me, v.Other!) && v.Other!.Life?.Moodlets.Any((mood) => mood.Id == v.Ref) == true,
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since" : $"{v.O} is feeling better, and does not need {v.M}'s help",
            Errands = new[]
            {
                D("listen", (v) => To(v.Me, v.Other!, $"To see how {v.O} is", 35, "confide"), (v) =>
                {
                    Ease(v); Company(v.Other!, 18); Company(v.Me, 8);
                    Both(v, v.Me, v.Other!, ("closeness", 7), ("friendship", 5), ("familiarity", 6));
                    return $"{v.O} told {v.M} all about it";
                }, (v) => $"{v.M} did not get to talk to {v.O}") with { Anyway = true },
                D("food", (v) => To(v.Me, v.Other!, $"Taking {v.O} something to eat", 12, "kind", true), (v) =>
                {
                    if (!TakeFood(v, v.Me)) return Fell($"{v.M} meant to take {v.O} something to eat, but there was no food left at home");
                    Ease(v); Feed(v.Other!, 35); Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 4));
                    return $"{v.M} brought {v.O} something to eat";
                }, (v) => $"{v.M} did not get to {v.O} with the food") with { Anyway = true },
            },
        },

        new("old_neighbour", "A hand for an older neighbour", 1, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Aging.YearsOf(a) >= 70 && Aging.YearsOf(a) >= Aging.YearsOf(v.Me) + 3 && F(v, v.Me, a).Familiarity >= 8 && !BadBlood(v, v.Me, a)));
                return other == null ? null : new(other, null, $"{(Math.Floor(Aging.YearsOf(other))).Written()}");
            },
            (v) => $"{v.O} is {v.What}, and {(Alone(v, v.Other!) ? "lives alone" : $"lives at {HomeName(v, v.Other!)}")}.",
            (v) => $"{v.M} wonders whether {v.O} would like some help, or some company.",
            A("carry", "Carry their shopping home", "Heavy work, and they will be glad of it", (v) => 0.25 + Dil(v) * 0.4, (v) => $"{v.M} is going to carry {v.O}'s shopping").Goes("carry", "home").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} carried my shopping home", v.Me, 0.6, 56);
                Feel(v, v.Other!, v.Me, ("trust", 7), ("friendship", 5));
                return $"{v.O} has told {v.M} what a help that was";
            }),
            A("stories", "Ask them about the old days", "An evening at their house, and some long stories", (v) => 0.2 + Soc(v) * 0.4 + Fun(v) * 0.1, (v) => $"{v.M} is going to spend the evening with {v.O} {EveningWord(v)}").Goes("stories").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} wanted to hear about the old days", v.Me, 0.6, 56);
                Recall(v, v.Me, "story", $"{v.O} told me about the lane as it used to be", v.Other, 0.45, 52);
                return $"{v.M} still thinks about the stories {v.O} told";
            }),
            A("leave", "Let them manage", "They may be proud of managing, or they may be tired", (v) => 0.4 - Fond(v, v.Other) * 0.25, (v) => $"{v.M} is letting {v.O} manage").Then(3, 5, (v) =>
            {
                var tired = v.Other!.Needs.Energy < 45;
                Recall(v, v.Me, "story", tired ? $"{v.O} looked tired, and I had not offered to help" : $"{v.O} manages well without help", v.Other, tired ? -0.2 : 0.1, 42);
                return tired ? $"{v.O} looks tired, and {v.M} feels bad about it" : $"{v.O} is managing well";
            }))
        {
            Still = (v) => !BadBlood(v, v.Me, v.Other!),
            Past = (v) => $"{v.M} and {v.O} have fallen out since",
            Errands = new[]
            {
                // (Fetched from them where they are, and then the two of them go home with it.)
                D("carry", (v) => To(v.Me, v.Other!, $"To carry {v.O}'s shopping", 5, "kind"), (v) => On(v, "home"), (v) => $"{v.M} did not get to help {v.O}"),
                D("home", (v) => new Going("home:" + v.Other!.HomeChunkId, $"Carrying {v.O}'s shopping home", 8, v.Me, v.Other!) { Tone = "kind", Carry = true, Until = Now(v) + 480 }, (v) =>
                {
                    Tire(v.Me, 6); v.Other!.Needs.Energy = Needs.ClampNeed(v.Other.Needs.Energy + 6);
                    Both(v, v.Me, v.Other, ("friendship", 5), ("familiarity", 6));
                    return $"{v.M} carried {v.O}'s shopping home to {HomeName(v, v.Other)}";
                }, (v) => $"{v.M} and {v.O} set out with the shopping, but did not get home with it together"),
                D("stories", (v) => Round(v, v.Other!, $"An evening with {v.O}", 50, "chat", v.Me, v.Other!), (v) =>
                {
                    Company(v.Other!, 24); Company(v.Me, 14); Cheer(v.Me, 5);
                    Both(v, v.Me, v.Other!, ("closeness", 6), ("friendship", 5), ("familiarity", 8));
                    return $"{v.O} told {v.M} about the old days all evening";
                }, (v) => $"The evening with {v.O} did not happen: {Absent(v.Other!.HomeChunkId, v.Other!, v.Me)} was not there"),
            },
        },

        new("savings", "Money put by", 1, (v) =>
            {
                if (Purse(v, v.Me) < SAVED || Arrears(v, v.Me) > 0) return null;
                return new(One(v, GrownOf(Neighbours(v)).Where((a) => Purse(v, a) < 25 && F(v, v.Me, a).Familiarity >= 14 && !BadBlood(v, v.Me, a))));
            },
            (v) => $"There are {Purse(v, v.Me).Written()} marks in the purse at {HomeName(v, v.Me)}, and {(Arrears(v, v.Me) > 0 ? "some rent owing" : "no rent owing")}.",
            (v) => $"{v.M} could spend a little of it, or leave it where it is.",
            A("treat", "Spend fifteen marks on something nice", "It is gone afterwards, and you will enjoy it", (v) => 0.25 + Fun(v) * 0.4, (v) =>
            {
                if (!Pay(v, v.Me, 15)) return Fell($"{v.M} no longer had fifteen marks to spare");
                Cheer(v.Me, 22); Mood(v, v.Me, "Something nice for once", 7, "happy", 30);
                return $"{v.M} spent fifteen marks on something nice";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", "Bought myself something nice, and was glad I did", null, 0.4, 46);
                return $"{v.M} is still glad of those fifteen marks' worth";
            }),
            A("share", (v) => $"Give {v.O} ten marks", "They have less than you. You will not get it back", (v) => 0.1 + Fond(v, v.Other) * 0.5, (v) => $"{v.M} is taking {v.O} ten marks").Goes("share").When((v) => v.Other != null && Purse(v, v.Me) >= 10).Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} gave me ten marks without being asked", v.Me, 0.65, 60);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("trust", 6));
                return $"{v.O} has not forgotten the ten marks from {v.M}";
            }),
            A("keep", "Leave it in the purse", "It will be there when you need it", (v) => 0.3 + Dil(v) * 0.35, (v) => $"{v.M} is leaving the money in the purse").Then(4, 6, (v) =>
            {
                var there = Purse(v, v.Me) >= SAVED * 0.8;
                Recall(v, v.Me, "story", there ? "It is good to have some money put by" : "The money I had put by has gone already", null, there ? 0.25 : -0.15, 42);
                return there ? $"{v.M} is glad to have some money put by" : $"The money {v.M} had put by has been spent already";
            }))
        {
            Still = (v) => Purse(v, v.Me) >= SAVED * 0.7,
            Past = (v) => $"The money has been spent on other things, and there is nothing left over to decide about",
            Errands = new[] { D("share", (v) => To(v.Me, v.Other!, $"Taking {v.O} ten marks", 10), (v) =>
            {
                if (!Hand(v, v.Me, v.Other!, 10, $"From {v.M}")) return Fell($"{v.M} went to give {v.O} ten marks, but no longer had them. No money changed hands");
                Mood(v, v.Other!, "Ten marks I had not expected", 5, "happy", 20);
                Both(v, v.Me, v.Other!, ("friendship", 5), ("familiarity", 4));
                return $"{v.M} gave {v.O} ten marks";
            }, (v) => $"{v.M} did not get to {v.O}, and still has the ten marks") with { Anyway = true } },
        },

        new("host", "Nobody has been round", 0.8, (v) =>
            {
                if (v.World.Town == null || Asked(v) || Now(v) - LastRound(v) < 3 * 1440) return null;
                var friends = GrownOf(Neighbours(v)).Where((a) => Warm(v, v.Me, a) >= 14 && !BadBlood(v, v.Me, a)).OrderByDescending((a) => Warm(v, v.Me, a)).ThenBy((a) => a.Id, StringComparer.Ordinal).ToList();
                return friends.Count < 3 ? null : new(friends[0], friends[1], friends[2].Id);
            },
            (v) => $"{v.M} has had nobody round these last few days, and nobody is expected.",
            (v) => $"{v.O}, {v.T} and {Guest(v)} would probably come, if they were asked.",
            A("supper", "Ask all three to supper tomorrow", "A lively evening. It uses up food, and somebody may not come", (v) => 0.15 + Soc(v) * 0.6, (v) =>
            {
                if (Happenings.HostGathering(v.World, v.Me.Id, "supper", $"Supper at {HomeName(v, v.Me)}", Today(v) + 1, 18 * 60, 20.5 * 60, null, new[] { v.Other!.Id, v.Third!.Id, v.What! }) is not { } supper) return Fell($"{v.M} already has something on tomorrow evening, so there will be no supper");
                // (This supper, and no other of theirs, is what comes back.)
                return new Told($"{v.M} has asked {v.O}, {v.T} and {Guest(v)} to supper tomorrow", Ref: supper.Id);
            }).Then(2, 3, (v) =>
            {
                var item = Happenings.EventById(v.World, v.Ref);
                if (item is not { State: "over" or "on" }) return $"The supper at {v.M}'s came to nothing";
                var came = item.Came.Where((id) => id != v.Me.Id).Select((id) => Who(v, id)).Where((a) => a != null && a.HouseholdId != v.Me.HouseholdId).Select((a) => a!).ToList();
                Recall(v, v.Me, "story", came.Count > 0 ? $"{Journal.And(came.Take(3).Select(Life.First).ToList())} came to my supper" : "I asked people to supper, and nobody came", came.FirstOrDefault(), came.Count > 0 ? 0.5 : -0.35, 54);
                foreach (var guest in came) Feel(v, guest, v.Me, ("friendship", 4), ("familiarity", 4));
                return came.Count > 0 ? $"{Journal.And(came.Take(3).Select((a) => SocialStories.StoryName(v.World, a)).ToList())} came to {v.M}'s supper" : $"Nobody came to {v.M}'s supper";
            }),
            A("tea", (v) => $"Ask only {v.O}", "A quieter evening, and less work", (v) => 0.35 + Dil(v) * 0.1, (v) => $"{v.M} has asked {v.O} round {EveningWord(v)}").Goes("tea").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} had me round for the evening", v.Me, 0.5, 50);
                Wants.Offer(v.World, v.Other!, "talk", v.Me.Id, $"Go and see {v.M}", true);
                return $"{v.O} means to ask {v.M} back";
            }),
            A("not", "Not this week", "You keep your evenings, and nobody comes", (v) => 0.45 - Soc(v) * 0.35, (v) => $"{v.M} is not asking anybody round this week").Then(4, 6, (v) =>
            {
                // (Asked, or come by themselves: either way it is not so any more.)
                if (LastRound(v) >= v.Since || Asked(v))
                {
                    var came = LastRound(v) >= v.Since;
                    Recall(v, v.Me, "story", came ? "Had people round after all" : "Asked people round after all", null, 0.3, 44);
                    return came ? $"{v.M} has had people round after all" : $"{v.M} has asked people round after all";
                }
                Recall(v, v.Me, "story", "Meant to have people round, and have not yet", null, -0.05, 40);
                return $"{v.M} has still not had anybody round";
            }))
        {
            Still = (v) => !Asked(v) && LastRound(v) < v.Since && !BadBlood(v, v.Me, v.Other!) && !BadBlood(v, v.Me, v.Third!) && Who(v, v.What) is { } last && !BadBlood(v, v.Me, last),
            Past = (v) => Asked(v) || LastRound(v) >= v.Since ? $"{v.M} has company already, without having to decide about it" : Who(v, v.What) is not { } last ? $"One of the three {v.M} meant to ask is no longer on the lane" : $"{v.M} has fallen out with {(BadBlood(v, v.Me, v.Other!) ? v.O : BadBlood(v, v.Me, v.Third!) ? v.T : SocialStories.StoryName(v.World, last))} since, and is not asking anybody round",
            Errands = new[] { D("tea", (v) => Round(v, v.Me, $"An evening at {v.M}'s", 45, "chat", v.Me, v.Other!), (v) =>
            {
                foreach (var one in new[] { v.Me, v.Other! }) Company(one, 20);
                Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 6), ("closeness", 4));
                return $"{v.O} came round to {v.M}'s for the evening";
            }, (v) => $"The evening at {v.M}'s did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there") with
            {
                // (Somebody else at the door meanwhile does not put them off.)
                Anyway = true, While = (v) => !BadBlood(v, v.Me, v.Other!), Moot = (v) => $"{v.M} and {v.O} have fallen out since, and there was no such evening",
            } },
        },

        new("fine_day", "A fine day, and nothing to do", 0.8, (v) => Fine(v) && DayOff(v, v.Me) && Friendly(v, 14) is { } other && DayOff(v, other) ? new(other) : null,
            (v) => Commute.Schedule(v.World, v.Me) == null ? $"It is a fine day, and there is nothing {v.M} has to do." : $"It is a fine day, and {v.M} has the day off.",
            (v) => $"{v.O} is free today too.",
            A("walk", (v) => $"Ask {v.O} to meet you at the harbour wall", "It is a long walk, and you will have time to talk there", (v) => 0.25 + Soc(v) * 0.45, (v) => $"{v.M} and {v.O} are going to meet at the harbour wall").Goes("walk").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                foreach (var (one, two) in new[] { (v.Me, v.Other!), (v.Other!, v.Me) }) Recall(v, one, "story", $"Met {Life.First(two)} at the harbour wall, on a fine day", two, 0.5, 50);
                Both(v, v.Me, v.Other!, ("closeness", 5), ("friendship", 4));
                return $"{v.M} and {v.O} would like to do that again";
            }),
            A("sun", "Sit out in the sun", "Restful, and it does you good", (v) => 0.35 + Fun(v) * 0.15, (v) => $"{v.M} is going out to sit in the sun").Goes("sun").Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", "Sat in the sun, and did nothing at all", null, 0.35, 42);
                return $"{v.M} felt better for that day in the sun";
            }),
            A("work", "Get things done at home", "The house will look better. The fine day will be gone", (v) => 0.2 + Dil(v) * 0.4 + Neat(v) * 0.2, (v) => $"{v.M} is staying in to get things done").Goes("tidy").Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", "Got a lot done at home on my day off", null, 0.25, 42);
                return $"{v.M} is glad to have got those things done";
            }))
        {
            Hours = (9, 15.5),
            Waits = 240,
            Still = (v) => Fine(v) && v.World.Clock.Minute < 18 * 60 && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since, and are not spending the day together" : Fine(v) ? $"The day is nearly over, and {v.M} has done nothing in particular with it" : $"The weather has turned, and {v.M} is staying in",
            Errands = new[]
            {
                D("walk", (v) => new Going("spot", "To the harbour wall", 20, v.Me, v.Other!) { Spot = WALL, Until = Now(v) + 480 }, (v) =>
                {
                    foreach (var one in new[] { v.Me, v.Other! }) { Company(one, 16); Cheer(one, 8); Tire(one, 4); }
                    Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 7));
                    return $"{v.M} and {v.O} met at the harbour wall, and talked for a while";
                }, (v) => $"{v.M} and {v.O} did not get to the harbour wall together") with { Moot = (v) => Spoilt(v, $"{v.M} and {v.O} did not meet at the harbour wall") },
                D("sun", (v) => new Going("spot", "To sit in the sun", 40, v.Me) { Act = "stay", Spot = new Spot(25.2, 8.6), Until = Now(v) + 480 }, (v) =>
                {
                    Cheer(v.Me, 14); Mood(v, v.Me, "An hour in the sun", 5, "content", 14);
                    return $"{v.M} sat in the sun on the Green";
                }, (v) => $"{v.M} did not get out into the sun after all") with { Moot = (v) => Spoilt(v, $"{v.M} did not get out into the sun") },
                D("tidy", (v) => new Going("home:" + v.Me.HomeChunkId, "Getting things done at home", 60, v.Me) { Act = "stay", Until = Now(v) + 480 }, (v) =>
                {
                    Life.Untidy(v.World, v.Me.HouseholdId, -30); Tire(v.Me, 6);
                    v.Me.Needs.Purpose = Needs.ClampNeed(v.Me.Needs.Purpose + 14);
                    return $"{v.M} got a lot done at home, and the house looks better";
                }, (v) => $"{v.M} did not get round to it after all") with { Anyway = true },
            },
        },

        new("good_memory", "A good memory", 1, (v) =>
            {
                // (Something good that somebody else was part of, long enough ago to be missed. What a story had them remember is left out: it would be told over again.)
                var row = One(v, v.Me.Memory.Where((m) => m.Id != null && m.Notable && m.About != null && m.Slant >= 0.4 && Today(v) - m.Day is >= 6 and <= 60 && m.Kind is not ("story" or "kind" or "gift" or "helped" or "comforted" or "crush" or "first_kiss" or "flirt" or "together")
                    && Who(v, m.About) is { } with && Grown.Is(with) && with.HouseholdId != v.Me.HouseholdId && !BadBlood(v, v.Me, with)));
                return row == null ? null : new(Who(v, row.About), null, row.Text, row.Id);
            },
            (v) => $"\"{v.What}\". That was {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "some time ago")}, and {v.M} has just thought of it again.",
            (v) => $"{v.O} was part of it.",
            A("remind", (v) => $"Go and remind {v.O} of it", "A short visit. They may remember it differently", (v) => 0.3 + Soc(v) * 0.4, (v) => $"{v.M} is going to remind {v.O} of it").Goes("remind").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                var same = v.Well != false;
                Recall(v, v.Other!, "story", same ? $"{v.M} and I talked about old times" : $"{v.M} remembers things I do not", v.Me, same ? 0.45 : 0.05, 46);
                if (same) Both(v, v.Me, v.Other!, ("closeness", 5), ("friendship", 3));
                return same ? $"{v.O} and {v.M} are closer for having talked about it" : $"{v.O} still does not remember it, and does not mind that {v.M} does";
            }),
            A("write", "Write it down", "An evening at home, and it will not be forgotten", (v) => 0.25 + Dil(v) * 0.3, (v) => $"{v.M} is going to write it down {EveningWord(v)}").Goes("write").Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", $"I wrote down something good about {v.O}", v.Other, 0.4, 50);
                return $"{v.M} has read it over again, and is glad to have written it down";
            }),
            A("keep", "Keep it to yourself", "It costs nothing, and nobody else knows", (v) => 0.45 - Soc(v) * 0.2, (v) =>
            {
                Mood(v, v.Me, "A good memory", 4, "content", 14);
                return $"{v.M} kept it to themselves, and was in a better mood for it";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"Thought of {v.O}, and did not say so", v.Other, 0.1, 40);
                return $"{v.O} does not know that {v.M} was thinking of them";
            }))
        {
            Still = (v) => !BadBlood(v, v.Me, v.Other!),
            Past = (v) => $"{v.M} and {v.O} have fallen out since, and it is not such a good memory now",
            Errands = new[]
            {
                D("remind", (v) => To(v.Me, v.Other!, $"To see {v.O} about old times", 20, "chat"), (v) =>
                {
                    var same = Luck(v, "remembers", 0.75);
                    Company(v.Me, 10); Company(v.Other!, 10);
                    Both(v, v.Me, v.Other!, ("familiarity", 4), ("friendship", same ? 5 : 1));
                    return Went(same ? $"{v.M} and {v.O} talked about it, and both of them laughed" : $"{v.M} reminded {v.O} of it, but {v.O} did not remember", same);
                }, (v) => $"{v.M} did not get to talk to {v.O} about it"),
                D("write", (v) => new Going("home:" + v.Me.HomeChunkId, "Writing something down", 50, v.Me) { Act = "stay", From = Evening(v), Until = Evening(v) + 260 }, (v) =>
                {
                    Learn(v, v.Me, "writing", 4); Mood(v, v.Me, "Wrote it down", 4, "content", 16);
                    return $"{v.M} spent the evening writing it down";
                }, (v) => $"{v.M} did not get round to writing it down") with { Anyway = true },
            },
        },

        new("messy_house", "The house is a mess", 1, (v) => Alone(v, v.Me) && Life.TidyOf(v.World, v.Me.HouseholdId) < 50 ? new(Friendly(v, 24)) : null,
            (v) => $"{HomeName(v, v.Me)} needs tidying, and {v.M} is the only one there to do it.",
            (v) => Neat(v) > 0.5 ? $"It bothers {v.M}." : $"{v.M} can live with it, up to a point.",
            A("clean", "Clean it from top to bottom", "Tiring, and the house will be a pleasure to come home to", (v) => 0.3 + Neat(v) * 0.4 + Dil(v) * 0.15, (v) => $"{v.M} is going to clean the whole house").Goes("clean").Then(2, 4, (v) =>
            {
                var kept = Life.TidyOf(v.World, v.Me.HouseholdId) >= 50;
                Recall(v, v.Me, "story", kept ? "Cleaned the house, and it has stayed clean" : "Cleaned the house, and it is a mess again", null, kept ? 0.35 : -0.15, 44);
                return kept ? $"{HomeName(v, v.Me)} is still tidy" : $"{HomeName(v, v.Me)} is a mess again already";
            }),
            A("help", (v) => $"Ask {v.O} to help", "Half the work, and company. They will see the mess", (v) => 0.2 + Soc(v) * 0.4, (v) => $"{v.O} is coming to help {v.M} clean {EveningWord(v)}").Goes("help").When((v) => v.Other != null).Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Me, "kind", $"{v.O} helped me clean the house", v.Other, 0.6, 54);
                Feel(v, v.Me, v.Other!, ("friendship", 6), ("trust", 5));
                return $"{v.M} is still grateful for {v.O}'s help with the house";
            }),
            A("live", "Live with it", "No work today, and it will not get better by itself", (v) => 0.45 - Neat(v) * 0.35, (v) => $"{v.M} is leaving the house as it is").Then(3, 5, (v) =>
            {
                var worse = Life.TidyOf(v.World, v.Me.HouseholdId) < 40;
                if (worse) Mood(v, v.Me, "The state of the house", -3, "tense", 20);
                Recall(v, v.Me, "story", worse ? "The house has got worse, and I have let it" : "The house got tidied after all", null, worse ? -0.2 : 0.1, 40);
                return worse ? $"{HomeName(v, v.Me)} is in a worse state than before" : $"{HomeName(v, v.Me)} has been tidied after all";
            }))
        {
            Still = (v) => Life.TidyOf(v.World, v.Me.HouseholdId) < 65,
            Past = (v) => $"{HomeName(v, v.Me)} has been tidied already",
            Errands = new[]
            {
                D("clean", (v) => new Going("home:" + v.Me.HomeChunkId, "Cleaning the whole house", 75, v.Me) { Act = "stay", Until = Now(v) + 900 }, (v) =>
                {
                    Life.Untidy(v.World, v.Me.HouseholdId, -50); Tire(v.Me, 12);
                    return $"{v.M} cleaned the house from top to bottom";
                }, (v) => $"{v.M} did not get round to cleaning the house"),
                D("help", (v) => Round(v, v.Me, $"Cleaning at {v.M}'s", 45, "chat", v.Me, v.Other!), (v) =>
                {
                    Life.Untidy(v.World, v.Me.HouseholdId, -45); Tire(v.Me, 6); Tire(v.Other!, 6);
                    foreach (var one in new[] { v.Me, v.Other! }) Company(one, 14);
                    Both(v, v.Me, v.Other!, ("friendship", 5), ("familiarity", 7));
                    return $"{v.M} and {v.O} cleaned the house together";
                }, (v) => $"The cleaning did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
            },
        },

        new("set_heart", "What you have set your heart on", 1, (v) => LifeGoals.Current(v.Me) is { } goal && LifeGoals.TitleOf(v.World, v.Me, goal) is { Length: > 0 } title && Friendly(v, 14) is { } other ? new(other, null, title, goal) : null,
            (v) => $"{v.M} has set their heart on something: \"{v.What}\".",
            (v) => $"It is not done yet.",
            A("advice", (v) => $"Ask {v.O} what they think", "A short visit. You may not like what they say", (v) => 0.3 + Soc(v) * 0.35, (v) => $"{v.M} is going to ask {v.O} for advice").Goes("advice").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Me, "story", v.Well != false ? $"{v.O} told me to keep at it" : $"{v.O} thought I was wasting my time", v.Other, v.Well != false ? 0.45 : -0.2, 50);
                Recall(v, v.Other!, "story", $"{v.M} asked for my advice", v.Me, 0.4, 46);
                return v.Well != false ? $"{v.M} is keeping at it, as {v.O} said" : $"{v.M} is keeping at it, whatever {v.O} says";
            }),
            A("evening", "Give it a whole evening", "Tiring, and you will feel you are getting somewhere", (v) => 0.25 + Dil(v) * 0.45, (v) => $"{v.M} is giving it the whole evening").Goes("evening").Then(3, 5, (v) =>
            {
                var done = LifeGoals.Current(v.Me) != v.Ref;
                Recall(v, v.Me, "story", done ? "I gave it that evening, and it was worth it" : "Gave a whole evening to what I want most", null, 0.35, 46);
                return done ? $"{v.M} is not after that any more, and does not regret the evening" : $"{v.M} is still working toward it";
            }),
            A("rest", "Leave it for now", "A free evening. It will still be there tomorrow", (v) => 0.4 - Dil(v) * 0.25, (v) =>
            {
                Cheer(v.Me, 8);
                return $"{v.M} put it out of mind for the evening";
            }).Then(3, 5, (v) =>
            {
                var same = LifeGoals.Current(v.Me) == v.Ref;
                Recall(v, v.Me, "story", same ? "Let a week go by without doing much about it" : "Wanting something else now", null, -0.05, 40);
                return same ? $"{v.M} still wants the same thing, and is no nearer to it for that evening off" : $"{v.M} wants something else now";
            }))
        {
            Still = (v) => LifeGoals.Current(v.Me) == v.Ref && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since" : $"{v.M} is no longer after that",
            Errands = new[]
            {
                D("advice", (v) => To(v.Me, v.Other!, $"To ask {v.O} for advice", 20, "confide"), (v) =>
                {
                    var kind = Luck(v, "advice", 0.45 + Fond(v, v.Other) * 0.4);
                    if (kind) Mood(v, v.Me, "Told to keep at it", 5, "happy", 20); else Mood(v, v.Me, "Told it was a waste of time", -3, "tense", 14);
                    Both(v, v.Me, v.Other!, ("closeness", 4), ("familiarity", 5)); Company(v.Me, 8);
                    return Went(kind ? $"{v.O} told {v.M} to keep at it" : $"{v.O} told {v.M} that it was a waste of time", kind);
                }, (v) => $"{v.M} did not get to ask {v.O}"),
                D("evening", (v) => new Going("home:" + v.Me.HomeChunkId, "Working toward something", 70, v.Me) { Act = "stay", From = Evening(v), Until = Evening(v) + 260 }, (v) =>
                {
                    Tire(v.Me, 8); v.Me.Needs.Purpose = Needs.ClampNeed(v.Me.Needs.Purpose + 25); Mood(v, v.Me, "Getting somewhere", 5, "content", 18);
                    return $"{v.M} spent the whole evening on it";
                }, (v) => $"{v.M} did not get to it that evening") with { Anyway = true },
            },
        },
    };

    static string Spoilt(StoryView v, string line) => Fine(v) ? $"{line} before the day was over" : $"The weather turned, and {line}";

    /// <summary>Something of the household's is on the calendar: still to come, on, or only just over.</summary>
    static bool Asked(StoryView v) => v.World.Town?.Events.Any((item) => item.HostId != null && item.State != "off" && Who(v, item.HostId)?.HouseholdId == v.Me.HouseholdId) == true;

    /// <summary>When anybody from outside was last at their house, or came to something of theirs: what has been noted, and what stands on the calendar and at the door now.</summary>
    static double LastRound(StoryView v)
    {
        var (home, last) = (v.Me.HouseholdId, v.World.Life?.Story?.Round?.GetValueOrDefault(v.Me.HouseholdId, double.NegativeInfinity) ?? double.NegativeInfinity);
        bool Outside(string id) => Who(v, id) is { } guest && guest.HouseholdId != home;
        foreach (var item in v.World.Town?.Events ?? new())
            if (item.HostId != null && item.State is "on" or "over" && Who(v, item.HostId)?.HouseholdId == home && item.Came.Any(Outside)) last = Math.Max(last, Math.Min(item.EndsAt, Now(v)));
        if (v.World.Visits.Any((visit) => visit.HostHouseholdId == home && Outside(visit.GuestId))) last = Now(v);
        return last;
    }

    static string Guest(StoryView v) => Who(v, v.What) is { } third ? SocialStories.StoryName(v.World, third) : "somebody else";

    /// <summary>What weighs on them weighs less for having been shared.</summary>
    static void Ease(StoryView v)
    {
        if (v.Other!.Life?.Moodlets.FirstOrDefault((mood) => mood.Id == v.Ref) is { } mood) mood.Value = Math.Round(mood.Value / 2);
        Mood(v, v.Other, "Somebody came to see how I was", 5, "content", 20);
    }
}
