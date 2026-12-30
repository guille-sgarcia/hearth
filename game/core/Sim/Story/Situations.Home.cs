using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

// Under one roof, and what comes up the path to it.
public static partial class Situations
{
    static Agent? Mate(StoryView v) => One(v, GrownOf(Mates(v)));

    static Situation[] Home() => new Situation[]
    {
        new("relative", "A letter from away", 1.1, (v) =>
            {
                if (Lodging.BedRoom(v.World, v.Me.HomeChunkId) < 1 || Family.Heads(v.World) >= Expect.ROOM - 1 || Purse(v, v.Me) < 18) return null;
                // Somebody's cousin once, not once a month.
                if (v.World.Life!.Story?.Past.Any((row) => row.Kind == "relative" && Today(v) - row.Day < 50) == true) return null;
                return new(null, null, Relative(v));
            },
            (v) => $"There is a spare corner at {HomeName(v, v.Me)}, and {v.M} once mentioned it in a letter.",
            (v) => $"{FirstOf(v.What)}, a cousin of {v.M}'s from across the water, has written. The mill there has shut. Could they come for a little while? They have underlined \"little\".",
            A("come", "Write back: come", "Another at the table, and then we shall see", (v) => 0.3 + Soc(v) * 0.45, (v) => $"{v.M} wrote back to {FirstOf(v.What)}: come, and bring a coat").Then(1, 2, (v) =>
            {
                if (Arrive(v) is not { } cousin) return $"{FirstOf(v.What)} has written again to {v.M}: there is a place after all, nearer home. The stamp was upside down";
                Mood(v, v.Me, $"{Life.First(cousin)} is here", 6, "happy", 24);
                return $"{Life.First(cousin)} came up the lane with one bag and somebody else's umbrella, and {v.M} met them at the gate";
            }),
            A("money", "Send fifteen marks instead", "A kindness, at a distance", (v) => 0.25 + Dil(v) * 0.2, (v) =>
            {
                Pay(v, v.Me, 15);
                return $"{v.M} sent {FirstOf(v.What)} fifteen marks and a good deal of news";
            }).When((v) => Purse(v, v.Me) >= 15).Then(5, 8, (v) =>
            {
                Recall(v, v.Me, "story", $"{FirstOf(v.What)} wrote to say the fifteen marks got them started", null, 0.45, 50);
                Mood(v, v.Me, "A good letter", 5, "happy", 24);
                foreach (var mate in Mates(v)) Recall(v, mate, "kind", $"{v.M} looks after their own, even from here", v.Me, 0.25, 36);
                return $"{FirstOf(v.What)} has written to {v.M}: the marks bought a pair of boots, and the boots found work";
            }),
            A("no", "Say the house is full", "It is not", (v) => 0.4 - Soc(v) * 0.3, (v) =>
            {
                Mood(v, v.Me, "The house is not full", -4, "tense", 24);
                return $"{v.M} wrote that the house was full, and then sat for a while in the empty half of it";
            }).Then(4, 7, (v) =>
            {
                Recall(v, v.Me, "story", $"Told {FirstOf(v.What)} the house was full", null, -0.45, 52);
                return $"A card has come for {v.M} from {FirstOf(v.What)}: quite understand. There is no address on it";
            }),
            Hidden("settled", 5, 8, (v) =>
            {
                var cousin = v.World.Agents.FirstOrDefault((agent) => agent.Name == v.What && agent.Life != null);
                if (cousin == null || cousin.HouseholdId != v.Me.HouseholdId) return "";
                var easy = Axis(cousin.Traits.Neatness) + Axis(cousin.Traits.Diligence) > 0.9;
                Both(v, v.Me, cousin, ("familiarity", 8), ("friendship", easy ? 8 : -3), ("resentment", easy ? 0 : 6));
                Recall(v, cousin, "kind", $"{v.M} took me in when the mill shut", v.Me, 0.8, 78);
                Recall(v, v.Me, "story", easy ? $"The house is better with {Life.First(cousin)} in it" : $"{Life.First(cousin)} has been \"about to start looking\" for a week", cousin, easy ? 0.5 : -0.35, 52);
                return easy ? $"{Life.First(cousin)} has mended the back step at {HomeName(v, v.Me)} without being asked, and nobody has said \"a little while\" for days" : $"{Life.First(cousin)} has found the good chair at {HomeName(v, v.Me)}, and the good jam. {v.M} counts to ten a great deal";
            })),

        new("illness", "A head like wet wool", 1.2, (v) =>
            {
                var worn = v.Me.Needs.Energy < 42;
                var wet = Weathers.WeatherOf(v.World).Wet || Seasons.TemperatureOf(v.World) < 2;
                // (Out in it on the way to work and back, that is.)
                var out_ = Career(v, v.Me) is { } at && Town.WorkDay(at, v.World.Clock.Day);
                if (!worn && !(wet && out_ && Luck(v, "caught", 0.3))) return null;
                return new(One(v, GrownOf(Others(v)).Where((a) => Warm(v, v.Me, a) >= 40)), null, worn ? "tired" : "cold");
            },
            (v) => v.What == "tired" ? $"{v.M} has been short of sleep for days, and it has presented the bill." : $"{v.M} was out in the wet, and came home saying it was nothing.",
            (v) => $"{v.M} woke hot, then cold, and then cross. The room is leaning a little to the left.",
            A("bed", "Stay in bed", "A day lost, and very likely three saved", (v) => 0.55 - Dil(v) * 0.3, (v) =>
            {
                v.Me.Life!.OffDay = Today(v);
                v.Me.Needs.Energy = Needs.ClampNeed(v.Me.Needs.Energy + 25);
                Mood(v, v.Me, "In bed with a cold", -3, "tired", 20);
                return $"{v.M} stayed in bed, and was very dignified about the soup";
            }).Then(1, 2, (v) =>
            {
                Mood(v, v.Me, "On their feet again", 6, "happy", 24);
                Recall(v, v.Me, "story", "Slept it off, with the curtains shut", null, 0.3, 40);
                foreach (var mate in Mates(v).Take(2)) Recall(v, mate, "story", $"{v.M} was ill, and sensible about it", v.Me, 0.15, 30);
                return $"{v.M} is up and about, and has opened every window in the house";
            }),
            A("on", "Get up and get on with it", "It may walk off. It may not", (v) => 0.2 + Dil(v) * 0.55, (v) =>
            {
                Tire(v.Me, 14);
                return $"{v.M} got up, put on two jerseys, and said to anyone who asked that they were perfectly all right";
            }).Then(1, 3, (v) =>
            {
                if (Luck(v, "walked", 0.45 + Skills.Level(v.Me, "fitness") * 0.1))
                {
                    Recall(v, v.Me, "story", "Walked a fever off, and would not advise it", null, 0.3, 40);
                    return $"{v.M} has walked it off, and will be unbearable about it";
                }
                Tire(v.Me, 30);
                v.Me.Life!.OffDay = Today(v);
                Mood(v, v.Me, "Flat on their back", -8, "tired", 40);
                Recall(v, v.Me, "story", "Went down like a tree, by the coal shed", null, -0.4, 48);
                var next = Mates(v).OrderBy((a) => a.Needs.Energy).FirstOrDefault();
                if (next != null) { Tire(next, 12); Mood(v, next, $"Caught {v.M}'s cold", -4, "tired", 24); Recall(v, next, "story", $"{v.M} would not stay in bed, and now I have it", v.Me, -0.25, 40); }
                return next != null ? $"{v.M} is flat on their back, and {Life.First(next)} has begun to sneeze" : $"{v.M} is flat on their back after all, and the windows of {HomeName(v, v.Me)} are shut";
            }),
            A("ask", (v) => $"Send for {v.O}", "Somebody to be cross at", (v) => 0.2 + Soc(v) * 0.3 + Fond(v, v.Other) * 0.3, (v) =>
            {
                v.Me.Life!.OffDay = Today(v);
                v.Me.Needs.Energy = Needs.ClampNeed(v.Me.Needs.Energy + 30);
                Tire(v.Other!, 8);
                Both(v, v.Me, v.Other!, ("closeness", 9), ("trust", 7), ("friendship", 5));
                return $"{v.O} came, took one look at {v.M}, and moved the clock to where it could not be seen";
            }).When((v) => v.Other != null).Then(1, 3, (v) =>
            {
                Recall(v, v.Me, "kind", $"{v.O} sat with me when I was ill", v.Other, 0.75, 70);
                Recall(v, v.Other!, "story", $"{v.M} let me fuss, which is not like them", v.Me, 0.4, 48);
                return $"{v.M} is well, and has been told by {v.O} to stay that way. The clock is still on the landing";
            })),

        new("keepsake", "Something gone from its place", 1.3, (v) =>
            {
                var kept = v.World.Life?.Family?.Keepsakes.LastOrDefault((item) => item.Holder == v.Me.Id);
                var gift = v.Me.Memory.LastOrDefault((m) => m.Kind == "gift" && m.About != null && Who(v, m.About) != null);
                if (kept == null && gift == null) return null;
                var from = kept != null ? Family.NameOf(v.World, kept.From) : Life.NameOf(v.World, gift!.About);
                return new(One(v, GrownOf(Neighbours(v))), null, kept != null ? $"{from}'s {kept.What}" : $"the little thing {from} gave them");
            },
            (v) => $"{v.M} has kept {v.What} on the same shelf since it came, and looks at it, without quite noticing, most days.",
            (v) => $"This morning there is a clean patch in the dust, the shape of it, and nothing else.",
            A("house", "Turn the house out", "Every drawer. It will look like a removal", (v) => 0.3 + Neat(v) * 0.3 + Dil(v) * 0.15, (v) =>
            {
                Tire(v.Me, 10);
                Life.Untidy(v.World, v.Me.HouseholdId, 25);
                return $"{v.M} has turned out every drawer in {HomeName(v, v.Me)}, looking for {v.What}";
            }).Then(1, 3, (v) =>
            {
                Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                Recall(v, v.Me, "keepsake", $"Found {v.What} again", null, 0.55, 64);
                return Luck(v, "coat", 0.5) ? $"{v.M} found {v.What} in the pocket of a winter coat, along with a list from last year, all of it still to do" : $"{v.M} found {v.What} behind the shelf, where it had fallen, a hand's breadth from where it had always been";
            }),
            A("lane", "Ask along the lane", "People like to be asked", (v) => 0.2 + Soc(v) * 0.5, (v) =>
            {
                if (v.Other != null) Both(v, v.Me, v.Other, ("familiarity", 6), ("friendship", 3));
                return $"{v.M} went from door to door asking after {v.What}, and was given tea at four of them";
            }).Then(2, 4, (v) =>
            {
                Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                if (v.Other == null) { Recall(v, v.Me, "keepsake", $"Found {v.What} again", null, 0.5, 60); return $"{v.M} has {v.What} back: it was on the windowsill of the pavilion, set straight by somebody"; }
                Recall(v, v.Me, "kind", $"{v.O} found {v.What} and brought it home", v.Other, 0.75, 70);
                Both(v, v.Me, v.Other, ("friendship", 10), ("trust", 10), ("closeness", 5));
                return $"{v.O} spotted {v.What} in the hedge by the ferry steps, and brought it to {v.M} wrapped in a clean handkerchief";
            }),
            A("go", "Let it go", "It was only a thing", (v) => 0.35 - Neat(v) * 0.15, (v) =>
            {
                Mood(v, v.Me, "A clean patch in the dust", -6, "sad", 40);
                return $"{v.M} dusted the shelf, all of it, and put a jug there";
            }).Then(4, 7, (v) =>
            {
                Recall(v, v.Me, "story", $"I do not need {v.What} to remember by", null, 0.35, 56);
                Mood(v, v.Me, "Moved the jug", 3, "content", 24);
                return $"{v.M} has moved the jug, and left the shelf empty, and is easier about it than expected";
            })),

        new("chores", "The state of the kitchen", 1.1, (v) =>
                Life.TidyOf(v.World, v.Me.HouseholdId) < 42 && Neat(v) >= 0.45 && GrownOf(Mates(v)).OrderBy((a) => Axis(a.Traits.Neatness)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault() is { } other && Axis(other.Traits.Neatness) < Neat(v) ? new(other) : null,
            (v) => $"{HomeName(v, v.Me)} has not been tidied in some time, and it is not {v.M} who minds least.",
            (v) => $"There is a pan. It has been soaking since the start of the week. {v.O} calls it soaking.",
            A("wash", "Wash the pan", "Peace, and a slow burn", (v) => 0.3 + Neat(v) * 0.25, (v) =>
            {
                Tire(v.Me, 7);
                Life.Untidy(v.World, v.Me.HouseholdId, -30);
                Feel(v, v.Me, v.Other!, ("resentment", 5));
                return $"{v.M} washed the pan, and then, since the water was hot, the kitchen";
            }).Then(2, 4, (v) =>
            {
                var saw = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (saw) { Life.Untidy(v.World, v.Me.HouseholdId, -25); Feel(v, v.Me, v.Other!, ("resentment", -12), ("friendship", 6)); }
                Recall(v, saw ? v.Me : v.Me, "story", saw ? $"{v.O} did the kitchen and said nothing" : $"{v.O} has another pan soaking", v.Other, saw ? 0.45 : -0.45, 50);
                Recall(v, v.Other!, "story", saw ? $"{v.M} did the whole kitchen while I was out" : $"{v.M} is always washing something, loudly", v.Me, saw ? 0.35 : -0.15, 44);
                return saw ? $"{v.O} has done the kitchen, and is waiting, with great casualness, for {v.M} to notice" : $"{v.O} has put another pan in to soak. {v.M} has been seen talking to it";
            }),
            A("rota", "Draw up a rota", "In two colours", (v) => 0.15 + Neat(v) * 0.3 + Dil(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -2));
                return $"{v.M} pinned a rota to the larder door at {HomeName(v, v.Me)}, in two colours, with a key";
            }).Then(3, 5, (v) =>
            {
                Life.Untidy(v.World, v.Me.HouseholdId, -28);
                var held = Axis(v.Other!.Traits.Diligence) > 0.4;
                Both(v, v.Me, v.Other!, ("resentment", held ? -6 : 6));
                Recall(v, v.Other!, "story", held ? $"{v.M}'s rota works, which is annoying" : $"Under {v.M}'s rota, everything is my day", v.Me, held ? 0.25 : -0.35, 46);
                return held ? $"The rota at {HomeName(v, v.Me)} is holding. {v.O} has asked for a third colour" : $"{v.O} has amended the rota at {HomeName(v, v.Me)} in pencil, and now every day is {v.M}'s";
            }),
            A("say", "Say something", "Now, and all of it", (v) => 0.2 + Soc(v) * 0.35, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", 7));
                Reactions.Stage(v.World, "row", v.Me, v.Other!);
                return $"{v.M} said something to {v.O} about the pan. It turned out to be about a number of other things as well";
            }).Then(1, 3, (v) =>
            {
                Life.Untidy(v.World, v.Me.HouseholdId, -20);
                Both(v, v.Me, v.Other!, ("resentment", -12), ("closeness", 6), ("respect", 4));
                Recall(v, v.Other!, "story", $"{v.M} said it, and it is said, and the pan is clean", v.Me, 0.25, 48);
                Recall(v, v.Me, "story", $"{v.O} washed the pan", v.Other, 0.3, 44);
                return $"The pan is clean. {v.O} has hung it where {v.M} will see it, like a flag";
            })),

        new("house_row", "Two at home who are not speaking", 1.4, (v) =>
            {
                var mates = Mates(v).ToList();
                foreach (var a in mates) foreach (var b in mates)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0 && F(v, a, b).Resentment + F(v, b, a).Resentment >= 46) return new(a, b);
                return null;
            },
            (v) => $"{v.O} and {v.T} have been short with each other for days, under a roof that lets nothing by.",
            (v) => $"Supper was eaten to the sound of supper. Afterwards each of them, separately, asked {v.M} to say who was right.",
            A("other", (v) => $"Say {v.O} is", "One friend for the evening", (v) => 0.15 + Fond(v, v.Other) * 0.6 - Fond(v, v.Third) * 0.3, (v) => Side(v, v.Other!, v.Third!)).Then(2, 4, (v) => Sided(v, v.Other!, v.Third!)),
            A("third", (v) => $"Say {v.T} is", "The other one", (v) => 0.15 + Fond(v, v.Third) * 0.6 - Fond(v, v.Other) * 0.3, (v) => Side(v, v.Third!, v.Other!)).Then(2, 4, (v) => Sided(v, v.Third!, v.Other!)),
            A("neither", "Say it is about the pan, and it never was about the pan", "Neither will like it", (v) => 0.3 + Dil(v) * 0.25 + Soc(v) * 0.15, (v) =>
            {
                Learn(v, v.Me, "charisma", 2);
                return $"{v.M} told {v.O} and {v.T} what it was really about, and left them in the kitchen with it";
            }).Then(1, 3, (v) =>
            {
                var well = Luck(v, "kitchen", 0.6 + Skills.Level(v.Me, "charisma") * 0.08);
                Both(v, v.Other!, v.Third!, ("resentment", well ? -26 : 4), ("closeness", 6));
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, well ? "kind" : "story", well ? $"{v.M} said what it was about, and it was" : $"{v.M} thinks it is as simple as that", v.Me, well ? 0.45 : -0.25, 52);
                return well ? $"Somebody laughed at supper at {HomeName(v, v.Me)}. It was {v.O}, at something {v.T} said, and both looked startled" : $"{v.O} and {v.T} now agree about one thing, and it is that {v.M} should not have said that";
            })),

        new("rent", "The rent, and the man about it", 1.6, (v) => Arrears(v, v.Me) >= 2 ? new(One(v, GrownOf(Neighbours(v)).Where((a) => Purse(v, a) >= 40 && Warm(v, v.Me, a) >= 24)), null, $"{Math.Ceiling(Arrears(v, v.Me)):0}") : null,
            (v) => $"{v.What} marks of rent are owing at {HomeName(v, v.Me)}, and have been for longer than anybody likes.",
            (v) => $"The agent has been. He was polite. He wrote something down, and looked at the ceiling as if measuring it.",
            A("sell", "Sell something", "A dealer's price: quick, and too low", (v) => 0.35 + Dil(v) * 0.2, (v) =>
            {
                Get(v, v.Me, Math.Clamp(Marks(v) + 4, 10, 60), "Sold a few things");
                Mood(v, v.Me, "A gap on the shelf", -4, "sad", 30);
                return $"{v.M} sold the good candlesticks and a coat, and told people the house felt bigger";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", "Sold the candlesticks, and kept the roof", null, 0.3, 50);
                return $"{v.M} saw the candlesticks in the dealer's window at three times the price, and found it did not hurt much";
            }),
            A("talk", "Go and talk to the agent", "Goes by the talking", (v) => 0.2 + Soc(v) * 0.4 + Skills.Level(v.Me, "charisma") * 0.08, (v) =>
            {
                Learn(v, v.Me, "charisma", 2);
                if (!Luck(v, "agent", 0.4 + Skills.Level(v.Me, "charisma") * 0.14)) { Mood(v, v.Me, "He was polite again", -5, "tense", 24); return $"{v.M} went to see the agent, who was polite again"; }
                Get(v, v.Me, Math.Clamp(Math.Ceiling(Marks(v) / 2), 4, 40), "Let off a little");
                return $"{v.M} talked the agent out of half of it, and into a chair, and heard about his knees";
            }).Then(4, 6, (v) =>
            {
                Recall(v, v.Me, "story", "The agent touches his hat now", null, 0.3, 44);
                return $"The agent went past {HomeName(v, v.Me)} today and touched his hat. {v.M} is not sure whether that is good";
            }),
            A("ask", (v) => $"Ask {v.O}", "A friend, and then a friend you owe", (v) => 0.1 + Fond(v, v.Other) * 0.4 + Soc(v) * 0.15, (v) =>
            {
                Pay(v, v.Other!, 20);
                Get(v, v.Me, 20, $"Lent by {v.O}");
                Both(v, v.Me, v.Other!, ("closeness", 4), ("trust", 4));
                return $"{v.M} asked {v.O} for twenty marks, and {v.O} fetched it before the sentence was finished";
            }).When((v) => v.Other != null && Purse(v, v.Other) >= 20).Then(5, 7, (v) =>
            {
                if (Pay(v, v.Me, 20))
                {
                    Get(v, v.Other!, 20, $"Back from {v.M}");
                    Recall(v, v.Other!, "kind", $"{v.M} paid me back to the mark", v.Me, 0.5, 54);
                    Feel(v, v.Other!, v.Me, ("trust", 10), ("respect", 8));
                    return $"{v.M} paid {v.O} back, all twenty, in very small change";
                }
                Recall(v, v.Other!, "story", $"{v.M} still has my twenty marks", v.Me, -0.3, 48);
                Feel(v, v.Other!, v.Me, ("trust", -8));
                return $"{v.M} does not have {v.O}'s twenty marks, and said so, which {v.O} says is better than not saying so";
            })),

        new("teen_work", "Nearly grown", 1, (v) =>
            {
                if (Career(v, v.Me) is not { } at || Careers.CrewOf(at) == null) return null;
                var other = One(v, Mates(v).Where((a) => Aging.YearsOf(a) is >= 14 and < 18));
                return other == null ? null : new(other, null, at);
            },
            (v) => $"{v.O} is {Aging.YearsOf(v.Other!):0}, and has been leaving the house a little before school and coming back smelling of the {Life.WorkName(v.What!)}.",
            (v) => $"{Careers.CrewOf(v.What!)!.Boss} has told {v.M} there is a place for {v.O} on Saturdays, sweeping up, if {v.M} has no objection.",
            A("yes", "No objection", "A start, and less sleep", (v) => 0.35 + Dil(v) * 0.35, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 6), ("friendship", 6), ("trust", 5));
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Max(0, youth.Grade - 6);
                return $"{v.O} has Saturdays at the {Life.WorkName(v.What!)}, and has started saying \"we\"";
            }).Then(5, 7, (v) =>
            {
                if (Careers.CrewOf(v.What!) is { } crew) Learn(v, v.Other!, crew.Main, 12);
                Get(v, v.Me, 6, $"{v.O}'s first wage");
                Recall(v, v.Other!, "kind", $"{v.M} let me start", v.Me, 0.6, 66);
                Recall(v, v.Me, "story", $"{v.O} put six marks on the table, and went pink", v.Other, 0.7, 68);
                return $"{v.O} put six marks on the kitchen table, said \"housekeeping\", and went out again very quickly";
            }),
            A("school", "School first", "It will be remembered at the reading room, and at supper", (v) => 0.35 + Neat(v) * 0.2, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 9), ("friendship", -3));
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Min(100, youth.Grade + 8);
                return $"{v.M} said school first, and {v.O} said nothing, all the way up the stairs";
            }).Then(5, 7, (v) =>
            {
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Min(100, youth.Grade + 10);
                Feel(v, v.Other!, v.Me, ("resentment", -8), ("respect", 6));
                Recall(v, v.Other!, "story", $"{v.M} made me stay at school, and I came second", v.Me, 0.3, 50);
                return $"{v.O} came second in the class, and mentioned it to {v.M} while looking at something else";
            })),

        new("grief_day", "A day that comes round", 1.1, (v) =>
                v.Me.Memory.FirstOrDefault((m) => m.Kind is "grief" or "fond" && m.About != null && Today(v) - m.Day >= 6 && Family.PersonOf(v.World, m.About)?.Died != null) is { } gone
                    ? new(One(v, GrownOf(Others(v)).Where((a) => a.Memory.Any((m) => m.Kind is "grief" or "fond" && m.About == gone.About)))!, null, Family.NameOf(v.World, gone.About)) : null,
            (v) => $"It is some time now since {v.What} died, and {v.M} has started, once or twice, to go a whole morning without thinking of it.",
            (v) => $"Today {v.M} laid one place too many, and stood there with the fork.",
            A("leave", "Leave the place laid", "And eat with it there", (v) => 0.35 + Fun(v) * 0.05, (v) =>
            {
                Mood(v, v.Me, $"A place laid for {v.What}", 3, "content", 24);
                return $"{v.M} left {v.What}'s place laid, and told it the news";
            }).Then(1, 3, (v) => Lighter(v, $"{v.M} laid the right number this morning, and noticed, and was all right")),
            A("walk", (v) => $"Walk up to {v.O} and talk about them", "Better in company", (v) => 0.2 + Soc(v) * 0.5, (v) =>
            {
                Both(v, v.Me, v.Other!, ("closeness", 10), ("friendship", 7), ("trust", 5));
                return $"{v.M} and {v.O} sat and told each other {v.What} stories, two of them new to one or the other";
            }).When((v) => v.Other != null).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came and talked about {v.What} with me", v.Me, 0.6, 62);
                return Lighter(v, $"{v.O} remembered the end of one of {v.What}'s stories in the middle of the night, and was at {v.M}'s door with it by eight");
            }),
            A("work", "Put the fork away and find something to do", "There is always something to do", (v) => 0.15 + Dil(v) * 0.45, (v) =>
            {
                Tire(v.Me, 8);
                Life.Untidy(v.World, v.Me.HouseholdId, -20);
                return $"{v.M} put the fork away, and scrubbed the step, which was clean";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", $"Sang while I worked. It was one of {v.What}'s", null, 0.4, 52);
                return $"{v.M} was heard singing over the washing. It was one of {v.What}'s songs, and {v.M} got to the end of it";
            })),

        new("promise", "Two things at the same hour", 1.2, (v) =>
            {
                var row = v.World.Life!.Promises.FirstOrDefault((promise) => promise.From == v.Me.Id && promise.Due - Life.Now(v.World) > 300 && Who(v, promise.To) != null);
                return row == null || Career(v, v.Me) == null ? null : new(Who(v, row.To), null, Career(v, v.Me));
            },
            (v) => $"{v.M} told {v.O} \"I'll come by\", and meant it at the time.",
            (v) => $"Now {Careers.CrewOf(v.What!)?.Boss ?? "the boss"} wants {v.M} late at the {Life.WorkName(v.What!)}, and it cannot be both.",
            A("keep", (v) => $"Go to {v.O}", "Work will survive. It will say so, too", (v) => 0.3 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.3, (v) =>
            {
                v.World.Life!.Promises.RemoveAll((row) => row.From == v.Me.Id && row.To == v.Other!.Id);
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss - 6);
                Both(v, v.Me, v.Other!, ("trust", 8), ("friendship", 6), ("closeness", 5));
                return $"{v.M} hung up the apron on the hour and went to {v.O}'s, as said";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} said they would come, and came", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 6));
                return $"{v.O} has told people that when {v.M} says a thing, you can put the kettle on by it";
            }),
            A("word", "Send word, and go another day", "Not nothing. Not the same, either", (v) => 0.35 + Dil(v) * 0.25, (v) =>
            {
                foreach (var row in v.World.Life!.Promises.Where((row) => row.From == v.Me.Id && row.To == v.Other!.Id)) row.Due += 2 * 1440;
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Min(100, book.Boss + 4);
                Get(v, v.Me, 8, "Stayed late");
                return $"{v.M} sent {v.O} a note by the ferry boy: not tonight, soon, truly";
            }).Then(2, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} sent a note, at least", v.Me, 0.1, 40);
                Wants.Offer(v.World, v.Me, "talk", v.Other!.Id, $"Go and see {v.O}, as promised", true);
                return $"{v.O} has {v.M}'s note on the mantel, the word \"truly\" facing out";
            })),

        new("poach", "An offer from another door", 1, (v) =>
            {
                if (Career(v, v.Me) is not { } mine) return null;
                var pays = Careers.HourPay(v.World, v.Me);
                var better = Careers.Openings(v.World, v.Me).FirstOrDefault((row) => row.Why.Length == 0 && row.Marks > pays && row.Chance >= 0.5 && row.CareerId != "stall-keeper");
                return better == null ? null : new(null, null, better.CareerId);
            },
            (v) => $"The {Life.WorkName(v.What!)} is a pair of hands short, and {v.M} has been heard of there.",
            (v) => $"{Careers.CrewOf(v.What!)!.Boss} of the {Life.WorkName(v.What!)} stopped {v.M} by the pavilion, looked both ways, and named a sum. It is a better sum.",
            A("take", "Take it", "Better pay, and strangers to win over", (v) => 0.25 + (1 - Soc(v)) * 0.15 + ((v.Me.Life!.Work?.Boss ?? 0) < 0 ? 0.35 : 0), (v) =>
            {
                Careers.TakeOn(v.World, v.Me, v.What!);
                return $"{v.M} said yes before {Careers.CrewOf(v.What!)!.Boss} had finished naming it";
            }).Then(4, 6, (v) =>
            {
                var there = Career(v, v.Me) == v.What;
                if (!there) return "";
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 8); book.Crew = Math.Min(100, book.Crew + 6); }
                Recall(v, v.Me, "story", $"They have given me a hook of my own at the {Life.WorkName(v.What!)}", null, 0.5, 54);
                return $"{v.M} has a coat hook at the {Life.WorkName(v.What!)} with a name over it. {Careers.CrewOf(v.What!)!.Mate} did the lettering";
            }),
            A("use", (v) => $"Mention it to {BossNow(v)}", "It may be worth a raise. It may be taken badly", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                var up = Luck(v, "mention", 0.35 + Skills.Level(v.Me, "charisma") * 0.12 + Math.Max(0, v.Me.Life!.Work?.Boss ?? 0) / 200);
                if (up && Life.Promote(v.World, v.Me)) return $"{v.M} mentioned the offer to {BossNow(v)}, and came out with a better post and the same coat hook";
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss + (up ? 6 : -10));
                return up ? $"{BossNow(v)} told {v.M} there was nothing to offer but thanks, and then, unexpectedly, gave them" : $"{BossNow(v)} heard {v.M} out, and asked whether that was a threat or an announcement";
            }).Then(3, 5, (v) =>
            {
                var good = (v.Me.Life!.Work?.Boss ?? 0) >= 0;
                Recall(v, v.Me, "story", good ? $"{BossNow(v)} asks my opinion now" : $"{BossNow(v)} counts the spoons when I leave", null, good ? 0.4 : -0.4, 50);
                return good ? $"{BossNow(v)} has started asking what {v.M} thinks, and once or twice has waited for the answer" : $"{BossNow(v)} has begun saying \"while you are still with us\" to {v.M}";
            }),
            A("stay", "Say thank you, no", "There is something to be said for a hook of one's own", (v) => 0.4 + Math.Max(0, v.Me.Life!.Work?.Crew ?? 0) / 150, (v) => $"{v.M} told {Careers.CrewOf(v.What!)!.Boss} no, thank you, and walked home rather taller").Then(2, 4, (v) =>
            {
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 12); book.Crew = Math.Min(100, book.Crew + 10); }
                Recall(v, v.Me, "story", $"It got back that I had said no to the {Life.WorkName(v.What!)}", null, 0.4, 50);
                return $"It has got back to {BossNow(v)} that {v.M} was asked, and stayed. Nothing was said, but there was a bun";
            })),

        new("rival_post", "Somebody after your post", 1.2, (v) =>
            {
                if (Career(v, v.Me) is not { } mine || Careers.CrewOf(mine) is not { } crew) return null;
                var other = One(v, GrownOf(Others(v)).Where((a) => a.HouseholdId != v.Me.HouseholdId && Aging.YearsOf(a) < Lodging.RETIRES && Career(v, a) != mine && (Career(v, a) == null || Skills.Points(a, crew.Main) > Skills.Points(v.Me, crew.Main) + 6)));
                return other == null ? null : new(other, null, mine);
            },
            (v) => Career(v, v.Other!) == null ? $"{v.O} is out of work, and has been seen reading the board outside the {Life.WorkName(v.What!)}." : $"{v.O} is better at {Word(Careers.CrewOf(v.What!)!.Main)} than {v.M}, and the {Life.WorkName(v.What!)} has noticed.",
            (v) => $"{Careers.CrewOf(v.What!)!.Mate} let it out over the tea: {v.O} has been in to see {Careers.CrewOf(v.What!)!.Boss}, in a clean collar, about {v.M}'s post.",
            A("work", "Be so good at it that nobody asks", "Long days, and they will show", (v) => 0.25 + Dil(v) * 0.5, (v) =>
            {
                Tire(v.Me, 12);
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 6); book.Way = "push"; }
                return $"{v.M} was at the {Life.WorkName(v.What!)} before the door was unlocked";
            }).Then(4, 6, (v) =>
            {
                var held = Career(v, v.Me) == v.What;
                if (held && v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 14); v.Me.Life.Standing = Math.Min(12, v.Me.Life.Standing + 2); }
                Feel(v, v.Other!, v.Me, ("respect", 8));
                Recall(v, v.Me, "story", $"Kept my post from {v.O}, and got rather good at it", v.Other, 0.3, 54);
                Recall(v, v.Other!, "story", $"{v.M} was not to be shifted", v.Me, 0.1, 42);
                return held ? $"{Careers.CrewOf(v.What!)!.Boss} has told {v.O} there is nothing going. \"Not while that one gets here before I do\"" : $"There is nothing going at the {Life.WorkName(v.What!)} for {v.M} or for {v.O}, and they have had a drink on it";
            }),
            A("face", (v) => $"Ask {v.O} about it to their face", "Awkward, and soon over", (v) => 0.15 + Soc(v) * 0.5, (v) =>
            {
                Both(v, v.Me, v.Other!, ("respect", 6), ("familiarity", 6));
                Learn(v, v.Me, "charisma", 1.5);
                return $"{v.M} asked {v.O} about the clean collar";
            }).Then(2, 4, (v) =>
            {
                if (Career(v, v.Other!) == null && Lodging.OpenWork(v.World).FirstOrDefault() is { } open && Luck(v, "word", 0.7))
                {
                    Careers.TakeOn(v.World, v.Other!, open);
                    Recall(v, v.Other!, "kind", $"{v.M} told me where they were really hiring", v.Me, 0.7, 68);
                    Feel(v, v.Other!, v.Me, ("friendship", 14), ("trust", 10));
                    return $"{v.M} had heard the {Life.WorkName(open)} was short of hands, and said so. {v.O} started there this morning, in the collar";
                }
                Recall(v, v.Other!, "story", $"{v.M} asked me straight out, and I told them", v.Me, 0.2, 46);
                return $"{v.O} has let {v.M}'s post alone, and says it was mostly for the walk";
            }),
            A("whisper", (v) => $"Let a thing or two be known about {v.O}", "It works. That is the trouble with it", (v) => 0.3 - Dil(v) * 0.2 - Fond(v, v.Other) * 0.3 + F(v, v.Me, v.Other!).Resentment / 150, (v) =>
            {
                foreach (var one in GrownOf(Others(v)).Where((a) => a.Id != v.Other!.Id).Take(4)) Feel(v, one, v.Other!, ("trust", -5), ("respect", -4));
                Mood(v, v.Me, "Said a thing or two", -3, "tense", 24);
                return $"{v.M} let it be known, here and there, that {v.O} was not always so punctual";
            }).Then(2, 5, (v) =>
            {
                if (!Luck(v, "traced", 0.6)) { Recall(v, v.Me, "story", $"{v.O} never knew who said it", v.Other, -0.35, 50); return $"The {Life.WorkName(v.What!)} has gone cool on {v.O}. {v.O} has asked {v.M}, as a friend, if there is any reason"; }
                Feel(v, v.Other!, v.Me, ("resentment", 24), ("trust", -24), ("friendship", -12));
                Recall(v, v.Other!, "argument", $"{v.M} picked a fight behind my back, over a post", v.Me, -0.75, 70);
                return $"{v.O} followed it back from door to door, and the last door was {v.M}'s";
            })),
    };

    static string Word(string skill) => Skills.Label(skill).ToLowerInvariant();
    static string BossNow(StoryView v) => Career(v, v.Me) is { } at && Careers.CrewOf(at) is { } crew ? crew.Boss : "the boss";
    static string FirstOf(string? name) => (name ?? "Somebody").Split(' ')[0];

    static string Side(StoryView v, Agent with, Agent not)
    {
        Feel(v, with, v.Me, ("friendship", 7), ("trust", 5));
        Feel(v, not, v.Me, ("friendship", -7), ("resentment", 9), ("trust", -5));
        return $"{v.M} said it was {Life.First(with)} who was right, and {Life.First(not)} went to bed at half past seven";
    }

    static string Sided(StoryView v, Agent with, Agent not)
    {
        Both(v, with, not, ("resentment", -8));
        Recall(v, with, "story", $"{v.M} took my part against {Life.First(not)}", v.Me, 0.4, 50);
        Recall(v, not, "story", $"{v.M} took {Life.First(with)}'s side, in our own kitchen", v.Me, -0.5, 56);
        return $"{Life.First(with)} and {Life.First(not)} have made it up. It is {v.M} that {Life.First(not)} is not speaking to";
    }

    static string Lighter(StoryView v, string line)
    {
        foreach (var m in v.Me.Memory) if (m.Kind == "grief" && Family.NameOf(v.World, m.About) == v.What) m.Weight = Math.Max(20, (m.Weight ?? 0) - 14);
        Recall(v, v.Me, "story", $"A good day for thinking of {v.What}", null, 0.45, 54);
        return line;
    }

    // ---- the cousin

    /// <summary>The relative who writes: always the same one, for the same person.</summary>
    static string Relative(StoryView v)
    {
        var next = new RngStream((uint)(Life.Hash(v.World, v.Me.Id, "cousin", (v.World.Life?.Story?.NextId ?? 1)) * uint.MaxValue)).Next;
        var frame = next() < 0.5 ? "feminine" : "masculine";
        var known = Family.StateOf(v.World).People.Select((person) => person.Name.Split(' ')[0]).ToHashSet();
        return $"{Casts.NameFor(frame, next, known)} {(v.Me.Name.Contains(' ') && next() < 0.5 ? v.Me.Name[(v.Me.Name.IndexOf(' ') + 1)..] : Casts.FamilyFor(next))}";
    }

    /// <summary>The cousin comes: a person of their own, in a bed of their own, for as long as it lasts.</summary>
    static Agent? Arrive(StoryView v)
    {
        var (world, name) = (v.World, v.What ?? "");
        if (name.Length == 0 || Households.HouseholdById(world, v.Me.HouseholdId) is not { } home || Lodging.BedRoom(world, home.HomeChunkId) < 1 || Family.Heads(world) >= Expect.ROOM) return null;
        var next = new RngStream((uint)(Life.Hash(world, name, "arrive") * uint.MaxValue)).Next;
        var first = FirstOf(name);
        var id = Casting.IdFor(world, first);
        var frame = Casts.FrameOf(first);
        world.Life!.Family!.People.Add(new TreePerson { Id = id, Name = name, Frame = frame, Came = Math.Floor(world.Clock.Day) });
        var years = Math.Clamp(Math.Floor(Aging.YearsOf(v.Me) + (next() - 0.5) * 16), 20, 66);
        var cousin = Lodging.NewPerson(world, home, id, name, LookRandom.RandomLook(LookData.CATALOGUE, next, frame), years, Casting.NatureOf(world, id));
        Life.EnsureAgent(world, cousin);
        Family.Count(world, "came");
        Life.SeedBackstory(world, id, new Backstory { Ties = new[] { new BackstoryTie(v.Me.Id, "family") } });
        foreach (var mate in Mates(v).Where((a) => a.Id != id)) Both(v, mate, cousin, ("familiarity", 22), ("friendship", 16), ("trust", 14));
        Life.NoteArrival(world, cousin, home.Id);
        Next(v, "settled", 5, 8);
        return cousin;
    }
}
