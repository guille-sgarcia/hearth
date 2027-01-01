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
        new("relative", "A letter from away", 3, (v) =>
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
            (v) => $"{FirstOf(v.What)}, a cousin of {v.M}'s from across the water, has written. The mill there has shut, and they are out of work. Could they come and stay?",
            A("come", "Write back: come", "One more person in the house, for good if it goes well", (v) => 0.3 + Soc(v) * 0.45, (v) => $"{v.M} wrote back to {FirstOf(v.What)}: you are welcome here").Then(1, 2, (v) =>
            {
                if (Arrive(v) is not { } cousin) return $"{FirstOf(v.What)} has written again to {v.M}, and is not coming after all";
                Mood(v, v.Me, $"{Life.First(cousin)} is here", 6, "happy", 24);
                Errands.Begin(v with { Other = cousin }, "gate");
                return $"{Life.First(cousin)} has arrived, and is moving in at {HomeName(v, v.Me)}";
            }),
            A("money", "Send fifteen marks instead", "It helps them, and nobody moves in", (v) => 0.25 + Dil(v) * 0.2, (v) =>
            {
                if (!Pay(v, v.Me, 15)) return Fell($"{v.M} no longer has fifteen marks to send {FirstOf(v.What)}");
                return $"{v.M} sent {FirstOf(v.What)} fifteen marks";
            }).When((v) => Purse(v, v.Me) >= 15).Then(5, 8, (v) =>
            {
                Recall(v, v.Me, "story", $"{FirstOf(v.What)} wrote to say the fifteen marks got them started", null, 0.5, 54);
                Mood(v, v.Me, "A good letter", 7, "happy", 30);
                foreach (var mate in Mates(v)) Recall(v, mate, "kind", $"{v.M} looks after their own, even from here", v.Me, 0.3, 38);
                return $"{FirstOf(v.What)} has written to thank {v.M}: the fifteen marks helped, and there is work again";
            }),
            A("no", "Say there is no room", "It is not true, and you may feel bad about it", (v) => 0.4 - Soc(v) * 0.3, (v) =>
            {
                Mood(v, v.Me, "Lied to my cousin", -4, "tense", 24);
                return $"{v.M} wrote to {FirstOf(v.What)} that there was no room";
            }).Then(4, 7, (v) =>
            {
                Recall(v, v.Me, "story", $"Told {FirstOf(v.What)} the house was full", null, -0.4, 50);
                return $"{FirstOf(v.What)} has written that it is quite all right. {v.M} still feels bad about it";
            }),
            Hidden("settled", 5, 8, (v) =>
            {
                var cousin = v.World.Agents.FirstOrDefault((agent) => agent.Name == v.What && agent.Life != null);
                if (cousin == null) return $"{FirstOf(v.What)} did not stay on the lane";
                if (cousin.HouseholdId != v.Me.HouseholdId) { Recall(v, cousin, "kind", $"{v.M} took me in when the mill shut", v.Me, 0.8, 78); return $"{Life.First(cousin)} has a home of their own now, and is still grateful to {v.M}"; }
                var easy = Axis(cousin.Traits.Neatness) + Axis(cousin.Traits.Diligence) > 0.9;
                if (easy) Life.Untidy(v.World, v.Me.HouseholdId, -20);
                Both(v, v.Me, cousin, ("familiarity", 8), ("friendship", easy ? 8 : -3), ("resentment", easy ? 0 : 6));
                Recall(v, cousin, "kind", $"{v.M} took me in when the mill shut", v.Me, 0.8, 78);
                Recall(v, v.Me, "story", easy ? $"The house is better with {Life.First(cousin)} in it" : $"{Life.First(cousin)} is not easy to live with", cousin, easy ? 0.5 : -0.35, 52);
                return easy ? $"{Life.First(cousin)} helps keep {HomeName(v, v.Me)} tidy, and {v.M} is glad to have them there" : $"{Life.First(cousin)} is getting on {v.M}'s nerves at {HomeName(v, v.Me)}";
            }))
        {
            Still = (v) => Lodging.BedRoom(v.World, v.Me.HomeChunkId) >= 1,
            Past = (v) => $"There is no bed free at {HomeName(v, v.Me)} any more, so nobody can come to stay",
            Errands = new[] { D("gate", (v) => v.Other == null ? null : new Going("door:" + v.Me.HomeChunkId, $"At the door, to let {v.O} in", 10, v.Me, v.Other) { Until = Now(v) + 300 }, (v) => $"{v.M} was at the door to welcome {v.O}", (v) => $"{v.M} was not at the door when {v.O} arrived") },
        },

        new("illness", "Feeling ill", 0.8, (v) =>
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
            }).Goes("bed").Alone().Then(1, 1, (v) =>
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
            }).Alone().Then(1, 2, (v) =>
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
            A("ask", (v) => Together(v.Me, v.Other) ? $"Ask {v.O} to look after you" : $"Ask {v.O} to come over", "Somebody to look after you, if they can", (v) => 0.2 + Soc(v) * 0.3 + Fond(v, v.Other) * 0.3, (v) => { Actions.WalkOut(v.World, v.Me); return Together(v.Me, v.Other) ? $"{v.M} has asked {v.O} to stay at home and help" : $"{v.M} has asked {v.O} to come over"; }).Goes("ask").When((v) => v.Other != null).Then(1, 3, (v) =>
            {
                Recall(v, v.Me, "kind", $"{v.O} sat with me when I was ill", v.Other, 0.75, 70);
                Recall(v, v.Other!, "story", $"{v.M} was ill, and let me help", v.Me, 0.4, 48);
                return $"{v.M} has thanked {v.O} for the help that day";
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
                    return Together(v.Me, v.Other) ? $"{v.O} looked after {v.M}" : $"{v.O} came over and looked after {v.M}";
                }, (v) => Together(v.Me, v.Other) ? $"{v.O} had no time for it, and {v.M} managed alone" : $"{v.O} could not come over, and {v.M} managed alone"),
            },
        },

        new("keepsake", "Something is missing", 6, (v) =>
            {
                var kept = v.World.Life?.Family?.Keepsakes.LastOrDefault((item) => item.Holder == v.Me.Id && Today(v) - item.Day >= 2);
                if (kept == null) return null;
                return new(One(v, GrownOf(Neighbours(v)).Where((a) => !BadBlood(v, v.Me, a))), null, $"{Family.NameOf(v.World, kept.From)}'s {kept.What}", $"{kept.From}|{kept.What}");
            },
            (v) => $"{v.What} {(Many(v.What) ? "mean" : "means")} a lot to {v.M}.",
            (v) => $"This morning {(Many(v.What) ? "they are not on their" : "it is not on its")} shelf.",
            A("house", "Search the whole house", "An hour's work, and it leaves a mess", (v) => 0.3 + Neat(v) * 0.3 + Dil(v) * 0.15, (v) => { return $"{v.M} is going to search the house for {v.What}"; }).Goes("search").Alone().Then(1, 3, (v) =>
            {
                if (Lost(v) is { } thing && thing.Holder != v.Me.Id && Luck(v, "late", 0.4)) { thing.Holder = v.Me.Id; Mood(v, v.Me, "Back on its shelf", 8, "happy", 36); Recall(v, v.Me, "keepsake", $"Found {v.What} again", null, 0.6, 64); return $"{v.M} has found {v.What} after all, in a coat pocket"; }
                var there = Lost(v)?.Holder == v.Me.Id;
                Recall(v, v.Me, "keepsake", there ? $"Nearly lost {v.What}" : $"I lost {v.What}", null, there ? 0.5 : -0.4, 60);
                return there ? $"{v.M} is glad to have {v.What} back" : $"{v.What} {(Many(v.What) ? "have" : "has")} not turned up, and {v.M} has stopped looking";
            }),
            A("lane", (v) => $"Ask {v.O} about it", "No mess, and somebody else will keep an eye out", (v) => 0.2 + Soc(v) * 0.5, (v) => { return $"{v.M} is going to ask {v.O} about {v.What}"; }).Goes("asked").When((v) => v.Other != null).Then(1, 3, (v) =>
            {
                if (Luck(v, "hedge", 0.6)) return Off(v, "brings");
                Recall(v, v.Me, "keepsake", $"I lost {v.What}", null, -0.35, 58);
                foreach (var one in Neighbours(v).Take(3)) Feel(v, one, v.Me, ("friendship", 3), ("closeness", 2));
                return $"Nobody has found {v.What}";
            }),
            A("go", "Let it go", "No trouble, but you will not get it back", (v) => 0.3 - Neat(v) * 0.15, (v) =>
            {
                v.World.Life!.Family!.Keepsakes.RemoveAll((item) => $"{item.From}|{item.What}" == v.Ref);
                Mood(v, v.Me, "Lost a keepsake", -5, "sad", 30);
                return $"{v.M} decided not to look for {v.What}";
            }).Alone().Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"I do not need {v.What} to remember by", null, 0.5, 62);
                Mood(v, v.Me, "At peace with it", 7, "content", 48);
                foreach (var m in v.Me.Memory) if (m.Kind == "grief" && v.Ref!.StartsWith(m.About + "|", StringComparison.Ordinal)) m.Weight = Math.Max(20, (m.Weight ?? 0) - 18);
                return $"{v.M} has made peace with losing {v.What}";
            }))
        {
            Still = (v) => Lost(v) is { } thing && (thing.Holder == v.Me.Id || thing.Holder == ""),
            Past = (v) => $"{v.What} {(Many(v.What) ? "are" : "is")} with somebody else now",
            Unanswered = (v) => $"{v.What} turned up behind the shelf, without anybody looking",
            Errands = new[]
            {
                D("search", (v) => new Going("home:" + v.Me.HomeChunkId, $"Searching the house for {v.What}", 60, v.Me) { Act = "stay", Until = Now(v) + 600 }, (v) =>
                {
                    Tire(v.Me, 8);
                    Life.Untidy(v.World, v.Me.HouseholdId, 25);
                    Gone(v);
                    if (Lost(v) is not { } thing || !Luck(v, "drawer", 0.7)) return $"{v.M} searched all of {HomeName(v, v.Me)}, and did not find {v.What}";
                    thing.Holder = v.Me.Id;
                    Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                    return $"{v.M} found {v.What} behind the shelf. The house is a mess now";
                }, (v) => $"{v.M} did not get round to searching for {v.What}, which turned up behind the shelf all by {(Many(v.What) ? "themselves" : "itself")}"),
                D("asked", (v) => To(v.Me, v.Other!, $"Asking after {v.What}", 15), (v) => { Gone(v); Both(v, v.Me, v.Other!, ("familiarity", 6), ("friendship", 3)); return $"{v.M} asked {v.O} to look out for {v.What}"; }, (v) => $"{v.M} never got to ask {v.O} about {v.What}, and found {(Many(v.What) ? "them" : "it")} behind the shelf in the end"),
                D("brings", (v) => To(v.Other!, v.Me, $"Bringing {v.M} what was lost", 12) with { Carry = true }, (v) =>
                {
                    if (Lost(v) is { } thing) thing.Holder = v.Me.Id;
                    Mood(v, v.Me, "Back on its shelf", 8, "happy", 36);
                    Recall(v, v.Me, "kind", $"{v.O} found {v.What} and brought it home", v.Other, 0.75, 70);
                    Both(v, v.Me, v.Other!, ("friendship", 10), ("trust", 10), ("closeness", 5));
                    return $"{v.O} found {v.What}, and brought it back to {v.M}";
                }, (v) => { if (Lost(v) is { } thing) thing.Holder = v.Me.Id; return Unasked(v) ? $"Somebody has left {v.What} at {v.M}'s door" : $"{v.O} found {v.What}, and left {(Many(v.What) ? "them" : "it")} at {v.M}'s door"; }),
            },
        },

        new("chores", "The state of the kitchen", 0.8, (v) =>
                Life.TidyOf(v.World, v.Me.HouseholdId) < 42 && Neat(v) >= 0.45 && Mates(v).Where((a) => Aging.YearsOf(a) >= 12).OrderBy((a) => Axis(a.Traits.Neatness)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault() is { } other && Axis(other.Traits.Neatness) < Neat(v) ? new(other) : null,
            (v) => $"{HomeName(v, v.Me)} is a mess, and it bothers {v.M} more than {v.O}.",
            (v) => "The kitchen needs cleaning. " + Say(v.Other, $"\"I'll do it later,\" says {v.O}.", ("teen", $"\"Those aren't even my dishes,\" says {v.O}."), ("gruff", $"\"It'll keep,\" says {v.O}."), ("old", $"\"In my own time,\" says {v.O}."), ("keen", $"\"It's on my list,\" says {v.O}. It is a long list."), ("shy", $"\"I was hoping you hadn't noticed,\" says {v.O}."), ("wag", $"\"Careful, it has started to move,\" says {v.O}.")),
            A("wash", "Clean up yourself", "A clean house and no row, though you may resent it", (v) => 0.3 + Neat(v) * 0.25, (v) => $"{v.M} is going to clean the kitchen").Goes("wash").Then(2, 4, (v) =>
            {
                var saw = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (saw) { Life.Untidy(v.World, v.Me.HouseholdId, -25); Feel(v, v.Me, v.Other, ("resentment", -12), ("friendship", 6)); }
                Recall(v, v.Me, "story", saw ? $"{v.O} cleaned the kitchen this time" : $"{v.O} never even noticed that I had cleaned", v.Other, saw ? 0.45 : -0.4, 50);
                return saw ? $"{v.O} has cleaned the kitchen this time, and {v.M} is pleased" : $"{v.O} never noticed that {v.M} had cleaned up, and {v.M} minds";
            }),
            A("rota", "Make a cleaning rota", "Fair, if they keep to it", (v) => 0.15 + Neat(v) * 0.3 + Dil(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -2));
                return $"{v.M} has made a cleaning rota for {HomeName(v, v.Me)}";
            }).Then(3, 5, (v) =>
            {
                var held = Axis(v.Other!.Traits.Diligence) > 0.4;
                if (held) Life.Untidy(v.World, v.Me.HouseholdId, -35);
                Both(v, v.Me, v.Other, ("resentment", held ? -8 : 6));
                Recall(v, v.Other, "story", held ? $"{v.M}'s rota works, I have to admit" : $"{v.M}'s rota is unfair", v.Me, held ? 0.25 : -0.35, 46);
                return held ? $"The rota is working, and {HomeName(v, v.Me)} is tidier" : $"{v.O} is not keeping to the rota, and {v.M} is annoyed";
            }),
            A("say", (v) => $"Tell {v.O} to clean up", "It means a row, but the house will get cleaned", (v) => 0.2 + Soc(v) * 0.35, (v) => $"{v.M} is going to have a word with {v.O} about the mess").Goes("say").Then(1, 2, (v) =>
            {
                Life.Untidy(v.World, v.Me.HouseholdId, -30);
                Both(v, v.Me, v.Other!, ("resentment", -12), ("closeness", 6), ("respect", 4));
                Recall(v, v.Other!, "story", $"{v.M} told me to clean up, and fair enough", v.Me, 0.25, 48);
                return $"{v.O} has cleaned up, and the row is forgotten";
            }))
        {
            Still = (v) => Life.TidyOf(v.World, v.Me.HouseholdId) < 60 && v.Other!.HouseholdId == v.Me.HouseholdId,
            Past = (v) => Together(v.Me, v.Other) ? $"{HomeName(v, v.Me)} is tidy again" : $"{v.O} does not live at {HomeName(v, v.Me)} any more, and the kitchen is {v.M}'s own to see to",
            Errands = new[]
            {
                D("wash", (v) => Sink(v, v.Me.HomeChunkId) is { } sink ? At(sink, "Cleaning the kitchen", 45, v.Me) : null, (v) =>
                {
                    Tire(v.Me, 7);
                    Life.Untidy(v.World, v.Me.HouseholdId, -45);
                    Feel(v, v.Me, v.Other!, ("resentment", 4));
                    Mood(v, v.Me, "A clean kitchen", 5, "content", 24);
                    return $"{v.M} cleaned the whole kitchen at {HomeName(v, v.Me)}";
                }, (v) => $"{v.M} did not get round to cleaning the kitchen"),
                D("say", (v) => To(v.Me, v.Other!, $"A word with {v.O}, about the mess", 12, "fight"), (v) =>
                {
                    Both(v, v.Me, v.Other!, ("resentment", 6));
                    Reactions.Stage(v.World, "row", v.Me, v.Other!);
                    return $"{v.M} and {v.O} had a row about the mess";
                }, (v) => $"{v.M} never got to speak to {v.O} about the mess"),
            },
        },

        new("house_row", "A quarrel at home", 5, (v) =>
            {
                var mates = Mates(v).ToList();
                foreach (var a in mates) foreach (var b in mates)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0 && F(v, a, b).Resentment + F(v, b, a).Resentment >= 34 && Over(v, a, b) is { } row) return new(a, b, row.Text);
                return null;
            },
            (v) => Over(v, v.Other!, v.Third!) is { } row ? $"{v.O} and {v.T} are at odds. “{row.Text},” says {(v.Other!.Memory.Contains(row) ? v.O : v.T)}." : $"{v.O} and {v.T} are at odds, and they live under one roof.",
            (v) => $"Each of them, separately, has asked {v.M} to say who is right. " + Say(v.Other, $"\"You agree with me, don't you?\" says {v.O}.", ("teen", $"\"Just tell them I'm right,\" says {v.O}."), ("child", $"\"Say it's me! It's me, isn't it?\" says {v.O}."), ("gruff", $"\"Well?\" says {v.O}."), ("old", $"\"I've been right for longer than they have been alive,\" says {v.O}.")),
            A("other", (v) => $"Take {v.O}'s side", "They will thank you, and the other will not", (v) => 0.15 + Fond(v, v.Other) * 0.6 - Fond(v, v.Third) * 0.3, (v) => Side(v, v.Other!, v.Third!)).Then(2, 4, (v) => Sided(v, v.Other!, v.Third!)),
            A("third", (v) => $"Take {v.T}'s side", "They will thank you, and the other will not", (v) => 0.15 + Fond(v, v.Third) * 0.6 - Fond(v, v.Other) * 0.3, (v) => Side(v, v.Third!, v.Other!)).Then(2, 4, (v) => Sided(v, v.Third!, v.Other!)),
            A("neither", "Get them to talk it out", "It may settle the quarrel, and it takes an evening", (v) => 0.3 + Dil(v) * 0.25 + Soc(v) * 0.15, (v) => $"{v.M} has asked {v.O} and {v.T} to talk it out {EveningWord(v)}").Goes("kitchen").Then(1, 3, (v) =>
            {
                var well = v.Well ?? F(v, v.Other!, v.Third!).Resentment + F(v, v.Third!, v.Other!).Resentment < 40;
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, well ? "kind" : "story", well ? $"{v.M} helped us talk it out" : $"{v.M} tried to make us talk it out, and it did not help", v.Me, well ? 0.5 : -0.2, 52);
                return well ? $"{v.O} and {v.T} are getting on again" : $"{v.O} and {v.T} are still at odds";
            }))
        {
            Still = (v) => v.Other!.HouseholdId == v.Me.HouseholdId && v.Third!.HouseholdId == v.Me.HouseholdId && F(v, v.Other, v.Third).Resentment + F(v, v.Third, v.Other).Resentment >= 22,
            Past = (v) => Together(v.Me, v.Other) && Together(v.Me, v.Third) ? $"{v.O} and {v.T} have made it up between them" : $"{v.O} and {v.T} do not live under one roof any more, and {v.M} need not take a side",
            Errands = new[] { D("kitchen", (v) => Round(v, v.Me, "Talking it out at home", 40, "apology", v.Me, v.Other!, v.Third!), (v) =>
            {
                Learn(v, v.Me, "charisma", 3); Tire(v.Me, 5);
                var well = Luck(v, "kitchen", 0.55 + Skills.Level(v.Me, "charisma") * 0.1);
                Both(v, v.Other!, v.Third!, ("resentment", well ? -32 : 4), ("closeness", 6));
                if (well) Sore(v, v.Other!, v.Third!);
                return Went(well ? $"{v.O} and {v.T} talked it out, with {v.M}'s help, and made peace" : $"{v.O} and {v.T} talked it over with {v.M}, and it did not help", well);
            }, (v) => $"The talk did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Third!)} was not there") },
        },

        new("rent", "Rent owing", 5, (v) => Arrears(v, v.Me) >= 2 ? new(One(v, GrownOf(Neighbours(v)).Where((a) => Purse(v, a) >= 45 && Warm(v, v.Me, a) >= 24)), null, $"{(Math.Ceiling(Arrears(v, v.Me))).Written()}") : null,
            (v) => $"{Word(Math.Ceiling(Arrears(v, v.Me)))[..1].ToUpperInvariant()}{Word(Math.Ceiling(Arrears(v, v.Me)))[1..]} of rent {(Math.Ceiling(Arrears(v, v.Me)) == 1 ? "is" : "are")} owing at {HomeName(v, v.Me)}.",
            (v) => $"The rent agent has written to {v.M}, and would like to know when it will be paid.",
            A("pay", (v) => $"Pay it", "What is owed, out of what there is", (v) => 0.6 + Dil(v) * 0.2, (v) =>
            {
                var owed = Math.Ceiling(Arrears(v, v.Me));
                if (!Pay(v, v.Me, owed)) return Fell($"{v.M} no longer has {Word(owed)}, and the rent is still owing");
                Owe(v, v.Me, 0);
                return $"{v.M} paid the agent {Word(owed)}. Nothing is owing now";
            }).When((v) => Purse(v, v.Me) >= Math.Ceiling(Arrears(v, v.Me))).Alone().Then(3, 5, (v) => { Recall(v, v.Me, "story", "Paid the rent that was owing, all of it", null, 0.35, 46); Mood(v, v.Me, "Nothing owing", 6, "content", 30); return Arrears(v, v.Me) > 0 ? $"There is rent owing at {HomeName(v, v.Me)} again" : $"{v.M} is glad to have the rent paid off"; }),
            A("sell", (v) => $"Sell the {ForSale(v)?.Label ?? "best thing"} back to the shop", "The shop pays half of what it cost", (v) => 0.35 + Dil(v) * 0.2, (v) =>
            {
                if (ForSale(v) is not { } sale || !HomePurse.SellBack(v.World, sale)) return Fell($"{v.M} found nothing the shop would buy back");
                Sold(v, v.Me, sale.Marks);
                Mood(v, v.Me, "A gap where it was", -4, "sad", 30);
                return $"{v.M} sold the {sale.Label} back to the shop for {Word(sale.Marks)}";
            }).When((v) => ForSale(v) != null).Alone().Then(2, 4, (v) => { Recall(v, v.Me, "story", "Sold what we had saved for, and kept the roof", null, 0.35, 52); return Arrears(v, v.Me) > 0 ? $"{v.M} sold something to help with the rent, and there is still some owing" : $"{v.M} sold something to help with the rent, and nothing is owing now"; }),
            A("talk", "Ask the agent to cut the rent debt", "A walk to the harbour office. The agent may say no", (v) => 0.2 + Soc(v) * 0.4 + Skills.Level(v.Me, "charisma") * 0.08, (v) => $"{v.M} is going to the harbour office to see the rent agent").Goes("agent").Alone().Then(3, 5, (v) =>
            {
                var clear = Arrears(v, v.Me) <= 0;
                if (v.Well == true) { Recall(v, v.Me, "story", "The rent agent let me off half of what I owed", null, 0.4, 46); return clear ? $"{v.M} has paid off what was left of the rent" : $"{v.M} has still to pay what is left of the rent"; }
                Recall(v, v.Me, "story", "Asked the rent agent for help, and was told no", null, -0.2, 44);
                return clear ? $"The agent would not help, and {v.M} has paid the rent off anyway" : $"The agent would not help, and {v.M} still owes the rent";
            }),
            A("ask", (v) => $"Ask {v.O} to lend you twenty marks", "It will have to be paid back", (v) => 0.1 + Fond(v, v.Other) * 0.4 + Soc(v) * 0.15, (v) => $"{v.M} has gone to ask {v.O} for twenty marks").Asking().Goes("ask").When((v) => v.Other != null && Purse(v, v.Other) >= 20).Then(5, 7, (v) =>
            {
                if (Together(v.Me, v.Other)) return OnePurse(v, "twenty");
                if (Purse(v, v.Me) >= 20) return Off(v, "back");
                Recall(v, v.Other!, "story", $"{v.M} still has my twenty marks", v.Me, -0.3, 48);
                Feel(v, v.Other!, v.Me, ("trust", -8));
                return $"{v.M} cannot pay {v.O} back yet, and still owes twenty marks";
            }))
        {
            Still = (v) => Arrears(v, v.Me) > 0,
            Past = (v) => $"The rent at {HomeName(v, v.Me)} has been paid",
            Unanswered = (v) => $"{v.M} did nothing about it, and the rent at {HomeName(v, v.Me)} is still owing",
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
                }, (v) => $"{v.M} meant to pay {v.O} back, and the two of them never met. The twenty marks are still owing") with { While = (v) => !Together(v.Me, v.Other), Moot = (v) => OnePurse(v, "twenty") },
                D("agent", (v) => new Going("spot", "To the harbour office, about the rent", 20, v.Me) { Act = "stay", Spot = OFFICE, Until = Now(v) + 2880 }, (v) =>
                {
                    Learn(v, v.Me, "charisma", 2);
                    var owed = Arrears(v, v.Me);
                    if (!Luck(v, "agent", 0.4 + Skills.Level(v.Me, "charisma") * 0.14)) { Mood(v, v.Me, "The agent said no", -5, "tense", 24); return Went($"{v.M} asked the rent agent for help. The agent said no, and {Word(Math.Ceiling(owed))} {(Math.Ceiling(owed) == 1 ? "is" : "are")} still owing", false); }
                    Owe(v, v.Me, Math.Floor(owed / 2));
                    return Went(owed < 2 ? $"The rent agent let {v.M} off what was owing" : $"The rent agent let {v.M} off half. {Word(Math.Floor(owed / 2))} {(Math.Floor(owed / 2) == 1 ? "is" : "are")} still owing", true);
                }, (v) => $"{v.M} never got to the harbour office about the rent") with { Open = (v) => v.World.Clock.Minute is >= 8.5 * 60 and < 19.5 * 60 },
            },
        },

        new("grief_day", "Missing somebody", 0.7, (v) =>
                Commute.AtHome(v.Me) && v.Me.Memory.FirstOrDefault((m) => m.Kind is "grief" or "fond" or "death" && m.About != null && Family.PersonOf(v.World, m.About)?.Died is { } died && Today(v) - died >= 6) is { } gone
                    ? new(One(v, GrownOf(Others(v)).Where((a) => a.Memory.Any((m) => m.Kind is "grief" or "fond" or "death" && m.About == gone.About)))!, null, Family.NameOf(v.World, gone.About), gone.About) : null,
            (v) => $"It is {Tens(Today(v) - (Family.PersonOf(v.World, v.Ref)?.Died ?? Today(v)))} days since {v.What} died.",
            (v) => $"{v.M} misses {v.What} very much today.",
            A("leave", (v) => $"Take a quiet moment for {v.What}", "A comfort, and it takes nothing from the day", (v) => 0.35 + Fun(v) * 0.05, (v) =>
            {
                Mood(v, v.Me, $"Remembered {v.What}", 4, "content", 24);
                return $"{v.M} took a quiet moment to remember {v.What}";
            }).Alone().Then(1, 3, (v) => Lighter(v, $"{v.M} is finding it a little easier to be without {v.What}")),
            A("walk", (v) => $"Talk to {v.O} about {v.What}", "It helps to share it, and brings you closer", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} is going to talk to {v.O} about {v.What}").Goes("walk").When((v) => v.Other != null).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came and talked about {v.What} with me", v.Me, 0.6, 62);
                return Lighter(v, $"{v.M} finds it easier to think of {v.What} since talking to {v.O}");
            }),
            A("work", "Keep busy with some cleaning", "A clean house, and something else to think about", (v) => 0.15 + Dil(v) * 0.45, (v) => $"{v.M} is going to clean the kitchen, to keep busy").Goes("scrub").Alone().Then(2, 4, (v) =>
            {
                Recall(v, v.Me, "story", $"Kept busy, and thought of {v.What}", null, 0.45, 54);
                return Lighter(v, $"Keeping busy helped, and {v.M} can think of {v.What} without being so sad");
            }))
        {
            Hours = (17, 20.5),
            Waits = 180,
            Errands = new[]
            {
                D("walk", (v) => To(v.Me, v.Other!, $"To {v.O}, about {v.What}", 35, "confide"), (v) => { Both(v, v.Me, v.Other!, ("closeness", 10), ("friendship", 7), ("trust", 5)); Company(v.Me, 18); return $"{v.M} and {v.O} shared their memories of {v.What}"; }, (v) => $"{v.M} and {v.O} did not get to talk about {v.What}"),
                D("scrub", (v) => Sink(v, v.Me.HomeChunkId) is { } sink ? At(sink, "Cleaning, to keep busy", 35, v.Me) : null, (v) => { Tire(v.Me, 7); Life.Untidy(v.World, v.Me.HouseholdId, -30); return $"{v.M} cleaned the kitchen from top to bottom"; }, (v) => $"{v.M} did not get round to the cleaning"),
            },
        },

        new("promise", "A promise, and a shift", 5, (v) =>
            {
                if (Commute.Schedule(v.World, v.Me) is not { } job || !Town.WorkDay(job.Site.CareerId, Today(v)) || v.World.Clock.Minute > job.End - 90 || v.Me.Life?.OffDay == Today(v)) return null;
                // (It runs out before there is another day to do it in.)
                var row = v.World.Life!.Promises.FirstOrDefault((promise) => promise.From == v.Me.Id && promise.Due > Now(v) + 60 && promise.Due < (Today(v) + 1) * 1440 + job.Start && Who(v, promise.To) is { } to && !Working(v, to));
                return row == null ? null : new(Who(v, row.To), null, job.Site.CareerId, $"{row.Due.Written()}");
            },
            (v) => $"{v.M} told {v.O} \"I'll come by\", and it was to be by {(Word(v) is { } row && Math.Floor(row.Due / 1440) == Today(v) ? "tonight" : "tomorrow morning")}.",
            (v) => $"{v.M} is wanted at the {Life.WorkName(v.What!)} until {Time.FormatClock(Commute.Schedule(v.World, v.Me)?.End ?? 1020)}, and cannot do both.",
            A("keep", (v) => Working(v.Me) ? $"Leave work, and go to {v.O}" : $"Miss work today, and go to {v.O}", "You lose what there was still to earn today, and your boss will not like it", (v) => 0.3 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.3, (v) => { var there = Working(v.Me); Actions.WalkOut(v.World, v.Me); if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss - 6); return there ? $"{v.M} is leaving work early to see {v.O}" : $"{v.M} is not going in to work, and is off to see {v.O} instead"; }).Goes("keep").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} said they would come, and came", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 6));
                return $"{v.O} has told people that {v.M} keeps a promise";
            }),
            A("word", "Ask for two more days", "You keep your shift, and still have to go and see them", (v) => 0.35 + Dil(v) * 0.25, (v) =>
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
            Still = (v) => Word(v) is { } row && $"{row.Due.Written()}" == v.Ref && Career(v, v.Me) == v.What,
            Past = (v) => Lapsed(v) ? "The deadline passed. The visit is off" : Kept(v) ? $"{v.M} has been to see {v.O} already, as promised" : Word(v) is not { } row || $"{row.Due.Written()}" != v.Ref ? $"{v.M}'s promise to {v.O} no longer stands as it did" : $"{v.M} is not wanted at the {Life.WorkName(v.What!)} any more, and has all day to see {v.O}",
            Waits = 240,
            Errands = new[] { D("keep", (v) => To(v.Me, v.Other!, $"To {v.O}, as promised", 40, "confide"), (v) =>
            {
                v.World.Life!.Promises.RemoveAll((row) => row.From == v.Me.Id && row.To == v.Other!.Id);
                Both(v, v.Me, v.Other!, ("trust", 8), ("friendship", 6), ("closeness", 5));
                Recall(v, v.Other!, "kept_promise", $"{v.M} kept their word", v.Me, 0.5, 48);
                return $"{v.M} let work be for the day and went to see {v.O}, as promised";
            }, (v) => $"{v.M} let work be for the day, but did not get to see {v.O}") },
        },

        new("poach", "A better job offer", 1, (v) =>
            {
                if (Career(v, v.Me) is null) return null;
                var pays = Careers.HourPay(v.World, v.Me);
                var better = Careers.Openings(v.World, v.Me).FirstOrDefault((row) => row.Why.Length == 0 && row.Marks > pays && row.Chance >= 0.5 && row.CareerId != "stall-keeper");
                return better == null ? null : new(null, null, better.CareerId, Career(v, v.Me));
            },
            (v) => $"The {Life.WorkName(v.What!)} needs somebody, and it pays better than the {Life.WorkName(v.Ref!)}.",
            (v) => $"{Careers.CrewOf(v.What!)!.Boss} has offered {v.M} the job. {Careers.CrewOf(v.Ref!)?.Boss ?? "The boss"} does not know yet.",
            A("take", "Take the job", "Better pay, among people you do not know yet", (v) => 0.25 + (1 - Soc(v)) * 0.15 + ((v.Me.Life!.Work?.Boss ?? 0) < 0 ? 0.35 : 0), (v) =>
            {
                Careers.TakeOn(v.World, v.Me, v.What!);
                return $"{v.M} works at the {Life.WorkName(v.What!)} now";
            }).Then(4, 6, (v) =>
            {
                if (Career(v, v.Me) != v.What) { Recall(v, v.Me, "story", $"The {Life.WorkName(v.What!)} did not last", null, -0.2, 46); return $"{v.M} did not stay long at the {Life.WorkName(v.What!)}"; }
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 8); book.Crew = Math.Min(100, book.Crew + 6); }
                Recall(v, v.Me, "story", $"I feel at home at the {Life.WorkName(v.What!)}", null, 0.5, 54);
                return $"{v.M} is settling in well at the {Life.WorkName(v.What!)}";
            }),
            A("use", (v) => $"Mention it to {BossNow(v)}", "It may get you a better post, or annoy them", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                var up = Luck(v, "mention", 0.35 + Skills.Level(v.Me, "charisma") * 0.12 + Math.Max(0, v.Me.Life!.Work?.Boss ?? 0) / 200);
                if (up && Life.Promote(v.World, v.Me)) return $"{v.M} told {BossNow(v)} about the offer, and got a better post";
                if (v.Me.Life!.Work is { } book) book.Boss = Math.Max(-100, book.Boss + (up ? 8 : -8));
                return up ? $"{BossNow(v)} could not offer {v.M} more, but was glad to be told" : $"{BossNow(v)} did not like hearing about the offer";
            }).Then(3, 5, (v) =>
            {
                if (Career(v, v.Me) != v.Ref) { Recall(v, v.Me, "story", $"Said I might leave the {Life.WorkName(v.Ref!)}, and did", null, 0.1, 44); return $"{v.M} has left the {Life.WorkName(v.Ref!)} after all"; }
                var good = (v.Me.Life!.Work?.Boss ?? 0) >= 0;
                Recall(v, v.Me, "story", good ? $"{BossNow(v)} thinks more of me since I spoke up" : $"{BossNow(v)} still holds that offer against me", null, good ? 0.4 : -0.35, 50);
                return good ? $"{BossNow(v)} thinks well of {v.M}, and is glad that {v.M} stayed" : $"{BossNow(v)} still holds the offer against {v.M}";
            }),
            A("stay", "Turn it down", "Less pay, among people you know", (v) => 0.4 + Math.Max(0, v.Me.Life!.Work?.Crew ?? 0) / 150, (v) => $"{v.M} told {Careers.CrewOf(v.What!)!.Boss} no, thank you").Then(2, 4, (v) =>
            {
                if (Career(v, v.Me) != v.Ref) { Recall(v, v.Me, "story", $"Turned the {Life.WorkName(v.What!)} down for a place I no longer have", null, -0.3, 48); return $"{v.M} said no to the {Life.WorkName(v.What!)} to stay where {v.M} was, and is not there any more"; }
                if (v.Me.Life!.Work is { } book) { book.Boss = Math.Min(100, book.Boss + 12); book.Crew = Math.Min(100, book.Crew + 12); }
                Recall(v, v.Me, "story", $"They know at work that I turned the {Life.WorkName(v.What!)} down", null, 0.5, 52);
                return $"{BossNow(v)} has heard that {v.M} turned down a better offer, and appreciates it";
            }))
        {
            Still = (v) => Career(v, v.Me) == v.Ref && Careers.Openings(v.World, v.Me).Any((row) => row.CareerId == v.What && row.Why.Length == 0),
            Past = (v) => Career(v, v.Me) != v.Ref ? $"{v.M} has changed jobs since, and the offer no longer stands" : $"The {Life.WorkName(v.What!)} has given the job to somebody else",
        },
    };

    static string Word(string skill) => Skills.Label(skill).ToLowerInvariant();
    static string BossNow(StoryView v) => Career(v, v.Me) is { } at && Careers.CrewOf(at) is { } crew ? crew.Boss : "the boss";
    static string FirstOf(string? name) => (name ?? "Somebody").Split(' ')[0];

    static string OnePurse(StoryView v, string marks) => $"{v.M} and {v.O} share a home and a purse now, and the {marks} marks are nobody's debt any more";

    static string Side(StoryView v, Agent with, Agent not)
    {
        Feel(v, with, v.Me, ("friendship", 8), ("trust", 6));
        Feel(v, not, v.Me, ("friendship", -6), ("resentment", 8), ("trust", -4));
        return $"{v.M} took {Life.First(with)}'s side, and {Life.First(not)} is hurt";
    }

    static string Sided(StoryView v, Agent with, Agent not)
    {
        Both(v, with, not, ("resentment", -10));
        var still = F(v, with, not).Resentment + F(v, not, with).Resentment >= 40;
        Recall(v, with, "story", $"{v.M} took my part against {Life.First(not)}", v.Me, 0.45, 52);
        Recall(v, not, "story", $"{v.M} took {Life.First(with)}'s side against me", v.Me, -0.4, 54);
        return still ? $"{Life.First(with)} and {Life.First(not)} are still at odds" : $"{Life.First(with)} and {Life.First(not)} are getting on better, but {Life.First(not)} minds that {v.M} took sides";
    }

    static string Lighter(StoryView v, string line)
    {
        foreach (var m in v.Me.Memory) if (m.Kind == "grief" && m.About == v.Ref) m.Weight = Math.Max(20, (m.Weight ?? 0) - 14);
        Recall(v, v.Me, "story", $"A good day for thinking of {v.What}", null, 0.45, 54);
        return line;
    }

    /// <summary>Lost, from the moment it is settled what is done about it. (Until then it has only been missed.)</summary>
    static void Gone(StoryView v) { if (Lost(v) is { } thing) thing.Holder = ""; }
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
        var cousin = Lodging.NewPerson(world, home, id, name, Natural.Settle(LookRandom.RandomLook(LookData.CATALOGUE, next, frame), FormattableString.Invariant($"{world.Seed}:{id}")), years, Casting.NatureOf(world, id));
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
