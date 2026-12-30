using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

// Under one roof, and what comes up the path to it.
public static partial class Situations
{
    static Situation[] Home() => new Situation[]
    {
        new("relative", "A letter from away", 1.1, (v) =>
            {
                if (Lodging.BedRoom(v.World, v.Me.HomeChunkId) < 1 || Family.Heads(v.World) >= Expect.ROOM - 1 || Purse(v, v.Me) < 18) return null;
                // (A cousin more on the lane is a neighbour more to the played household, and as good as nothing to them if it is at
                // somebody else's: once in a while. Each lane had one within the week.)
                if (!LifeGoals.Played(v.World, v.Me) && Life.Hash(v.World, v.Me.HouseholdId, "cousin", Math.Floor(Today(v) / 14)) > 0.12) return null;
                // Somebody's cousin once, not once a month.
                if (v.World.Life!.Story?.Past.Any((row) => row.Kind == "relative" && Today(v) - row.Day < 50) == true) return null;
                return new(null, null, Relative(v));
            },
            (v) => $"There is room for another bed at {HomeName(v, v.Me)}, and {v.M} once mentioned it in a letter.",
            (v) => $"{FirstOf(v.What)}, a cousin of {v.M}'s from across the water, has written. The mill there has shut. Could they come for a little while? They have underlined \"little\".",
            A("come", "Write back: come", "Another at the table, and then we shall see", (v) => 0.3 + Soc(v) * 0.45, (v) => $"{v.M} wrote back to {FirstOf(v.What)}: come, and bring a coat").Then(1, 2, (v) =>
            {
                if (Arrive(v) is not { } cousin) return $"{FirstOf(v.What)} has written again to {v.M}: there is a place after all, nearer home. The stamp was upside down";
                Mood(v, v.Me, $"{Life.First(cousin)} is here", 6, "happy", 24);
                Errands.Begin(v with { Other = cousin }, "gate");
                return $"{Life.First(cousin)} has come up the lane to {HomeName(v, v.Me)} with one bag and somebody else's umbrella";
            }),
            A("money", "Send fifteen marks instead", "A kindness, at a distance, and the room stays yours", (v) => 0.25 + Dil(v) * 0.2, (v) =>
            {
                if (!Pay(v, v.Me, 15)) return Fell($"{v.M} no longer has fifteen marks to send {FirstOf(v.What)}");
                return $"{v.M} sent {FirstOf(v.What)} fifteen marks across the water, and a good deal of news";
            }).When((v) => Purse(v, v.Me) >= 15).Then(5, 8, (v) =>
            {
                Recall(v, v.Me, "story", $"{FirstOf(v.What)} wrote to say the fifteen marks got them started", null, 0.5, 54);
                Mood(v, v.Me, "A good letter", 7, "happy", 30);
                foreach (var mate in Mates(v)) Recall(v, mate, "kind", $"{v.M} looks after their own, even from here", v.Me, 0.3, 38);
                return $"{FirstOf(v.What)} has written to {v.M}: the marks bought boots, and the boots found work";
            }),
            A("no", "Say the house is full", "It is not", (v) => 0.4 - Soc(v) * 0.3, (v) =>
            {
                Mood(v, v.Me, "The house is not full", -4, "tense", 24);
                return $"{v.M} wrote that the house was full, and read it over, and posted it";
            }).Then(4, 7, (v) =>
            {
                Recall(v, v.Me, "story", $"Told {FirstOf(v.What)} the house was full", null, -0.4, 50);
                return $"A card has come for {v.M} from {FirstOf(v.What)}: quite understand. There is no address on it";
            }),
            Hidden("settled", 5, 8, (v) =>
            {
                var cousin = v.World.Agents.FirstOrDefault((agent) => agent.Name == v.What && agent.Life != null);
                if (cousin == null) return $"{FirstOf(v.What)} did not stay on the lane. {v.M} has the umbrella";
                if (cousin.HouseholdId != v.Me.HouseholdId) { Recall(v, cousin, "kind", $"{v.M} took me in when the mill shut", v.Me, 0.8, 78); return $"{Life.First(cousin)} has a door of their own now, and has not forgotten whose door it was before"; }
                var easy = Axis(cousin.Traits.Neatness) + Axis(cousin.Traits.Diligence) > 0.9;
                if (easy) Life.Untidy(v.World, v.Me.HouseholdId, -20);
                Both(v, v.Me, cousin, ("familiarity", 8), ("friendship", easy ? 8 : -3), ("resentment", easy ? 0 : 6));
                Recall(v, cousin, "kind", $"{v.M} took me in when the mill shut", v.Me, 0.8, 78);
                Recall(v, v.Me, "story", easy ? $"The house is better with {Life.First(cousin)} in it" : $"{Life.First(cousin)} has found the good chair", cousin, easy ? 0.5 : -0.35, 52);
                return easy ? $"{Life.First(cousin)} has put {HomeName(v, v.Me)} to rights without being asked, and nobody has said \"a little while\" for days" : $"{Life.First(cousin)} has found the good chair at {HomeName(v, v.Me)}. {v.M} counts to ten a great deal";
            }))
        {
            Still = (v) => Lodging.BedRoom(v.World, v.Me.HomeChunkId) >= 1,
            Past = (v) => $"There is no bed free at {HomeName(v, v.Me)} any more, and {v.M} has written to say so",
            Errands = new[] { D("gate", (v) => v.Other == null ? null : new Going("door:" + v.Me.HomeChunkId, $"At the door, to let {v.O} in", 10, v.Me, v.Other) { Until = Now(v) + 300 }, (v) => $"{v.M} met {v.O} on the step, and carried the bag", (v) => $"Nobody was at the door for {v.O}, who found the way in, and the kettle") },
        },

        new("illness", "Feeling ill", 1.2, (v) =>
            {
                var worn = v.Me.Needs.Energy < 24;
                var wet = Weathers.WeatherOf(v.World).Wet && Outside(v.Me) && Luck(v, "caught", 0.4);
                if (!worn && !wet) return null;
                return new(One(v, GrownOf(Others(v)).Where((a) => Warm(v, v.Me, a) >= 40 && !Working(v, a))), null, worn ? "tired" : "cold");
            },
            (v) => v.What == "tired" ? $"{v.M} is exhausted." : $"{v.M} has been out in the wet, and has caught a cold.",
            (v) => Say(v.Me, $"{v.M} feels hot, then cold, and is not well enough for a full day.", ("gruff", $"\"I'm not ill,\" says {v.M}, holding on to the table."), ("old", $"\"I've had this before,\" says {v.M}. \"It takes a day in bed.\""), ("keen", $"\"I haven't got time to be ill,\" says {v.M}."), ("wag", $"\"Could somebody turn the daylight down?\" says {v.M}."), ("shy", $"\"I'm all right, thank you,\" says {v.M}, and is plainly not.")),
            A("bed", "Go to bed", "The day is lost, but you may feel better tomorrow", (v) => 0.55 - Dil(v) * 0.3, (v) =>
            {
                Actions.WalkOut(v.World, v.Me);
                return $"{v.M} has dropped everything to go to bed";
            }).Goes("bed").Then(1, 1, (v) =>
            {
                var up = v.Me.Needs.Energy >= 45;
                if (up) Mood(v, v.Me, "Feeling better", 7, "happy", 24);
                Recall(v, v.Me, "story", up ? "Felt ill, went to bed, and slept it off" : "Went to bed ill, and was no better for it", null, up ? 0.3 : -0.1, 40);
                return up ? $"{v.M} slept, and feels better" : $"{v.M} slept, and is still not well";
            }),
            A("on", "Keep going", "You might feel worse tomorrow", (v) => 0.2 + Dil(v) * 0.55, (v) =>
            {
                Tire(v.Me, 8);
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Min(100, book.Boss + 4);
                return $"{v.M} is ill, and is carrying on with the day";
            }).Then(1, 2, (v) =>
            {
                if (Luck(v, "walked", 0.5 + Skills.Level(v.Me, "fitness") * 0.1))
                {
                    Mood(v, v.Me, "Feeling better", 6, "happy", 24);
                    Recall(v, v.Me, "story", "Was ill, kept going, and got away with it", null, 0.35, 44);
                    return $"{v.M} kept going, and feels better anyway";
                }
                Tire(v.Me, 30);
                Mood(v, v.Me, "Worse for keeping going", -8, "tired", 40);
                Recall(v, v.Me, "story", "Kept going when I was ill, and got worse", null, -0.4, 48);
                var next = Mates(v).OrderBy((a) => a.Needs.Energy).FirstOrDefault();
                if (next != null) { Tire(next, 12); Mood(v, next, $"Caught {v.M}'s cold", -4, "tired", 24); Recall(v, next, "story", $"{v.M} would not go to bed, and I caught it too", v.Me, -0.25, 40); }
                return next != null ? $"{v.M} feels worse, and {Life.First(next)} has caught it too" : $"{v.M} feels worse for having kept going";
            }),
            A("ask", (v) => $"Ask {v.O} to come over", "Somebody to look after you, if they can come", (v) => 0.2 + Soc(v) * 0.3 + Fond(v, v.Other) * 0.3, (v) => { Actions.WalkOut(v.World, v.Me); return $"{v.M} has asked {v.O} to come over"; }).Goes("ask").When((v) => v.Other != null).Then(1, 3, (v) =>
            {
                Recall(v, v.Me, "kind", $"{v.O} sat with me when I was ill", v.Other, 0.75, 70);
                Recall(v, v.Other!, "story", $"{v.M} was ill, and let me help", v.Me, 0.4, 48);
                return $"{v.M} has thanked {v.O} for coming over that day";
            }))
        {
            Still = (v) => v.What != "tired" || v.Me.Needs.Energy < 55,
            Past = (v) => $"{v.M} feels better already",
            Waits = 480,
            Errands = new[]
            {
                D("bed", (v) => FreeBed(v) is { } bed ? new Going("piece:" + bed.Id, "Going to bed, ill", 150, v.Me) { Act = "bed", Until = Now(v) + 480 } : null, (v) => { Mood(v, v.Me, "Slept in the daytime", 2, "tired", 10); return $"{v.M} was ill, and slept for a few hours"; },
                    (v) => FreeBed(v) == null ? $"{v.M} wanted to go to bed, and there was no bed free" : $"{v.M} meant to sleep it off, and did not stay in bed"),
                D("ask", (v) => new Going("home:" + v.Me.HomeChunkId, $"Looking after {v.M}", 45, v.Me, v.Other!) { Tone = "kind", Until = Now(v) + 480 }, (v) =>
                {
                    v.Me.Needs.Energy = Needs.ClampNeed(v.Me.Needs.Energy + 30);
                    Tire(v.Other!, 8);
                    if (TakeFood(v, v.Me)) Feed(v.Me, 25);
                    Both(v, v.Me, v.Other!, ("closeness", 9), ("trust", 7), ("friendship", 5));
                    return $"{v.O} came over and looked after {v.M}";
                }, (v) => $"{v.O} could not come over, and {v.M} managed alone"),
            },
        },

        new("keepsake", "Something gone from its place", 1.3, (v) =>
            {
                var kept = v.World.Life?.Family?.Keepsakes.LastOrDefault((item) => item.Holder == v.Me.Id && Today(v) - item.Day >= 2);
                if (kept == null) return null;
                return new(One(v, GrownOf(Neighbours(v)).Where((a) => !BadBlood(v, v.Me, a))), null, $"{Family.NameOf(v.World, kept.From)}'s {kept.What}", $"{kept.From}|{kept.What}");
            },
            (v) => $"{v.M} has kept {v.What} on the same shelf since it came, and looks at it, without quite noticing, most days.",
            (v) => "This morning there is a clean patch in the dust, the shape of it, and nothing else.",
            A("house", "Turn the house out", "An hour, and it will look like a removal. If it is here, it will be found", (v) => 0.3 + Neat(v) * 0.3 + Dil(v) * 0.15, (v) => $"{v.M} has started with the drawers").Goes("search").Then(1, 3, (v) =>
            {
                if (Lost(v) is { } thing && thing.Holder != v.Me.Id && Luck(v, "late", 0.4)) { thing.Holder = v.Me.Id; Mood(v, v.Me, "Back on its shelf", 8, "happy", 36); Recall(v, v.Me, "keepsake", $"Found {v.What} again", null, 0.6, 64); return $"{v.M} has found {v.What}, after all that, in the pocket of a winter coat"; }
                var there = Lost(v)?.Holder == v.Me.Id;
                Recall(v, v.Me, "keepsake", there ? $"Nearly lost {v.What}" : $"I lost {v.What}", null, there ? 0.5 : -0.4, 60);
                return there ? $"{v.M} has moved {v.What} to a better shelf, further from the edge" : $"{v.What} has not turned up. {v.M} has stopped looking, and has not stopped glancing";
            }),
            A("lane", "Ask along the lane", "Less mess, and less sure. People like to be asked", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} has gone to ask {v.O} and the rest whether anybody has seen {v.What}").Goes("asked").When((v) => v.Other != null).Then(1, 3, (v) =>
            {
                if (Luck(v, "hedge", 0.6)) return Off(v, "brings");
                Recall(v, v.Me, "keepsake", $"I lost {v.What}", null, -0.35, 58);
                foreach (var one in Neighbours(v).Take(3)) Feel(v, one, v.Me, ("friendship", 3), ("closeness", 2));
                return $"Nobody has seen {v.What}. Several people have told {v.M} about things of their own that went";
            }),
            A("go", "Let it go", "It was only a thing. It will not come back", (v) => 0.3 - Neat(v) * 0.15, (v) =>
            {
                v.World.Life!.Family!.Keepsakes.RemoveAll((item) => $"{item.From}|{item.What}" == v.Ref);
                Mood(v, v.Me, "A clean patch in the dust", -5, "sad", 30);
                return $"{v.M} dusted the shelf, all of it, and put a jug there";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"I do not need {v.What} to remember by", null, 0.5, 62);
                Mood(v, v.Me, "Moved the jug", 7, "content", 48);
                foreach (var m in v.Me.Memory) if (m.Kind == "grief" && v.Ref!.StartsWith(m.About + "|", StringComparison.Ordinal)) m.Weight = Math.Max(20, (m.Weight ?? 0) - 18);
                return $"{v.M} has moved the jug, and left the shelf empty, and is easier about it than expected";
            }))
        {
            Comes = (v) => { if (Lost(v) is { } thing) thing.Holder = ""; },
            Errands = new[]
            {
                D("search", (v) => new Going("home:" + v.Me.HomeChunkId, $"Turning the house out for {v.What}", 60, v.Me) { Act = "stay", Until = Now(v) + 600 }, (v) =>
                {
                    Tire(v.Me, 8);
                    Life.Untidy(v.World, v.Me.HouseholdId, 25);
                    if (Lost(v) is not { } thing || !Luck(v, "drawer", 0.7)) return $"{v.M} has turned out every drawer in {HomeName(v, v.Me)}, and {v.What} is not in any of them";
                    thing.Holder = v.Me.Id;
                    Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                    return $"{v.M} found {v.What} behind the shelf, a hand's breadth from where it had always been. The rest of the house is on the floor";
                }, (v) => $"{v.M} meant to turn the house out for {v.What}, and the day went"),
                D("asked", (v) => To(v.Me, v.Other!, $"Asking after {v.What}", 15), (v) => { Both(v, v.Me, v.Other!, ("familiarity", 6), ("friendship", 3)); return $"{v.M} has asked {v.O} after {v.What}, and described it, with both hands"; }, (v) => $"{v.M} found nobody in to ask about {v.What}"),
                D("brings", (v) => To(v.Other!, v.Me, $"Bringing {v.M} what was lost", 12) with { Carry = true }, (v) =>
                {
                    if (Lost(v) is { } thing) thing.Holder = v.Me.Id;
                    Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                    Recall(v, v.Me, "kind", $"{v.O} found {v.What} and brought it home", v.Other, 0.75, 70);
                    Both(v, v.Me, v.Other!, ("friendship", 10), ("trust", 10), ("closeness", 5));
                    return $"{v.O} found {v.What} in the hedge by the ferry steps, and brought it to {v.M} wrapped in a clean handkerchief";
                }, (v) => $"{v.O} has {v.What}, and keeps missing {v.M} with it"),
            },
        },

        new("chores", "The state of the kitchen", 1.1, (v) =>
                Life.TidyOf(v.World, v.Me.HouseholdId) < 42 && Neat(v) >= 0.45 && Mates(v).Where((a) => Aging.YearsOf(a) >= 12).OrderBy((a) => Axis(a.Traits.Neatness)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault() is { } other && Axis(other.Traits.Neatness) < Neat(v) ? new(other) : null,
            (v) => $"{HomeName(v, v.Me)} has not been tidied in some time, and it is not {v.M} who minds least.",
            (v) => "There is a pan. " + Say(v.Other, $"{v.O} calls it soaking.", ("teen", $"{v.O} says it is not {v.O}'s pan. Nobody has said whose pan it is."), ("gruff", $"\"It's a pan,\" says {v.O}."), ("old", $"{v.O} says a pan wants time."), ("keen", $"{v.O} is going to do it, and has written it down under six other things."), ("shy", $"{v.O} has seen it, and has hoped that {v.M} had not."), ("wag", $"{v.O} has named it.")),
            A("wash", "Do the kitchen", "Peace, a clean house, and a slow burn", (v) => 0.3 + Neat(v) * 0.25, (v) => $"{v.M} has rolled both sleeves up").Goes("wash").Then(2, 4, (v) =>
            {
                var saw = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (saw) { Life.Untidy(v.World, v.Me.HouseholdId, -25); Feel(v, v.Me, v.Other, ("resentment", -12), ("friendship", 6)); }
                Recall(v, v.Me, "story", saw ? $"{v.O} did the kitchen and said nothing" : $"{v.O} did not notice the kitchen", v.Other, saw ? 0.45 : -0.4, 50);
                return saw ? $"{v.O} has done the kitchen, and is waiting, with great casualness, for {v.M} to notice" : $"{v.O} has asked {v.M} where the pan went";
            }),
            A("rota", "Draw up a rota", "Fair, and it will be read as a remark", (v) => 0.15 + Neat(v) * 0.3 + Dil(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -2));
                return $"{v.M} pinned a rota up at {HomeName(v, v.Me)}, in two colours, with a key";
            }).Then(3, 5, (v) =>
            {
                var held = Axis(v.Other!.Traits.Diligence) > 0.4;
                if (held) Life.Untidy(v.World, v.Me.HouseholdId, -35);
                Both(v, v.Me, v.Other, ("resentment", held ? -8 : 6));
                Recall(v, v.Other, "story", held ? $"{v.M}'s rota works, which is annoying" : $"Under {v.M}'s rota, everything is my day", v.Me, held ? 0.25 : -0.35, 46);
                return held ? $"The rota at {HomeName(v, v.Me)} is holding. {v.O} has asked for a third colour" : $"{v.O} has amended the rota at {HomeName(v, v.Me)} in pencil. Every day is {v.M}'s now";
            }),
            A("say", (v) => $"Say it to {v.O}", "Loud, soon over, and the pan gets washed", (v) => 0.2 + Soc(v) * 0.35, (v) => $"{v.M} has gone to say something to {v.O}").Goes("say").Then(1, 2, (v) =>
            {
                Life.Untidy(v.World, v.Me.HouseholdId, -30);
                Both(v, v.Me, v.Other!, ("resentment", -12), ("closeness", 6), ("respect", 4));
                Recall(v, v.Other!, "story", $"{v.M} said it, and it is said, and the pan is clean", v.Me, 0.25, 48);
                return $"The pan is clean. {v.O} has hung it where {v.M} will see it, like a flag";
            }))
        {
            Still = (v) => Life.TidyOf(v.World, v.Me.HouseholdId) < 60 && v.Other!.HouseholdId == v.Me.HouseholdId,
            Past = (v) => $"Somebody has tidied {HomeName(v, v.Me)}, and {v.M} has nothing to say about it",
            Errands = new[]
            {
                D("wash", (v) => Sink(v, v.Me.HomeChunkId) is { } sink ? At(sink, "Doing the kitchen", 45, v.Me) : null, (v) =>
                {
                    Tire(v.Me, 7);
                    Life.Untidy(v.World, v.Me.HouseholdId, -45);
                    Feel(v, v.Me, v.Other!, ("resentment", 4));
                    Mood(v, v.Me, "A clean kitchen", 5, "content", 24);
                    return $"{v.M} washed the pan. The water was still hot, so {v.M} washed the kitchen";
                }, (v) => $"{v.M} looked at the pan, and the pan won"),
                D("say", (v) => To(v.Me, v.Other!, $"A word with {v.O}, about the pan", 12, "fight"), (v) =>
                {
                    Both(v, v.Me, v.Other!, ("resentment", 6));
                    Reactions.Stage(v.World, "row", v.Me, v.Other!);
                    return Say(v.Other, $"{v.M} told {v.O} about the pan, and then about the towels", ("teen", $"{v.M} told {v.O} about the pan. {v.O} said \"fine\" eleven times"), ("gruff", $"{v.M} told {v.O} about the pan. {v.O} said there had been pans before {v.M} came, and there would be pans after"), ("keen", $"{v.M} told {v.O} about the pan, and {v.O} asked for examples, and got them"));
                }, (v) => $"{v.M} had it all ready to say, and {v.O} was out"),
            },
        },

        new("house_row", "Two at home who are not speaking", 1.4, (v) =>
            {
                var mates = Mates(v).ToList();
                foreach (var a in mates) foreach (var b in mates)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0 && F(v, a, b).Resentment + F(v, b, a).Resentment >= 46) return new(a, b);
                return null;
            },
            (v) => $"{v.O} and {v.T} are at odds, under a roof that lets nothing by.",
            (v) => $"Each of them, separately, has asked {v.M} to say who is right. " + Say(v.Other, $"{v.O} has asked twice.", ("teen", $"{v.O} has asked through the door."), ("child", $"{v.O} has offered {v.M} a sweet for the answer."), ("gruff", $"{v.O} has not so much asked as waited."), ("old", $"{v.O} began in the year {v.O} was born.")),
            A("other", (v) => $"Say {v.O} is", "One friend for it", (v) => 0.15 + Fond(v, v.Other) * 0.6 - Fond(v, v.Third) * 0.3, (v) => Side(v, v.Other!, v.Third!)).Then(2, 4, (v) => Sided(v, v.Other!, v.Third!)),
            A("third", (v) => $"Say {v.T} is", "The other one", (v) => 0.15 + Fond(v, v.Third) * 0.6 - Fond(v, v.Other) * 0.3, (v) => Side(v, v.Third!, v.Other!)).Then(2, 4, (v) => Sided(v, v.Third!, v.Other!)),
            A("neither", "Sit them both down in the kitchen", "An hour of it, and neither will thank you today", (v) => 0.3 + Dil(v) * 0.25 + Soc(v) * 0.15, (v) => $"{v.M} has told {v.O} and {v.T} to be in the kitchen {EveningWord(v)}").Goes("kitchen").Then(1, 3, (v) =>
            {
                var well = F(v, v.Other!, v.Third!).Resentment + F(v, v.Third!, v.Other!).Resentment < 40;
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, well ? "kind" : "story", well ? $"{v.M} said what it was about, and it was" : $"{v.M} thinks it is as simple as that", v.Me, well ? 0.5 : -0.2, 52);
                return well ? $"{v.O} laughed at something {v.T} said, and both looked startled" : $"{v.O} and {v.T} agree about one thing now, and it is {v.M}'s idea of a chat";
            }))
        {
            Still = (v) => v.Other!.HouseholdId == v.Me.HouseholdId && v.Third!.HouseholdId == v.Me.HouseholdId && F(v, v.Other, v.Third).Resentment + F(v, v.Third, v.Other).Resentment >= 30,
            Past = (v) => $"{v.O} and {v.T} have got over it, and nobody has told {v.M} who was right",
            Errands = new[] { D("kitchen", (v) => Round(v, v.Me, "In the kitchen, to have it out", 40, "apology", v.Me, v.Other!, v.Third!), (v) =>
            {
                Learn(v, v.Me, "charisma", 3); Tire(v.Me, 5);
                var well = Luck(v, "kitchen", 0.55 + Skills.Level(v.Me, "charisma") * 0.1);
                Both(v, v.Other!, v.Third!, ("resentment", well ? -32 : 4), ("closeness", 6));
                if (well) Sore(v, v.Other!, v.Third!);
                return well ? $"{v.M} said what it was really about. {v.O} looked at {v.T}, and {v.T} put the kettle on" : $"{v.M} said what it was really about, and {v.O} and {v.T} told {v.M}, together, that it was not";
            }, (v) => $"The three of them were never in the kitchen at once. {Absent(v.Me.HomeChunkId, v.Other!, v.Third!)} saw to that") },
        },

        new("rent", "Rent owing", 1.6, (v) => Arrears(v, v.Me) >= 2 ? new(One(v, GrownOf(Neighbours(v)).Where((a) => Purse(v, a) >= 45 && Warm(v, v.Me, a) >= 24)), null, $"{Math.Ceiling(Arrears(v, v.Me)):0}") : null,
            (v) => $"{Word(Math.Ceiling(Arrears(v, v.Me)))[..1].ToUpperInvariant()}{Word(Math.Ceiling(Arrears(v, v.Me)))[1..]} of rent are owing at {HomeName(v, v.Me)}.",
            (v) => $"The rent agent has written to {v.M}, and would like to know when it will be paid.",
            A("pay", (v) => $"Pay it", "What is owed, out of what there is", (v) => 0.6 + Dil(v) * 0.2, (v) =>
            {
                var owed = Math.Ceiling(Arrears(v, v.Me));
                if (!Pay(v, v.Me, owed)) return Fell($"{v.M} no longer has {Word(owed)}, and the rent is still owing");
                Owe(v, v.Me, 0);
                return $"{v.M} paid the agent {Word(owed)}. Nothing is owing now";
            }).When((v) => Purse(v, v.Me) >= Math.Ceiling(Arrears(v, v.Me))).Then(3, 5, (v) => { Recall(v, v.Me, "story", "Paid the rent that was owing, all of it", null, 0.35, 46); Mood(v, v.Me, "Nothing owing", 6, "content", 30); return Arrears(v, v.Me) > 0 ? $"There is rent owing at {HomeName(v, v.Me)} again" : $"{v.M} is glad to have the rent paid off"; }),
            A("sell", (v) => $"Sell the {ForSale(v)?.Label ?? "best thing"} back to the shop", "The shop pays half of what it cost", (v) => 0.35 + Dil(v) * 0.2, (v) =>
            {
                if (ForSale(v) is not { } sale || !HomePurse.SellBack(v.World, sale)) return Fell($"{v.M} found nothing the shop would buy back");
                Sold(v, v.Me, sale.Marks);
                Mood(v, v.Me, "A gap where it was", -4, "sad", 30);
                return $"{v.M} sold the {sale.Label} back to the shop for {Word(sale.Marks)}";
            }).When((v) => ForSale(v) != null).Then(2, 4, (v) => { Recall(v, v.Me, "story", "Sold what we had saved for, and kept the roof", null, 0.35, 52); return Arrears(v, v.Me) > 0 ? $"{v.M} sold something to help with the rent, and there is still some owing" : $"{v.M} sold something to help with the rent, and nothing is owing now"; }),
            A("talk", "Ask the agent to cut the rent debt", "A walk to the harbour office. The agent may say no", (v) => 0.2 + Soc(v) * 0.4 + Skills.Level(v.Me, "charisma") * 0.08, (v) => $"{v.M} is going to the harbour office to see the rent agent").Goes("agent").Then(3, 5, (v) =>
            {
                var clear = Arrears(v, v.Me) <= 0;
                if (v.Well == true) { Recall(v, v.Me, "story", "The rent agent let me off half of what I owed", null, 0.4, 46); return clear ? $"{v.M} has paid off what was left of the rent" : $"{v.M} has still to pay what is left of the rent"; }
                Recall(v, v.Me, "story", "Asked the rent agent for help, and was told no", null, -0.2, 44);
                return clear ? $"The agent would not help, and {v.M} has paid the rent off anyway" : $"The agent would not help, and {v.M} still owes the rent";
            }),
            A("ask", (v) => $"Ask {v.O} to lend you twenty marks", "It will have to be paid back", (v) => 0.1 + Fond(v, v.Other) * 0.4 + Soc(v) * 0.15, (v) => $"{v.M} has gone to ask {v.O} for twenty marks").Goes("ask").When((v) => v.Other != null && Purse(v, v.Other) >= 20).Then(5, 7, (v) =>
            {
                if (Purse(v, v.Me) >= 20) return Off(v, "back");
                Recall(v, v.Other!, "story", $"{v.M} still has my twenty marks", v.Me, -0.3, 48);
                Feel(v, v.Other!, v.Me, ("trust", -8));
                return $"{v.M} cannot pay {v.O} back yet, and still owes twenty marks";
            }))
        {
            Still = (v) => Arrears(v, v.Me) > 0,
            Past = (v) => $"The rent at {HomeName(v, v.Me)} has been paid",
            Errands = new[]
            {
                D("ask", (v) => To(v.Me, v.Other!, $"To ask {v.O} for a loan", 12), (v) =>
                {
                    if (!Hand(v, v.Other!, v.Me, 20, $"Lent by {v.O}")) return Fell($"{v.M} asked {v.O} for twenty marks, and {v.O} did not have them to lend");
                    Both(v, v.Me, v.Other!, ("closeness", 4), ("trust", 4));
                    return $"{v.O} lent {v.M} twenty marks";
                }, (v) => $"{v.M} never got to ask {v.O} for the money"),
                D("back", (v) => To(v.Me, v.Other!, $"Paying {v.O} back", 10), (v) =>
                {
                    if (!Hand(v, v.Me, v.Other!, 20, $"Back from {v.M}")) return Fell($"{v.M} went to pay {v.O} back, but no longer had the twenty marks. They are still owing");
                    Recall(v, v.Other!, "kind", $"{v.M} paid me back to the mark", v.Me, 0.5, 54);
                    Feel(v, v.Other!, v.Me, ("trust", 10), ("respect", 8));
                    return $"{v.M} paid {v.O} back all twenty marks";
                }, (v) => $"{v.M} meant to pay {v.O} back, and the two of them never met. The twenty marks are still owing"),
                D("agent", (v) => new Going("spot", "To the harbour office, about the rent", 20, v.Me) { Act = "stay", Spot = OFFICE, Until = Now(v) + 2880 }, (v) =>
                {
                    Learn(v, v.Me, "charisma", 2);
                    var owed = Arrears(v, v.Me);
                    if (!Luck(v, "agent", 0.4 + Skills.Level(v.Me, "charisma") * 0.14)) { Mood(v, v.Me, "The agent said no", -5, "tense", 24); return Went($"{v.M} asked the rent agent for help. The agent said no, and {Word(Math.Ceiling(owed))} are still owing", false); }
                    Owe(v, v.Me, Math.Floor(owed / 2));
                    return Went(owed < 2 ? $"The rent agent let {v.M} off what was owing" : $"The rent agent let {v.M} off half. {Word(Math.Floor(owed / 2))} {(Math.Floor(owed / 2) == 1 ? "is" : "are")} still owing", true);
                }, (v) => $"{v.M} never got to the harbour office about the rent") with { Open = (v) => v.World.Clock.Minute is >= 8.5 * 60 and < 19.5 * 60 },
            },
        },

        new("grief_day", "A day that comes round", 1.1, (v) =>
                Commute.AtHome(v.Me) && v.Me.Memory.FirstOrDefault((m) => m.Kind is "grief" or "fond" or "death" && m.About != null && Family.PersonOf(v.World, m.About)?.Died is { } died && Today(v) - died >= 6) is { } gone
                    ? new(One(v, GrownOf(Others(v)).Where((a) => a.Memory.Any((m) => m.Kind is "grief" or "fond" or "death" && m.About == gone.About)))!, null, Family.NameOf(v.World, gone.About), gone.About) : null,
            (v) => $"It is {Tens(Today(v) - (Family.PersonOf(v.World, v.Ref)?.Died ?? Today(v)))} days since {v.What} died.",
            (v) => $"{v.M} has laid one place too many, and is standing there with the fork.",
            A("leave", "Leave the place laid", "And eat with it there", (v) => 0.35 + Fun(v) * 0.05, (v) =>
            {
                Mood(v, v.Me, $"A place laid for {v.What}", 4, "content", 24);
                return $"{v.M} left {v.What}'s place laid, and told it the news";
            }).Then(1, 3, (v) => Lighter(v, $"{v.M} laid the right number this morning, and noticed, and was all right")),
            A("walk", (v) => $"Go to {v.O}, and talk about {v.What}", "Better in company", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} has put the fork down and gone to {v.O}").Goes("walk").When((v) => v.Other != null).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came and talked about {v.What} with me", v.Me, 0.6, 62);
                return Lighter(v, $"{v.O} remembered the end of one of {v.What}'s stories in the middle of the night, and has told {v.M}");
            }),
            A("work", "Put the fork away and scrub something", "The house will be cleaner. So, a little, will the day", (v) => 0.15 + Dil(v) * 0.45, (v) => $"{v.M} has put the fork away and filled a bucket").Goes("scrub").Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", $"Sang while I worked. It was one of {v.What}'s", null, 0.45, 54);
                return Lighter(v, $"{v.M} has caught themselves singing over the washing. It was one of {v.What}'s, and {v.M} got to the end of it");
            }))
        {
            Hours = (17, 20.5),
            Waits = 180,
            Errands = new[]
            {
                D("walk", (v) => To(v.Me, v.Other!, $"To {v.O}, about {v.What}", 35, "confide"), (v) => { Both(v, v.Me, v.Other!, ("closeness", 10), ("friendship", 7), ("trust", 5)); Company(v.Me, 18); return $"{v.M} and {v.O} told each other {v.What} stories, two of them new to one or the other"; }, (v) => $"{v.M} did not find {v.O}, and told {v.What}'s story to the hedge"),
                D("scrub", (v) => Sink(v, v.Me.HomeChunkId) is { } sink ? At(sink, "Scrubbing what was clean", 35, v.Me) : null, (v) => { Tire(v.Me, 7); Life.Untidy(v.World, v.Me.HouseholdId, -30); return $"{v.M} scrubbed the kitchen, including the part that was clean"; }, (v) => $"{v.M} filled a bucket, and sat beside it"),
            },
        },

        new("promise", "Two things in one day", 1.4, (v) =>
            {
                if (Commute.Schedule(v.World, v.Me) is not { } job || !Town.WorkDay(job.Site.CareerId, Today(v)) || v.World.Clock.Minute > job.End - 90 || v.Me.Life?.OffDay == Today(v)) return null;
                // (It runs out before there is another day to do it in.)
                var row = v.World.Life!.Promises.FirstOrDefault((promise) => promise.From == v.Me.Id && promise.Due > Now(v) + 60 && promise.Due < (Today(v) + 1) * 1440 + job.Start && Who(v, promise.To) is { } to && !Working(v, to));
                return row == null ? null : new(Who(v, row.To), null, job.Site.CareerId, $"{row.Due:0}");
            },
            (v) => $"{v.M} told {v.O} \"I'll come by\", and it was to be by {(Word(v) is { } row && Math.Floor(row.Due / 1440) == Today(v) ? "tonight" : "tomorrow morning")}.",
            (v) => $"{v.M} is wanted at the {Life.WorkName(v.What!)} until {Time.FormatClock(Commute.Schedule(v.World, v.Me)?.End ?? 1020)}, and {Boss(v)} counts.",
            A("keep", (v) => $"Leave work, and go to {v.O}", "A day's pay, and a remark from the boss", (v) => 0.3 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.3, (v) => { Actions.WalkOut(v.World, v.Me); if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss - 6); return $"{v.M} has hung up the apron and gone to {v.O}"; }).Goes("keep").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} said they would come, and came", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 6));
                return $"{v.O} has told people that when {v.M} says a thing, you can put the kettle on by it";
            }),
            A("word", "Send word, and ask for two days more", "Work is kept, and so, with luck, is the promise", (v) => 0.35 + Dil(v) * 0.25, (v) =>
            {
                if (Word(v) is { } row) row.Due += 2 * 1440;
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Min(100, book.Boss + 4);
                Wants.Offer(v.World, v.Me, "talk", v.Other!.Id, $"Go and see {v.O}, as promised", true);
                return $"{v.M} sent {v.O} a note, asking for two more days";
            }).Then(2, 3, (v) =>
            {
                var open = Word(v) != null;
                var came = !open && Kept(v);
                Recall(v, v.Other!, "story", came ? $"{v.M} sent a note to say later, and then came" : $"{v.M} sent a note to say later", v.Me, came ? 0.45 : 0.05, 46);
                return open ? $"{v.O} is still waiting for {v.M} to come by" : came ? $"{v.M} came by a little late, as the note said, and {v.O} was glad" : $"{v.M} did not come by after all, and {v.O} has stopped waiting";
            }))
        {
            Still = (v) => Word(v) is { } row && $"{row.Due:0}" == v.Ref && Career(v, v.Me) == v.What,
            Past = (v) => Lapsed(v) ? "The deadline passed. The visit is off" : Kept(v) ? $"{v.M} has been to see {v.O} already, as promised" : Word(v) is not { } row || $"{row.Due:0}" != v.Ref ? $"{v.M}'s promise to {v.O} no longer stands as it did" : $"{v.M} is not wanted at the {Life.WorkName(v.What!)} any more, and has all day to see {v.O}",
            Waits = 240,
            Errands = new[] { D("keep", (v) => To(v.Me, v.Other!, $"To {v.O}, as promised", 40, "confide"), (v) =>
            {
                v.World.Life!.Promises.RemoveAll((row) => row.From == v.Me.Id && row.To == v.Other!.Id);
                Both(v, v.Me, v.Other!, ("trust", 8), ("friendship", 6), ("closeness", 5));
                Recall(v, v.Other!, "kept_promise", $"{v.M} kept their word", v.Me, 0.5, 48);
                return $"{v.M} left the {Life.WorkName(v.What!)} to get on without them, and went to {v.O}, as said";
            }, (v) => $"{v.M} left work for {v.O}, and {v.O} was not to be found. {Boss(v)} was") },
        },

        new("poach", "An offer from another door", 1, (v) =>
            {
                if (Career(v, v.Me) is null) return null;
                var pays = Careers.HourPay(v.World, v.Me);
                var better = Careers.Openings(v.World, v.Me).FirstOrDefault((row) => row.Why.Length == 0 && row.Marks > pays && row.Chance >= 0.5 && row.CareerId != "stall-keeper");
                return better == null ? null : new(null, null, better.CareerId, Career(v, v.Me));
            },
            (v) => $"The {Life.WorkName(v.What!)} is a pair of hands short, and it pays better than the {Life.WorkName(v.Ref!)}.",
            (v) => $"{Careers.CrewOf(v.What!)!.Boss} has let {v.M} know that there is a place there for the asking. {Careers.CrewOf(v.Ref!)?.Boss ?? "The boss"} does not know yet.",
            A("take", "Take it", "Better pay, and strangers to win over", (v) => 0.25 + (1 - Soc(v)) * 0.15 + ((v.Me.Life!.Work?.Boss ?? 0) < 0 ? 0.35 : 0), (v) =>
            {
                Careers.TakeOn(v.World, v.Me, v.What!);
                return $"{v.M} works at the {Life.WorkName(v.What!)} now";
            }).Then(4, 6, (v) =>
            {
                if (Career(v, v.Me) != v.What) { Recall(v, v.Me, "story", $"The {Life.WorkName(v.What!)} did not last", null, -0.2, 46); return $"{v.M} did not stay long at the {Life.WorkName(v.What!)}"; }
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 8); book.Crew = Math.Min(100, book.Crew + 6); }
                Recall(v, v.Me, "story", $"They have given me a hook of my own at the {Life.WorkName(v.What!)}", null, 0.5, 54);
                return $"{v.M} has a coat hook at the {Life.WorkName(v.What!)} with a name over it. {Careers.CrewOf(v.What!)!.Mate} did the lettering";
            }),
            A("use", (v) => $"Mention it to {BossNow(v)}", "It may be worth a raise. It may be taken badly", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                var up = Luck(v, "mention", 0.35 + Skills.Level(v.Me, "charisma") * 0.12 + Math.Max(0, v.Me.Life!.Work?.Boss ?? 0) / 200);
                if (up && Life.Promote(v.World, v.Me)) return $"{v.M} mentioned the offer to {BossNow(v)}, and came out with a better post";
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss + (up ? 8 : -8));
                return up ? $"{BossNow(v)} told {v.M} there was nothing to offer but thanks, and then, unexpectedly, gave them" : $"{BossNow(v)} heard {v.M} out, and asked whether that was a threat or an announcement";
            }).Then(3, 5, (v) =>
            {
                if (Career(v, v.Me) != v.Ref) { Recall(v, v.Me, "story", $"Said I might leave the {Life.WorkName(v.Ref!)}, and did", null, 0.1, 44); return $"{v.M} has left the {Life.WorkName(v.Ref!)} after all"; }
                var good = (v.Me.Life!.Work?.Boss ?? 0) >= 0;
                Recall(v, v.Me, "story", good ? $"{BossNow(v)} asks my opinion now" : $"{BossNow(v)} has not forgotten that I mentioned it", null, good ? 0.4 : -0.35, 50);
                return good ? $"{BossNow(v)} has started asking what {v.M} thinks, and once or twice has waited for the answer" : $"{BossNow(v)} has begun saying \"while you are still with us\" to {v.M}";
            }),
            A("stay", "Say thank you, no", "Less pay, among people who know how you take your tea", (v) => 0.4 + Math.Max(0, v.Me.Life!.Work?.Crew ?? 0) / 150, (v) => $"{v.M} told {Careers.CrewOf(v.What!)!.Boss} no, thank you, and walked home rather taller").Then(2, 4, (v) =>
            {
                if (Career(v, v.Me) != v.Ref) { Recall(v, v.Me, "story", $"Turned the {Life.WorkName(v.What!)} down for a place I no longer have", null, -0.3, 48); return $"{v.M} said no to the {Life.WorkName(v.What!)} to stay where {v.M} was, and is not there any more"; }
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 12); book.Crew = Math.Min(100, book.Crew + 12); }
                Recall(v, v.Me, "story", $"It got back that I had said no to the {Life.WorkName(v.What!)}", null, 0.5, 52);
                return $"It has got back to {BossNow(v)} that {v.M} was asked, and stayed. Nothing was said, but there was a bun";
            }))
        {
            Still = (v) => Career(v, v.Me) == v.Ref && Careers.Openings(v.World, v.Me).Any((row) => row.CareerId == v.What && row.Why.Length == 0),
            Past = (v) => Career(v, v.Me) != v.Ref ? $"{v.M} has changed places since, and the offer was for somebody at the {Life.WorkName(v.Ref!)}" : $"The {Life.WorkName(v.What!)} has found its pair of hands",
        },
    };

    static string Word(string skill) => Skills.Label(skill).ToLowerInvariant();
    static string BossNow(StoryView v) => Career(v, v.Me) is { } at && Careers.CrewOf(at) is { } crew ? crew.Boss : "the boss";
    static string FirstOf(string? name) => (name ?? "Somebody").Split(' ')[0];

    static string Side(StoryView v, Agent with, Agent not)
    {
        Feel(v, with, v.Me, ("friendship", 8), ("trust", 6));
        Feel(v, not, v.Me, ("friendship", -6), ("resentment", 8), ("trust", -4));
        return $"{v.M} said it was {Life.First(with)} who was right. {Life.First(not)} said \"I see\", which was worse";
    }

    static string Sided(StoryView v, Agent with, Agent not)
    {
        Both(v, with, not, ("resentment", -10));
        var still = F(v, with, not).Resentment + F(v, not, with).Resentment >= 40;
        Recall(v, with, "story", $"{v.M} took my part against {Life.First(not)}", v.Me, 0.45, 52);
        Recall(v, not, "story", $"{v.M} took {Life.First(with)}'s side, in our own kitchen", v.Me, -0.4, 54);
        return still ? $"{Life.First(with)} and {Life.First(not)} are where they were, except that {Life.First(with)} now has {v.M} to quote" : $"{Life.First(with)} and {Life.First(not)} have made it up. It is {v.M} that {Life.First(not)} is short with";
    }

    static string Lighter(StoryView v, string line)
    {
        foreach (var m in v.Me.Memory) if (m.Kind == "grief" && m.About == v.Ref) m.Weight = Math.Max(20, (m.Weight ?? 0) - 14);
        Recall(v, v.Me, "story", $"A good day for thinking of {v.What}", null, 0.45, 54);
        return line;
    }

    static Keepsake? Lost(StoryView v) => v.World.Life?.Family?.Keepsakes.FirstOrDefault((item) => $"{item.From}|{item.What}" == v.Ref);
    static string Boss(StoryView v) => Careers.CrewOf(v.What ?? "")?.Boss ?? "The boss";
    /// <summary>Something better than it came with, that the shop would have back: the dearest.</summary>
    static HomeSale? ForSale(StoryView v) => HomePurse.Sellable(v.World, v.Me);
    static bool Since(StoryView v, string kind) => v.Other!.Memory.Any((m) => m.Kind == kind && m.About == v.Me.Id && m.Day * 1440 + m.Minute >= v.Since - 1);
    static bool Lapsed(StoryView v) => Since(v, "broken_promise");
    static bool Kept(StoryView v) => Since(v, "kept_promise");
    /// <summary>In at the harbour office, where the rent agent sits.</summary>
    static readonly Spot OFFICE = new(53.2, 5.2);
    static SimObject? FreeBed(StoryView v) => Makeshift.NoBed(v.World, v.Me) ? null : v.World.Objects.Where((obj) => obj.Kind == "bed" && obj.ChunkId == v.Me.HomeChunkId && obj.Unreachable != true && !ObjectActions.ReservedBy(v.World, obj.Id, v.Me.Id)).OrderBy((obj) => Math.Abs(obj.UseX - v.Me.X) + Math.Abs(obj.UseZ - v.Me.Z)).FirstOrDefault();
    static Promise? Word(StoryView v) => v.World.Life!.Promises.FirstOrDefault((row) => row.From == v.Me.Id && row.To == v.Other?.Id);

    static readonly string[] SINK = { "sink", "counter" };
    static SimObject? Sink(StoryView v, string house) => Piece(v, house, "sink") ?? Piece(v, house, "counter", "table");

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
        cousin.Goals ??= Goals.SeedGoals(cousin, Life.Now(world));
        if (Households.DoorStep(home.HomeChunkId) is { } step) (cousin.X, cousin.Z, cousin.Story) = (step.X, step.Z, 0);
        Life.NoteArrival(world, cousin, home.Id);
        Next(v, "settled", 5, 8);
        return cousin;
    }
}
