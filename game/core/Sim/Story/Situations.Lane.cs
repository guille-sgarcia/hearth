using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

// Between houses: what neighbours owe each other, ask of each other and go across the lane for.
public static partial class Situations
{
    static StoryAnswer Hidden(string id, double from, double to, Func<StoryView, string> later) => A(id, id, "", (_) => 0, (_) => "").Then(from, to, later).When((_) => false);

    static bool BadBlood(StoryView v, Agent a, Agent b) => Life.FeudOf(v.World, a.Id, b.Id) != "";
    static double Marks(StoryView v) => double.TryParse(v.What, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var marks) ? marks : 10;
    static string Bare(StoryView v) => v.World.Objects.FirstOrDefault((obj) => obj.Id == v.Ref) is { } piece ? Upkeep.Bare(piece) is var name && name.Contains(' ') ? name[(name.IndexOf(' ') + 1)..] : Upkeep.Bare(piece) : "thing";
    static string Craft(StoryView v) => v.What switch { "cooking" => "cooking", "charisma" => "talking to people", "writing" => "writing", "logic" => "working things out", "handiness" => "mending", "gardening" => "growing things", "music" => "singing", "painting" => "painting", "fitness" => "keeping fit", _ => "it" };
    static Memory? Of(StoryView v, Agent who) => who.Memory.FirstOrDefault((memory) => memory.Id == v.Ref);

    const double PURSE = 14;

    static Situation[] Lane() => new Situation[]
    {
        new("confidence", "A thing told in confidence", 1.3, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind == "trusted_with_secret" && m.Id != null && m.About != null && Today(v) - m.Day <= 14)) is not { } told || Who(v, told.About) is not { } other) return null;
                var asks = One(v, Neighbours(v).Where((a) => a.Id != other.Id && a.HouseholdId != other.HouseholdId && F(v, a, v.Me).Friendship >= 28 && F(v, a, other).Familiarity >= 18));
                return asks == null ? null : new(other, asks, null, told.Id);
            },
            (v) => $"{v.O} trusted {v.M} with something {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "lately")}, and asked for it to stay put.",
            (v) => $"{v.T} would like to know what it was. " + Say(v.Third, $"\"You need only nod,\" says {v.T}.", ("gruff", "\"Yes or no. I'll not ask twice.\""), ("old", "\"At my age, dear, who would I tell?\""), ("keen", "\"I'd rather know now than be the last to know.\""), ("shy", "\"You don't have to. I only… you don't have to.\""), ("wag", "\"Blink once for scandal.\"")),
            A("keep", "Say there is nothing to tell", "It costs a little with the one who asks", (v) => 0.35 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Third!, v.Me, ("friendship", -3), ("respect", 4));
                return $"{v.M} looked {v.T} in the eye and said there was nothing to tell";
            }).Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 14), ("friendship", 8), ("closeness", 8));
                Recall(v, v.Other!, "kind", $"{v.M} was asked, and said nothing", v.Me, 0.7, 62);
                Mood(v, v.Me, $"{v.O} knows who can be trusted", 6, "happy", 24);
                return $"{v.O} has found out from {v.T} that {v.M} was asked. {v.M} had not mentioned it";
            }),
            A("nod", "Nod", "Somebody to say it to, at last", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Third) * 0.25 - Fond(v, v.Other) * 0.4, (v) =>
            {
                Both(v, v.Me, v.Third!, ("closeness", 10), ("friendship", 7));
                Company(v.Me, 14);
                Life.Remember(v.World, v.Third!, "heard", $"{v.M} let me in on something of {v.O}'s", v.Other!.Id, -0.15, 40);
                return $"{v.M} nodded. It took twenty minutes, for a nod";
            }).Then(2, 5, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", -26), ("friendship", -12), ("resentment", 20));
                Recall(v, v.Other!, "let_down", $"{v.M} told {v.T} what I said in confidence", v.Me, -0.8, 72);
                Mood(v, v.Other!, "It did not stay put", -8, "angry", 30);
                Recall(v, v.Me, "story", $"{v.O} knows it was me who told", v.Other, -0.5, 52);
                return $"What {v.O} told {v.M} has come back to {v.O} by way of {v.T}";
            }),
            A("warn", (v) => $"Go and tell {v.O} somebody is asking", "Awkward, and honest", (v) => 0.2 + Dil(v) * 0.3 + Soc(v) * 0.25, (v) => $"{v.M} has gone to find {v.O} before {v.T} does").Goes("warn").Then(1, 3, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("trust", 8), ("familiarity", 8), ("friendship", 5));
                Recall(v, v.Other!, "kind", $"{v.M} came and told me before I heard it elsewhere", v.Me, 0.55, 54);
                Recall(v, v.Third!, "story", $"{v.O} told me the whole of it", v.Other, 0.4, 44);
                return $"{v.O} went to {v.T} and said the whole of it out loud. It was over in four minutes";
            }))
        {
            // (What was said was said: it slipping their mind, with so much else to remember, does not take it back.)
            Still = (_) => true,
            Past = (v) => $"{v.O}'s secret is out, or done with. {v.M} was never put to it",
            Errands = new[] { D("warn", (v) => To(v.Me, v.Other!, $"Gone to warn {v.O}", 12, "confide"), (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 8), ("respect", 6));
                Mood(v, v.Other!, "Somebody is asking", -4, "tense", 24);
                return $"{v.M} told {v.O} that {v.T} was asking, and what had been said, which was nothing";
            }, (v) => $"{v.M} did not catch {v.O} alone, and it was {v.O} who heard last") },
        },

        new("late_lamp", "Somebody on their own", 1, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Alone(v, a) && a.Needs.Social < 45 && F(v, v.Me, a).Familiarity >= 14 && !BadBlood(v, v.Me, a)));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} lives alone, and has not had much company lately.",
            (v) => $"{v.M} has got into the way of looking at {v.O}'s lamp on the way past. It is a perfectly ordinary lamp.",
            A("knock", "Go round to borrow an egg", "An hour, and nobody has to say what it is for", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.4, (v) => $"{v.M} is going round to {v.O}'s for an egg").Goes("egg").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came for an egg, when I needed somebody to", v.Me, 0.75, 70);
                Feel(v, v.Other!, v.Me, ("trust", 10), ("closeness", 8));
                return $"{v.O} brought {v.M} an egg. Neither of them said what for";
            }),
            A("word", "Mention it, quietly, to one or two people", "More company than one person can be. And everybody will know", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                foreach (var one in Kindly(v)) Wants.Offer(v.World, one, "talk", v.Other!.Id, $"Look in on {v.O}", true);
                return Kindly(v).Count == 0 ? $"{v.M} looked for somebody else who knew {v.O} well, and could not think of one" : $"{v.M} had a word with {Journal.And(Kindly(v).Select(Life.First).ToList())} about {v.O}";
            }).Then(2, 4, (v) =>
            {
                if (v.Other!.Needs.Social < 40)
                {
                    Recall(v, v.Me, "story", $"I told people about {v.O}, and nobody went", v.Other, -0.2, 46);
                    return $"Everybody agreed with {v.M} that somebody ought to look in on {v.O}. {v.O} has had a quiet week";
                }
                var proud = Axis(v.Other.Traits.Sociability) < 0.35;
                Feel(v, v.Other, v.Me, proud ? ("resentment", 10) : ("friendship", 10));
                Recall(v, v.Other, proud ? "story" : "kind", proud ? $"{v.M} had people feeling sorry for me" : $"People have looked in, and it was {v.M} who began it", v.Me, proud ? -0.4 : 0.6, 58);
                return proud ? $"{v.O} has had more callers than usual, all of them just passing, and has asked {v.M} to call them off" : $"{v.O} has had callers, and has worked out whose idea it was. {v.M} got the good cup";
            }),
            A("leave", "Leave people their lamps", "It may be nothing, and it is not yours", (v) => 0.4 - Fond(v, v.Other) * 0.3, (v) => $"{v.M} walked on past {v.O}'s").Then(3, 5, (v) =>
            {
                var well = v.Other!.Needs.Social >= 45;
                Recall(v, v.Me, "story", well ? $"{v.O} did not need rescuing" : $"I saw how it was with {v.O}, and walked on", v.Other, well ? 0.15 : -0.35, 48);
                if (well) Feel(v, v.Other, v.Me, ("respect", 6));
                else Mood(v, v.Me, "Walked on", -3, "sad", 20);
                return well ? $"{v.O} was out, and laughing, when {v.M} next looked. Some lamps are only lamps" : $"{v.O} is still mostly alone. {v.M} has started going home the other way";
            }))
        {
            Still = (v) => Alone(v, v.Other!) && v.Other!.Needs.Social < 65,
            Past = (v) => $"{v.O} has had company since, and did not need {v.M}'s",
            Errands = new[] { D("egg", (v) => Round(v, v.Other!, $"Round to {v.O}'s for an egg", 45, "confide", v.Me, v.Other!), (v) =>
            {
                Company(v.Other!, 26); Company(v.Me, 16);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("friendship", 7), ("familiarity", 8));
                return $"{v.M} went to {v.O}'s to borrow an egg, and stayed until neither of them remembered the egg";
            }, (v) => $"{v.M} knocked at {v.O}'s about an egg, and it was the wrong evening") },
        },

        new("peacemaker", "Two who do not speak", 1.2, (v) =>
            {
                foreach (var bond in v.World.Life!.Bonds)
                {
                    if (bond.Feud == "" || bond.A == v.Me.Id || bond.B == v.Me.Id || Who(v, bond.A) is not { } a || Who(v, bond.B) is not { } b) continue;
                    if (a.HouseholdId != b.HouseholdId && Warm(v, v.Me, a) >= 28 && Warm(v, v.Me, b) >= 28) return new(a, b);
                }
                return null;
            },
            (v) => $"{v.O} and {v.T} are at odds, and {v.M} is on good terms with both.",
            (v) => $"{v.O} has asked {v.M} to give {v.T} a message. " + Say(v.Other, "It is one word long.", ("gruff", "It is one word long, and {0} would like it back afterwards."), ("teen", "It is a drawing."), ("child", "It is a very long message, and none of it is true."), ("wag", "It rhymes.")).Replace("{0}", v.O),
            A("table", "Sit them both down", "At your table. It may mend it, or finish it", (v) => 0.2 + Soc(v) * 0.6, (v) => $"{v.M} has asked {v.O} and {v.T} round for {EveningWord(v)}, and told neither about the other").Goes("table").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Other!, v.Third!))
                {
                    foreach (var one in new[] { v.Other!, v.Third! }) { Recall(v, one, "story", $"{v.M} got me round there without saying who else was coming", v.Me, -0.3, 50); Feel(v, one, v.Me, ("trust", -4)); }
                    return $"{v.O} and {v.T} still do not speak, and now each of them has one thing to say about {v.M}";
                }
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, "kind", $"{v.M} sat us both down until it was said", v.Me, 0.65, 62);
                return $"{v.O} held a gate for {v.T}. {v.M} was not there to see it, and was told by both";
            }),
            A("post", "Go to each of them with a kinder version", "Two walks, and nobody will know it was you", (v) => 0.3 + Dil(v) * 0.35, (v) => $"{v.M} is on the way to {v.T} with the message, somewhat edited").Goes("post", "back").Then(4, 6, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("resentment", -12), ("friendship", 4));
                if (F(v, v.Other!, v.Third!).Resentment + F(v, v.Third!, v.Other!).Resentment < 60) Sore(v, v.Other!, v.Third!);
                Recall(v, v.Third!, "story", $"{v.O} sends better messages than I had thought", v.Other, 0.3, 40);
                return BadBlood(v, v.Other!, v.Third!) ? $"{v.T} has begun to say \"when {v.O} was civil\" as if it were a date" : $"{v.T} and {v.O} have stopped needing a postman. Neither knows how good theirs was";
            }),
            A("out", "Tell them to buy a stamp", "Out of it, and respected for it", (v) => 0.55 - Soc(v) * 0.4, (v) =>
            {
                foreach (var one in new[] { v.Other!, v.Third! }) Feel(v, one, v.Me, ("respect", 7), ("friendship", -2));
                Mood(v, v.Me, "Nobody's go-between", 4, "content", 24);
                return $"{v.M} told {v.O} that the post goes twice a week";
            }).Then(3, 5, (v) =>
            {
                var wrote = Luck(v, "stamp", 0.45);
                if (wrote) Both(v, v.Other!, v.Third!, ("resentment", -14));
                Recall(v, v.Other!, "story", $"{v.M} told me to buy a stamp", v.Me, wrote ? 0.25 : -0.1, 40);
                return wrote ? $"{v.O} did write to {v.T}, in the end, and put a stamp on it" : $"{v.O} has not bought a stamp";
            }))
        {
            Still = (v) => BadBlood(v, v.Other!, v.Third!),
            Past = (v) => $"{v.O} and {v.T} have made it up without {v.M}",
            Errands = new[]
            {
                D("table", (v) => Round(v, v.Me, $"To {v.M}'s table", 40, "apology", v.Me, v.Other!, v.Third!), (v) =>
                {
                    Learn(v, v.Me, "charisma", 3);
                    if (Luck(v, "peace", 0.45 + Skills.Level(v.Me, "charisma") * 0.12))
                    {
                        Both(v, v.Other!, v.Third!, ("resentment", -45), ("friendship", 12), ("trust", 8));
                        Sore(v, v.Other!, v.Third!);
                        Mood(v, v.Me, "They shook hands in my kitchen", 9, "happy", 36);
                        return $"{v.O} and {v.T} shook hands in {v.M}'s kitchen. Neither could say exactly how it had begun";
                    }
                    Both(v, v.Other!, v.Third!, ("resentment", 8));
                    Reactions.Stage(v.World, "row", v.Other!, v.Third!);
                    return $"{v.O} and {v.T} sat at {v.M}'s table and had it all again from the top";
                }, (v) => $"{Absent(v.Me.HomeChunkId, v.Other!, v.Third!)} did not come. {v.M} had laid for three"),
                D("post", (v) => To(v.Me, v.Third!, $"Carrying a message to {v.T}", 8), (v) => { Feel(v, v.Third!, v.Other!, ("resentment", -8)); return On(v, "back"); }, (v) => $"{v.M} did not get to {v.T} with it, and the message went stale"),
                D("back", (v) => To(v.Me, v.Other!, $"Carrying an answer to {v.O}", 8), (v) => { Feel(v, v.Other!, v.Third!, ("resentment", -8)); Tire(v.Me, 4); return $"{v.M} took {v.O}'s word to {v.T} and {v.T}'s back to {v.O}, and improved them both on the way"; }, (v) => $"{v.M} gave {v.T} the message as \"good morning\", and never got back to {v.O} with the answer"),
            },
        },

        new("loan", "Somebody short of money", 1.4, (v) =>
            {
                if (Purse(v, v.Me) < 40) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => F(v, a, v.Me).Familiarity >= 20 && !BadBlood(v, a, v.Me) && (Arrears(v, a) > 0 || Purse(v, a) < 9)));
                return other == null ? null : new(other, null, $"{Math.Min(30, 10 + Math.Floor(Purse(v, v.Me) / 40) * 5):0}");
            },
            (v) => Arrears(v, v.Other!) > 0 ? $"There is rent owing at {HomeName(v, v.Other!)}: {Word(Math.Ceiling(Arrears(v, v.Other!)))}." : $"There {(Purse(v, v.Other!) == 1 ? "is one mark" : $"are {Word(Purse(v, v.Other!))}")} left in the purse at {HomeName(v, v.Other!)}.",
            (v) => $"{v.O} has asked {v.M} for {v.What} marks until things pick up. " + Say(v.Other, $"{v.O} asked it looking at the door handle.", ("gruff", "\"I don't like asking,\" says {0}, \"so I'll do it the once.\""), ("old", "\"I would not ask, if there were anybody else to ask,\" says {0}."), ("keen", "{0} has it all worked out on the back of an envelope, with dates."), ("shy", "It took {0} three tries to get to the number."), ("wag", "\"I'd offer security,\" says {0}, \"but it's asleep on the chair.\"")).Replace("{0}", v.O),
            A("lend", (v) => $"Lend the {v.What} marks", "Whether they come back goes by who they are", (v) => 0.3 + Fond(v, v.Other) * 0.5 + Dil(v) * 0.1, (v) => $"{v.M} has gone to {v.O} with {v.What} marks").Goes("lend").When((v) => Purse(v, v.Me) >= Marks(v)).Then(5, 7, (v) =>
            {
                var good = Axis(v.Other!.Traits.Diligence) * 0.6 + Fond(v, v.Other) * 0.2 + Life.Hash(v.World, v.Id, "repaid") * 0.5 > 0.42;
                if (good && Purse(v, v.Other) >= Marks(v)) return Off(v, "back");
                Feel(v, v.Me, v.Other, ("trust", -12), ("resentment", 10));
                Recall(v, v.Me, "let_down", $"{v.O} has not said a word about the {v.What} marks", v.Other, -0.5, 58);
                Recall(v, v.Other, "story", $"I still owe {v.M} {v.What} marks", v.Me, -0.3, 44);
                return good ? $"{v.O} came to say, \"I can't pay you back yet.\"" : $"{v.O} has not paid back the {v.What} marks, and has not mentioned them";
            }),
            A("give", (v) => $"Give {v.O} the money as a gift", "You will not get it back, and nobody owes anybody", (v) => 0.05 + Fond(v, v.Other) * 0.55 + Soc(v) * 0.15 + (Purse(v, v.Me) > 120 ? 0.2 : 0), (v) => $"{v.M} is taking {v.What} marks over to {v.O} as a gift").Goes("give").When((v) => Purse(v, v.Me) >= Marks(v)).Then(4, 6, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", 12), ("trust", 12), ("respect", 8), ("closeness", 6));
                Recall(v, v.Other!, "kind", $"{v.M} helped when there was nothing in the purse, and never once brought it up", v.Me, 0.8, 74);
                foreach (var one in Neighbours(v).Where((a) => a.Id != v.Other!.Id).Take(2)) Recall(v, one, "kind", $"{v.O} says {v.M} saw them through", v.Me, 0.35, 38);
                return $"{v.O} has told people who it was that helped. {v.M} had asked them not to";
            }),
            A("no", "Say it cannot be done", "Your marks stay yours. Some respect a straight answer", (v) => 0.55 - Fond(v, v.Other) * 0.5, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -5), ("closeness", -4));
                Mood(v, v.Other!, "Asked, and was told no", -5, "sad", 24);
                return $"{v.M} said no to {v.O}, and then both of them talked about the weather";
            }).Then(3, 5, (v) =>
            {
                var hard = F(v, v.Other!, v.Me).Resentment > 20;
                var up = Arrears(v, v.Other!) <= 0 && Purse(v, v.Other!) >= 12;
                Feel(v, v.Other!, v.Me, hard ? ("resentment", 5) : ("respect", 9));
                Recall(v, v.Other!, "story", hard ? $"{v.M} had it, and said no" : $"{v.M} said no straight out, which is something", v.Me, hard ? -0.45 : 0.2, 48);
                return hard ? $"{v.O} would like it known who said no" : up ? $"{v.O} is past the worst of it, and did it without anybody. {v.O} seems to think {v.M} had a hand in that" : $"{v.O} is still short, and still says good morning";
            }))
        {
            Still = (v) => Arrears(v, v.Other!) > 0 || Purse(v, v.Other!) < Math.Max(12, Marks(v)),
            Past = (v) => $"{v.O} has enough money again, and does not need {v.M}'s",
            Errands = new[]
            {
                D("lend", (v) => To(v.Me, v.Other!, $"Taking {v.What} marks to {v.O}", 10), (v) =>
                {
                    if (!Hand(v, v.Me, v.Other!, Marks(v), $"Lent by {v.M}")) return Fell($"{v.M} went to lend {v.O} {v.What} marks, but no longer had them. No money changed hands");
                    Feel(v, v.Other!, v.Me, ("friendship", 6), ("trust", 6));
                    return $"{v.M} lent {v.O} {v.What} marks";
                }, (v) => $"{v.M} never got to {v.O} with the {v.What} marks, and still has them"),
                D("give", (v) => To(v.Me, v.Other!, $"Taking {v.What} marks to {v.O}", 10), (v) =>
                {
                    if (!Hand(v, v.Me, v.Other!, Marks(v), $"From {v.M}")) return Fell($"{v.M} went to give {v.O} {v.What} marks, but no longer had them. No money changed hands");
                    Mood(v, v.Other!, "Given, not lent", 5, "happy", 24);
                    return $"{v.M} gave {v.O} {v.What} marks, as a gift and not a loan";
                }, (v) => $"{v.M} never got to {v.O} with the {v.What} marks, and still has them"),
                D("back", (v) => To(v.Other!, v.Me, $"Paying {v.M} back", 12), (v) =>
                {
                    if (!Hand(v, v.Other!, v.Me, Marks(v), $"Back from {v.O}")) { Recall(v, v.Me, "story", $"{v.O} still owes me {v.What} marks", v.Other, -0.2, 46); return Fell($"{v.O} came to pay {v.M} back, but did not have enough. The {v.What} marks are still owing"); }
                    Both(v, v.Me, v.Other!, ("trust", 12), ("respect", 8));
                    Recall(v, v.Me, "kind", $"{v.O} paid back every mark", v.Other, 0.55, 54);
                    return $"{v.O} paid {v.M} back all {v.What} marks";
                }, (v) => $"{v.O} meant to pay {v.M} back, and the two of them never met. The {v.What} marks are still owing"),
            },
        },

        new("found_purse", "Something in the grass", 1.1, (v) =>
            {
                if (v.World.Town is not { } town) return null;
                foreach (var item in town.Events.Where((item) => item.State == "over" && item.HostId == null && item.Kind != "school" && Today(v) - item.Day <= 2 && item.Came.Contains(v.Me.Id)))
                    if (One(v, item.Came.Where((id) => id != v.Me.Id).Select((id) => Who(v, id)).Where((a) => a != null && Grown.Is(a) && a.HouseholdId != v.Me.HouseholdId && Purse(v, a) >= PURSE + 6)) is { } other) return new(other, null, Happenings.Named(v.World, item));
                return null;
            },
            (v) => $"{v.M} and {v.O} were both at {v.What}, and one of them came home lighter than they went.",
            (v) => $"{v.M} has picked a purse out of the grass where it was held: fourteen marks and a pressed leaf. {v.M} has seen {v.O} pay for things out of one like it.",
            A("back", (v) => $"Take it to {v.O}", "Fourteen marks and a leaf", (v) => 0.4 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} has gone to find {v.O}, with the purse").Goes("back").When((v) => Purse(v, v.Me) >= PURSE).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} brought my purse back, leaf and all", v.Me, 0.65, 62);
                Both(v, v.Me, v.Other!, ("closeness", 6), ("familiarity", 6));
                return $"{v.O} has told {v.M} whose leaf it was. It is a longer story than it looks";
            }),
            A("pin", "Let it be known, and see who can describe it", "Fair, and surer. It takes a day or two", (v) => 0.2 + Neat(v) * 0.4, (v) => $"{v.M} has let it be known that a purse was found, and that its owner will be able to say what is in it").When((v) => Purse(v, v.Me) >= PURSE).Then(1, 2, (v) => Off(v, "claim")),
            A("keep", "Keep it", "Fourteen marks. Nobody saw. Probably", (v) => 0.32 - Dil(v) * 0.3 + (Purse(v, v.Me) < 15 + PURSE ? 0.35 : 0) - Fond(v, v.Other) * 0.2, (v) =>
            {
                Mood(v, v.Me, "Fourteen marks and a leaf", -4, "tense", 40);
                return $"{v.M} put the fourteen marks with the rest, and the leaf, for some reason, in a book";
            }).Then(3, 6, (v) =>
            {
                if (!Luck(v, "leaf", 0.55))
                {
                    Recall(v, v.Me, "story", $"There is a leaf of {v.O}'s in my book", v.Other, -0.3, 52);
                    return $"{v.O} has given up on the purse. {v.M} said how annoying that must be";
                }
                Feel(v, v.Other!, v.Me, ("trust", -30), ("friendship", -16), ("resentment", 26));
                Recall(v, v.Other!, "let_down", $"{v.M} had my purse all along", v.Me, -0.85, 74);
                Recall(v, v.Me, "story", $"{v.O} found the leaf in my book", v.Other, -0.6, 60);
                return $"{v.O} opened a book of {v.M}'s, and a pressed leaf fell out of it";
            }))
        {
            Comes = (v) => Hand(v, v.Other!, v.Me, PURSE, "Found in the grass"),
            Errands = new[]
            {
                D("back", (v) => To(v.Me, v.Other!, $"Taking {v.O} a purse", 10), (v) =>
                {
                    if (!Hand(v, v.Me, v.Other!, PURSE, $"Found by {v.M}")) return Fell($"{v.M} gave {v.O} the purse back with only the leaf in it. The fourteen marks were already spent");
                    Feel(v, v.Other!, v.Me, ("trust", 12), ("friendship", 6), ("respect", 8));
                    Mood(v, v.Other!, "The leaf was still in it", 6, "happy", 24);
                    return $"{v.M} gave the purse back to {v.O}, who counted nothing and looked at once for the leaf";
                }, (v) => $"{v.M} has not found {v.O} in, and still has the purse"),
                D("claim", (v) => To(v.Other!, v.Me, $"Asking {v.M} about a purse", 10), (v) =>
                {
                    if (!Hand(v, v.Me, v.Other!, PURSE, $"Found by {v.M}")) return Fell($"{v.O} came for the purse and described it exactly, but {v.M} had already spent the fourteen marks");
                    Feel(v, v.Other!, v.Me, ("respect", 14), ("trust", 10));
                    foreach (var one in Neighbours(v).Where((a) => a.Id != v.Other!.Id).Take(3)) Feel(v, one, v.Me, ("respect", 3));
                    Recall(v, v.Other!, "kind", $"Had to describe my own purse to {v.M}, down to the leaf, and got it", v.Me, 0.45, 52);
                    return $"{v.O} described the purse to {v.M}: fourteen marks, one leaf. The marks were nearly forgotten";
                }, (v) => $"{v.O} never came about the purse. {v.M} still has it"),
            },
        },

        new("nobody_came", "A supper with nobody at it", 1.5, (v) =>
            {
                foreach (var item in v.World.Town?.Events ?? new())
                    if (item.State == "over" && item.HostId != null && item.HostId != v.Me.Id && item.Kind is "supper" or "party" or "gathering" && Today(v) - item.Day <= 2 && item.Invited?.Contains(v.Me.Id) == true && item.Came.All((id) => Who(v, id)?.HouseholdId == Who(v, item.HostId)?.HouseholdId) && Who(v, item.HostId) is { } host && host.HouseholdId != v.Me.HouseholdId)
                        return new(host, null, $"{item.Invited.Count}", item.Id);
                return null;
            },
            (v) => $"{v.O} had people round {(Happenings.EventById(v.World, v.Ref) is { } item ? Ago(v, item.Day) : "lately")}, or meant to. {(Marks(v) > 1 ? $"{char.ToUpperInvariant(Tens(Marks(v))[0])}{Tens(Marks(v))[1..]} were asked" : "One was asked")}, {v.M} among them, and nobody went.",
            (v) => Say(v.Other, $"{v.O} has not mentioned it. {v.O} has been asked how it went, twice, and said \"quiet\".", ("gruff", $"\"More for me,\" says {v.O}, and shuts the door."), ("old", $"\"I expect they had their reasons,\" says {v.O}, and names them, one by one."), ("keen", $"{v.O} has been over the list to see what went wrong with it."), ("shy", $"{v.O} is telling people that it does not matter, before they ask."), ("wag", $"\"Best party I ever gave,\" says {v.O}. \"No breakages.\"")),
            A("round", "Go round and be fed now", "Late, and hungry", (v) => 0.3 + Soc(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) => $"{v.M} is going to {v.O}'s {EveningWord(v)}, for the supper that was").Goes("round").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came late, and ate the lot", v.Me, 0.65, 62);
                Wants.Offer(v.World, v.Other!, "host", null, "Have people round", true);
                return $"{v.O} is thinking of having people round again. {v.M} has been told to bring the others";
            }),
            A("excuse", "Say there was a headache", "One evening kept, and one small untruth", (v) => 0.3 + Fun(v) * 0.15, (v) =>
            {
                Cheer(v.Me, 6);
                return $"{v.M} told {v.O} about the headache. {v.O} asked which side";
            }).Then(2, 4, (v) =>
            {
                var through = !Luck(v, "headache", 0.5);
                Recall(v, v.Other!, "story", through ? $"{v.M} says it was a headache" : $"{v.M} asked if I was better, which was good of them, considering", v.Me, through ? -0.35 : 0.15, 48);
                if (through) Feel(v, v.Other!, v.Me, ("friendship", -5), ("trust", -5)); else Feel(v, v.Other!, v.Me, ("closeness", 4));
                return through ? $"{v.O} has asked {v.M} how the headache is. It was the other side" : $"{v.O} left {v.M} something for headaches. It tastes terrible";
            }),
            A("shame", "Go to the others about it", "They will not thank you. They may well go", (v) => 0.05 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) =>
            {
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id).Take(4)) Feel(v, one, v.Me, ("friendship", -2), ("respect", 4));
                var tomorrow = Today(v) + 1;
                var item = Happenings.HostGathering(v.World, v.Other!.Id, "supper", $"{v.O}'s supper, again", tomorrow, invited: GrownOf(Others(v)).Where((a) => a.HouseholdId != v.Other!.HouseholdId).Select((a) => a.Id).Append(v.Me.Id));
                if (item == null) return $"{v.M} went along the lane about it, and {v.O} has other things on tomorrow";
                Director.Follow(v with { What = item.Id }, "again", 2, 2);
                return $"{v.M} went from house to house about {v.O}'s supper. It is on again tomorrow";
            }).Then(3, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} went to every door about my supper", v.Me, 0.5, 58);
                Feel(v, v.Other!, v.Me, ("trust", 8));
                return $"{v.O} knows who went along the lane that day. It took three people to let it slip";
            }),
            Hidden("again", 2, 2, (v) =>
            {
                var came = Happenings.EventById(v.World, v.What)?.Came.Where((id) => id != v.Other!.Id && Who(v, id)?.HouseholdId != v.Other.HouseholdId).Select((id) => Who(v, id)).Where((a) => a != null).Select((a) => Life.First(a!)).ToList() ?? new();
                if (came.Count == 0) { Mood(v, v.Other!, "Nobody, twice", -10, "sad", 40); return $"Nobody came to {v.O}'s supper the second time either. {v.M} has not found the words for it"; }
                Mood(v, v.Other!, "They came", 10, "happy", 40);
                Feel(v, v.Other!, v.Me, ("friendship", 10), ("trust", 8));
                return $"{(came.Count > 3 ? $"{came[0]}, {came[1]} and {Tens(came.Count - 2)} more" : Journal.And(came))} went to {v.O}'s the second time";
            }))
        {
            Errands = new[] { D("round", (v) => Round(v, v.Other!, $"To {v.O}'s, late for supper", 45, "meal", v.Me, v.Other!), (v) =>
            {
                if (TakeFood(v, v.Other!)) Feed(v.Me, 30);
                Mood(v, v.Other!, "Somebody came after all", 7, "happy", 24);
                Company(v.Other!, 18);
                Both(v, v.Me, v.Other!, ("friendship", 7), ("closeness", 5));
                return $"{v.M} came to {v.O}'s, said how late it was, and ate two helpings";
            }, (v) => $"{v.M} meant to go round to {v.O}'s, and that makes one more who did not") },
        },

        new("rumour", "What is being said", 1.2, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind == "heard" && m.Id != null && (m.Slant ?? 0) < -0.05 && m.About != null && m.Heard != null && Today(v) - m.Day <= 6 && Who(v, m.About) != null && Who(v, m.Heard) != null && m.About != v.Me.Id && m.Heard != m.About)) is not { } heard) return null;
                return new(Who(v, heard.About), Who(v, heard.Heard), heard.Text, heard.Id);
            },
            (v) => $"{v.What}. That is what {v.M} was told, at any rate.",
            (v) => Say(v.Other, $"{v.O} has asked {v.M}, straight out, whether people have been saying things.", ("child", $"{v.O} has asked {v.M} if it is a real secret or a pretend one."), ("teen", $"{v.O} has asked {v.M} if there is \"stuff going round\", and that {v.O} does not care either way."), ("gruff", $"\"Something's being said,\" says {v.O}. \"I'd have it from you.\""), ("shy", $"{v.O} has asked {v.M} whether it is only {v.O}, or does the talk stop?"), ("keen", $"{v.O} has asked {v.M} for it word for word, and who, and when.")),
            A("tell", (v) => $"Say what was said, and that it was {v.T}", "Honest, and somebody will get a visit", (v) => 0.15 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 9), ("respect", 6));
                Feel(v, v.Other!, v.Third!, ("resentment", 16), ("trust", -12));
                return $"{v.M} told {v.O} what was said, and by whom. {v.O} has gone to find {v.T}";
            }).Goes("door").Then(1, 3, (v) =>
            {
                Recall(v, v.Third!, "story", $"{v.M} told {v.O} it was me", v.Me, -0.45, 52);
                Feel(v, v.Third!, v.Me, ("trust", -12), ("friendship", -6));
                Recall(v, v.Other!, "kind", $"{v.M} told me what the rest would not", v.Me, 0.55, 56);
                return $"{v.O} has said it helps to know where one stands. {v.T} knows where {v.M} stands, too";
            }),
            A("soft", "Say there was something, and it was silly", "Names left out", (v) => 0.35 + Soc(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 3));
                Mood(v, v.Other!, "So there was talk", -3, "tense", 24);
                return $"{v.M} said there had been something, that it was silly, and that it would soon be about somebody else";
            }).Then(3, 4, (v) =>
            {
                var still = v.World.Agents.Any((a) => a.Memory.Any((m) => m.Kind == "heard" && m.About == v.Other!.Id && (m.Slant ?? 0) < 0 && m.Day * 1440 + m.Minute > v.Since));
                Recall(v, v.Other!, still ? "story" : "kind", still ? $"{v.M} told me it would pass. It has not" : $"{v.M} told me it would pass, and it did", v.Me, still ? -0.2 : 0.45, 48);
                if (!still) Mood(v, v.Other!, "Old news", 4, "content", 24);
                return still ? $"It has not blown over. {v.O} has asked {v.M} what \"soon\" meant" : $"The lane has found something else to say. {v.O} thanked {v.M} for not making it worse";
            }),
            A("stop", (v) => $"Say it was nothing, and have a word with {v.T}", "It stops at the source, or it does not", (v) => 0.15 + Dil(v) * 0.45, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", -3));
                return $"{v.M} told {v.O} it was nothing, and has gone to tell {v.T} what kind of nothing";
            }).Goes("source").Then(2, 4, (v) =>
            {
                var stopped = v.Third!.Memory.All((m) => m.Kind != "heard" || m.About != v.Other!.Id || (m.Slant ?? 0) >= 0);
                Recall(v, v.Other!, stopped ? "kind" : "story", stopped ? $"{v.M} went to the source of it" : $"{v.M} said it was nothing. It was not nothing", v.Me, stopped ? 0.55 : -0.25, 54);
                return stopped ? $"{v.T} has been heard to say something nice about {v.O}. {v.O} has asked {v.M} what that cost" : $"{v.T} is no longer talking about {v.O}. {v.T} is talking about {v.M}";
            }))
        {
            // (What was said was said: it slipping their mind, with so much else to remember, does not take it back.)
            Still = (_) => true,
            Past = (v) => $"{v.O} has stopped asking about the talk",
            Errands = new[]
            {
                D("door", (v) => To(v.Other!, v.Third!, $"To have it out with {v.T}", 12, "fight"), (v) =>
                {
                    Reactions.Stage(v.World, "row", v.Other!, v.Third!);
                    Recall(v, v.Third!, "argument", $"{v.O} came to me with every word I had said", v.Other, -0.5, 56);
                    Both(v, v.Other!, v.Third!, ("resentment", 6), ("respect", 4));
                    return $"{v.O} went up to {v.T} and repeated it, word for word";
                }, (v) => $"{v.O} went looking for {v.T}, and by the time they met it was too late in the day to be angry"),
                D("source", (v) => To(v.Me, v.Third!, $"A word with {v.T}", 12), (v) =>
                {
                    Feel(v, v.Third!, v.Me, ("friendship", -3), ("respect", 8));
                    if (!Luck(v, "source", 0.6 + Skills.Level(v.Me, "charisma") * 0.08)) { Recall(v, v.Third!, "story", $"Was told off by {v.M}, over a bit of talk", v.Me, -0.35, 46); return $"{v.M} told {v.T} what it had done to {v.O}. {v.T} said people were very sensitive"; }
                    v.Third!.Memory.RemoveAll((m) => m.Kind == "heard" && m.About == v.Other!.Id && (m.Slant ?? 0) < 0);
                    Feel(v, v.Third!, v.Other!, ("friendship", 5), ("resentment", -8));
                    return $"{v.M} told {v.T} what it had done to {v.O}, and {v.T} had not thought of that";
                }, (v) => $"{v.M} did not get hold of {v.T}, and it is still going round"),
            },
        },

        new("storm", "Somebody out in it", 2.4, (v) =>
            {
                if (Sky(v) != "storm" || !Commute.AtHome(v.Me)) return null;
                var other = One(v, Neighbours(v).Where((a) => Outside(a) && (a.Story ?? 0) == 0 && !Working(v, a)));
                return other == null ? null : new(other);
            },
            (v) => "There is a storm over the lane.",
            (v) => $"Somebody is out in it. {v.M} thinks, from the coat, that it is {v.O}.",
            A("in", "Go out and bring them in", "Wet through, for a certainty", (v) => 0.35 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.4, (v) => $"{v.M} has gone out into the storm after {v.O}").Goes("out", "in").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came out in the storm for me", v.Me, 0.85, 80);
                Feel(v, v.Other!, v.Me, ("closeness", 12), ("trust", 8));
                return $"{v.O} has brought back {v.M}'s towel, washed and ironed. Nobody has ever ironed that towel before";
            }),
            A("lamp", "Put every lamp in the window", "Something to steer by, and dry feet", (v) => 0.4 + Dil(v) * 0.15, (v) =>
            {
                foreach (var lamp in Lamps(v)) lamp.Lit = true;
                Feel(v, v.Other!, v.Me, ("friendship", 4));
                return $"Every lamp at {HomeName(v, v.Me)} is lit, and it can be seen from one end of the lane to the other";
            }).When((v) => Lamps(v).Any()).Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M}'s house was lit all through the storm", v.Me, 0.5, 52);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("familiarity", 6), ("trust", 5));
                return $"{v.O} says it was the only thing that stayed where it was";
            }),
            A("bar", "Stay in, and hope they have the sense to", "It is probably nothing", (v) => 0.4 - Fond(v, v.Other) * 0.4 - Soc(v) * 0.1, (v) => $"{v.M} stayed in, and listened to the gate").Then(1, 3, (v) =>
            {
                var minded = F(v, v.Other!, v.Me).Friendship >= 25;
                if (minded) Feel(v, v.Other!, v.Me, ("friendship", -6), ("resentment", 6));
                Recall(v, v.Other!, "story", minded ? $"{v.M} saw me go by in the storm" : $"Got home in the storm by myself, and rather enjoyed it", minded ? v.Me : null, minded ? -0.45 : 0.3, 54);
                return minded ? $"{v.O} got home through the storm, and has told {v.M} how far it is" : $"{v.O} says it was a fine storm, and has not mentioned any window";
            }))
        {
            Still = (v) => Sky(v) == "storm" && Outside(v.Other!),
            Past = (v) => Sky(v) == "storm" ? $"{v.O} has got indoors without {v.M}'s help" : "The storm has passed",
            Waits = 90,
            Hours = (6.5, 23.5),
            Errands = new[]
            {
                D("out", (v) => To(v.Me, v.Other!, $"Out after {v.O}", 2) with { Until = Now(v) + 200 }, (v) => { Tire(v.Me, 8); Feel(v, v.Other!, v.Me, ("trust", 8)); return On(v, "in"); }, (v) => $"{v.M} went out after {v.O} and came back wet, and by themselves"),
                D("in", (v) => new Going("home:" + v.Me.HomeChunkId, $"In out of the storm, to {HomeName(v, v.Me)}", 25, v.Me, v.Other!) { Until = Now(v) + 240 }, (v) =>
                {
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("trust", 5), ("familiarity", 8));
                    Mood(v, v.Other!, "In out of the storm", 6, "happy", 12);
                    return $"{v.M} brought {v.O} in, and the two of them stood dripping on the floor at {HomeName(v, v.Me)}";
                }, (v) => $"{v.M} got to {v.O}, and lost them again on the way home"),
            },
        },

        new("newcomer", "New people on the lane", 1.5, (v) =>
            {
                var tree = v.World.Life!.Family;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Family.PersonOf(tree, a.Id)?.Came is { } came && Today(v) - came <= 6 && F(v, v.Me, a).Familiarity < 34 && Family.PersonOf(tree, v.Me.Id)?.Came is not { } own));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} came to {HomeName(v, v.Other!)} {Ago(v, Family.PersonOf(v.World, v.Other!.Id)?.Came ?? Today(v))}, and knows {v.M} only by sight.",
            (v) => Say(v.Other, $"{v.O} has asked {v.M} which way the shop is, and then, a little later, asked again.", ("gruff", $"{v.O} has nodded to {v.M}, once, like somebody signing for a parcel."), ("old", $"{v.O} has already told {v.M} about the last place, and the damp."), ("keen", $"{v.O} has asked {v.M} for the names of everybody on the lane, in order."), ("shy", $"{v.O} said good morning to {v.M} yesterday, too quietly, and has been wondering since whether it was heard."), ("wag", $"{v.O} has introduced themselves to {v.M}'s gatepost, and it went well.")),
            A("loaf", "Take something round", "An hour, and something out of the larder", (v) => 0.25 + Soc(v) * 0.6, (v) => { TakeFood(v, v.Me); return $"{v.M} is going round to {HomeName(v, v.Other!)} {EveningWord(v)}, with a loaf"; }).Goes("loaf").When((v) => HasFood(v, v.Me)).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} was the first one over the step", v.Me, 0.65, 64);
                Feel(v, v.Other!, v.Me, ("closeness", 8), ("trust", 6));
                return $"{v.O} brought {v.M} the cloth back, and stayed to ask who everybody was";
            }),
            A("wave", "Wave", "Friendly, from a distance", (v) => 0.45, (v) =>
            {
                Both(v, v.Me, v.Other!, ("familiarity", 8), ("friendship", 4));
                return $"{v.M} waved to {v.O}, who looked behind to see who it was for";
            }).Then(3, 5, (v) =>
            {
                var met = F(v, v.Other!, v.Me).Familiarity >= 30;
                Recall(v, v.Other!, "story", met ? $"It began with {v.M} waving" : $"{v.M} waves", v.Me, 0.3, 40);
                Both(v, v.Me, v.Other!, ("familiarity", 8), ("friendship", 5));
                return met ? $"{v.O} and {v.M} have got past waving" : $"{v.O} waved first today. It is a start";
            }),
            A("wait", "Leave them to unpack", "Nobody wants callers before there are cups", (v) => 0.4 - Soc(v) * 0.35, (v) => $"{v.M} has decided that {v.O} would sooner be let alone for now").Then(2, 4, (v) =>
            {
                var shy = Axis(v.Other!.Traits.Sociability) < 0.45;
                Feel(v, v.Other, v.Me, shy ? ("respect", 10) : ("friendship", -4));
                if (shy) Feel(v, v.Other, v.Me, ("trust", 8), ("friendship", 5));
                Recall(v, v.Other, "story", shy ? $"{v.M} let me get the boxes open first" : $"Nobody from {HomeName(v, v.Me)} came over at all", v.Me, shy ? 0.4 : -0.25, 46);
                return shy ? $"{v.O} came across, now that there are cups, and told {v.M} it had been a relief" : $"{v.O} has asked somebody else whether {v.M} is always like that";
            }))
        {
            Still = (v) => F(v, v.Me, v.Other!).Familiarity < 45,
            Past = (v) => $"{v.O} and {v.M} have met since, without anybody arranging it",
            Errands = new[] { D("loaf", (v) => Round(v, v.Other!, $"Round to {v.O}'s with a loaf", 45, "chat", v.Me, v.Other!) with { Carry = true }, (v) =>
            {
                Feed(v.Other!, 24);
                Both(v, v.Me, v.Other!, ("familiarity", 18), ("friendship", 10), ("trust", 6));
                Company(v.Me, 14); Company(v.Other!, 18);
                return $"{v.M} took {v.O} a loaf, and they ate it standing up, off a box";
            }, (v) => $"{v.O} was out when {v.M} came with a loaf. It was left on the step") },
        },

        new("mend_theirs", "Something broken next door", 1.2, (v) =>
            {
                if (Skills.Level(v.Me, "handiness") < 1 || v.World.Life?.Works is not { Broken.Count: > 0 } works) return null;
                foreach (var (id, _) in works.Broken)
                    if (v.World.Objects.FirstOrDefault((obj) => obj.Id == id) is { } piece && piece.ChunkId != v.Me.HomeChunkId && One(v, GrownOf(Neighbours(v)).Where((a) => a.HomeChunkId == piece.ChunkId && F(v, a, v.Me).Familiarity >= 16)) is { } other) return new(other, null, null, piece.Id);
                return null;
            },
            (v) => $"The {Bare(v)} at {HomeName(v, v.Other!)} has given out, and {v.M} is known to be handy.",
            (v) => Say(v.Other, $"{v.O} has not asked. {v.O} has only described the noise it made, twice, and looked at {v.M}'s hands.", ("gruff", $"\"It's not worth your while,\" says {v.O}, who has moved the furniture back from it."), ("old", $"\"It was my own fault for speaking well of it,\" says {v.O}."), ("keen", $"{v.O} has taken it half apart already, and would rather not discuss it."), ("wag", $"{v.O} is thinking of holding a service for it.")),
            A("mend", "Go and see to it", "Most of an hour on somebody else's floor, for nothing", (v) => 0.25 + Dil(v) * 0.35 + Fond(v, v.Other) * 0.35, (v) => $"{v.M} has gone to {HomeName(v, v.Other!)} with a bag of tools").Goes("mend").Then(3, 6, (v) =>
            {
                var (worked, broken) = (v.Well ?? !Upkeep.Broken(v.World, v.Ref), Upkeep.Broken(v.World, v.Ref));
                if (!worked)
                {
                    Recall(v, v.Other!, "story", $"{v.M} came and tried to mend the {Bare(v)}", v.Me, 0.15, 46);
                    return broken ? $"{v.O}'s {Bare(v)} is still broken. {v.O} was glad that {v.M} tried" : $"{v.O}'s {Bare(v)} works again. It was not {v.M}'s mend that did it";
                }
                Recall(v, v.Other!, "kind", $"{v.M} mended the {Bare(v)}, and wanted nothing for it", v.Me, 0.6, 60);
                Feel(v, v.Other!, v.Me, ("trust", 8), ("friendship", 5));
                return broken ? $"{v.O}'s {Bare(v)} has broken down again. {v.O} says {v.M}'s mend was a good one while it lasted" : $"{v.O}'s {Bare(v)} still works, thanks to {v.M}";
            }),
            A("price", "Say what you charge", "Twelve marks, if it works", (v) => 0.3 + Dil(v) * 0.2 - Fond(v, v.Other) * 0.2, (v) => $"{v.M} has gone to {HomeName(v, v.Other!)} with a bag of tools and a price").Goes("price").When((v) => Purse(v, v.Other!) >= 12).Then(3, 5, (v) =>
            {
                var mended = v.Well ?? !Upkeep.Broken(v.World, v.Ref);
                Recall(v, v.Other!, "story", mended ? $"{v.M} mended the {Bare(v)} for twelve marks, and did it well" : $"{v.M} could not mend the {Bare(v)}, and did not charge", v.Me, 0.25, 44);
                Feel(v, v.Other!, v.Me, ("respect", 8));
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id).Take(3)) Feel(v, one, v.Me, ("respect", 4));
                return mended ? $"{v.O} has told people that {v.M} is worth the twelve marks" : $"{v.O} has told people that {v.M} tried, and charged nothing";
            }),
            Hidden("owed", 3, 5, (v) =>
            {
                if (Purse(v, v.Other!) >= 12 && Hand(v, v.Other!, v.Me, 12, "A mend"))
                {
                    Feel(v, v.Me, v.Other!, ("trust", 6));
                    Recall(v, v.Me, "kind", $"{v.O} paid me for the {Bare(v)} as soon as they could", v.Other, 0.35, 46);
                    return $"{v.O} has paid {v.M} the twelve marks for the {Bare(v)}";
                }
                Feel(v, v.Me, v.Other!, ("trust", -6));
                Recall(v, v.Me, "story", $"{v.O} still owes me twelve marks for the {Bare(v)}", v.Other, -0.3, 48);
                return $"{v.O} still owes {v.M} twelve marks for mending the {Bare(v)}";
            }),
            A("show", (v) => $"Show {v.O} how it is done", "Slower. But then it is theirs to mend", (v) => 0.2 + Soc(v) * 0.35 + Fun(v) * 0.1, (v) => $"{v.M} is going round {EveningWord(v)} to show {v.O} which end is which").Goes("show").Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "handiness", 6);
                Recall(v, v.Other!, "kind", $"{v.M} stood back and let me do it", v.Me, 0.55, 58);
                Recall(v, v.Me, "story", $"{v.O} does small repairs without me now", v.Other, 0.4, 48);
                return $"{v.O} has started doing small repairs at {HomeName(v, v.Other!)}, with what {v.M} taught them";
            }))
        {
            Still = (v) => Upkeep.Broken(v.World, v.Ref),
            Past = (v) => $"Somebody else has been to {v.O}'s about the {Bare(v)}, and it works",
            Errands = new[]
            {
                D("mend", (v) => v.World.Objects.FirstOrDefault((obj) => obj.Id == v.Ref) is { } piece ? At(piece, $"Mending the {Bare(v)} at {v.O}'s", 40, v.Me) : null, (v) => Mends(v, 0) ? Went($"{v.M} mended the {Bare(v)} at {v.O}'s", true) : Went($"{v.M} tried to mend {v.O}'s {Bare(v)}, and it is still broken", false), (v) => $"{v.M} never got to {v.O}'s {Bare(v)}") with { While = StillBroken, Moot = MendedAlready },
                D("price", (v) => v.World.Objects.FirstOrDefault((obj) => obj.Id == v.Ref) is { } piece ? At(piece, $"Mending the {Bare(v)} at {v.O}'s", 40, v.Me) : null, (v) =>
                {
                    if (!Mends(v, 0)) return Went($"{v.M} could not mend {v.O}'s {Bare(v)}, and took nothing for it", false);
                    return Hand(v, v.Other!, v.Me, 12, "A mend") ? Went($"{v.M} mended the {Bare(v)} for {v.O}, and was paid twelve marks", true) : Went($"{v.M} mended {v.O}'s {Bare(v)}. {v.O} did not have the twelve marks, and owes them", true) with { As = "owed" };
                }, (v) => $"{v.M} never got to {v.O}'s {Bare(v)}") with { While = StillBroken, Moot = MendedAlready },
                D("show", (v) => v.World.Objects.FirstOrDefault((obj) => obj.Id == v.Ref) is { } piece ? At(piece, $"The {Bare(v)} at {v.O}'s, and a lesson", 55, v.Me, v.Other!) with { Act = "talk", From = Evening(v), Until = Evening(v) + 200 } : null, (v) =>
                {
                    Learn(v, v.Other!, "handiness", 14);
                    Both(v, v.Me, v.Other!, ("familiarity", 8), ("friendship", 6), ("respect", 5));
                    return Mends(v, 0.1) ? Went($"{v.O} mended the {Bare(v)}, with {v.M} showing how", true) : Went($"{v.O} and {v.M} worked on the {Bare(v)} all evening. It is still broken, but {v.O} knows how it goes together now", false);
                }, (v) => $"{v.M} and {v.O} did not get to work on the {Bare(v)} together") with { While = StillBroken, Moot = MendedAlready },
            },
        },

        new("pupil", "Somebody wants to learn", 1, (v) =>
            {
                foreach (var skill in Skills.IDS.OrderByDescending((id) => Skills.Points(v.Me, id)))
                {
                    if (Skills.Level(v.Me, skill) < 2) return null;
                    if (One(v, Others(v).Where((a) => Aging.YearsOf(a) >= 10 && Skills.Level(a, skill) < Skills.Level(v.Me, skill) - 1 && F(v, a, v.Me).Familiarity >= 24 && !BadBlood(v, a, v.Me))) is { } other) return new(other, null, skill, $"{Skills.Points(other, skill):0.##}");
                }
                return null;
            },
            (v) => $"{v.M} is good at {Craft(v)}, and it has been noticed.",
            (v) => Say(v.Other, $"{v.O} would like to be shown how.", ("child", $"\"Can you show me? Is it hard? I bet it isn't. Can I start with the hard bit?\" That is {v.O}."), ("teen", $"{v.O} asked {v.M} about it, sort of, while looking at something else."), ("gruff", $"\"I'm not too old to learn a thing,\" says {v.O}, as if somebody had said so."), ("old", $"{v.O} always meant to learn, and has run out of reasons."), ("keen", $"{v.O} would like to be shown how, properly, from the beginning, and has bought a notebook."), ("shy", $"{v.O} has asked whether {v.M} would mind very much if somebody watched."), ("wag", $"{v.O} has tried it alone. There is a mark on the ceiling.")),
            A("teach", "Show them, properly", "Two evenings of yours. They may get better than you", (v) => 0.25 + Soc(v) * 0.3 + Dil(v) * 0.2 + Fond(v, v.Other) * 0.2, (v) => $"{v.O} is coming to {v.M} {EveningWord(v)}, for a first lesson").Goes("lesson").Then(2, 3, (v) => Off(v, "again")),
            A("fee", "Teach them, for ten marks", "One long evening, and it is paid for", (v) => 0.2 + Dil(v) * 0.25 + (Purse(v, v.Me) < 25 ? 0.25 : 0), (v) => $"{v.O} is coming to {v.M} {EveningWord(v)}, with ten marks").Goes("paid").When((v) => Grown.Is(v.Other!) && v.Other!.HouseholdId != v.Me.HouseholdId && Purse(v, v.Other!) >= 10).Then(4, 6, (v) =>
            {
                if (v.Well == false)
                {
                    Recall(v, v.Other!, "story", $"I still owe {v.M} ten marks for the lesson", v.Me, -0.2, 48);
                    Recall(v, v.Me, "story", $"{v.O} still owes me ten marks for a lesson", v.Other, -0.3, 48);
                    Feel(v, v.Me, v.Other!, ("trust", -5));
                    return $"{v.O} still owes {v.M} ten marks for the lesson";
                }
                Learn(v, v.Other!, v.What!, 4);
                Recall(v, v.Other!, "story", $"Paid {v.M} ten marks for a lesson, and it was worth it", v.Me, 0.4, 50);
                Feel(v, v.Other!, v.Me, ("respect", 8));
                return $"{v.O} is still using what {v.M} taught them, and says the lesson was worth ten marks";
            }),
            A("no", "Say there is a book about it", "Your evenings stay your own", (v) => 0.4 - Soc(v) * 0.25, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -3));
                Learn(v, v.Me, v.What!, 4);
                return $"{v.M} told {v.O} there was a very good book about it, and then, having thought of the book, read it again";
            }).Then(4, 6, (v) =>
            {
                var read = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (read) Learn(v, v.Other, v.What!, 9);
                Recall(v, v.Other, "story", read ? $"{v.M} sent me to a book, and the book was good" : $"{v.M} could not spare an evening to show me", v.Me, read ? 0.25 : -0.3, 44);
                return read ? $"{v.O} has read the book, and has begun, now and then, to correct {v.M}" : $"{v.O} has the book. It is holding a window open";
            }))
        {
            Still = (v) => Skills.Level(v.Other!, v.What!) < Skills.Level(v.Me, v.What!),
            Past = (v) => $"{v.O} has learned it somewhere else, and is as good as {v.M} now",
            Errands = new[]
            {
                D("lesson", (v) => Round(v, v.Me, $"A lesson in {Craft(v)}", 55, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Other!, v.What!, 10); Learn(v, v.Me, v.What!, 2); Tire(v.Me, 5);
                    Both(v, v.Me, v.Other!, ("familiarity", 6), ("respect", 6), ("friendship", 4));
                    return $"{v.M} gave {v.O} a first lesson in {Craft(v)}. It was mostly about what not to do";
                }, (v) => $"{v.O}'s first lesson did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("again", (v) => Round(v, v.Me, $"A second lesson in {Craft(v)}", 55, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Other!, v.What!, 14); Tire(v.Me, 5);
                    Recall(v, v.Other!, "kind", $"Everything I know about {Craft(v)}, {v.M} showed me", v.Me, 0.65, 66);
                    Recall(v, v.Me, "story", $"{v.O} did it without looking at me for a nod", v.Other, 0.5, 52);
                    Mood(v, v.Me, $"{v.O} is coming on", 6, "happy", 24);
                    return $"{v.O} did it right the whole way through, and only then looked round to see if {v.M} had been watching";
                }, (v) => $"{v.O} and {v.M} never had the second lesson. One was enough to be dangerous"),
                D("paid", (v) => Round(v, v.Me, $"A paid lesson in {Craft(v)}", 75, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Other!, v.What!, 16); Tire(v.Me, 8);
                    return Hand(v, v.Other!, v.Me, 10, "A lesson") ? Went($"{v.M} gave {v.O} a lesson in {Craft(v)}, and was paid ten marks", true) : Went($"{v.M} gave {v.O} a lesson in {Craft(v)}. {v.O} did not have the ten marks, and owes them", false);
                }, (v) => $"{v.O}'s lesson with {v.M} did not happen, and nothing was paid"),
            },
        },

        new("records", "Music through the wall", 1.6, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Playing(v, a) && F(v, v.Me, a).Familiarity >= 8));
                return other == null || !Commute.AtHome(v.Me) ? null : new(other);
            },
            (v) => $"It is {Time.FormatClock(v.World.Clock.Minute)}, and {v.O} has the music on.",
            (v) => Say(v.Me, $"It is the one with the trumpet. {v.M} knows it quite well by now.", ("gruff", $"{v.M} was asleep by nine for forty years, and sees no reason to stop."), ("old", $"{v.M} danced to this once. It was quieter then."), ("keen", $"{v.M} is up early tomorrow, and has said so to the wall."), ("wag", $"{v.M} is conducting it, with a spoon, against {v.M}'s own better judgement.")),
            A("ask", "Go over and ask for quiet", "Civil. It costs you your slippers", (v) => 0.3 + Dil(v) * 0.3, (v) => $"{v.M} has gone across in a coat to ask {v.O} about the trumpet").Goes("ask").Then(2, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} came over in slippers, and was decent about it", v.Me, 0.3, 46);
                Both(v, v.Me, v.Other!, ("friendship", 4), ("familiarity", 5));
                return $"{v.O} has asked {v.M} what hour would suit. They have settled on ten";
            }),
            A("join", "Go over and listen", "If it cannot be beaten. You will be tired tomorrow", (v) => 0.05 + Fun(v) * 0.6, (v) => $"{v.M} has gone across to {v.O}'s, and not to complain").Goes("join").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came to complain, and stayed for the other side", v.Me, 0.55, 56);
                Recall(v, v.Me, "story", $"The trumpet, at {v.O}'s, at all hours", v.Other, 0.5, 52);
                return $"{v.O} and {v.M} have been heard arguing about which side is better";
            }),
            A("bear", "Put a pillow over your head", "It will stop. It always stops", (v) => 0.35 - Soc(v) * 0.2 + Dil(v) * 0.1, (v) => { Mood(v, v.Me, "The one with the trumpet", -3, "tense", 14); return $"{v.M} lay and listened to all of it"; }).Then(2, 4, (v) =>
            {
                var fond = Fun(v) > 0.45;
                Recall(v, v.Me, "story", fond ? $"I can sing {v.O}'s trumpet record right through" : $"{v.O} and that trumpet", v.Other, fond ? 0.3 : -0.25, 44);
                if (fond) Cheer(v.Me, 14); else Feel(v, v.Me, v.Other!, ("resentment", 6));
                return fond ? $"{v.M} was heard whistling the one with the trumpet, and stopped at once" : $"{v.M} knows every note of {v.O}'s trumpet record, and wishes otherwise";
            }))
        {
            Still = (v) => Playing(v, v.Other!),
            Past = (v) => $"{v.O}'s music stopped of its own accord",
            Waits = 45, Hours = (20.75, 23.75),
            Errands = new[]
            {
                D("ask", (v) => To(v.Me, v.Other!, $"Over to {v.O}'s, about the music", 6) with { Until = Now(v) + 100 }, (v) =>
                {
                    Feel(v, v.Other!, v.Me, ("respect", 5), ("familiarity", 5));
                    Mood(v, v.Me, "Quiet", 5, "content", 12);
                    return $"{v.M} stood in {v.O}'s room in a coat and slippers, and the trumpet stopped";
                }, (v) => $"By the time {v.M} had found the other slipper, {v.O} had turned it off"),
                D("join", (v) => To(v.Me, v.Other!, $"Over to {v.O}'s, for the music", 45, "joke") with { Until = Now(v) + 100 }, (v) =>
                {
                    Tire(v.Me, 10); Cheer(v.Me, 24); Cheer(v.Other!, 14);
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 6), ("familiarity", 8));
                    return $"{v.M} heard both sides of it at {v.O}'s, and one of them twice";
                }, (v) => $"{v.O} had gone to bed by the time {v.M} got there"),
            },
        },

        new("old_row", "A thing left unsaid", 1.2, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind is "argument" or "offended" or "let_down" && m.Id != null && m.About != null && Today(v) - m.Day is >= 3 and <= 30 && Who(v, m.About) != null)) is not { } row) return null;
                var other = Who(v, row.About)!;
                return F(v, v.Me, other).Resentment < 10 ? null : new(other, null, row.Text, row.Id);
            },
            (v) => $"\"{v.What}\". That was {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "a while back")}, and {v.M} still minds.",
            (v) => Say(v.Me, $"{v.M} has gone on having the conversation with {v.O} since, alone, and winning it.", ("gruff", $"{v.M} has nothing to say about it, and has said so to three people."), ("old", $"\"I have buried better quarrels than this one,\" says {v.M}, who has not buried it."), ("teen", $"{v.M} is fine. {v.M} is completely fine."), ("keen", $"{v.M} has made a list of what to say to {v.O}. It has headings."), ("shy", $"{v.M} has thought of the right thing to say to {v.O}. It came to {v.M} in the bath, days late.")),
            A("send", "Put it in a letter", "It is said well, and nobody interrupts", (v) => 0.35 + Dil(v) * 0.25 - Soc(v) * 0.1, (v) => $"{v.M} has written {v.O} six lines, and is taking them over by hand").Goes("letter").Then(2, 4, (v) =>
            {
                if (Luck(v, "lines", 0.45 + Skills.Level(v.Me, "writing") * 0.1 + Fond(v, v.Other) * 0.2))
                {
                    Both(v, v.Me, v.Other!, ("resentment", -22), ("friendship", 8), ("trust", 8));
                    Recall(v, v.Other!, "kind", $"{v.M} wrote to me, and meant it", v.Me, 0.5, 58);
                    if (Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.4;
                    return $"{v.O} has answered {v.M}'s letter. It was five lines, and one of them was sorry";
                }
                Recall(v, v.Me, "story", $"{v.O} never answered my letter", v.Other, -0.4, 50);
                return $"{v.O} has not mentioned the letter. {v.M} has stopped mentioning that {v.M} has noticed";
            }),
            A("go", "Go and say it to their face", "It will be said worse, and be over", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} has gone to say it to {v.O}").Goes("face").Then(3, 5, (v) =>
            {
                var well = F(v, v.Other!, v.Me).Resentment + F(v, v.Me, v.Other!).Resentment < 40;
                Recall(v, v.Other!, well ? "kind" : "argument", well ? $"{v.M} came and said it to my face" : $"{v.M} came round to have it out twice", v.Me, well ? 0.5 : -0.45, 56);
                return well ? $"{v.O} and {v.M} are speaking again, a little too politely, like people carrying a wardrobe" : $"{v.O} would like nothing more to be said, and has said so to everybody";
            }),
            A("let", "Let it go", "It costs nothing but the last word", (v) => 0.4 - Soc(v) * 0.15, (v) =>
            {
                Feel(v, v.Me, v.Other!, ("resentment", -12));
                return $"{v.M} has decided to let it go, and feels very large about it";
            }).Then(4, 6, (v) =>
            {
                var gone = F(v, v.Me, v.Other!).Resentment < 14;
                if (gone && Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.5;
                Recall(v, v.Me, "story", gone ? $"I had something against {v.O}, and cannot find it" : $"I let it go with {v.O}. It came back", v.Other, gone ? 0.25 : -0.2, 44);
                Both(v, v.Me, v.Other!, ("resentment", gone ? -8 : 3), ("familiarity", 2));
                return gone ? $"{v.M} met {v.O}, and only remembered afterwards that they were not on terms" : $"{v.M} has let it go with {v.O} three times now";
            }))
        {
            Still = (v) => F(v, v.Me, v.Other!).Resentment >= 6,
            Past = (v) => $"{v.M} finds there is nothing left to say to {v.O} about it",
            Errands = new[]
            {
                D("letter", (v) => new Going("door:" + v.Other!.HomeChunkId, $"A letter for {v.O}", 2, v.Me) { Act = "stay" }, (v) =>
                {
                    Feel(v, v.Me, v.Other!, ("resentment", -10));
                    Mood(v, v.Me, "Said it, in six lines", 5, "content", 24);
                    return $"{v.M} put the letter through {v.O}'s door, and walked away faster than was dignified";
                }, (v) => $"{v.M} has carried the letter to {v.O} about all day, and still has it"),
                D("face", (v) => To(v.Me, v.Other!, $"To have it out with {v.O}", 18, "apology"), (v) =>
                {
                    Learn(v, v.Me, "charisma", 2);
                    var well = Luck(v, "face", 0.5 + Skills.Level(v.Me, "charisma") * 0.1);
                    Both(v, v.Me, v.Other!, ("resentment", well ? -26 : 8), ("closeness", 5));
                    if (well) { if (Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.4; } else Reactions.Stage(v.World, "row", v.Me, v.Other!);
                    return well ? $"{v.M} said it to {v.O}, badly, and it was all right" : $"{v.M} said it to {v.O}, and {v.O} had some things to say as well";
                }, (v) => $"{v.M} could not find {v.O}, and has gone back to winning it alone"),
            },
        },

        new("two_cooks", "Two cooks, one table", 1, (v) =>
            {
                if (Skills.Level(v.Me, "cooking") < 2 || v.World.Town == null) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Skills.Level(a, "cooking") >= 2 && !BadBlood(v, v.Me, a)));
                return other == null || Saturday(v) - Today(v) < 1 ? null : new(other, null, $"{Saturday(v):0}");
            },
            (v) => $"{v.M} and {v.O} can both cook, and people have been careless enough to say so in front of each.",
            (v) => Say(v.Other, $"{v.O} is for settling it: two pies, on the Green, on Saturday, and whoever turns up to judge.", ("gruff", $"\"Saturday,\" says {v.O}. \"The Green. Bring a pie.\""), ("old", $"{v.O} says that in {v.O}'s day it was settled with pies, on the Green, on a Saturday, and nobody was the worse for it."), ("keen", $"{v.O} has proposed two pies, on the Green, on Saturday, with a system of points."), ("shy", $"{v.O} has said, very fast, that {v.O} is making a pie on Saturday, for the Green, and that {v.M} might too, or not."), ("wag", $"{v.O} has challenged {v.M} to pies at noon, on Saturday, on the Green.")),
            A("enter", "Pies, then", "One of you will win, and both will know it", (v) => 0.3 + Dil(v) * 0.25 + Fun(v) * 0.2, (v) => Table(v, v.Me, $"{v.M} and {v.O}'s pies") ? $"It is to be pies: {v.M} against {v.O}, on the Green, on Saturday" : $"There is something else on the Green on Saturday, and the pies are off").Goes("pies").Then(2, 5, (v) =>
            {
                Both(v, v.Me, v.Other!, ("respect", 8), ("familiarity", 6));
                Recall(v, v.Other!, "story", $"Pies against {v.M}, on the Green", v.Me, 0.35, 52);
                return $"{v.O} has asked {v.M} what was in the crust. {v.M} has told {v.O} nearly all of it";
            }),
            A("share", "Suggest one pie between you", "An evening of arguing about nutmeg. Nobody wins", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Other) * 0.2, (v) => $"{v.O} is coming to {v.M}'s {EveningWord(v)}, with a rolling pin").Goes("share").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"One pie, with {v.M}, and the nutmeg was right", v.Me, 0.55, 58);
                Recall(v, v.Me, "story", $"One pie, with {v.O}, and the nutmeg was wrong", v.Other, 0.5, 54);
                return $"{v.M} and {v.O} each tell people it was the other's idea about the nutmeg";
            }),
            A("eat", "Offer to do the eating", "Somebody has to. They will watch your face", (v) => 0.25 + Neat(v) * 0.15 + Fun(v) * 0.15, (v) => Table(v, v.Other!, $"{v.O}'s pies") ? $"{v.O} is making pies on Saturday, on the Green, and {v.M} is to be the judge of them" : $"There is something else on the Green on Saturday, and the pies are off").Goes("judge").Then(2, 4, (v) =>
            {
                var fair = Dil(v) > 0.4;
                Feel(v, v.Other!, v.Me, fair ? ("respect", 12) : ("resentment", 6));
                Recall(v, v.Other!, "story", fair ? $"{v.M} was fair about the crust" : $"{v.M} made a remark about the crust", v.Me, fair ? 0.4 : -0.3, 50);
                return fair ? $"{v.O} has changed the crust, as {v.M} said, and it is better, which {v.O} has admitted" : $"{v.M}'s remark about the crust has travelled further than the pie";
            }))
        {
            Errands = new[]
            {
                D("pies", (v) => Pies(v, v.Me) is { } item ? new Going("event:" + item.Id, $"Pies, on the Green", 40, v.Me, v.Other!) { From = item.StartsAt - 100, Until = item.EndsAt - 15, Carry = true, Tone = "meal" } : null, (v) =>
                {
                    var mine = Skills.Points(v.Me, "cooking") + Life.Hash(v.World, v.Id, "pie") * 34 > Skills.Points(v.Other!, "cooking") + Life.Hash(v.World, v.Id, "their pie") * 34;
                    var (up, down) = mine ? (v.Me, v.Other!) : (v.Other!, v.Me);
                    foreach (var one in new[] { v.Me, v.Other! }) Learn(v, one, "cooking", 4);
                    Life.AddMoodlet(v.World, up, "story-pie", "The better pie", 10, "happy", 2880);
                    Recall(v, down, "story", $"Second to {Life.First(up)}, by a crust", up, Axis(down.Traits.Sociability) > 0.5 ? 0.15 : -0.3, 52);
                    var crowd = (Pies(v, v.Me)?.Came ?? new()).Select((id) => Who(v, id)).Where((a) => a != null && a != v.Me && a != v.Other).Select((a) => a!).ToList();
                    foreach (var one in crowd) { Feed(one, 25); Recall(v, one, "meal", $"{Life.First(up)}'s pie, on the Green", up, 0.4, 44); }
                    return crowd.Count == 0 ? $"{v.M} and {v.O} ate each other's pies on the Green, there being nobody else to. Both say {Life.First(up)}'s was the better" : $"{Life.First(up)}'s pie went first. {Journal.And(crowd.Take(3).Select(Life.First).ToList())} saw to that, and to {Life.First(down)}'s as well";
                }, (v) => $"The pies never met. {v.M} and {v.O} have each eaten their own"),
                D("share", (v) => Round(v, v.Me, "One pie, two cooks", 60, "joke", v.Me, v.Other!), (v) =>
                {
                    foreach (var one in new[] { v.Me, v.Other! }) { Learn(v, one, "cooking", 8); Feed(one, 25); }
                    Both(v, v.Me, v.Other!, ("friendship", 8), ("familiarity", 8), ("closeness", 5));
                    return $"{v.M} and {v.O} made one pie between them, and disagreed about the nutmeg until it was eaten";
                }, (v) => $"The pie with two cooks had one, or none: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("judge", (v) => Pies(v, v.Other!) is { } item ? new Going("event:" + item.Id, $"Judging {v.O}'s pies", 25, v.Me, v.Other!) { From = item.StartsAt - 100, Until = item.EndsAt - 15, Tone = "meal" } : null, (v) =>
                {
                    Feed(v.Me, 45); Cheer(v.Me, 10); Learn(v, v.Other!, "cooking", 6);
                    return $"{v.M} ate a slice of each of {v.O}'s pies on the Green, and took a long time about it";
                }, (v) => $"{v.O}'s pies went unjudged"),
            },
        },
    };

    static bool Outside(Agent a) => !Weathers.IsSheltered(a.X, a.Z) && !Channels.RunningActivities(a).Any((action) => action.Type is "shift" or "ride");
    static List<SimObject> Lamps(StoryView v) => v.World.Objects.Where((obj) => obj.ChunkId == v.Me.HomeChunkId && obj.Lit != null).ToList();
    static bool Playing(StoryView v, Agent a) => a.Action is { Type: "use", ObjectId: { } id } && v.World.Objects.FirstOrDefault((obj) => obj.Id == id) is { } piece && ObjectActions.FixtureOf(piece) is "stereo" or "radio" && piece.ChunkId == a.HomeChunkId;
    static List<Agent> Kindly(StoryView v) => GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id && a.HouseholdId != v.Other.HouseholdId && F(v, a, v.Other).Friendship >= 20 && !LifeGoals.Played(v.World, a)).OrderByDescending((a) => F(v, a, v.Other!).Friendship).ThenBy((a) => a.Id, StringComparer.Ordinal).Take(3).ToList();
    static double Saturday(StoryView v) => Today(v) + (5 - Calendar.WeekdayIndex(Today(v)) + 7) % 7;
    static TownEvent? Pies(StoryView v, Agent host) => v.World.Town?.Events.LastOrDefault((item) => item.HostId == host.Id && item.Kind == "gathering" && item.Day == Marks(v) && item.Title.Contains("pies", StringComparison.Ordinal));
    static bool Table(StoryView v, Agent host, string title) => Happenings.HostGathering(v.World, host.Id, "gathering", title, Marks(v), 12 * 60, 15 * 60, "cinder-green", Others(v).Append(v.Me).Where((a) => a.Id != host.Id).Select((a) => a.Id)) != null;

    static bool StillBroken(StoryView v) => Upkeep.Broken(v.World, v.Ref);
    static string MendedAlready(StoryView v) => $"{v.O}'s {Bare(v)} was working again before {v.M} could mend it";

    static bool Mends(StoryView v, double more)
    {
        Tire(v.Me, 7);
        Learn(v, v.Me, "handiness", 3);
        Feel(v, v.Other!, v.Me, ("friendship", 6), ("respect", 6));
        if (v.Ref == null || !Upkeep.Broken(v.World, v.Ref) || !Luck(v, "mend", Upkeep.MendChance(v.World, v.Me) + 0.15 + more)) return !Upkeep.Broken(v.World, v.Ref);
        Upkeep.Fix(v.World, v.Ref, Math.Max(0, 30 - Skills.Level(v.Me, "handiness") * 6));
        return true;
    }
}
