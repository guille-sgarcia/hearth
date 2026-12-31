using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

// Between two people: small things that fit somebody living on their own as well as a full house.
public static partial class Situations
{
    /// <summary>The birthday they will keep in the next few days: the age, and the day.</summary>
    static (double Years, double Day)? Turns(StoryView v, Agent a) =>
        Lifespan.NextBirthday(v.World, Aging.YearsOf(a)) is { Days: < 4 } next && Math.Floor((Now(v) + next.Days * 1440) / 1440) is var day && day - Today(v) is >= 1 and <= 3 ? (next.Years, day) : null;
    static double BirthDay(StoryView v) => double.TryParse(v.Ref, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var day) ? day : Today(v);
    /// <summary>It is their birthday, all day long, whatever hour they turn it at; or it has been. (Somebody who has stopped growing older has none.)</summary>
    static bool Older(StoryView v)
    {
        if (!double.TryParse(v.What, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var years) || Aging.YearsOf(v.Other!) >= years) return true;
        return Lifespan.NextBirthday(v.World, Aging.YearsOf(v.Other!)) is { } next && next.Years == years && Math.Floor((Now(v) + next.Days * 1440) / 1440) <= Today(v);
    }
    /// <summary>What was paid for the present, back from the shop: it was nobody's fault that it was not given.</summary>
    static string Returned(StoryView v, string why) { Sold(v, v.Me, 8); return $"{why}. {v.M} took the present back to the shop for eight marks"; }
    /// <summary>Taken to them on the day, or on one of the two after it.</summary>
    static Going OnTheDay(StoryView v, string label) => To(v.Me, v.Other!, label, 12, "kind", true) with { From = BirthDay(v) * 1440 + 10 * 60, Until = (BirthDay(v) + 2) * 1440 + 20 * 60 };

    static string Soured(StoryView v) => $"{v.M} and {v.O} have fallen out since, and nothing more came of it";

    static Situation[] Neighbourly() => new Situation[]
    {
        new("kindness", "A favour to return", 1.4, (v) =>
            {
                // (What was done for them, and not what they did: that is remembered too, but not as warmly.)
                var row = One(v, v.Me.Memory.Where((m) => m.Id != null && m.About != null && Today(v) - m.Day is >= 1 and <= 21 && (m.Kind is "gift" or "comforted" or "helped" && m.Slant >= 0.3 || m.Kind == "kind" && m.Slant >= 0.5)
                    && Who(v, m.About) is { } by && by.HouseholdId != v.Me.HouseholdId && !BadBlood(v, v.Me, by)));
                return row == null ? null : new(Who(v, row.About), null, row.Text, row.Id);
            },
            (v) => $"\"{v.What}\", remembers {v.M}. That was {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "a while back")}.",
            (v) => $"{v.M} would like {v.O} to know that it meant something.",
            A("thank", (v) => $"Go and thank {v.O}", "A short visit, and it costs nothing", (v) => 0.35 + Soc(v) * 0.35, (v) => $"{v.M} is going to thank {v.O}").Goes("thank").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came to thank me", v.Me, 0.5, 52);
                Feel(v, v.Other!, v.Me, ("respect", 6));
                return $"{v.O} is still pleased that {v.M} came to say thank you";
            }),
            A("dish", (v) => $"Take {v.O} something to eat", "It uses up a meal from your kitchen", (v) => 0.25 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.25, (v) => $"{v.M} is taking {v.O} something to eat, as a thank you").Goes("dish").When((v) => HasFood(v, v.Me)).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} brought me something to eat, as a thank you", v.Me, 0.6, 56);
                Feel(v, v.Other!, v.Me, ("friendship", 6), ("trust", 5));
                return $"{v.O} liked what {v.M} brought, and thinks well of them for it";
            }),
            A("leave", "Say nothing", "No visit to make. They may think you did not notice", (v) => 0.4 - Soc(v) * 0.2, (v) => $"{v.M} decided to say nothing about it to {v.O}").Then(3, 5, (v) =>
            {
                var minds = Axis(v.Other!.Traits.Sociability) > 0.6;
                if (minds) Feel(v, v.Other, v.Me, ("friendship", -4));
                Recall(v, minds ? v.Other : v.Me, "story", minds ? $"{v.M} never said thank you" : $"I never thanked {v.O}", minds ? v.Me : v.Other, minds ? -0.25 : -0.1, 42);
                return minds ? $"{v.O} is a little hurt that {v.M} never said thank you" : $"{v.O} did not expect any thanks, and thinks no less of {v.M}";
            }))
        {
            Still = (v) => !BadBlood(v, v.Me, v.Other!),
            Past = (v) => $"{v.M} and {v.O} have fallen out since, and nobody is thanking anybody",
            Errands = new[]
            {
                D("thank", (v) => To(v.Me, v.Other!, $"To thank {v.O}", 12, "kind"), (v) =>
                {
                    Both(v, v.Me, v.Other!, ("friendship", 5), ("familiarity", 5)); Company(v.Me, 8); Company(v.Other!, 8);
                    return $"{v.M} went to {v.O} and said thank you";
                }, (v) => $"{v.M} did not get to thank {v.O}"),
                D("dish", (v) => To(v.Me, v.Other!, $"Taking {v.O} something to eat", 12, "kind", true), (v) =>
                {
                    if (!TakeFood(v, v.Me)) return Fell($"{v.M} meant to take {v.O} something to eat, but there was no food left at home");
                    Feed(v.Other!, 30); Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 5));
                    return $"{v.M} brought {v.O} something to eat, and said thank you";
                }, (v) => $"{v.M} did not get to {v.O} with the food"),
            },
        },

        new("birthday", "A birthday coming", 2, (v) =>
            {
                var other = One(v, Neighbours(v).Where((a) => F(v, v.Me, a).Familiarity >= 14 && !BadBlood(v, a, v.Me) && Turns(v, a) != null));
                return other == null ? null : new(other, null, $"{Turns(v, other)!.Value.Years:0}", $"{Turns(v, other)!.Value.Day:0}");
            },
            (v) => $"{v.O} turns {v.What} {((BirthDay(v) - Today(v)) switch { <= 0 => "today", 1 => "tomorrow", var n => $"in {Tens(n)} days" })}.",
            (v) => $"{v.M} knows {v.O} well enough to do something for it, and has not decided what.",
            A("gift", "Buy a present for eight marks", "You pay today, and take it to them on the day", (v) => 0.25 + Soc(v) * 0.2 + Fond(v, v.Other) * 0.4, (v) => Pay(v, v.Me, 8) ? $"{v.M} has bought {v.O} a birthday present" : Fell($"{v.M} no longer had eight marks for a present")).Goes("gift").When((v) => Purse(v, v.Me) >= 8).Then(4, 6, (v) =>
            {
                Recall(v, v.Other!, "gift", $"{v.M} gave me a birthday present", v.Me, 0.65, 60);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("closeness", 5));
                return $"{v.O} was very pleased with the present from {v.M}";
            }),
            A("cake", "Bake them a cake", "It costs no money, but uses up a meal from your kitchen", (v) => 0.25 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.25, (v) => $"{v.M} is going to bake {v.O} a birthday cake").Goes("cake").When((v) => HasFood(v, v.Me)).Then(4, 6, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} baked me a cake for my birthday", v.Me, 0.65, 60);
                Feel(v, v.Other!, v.Me, ("friendship", 6), ("trust", 5));
                return $"{v.O} is grateful to {v.M} for the cake";
            }),
            A("pass", "Do nothing about it", "It costs nothing. They may notice", (v) => 0.4 - Fond(v, v.Other) * 0.35, (v) => $"{v.M} is not going to do anything for {v.O}'s birthday").Then(5, 7, (v) =>
            {
                var minds = Fond(v, v.Other) > 0.45;
                Recall(v, v.Me, "story", $"I did nothing for {v.O}'s birthday", v.Other, minds ? -0.25 : -0.05, 42);
                if (minds) Feel(v, v.Other!, v.Me, ("friendship", -4));
                return minds ? $"{v.O} noticed that {v.M} did nothing for the birthday, and is a little hurt" : $"{v.O} did not expect anything from {v.M}, and does not mind";
            }))
        {
            Past = (v) => $"{v.O}'s birthday is over, and {v.M} had not decided what to do for it",
            Still = (v) => v.Ref == null || Today(v) <= BirthDay(v) + 2,
            Errands = new[]
            {
                D("gift", (v) => OnTheDay(v, $"Taking {v.O} a birthday present"), (v) =>
                {
                    if (!Older(v)) return Fell(Returned(v, $"{v.M} came with the present, but {v.O} has not turned {v.What} after all"));
                    Mood(v, v.Other!, "A birthday present", 7, "happy", 24);
                    Both(v, v.Me, v.Other!, ("friendship", 7), ("familiarity", 5)); Company(v.Me, 8);
                    return $"{v.M} gave {v.O} a birthday present";
                }, (v) => Returned(v, $"{v.M} did not get to {v.O} with the birthday present")),
                D("cake", (v) => OnTheDay(v, $"Taking {v.O} a birthday cake"), (v) =>
                {
                    if (!Older(v)) return Fell($"{v.M} came by, but {v.O} has not turned {v.What} after all");
                    if (!TakeFood(v, v.Me)) return Fell($"{v.M} meant to bake {v.O} a cake, but there was no food left at home. {v.M} came with good wishes only");
                    Feed(v.Other!, 25); Learn(v, v.Me, "cooking", 5); Mood(v, v.Other!, "A birthday cake", 6, "happy", 24);
                    Both(v, v.Me, v.Other!, ("friendship", 7), ("familiarity", 5)); Company(v.Me, 8);
                    return $"{v.M} brought {v.O} a birthday cake";
                }, (v) => $"{v.M} did not get to {v.O} with a cake"),
            },
        },

        new("lost_touch", "Lost touch", 3, (v) =>
            {
                var row = One(v, v.Me.Memory.Where((m) => m.Kind == "drifted" && m.Id != null && Today(v) - m.Day is >= 1 and <= 40 && Who(v, m.About) is { } old && old.HouseholdId != v.Me.HouseholdId && !BadBlood(v, v.Me, old)));
                return row == null ? null : new(Who(v, row.About), null, null, row.Id);
            },
            (v) => $"{v.M} and {v.O} used to see more of each other. They have drifted apart.",
            (v) => Say(v.Me, $"{v.M} misses {v.O}, and wonders whether to do something about it.", ("gruff", $"\"It's been too long,\" says {v.M}, thinking of {v.O}."), ("old", $"\"One should not let friends go,\" says {v.M}, thinking of {v.O}."), ("shy", $"\"Perhaps {v.O} would not want me to call,\" thinks {v.M}."), ("wag", $"\"I could call on {v.O},\" says {v.M}. \"I still have a face they might remember.\"")),
            A("call", (v) => $"Call on {v.O}", "An evening at their house, and you may be friends again", (v) => 0.3 + Soc(v) * 0.4 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} is going to call on {v.O} {EveningWord(v)}").Goes("call").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Recall(v, v.Other!, "kind", $"{v.M} came to see me after all that time", v.Me, 0.6, 60);
                Wants.Offer(v.World, v.Other!, "talk", v.Me.Id, $"Go and see {v.M}", true);
                Both(v, v.Me, v.Other!, ("friendship", 6), ("trust", 5));
                return $"{v.O} is glad to be in touch with {v.M} again, and means to call in return";
            }),
            A("letter", "Write them a letter", "You can choose your words. They may not answer", (v) => 0.3 + Dil(v) * 0.25 - Soc(v) * 0.1, (v) => $"{v.M} has written to {v.O}, and is taking the letter over").Goes("letter").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                var glad = Luck(v, "letter", 0.5 + Skills.Level(v.Me, "writing") * 0.1 + Fond(v, v.Other) * 0.2);
                if (glad) Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 6));
                Recall(v, v.Me, "story", glad ? $"{v.O} answered my letter" : $"{v.O} never answered my letter", v.Other, glad ? 0.5 : -0.3, 50);
                return glad ? $"{v.O} has answered {v.M}'s letter, and it was a long answer" : $"{v.O} has not answered {v.M}'s letter";
            }),
            A("let", "Let it be", "No risk of being turned away, and no friend back either", (v) => 0.4 - Fond(v, v.Other) * 0.3, (v) => $"{v.M} decided to leave things with {v.O} as they are").Then(3, 5, (v) =>
            {
                var near = Warm(v, v.Me, v.Other!) >= 35;
                Recall(v, v.Me, "story", near ? $"{v.O} and I found our way back without trying" : $"I let {v.O} go", v.Other, near ? 0.3 : -0.25, 44);
                return near ? $"{v.M} and {v.O} are on good terms again, without either of them planning it" : $"{v.M} and {v.O} still see little of each other";
            }))
        {
            Still = (v) => Apart(v) && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since, and there is no calling on them now" : $"{v.M} and {v.O} are friends again already",
            Errands = new[]
            {
                D("call", (v) => Round(v, v.Other!, $"Calling on {v.O}", 45, "confide", v.Me, v.Other!), (v) =>
                {
                    Company(v.Me, 20); Company(v.Other!, 20);
                    Both(v, v.Me, v.Other!, ("friendship", 10), ("closeness", 8), ("familiarity", 8));
                    return $"{v.M} spent the evening at {v.O}'s, and they talked about old times";
                }, (v) => $"{v.M} and {v.O} did not meet that evening after all"),
                D("letter", (v) => To(v.Me, v.Other!, $"Taking {v.O} a letter", 6), (v) => { Learn(v, v.Me, "writing", 3); return $"{v.M} gave {v.O} the letter"; }, (v) => $"{v.M} never got to {v.O} with the letter"),
            },
        },

        new("learn", "Something to learn", 0.6, (v) =>
            {
                foreach (var skill in Skills.IDS.OrderBy((id) => Life.Hash(v.World, v.Me.Id, "learn" + id, Today(v))))
                    if (One(v, GrownOf(Neighbours(v)).Where((a) => Skills.Level(a, skill) >= 2 && Skills.Level(a, skill) >= Skills.Level(v.Me, skill) + 2 && F(v, a, v.Me).Familiarity >= 18 && !BadBlood(v, a, v.Me))) is { } other) return new(other, null, skill);
                return null;
            },
            (v) => $"{v.O} is good at {Craft(v)}, and {v.M} would like to be better at it.",
            (v) => $"{v.M} could ask {v.O} for a lesson, or practise alone.",
            A("ask", (v) => $"Ask {v.O} to teach you", "An evening at their house. They may want a favour some day", (v) => 0.3 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} is going to {v.O} {EveningWord(v)} for a lesson in {Craft(v)}").Goes("lesson").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} wanted to learn from me, and listened", v.Me, 0.45, 50);
                Recall(v, v.Me, "kind", $"{v.O} gave up an evening to teach me", v.Other, 0.55, 54);
                Learn(v, v.Me, v.What!, 3);
                return $"{v.M} has gone on practising what {v.O} showed them";
            }),
            A("pay", "Pay eight marks for a long lesson", "You learn more in one evening, and owe nobody a favour", (v) => 0.2 + Dil(v) * 0.35, (v) => $"{v.M} is going to {v.O} {EveningWord(v)} for a lesson at eight marks").Goes("paid").When((v) => Purse(v, v.Me) >= 8).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"The lesson with {v.O} was worth the money", v.Other, 0.35, 48);
                Feel(v, v.Other!, v.Me, ("respect", 7));
                return $"{v.M} thinks the lesson with {v.O} was worth the eight marks";
            }),
            A("alone", "Practise alone", "An evening at home, and you may learn less", (v) => 0.4 - Soc(v) * 0.25 + Dil(v) * 0.1, (v) => $"{v.M} is going to practise {Craft(v)} at home {EveningWord(v)}").Goes("practise").Then(3, 5, (v) =>
            {
                var kept = Dil(v) > 0.5;
                if (kept) Learn(v, v.Me, v.What!, 5);
                Recall(v, v.Me, "story", kept ? "Practised every evening, and it is beginning to show" : "Meant to go on practising, and did not", null, kept ? 0.4 : -0.15, 44);
                return kept ? $"{v.M} has gone on practising, and it shows" : $"{v.M} has stopped practising";
            }))
        {
            Still = (v) => Skills.Level(v.Other!, v.What!) > Skills.Level(v.Me, v.What!),
            Past = (v) => $"{v.M} is as good at it as {v.O} by now, and needs no lesson",
            Errands = new[]
            {
                D("practise", (v) => new Going("home:" + v.Me.HomeChunkId, $"Practising {Craft(v)}", 60, v.Me) { Act = "stay", From = Evening(v), Until = Evening(v) + 260 }, (v) =>
                {
                    Tire(v.Me, 8); Learn(v, v.Me, v.What!, 5);
                    return $"{v.M} spent the evening practising alone, and is a little better at {Craft(v)}";
                }, (v) => $"{v.M} did not get round to practising that evening") with { Anyway = true },
                D("lesson", (v) => Round(v, v.Other!, $"A lesson in {Craft(v)}", 55, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Me, v.What!, 10); Tire(v.Other!, 4);
                    Both(v, v.Me, v.Other!, ("familiarity", 6), ("respect", 5), ("friendship", 4));
                    return $"{v.O} gave {v.M} a lesson in {Craft(v)}";
                }, (v) => $"{v.M}'s lesson did not happen: {Absent(v.Other!.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("paid", (v) => Round(v, v.Other!, $"A paid lesson in {Craft(v)}", 75, "kind", v.Me, v.Other!), (v) =>
                {
                    // (Paid first: without the marks there is no lesson, and nothing owing.)
                    if (!Hand(v, v.Me, v.Other!, 8, "A lesson")) return Fell($"{v.M} no longer had the eight marks, and went home without a lesson");
                    Learn(v, v.Me, v.What!, 16); Tire(v.Other!, 6);
                    return $"{v.O} gave {v.M} a long lesson in {Craft(v)}, and was paid eight marks";
                }, (v) => $"{v.M}'s lesson did not happen, and nothing was paid"),
            },
        },

        new("hardly_known", "A neighbour you hardly know", 0.8, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => F(v, v.Me, a) is { Familiarity: >= 3 and < 26, Friendship: < 24, Resentment: < 10 } && !BadBlood(v, v.Me, a)));
                return other == null ? null : new(other);
            },
            (v) => $"{v.M} and {v.O} live on the same lane, and hardly know each other.",
            (v) => $"{v.M} could do something about that, and wonders what {v.O} would think.",
            A("ask", (v) => $"Ask {v.O} round for the evening", "An evening with somebody new. You may or may not get on", (v) => 0.2 + Soc(v) * 0.55, (v) => $"{v.M} has asked {v.O} round {EveningWord(v)}").Goes("evening").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                var well = v.Well != false;
                Recall(v, v.Other!, well ? "kind" : "story", well ? $"{v.M} asked me round, when we hardly knew each other" : $"Spent an evening at {v.M}'s, and we had little to say", v.Me, well ? 0.55 : 0.05, 52);
                if (well) Wants.Offer(v.World, v.Other!, "talk", v.Me.Id, $"Go and see {v.M}", true);
                return well ? $"{v.O} would like to see more of {v.M}" : Strangers(v) ? $"{v.O} and {v.M} still hardly know each other" : $"{v.O} and {v.M} have got to know each other better since that evening";
            }),
            A("word", "Go over and say hello", "A few minutes, and no more than a beginning", (v) => 0.35 + Dil(v) * 0.15, (v) => $"{v.M} is going to say hello to {v.O}").Goes("hello").Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Me, v.Other!)) return Soured(v);
                Both(v, v.Me, v.Other!, ("familiarity", 5), ("friendship", 4));
                Recall(v, v.Other!, "story", $"{v.M} came over to say hello", v.Me, 0.3, 44);
                return $"{v.O} was glad that {v.M} came over to say hello";
            }),
            A("nod", "Go on nodding to each other", "It costs nothing, and nothing changes", (v) => 0.45 - Soc(v) * 0.35, (v) => $"{v.M} decided to leave it at a nod when {v.O} goes by").Then(4, 6, (v) =>
            {
                var known = F(v, v.Me, v.Other!).Familiarity >= 26;
                Recall(v, v.Me, "story", known ? $"Got to know {v.O} after all" : $"I still hardly know {v.O}", v.Other, known ? 0.25 : -0.05, 40);
                return known ? $"{v.M} and {v.O} have got to know each other after all" : $"{v.M} and {v.O} still hardly know each other";
            }))
        {
            Still = (v) => Strangers(v) && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since" : $"{v.M} and {v.O} have got to know each other already",
            Errands = new[]
            {
                D("evening", (v) => Round(v, v.Me, $"An evening at {v.M}'s", 45, "chat", v.Me, v.Other!), (v) =>
                {
                    var well = Luck(v, "get on", 0.55 + (Axis(v.Me.Traits.Sociability) + Axis(v.Other!.Traits.Sociability)) * 0.15);
                    foreach (var one in new[] { v.Me, v.Other! }) Company(one, 18);
                    Both(v, v.Me, v.Other!, ("familiarity", 14), ("friendship", well ? 10 : 1));
                    return Went(well ? $"{v.O} spent the evening at {v.M}'s, and they got on well" : $"{v.O} spent the evening at {v.M}'s, and they found little to talk about", well);
                }, (v) => $"The evening at {v.M}'s did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("hello", (v) => To(v.Me, v.Other!, $"To say hello to {v.O}", 8), (v) =>
                {
                    Both(v, v.Me, v.Other!, ("familiarity", 7), ("friendship", 4)); Company(v.Me, 6);
                    return $"{v.M} went over to {v.O} and said hello";
                }, (v) => $"{v.M} did not get to say hello to {v.O}"),
            },
        },

        new("introduce", "Two people who should meet", 0.8, (v) =>
            {
                var known = GrownOf(Neighbours(v)).Where((a) => Warm(v, v.Me, a) >= 26).ToList();
                if (One(v, known.Where((a) => known.Any((b) => Unmet(v, a, b)))) is not { } first) return null;
                return new(first, known.First((b) => Unmet(v, first, b)));
            },
            (v) => $"{v.O} and {v.T} are both on good terms with {v.M}, and hardly know each other.",
            (v) => $"{v.M} thinks {v.O} and {v.T} might get on.",
            A("both", "Ask them both round", "An evening for three. They may not get on", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} has asked {v.O} and {v.T} round {EveningWord(v)}").Goes("three").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Other!, v.Third!)) return $"{v.O} and {v.T} have fallen out since that evening at {v.M}'s";
                if (v.Well == false)
                {
                    // (Whether they have met since nobody has written down; how they feel about each other is known.)
                    var better = Warm(v, v.Other!, v.Third!) >= 20;
                    Recall(v, v.Me, "story", better ? $"{v.O} and {v.T} came round to each other after all" : $"{v.O} and {v.T} did not take to each other", v.Other, better ? 0.2 : -0.1, 44);
                    return better ? $"{v.O} and {v.T} have come to like each other after all, though not that evening" : $"{v.O} and {v.T} still do not think much of each other";
                }
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, "kind", $"{v.M} introduced us", v.Me, 0.55, 54);
                Both(v, v.Other!, v.Third!, ("friendship", 6), ("familiarity", 6));
                return $"{v.O} and {v.T} have become friendlier, thanks to {v.M}";
            }),
            A("say", (v) => $"Tell {v.O} about {v.T}", "A short talk. What they do about it is up to them", (v) => 0.35 + Dil(v) * 0.15, (v) => $"{v.M} is going to tell {v.O} about {v.T}").Goes("say").Then(3, 5, (v) =>
            {
                var met = !Unmet(v, v.Other!, v.Third!);
                Recall(v, v.Other!, "story", $"{v.M} thought I should get to know {v.T}", v.Me, met ? 0.35 : 0.1, 44);
                return BadBlood(v, v.Other!, v.Third!) ? $"{v.O} and {v.T} have met, and have fallen out" : met ? $"{v.O} and {v.T} know each other better now" : $"{v.O} and {v.T} still hardly know each other";
            }),
            A("leave", "Leave it to them", "It costs nothing, and they may never meet", (v) => 0.4 - Soc(v) * 0.25, (v) => $"{v.M} decided not to arrange anything between {v.O} and {v.T}").Then(4, 6, (v) =>
            {
                var met = !Unmet(v, v.Other!, v.Third!);
                Recall(v, v.Me, "story", met ? $"{v.O} and {v.T} got to know each other without my help" : $"{v.O} and {v.T} still hardly know each other", v.Other, met ? 0.2 : 0, 40);
                return BadBlood(v, v.Other!, v.Third!) ? $"{v.O} and {v.T} have met without {v.M}'s help, and have fallen out" : met ? $"{v.O} and {v.T} have got to know each other without {v.M}'s help" : $"{v.O} and {v.T} still hardly know each other";
            }))
        {
            Still = (v) => Unmet(v, v.Other!, v.Third!) && !BadBlood(v, v.Me, v.Other!) && !BadBlood(v, v.Me, v.Third!),
            Past = (v) => BadBlood(v, v.Other!, v.Third!) ? $"{v.O} and {v.T} have fallen out, and there is no use in asking them round"
                : BadBlood(v, v.Me, v.Other!) || BadBlood(v, v.Me, v.Third!) ? $"{v.M} has fallen out with {(BadBlood(v, v.Me, v.Other!) ? v.O : v.T)} since, and is not introducing anybody" : $"{v.O} and {v.T} have got to know each other already",
            Errands = new[]
            {
                D("three", (v) => Round(v, v.Me, $"An evening at {v.M}'s", 45, "chat", v.Me, v.Other!, v.Third!), (v) =>
                {
                    var well = Luck(v, "take to", 0.6 + Skills.Level(v.Me, "charisma") * 0.08);
                    Both(v, v.Other!, v.Third!, ("familiarity", 14), ("friendship", well ? 9 : -8), ("resentment", well ? 0 : 14));
                    foreach (var one in new[] { v.Me, v.Other!, v.Third! }) Company(one, 18);
                    return Went(well ? $"{v.O} and {v.T} spent the evening at {v.M}'s, and got on well" : $"{v.O} and {v.T} spent the evening at {v.M}'s, and did not like each other", well);
                }, (v) => $"The evening at {v.M}'s did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Third!)} was not there"),
                D("say", (v) => To(v.Me, v.Other!, $"To tell {v.O} about {v.T}", 10), (v) =>
                {
                    Feel(v, v.Other!, v.Third!, ("familiarity", 4), ("friendship", 3));
                    Wants.Offer(v.World, v.Other!, "talk", v.Third!.Id, $"Get to know {v.T}", true);
                    return $"{v.M} told {v.O} about {v.T}";
                }, (v) => $"{v.M} did not get to tell {v.O} about {v.T}"),
            },
        },
    };

    /// <summary>They hardly know each other: a little more than when it came up, and it is still so.</summary>
    static bool Strangers(StoryView v) => F(v, v.Me, v.Other!) is { Familiarity: < 32, Friendship: < 28 };
    /// <summary>They were friends, drifted apart, and are not friends again.</summary>
    static bool Apart(StoryView v) => Life.BondOf(v.World, v.Me.Id, v.Other!.Id)?.Stage is not ("friend" or "good_friend" or "close_friend");
    static bool Unmet(StoryView v, Agent a, Agent b) => a.Id != b.Id && a.HouseholdId != b.HouseholdId && (F(v, a, b).Familiarity + F(v, b, a).Familiarity) / 2 < 18 && !BadBlood(v, a, b);
}
