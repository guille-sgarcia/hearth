using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

// Between two people, and between two children. Everything romantic asks the one gate (LifeStages.RomanceFits, Grown).
public static partial class Situations
{
    /// <summary>The romance between two of them, if there is one and there may be.</summary>
    static string Tie(StoryView v, Agent a, Agent b) => LifeStages.RomanceFits(v.World, a, b) ? Life.RomanceOf(v.World, a.Id, b.Id) : "";

    static IEnumerable<Agent> Romance(StoryView v, params string[] kinds) => Others(v).Where((a) => kinds.Contains(Tie(v, v.Me, a)));

    static Situation[] Heart() => new Situation[]
    {
        new("note", "A note with no name", 1.3, (v) =>
            {
                var other = One(v, Romance(v, "attracted").Where((a) => F(v, a, v.Me).Attraction >= F(v, v.Me, a).Attraction && a.HouseholdId != v.Me.HouseholdId && Life.PartnerOf(v.World, v.Me.Id) == null && Life.PartnerOf(v.World, a.Id) == null));
                return other == null ? null : new(other);
            },
            (v) => $"Somebody on the lane has a soft spot for {v.M}, and has gone and written it down.",
            (v) => $"It came under the door: four lines, no name, and a full stop so firm it went through the paper. {v.M} has an idea about the hand.",
            A("answer", "Leave an answer under the pavilion bench", "It said that was where", (v) => 0.2 + Fun(v) * 0.35 + F(v, v.Me, v.Other!).Attraction / 160, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("attraction", 6), ("closeness", 5));
                Mood(v, v.Me, "Four lines, no name", 6, "flirty", 24);
                return $"{v.M} left an answer under the bench, and then walked past the bench eleven times";
            }).Then(1, 3, (v) =>
            {
                if (!LifeStages.RomanceFits(v.World, v.Me, v.Other!) || Life.PartnerOf(v.World, v.Me.Id) != null || Life.PartnerOf(v.World, v.Other!.Id) != null) return "";
                Both(v, v.Me, v.Other!, ("attraction", 10), ("friendship", 8), ("closeness", 8), ("trust", 5));
                Recall(v, v.Other!, "story", $"{v.M} answered", v.Me, 0.7, 66);
                Recall(v, v.Me, "story", $"It was {v.O}, all along", v.Other, 0.6, 62);
                Wants.Offer(v.World, v.Other!, "date", v.Me.Id, $"Say it to {v.M} out loud", true);
                return $"{v.O} was sitting on the bench when {v.M} went by for the twelfth time, and moved up";
            }),
            A("ask", "Show it to people and ask whose hand it is", "Somebody will go scarlet", (v) => 0.05 + Soc(v) * 0.35 - Fond(v, v.Other) * 0.2, (v) =>
            {
                Mood(v, v.Other!, "Everybody has read it", -8, "sad", 24);
                return $"{v.M} took the note along the lane to ask about the handwriting";
            }).Then(1, 3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("attraction", -22), ("resentment", 14), ("trust", -10));
                Recall(v, v.Other!, "let_down", $"{v.M} read it out at the pump", v.Me, -0.7, 66);
                return $"{v.O} has changed the way they cross a seven, a day too late";
            }),
            A("keep", "Put it in a book", "Say nothing, and wait", (v) => 0.45 - Soc(v) * 0.15, (v) =>
            {
                Mood(v, v.Me, "Four lines, no name", 4, "content", 40);
                return $"{v.M} put the note in a book, and has read a good deal of the book since";
            }).Then(4, 6, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("attraction", -4), ("closeness", 3));
                Recall(v, v.Other!, "story", $"{v.M} never said a word about the note", v.Me, -0.1, 44);
                Recall(v, v.Me, "story", $"I think it was {v.O}", v.Other, 0.35, 50);
                return $"{v.O} asked {v.M}, very casually, whether the post had been reliable lately";
            })),

        new("ex", "Somebody you used to know by heart", 1.3, (v) =>
            {
                var other = One(v, Romance(v, "ex"));
                return other == null ? null : new(other, Life.PartnerOf(v.World, v.Me.Id) is { } with ? Who(v, with) : null);
            },
            (v) => $"{v.M} and {v.O} were together once, and it is a short lane.",
            (v) => v.Third != null ? $"{v.O} has asked to talk. Only that. {v.T} was in the room when the note came, and is being extremely calm." : $"{v.O} has asked to talk. Only that. {v.M} has read the note standing up, and then sitting down.",
            A("meet", "Meet, on the Green, in daylight", "Some things want finishing", (v) => 0.3 + Soc(v) * 0.3, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -12), ("familiarity", 2));
                if (v.Third != null) Feel(v, v.Third, v.Me, ("trust", -4));
                return $"{v.M} met {v.O} on the Green, on two benches, and they talked across the gap";
            }).Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -14), ("friendship", 10), ("trust", 6));
                Recall(v, v.Other!, "kind", $"{v.M} let me say it, at last", v.Me, 0.5, 60);
                Recall(v, v.Me, "story", $"{v.O} and I can stand in the same queue now", v.Other, 0.4, 54);
                if (v.Third != null) Recall(v, v.Third, "story", $"{v.M} went to talk to {v.O}, and came home", v.Me, 0.15, 44);
                return $"{v.O} and {v.M} stood in the same queue today and discussed the price of eggs. It has taken them this long";
            }),
            A("tell", (v) => $"Show {v.T} the note, and go together", "Nothing hidden. Three on two benches", (v) => 0.35 + Dil(v) * 0.25 + Fond(v, v.Third) * 0.2, (v) =>
            {
                Feel(v, v.Third!, v.Me, ("trust", 14), ("closeness", 6));
                return $"{v.M} gave {v.T} the note to read, and {v.T} read it, and fetched both coats";
            }).When((v) => v.Third != null).Then(2, 4, (v) =>
            {
                Recall(v, v.Third!, "kind", $"{v.M} showed me {v.O}'s note before I could wonder", v.Me, 0.65, 66);
                Both(v, v.Me, v.Other!, ("resentment", -10));
                Both(v, v.Third!, v.Other!, ("familiarity", 10), ("resentment", -4));
                Recall(v, v.Other!, "story", $"{v.M} brought {v.T}. It was better, in the end", v.Me, 0.15, 48);
                return $"{v.T} and {v.O} have discovered a shared opinion of {v.M}'s singing, and {v.M} is not sure this was the idea";
            }),
            A("no", "No", "It is a whole answer", (v) => 0.35 + F(v, v.Me, v.Other!).Resentment / 160, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 4));
                if (v.Third != null) Feel(v, v.Third, v.Me, ("trust", 5));
                return $"{v.M} sent {v.O}'s note back with one word on it";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} sent my own note back to me", v.Me, -0.35, 52);
                Recall(v, v.Me, "story", $"Said no to {v.O}, and slept", v.Other, 0.2, 44);
                return $"{v.O} has moved to the other end of the pavilion on Wednesdays, and seems to like the sound better there";
            })),

        new("jealous", "Someone asks you to choose a little", 1.2, (v) =>
            {
                if (Life.PartnerOf(v.World, v.Me.Id) is not { } id || Who(v, id) is not { } partner) return null;
                var friend = One(v, GrownOf(Others(v)).Where((a) => a.Id != id && !SocialModel.IsKin(v.World, a.Id, v.Me.Id) && LifeStages.RomanceFits(v.World, v.Me, a) && (Warm(v, v.Me, a) >= 50 || F(v, a, v.Me).Attraction >= 34)));
                return friend == null ? null : new(partner, friend);
            },
            (v) => $"{v.M} and {v.T} are often together, and laugh in the same places. {v.O} has noticed which places.",
            (v) => $"\"It is only that you come home so cheerful,\" says {v.O}, folding something that was folded already.",
            A("less", (v) => $"See less of {v.T}", "One of them eased, and one of them not told why", (v) => 0.25 + Fond(v, v.Other) * 0.3 - Fond(v, v.Third) * 0.2, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 6), ("closeness", 6), ("resentment", -8));
                Feel(v, v.Third!, v.Me, ("friendship", -6), ("closeness", -8));
                return $"{v.M} has been busy, lately, whenever {v.T} looked in";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Third!, "let_down", $"{v.M} is always busy now", v.Me, -0.5, 56);
                Recall(v, v.Me, "story", $"I miss the company of {v.T}, and have not said so", v.Third, -0.2, 48);
                Mood(v, v.Me, $"Has not laughed with {v.T} in days", -4, "lonely", 24);
                return $"{v.T} has stopped looking in on {v.M}. {v.O} said how quiet it was, and then wished it unsaid";
            }),
            A("supper", (v) => $"Ask {v.T} to supper, and {v.O} to laugh as well", "It may turn out they like each other", (v) => 0.2 + Soc(v) * 0.4, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("familiarity", 14));
                Cheer(v.Me, 10);
                return $"{v.M} asked {v.T} to supper at {HomeName(v, v.Me)}, and sat {v.T} opposite {v.O}";
            }).Then(2, 4, (v) =>
            {
                var took = Luck(v, "supper", 0.65);
                Both(v, v.Other!, v.Third!, took ? ("friendship", 16) : ("resentment", 8));
                Feel(v, v.Other!, v.Me, took ? ("trust", 10) : ("trust", -5));
                Recall(v, v.Other!, took ? "kind" : "story", took ? $"{v.M} let me in on the joke" : $"Sat through a whole supper of {v.T}, for {v.M}'s sake", took ? v.Me : v.Third, took ? 0.55 : -0.35, 56);
                return took ? $"{v.O} came home today still laughing at something {v.T} had said. {v.M} asked what, and was told they would have had to be there" : $"{v.O} says {v.T} is very nice, in the voice kept for weather";
            }),
            A("no", "Say it is not a thing to be asked", "True, and it will not help tonight", (v) => 0.3 + (1 - Soc(v)) * 0.15 + Fond(v, v.Third) * 0.2, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", 8), ("respect", 3));
                Reactions.Stage(v.World, "row", v.Me, v.Other!);
                return $"{v.M} told {v.O} that friends were not to be rationed, and neither of them slept much";
            }).Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 6), ("resentment", -6), ("trust", 4));
                Recall(v, v.Other!, "story", $"{v.M} would not be told who to like, and was right", v.Me, 0.2, 52);
                Recall(v, v.Me, "story", $"{v.O} said sorry about the folding", v.Other, 0.35, 50);
                return $"{v.O} went to {v.T}'s with a jar of something, by way of saying nothing about it";
            })),

        new("matchmaker", "Two people who would suit", 1, (v) =>
            {
                var free = GrownOf(Others(v)).Where((a) => Life.PartnerOf(v.World, a.Id) == null && Warm(v, v.Me, a) >= 32).ToList();
                foreach (var a in free) foreach (var b in free)
                    if (string.CompareOrdinal(a.Id, b.Id) < 0 && Tie(v, a, b) is "" or "attracted" && LifeStages.RomanceFits(v.World, a, b) && Life.FeudOf(v.World, a.Id, b.Id) == "" && F(v, a, b).Attraction + F(v, b, a).Attraction >= 46) return new(a, b);
                return null;
            },
            (v) => $"{v.M} knows them both, and has seen {v.O} not look at {v.T}, with great care, three times.",
            (v) => $"{v.T} asked {v.M}, about nothing in particular, whether {v.O} ever goes to hear the music on Wednesdays.",
            A("push", (v) => $"Tell {v.O} that {v.T} was asking", "A shove. It may be the wrong one", (v) => 0.2 + Soc(v) * 0.45, (v) =>
            {
                Feel(v, v.Other!, v.Third!, ("attraction", 9), ("familiarity", 4));
                return $"{v.M} told {v.O} that {v.T} had been asking about Wednesdays";
            }).Then(2, 5, (v) =>
            {
                if (!LifeStages.RomanceFits(v.World, v.Other!, v.Third!)) return "";
                var took = Luck(v, "took", 0.6);
                Both(v, v.Other!, v.Third!, took ? ("attraction", 14) : ("attraction", -8));
                if (took) { Both(v, v.Other!, v.Third!, ("friendship", 8), ("closeness", 6)); Wants.Offer(v.World, v.Third!, "date", v.Other!.Id, $"Sit by {v.O} on Wednesday", true); }
                Recall(v, v.Other!, took ? "kind" : "story", took ? $"{v.M} told me {v.T} had been asking" : $"{v.M} got the wrong end of it about {v.T}", v.Me, took ? 0.6 : -0.3, 56);
                Recall(v, v.Third!, "story", took ? $"{v.O} sat by me, and it was {v.M}'s doing" : $"{v.M} repeated me to {v.O}", v.Me, took ? 0.5 : -0.4, 52);
                return took ? $"{v.O} and {v.T} sat together through the whole of the music and could not afterwards say what was played" : $"{v.T} had only wanted to know if it was worth going to the music. {v.O} had bought a hat";
            }),
            A("quiet", "Say yes, usually, and leave it there", "They are both of age", (v) => 0.45 - Soc(v) * 0.1, (v) => $"{v.M} told {v.T} that {v.O} usually goes, and studied the ceiling").Then(4, 7, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("familiarity", 8), ("attraction", 4));
                Recall(v, v.Third!, "kind", $"{v.M} knew, and said nothing, and I was glad", v.Me, 0.45, 50);
                return $"{v.T} has been to the music two weeks running, and has got as far as the next bench but one";
            })),

        new("supper_for_two", "A week, or near enough", 1, (v) =>
            {
                var other = Romance(v, "dating", "partners", "living").FirstOrDefault();
                var since = other == null ? 0 : (Life.Now(v.World) - (Life.BondOf(v.World, v.Me.Id, other.Id)?.RomanceSince ?? 0)) / 1440;
                return other == null || since < 6 ? null : new(other);
            },
            (v) => $"{v.M} and {v.O} have been together long enough for there to be dates to forget.",
            (v) => $"{v.O} came down in the good shirt this morning, said \"well\", and waited. {v.M} has until this evening to work out what day it is.",
            A("cook", "Cook something with more than one pan", "Nobody forgets who cooked", (v) => 0.3 + Dil(v) * 0.2 + Skills.Level(v.Me, "cooking") * 0.1, (v) =>
            {
                Learn(v, v.Me, "cooking", 2);
                Both(v, v.Me, v.Other!, ("closeness", 9), ("friendship", 5));
                Mood(v, v.Other!, "It was remembered", 8, "flirty", 24);
                return $"{v.M} cooked for {v.O}, with three pans and a candle, and worked out what day it was halfway through the soup";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} remembered, and there was a candle", v.Me, 0.65, 64);
                return $"{v.O} has told several people about the candle. {v.M} has not told anyone about the soup";
            }),
            A("ask", "Say: I have no idea what day it is", "Brave", (v) => 0.15 + Fun(v) * 0.4, (v) =>
            {
                Cheer(v.Me, 8);
                Feel(v, v.Other!, v.Me, ("trust", 6), ("closeness", 3));
                return $"{v.M} said so. {v.O} said that, now it came to it, neither had {v.O}, quite";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} and I chose a day, since neither of us knew it", v.Me, 0.6, 60);
                Both(v, v.Me, v.Other!, ("closeness", 7));
                return $"{v.M} and {v.O} have settled on a day and written it inside the larder door, where they will both see it";
            }),
            A("bluff", "Say \"well\" back", "And hope", (v) => 0.3 - Dil(v) * 0.15, (v) => $"{v.M} said \"well\" back to {v.O}, warmly, and went to work").Then(1, 2, (v) =>
            {
                var hurt = Luck(v, "well", 0.65);
                Feel(v, v.Other!, v.Me, hurt ? ("resentment", 9) : ("friendship", 2));
                if (hurt) Mood(v, v.Other!, "The good shirt, for nothing", -7, "sad", 24);
                Recall(v, v.Other!, "story", hurt ? $"{v.M} forgot, and said \"well\"" : $"{v.M} said \"well\" so nicely that I let it go", v.Me, hurt ? -0.5 : 0.2, 54);
                return hurt ? $"The good shirt is back on its hanger. {v.O} has told {v.M} the date, and the time, and what the weather was" : $"{v.O} knows perfectly well that {v.M} forgot, and is saving it up";
            })),

        new("baby_night", "Three in the morning, again", 1.1, (v) =>
            {
                var infant = Family.InfantsAt(v.World, v.Me.HouseholdId).FirstOrDefault((one) => one.Years < 3);
                if (infant == null) return null;
                var other = GrownOf(Mates(v)).OrderByDescending((a) => infant.Dear.TryGetValue(a.Id, out var dear) ? dear : 0).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();
                return other == null ? null : new(other, null, infant.Name.Split(' ')[0]);
            },
            (v) => $"{v.What} is small, and does not care for the hours between two and five.",
            (v) => $"{v.O} is asleep, or is doing a very good impression of it. {v.What} is not.",
            A("up", "Get up", "The floor is cold, and it is not your turn", (v) => 0.35 + Dil(v) * 0.25 + Fond(v, v.Other) * 0.2, (v) =>
            {
                Tire(v.Me, 14);
                Feel(v, v.Other!, v.Me, ("friendship", 5), ("closeness", 5));
                if (Family.InfantsAt(v.World, v.Me.HouseholdId).FirstOrDefault((one) => one.Name.StartsWith(v.What!, StringComparison.Ordinal)) is { } little) { little.Dear[v.Me.Id] = (little.Dear.TryGetValue(v.Me.Id, out var had) ? had : 0) + 6; (little.Comfort, little.Crying) = (Math.Max(little.Comfort, 80), null); }
                return $"{v.M} walked {v.What} up and down until the window went grey, and explained the lane, house by house";
            }).Then(1, 3, (v) =>
            {
                v.Me.Needs.Energy = Needs.ClampNeed(v.Me.Needs.Energy + 15);
                Recall(v, v.Other!, "kind", $"{v.M} got up when it was my turn", v.Me, 0.6, 58);
                Recall(v, v.Me, "story", $"{v.What} and I saw the sun come up", null, 0.65, 64);
                return $"{v.O} was up before {v.M} could be, three nights running, and has said nothing about why";
            }),
            A("nudge", (v) => $"Nudge {v.O}", "Turns are turns", (v) => 0.35 + (1 - Dil(v)) * 0.2, (v) =>
            {
                Tire(v.Other!, 14);
                Feel(v, v.Other!, v.Me, ("resentment", 3));
                return $"{v.M} nudged {v.O}, who had been waiting to be nudged for some time";
            }).Then(2, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} counts whose turn it is", v.Me, -0.15, 40);
                Both(v, v.Me, v.Other!, ("respect", 3));
                return $"There are pencil marks by the cot at {HomeName(v, v.Me)}, in two hands, and they come out even";
            })),

        new("borrowed_arms", "Next door has a baby", 1.1, (v) =>
            {
                if (Family.InfantsAt(v.World, v.Me.HouseholdId).Any()) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => a.Needs.Energy < 60 && Family.InfantsAt(v.World, a.HouseholdId).Any() && F(v, a, v.Me).Friendship >= 26));
                return other == null ? null : new(other, null, Family.InfantsAt(v.World, other.HouseholdId).First().Name.Split(' ')[0]);
            },
            (v) => $"{v.O} has a little one at home, and it has been some while since {v.O} finished a cup of anything.",
            (v) => $"{v.O} answered the door with {v.What} on one arm and a boot in the other hand, and could not say what the boot was for.",
            A("take", (v) => $"Take {v.What} for the afternoon", "Arms ache in places you did not have", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.3, (v) =>
            {
                Tire(v.Me, 10);
                v.Other!.Needs.Energy = Needs.ClampNeed(v.Other.Needs.Energy + 25);
                Both(v, v.Me, v.Other, ("friendship", 8), ("trust", 9), ("closeness", 5));
                return $"{v.M} took {v.What} for the afternoon, and {v.O} slept in a chair with the boot";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} took {v.What}, and I slept", v.Me, 0.8, 74);
                Recall(v, v.Me, "story", $"{v.What} knows my nose now", v.Other, 0.5, 54);
                return $"{v.What} reaches for {v.M}'s nose whenever they meet. {v.O} says it is an honour, and rare";
            }),
            A("soup", "Leave soup on the step", "It need not be answered", (v) => 0.35 + Dil(v) * 0.2, (v) =>
            {
                v.Other!.Needs.Hunger = Needs.ClampNeed(v.Other.Needs.Hunger + 25);
                Feel(v, v.Other, v.Me, ("friendship", 6), ("trust", 4));
                return $"{v.M} left a pot of soup on {v.O}'s step, knocked, and was round the corner before the door opened";
            }).Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"There was soup on the step, and I knew the pot. It was {v.M}'s", v.Me, 0.55, 58);
                return $"{v.O} has returned the pot to {v.M}, clean, with a drawing in it that {v.What} is said to have done";
            }),
            A("advice", "Tell them what your mother did", "Kindly meant", (v) => 0.2 + Soc(v) * 0.2 - Dil(v) * 0.1, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -4), ("resentment", 4));
                return $"{v.M} told {v.O} what used to be done with babies, at some length, on the step";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M}, on babies, for forty minutes", v.Me, -0.3, 46);
                return $"{v.O} tried what {v.M} said, and it worked, and has decided not to mention it";
            })),
    };

    // ---- children

    static Agent? Playmate(StoryView v) => One(v, Others(v).Where((a) => !Grown.Is(a) && Aging.YearsOf(a) >= 7 && Math.Abs(Aging.YearsOf(a) - Aging.YearsOf(v.Me)) <= 5));
    static Agent? Elder(StoryView v) => GrownOf(Mates(v)).OrderByDescending((a) => Fond(v, a)).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault();

    static Situation Child(Situation def) => def with { Young = true };

    static Situation[] Children() => new Situation[]
    {
        new("orchard", "Apples, and whose they were", 1.2, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => Aging.YearsOf(a) is >= 6 and < 15 && Family.Relation(v.World, v.Me.Id, a.Id) is "son" or "daughter" or "grandson" or "granddaughter" or "nephew" or "niece" or "brother" or "sister"));
                return other == null || Seasons.SeasonIndex(v.World.Clock.Day, Seasons.SeasonDaysOf(v.World)) == 3 ? null : new(other, One(v, GrownOf(Neighbours(v)).Where((a) => Career(v, a) == "orchard")));
            },
            (v) => $"{v.O} is {Aging.YearsOf(v.Other!):0}, and the orchard wall is not as high as it was.",
            (v) => $"There are five apples in {v.O}'s bed. {(v.Third != null ? v.T : "Corin")} from the orchard is at the gate, with a sixth, that has a bite in it, and {v.O}'s cap.",
            A("march", "March them round to say sorry", "The longest walk there is", (v) => 0.3 + Dil(v) * 0.4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 5), ("respect", 6));
                if (v.Third != null) Both(v, v.Me, v.Third, ("respect", 6), ("friendship", 3));
                return $"{v.M} walked {v.O} back to the orchard with five apples in a cloth, and stood behind while it was said";
            }).Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "gardening", 8);
                Recall(v, v.Other!, "story", $"{v.M} made me go back, and they let me pick", v.Me, 0.45, 60);
                if (v.Third != null) Recall(v, v.Third, "kind", $"{v.M} brought {v.O} back to say it properly", v.Me, 0.4, 50);
                return $"{v.O} is allowed in the orchard now, by the gate, on Saturdays, and is paid in apples. They do not taste the same";
            }),
            A("pay", "Pay for six apples", "And have a word at home", (v) => 0.4, (v) =>
            {
                Pay(v, v.Me, 3);
                Feel(v, v.Other!, v.Me, ("trust", 4), ("friendship", 3));
                return $"{v.M} paid three marks for six apples, and had a word with {v.O}, who agreed with all of it";
            }).When((v) => Purse(v, v.Me) >= 3).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} paid for the apples, and never told", v.Me, 0.5, 58);
                Recall(v, v.Me, "story", $"{v.O} left three marks in my shoe", v.Other, 0.6, 62);
                return $"{v.M} found three marks in a shoe, in very small coins, and has said nothing about it to {v.O}";
            }),
            A("laugh", "Be shown how the wall is done", "There is a knack to it", (v) => 0.05 + Fun(v) * 0.55, (v) =>
            {
                Cheer(v.Me, 14);
                Both(v, v.Me, v.Other!, ("friendship", 8), ("closeness", 7));
                if (v.Third != null) Feel(v, v.Third, v.Me, ("respect", -8), ("resentment", 7));
                return $"{v.M} said how sorry they were, shut the gate, and asked {v.O} which foot goes first";
            }).Then(3, 6, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} got over the wall behind me", v.Me, 0.7, 68);
                if (v.Third != null) Recall(v, v.Third, "story", $"Two of them over the wall now, and one is old enough to know better", v.Me, -0.35, 50);
                return $"Two caps have been handed in at the orchard. One of them is {v.M}'s";
            })),

        new("report", "A note from the reading room", 1.3, (v) =>
            {
                var other = One(v, Mates(v).Where((a) => a.Life?.Youth is { SchoolDays: >= 2, Grade: < 58 }));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} has been finding school hard going, and has been bringing home notes, or rather has been leaving them in a coat.",
            (v) => $"This one is from Petra herself. {v.O} is \"a pleasure to have in the room\". {v.O} \"looks out of the window with real attention\".",
            A("sit", "Sit down with them, evenings", "Long division, for two", (v) => 0.3 + Dil(v) * 0.4, (v) =>
            {
                Tire(v.Me, 5);
                if (v.Other!.Life?.Youth is { } youth) { youth.Grade = Math.Min(100, youth.Grade + 6); youth.Helped += 1; youth.Warm += 1; }
                Both(v, v.Me, v.Other!, ("closeness", 6), ("trust", 5));
                return $"{v.M} and {v.O} did the sums together, and got them wrong in the same way";
            }).Then(4, 6, (v) =>
            {
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Min(100, youth.Grade + 16);
                Learn(v, v.Other!, "logic", 6);
                Learn(v, v.Me, "logic", 3);
                Recall(v, v.Other!, "kind", $"{v.M} sat with me until it made sense", v.Me, 0.7, 70);
                return $"Petra has sent another note about {v.O}. It is three words long, and {v.M} has it on the larder door";
            }),
            A("window", "Ask what is out of the window", "It might be worth knowing", (v) => 0.2 + Fun(v) * 0.4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("closeness", 9), ("friendship", 5));
                return $"{v.M} asked {v.O} what was out of the window. It took until bedtime, and there were herons in it";
            }).Then(4, 7, (v) =>
            {
                Learn(v, v.Other!, "painting", 14);
                if (v.Other!.Life?.Youth is { } youth) { youth.Grade = Math.Min(100, youth.Grade + 5); youth.Warm += 2; }
                Recall(v, v.Other!, "kind", $"{v.M} asked what I was looking at", v.Me, 0.75, 72);
                return $"{v.O} has drawn every heron on the harbour, with the times. Petra has pinned them up where the window is";
            }),
            A("stern", "No going out until it is better", "It works on some", (v) => 0.3 + Neat(v) * 0.2 - Fun(v) * 0.15, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("resentment", 10), ("closeness", -5));
                if (v.Other!.Life?.Youth is { } youth) youth.Hard += 1;
                return $"{v.M} has put {v.O} in with the books until further notice";
            }).Then(4, 6, (v) =>
            {
                var took = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (v.Other!.Life?.Youth is { } youth) youth.Grade = Math.Clamp(youth.Grade + (took ? 14 : -4), 0, 100);
                Recall(v, v.Other!, "story", took ? $"{v.M} shut me in with the books, and I did it" : $"{v.M} shut me in, and I looked at the wall instead", v.Me, took ? 0.1 : -0.5, 56);
                return took ? $"{v.O} came top in spelling, and handed {v.M} the paper without a word" : $"{v.O} now looks out of the bedroom window with real attention";
            })),

        Child(new("dare", "A dare", 1.2, (v) => Playmate(v) is { } other ? new(other) : null,
            (v) => $"{v.O} has said, in front of people, that {v.M} would never.",
            (v) => $"It is only the length of the harbour wall, and it is only dark, and {v.O} did it last year, or says so.",
            A("do", "Do it", "It is a long wall", (v) => 0.2 + Fun(v) * 0.45, (v) =>
            {
                Cheer(v.Me, 20);
                Learn(v, v.Me, "fitness", 5);
                Feel(v, v.Other!, v.Me, ("respect", 12), ("friendship", 6));
                return $"{v.M} walked the harbour wall, the whole of it, and was sick behind a boat, privately";
            }).Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} did the whole wall. I have only done half", v.Me, 0.5, 58);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("trust", 6));
                if (Elder(v) is { } elder) Recall(v, elder, "story", $"Heard at the shop that {v.M} was on the harbour wall", v.Me, -0.2, 46);
                return $"{v.O} has told {v.M}, on terms of strict secrecy, that nobody has ever done the whole wall before";
            }),
            A("no", (v) => $"Tell {v.O} to go first", "Then we shall see", (v) => 0.3 + Dil(v) * 0.35, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("respect", 3), ("friendship", -2));
                return $"{v.M} said to {v.O}: after you. They stood there for some time";
            }).Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} saw through it", v.Me, 0.2, 46);
                Both(v, v.Me, v.Other!, ("trust", 8), ("friendship", 6));
                return $"{v.O} has admitted to {v.M} that it was a different wall, and lower, and that somebody was holding on";
            }))),

        Child(new("den", "The best den on the lane", 1.1, (v) => Playmate(v) is { } other && Warm(v, v.Me, other) >= 24 ? new(other) : null,
            (v) => $"{v.M} found the place first, behind the pavilion, where the hedge is hollow. {v.O} found it second.",
            (v) => $"{v.O} has brought a crate, a lamp and a list of rules. {v.M} is on the list, at number two.",
            A("share", "Be number two", "It is a good crate", (v) => 0.3 + Soc(v) * 0.4, (v) =>
            {
                Cheer(v.Me, 14);
                Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 7), ("familiarity", 6));
                return $"{v.M} has signed the rules of the den, below {v.O}, in slightly larger writing";
            }).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} and I have a den, and nobody is to know", v.Me, 0.7, 66);
                Recall(v, v.Me, "story", $"The den, and {v.O}, and the lamp", v.Other, 0.7, 66);
                return $"Somebody has been taking biscuits from two houses on the lane, in equal amounts, and there is light in the hedge";
            }),
            A("war", "Take the crate out", "It was my hedge", (v) => 0.35 - Soc(v) * 0.15 + Fun(v) * 0.1, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", 10), ("friendship", -4));
                return $"{v.M} put {v.O}'s crate back on {v.O}'s step, with the rules in it, marked";
            }).Then(2, 4, (v) =>
            {
                Both(v, v.Me, v.Other!, ("resentment", -8), ("friendship", 8), ("respect", 6));
                Recall(v, v.Other!, "story", $"{v.M} and I had a war about a hedge, and then a treaty", v.Me, 0.4, 58);
                Recall(v, v.Me, "story", $"The treaty of the hedge, with {v.O}", v.Other, 0.4, 56);
                return $"There is a treaty about the hedge, signed by {v.M} and {v.O} and a dog. {v.M} has the mornings";
            }))),

        Child(new("answers", "The page with the answers on", 1, (v) => v.Me.Life?.Youth is { SchoolDays: >= 2 } youth && youth.Grade < 70 && Playmate(v) is { } other ? new(other) : null,
            (v) => $"There is a test in the morning, and {v.M} has not been doing as well as {v.M} lets on at home.",
            (v) => $"{v.O} has seen the page on Petra's desk, and has a very good memory, and would like to be asked.",
            A("ask", "Ask", "It is not exactly stealing", (v) => 0.4 - Dil(v) * 0.35, (v) =>
            {
                Both(v, v.Me, v.Other!, ("closeness", 5));
                Mood(v, v.Me, "Knows all twelve answers", -3, "tense", 18);
                return $"{v.M} asked {v.O}, and learned twelve answers by heart, in order";
            }).Then(1, 2, (v) =>
            {
                if (v.Me.Life?.Youth is not { } youth) return "";
                var caught = Luck(v, "order", 0.55);
                youth.Grade = Math.Clamp(youth.Grade + (caught ? -8 : 10), 0, 100);
                Recall(v, v.Me, "story", caught ? "Petra changed the order" : "Twelve out of twelve, and none of them mine", v.Other, caught ? -0.5 : -0.2, 56);
                if (Elder(v) is { } elder) { Recall(v, elder, "story", caught ? $"Petra came to the house about {v.M}'s twelve answers" : $"{v.M} got twelve out of twelve", v.Me, caught ? -0.35 : 0.4, 52); if (caught) Feel(v, elder, v.Me, ("trust", -6)); }
                return caught ? $"Petra had changed the order of the questions. {v.M} answered twelve of them perfectly, one place along" : $"{v.M} got twelve out of twelve, was held up to the class as an example, and did not enjoy it";
            }),
            A("learn", "Go home and learn it", "Nine, probably, out of twelve", (v) => 0.25 + Dil(v) * 0.55, (v) =>
            {
                Tire(v.Me, 6);
                Learn(v, v.Me, "logic", 4);
                Feel(v, v.Other!, v.Me, ("respect", 6), ("friendship", -2));
                return $"{v.M} said no to {v.O}, and sat up with the book and a candle end";
            }).Then(1, 2, (v) =>
            {
                if (v.Me.Life?.Youth is { } youth) youth.Grade = Math.Min(100, youth.Grade + 9);
                Mood(v, v.Me, "Nine, and all mine", 8, "happy", 24);
                Recall(v, v.Me, "story", "Nine out of twelve, and all mine", null, 0.6, 62);
                Recall(v, v.Other!, "story", $"{v.M} got nine without me", v.Me, 0.25, 46);
                return $"{v.M} got nine out of twelve. {v.O} got twelve, and Petra has asked {v.O} to stay behind";
            }))),
    };
}
