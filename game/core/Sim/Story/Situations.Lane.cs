using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

// Between houses: what neighbours owe each other, say of each other and see through each other's windows.
public static partial class Situations
{
    static StoryAnswer Hidden(string id, double from, double to, Func<StoryView, string> later) => A(id, id, "", (_) => 0, (_) => "").Then(from, to, later).When((_) => false);

    static bool BadBlood(StoryView v, Agent a, Agent b) => Life.FeudOf(v.World, a.Id, b.Id) != "";

    static Situation[] Lane() => new Situation[]
    {
        new("confidence", "A thing told in confidence", 1.3, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind is "confided" or "trusted_with_secret" && m.About != null && Today(v) - m.Day <= 14)) is not { } told || Who(v, told.About) is not { } other) return null;
                var asks = One(v, Others(v).Where((a) => a.Id != other.Id && a.HouseholdId != other.HouseholdId && F(v, a, v.Me).Friendship >= 28 && F(v, a, other).Familiarity >= 18));
                return asks == null ? null : new(other, asks);
            },
            (v) => $"{v.O} told {v.M} something lately, and asked for nothing except that it stay put.",
            (v) => $"{v.T} has guessed the half of it and would like the rest. \"You need only nod,\" says {v.T}.",
            A("keep", "Say there is nothing to tell", "It costs a little with the one who asks", (v) => 0.35 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Third!, v.Me, ("friendship", -3), ("respect", 4));
                return $"{v.M} looked {v.T} in the eye and said there was nothing to tell";
            }).Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 14), ("friendship", 8), ("closeness", 8));
                Recall(v, v.Other!, "kind", $"{v.M} was asked, and said nothing", v.Me, 0.7, 62);
                Mood(v, v.Me, $"{v.O} knows who can be trusted", 6, "happy", 24);
                return $"{v.O} has found out that {v.M} was asked, and that {v.M} said nothing";
            }),
            A("nod", "Nod", "It would be nice to have somebody to say it to", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Third) * 0.25 - Fond(v, v.Other) * 0.4, (v) =>
            {
                Both(v, v.Me, v.Third!, ("closeness", 6), ("friendship", 4));
                Mood(v, v.Me, "Said more than was theirs to say", -4, "tense", 24);
                return $"{v.M} nodded, and then said a good deal more than a nod";
            }).Then(2, 5, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", -26), ("friendship", -12), ("resentment", 20));
                Recall(v, v.Other!, "let_down", $"{v.M} told {v.T} what I said in confidence", v.Me, -0.8, 72);
                Mood(v, v.Other!, "The whole lane has it now", -8, "angry", 30);
                Recall(v, v.Me, "story", $"{v.O} knows it was me who told", v.Other, -0.5, 52);
                return $"What {v.O} told {v.M} came back to {v.O} by way of {v.T}, a little improved in the telling";
            }),
            A("warn", (v) => $"Go and tell {v.O} it is half out", "Awkward, and honest", (v) => 0.2 + Dil(v) * 0.3 + Soc(v) * 0.25, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 6), ("respect", 6));
                Mood(v, v.Other!, "It is half out", -4, "tense", 24);
                return $"{v.M} told {v.O} that {v.T} was getting warm";
            }).Then(1, 3, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("trust", 8), ("familiarity", 8), ("friendship", 5));
                Recall(v, v.Other!, "kind", $"{v.M} came and told me before I heard it elsewhere", v.Me, 0.55, 54);
                Recall(v, v.Third!, "story", $"{v.O} told me the whole of it, over the gate", v.Other, 0.4, 44);
                return $"{v.O} went to {v.T} and said the whole of it out loud. It took four minutes, and nobody died";
            })),

        new("same_evening", "Two friends, one evening", 1.2, (v) =>
            {
                var friends = Neighbours(v).Where((a) => Warm(v, v.Me, a) >= 42 && !BadBlood(v, v.Me, a)).OrderByDescending((a) => Warm(v, v.Me, a)).ThenBy((a) => a.Id, StringComparer.Ordinal).ToList();
                if (friends.Count < 2) return null;
                var second = friends.Skip(1).FirstOrDefault((a) => a.HouseholdId != friends[0].HouseholdId);
                return second == null ? null : new(friends[0], second);
            },
            (v) => $"{v.O} and {v.T} are both fond of {v.M}, and each asked for the same evening without knowing of the other.",
            (v) => $"{v.O} wants company to go through some old things before they are thrown out. {v.T} has cooked, and has already laid two places.",
            A("first", (v) => $"Go to {v.O}", "The other place stays laid", (v) => 0.3 + Fond(v, v.Other) * 0.6, (v) => Choose(v, v.Other!, v.Third!)).Then(2, 4, (v) => LeftOut(v, v.Other!, v.Third!)),
            A("second", (v) => $"Go to {v.T}", "The old things go out unlooked at", (v) => 0.3 + Fond(v, v.Third) * 0.6, (v) => Choose(v, v.Third!, v.Other!)).Then(2, 4, (v) => LeftOut(v, v.Third!, v.Other!)),
            A("both", (v) => $"Carry the supper round to {v.O}'s", "Three at a table set for two. It goes by how those two get on", (v) => 0.15 + Soc(v) * 0.65, (v) =>
            {
                Cheer(v.Me, 12);
                Both(v, v.Me, v.Other!, ("friendship", 4));
                Both(v, v.Me, v.Third!, ("friendship", 4));
                return $"{v.M} walked {v.T}'s supper down the lane under a cloth, to {v.O}'s door, with {v.T} behind it";
            }).Then(2, 4, (v) =>
            {
                if (BadBlood(v, v.Other!, v.Third!) || F(v, v.Other!, v.Third!).Resentment + F(v, v.Third!, v.Other!).Resentment > 60 || Luck(v, "table", 0.2))
                {
                    Both(v, v.Other!, v.Third!, ("resentment", 7), ("familiarity", 4));
                    Recall(v, v.Third!, "story", $"{v.M} sat me down with {v.O}, and it was a long evening", v.Me, -0.3, 44);
                    Recall(v, v.Other!, "story", $"An evening of {v.T}, by courtesy of {v.M}", v.Me, -0.25, 40);
                    return $"{v.O} and {v.T} have each told {v.M}, separately, never to do that again";
                }
                Both(v, v.Other!, v.Third!, ("friendship", 12), ("familiarity", 14), ("closeness", 6));
                Recall(v, v.Other!, "kind", $"{v.M} brought {v.T} round, supper and all", v.Me, 0.55, 54);
                Recall(v, v.Third!, "kind", $"{v.M} found a third chair for me at {v.O}'s", v.Me, 0.55, 54);
                return $"{v.O} and {v.T} have arranged another supper. {v.M} heard of it from the baker, and is only slightly put out";
            })),

        new("peacemaker", "Two who do not speak", 1.2, (v) =>
            {
                foreach (var bond in v.World.Life!.Bonds)
                {
                    if (bond.Feud == "" || bond.A == v.Me.Id || bond.B == v.Me.Id || Who(v, bond.A) is not { } a || Who(v, bond.B) is not { } b) continue;
                    if (Warm(v, v.Me, a) >= 30 && Warm(v, v.Me, b) >= 30) return new(a, b);
                }
                return null;
            },
            (v) => $"{v.O} and {v.T} have not had a civil word for each other in a long while, and {v.M} is on good terms with both.",
            (v) => $"They have started using {v.M} as the post. This morning's message from {v.O} to {v.T} was a single word, and {v.M} would rather not deliver it.",
            A("table", "Sit them both down", "It may mend it, or finish it", (v) => 0.2 + Soc(v) * 0.6, (v) =>
            {
                Tire(v.Me, 5);
                Learn(v, v.Me, "charisma", 2);
                return $"{v.M} asked {v.O} and {v.T} round at the same hour, and told neither about the other";
            }).Then(1, 2, (v) =>
            {
                if (Luck(v, "peace", 0.42 + Skills.Level(v.Me, "charisma") * 0.12))
                {
                    Both(v, v.Other!, v.Third!, ("resentment", -34), ("friendship", 12), ("trust", 8));
                    foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, "kind", $"{v.M} sat us both down until it was said", v.Me, 0.65, 62);
                    Mood(v, v.Me, "They shook hands in my kitchen", 9, "happy", 36);
                    return $"{v.O} and {v.T} shook hands in {v.M}'s kitchen. It turned out neither could say exactly how it had begun";
                }
                Both(v, v.Other!, v.Third!, ("resentment", 8));
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, "story", $"{v.M} got me round there without saying who else was coming", v.Me, -0.4, 50);
                Feel(v, v.Other!, v.Me, ("trust", -6));
                Feel(v, v.Third!, v.Me, ("trust", -6));
                return $"{v.O} saw {v.T} through {v.M}'s window and went home. Now both of them are cross with {v.M}";
            }),
            A("post", "Go on carrying the messages, softened", "Slow and dull. It wears on nobody but the postman", (v) => 0.3 + Dil(v) * 0.35, (v) =>
            {
                Mood(v, v.Me, "Everybody's go-between", -3, "tense", 24);
                return $"{v.M} gave {v.T} the message as \"good morning\"";
            }).Then(4, 6, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("resentment", -14), ("friendship", 4));
                Recall(v, v.Third!, "story", $"{v.O} sends better messages than I had thought", v.Other, 0.3, 40);
                return $"{v.T} has begun to think {v.O} has mellowed. It is all {v.M}'s translation, but it seems to be working";
            }),
            A("out", "Tell them to buy a stamp", "Out of it, and they will both know it", (v) => 0.55 - Soc(v) * 0.4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 5), ("friendship", -2));
                Feel(v, v.Third!, v.Me, ("respect", 5), ("friendship", -2));
                return $"{v.M} told {v.O} and {v.T} that the harbour sells stamps";
            }).Then(3, 5, (v) =>
            {
                var says = Luck(v, "stamp", 0.4);
                if (says) Both(v, v.Other!, v.Third!, ("resentment", -10));
                Recall(v, v.Other!, "story", $"{v.M} told me to buy a stamp", v.Me, says ? 0.2 : -0.2, 40);
                return says ? $"{v.O} did buy a stamp. {v.T} has the letter on the mantel, unopened, but facing the room" : $"{v.O} and {v.T} are still not speaking, and now do it without help";
            })),

        new("loan", "Somebody short of money", 1.4, (v) =>
            {
                if (Purse(v, v.Me) < 40) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => F(v, a, v.Me).Familiarity >= 20 && !BadBlood(v, a, v.Me) && (Arrears(v, a) > 0 || Purse(v, a) < 9)));
                return other == null ? null : new(other, null, $"{Math.Min(30, 10 + Math.Floor(Purse(v, v.Me) / 40) * 5):0}");
            },
            (v) => Arrears(v, v.Other!) > 0 ? $"There is rent owing at {HomeName(v, v.Other!)}, and {v.O} has counted the jar twice." : $"The purse at {HomeName(v, v.Other!)} is down to its lining.",
            (v) => $"{v.O} has come round, admired the curtains, admired them again, and asked {v.M} for {v.What} marks until things pick up.",
            A("lend", (v) => $"Lend the {v.What} marks", "Whether it comes back goes by who they are", (v) => 0.3 + Fond(v, v.Other) * 0.5 + Dil(v) * 0.1, (v) =>
            {
                Pay(v, v.Me, Marks(v));
                Get(v, v.Other!, Marks(v), $"Lent by {v.M}");
                Feel(v, v.Other!, v.Me, ("friendship", 6), ("trust", 6));
                return $"{v.M} lent {v.O} {v.What} marks, and both of them were very offhand about it";
            }).When((v) => Purse(v, v.Me) >= Marks(v)).Then(5, 7, (v) =>
            {
                var good = Axis(v.Other!.Traits.Diligence) * 0.6 + Fond(v, v.Other) * 0.2 + Life.Hash(v.World, v.Id, "repaid") * 0.5 > 0.42;
                if (good && Pay(v, v.Other!, Marks(v)))
                {
                    Get(v, v.Me, Marks(v), $"Back from {v.O}");
                    Both(v, v.Me, v.Other!, ("trust", 12), ("respect", 8));
                    Recall(v, v.Me, "kind", $"{v.O} paid back every mark", v.Other, 0.55, 54);
                    return $"{v.O} brought back the {v.What} marks in an envelope, with a jar of something, and stayed for tea";
                }
                Feel(v, v.Me, v.Other!, ("trust", -14), ("resentment", 12));
                Feel(v, v.Other!, v.Me, ("closeness", -6));
                Recall(v, v.Me, "let_down", $"{v.O} has not said a word about the {v.What} marks", v.Other, -0.55, 58);
                Recall(v, v.Other!, "story", $"I still owe {v.M}, and cross the lane to prove it", v.Me, -0.3, 44);
                return $"{v.O} has started crossing the lane when {v.M} comes along it. The {v.What} marks are not mentioned";
            }),
            A("give", "Give it, and say it is given", "Gone for good, and nobody has to cross the road", (v) => 0.05 + Fond(v, v.Other) * 0.55 + Soc(v) * 0.15 + (Purse(v, v.Me) > 120 ? 0.2 : 0), (v) =>
            {
                Pay(v, v.Me, Marks(v));
                Get(v, v.Other!, Marks(v), $"From {v.M}");
                Mood(v, v.Other!, "Given, not lent", 5, "happy", 24);
                return $"{v.M} gave {v.O} {v.What} marks and would not hear the word loan";
            }).When((v) => Purse(v, v.Me) >= Marks(v)).Then(4, 6, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", 12), ("trust", 12), ("respect", 8), ("closeness", 6));
                Recall(v, v.Other!, "kind", $"{v.M} helped when the jar was empty, and never once brought it up", v.Me, 0.8, 74);
                foreach (var one in Neighbours(v).Where((a) => a.Id != v.Other!.Id).Take(2)) Recall(v, one, "kind", $"{v.O} says {v.M} saw them through", v.Me, 0.35, 38);
                return $"{v.O} is back on their feet, and has told half the lane who it was that helped. {v.M} had asked them not to";
            }),
            A("no", "Say it cannot be done", "Kind or not, it is a no", (v) => 0.55 - Fond(v, v.Other) * 0.5, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -5), ("closeness", -4));
                Mood(v, v.Other!, "Asked, and was told no", -5, "sad", 24);
                return $"{v.M} said no to {v.O}, and then both of them talked about the weather";
            }).Then(3, 5, (v) =>
            {
                var hard = F(v, v.Other!, v.Me).Resentment > 20;
                Feel(v, v.Other!, v.Me, (hard ? "resentment" : "respect", 5));
                Recall(v, v.Other!, "story", hard ? $"{v.M} had it, and said no" : $"{v.M} said no straight out, which is something", v.Me, hard ? -0.45 : 0.15, 48);
                return hard ? $"{v.O} managed without. {v.O} would like it known that it was without" : $"{v.O} got by on soup and overtime, and says no hard feelings, and nearly means it";
            })),

        new("found_purse", "Something under the trestle", 1.1, (v) =>
            {
                var town = v.World.Town;
                if (town == null) return null;
                foreach (var item in town.Events.Where((item) => item.State == "over" && item.HostId == null && item.Kind != "school" && Today(v) - item.Day <= 2 && item.Came.Contains(v.Me.Id)))
                    if (One(v, item.Came.Where((id) => id != v.Me.Id).Select((id) => Who(v, id)).Where((a) => a != null && Grown.Is(a) && a.HouseholdId != v.Me.HouseholdId && Purse(v, a) >= 16)) is { } other) return new(other, null, Happenings.Named(v.World, item));
                return null;
            },
            (v) => $"{v.M} and {v.O} were both at {v.What}, and one of them went home lighter than they came.",
            (v) => $"{v.M} found a purse under a trestle the morning after: fourteen marks, a pressed leaf, and a button {v.M} has seen on {v.O}'s coat.",
            A("back", "Take it round tonight", "Fourteen marks and a leaf", (v) => 0.4 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.2, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 12), ("friendship", 6), ("respect", 8));
                Mood(v, v.Other!, "The leaf was still in it", 6, "happy", 24);
                return $"{v.M} took the purse back to {v.O}, who counted nothing and looked at once for the leaf";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} brought my purse back, leaf and all", v.Me, 0.65, 62);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("familiarity", 6));
                return $"{v.O} came by to say whose leaf it was. It took most of an afternoon, and {v.M} did not mind";
            }),
            A("pin", "Pin up a note: purse found, describe it", "Fair, and a little pointed", (v) => 0.2 + Neat(v) * 0.4, (v) => $"{v.M} pinned up a note by the pavilion: purse found, apply within, describe contents").Then(1, 3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 8), ("trust", 4));
                Recall(v, v.Other!, "story", $"Had to describe my own purse to {v.M}, down to the leaf", v.Me, 0.25, 46);
                return $"Three people described the purse to {v.M}. Only {v.O} knew about the leaf";
            }),
            A("keep", "Keep it", "Nobody saw. Probably", (v) => 0.32 - Dil(v) * 0.3 + (Purse(v, v.Me) < 15 ? 0.35 : 0) - Fond(v, v.Other) * 0.2, (v) =>
            {
                Pay(v, v.Other!, 14);
                Get(v, v.Me, 14, "Found");
                Mood(v, v.Me, "Fourteen marks and a leaf", -4, "tense", 40);
                return $"{v.M} put the fourteen marks in the jar and the leaf, for some reason, in a book";
            }).When((v) => Purse(v, v.Other!) >= 14).Then(3, 6, (v) =>
            {
                if (!Luck(v, "leaf", 0.6))
                {
                    Recall(v, v.Me, "story", $"There is a leaf of {v.O}'s in my book", v.Other, -0.35, 52);
                    return $"{v.O} is still asking along the lane after a lost purse. {v.M} said how annoying that must be";
                }
                Feel(v, v.Other!, v.Me, ("trust", -30), ("friendship", -16), ("resentment", 26));
                Recall(v, v.Other!, "let_down", $"{v.M} had my purse all along", v.Me, -0.85, 74);
                Recall(v, v.Me, "story", $"{v.O} found the leaf in my book", v.Other, -0.6, 60);
                return $"{v.O} borrowed a book from {v.M}, and a pressed leaf fell out of it onto the doorstep between them";
            })),

        new("nobody_came", "A supper with nobody at it", 1.5, (v) =>
            {
                foreach (var item in v.World.Town?.Events ?? new())
                    if (item.State == "over" && item.HostId != null && item.HostId != v.Me.Id && item.Kind is "supper" or "party" or "gathering" && Today(v) - item.Day <= 2 && item.Invited?.Contains(v.Me.Id) == true && item.Came.All((id) => id == item.HostId) && Who(v, item.HostId) is { } host && host.HouseholdId != v.Me.HouseholdId)
                        return new(host, null, Happenings.Named(v.World, item));
                return null;
            },
            (v) => $"{v.O} asked people round, {v.M} among them, and nobody went.",
            (v) => $"The lamp over {v.O}'s table was lit until late. This morning there are six clean plates on the draining board, where anybody passing can see them.",
            A("round", "Go round and be fed now", "A day late, and hungry", (v) => 0.3 + Soc(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) =>
            {
                v.Me.Needs.Hunger = Needs.ClampNeed(v.Me.Needs.Hunger + 30);
                Mood(v, v.Other!, "Somebody came after all", 7, "happy", 24);
                Both(v, v.Me, v.Other!, ("friendship", 7), ("closeness", 5));
                return $"{v.M} went to {v.O}'s a day late, said so, and ate two helpings";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came the day after, and ate the lot", v.Me, 0.65, 62);
                Wants.Offer(v.World, v.Other!, "host", null, "Have people round", true);
                return $"{v.O} is thinking of having people round again. {v.M} has been told to bring the others, by the ear if need be";
            }),
            A("excuse", "Say there was a headache going about", "Six headaches, in six houses", (v) => 0.3 + Fun(v) * 0.15, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", -4));
                return $"{v.M} told {v.O} about the headache. {v.O} asked which side";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} had a headache the night of my supper. So had everybody", v.Me, -0.4, 50);
                Feel(v, v.Other!, v.Me, ("friendship", -5), ("resentment", 6));
                return $"{v.O} has compared headaches along the lane, and found them remarkably alike";
            }),
            A("shame", "Go from door to door about it", "The rest will not thank them for it", (v) => 0.05 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) =>
            {
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id).Take(4)) Feel(v, one, v.Me, ("friendship", -2), ("respect", 3));
                return $"{v.M} went along the lane and mentioned six clean plates at every door";
            }).Then(1, 2, (v) =>
            {
                if (Happenings.HostGathering(v.World, v.Other!.Id, "supper", $"{v.O}'s supper, again") is { } item && item.Invited is { } asked && !asked.Contains(v.Me.Id)) asked.Add(v.Me.Id);
                Recall(v, v.Other!, "kind", $"{v.M} got the whole lane to be ashamed of itself", v.Me, 0.7, 66);
                Feel(v, v.Other!, v.Me, ("friendship", 10), ("trust", 8));
                return $"{v.O}'s supper is on again, and this time people are asking what they can bring";
            })),

        new("rumour", "What is being said", 1.2, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind == "heard" && (m.Slant ?? 0) < -0.05 && m.About != null && m.Heard != null && Today(v) - m.Day <= 6 && Who(v, m.About) != null && Who(v, m.Heard) != null && m.About != v.Me.Id && m.Heard != m.About)) is not { } heard) return null;
                return new(Who(v, heard.About), Who(v, heard.Heard), heard.Text);
            },
            (v) => $"{v.What}. That is what {v.M} was told, at any rate.",
            (v) => $"Now {v.O} has asked {v.M}, straight out, whether people have been saying things. {v.O} has noticed the talk stops.",
            A("tell", (v) => $"Say what was said, and that it was {v.T}", "Honest, and it will be a loud evening", (v) => 0.15 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 9), ("respect", 4));
                Feel(v, v.Other!, v.Third!, ("resentment", 16), ("trust", -12));
                return $"{v.M} told {v.O} what was said, and by whom";
            }).Then(1, 3, (v) =>
            {
                Recall(v, v.Third!, "argument", $"{v.O} came to my door with every word I had said", v.Other, -0.5, 56);
                Recall(v, v.Third!, "story", $"{v.M} told {v.O} it was me", v.Me, -0.45, 52);
                Feel(v, v.Third!, v.Me, ("trust", -12), ("friendship", -6));
                Recall(v, v.Other!, "kind", $"{v.M} told me what the rest would not", v.Me, 0.5, 54);
                return $"{v.O} went to {v.T}'s door and repeated it word for word, which {v.T} says is the unkindest thing anyone has ever done";
            }),
            A("soft", "Say there was something, and it was silly", "Names left out", (v) => 0.35 + Soc(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 3));
                Mood(v, v.Other!, "So there was talk", -3, "tense", 24);
                return $"{v.M} said there had been something, that it was silly, and that it would be about somebody else by Thursday";
            }).Then(3, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} told me it would pass, and it did", v.Me, 0.4, 48);
                Mood(v, v.Other!, "Old news", 4, "content", 24);
                return $"It is Thursday, more or less, and the lane is on to something else. {v.O} looked in on {v.M} to say so";
            }),
            A("stop", (v) => $"Say nothing, and have a word with {v.T}", "It stops at the source, or it does not", (v) => 0.15 + Dil(v) * 0.45, (v) =>
            {
                Feel(v, v.Third!, v.Me, ("friendship", -4), ("respect", 7));
                Feel(v, v.Other!, v.Me, ("trust", -3));
                return $"{v.M} told {v.O} it was nothing, then went and told {v.T} what kind of nothing";
            }).Then(2, 4, (v) =>
            {
                if (Luck(v, "source", 0.6))
                {
                    v.Third!.Memory.RemoveAll((m) => m.Kind == "heard" && m.About == v.Other!.Id && (m.Slant ?? 0) < 0);
                    Feel(v, v.Third!, v.Other!, ("friendship", 5), ("resentment", -8));
                    Recall(v, v.Third!, "story", $"{v.M} was right about the talk", v.Me, 0.25, 44);
                    return $"{v.T} has found one or two good things to say of {v.O}, and has been saying them, with effort";
                }
                Recall(v, v.Third!, "story", $"Was told off by {v.M}, over a bit of talk", v.Me, -0.35, 46);
                return $"{v.T} is no longer talking about {v.O}. {v.T} is talking about {v.M}";
            })),

        new("storm", "The storm over the lane", 1.8, (v) =>
            {
                if (Sky(v) != "storm" || !Commute.AtHome(v.Me)) return null;
                var other = One(v, Neighbours(v).Where((a) => !Commute.AtHome(a) && a.Action?.Type != "shift")) ?? One(v, Neighbours(v).Where((a) => Alone(v, a)));
                return other == null ? null : new(other);
            },
            (v) => "The storm has the lane shut from the harbour end up: water over the road, and the ferry tied.",
            (v) => Commute.AtHome(v.Other!) ? $"There is a lamp going from window to window at {HomeName(v, v.Other!)}. {v.O} is alone there, and one of the shutters has gone." : $"Somebody is out in it, holding a gatepost. {v.M} thinks, from the coat, that it is {v.O}.",
            A("in", "Go out and bring them in", "Wet through, for a certainty", (v) => 0.35 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Tire(v.Me, 14);
                Both(v, v.Me, v.Other!, ("friendship", 9), ("trust", 9), ("familiarity", 8));
                Mood(v, v.Other!, "In out of the storm", 6, "happy", 12);
                return $"{v.M} went out in the storm for {v.O}, and they dripped on the kitchen floor until it blew over";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came out in the storm for me", v.Me, 0.85, 80);
                Feel(v, v.Other!, v.Me, ("closeness", 12), ("trust", 8));
                return $"{v.O} has brought back {v.M}'s towel, washed and ironed. Nobody has ever ironed that towel before";
            }),
            A("lamp", "Put every lamp in the window", "Something to steer by", (v) => 0.4 + Dil(v) * 0.15, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", 3));
                return $"{v.M} put every lamp in the house in the front window, and {v.O} could see it from one end of the lane to the other";
            }).Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M}'s window was lit all through the storm", v.Me, 0.45, 50);
                Feel(v, v.Other!, v.Me, ("friendship", 5), ("familiarity", 6));
                return $"{v.O} says you could see {v.M}'s window from the ferry steps. It was the only thing that stayed where it was";
            }),
            A("bar", "Bar the door and leave it till morning", "Sensible. It will be mentioned", (v) => 0.4 - Fond(v, v.Other) * 0.4 - Soc(v) * 0.1, (v) => $"{v.M} barred the door, and heard the gate go twice, and turned over").Then(1, 3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -7), ("resentment", 8));
                Recall(v, v.Other!, "story", $"{v.M}'s lamp went out as I got to the gate", v.Me, -0.55, 58);
                Mood(v, v.Me, "The gate went twice", -4, "tense", 24);
                return $"{v.O} got home by the hedges, and has told the story in every house but {v.M}'s";
            })),

        new("snow", "Snow on somebody's step", 1.2, (v) =>
            {
                if (Sky(v) != "snow") return null;
                var other = One(v, Neighbours(v).Where((a) => Aging.YearsOf(a) >= 62)) ?? One(v, Neighbours(v).Where((a) => Alone(v, a)));
                return other == null ? null : new(other);
            },
            (v) => "It has snowed over the gates, and nobody has been down the north side since.",
            (v) => $"There are no footprints at {v.O}'s, in or out. {v.M} has a shovel, and has just finished doing {v.M}'s own path, and has just sat down.",
            A("dig", "Get up again", "Tiring, and nobody asked", (v) => 0.25 + Dil(v) * 0.45 + Fond(v, v.Other) * 0.25, (v) =>
            {
                Tire(v.Me, 12);
                Learn(v, v.Me, "fitness", 2);
                Feel(v, v.Other!, v.Me, ("friendship", 8), ("trust", 6));
                return $"{v.M} dug out {v.O}'s gate, and then, since it was there, the next one";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} dug me out before I was up", v.Me, 0.65, 64);
                Get(v, v.Me, 6, $"From {v.O}");
                return $"{v.O} left six marks and a pair of dry socks on {v.M}'s step. The socks fit";
            }),
            A("shout", "Shout across", "A minute, and a warm drink after", (v) => 0.45 + Soc(v) * 0.15, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", 2), ("familiarity", 3));
                return $"{v.M} shouted across to {v.O}, who shouted back, and neither caught a word of it";
            }).Then(1, 2, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} shouted to see if I was alive", v.Me, 0.2, 40);
                return $"It has thawed. What {v.O} had shouted, it turns out, was \"leave it, it's pretty\"";
            })),

        new("newcomer", "New people on the lane", 1.5, (v) =>
            {
                var tree = v.World.Life!.Family;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Family.PersonOf(tree, a.Id)?.Came is { } came && Today(v) - came <= 6 && F(v, v.Me, a).Familiarity < 34 && Family.PersonOf(tree, v.Me.Id)?.Came is not { } own));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} has not been at {HomeName(v, v.Other!)} a week, and knows the lane mostly by its curtains.",
            (v) => $"{v.O} is on the step, reading the label on a tin, with the look of somebody who has packed the opener.",
            A("opener", "Take one round, and stay for the tin", "An hour, well spent", (v) => 0.25 + Soc(v) * 0.6, (v) =>
            {
                Both(v, v.Me, v.Other!, ("familiarity", 16), ("friendship", 10), ("trust", 6));
                v.Me.Needs.Social = Needs.ClampNeed(v.Me.Needs.Social + 14);
                return $"{v.M} went over to {v.O} with a tin opener and came home two hours later without it";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} was the first one over the step, with a tin opener", v.Me, 0.65, 64);
                Feel(v, v.Other!, v.Me, ("closeness", 8), ("trust", 6));
                return $"{v.O} has returned the tin opener, and asked {v.M} who everybody is. {v.M} told them, more or less fairly";
            }),
            A("wave", "Wave", "Friendly, from a distance", (v) => 0.45, (v) =>
            {
                Both(v, v.Me, v.Other!, ("familiarity", 6), ("friendship", 2));
                return $"{v.M} waved to {v.O}, who waved the tin";
            }).Then(4, 6, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} waves", v.Me, 0.2, 38);
                return $"{v.O} and {v.M} have now waved nine times, and are both beginning to feel that somebody should say something";
            }),
            A("window", "Watch from the window a bit longer", "You learn a lot from a removal", (v) => 0.4 - Soc(v) * 0.35, (v) => $"{v.M} stood back from the glass, and counted {v.O}'s chairs").Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -3), ("trust", -3), ("familiarity", 5));
                Recall(v, v.Other!, "story", $"Somebody at {HomeName(v, v.Me)} watches from behind the curtain", v.Me, -0.3, 44);
                return $"{v.O} has remarked, to several people, on the good clear view from {HomeName(v, v.Me)}";
            })),

        new("late_lamp", "A lamp on all night", 1.1, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Alone(v, a) && a.Needs.Social < 48 && F(v, v.Me, a).Familiarity >= 16));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} lives alone, and has not had much company lately.",
            (v) => $"{v.M} was up at three for a glass of water. {v.O}'s lamp was on. It was on the night before, too, and {v.O} was at the table with nothing in front of them.",
            A("knock", "Knock, at a decent hour, about nothing", "Bring something that needs borrowing", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.4, (v) =>
            {
                v.Other!.Needs.Social = Needs.ClampNeed(v.Other.Needs.Social + 22);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("friendship", 6), ("familiarity", 6));
                return $"{v.M} went to {v.O}'s to borrow an egg, and stayed until neither of them remembered the egg";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came for an egg, when I needed somebody to", v.Me, 0.75, 70);
                Feel(v, v.Other!, v.Me, ("trust", 10), ("closeness", 8));
                return $"{v.O}'s lamp went out at eleven last night, and {v.M} was up at three to check";
            }),
            A("rota", "Mention it, quietly, along the lane", "More company. And everybody will know", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id && F(v, a, v.Other!).Friendship >= 24).Take(3)) Wants.Offer(v.World, one, "talk", v.Other!.Id, $"Look in on {v.O}", true);
                return $"{v.M} mentioned {v.O}'s lamp to one or two people, who mentioned it to one or two more";
            }).Then(2, 4, (v) =>
            {
                var proud = Axis(v.Other!.Traits.Sociability) < 0.35;
                Feel(v, v.Other!, v.Me, proud ? ("resentment", 10) : ("friendship", 8));
                Recall(v, v.Other!, proud ? "story" : "kind", proud ? $"{v.M} had the whole lane feeling sorry for me" : $"Somebody has looked in every day, and it was {v.M} who began it", v.Me, proud ? -0.4 : 0.6, 58);
                return proud ? $"{v.O} has had four visitors in three days, all of them just passing, and has asked {v.M} to call them off" : $"{v.O} has had four visitors in three days, all of them just passing. {v.O} has bought more cups";
            }),
            A("leave", "Leave people their lamps", "It may be nothing", (v) => 0.4 - Fond(v, v.Other) * 0.3, (v) => $"{v.M} drank the water, and went back to bed, and lay looking at the ceiling").Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"{v.O}'s lamp was on, and I went back to bed", v.Other, -0.35, 48);
                Mood(v, v.Other!, "Another long night", -5, "sad", 24);
                return $"{v.O}'s lamp is still on at three. {v.M} has stopped getting up for water";
            })),

        new("mend_theirs", "Something broken next door", 1.2, (v) =>
            {
                if (Skills.Level(v.Me, "handiness") < 1 || v.World.Life?.Works is not { Broken.Count: > 0 } works) return null;
                foreach (var (id, _) in works.Broken)
                    if (v.World.Objects.FirstOrDefault((obj) => obj.Id == id) is { } piece && piece.ChunkId != v.Me.HomeChunkId && One(v, GrownOf(Neighbours(v)).Where((a) => a.HomeChunkId == piece.ChunkId && F(v, a, v.Me).Familiarity >= 16)) is { } other) return new(other, null, piece.Id);
                return null;
            },
            (v) => $"The {Bare(v)} at {HomeName(v, v.Other!)} has given out, and {v.M} is known to own a proper screwdriver.",
            (v) => $"{v.O} has not asked. {v.O} has only described the noise it made, twice, and looked at {v.M}'s hands.",
            A("mend", "Go and see to it", "An hour on somebody else's floor", (v) => 0.25 + Dil(v) * 0.35 + Fond(v, v.Other) * 0.35, (v) =>
            {
                Tire(v.Me, 8);
                Learn(v, v.Me, "handiness", 3);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("respect", 8));
                if (v.What != null) Upkeep.Fix(v.World, v.What, 18);
                return $"{v.M} mended the {Bare(v)} at {v.O}'s, and there was only one piece left over";
            }).When((v) => Upkeep.Broken(v.World, v.What)).Then(3, 6, (v) =>
            {
                if (Skills.Level(v.Me, "handiness") < 3 && Luck(v, "over", 0.3))
                {
                    if (v.World.Life?.Works is { } works && v.What != null) works.Worn[v.What] = 70;
                    Recall(v, v.Other!, "story", $"{v.M} mended it, and there was a piece left over", v.Me, 0.15, 46);
                    return $"The {Bare(v)} at {v.O}'s has started making the noise again. {v.M} now knows what the piece was for";
                }
                Recall(v, v.Other!, "kind", $"{v.M} mended the {Bare(v)}, and wanted nothing for it", v.Me, 0.6, 60);
                Get(v, v.Me, 8, $"From {v.O}");
                return $"The {Bare(v)} at {v.O}'s runs better than it did new. {v.O} sent eight marks and would not have them back";
            }),
            A("price", "Name a price", "Fair is fair", (v) => 0.3 + Dil(v) * 0.2 - Fond(v, v.Other) * 0.2, (v) =>
            {
                if (v.What != null) Upkeep.Fix(v.World, v.What, 14);
                if (Pay(v, v.Other!, 12)) Get(v, v.Me, 12, "A mend");
                Learn(v, v.Me, "handiness", 3);
                Feel(v, v.Other!, v.Me, ("respect", 5), ("friendship", -1));
                return $"{v.M} mended the {Bare(v)} for {v.O}, for twelve marks, and wrote it on a card";
            }).When((v) => Upkeep.Broken(v.World, v.What) && Purse(v, v.Other!) >= 12).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} does a good job, and charges for it", v.Me, 0.2, 44);
                Get(v, v.Me, 9, "Another mend");
                return $"{v.O} has shown the card to a cousin, and the cousin had a tap. Nine marks more to {v.M}";
            }),
            A("lend", "Lend the screwdriver", "It is a good screwdriver", (v) => 0.35 + Fun(v) * 0.1, (v) => $"{v.M} lent {v.O} the screwdriver, and explained which end").Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "handiness", 4);
                var back = Axis(v.Other!.Traits.Neatness) > 0.45;
                Feel(v, v.Me, v.Other!, ("trust", back ? 6 : -6));
                Recall(v, v.Me, "story", back ? $"{v.O} brought the screwdriver back clean" : $"{v.O} still has my screwdriver", v.Other, back ? 0.3 : -0.3, 44);
                return back ? $"{v.O} has brought back {v.M}'s screwdriver, cleaned, with a list of questions" : $"{v.O} is getting a good deal of use out of {v.M}'s screwdriver";
            })),

        new("pupil", "Somebody wants to learn", 1, (v) =>
            {
                foreach (var skill in Skills.IDS.OrderByDescending((id) => Skills.Points(v.Me, id)))
                {
                    if (Skills.Level(v.Me, skill) < 2) return null;
                    if (One(v, Others(v).Where((a) => Aging.YearsOf(a) >= 10 && Skills.Level(a, skill) < Skills.Level(v.Me, skill) - 1 && F(v, a, v.Me).Familiarity >= 24 && !BadBlood(v, a, v.Me))) is { } other) return new(other, null, skill);
                }
                return null;
            },
            (v) => $"{v.M} is good at {Craft(v)}, and it has been noticed.",
            (v) => $"{v.O} would like to be shown how, and has already bought the wrong things for it.",
            A("teach", "Show them, properly", "Evenings of it. They may get better than you", (v) => 0.25 + Soc(v) * 0.3 + Dil(v) * 0.2 + Fond(v, v.Other) * 0.2, (v) =>
            {
                Learn(v, v.Other!, v.What!, 6);
                Learn(v, v.Me, v.What!, 1.5);
                Both(v, v.Me, v.Other!, ("familiarity", 6), ("respect", 6), ("friendship", 4));
                return $"{v.M} has begun teaching {v.O} {Craft(v)}, starting with putting most of it back in the shop";
            }).Then(5, 8, (v) =>
            {
                Learn(v, v.Other!, v.What!, 14);
                Recall(v, v.Other!, "kind", $"Everything I know about {Craft(v)}, {v.M} showed me", v.Me, 0.65, 66);
                Recall(v, v.Me, "story", $"{v.O} did it without looking at me for a nod", v.Other, 0.5, 52);
                Mood(v, v.Me, $"{v.O} is coming on", 6, "happy", 24);
                return $"{v.O} did it right the whole way through today, and only then looked round to see if {v.M} had been watching";
            }),
            A("fee", "Teach them, for ten marks", "People listen harder to what they have paid for", (v) => 0.2 + Dil(v) * 0.25 + (Purse(v, v.Me) < 25 ? 0.25 : 0), (v) =>
            {
                if (Pay(v, v.Other!, 10)) Get(v, v.Me, 10, "Lessons");
                Learn(v, v.Other!, v.What!, 8);
                return $"{v.O} paid {v.M} ten marks to be taught {Craft(v)}, and took notes";
            }).When((v) => Grown.Is(v.Other!) && Purse(v, v.Other!) >= 10).Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, v.What!, 6);
                Recall(v, v.Other!, "story", $"Paid {v.M} ten marks, and got twelve marks' worth", v.Me, 0.3, 46);
                return $"{v.O} says {v.M}'s lessons were worth the ten marks, and has offered to say so in writing";
            }),
            A("no", "Say there is a book about it", "There is a book about it", (v) => 0.4 - Soc(v) * 0.25, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -3));
                return $"{v.M} told {v.O} there was a very good book about it";
            }).Then(4, 6, (v) =>
            {
                Learn(v, v.Other!, v.What!, 7);
                var sore = Luck(v, "book", 0.4);
                Recall(v, v.Other!, "story", sore ? $"{v.M} could not spare an evening to show me" : $"{v.M} sent me to a book, and the book was good", v.Me, sore ? -0.3 : 0.2, 44);
                return $"{v.O} has read the book, and has begun, now and then, to correct {v.M}";
            })),

        new("pavilion", "The pavilion roof", 0.6, (v) =>
                v.World.Town is { } town && town.Seen.StormDay > 0 && Today(v) - town.Seen.StormDay <= 5 && Purse(v, v.Me) >= 60 && One(v, GrownOf(Neighbours(v)).Where((a) => Axis(a.Traits.Diligence) >= 0.5)) is { } other ? new(other) : null,
            (v) => "The last storm took a yard of slates off the pavilion, and Wednesdays are now played round a bucket.",
            (v) => $"{v.O} is going from door to door with a tin and a list, and the list is in ink, with names and sums.",
            A("well", "Put in thirty", "First on the list", (v) => 0.1 + Soc(v) * 0.35 + (Purse(v, v.Me) > 150 ? 0.35 : 0), (v) =>
            {
                Pay(v, v.Me, 30);
                Feel(v, v.Other!, v.Me, ("respect", 10), ("friendship", 5));
                return $"{v.M} put thirty marks in {v.O}'s tin, and asked not to be written down, and was";
            }).When((v) => Purse(v, v.Me) >= 30).Then(5, 7, (v) =>
            {
                foreach (var one in GrownOf(Neighbours(v)).Take(6)) { Feel(v, one, v.Me, ("respect", 5), ("friendship", 2)); Recall(v, one, "kind", $"{v.M} put the first of the roof on the pavilion", v.Me, 0.3, 42); }
                Mood(v, v.Me, "A dry pavilion", 7, "happy", 48);
                return $"The pavilion is dry. There is a small brass plate with {v.M}'s name on it, screwed on very slightly crooked";
            }),
            A("some", "Put in five", "A slate, or most of one", (v) => 0.5, (v) =>
            {
                Pay(v, v.Me, 5);
                return $"{v.M} put five marks in the tin. {v.O} wrote it down without any expression at all";
            }).When((v) => Purse(v, v.Me) >= 5).Then(5, 7, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} gave to the roof, along with everybody", v.Me, 0.2, 38);
                return $"The pavilion has its slates back. {v.M} has worked out which one is theirs, and stands under it on Wednesdays";
            }),
            A("hands", "No marks. A day on the ladder", "Hard work, and high up", (v) => 0.1 + Dil(v) * 0.35 + Skills.Level(v.Me, "handiness") * 0.12, (v) =>
            {
                Tire(v.Me, 18);
                Learn(v, v.Me, "handiness", 4);
                Both(v, v.Me, v.Other!, ("friendship", 8), ("respect", 8), ("familiarity", 6));
                return $"{v.M} spent the day on the pavilion roof with {v.O} below, holding the ladder and offering advice";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} put the slates on with their own hands", v.Me, 0.55, 58);
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id).Take(3)) Recall(v, one, "kind", $"{v.M} was up on the pavilion roof all day", v.Me, 0.3, 40);
                return $"It rained all night, and the pavilion floor was dry. {v.M} walked down before breakfast to look at it";
            })),

        new("records", "Music after midnight", 1, (v) =>
            {
                if (v.Me.Traits.NightOwl) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => a.Traits.NightOwl && v.World.Objects.Any((obj) => obj.ChunkId == a.HomeChunkId && ObjectActions.FixtureOf(obj) is "stereo" or "radio")));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} keeps late hours, and owns a record player. {v.M} keeps early ones, and owns a pillow.",
            (v) => $"It is the one with the trumpet again. It has been the one with the trumpet since Sunday.",
            A("ask", "Go over in a coat and ask", "Civil. It is half past twelve", (v) => 0.3 + Dil(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 3), ("familiarity", 5));
                return $"{v.M} went across in a coat and slippers and asked {v.O} about the trumpet";
            }).Then(2, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} came over in slippers, and was decent about it", v.Me, 0.3, 46);
                Both(v, v.Me, v.Other!, ("friendship", 6), ("familiarity", 5));
                Mood(v, v.Me, "A quiet night", 5, "content", 24);
                return $"{v.O} has moved the record player to the back room, and {v.M} has slept, and is almost sorry about the trumpet";
            }),
            A("join", "Go over and listen", "If it cannot be beaten", (v) => 0.05 + Fun(v) * 0.6, (v) =>
            {
                Tire(v.Me, 12);
                Cheer(v.Me, 18);
                Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 6), ("familiarity", 8));
                return $"{v.M} went across to complain, was handed a glass, and heard both sides";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came to complain, and stayed for the other side", v.Me, 0.55, 56);
                Recall(v, v.Me, "story", $"The trumpet, at {v.O}'s, at one in the morning", v.Other, 0.5, 52);
                return $"{v.O} left a record on {v.M}'s step with a note: not before nine. {v.M} has been humming it at work";
            }),
            A("hammer", "Hammer something at six in the morning", "Neighbours, both of you", (v) => 0.25 - Soc(v) * 0.2 + F(v, v.Me, v.Other!).Resentment / 160, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 9), ("friendship", -4));
                Cheer(v.Me, 8);
                return $"{v.M} remembered, at six in the morning, a shelf that wanted hammering";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "argument", $"{v.M} hammers at six, on purpose", v.Me, -0.5, 54);
                Feel(v, v.Me, v.Other!, ("resentment", 7));
                return $"{v.O} has bought a second trumpet record. {v.M} has run out of shelves";
            })),

        new("old_row", "A thing left unsaid", 1.2, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind is "argument" or "offended" or "let_down" && m.About != null && Today(v) - m.Day is >= 3 and <= 30 && Who(v, m.About) != null)) is not { } row) return null;
                var other = Who(v, row.About)!;
                return F(v, v.Me, other).Resentment < 10 ? null : new(other, null, row.Text);
            },
            (v) => $"\"{v.What}\". That was days ago, and {v.M} has gone on having the conversation since, alone, and winning it.",
            (v) => $"There is a letter to {v.O} on the table, in its fourth draft. The first was four pages. This one is six lines.",
            A("send", "Send the six lines", "The best of the four", (v) => 0.35 + Dil(v) * 0.25, (v) =>
            {
                Feel(v, v.Me, v.Other!, ("resentment", -10));
                Mood(v, v.Me, "Said it, in six lines", 5, "content", 24);
                return $"{v.M} put the six lines through {v.O}'s door, and walked away faster than was dignified";
            }).Then(2, 4, (v) =>
            {
                if (Luck(v, "lines", 0.68))
                {
                    Both(v, v.Me, v.Other!, ("resentment", -20), ("friendship", 8), ("trust", 8));
                    Recall(v, v.Other!, "kind", $"{v.M} wrote to me, and meant it", v.Me, 0.5, 58);
                    foreach (var m in v.Me.Memory) if (m.About == v.Other!.Id && m.Kind is "argument" or "offended" or "let_down") m.Slant = (m.Slant ?? 0) * 0.4;
                    return $"{v.O} wrote back to {v.M}. It was five lines, and one of them was sorry";
                }
                Recall(v, v.Me, "story", $"{v.O} never answered my letter", v.Other, -0.4, 50);
                return $"{v.O} has not mentioned the letter. {v.M} saw it through the window, propped against the clock, open";
            }),
            A("go", "Tear it up and go round", "It will be said worse, and to a face", (v) => 0.2 + Soc(v) * 0.5, (v) =>
            {
                Learn(v, v.Me, "charisma", 1.5);
                var well = Luck(v, "face", 0.5 + Skills.Level(v.Me, "charisma") * 0.1);
                Both(v, v.Me, v.Other!, ("resentment", well ? -22 : 8), ("closeness", 4));
                return well ? $"{v.M} went round to {v.O}'s and said it badly, and it was all right" : $"{v.M} went round to {v.O}'s, and they had it all again from the top, with additions";
            }).Then(3, 5, (v) =>
            {
                var well = F(v, v.Other!, v.Me).Resentment < 30;
                Recall(v, v.Other!, well ? "kind" : "argument", well ? $"{v.M} came to the door and said sorry to my face" : $"{v.M} came round to have it out twice", v.Me, well ? 0.55 : -0.5, 56);
                return well ? $"{v.O} and {v.M} are speaking again, a little too politely, like people carrying a wardrobe" : $"{v.O} has asked for nothing more to be said, and has said so to everybody";
            }),
            A("burn", "Burn it", "Four drafts' worth of heat", (v) => 0.4 - Soc(v) * 0.15, (v) =>
            {
                Feel(v, v.Me, v.Other!, ("resentment", -6));
                return $"{v.M} burned all four drafts of the letter to {v.O}, and felt better for about an hour";
            }).Then(4, 6, (v) =>
            {
                Recall(v, v.Me, "story", $"Nodded to {v.O}, and {v.O} nodded back", v.Other, 0.2, 42);
                Both(v, v.Me, v.Other!, ("resentment", -6), ("familiarity", 2));
                return $"{v.M} and {v.O} met at the pump and nodded. It was a good nod. It may be as far as this goes";
            })),

        new("bad_name", "What they say of you", 1.2, (v) =>
            {
                var said = Repute.Of(v.World, v.Me.Id).FirstOrDefault((name) => !name.Good);
                if (said == null) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Warm(v, v.Me, a) >= 26)) ?? One(v, GrownOf(Neighbours(v)));
                return other == null ? null : new(other, null, said.Label);
            },
            (v) => $"\"{v.What}\" is what the lane says of {v.M}, when it says anything.",
            (v) => $"{v.O} let it slip, and then tried to unslip it. {v.M} had not known there was a word for it.",
            A("mend", "Go and be otherwise", "A week of it, at every door", (v) => 0.3 + Dil(v) * 0.4, (v) =>
            {
                Tire(v.Me, 6);
                foreach (var one in Neighbours(v).Take(5)) Feel(v, one, v.Me, ("friendship", 3), ("resentment", -4));
                return $"{v.M} has set about being the opposite of \"{Low(v.What ?? "")}\", at every door on the lane, beginning with {v.O}'s";
            }).Then(5, 7, (v) =>
            {
                foreach (var one in Neighbours(v))
                {
                    foreach (var m in one.Memory) if (m.About == v.Me.Id && (m.Slant ?? 0) < 0) m.Weight = (m.Weight ?? 0) * 0.6;
                    Feel(v, one, v.Me, ("friendship", 3), ("trust", 3));
                }
                Recall(v, v.Other!, "kind", $"{v.M} heard what was said, and did something about it", v.Me, 0.5, 56);
                return $"People have begun to say that {v.M} has changed. {v.O} says {v.M} was always like that, and nobody looked";
            }),
            A("laugh", "Have it put on a sign", "It is hard to whisper a thing that is on a gate", (v) => 0.05 + Fun(v) * 0.6, (v) =>
            {
                Cheer(v.Me, 14);
                Learn(v, v.Me, "charisma", 2);
                return $"{v.M} has painted \"{v.What}\" on a board and hung it on the gate of {HomeName(v, v.Me)}";
            }).Then(3, 5, (v) =>
            {
                foreach (var one in Neighbours(v).Take(6)) { Feel(v, one, v.Me, ("friendship", 4), ("respect", 3)); one.Memory.RemoveAll((m) => m.Kind == "heard" && m.About == v.Me.Id && (m.Slant ?? 0) < 0); }
                Recall(v, v.Other!, "story", $"{v.M} hung it on the gate, bold as brass", v.Me, 0.45, 52);
                return $"The board on {v.M}'s gate has become a landmark. Nobody can say the thing with a straight face any more";
            }),
            A("sulk", "Stay in", "If that is what they think", (v) => 0.4 - Soc(v) * 0.2, (v) =>
            {
                Mood(v, v.Me, "If that is what they think", -7, "sad", 40);
                return $"{v.M} went home and shut the door, not loudly";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Me, "story", $"{v.O} came round when I had shut the door", v.Other, 0.45, 54);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("trust", 5));
                return $"{v.O} went round to {v.M}'s with an apology and a cake, and was let in for the cake";
            })),

        new("two_cooks", "Two cooks, one table", 1, (v) =>
            {
                if (Skills.Level(v.Me, "cooking") < 2) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Skills.Level(a, "cooking") >= 2));
                return other == null ? null : new(other);
            },
            (v) => $"{v.M} and {v.O} can both cook, and the lane has been careless enough to say so in front of each.",
            (v) => $"There is to be a pie table at the Saturday market. {v.O} has entered, with a pie, and is being very gracious about whether {v.M} will.",
            A("enter", "Enter", "One of them will win, and both will know it", (v) => 0.3 + Dil(v) * 0.25 + Fun(v) * 0.2, (v) =>
            {
                Learn(v, v.Me, "cooking", 4);
                Tire(v.Me, 5);
                return $"{v.M} has entered the pie table against {v.O}, and has bought butter in a quantity that was remarked on";
            }).Then(2, 5, (v) =>
            {
                var mine = Skills.Points(v.Me, "cooking") + Life.Hash(v.World, v.Id, "pie") * 34 > Skills.Points(v.Other!, "cooking") + Life.Hash(v.World, v.Id, "their pie") * 34;
                var (up, down) = mine ? (v.Me, v.Other!) : (v.Other!, v.Me);
                Get(v, up, 15, "The pie table");
                Life.AddMoodlet(v.World, up, "story-pie", "First at the pie table", 10, "happy", 2880);
                foreach (var one in GrownOf(Others(v)).Where((a) => a.Id != v.Other!.Id).Take(4)) Recall(v, one, "meal", $"{Life.First(up)} cooked us the pie that won", up, 0.4, 44);
                Recall(v, down, "story", $"Second to {Life.First(up)}, by a crust", up, Axis(down.Traits.Sociability) > 0.5 ? 0.15 : -0.35, 52);
                Feel(v, down, up, ("respect", 8));
                return $"{Life.First(up)}'s pie took the table, by one vote. {Life.First(down)} had {(mine ? "voted" : "also voted")} for {Life.First(up)}'s, and wishes that known";
            }),
            A("share", "Suggest one pie between them", "Two recipes in it", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Other) * 0.2, (v) =>
            {
                Both(v, v.Me, v.Other!, ("friendship", 7), ("familiarity", 7), ("closeness", 4));
                Learn(v, v.Me, "cooking", 3);
                Learn(v, v.Other!, "cooking", 3);
                return $"{v.M} and {v.O} spent an evening over one pie, disagreeing about nutmeg";
            }).Then(2, 5, (v) =>
            {
                Get(v, v.Me, 8, "Half a prize");
                Get(v, v.Other!, 7, "Half a prize");
                Recall(v, v.Other!, "kind", $"{v.M} and I took the pie table between us", v.Me, 0.6, 60);
                Recall(v, v.Me, "story", $"One pie, with {v.O}, and the nutmeg was right", v.Other, 0.55, 56);
                return $"The pie with two cooks won. Each of them has quietly told people about the nutmeg";
            }),
            A("judge", "Stay out and offer to judge", "Everyone will be watching the face", (v) => 0.3 + Neat(v) * 0.15, (v) => $"{v.M} said that somebody ought to judge, and that it had better be somebody who knew").Then(2, 5, (v) =>
            {
                var fair = Dil(v) > 0.4;
                Get(v, v.Other!, 15, "The pie table");
                Feel(v, v.Other!, v.Me, fair ? ("respect", 9) : ("resentment", 7));
                Recall(v, v.Other!, "story", fair ? $"{v.M} judged my pie, and was fair about the crust" : $"{v.M} gave me first, and a remark about the crust", v.Me, fair ? 0.4 : -0.3, 50);
                return fair ? $"{v.M} gave {v.O} the pie table, and gave reasons, and the reasons were taken down" : $"{v.M} gave {v.O} the pie table, along with a remark about the crust that has travelled further than the pie";
            })),
    };

    static double Marks(StoryView v) => double.TryParse(v.What, out var marks) ? marks : 10;
    static string Bare(StoryView v) => v.World.Objects.FirstOrDefault((obj) => obj.Id == v.What) is { } piece ? Upkeep.Bare(piece) is var name && name.Contains(' ') ? name[(name.IndexOf(' ') + 1)..] : Upkeep.Bare(piece) : "thing";
    static string Craft(StoryView v) => v.What switch { "cooking" => "cooking", "charisma" => "talking to people", "writing" => "writing", "logic" => "working things out", "handiness" => "mending", "gardening" => "growing things", "music" => "singing", "painting" => "painting", "fitness" => "keeping fit", _ => "it" };

    static string Choose(StoryView v, Agent to, Agent not)
    {
        Both(v, v.Me, to, ("friendship", 6), ("closeness", 6));
        Feel(v, not, v.Me, ("friendship", -4));
        v.Me.Needs.Social = Needs.ClampNeed(v.Me.Needs.Social + 12);
        return $"{v.M} spent the evening with {Life.First(to)}, and sent word to {Life.First(not)}";
    }

    static string LeftOut(StoryView v, Agent went, Agent left)
    {
        Recall(v, went, "kind", $"{v.M} gave me the evening when it was wanted", v.Me, 0.5, 54);
        var hurt = Axis(left.Traits.Sociability) > 0.45 || F(v, left, v.Me).Closeness > 45;
        if (hurt) Feel(v, left, v.Me, ("closeness", -6), ("resentment", 5));
        Recall(v, left, "story", hurt ? $"{v.M} went to {Life.First(went)}'s instead" : $"{v.M} could not come, and said so in time", v.Me, hurt ? -0.4 : 0.15, 48);
        return hurt ? $"{Life.First(left)} has asked {v.M} how {Life.First(went)} is keeping. It was a perfectly ordinary question, put twice" : $"{Life.First(left)} has asked {v.M} for another evening, and has written it down this time";
    }
}
