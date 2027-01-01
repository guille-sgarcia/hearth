using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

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
        new("confidence", "A secret to keep", 5, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind == "trusted_with_secret" && m.Id != null && m.About != null && Today(v) - m.Day <= 28)) is not { } told || Who(v, told.About) is not { } other) return null;
                var asks = One(v, Neighbours(v).Where((a) => a.Id != other.Id && a.HouseholdId != other.HouseholdId && F(v, a, v.Me).Friendship >= 16 && F(v, a, other).Familiarity >= 12));
                return asks == null ? null : new(other, asks, null, told.Id);
            },
            (v) => $"{v.O} told {v.M} a secret {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "lately")}, and asked {v.M} not to repeat it.",
            (v) => $"{v.T} has noticed, and wants to know what it was. " + Say(v.Third, $"\"You can tell me,\" says {v.T}.", ("gruff", "\"Yes or no. I'll not ask twice.\""), ("old", "\"At my age, dear, who would I tell?\""), ("keen", "\"I'd rather know now than be the last to know.\""), ("shy", "\"You don't have to. I only… you don't have to.\""), ("wag", "\"Go on. I'm a very good listener.\"")),
            A("keep", "Keep the secret", "The one who asked will be a little put out", (v) => 0.35 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Third!, v.Me, ("friendship", -3), ("respect", 4));
                return $"{v.M} would not tell {v.T} what {v.O} had said";
            }).Then(2, 4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 14), ("friendship", 8), ("closeness", 8));
                Recall(v, v.Other!, "kind", $"{v.M} was asked, and said nothing", v.Me, 0.7, 62);
                Mood(v, v.Me, $"{v.O} knows who can be trusted", 6, "happy", 24);
                return $"{v.O} has heard that {v.M} was asked, and said nothing. {v.O} trusts {v.M} more for it";
            }),
            A("nod", (v) => $"Tell {v.T}", "It brings you closer, until it gets back", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Third) * 0.25 - Fond(v, v.Other) * 0.4, (v) => $"{v.M} is going to tell {v.T} what {v.O} said").Goes("tell").Then(2, 5, (v) =>
            {
                if (!SocialStories.FoundOut(v.World, v.Me, v.Third!, v.Other!)) return $"{v.O} never found out that {v.M} told {v.T} the secret";
                Mood(v, v.Other!, "My secret was told", -8, "angry", 30);
                Recall(v, v.Me, "story", $"{v.O} knows it was me who told", v.Other, -0.5, 52);
                return $"{v.O} has found out that {v.M} told {v.T} the secret, and is angry";
            }),
            A("warn", (v) => $"Warn {v.O} that {v.T} is asking", "They can decide for themselves what to say", (v) => 0.2 + Dil(v) * 0.3 + Soc(v) * 0.25, (v) => $"{v.M} is going to warn {v.O} that {v.T} is asking").Goes("warn").Then(1, 3, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("trust", 8), ("familiarity", 8), ("friendship", 5));
                Recall(v, v.Other!, "kind", $"{v.M} came and told me before I heard it elsewhere", v.Me, 0.55, 54);
                Recall(v, v.Third!, "story", $"{v.O} was open with me about it", v.Other, 0.4, 44);
                return $"{v.O} has decided to be open with {v.T} about it, and is glad {v.M} gave warning";
            }))
        {
            // (What was said was said: it slipping their mind, with so much else to remember, does not take it back.)
            Still = (_) => true,
            Past = (v) => $"Nobody is asking {v.M} about {v.O}'s secret any more",
            Errands = new[] { D("tell", (v) => To(v.Me, v.Third!, $"To tell {v.T} a secret", 12, "confide"), (v) =>
            {
                Both(v, v.Me, v.Third!, ("closeness", 10), ("friendship", 7));
                Company(v.Me, 14);
                SocialStories.Leak(v.World, v.Me, v.Third!, v.Other!);
                return $"{v.M} told {v.T} what {v.O} had said in confidence";
            }, (v) => $"{v.M} did not get to tell {v.T}, and the secret is still safe"), D("warn", (v) => To(v.Me, v.Other!, $"Gone to warn {v.O}", 12, "confide"), (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 8), ("respect", 6));
                Mood(v, v.Other!, "Somebody is asking", -4, "tense", 24);
                return $"{v.M} warned {v.O} that {v.T} was asking, and that nothing had been said";
            }, (v) => $"{v.M} did not get to warn {v.O}") },
        },

        new("late_lamp", "Somebody on their own", 3, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Alone(v, a) && a.Needs.Social < 58 && F(v, v.Me, a).Familiarity >= 8 && !BadBlood(v, v.Me, a)));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} lives alone, and has not had much company lately.",
            (v) => $"{v.M} thinks {v.O} may be lonely, and wonders whether to do something about it.",
            A("knock", (v) => $"Call on {v.O}", "An evening's company for both of you", (v) => 0.25 + Soc(v) * 0.35 + Fond(v, v.Other) * 0.4, (v) => $"{v.M} is going to call on {v.O} {EveningWord(v)}").Goes("egg").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came to see me when I was lonely", v.Me, 0.75, 70);
                Feel(v, v.Other!, v.Me, ("trust", 10), ("closeness", 8));
                return $"{v.O} has told {v.M} how much that evening helped";
            }),
            A("word", "Ask a few friends to look in", "More company for them, though they may not like being talked about", (v) => 0.2 + Dil(v) * 0.3, (v) =>
            {
                foreach (var one in Kindly(v)) Wants.Offer(v.World, one, "talk", v.Other!.Id, $"Look in on {v.O}", true);
                return $"{v.M} asked {Journal.And(Kindly(v).Select(Life.First).ToList())} to look in on {v.O}";
            }).When((v) => Kindly(v).Count > 0).Then(2, 4, (v) =>
            {
                if (v.Other!.Needs.Social < 40)
                {
                    Recall(v, v.Me, "story", $"I told people about {v.O}, and nobody went", v.Other, -0.2, 46);
                    return $"{v.O} is still short of company, although {v.M} asked people to look in";
                }
                var proud = Axis(v.Other.Traits.Sociability) < 0.35;
                Feel(v, v.Other, v.Me, proud ? ("resentment", 10) : ("friendship", 10));
                Recall(v, v.Other, proud ? "story" : "kind", proud ? $"{v.M} had people feeling sorry for me" : $"People have looked in, and it was {v.M} who began it", v.Me, proud ? -0.4 : 0.6, 58);
                return proud ? $"{v.O} has had more company lately, but did not like finding out that {v.M} had asked for it" : $"{v.O} has had more company lately, and has thanked {v.M} for it";
            }),
            A("leave", "Give them some privacy tonight", "They may be perfectly happy alone, or they may not", (v) => 0.4 - Fond(v, v.Other) * 0.3, (v) => $"{v.M} decided not to disturb {v.O}").Then(3, 5, (v) =>
            {
                var well = v.Other!.Needs.Social >= 45;
                Recall(v, v.Me, "story", well ? $"{v.O} was fine without me" : $"I knew {v.O} was lonely, and did nothing", v.Other, well ? 0.15 : -0.35, 48);
                if (well) Feel(v, v.Other, v.Me, ("respect", 6));
                else Mood(v, v.Me, "Should have called on them", -3, "sad", 20);
                return well ? $"{v.O} has had company again, without {v.M}'s help" : $"{v.O} is still mostly alone, and {v.M} feels bad about it";
            }))
        {
            Still = (v) => Alone(v, v.Other!) && v.Other!.Needs.Social < 75,
            Past = (v) => $"{v.O} has had company since, and did not need {v.M}'s",
            Errands = new[] { D("egg", (v) => Round(v, v.Other!, $"Calling on {v.O}", 45, "confide", v.Me, v.Other!), (v) =>
            {
                Company(v.Other!, 26); Company(v.Me, 16);
                Both(v, v.Me, v.Other!, ("closeness", 8), ("friendship", 7), ("familiarity", 8));
                return $"{v.M} spent the evening with {v.O}, and both of them enjoyed it";
            }, (v) => $"{v.M} and {v.O} did not meet that evening after all") with { Anyway = true } },
        },

        new("peacemaker", "Two friends who have fallen out", 5, (v) =>
            {
                foreach (var bond in v.World.Life!.Bonds)
                {
                    if (bond.Feud == "" || bond.A == v.Me.Id || bond.B == v.Me.Id || Who(v, bond.A) is not { } a || Who(v, bond.B) is not { } b) continue;
                    if (a.HouseholdId != b.HouseholdId && Warm(v, v.Me, a) >= 12 && Warm(v, v.Me, b) >= 12) return new(a, b);
                }
                return null;
            },
            (v) => $"{v.O} and {v.T} are at odds, and {v.M} is on good terms with both.",
            (v) => $"{v.O} has asked {v.M} to pass on an angry message to {v.T}. " + Say(v.Other, "\"Tell them I'm still waiting for an apology.\"", ("gruff", "\"Tell them I've nothing to say to them.\""), ("teen", "\"Just tell them I'm not talking to them.\""), ("child", "\"Tell them they're mean.\""), ("wag", "\"Tell them I'm not speaking to them. Say it slowly.\"")),
            A("table", "Invite them both, and get them talking", "It may settle the quarrel, or make it worse", (v) => 0.2 + Soc(v) * 0.6, (v) => $"{v.M} has invited {v.O} and {v.T} for {EveningWord(v)}, without telling either about the other").Goes("table").Then(3, 5, (v) =>
            {
                if (BadBlood(v, v.Other!, v.Third!))
                {
                    foreach (var one in new[] { v.Other!, v.Third! }) { Recall(v, one, "story", $"{v.M} invited me without saying who else was coming", v.Me, -0.3, 50); Feel(v, one, v.Me, ("trust", -4)); }
                    return $"{v.O} and {v.T} are still not speaking, and both are annoyed with {v.M}";
                }
                foreach (var one in new[] { v.Other!, v.Third! }) Recall(v, one, "kind", $"{v.M} got us talking again", v.Me, 0.65, 62);
                return $"{v.O} and {v.T} are on good terms again, thanks to {v.M}";
            }),
            A("post", "Pass on a kinder message", "It means visiting both, and it is not quite honest", (v) => 0.3 + Dil(v) * 0.35, (v) => $"{v.M} is taking {v.T} a kinder message than the one {v.O} gave").Goes("post", "back").Then(4, 6, (v) =>
            {
                Both(v, v.Other!, v.Third!, ("resentment", -12), ("friendship", 4));
                if (F(v, v.Other!, v.Third!).Resentment + F(v, v.Third!, v.Other!).Resentment < 60) Sore(v, v.Other!, v.Third!);
                Recall(v, v.Third!, "story", $"{v.O} sent me a kinder message than I expected", v.Other, 0.3, 40);
                return BadBlood(v, v.Other!, v.Third!) ? $"{v.T} and {v.O} think a little better of each other, but are still at odds" : $"{v.T} and {v.O} have made it up. Neither knows that {v.M} softened the message";
            }),
            A("out", "Stay out of it", "They will respect it, and like it a little less", (v) => 0.55 - Soc(v) * 0.4, (v) =>
            {
                foreach (var one in new[] { v.Other!, v.Third! }) Feel(v, one, v.Me, ("respect", 7), ("friendship", -2));
                Mood(v, v.Me, "Stayed out of a quarrel", 4, "content", 24);
                return $"{v.M} told {v.O} to talk to {v.T} directly";
            }).Then(3, 5, (v) =>
            {
                var wrote = Luck(v, "stamp", 0.45);
                if (wrote) Both(v, v.Other!, v.Third!, ("resentment", -14));
                Recall(v, v.Other!, "story", $"{v.M} would not carry my message", v.Me, wrote ? 0.25 : -0.1, 40);
                if (!BadBlood(v, v.Other!, v.Third!)) return $"{v.O} and {v.T} have made it up by themselves";
                return wrote ? $"{v.O} is less angry with {v.T} than before" : $"{v.O} and {v.T} are no nearer to making it up";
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
                        Mood(v, v.Me, "Settled their quarrel", 9, "happy", 36);
                        return $"{v.O} and {v.T} talked it out at {v.M}'s, and made peace";
                    }
                    Both(v, v.Other!, v.Third!, ("resentment", 16));
                    Reactions.Stage(v.World, "row", v.Other!, v.Third!);
                    return $"{v.O} and {v.T} met at {v.M}'s, and had the same quarrel all over again";
                }, (v) => $"The meeting at {v.M}'s did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Third!)} was not there"),
                D("post", (v) => To(v.Me, v.Third!, $"Carrying a message to {v.T}", 8), (v) => { Feel(v, v.Third!, v.Other!, ("resentment", -8)); return On(v, "back"); }, (v) => $"{v.M} never got to pass the message on to {v.T}"),
                D("back", (v) => To(v.Me, v.Other!, $"Carrying an answer to {v.O}", 8), (v) => { Feel(v, v.Other!, v.Third!, ("resentment", -8)); Tire(v.Me, 4); return $"{v.M} carried messages between {v.O} and {v.T}, and made both of them kinder"; }, (v) => $"{v.M} gave {v.T} the message, but never got back to {v.O} with an answer"),
            },
        },

        new("loan", "Somebody short of money", 0.6, (v) =>
            {
                if (Purse(v, v.Me) < 40) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => F(v, a, v.Me).Familiarity >= 20 && !BadBlood(v, a, v.Me) && (Arrears(v, a) > 0 || Purse(v, a) < 9)));
                return other == null ? null : new(other, null, $"{(Math.Min(30, 10 + Math.Floor(Purse(v, v.Me) / 40) * 5)).Written()}");
            },
            (v) => Arrears(v, v.Other!) > 0 ? $"There is rent owing at {HomeName(v, v.Other!)}: {Word(Math.Ceiling(Arrears(v, v.Other!)))}." : $"There {(Purse(v, v.Other!) == 1 ? "is one mark" : $"are {Word(Purse(v, v.Other!))}")} left in the purse at {HomeName(v, v.Other!)}.",
            (v) => $"{v.O} has asked {v.M} for {v.What} marks until things pick up. " + Say(v.Other, $"{v.O} found it hard to ask.", ("gruff", "\"I don't like asking,\" says {0}, \"so I'll do it the once.\""), ("old", "\"I would not ask, if there were anybody else to ask,\" says {0}."), ("keen", "\"I have worked out exactly when I can pay it back,\" says {0}."), ("shy", "\"I'm sorry to ask,\" says {0}, very quietly."), ("wag", "\"I'd ask the cat,\" says {0}, \"but the cat is broke too.\"")).Replace("{0}", v.O),
            A("lend", (v) => $"Lend the {v.What} marks", "They may pay it back in a week, or they may not", (v) => 0.3 + Fond(v, v.Other) * 0.5 + Dil(v) * 0.1, (v) => $"{v.M} is taking {v.What} marks over to {v.O} as a loan").Asking().Goes("lend").When((v) => Purse(v, v.Me) >= Marks(v)).Then(5, 7, (v) =>
            {
                var good = Axis(v.Other!.Traits.Diligence) * 0.6 + Fond(v, v.Other) * 0.2 + Life.Hash(v.World, v.Id, "repaid") * 0.5 > 0.42;
                if (Together(v.Me, v.Other)) return OnePurse(v, v.What!);
                if (good && Purse(v, v.Other) >= Marks(v)) return Off(v, "back");
                // (Whoever comes to say so is forgiven sooner than whoever says nothing.)
                Feel(v, v.Me, v.Other, good ? new[] { ("trust", -6.0), ("resentment", 4.0) } : new[] { ("trust", -20.0), ("resentment", 24.0), ("friendship", -14.0) });
                Recall(v, v.Me, good ? "story" : "let_down", good ? $"{v.O} cannot pay back the {v.What} marks yet" : $"{v.O} has not said a word about the {v.What} marks", v.Other, good ? -0.15 : -0.5, good ? 44 : 58);
                Recall(v, v.Other, "story", $"I still owe {v.M} {v.What} marks", v.Me, -0.3, 44);
                return good ? $"{v.O} came to say, \"I can't pay you back yet.\"" : $"{v.O} has not paid back the {v.What} marks, and has not mentioned them";
            }),
            A("give", (v) => $"Give {v.O} the money as a gift", "You will not get it back, and nobody owes anybody", (v) => 0.05 + Fond(v, v.Other) * 0.55 + Soc(v) * 0.15 + (Purse(v, v.Me) > 120 ? 0.2 : 0), (v) => $"{v.M} is taking {v.What} marks over to {v.O} as a gift").Goes("give").When((v) => Purse(v, v.Me) >= Marks(v)).Then(4, 6, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", 12), ("trust", 12), ("respect", 8), ("closeness", 6));
                Recall(v, v.Other!, "kind", $"{v.M} gave me money when I had none, and asked for nothing back", v.Me, 0.8, 74);
                foreach (var one in Neighbours(v).Where((a) => a.Id != v.Other!.Id).Take(2)) Recall(v, one, "kind", $"{v.O} says {v.M} saw them through", v.Me, 0.35, 38);
                return $"{v.O} has told people that {v.M} helped out when money was short";
            }),
            A("no", "Say no", "You keep the money. They may respect a straight answer, or resent it", (v) => 0.55 - Fond(v, v.Other) * 0.5, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -5), ("closeness", -4));
                Mood(v, v.Other!, "Asked, and was told no", -5, "sad", 24);
                return $"{v.M} said no to {v.O}'s request for a loan";
            }).Then(3, 5, (v) =>
            {
                var hard = F(v, v.Other!, v.Me).Resentment > 20;
                var up = Arrears(v, v.Other!) <= 0 && Purse(v, v.Other!) >= 12;
                Feel(v, v.Other!, v.Me, hard ? ("resentment", 5) : ("respect", 9));
                Recall(v, v.Other!, "story", hard ? $"{v.M} had it, and said no" : $"{v.M} said no straight out, which is something", v.Me, hard ? -0.45 : 0.2, 48);
                return hard ? $"{v.O} has not forgiven {v.M} for saying no" : up ? $"{v.O} has enough money again, and respects {v.M} for the straight answer" : $"{v.O} is still short of money, and does not hold it against {v.M}";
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
                }, (v) => $"{v.O} meant to pay {v.M} back, and the two of them never met. The {v.What} marks are still owing") with { While = (v) => !Together(v.Me, v.Other), Moot = (v) => OnePurse(v, v.What!) },
            },
        },

        new("found_purse", "A lost purse", 0.7, (v) =>
            {
                if (v.World.Town is not { } town) return null;
                foreach (var item in town.Events.Where((item) => item.State == "over" && item.HostId == null && item.Kind != "school" && Today(v) - item.Day <= 2 && item.Came.Contains(v.Me.Id)))
                    if (One(v, item.Came.Where((id) => id != v.Me.Id).Select((id) => Who(v, id)).Where((a) => a != null && Grown.Is(a) && a.HouseholdId != v.Me.HouseholdId && Purse(v, a) >= PURSE + 6).Select((a) => a!)) is { } other) return new(other, null, Happenings.Named(v.World, item));
                return null;
            },
            (v) => $"{v.M} and {v.O} were both at {v.What}, and somebody lost a purse there.",
            (v) => $"{v.M} found a purse there, with fourteen marks and a pressed leaf in it. It looks like {v.O}'s.",
            A("back", (v) => $"Take it to {v.O}", "Honest, and you are none the richer for it", (v) => 0.4 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.2, (v) => $"{v.M} is taking the purse to {v.O}").Goes("back").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} found my purse and brought it back", v.Me, 0.65, 62);
                Both(v, v.Me, v.Other!, ("closeness", 6), ("familiarity", 6));
                return $"{v.O} is still grateful to {v.M} for bringing the purse back";
            }),
            A("pin", "Ask around for the owner", "It takes a day or two, and you give it to whoever can describe it", (v) => 0.2 + Neat(v) * 0.4, (v) => $"{v.M} has told people that a purse was found, and is waiting for its owner to describe it").Then(1, 2, (v) => Off(v, "claim")),
            A("keep", "Keep it", "You are fourteen marks richer, unless the owner finds out", (v) => 0.32 - Dil(v) * 0.3 + (Purse(v, v.Me) < 15 + PURSE ? 0.35 : 0) - Fond(v, v.Other) * 0.2, (v) =>
            {
                // (Only now are the marks anybody else's: until then it is a purse that somebody will want back.)
                if (!Hand(v, v.Other!, v.Me, PURSE, "Found in the grass")) return Fell($"{v.O} came looking for the purse before {v.M} could put it away, and has it back");
                Mood(v, v.Me, "Kept somebody's purse", -4, "tense", 40);
                return $"{v.M} kept the purse, and told nobody";
            }).Asking().Then(3, 6, (v) =>
            {
                if (!Luck(v, "leaf", 0.55))
                {
                    Recall(v, v.Me, "story", $"I kept {v.O}'s purse, and never said so", v.Other, -0.3, 52);
                    return $"{v.O} has stopped looking for the purse, and does not know that {v.M} has it";
                }
                Feel(v, v.Other!, v.Me, ("trust", -30), ("friendship", -16), ("resentment", 26));
                Recall(v, v.Other!, "let_down", $"{v.M} had my purse all along", v.Me, -0.85, 74);
                Recall(v, v.Me, "story", $"{v.O} found out that I kept the purse", v.Other, -0.6, 60);
                return $"{v.O} has found out that {v.M} kept the purse, and is furious";
            }))
        {
            Unanswered = (v) => $"{v.M} did nothing about the purse, and {v.O} went back and found it",
            Errands = new[]
            {
                D("back", (v) => To(v.Me, v.Other!, $"Taking {v.O} a purse", 10), (v) =>
                {
                    Feel(v, v.Other!, v.Me, ("trust", 12), ("friendship", 6), ("respect", 8));
                    Mood(v, v.Other!, "Got my purse back", 6, "happy", 24);
                    return $"{v.M} gave the purse back to {v.O}, with all fourteen marks in it";
                }, (v) => $"{v.M} and {v.O} did not meet, so {v.M} left the purse at {HomeName(v, v.Other!)}"),
                D("claim", (v) => To(v.Other!, v.Me, $"Asking {v.M} about a purse", 10), (v) =>
                {
                    Feel(v, v.Other!, v.Me, ("respect", 14), ("trust", 10));
                    foreach (var one in Neighbours(v).Where((a) => a.Id != v.Other!.Id).Take(3)) Feel(v, one, v.Me, ("respect", 3));
                    Recall(v, v.Other!, "kind", $"Got my purse back from {v.M}, who made sure it was mine", v.Me, 0.45, 52);
                    return $"{v.O} described the purse correctly, and {v.M} gave it back with all fourteen marks";
                }, (v) => $"{v.O} never came about the purse, so {v.M} left it at {HomeName(v, v.Other!)}"),
            },
        },

        new("nobody_came", "Nobody came", 0.7, (v) =>
            {
                foreach (var item in v.World.Town?.Events ?? new())
                    if (item.State == "over" && item.HostId != null && item.HostId != v.Me.Id && item.Kind is "supper" or "party" or "gathering" && Today(v) - item.Day <= 2 && item.Invited?.Contains(v.Me.Id) == true && item.Came.All((id) => Who(v, id)?.HouseholdId == Who(v, item.HostId)?.HouseholdId) && Who(v, item.HostId) is { } host && host.HouseholdId != v.Me.HouseholdId)
                        return new(host, null, $"{item.Invited.Count}", item.Id);
                return null;
            },
            (v) => $"{v.O} had people round {(Happenings.EventById(v.World, v.Ref) is { } item ? Ago(v, item.Day) : "lately")}, or meant to. {(Marks(v) > 1 ? $"{char.ToUpperInvariant(Tens(Marks(v))[0])}{Tens(Marks(v))[1..]} were asked" : "One was asked")}, {v.M} among them, and nobody went.",
            (v) => Say(v.Other, $"\"It was a quiet evening,\" says {v.O}, and is clearly hurt.", ("gruff", $"\"More food for me,\" says {v.O}, and is clearly hurt."), ("old", $"\"I expect everybody was busy,\" says {v.O}, and does not believe it."), ("keen", $"\"Did I give people the wrong day?\" asks {v.O}."), ("shy", $"\"It doesn't matter,\" says {v.O}, before anybody has asked."), ("wag", $"\"Best party I ever gave,\" says {v.O}. \"No washing-up.\"")),
            A("round", (v) => $"Go and have supper with them {EveningWord(v)}", "An evening's company, and it makes up for some of it", (v) => 0.3 + Soc(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) => $"{v.M} is going to have supper at {v.O}'s {EveningWord(v)}").Goes("round").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came to supper after all, when nobody else had", v.Me, 0.65, 62);
                Wants.Offer(v.World, v.Other!, "host", null, "Have people round", true);
                return $"{v.O} is thinking of having people round again, thanks to {v.M}";
            }),
            A("excuse", "Say you had a headache", "You keep your evening, if they believe you", (v) => 0.3 + Fun(v) * 0.15, (v) =>
            {
                Cheer(v.Me, 6);
                return $"{v.M} told {v.O} that it had been a headache";
            }).Then(2, 4, (v) =>
            {
                var through = !Luck(v, "headache", 0.5);
                Recall(v, v.Other!, "story", through ? $"{v.M} made up a headache to get out of my supper" : $"{v.M} missed my supper because of a headache", v.Me, through ? -0.35 : 0.15, 48);
                if (through) Feel(v, v.Other!, v.Me, ("friendship", -5), ("trust", -5)); else Feel(v, v.Other!, v.Me, ("closeness", 4));
                return through ? $"{v.O} does not believe in {v.M}'s headache" : $"{v.O} believes {v.M} about the headache, and has been kind about it";
            }),
            A("shame", "Get the others to come tomorrow", "They may not like being told, but they may come", (v) => 0.05 + Dil(v) * 0.4 + Fond(v, v.Other) * 0.3, (v) =>
            {
                foreach (var one in GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id).Take(4)) Feel(v, one, v.Me, ("friendship", -2), ("respect", 4));
                var tomorrow = Today(v) + 1;
                var item = Gather(v, v.Other!, "supper", $"{v.O}'s supper, again", tomorrow, 17.5 * 60, 20 * 60, null,  GrownOf(Others(v)).Where((a) => a.HouseholdId != v.Other!.HouseholdId).Select((a) => a.Id).Append(v.Me.Id));
                if (item == null) return $"{v.M} asked everybody to go, but {v.O} cannot have people round tomorrow";
                Director.Follow(v with { What = item.Id }, "again", 2, 2);
                return $"{v.M} has asked everybody to come to {v.O}'s tomorrow, for another try at the supper";
            }).Then(3, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} asked everybody to give my supper another chance", v.Me, 0.5, 58);
                Feel(v, v.Other!, v.Me, ("trust", 8));
                return $"{v.O} has found out that {v.M} asked everybody to come, and is touched";
            }).Asking(),
            Hidden("again", 2, 2, (v) =>
            {
                var came = Happenings.EventById(v.World, v.What)?.Came.Where((id) => id != v.Other!.Id && Who(v, id)?.HouseholdId != v.Other.HouseholdId).Select((id) => Who(v, id)).Where((a) => a != null).Select((a) => Life.First(a!)).ToList() ?? new();
                if (came.Count == 0) { Mood(v, v.Other!, "Nobody, twice", -10, "sad", 40); return $"Nobody came to {v.O}'s second supper either"; }
                Mood(v, v.Other!, "They came", 10, "happy", 40);
                Feel(v, v.Other!, v.Me, ("friendship", 10), ("trust", 8));
                return $"{(came.Count > 3 ? $"{came[0]}, {came[1]} and {Tens(came.Count - 2)} more" : Journal.And(came))} came to {v.O}'s second supper";
            }))
        {
            Errands = new[] { D("round", (v) => Round(v, v.Other!, $"To supper at {v.O}'s", 45, "meal", v.Me, v.Other!), (v) =>
            {
                if (TakeFood(v, v.Other!)) Feed(v.Me, 30);
                Mood(v, v.Other!, "Somebody came after all", 7, "happy", 24);
                Company(v.Other!, 18);
                Both(v, v.Me, v.Other!, ("friendship", 7), ("closeness", 5));
                return $"{v.M} had supper at {v.O}'s, and {v.O} was glad of the company";
            }, (v) => $"{v.M} and {v.O} did not have that supper after all") },
        },

        new("rumour", "Gossip", 1.2, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind == "heard" && m.Id != null && (m.Slant ?? 0) < -0.05 && m.About != null && m.Heard != null && Today(v) - m.Day <= 6 && Who(v, m.About) != null && Who(v, m.Heard) != null && m.About != v.Me.Id && m.Heard != m.About)) is not { } heard) return null;
                return new(Who(v, heard.About), Who(v, heard.Heard), heard.Text, heard.Id);
            },
            (v) => $"{v.M} heard some gossip: \"{v.What}\".",
            (v) => Say(v.Other, $"\"Have people been talking about me?\" {v.O} asks {v.M}.", ("child", $"\"Are people being mean about me?\" {v.O} asks {v.M}."), ("teen", $"\"Is there stuff going round about me? Not that I care,\" says {v.O}."), ("gruff", $"\"Something's being said,\" says {v.O}. \"I'd have it from you.\""), ("shy", $"\"Is it only me, or do people go quiet when I come in?\" asks {v.O}."), ("keen", $"\"I want to know who said it, and exactly what,\" says {v.O}.")),
            A("tell", (v) => $"Say what was said, and that it was {v.T}", "Honest, and it will cause a row", (v) => 0.15 + Dil(v) * 0.3 + Fond(v, v.Other) * 0.4, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 9), ("respect", 6));
                Feel(v, v.Other!, v.Third!, ("resentment", 16), ("trust", -12));
                return $"{v.M} told {v.O} what {v.T} had been saying. {v.O} is going to have it out with {v.T}";
            }).Goes("door").Then(1, 3, (v) =>
            {
                Recall(v, v.Third!, "story", $"{v.M} told {v.O} it was me", v.Me, -0.45, 52);
                Feel(v, v.Third!, v.Me, ("trust", -12), ("friendship", -6));
                Recall(v, v.Other!, "kind", $"{v.M} was honest with me about the gossip", v.Me, 0.55, 56);
                return $"{v.O} is grateful to {v.M} for being honest. {v.T} is not";
            }),
            A("soft", "Say it was only silly talk", "No names, and no row. It may not be the end of it", (v) => 0.35 + Soc(v) * 0.3, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", 3));
                Mood(v, v.Other!, "People were gossiping about me", -3, "tense", 24);
                return $"{v.M} told {v.O} that it was only silly talk, and named nobody";
            }).Then(3, 4, (v) =>
            {
                var still = v.World.Agents.Any((a) => a.Memory.Any((m) => m.Kind == "heard" && m.About == v.Other!.Id && (m.Slant ?? 0) < 0 && m.Day * 1440 + m.Minute > v.Since));
                Recall(v, v.Other!, still ? "story" : "kind", still ? $"{v.M} told me it would pass. It has not" : $"{v.M} told me it would pass, and it did", v.Me, still ? -0.2 : 0.45, 48);
                if (!still) Mood(v, v.Other!, "Old news", 4, "content", 24);
                return still ? $"People are still gossiping about {v.O}, whatever {v.M} said" : $"The gossip about {v.O} has died down, and {v.O} is glad that {v.M} did not make more of it";
            }),
            A("stop", (v) => $"Say nothing, and ask {v.T} to stop", "It may end the gossip, or turn it on you", (v) => 0.15 + Dil(v) * 0.45, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("trust", -3));
                return $"{v.M} told {v.O} it was nothing, and is going to ask {v.T} to stop";
            }).Goes("source").Then(2, 4, (v) =>
            {
                var stopped = v.Third!.Memory.All((m) => m.Kind != "heard" || m.About != v.Other!.Id || (m.Slant ?? 0) >= 0);
                Recall(v, v.Other!, stopped ? "kind" : "story", stopped ? $"{v.M} got the gossip about me stopped" : $"{v.M} told me it was nothing, and it was not", v.Me, stopped ? 0.55 : -0.25, 54);
                return stopped ? $"{v.T} has stopped gossiping about {v.O}, and {v.O} knows it was {v.M} who saw to that" : $"{v.T} has not stopped gossiping about {v.O}";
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
                    Recall(v, v.Third!, "argument", $"{v.O} had it out with me over what I had said", v.Other, -0.5, 56);
                    Both(v, v.Other!, v.Third!, ("resentment", 14), ("respect", 4));
                    return $"{v.O} had it out with {v.T} about the gossip";
                }, (v) => $"{v.O} and {v.T} never got to have it out"),
                D("source", (v) => To(v.Me, v.Third!, $"A word with {v.T}", 12), (v) =>
                {
                    Feel(v, v.Third!, v.Me, ("friendship", -3), ("respect", 8));
                    if (!Luck(v, "source", 0.6 + Skills.Level(v.Me, "charisma") * 0.08)) { Recall(v, v.Third!, "story", $"{v.M} told me off for gossiping", v.Me, -0.35, 46); return $"{v.M} asked {v.T} to stop gossiping about {v.O}. {v.T} did not take it well"; }
                    v.Third!.Memory.RemoveAll((m) => m.Kind == "heard" && m.About == v.Other!.Id && (m.Slant ?? 0) < 0);
                    Feel(v, v.Third!, v.Other!, ("friendship", 5), ("resentment", -8));
                    return $"{v.M} asked {v.T} to stop gossiping about {v.O}, and {v.T} agreed";
                }, (v) => $"{v.M} never got to speak to {v.T} about the gossip"),
            },
        },

        new("storm", "Out in the storm", 2.4, (v) =>
            {
                if (Sky(v) != "storm" || !Commute.AtHome(v.Me)) return null;
                var other = One(v, Neighbours(v).Where((a) => Outside(a) && (a.Story ?? 0) == 0 && !Working(v, a)));
                return other == null ? null : new(other);
            },
            (v) => "There is a storm over the lane.",
            (v) => $"{v.O} is still outside, and {v.M} can see it from the house.",
            A("in", "Go out and bring them in", "You will get soaked, and they will not forget it", (v) => 0.35 + Soc(v) * 0.25 + Fond(v, v.Other) * 0.4, (v) => $"{v.M} is going out into the storm to bring {v.O} in").Goes("out", "in").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came out in the storm for me", v.Me, 0.85, 80);
                Feel(v, v.Other!, v.Me, ("closeness", 12), ("trust", 8));
                return $"{v.O} has not forgotten that {v.M} came out in the storm";
            }),
            A("lamp", "Light all the lamps", "It helps them find the way, and you stay dry", (v) => 0.4 + Dil(v) * 0.15, (v) =>
            {
                foreach (var lamp in Lamps(v)) lamp.Lit = true;
                Feel(v, v.Other!, v.Me, ("friendship", 4));
                return $"{v.M} has lit every lamp at {HomeName(v, v.Me)}, so that {v.O} can find the way";
            }).When((v) => Lamps(v).Any()).Then(1, 3, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M}'s house was lit all through the storm", v.Me, 0.5, 52);
                Feel(v, v.Other!, v.Me, ("friendship", 7), ("familiarity", 6), ("trust", 5));
                return $"{v.O} has thanked {v.M} for the lamps in the storm";
            }),
            A("bar", "Stay in", "You stay dry. They may mind that you did nothing", (v) => 0.4 - Fond(v, v.Other) * 0.4 - Soc(v) * 0.1, (v) => $"{v.M} stayed in, and left {v.O} to get home alone").Then(1, 3, (v) =>
            {
                var minded = F(v, v.Other!, v.Me).Friendship >= 25;
                if (minded) Feel(v, v.Other!, v.Me, ("friendship", -6), ("resentment", 6));
                Recall(v, v.Other!, "story", minded ? $"{v.M} saw me out in the storm, and did nothing" : $"Got home in the storm by myself, and rather enjoyed it", minded ? v.Me : null, minded ? -0.45 : 0.3, 54);
                return minded ? $"{v.O} minds that {v.M} saw, and stayed in" : $"{v.O} got through the storm alone, and does not mind";
            }))
        {
            Still = (v) => Sky(v) == "storm" && Outside(v.Other!),
            Past = (v) => Sky(v) == "storm" ? $"{v.O} has got indoors without {v.M}'s help" : "The storm has passed",
            Waits = 90,
            Hours = (6.5, 23.5),
            Errands = new[]
            {
                D("out", (v) => To(v.Me, v.Other!, $"Out after {v.O}", 2) with { Until = Now(v) + 200 }, (v) => { Tire(v.Me, 8); Feel(v, v.Other!, v.Me, ("trust", 8)); return On(v, "in"); }, (v) => $"{v.M} and {v.O} did not meet in the storm"),
                D("in", (v) => new Going("home:" + v.Me.HomeChunkId, $"In out of the storm, to {HomeName(v, v.Me)}", 25, v.Me, v.Other!) { Until = Now(v) + 240 }, (v) =>
                {
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("trust", 5), ("familiarity", 8));
                    Mood(v, v.Other!, "In out of the storm", 6, "happy", 12);
                    return $"{v.M} brought {v.O} in out of the storm, to {HomeName(v, v.Me)}";
                }, (v) => $"{v.M} reached {v.O}, but they did not get to {HomeName(v, v.Me)} together"),
            },
        },

        new("newcomer", "A new neighbour", 3, (v) =>
            {
                var tree = v.World.Life!.Family;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Family.PersonOf(tree, a.Id)?.Came is { } came && Today(v) - came <= 14 && F(v, v.Me, a).Familiarity < 34 && Family.PersonOf(tree, v.Me.Id)?.Came is not { } own));
                return other == null ? null : new(other);
            },
            (v) => $"{v.O} came to {HomeName(v, v.Other!)} {Ago(v, Family.PersonOf(v.World, v.Other!.Id)?.Came ?? Today(v))}, and knows {v.M} only by sight.",
            (v) => Say(v.Other, $"\"I don't really know anybody here yet,\" says {v.O}.", ("gruff", $"{v.O} has nodded to {v.M}, and said nothing yet."), ("old", $"\"It takes longer to settle in at my age,\" says {v.O}."), ("keen", $"\"I'd like to meet everybody as soon as I can,\" says {v.O}."), ("shy", $"{v.O} would like to say hello, and does not quite dare."), ("wag", $"\"So far I've only made friends with a gatepost,\" says {v.O}.")),
            A("loaf", "Take them a loaf of bread", "An evening, and some food from your larder", (v) => 0.25 + Soc(v) * 0.6, (v) => $"{v.M} is going round to {HomeName(v, v.Other!)} {EveningWord(v)}, with a loaf").Goes("loaf").When((v) => HasFood(v, v.Me)).Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} was the first to welcome me", v.Me, 0.65, 64);
                Feel(v, v.Other!, v.Me, ("closeness", 8), ("trust", 6));
                return $"{v.O} feels more at home on the lane, and says that began with {v.M}'s visit";
            }),
            A("wave", "Wave and say hello", "Friendly, and it asks nothing of anybody", (v) => 0.45, (v) =>
            {
                Both(v, v.Me, v.Other!, ("familiarity", 8), ("friendship", 4));
                return $"{v.M} waved to {v.O} and said hello";
            }).Then(3, 5, (v) =>
            {
                var met = F(v, v.Other!, v.Me).Familiarity >= 30;
                Recall(v, v.Other!, "story", met ? $"{v.M} was friendly from the start" : $"{v.M} always says hello", v.Me, 0.3, 40);
                Both(v, v.Me, v.Other!, ("familiarity", 8), ("friendship", 5));
                return met ? $"{v.O} and {v.M} know each other quite well now" : $"{v.O} and {v.M} say hello, but do not know each other well yet";
            }),
            A("wait", "Give them time to settle in", "Some will be glad of it, and some will feel ignored", (v) => 0.4 - Soc(v) * 0.35, (v) => $"{v.M} decided to give {v.O} time to settle in").Then(2, 4, (v) =>
            {
                var shy = Axis(v.Other!.Traits.Sociability) < 0.45;
                Feel(v, v.Other, v.Me, shy ? ("respect", 10) : ("friendship", -4));
                if (shy) Feel(v, v.Other, v.Me, ("trust", 8), ("friendship", 5));
                Recall(v, v.Other, "story", shy ? $"{v.M} gave me time to settle in" : $"Nobody from {HomeName(v, v.Me)} came to say hello", v.Me, shy ? 0.4 : -0.25, 46);
                return shy ? $"{v.O} was glad that {v.M} gave them time to settle in" : $"{v.O} feels that {v.M} has been ignoring them";
            }))
        {
            Still = (v) => F(v, v.Me, v.Other!).Familiarity < 45,
            Past = (v) => $"{v.O} and {v.M} have met since, without anybody arranging it",
            Errands = new[] { D("loaf", (v) => Round(v, v.Other!, $"Round to {v.O}'s with a loaf", 45, "chat", v.Me, v.Other!) with { Carry = true }, (v) =>
            {
                // (Out of the larder as it is given: nothing is lost on the way when they do not meet.)
                var loaf = TakeFood(v, v.Me);
                if (loaf) Feed(v.Other!, 24);
                Both(v, v.Me, v.Other!, ("familiarity", 18), ("friendship", 10), ("trust", 6));
                Company(v.Me, 14); Company(v.Other!, 18);
                return loaf ? $"{v.M} took {v.O} a loaf of bread, and they got to know each other" : $"{v.M} went round to {v.O} with nothing in hand, for there was no bread left, and they got to know each other";
            }, (v) => $"{v.M} never got to {v.O} with the loaf") with { Anyway = true } },
        },

        new("mend_theirs", "Something broken next door", 0.5, (v) =>
            {
                if (v.World.Life?.Works is not { Broken.Count: > 0 } works) return null;
                foreach (var (id, _) in works.Broken)
                    if (v.World.Objects.FirstOrDefault((obj) => obj.Id == id) is { } piece && piece.ChunkId != v.Me.HomeChunkId && One(v, GrownOf(Neighbours(v)).Where((a) => a.HomeChunkId == piece.ChunkId && F(v, a, v.Me).Familiarity >= 16)) is { } other) return new(other, null, null, piece.Id);
                return null;
            },
            (v) => $"The {Bare(v)} at {HomeName(v, v.Other!)} is broken{(Skills.Level(v.Me, "handiness") >= 1 ? $", and {v.M} is good at repairs" : "")}.",
            (v) => Say(v.Other, $"\"You wouldn't know how to mend it, would you?\" asks {v.O}.", ("gruff", $"\"It's broken. I'll manage without,\" says {v.O}, who clearly will not."), ("old", $"\"It was older than you are,\" says {v.O}. \"Can anything be done?\""), ("keen", $"\"I tried to mend it myself, and made it worse,\" says {v.O}."), ("wag", $"\"It died as it lived,\" says {v.O}. \"Making a noise.\"")),
            A("mend", "Mend it for nothing", "Most of an hour's work, and it may not work out", (v) => 0.25 + Dil(v) * 0.35 + Fond(v, v.Other) * 0.35, (v) => $"{v.M} is going to {HomeName(v, v.Other!)} to try to mend the {Bare(v)}").Goes("mend").Then(3, 6, (v) =>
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
            A("price", "Mend it for twelve marks", "You are only paid if it works", (v) => 0.3 + Dil(v) * 0.2 - Fond(v, v.Other) * 0.2, (v) => $"{v.M} is going to {HomeName(v, v.Other!)} to mend the {Bare(v)} for twelve marks").Asking().Goes("price").When((v) => Purse(v, v.Other!) >= 12).Then(3, 5, (v) =>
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
            A("show", (v) => $"Show {v.O} how it is done", "It takes an evening, and next time they can do it themselves", (v) => 0.2 + Soc(v) * 0.35 + Fun(v) * 0.1, (v) => $"{v.M} is going round {EveningWord(v)} to show {v.O} how to mend the {Bare(v)}").Goes("show").Then(3, 5, (v) =>
            {
                Learn(v, v.Other!, "handiness", 6);
                Recall(v, v.Other!, "kind", $"{v.M} taught me how to mend things", v.Me, 0.55, 58);
                Recall(v, v.Me, "story", $"{v.O} does small repairs without me now", v.Other, 0.4, 48);
                return $"{v.O} has started doing small repairs at {HomeName(v, v.Other!)}, with what {v.M} taught them";
            }))
        {
            Still = (v) => Upkeep.Broken(v.World, v.Ref),
            Past = (v) => $"{v.O}'s {Bare(v)} has been mended already",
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

        new("pupil", "Somebody wants to learn", 0.3, (v) =>
            {
                foreach (var skill in Skills.IDS.OrderByDescending((id) => Skills.Points(v.Me, id)))
                {
                    if (Skills.Level(v.Me, skill) < 2) return null;
                    if (One(v, Others(v).Where((a) => Aging.YearsOf(a) >= 10 && Skills.Level(a, skill) < Skills.Level(v.Me, skill) - 1 && F(v, a, v.Me).Familiarity >= 24 && !BadBlood(v, a, v.Me))) is { } other) return new(other, null, skill, $"{Skills.Points(other, skill).Written("0.##")}");
                }
                return null;
            },
            (v) => $"{v.M} is good at {Craft(v)}, and {v.O} would like to learn it.",
            (v) => Say(v.Other, $"\"Would you teach me?\" asks {v.O}.", ("child", $"\"Can you show me? Can I start with the hard bit?\" asks {v.O}."), ("teen", $"\"You could show me how. If you want,\" says {v.O}."), ("gruff", $"\"Show me how it's done,\" says {v.O}. \"I'll keep up.\""), ("old", $"\"I always meant to learn that,\" says {v.O}. \"Would you teach me?\""), ("keen", $"\"I'd like to learn it properly, from the beginning,\" says {v.O}."), ("shy", $"\"Would you mind very much if I watched you do it?\" asks {v.O}."), ("wag", $"\"I tried it alone,\" says {v.O}. \"We don't talk about that.\"")),
            A("teach", "Teach them for nothing", "Two of your evenings, and they will be grateful", (v) => 0.25 + Soc(v) * 0.3 + Dil(v) * 0.2 + Fond(v, v.Other) * 0.2, (v) => Together(v.Me, v.Other) ? $"{v.M} is giving {v.O} a first lesson at home {EveningWord(v)}" : $"{v.O} is coming to {v.M} {EveningWord(v)}, for a first lesson").Goes("lesson").Then(2, 3, (v) => Off(v, "again")),
            A("fee", "Teach them, for ten marks", "One long evening, and you are paid for it", (v) => 0.2 + Dil(v) * 0.25 + (Purse(v, v.Me) < 25 ? 0.25 : 0), (v) => $"{v.O} is coming to {v.M} {EveningWord(v)}, for a lesson at ten marks").Asking().Goes("paid").When((v) => Grown.Is(v.Other!) && v.Other!.HouseholdId != v.Me.HouseholdId && Purse(v, v.Other!) >= 10).Then(4, 6, (v) =>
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
            A("no", "Say there is a good book about it", "You keep your evenings. They may or may not read it", (v) => 0.4 - Soc(v) * 0.25, (v) =>
            {
                Feel(v, v.Other!, v.Me, ("friendship", -3));
                Learn(v, v.Me, v.What!, 4);
                return $"{v.M} told {v.O} about a good book on {Craft(v)}";
            }).Then(4, 6, (v) =>
            {
                var read = Axis(v.Other!.Traits.Diligence) > 0.45;
                if (read) Learn(v, v.Other, v.What!, 9);
                Recall(v, v.Other, "story", read ? $"{v.M} sent me to a book, and the book was good" : $"{v.M} could not spare an evening to show me", v.Me, read ? 0.25 : -0.3, 44);
                return read ? $"{v.O} read the book, and has learned something about {Craft(v)}" : $"{v.O} has not read the book, and would rather have been taught";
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
                    return $"{v.M} gave {v.O} a first lesson in {Craft(v)}";
                }, (v) => $"{v.O}'s first lesson did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("again", (v) => Round(v, v.Me, $"A second lesson in {Craft(v)}", 55, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Other!, v.What!, 14); Tire(v.Me, 5);
                    Recall(v, v.Other!, "kind", $"Everything I know about {Craft(v)}, {v.M} showed me", v.Me, 0.65, 66);
                    Recall(v, v.Me, "story", $"{v.O} can do it without my help now", v.Other, 0.5, 52);
                    Mood(v, v.Me, $"{v.O} is coming on", 6, "happy", 24);
                    return $"{v.M} gave {v.O} a second lesson in {Craft(v)}, and {v.O} did it all without help";
                }, (v) => $"{v.O} and {v.M} did not get to the second lesson"),
                D("paid", (v) => Round(v, v.Me, $"A paid lesson in {Craft(v)}", 75, "kind", v.Me, v.Other!), (v) =>
                {
                    Learn(v, v.Other!, v.What!, 16); Tire(v.Me, 8);
                    return Hand(v, v.Other!, v.Me, 10, "A lesson") ? Went($"{v.M} gave {v.O} a lesson in {Craft(v)}, and was paid ten marks", true) : Went($"{v.M} gave {v.O} a lesson in {Craft(v)}. {v.O} did not have the ten marks, and owes them", false);
                }, (v) => $"{v.O}'s lesson with {v.M} did not happen, and nothing was paid"),
            },
        },

        new("records", "Loud music", 3, (v) =>
            {
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Playing(v, a) && F(v, v.Me, a).Familiarity >= 2));
                return other == null || !Commute.AtHome(v.Me) ? null : new(other);
            },
            (v) => $"It is {Time.FormatClock(v.World.Clock.Minute)}, and {v.O} is playing music loudly.",
            (v) => Say(v.Me, $"{v.M} can hear every note of it, and would like some peace.", ("gruff", $"\"At this hour,\" says {v.M}."), ("old", $"\"I danced to this once,\" says {v.M}. \"Earlier in the day.\""), ("keen", $"\"I have to be up early tomorrow,\" says {v.M}."), ("wag", $"\"At least it's a good tune,\" says {v.M}. \"The first ten times.\"")),
            A("ask", "Go and ask for quiet", "A short walk, and probably a quiet night", (v) => 0.3 + Dil(v) * 0.3, (v) => $"{v.M} is going over to ask {v.O} to turn the music down").Goes("ask").Then(2, 3, (v) =>
            {
                Recall(v, v.Other!, "story", $"{v.M} asked me to turn the music down, and was nice about it", v.Me, 0.3, 46);
                Both(v, v.Me, v.Other!, ("friendship", 4), ("familiarity", 5));
                return $"{v.O} and {v.M} are on good terms about the music now";
            }),
            A("join", "Go over and listen with them", "Fun for both of you, and you will be tired tomorrow", (v) => 0.05 + Fun(v) * 0.6, (v) => $"{v.M} is going over to {v.O}'s to listen too").Goes("join").Then(3, 5, (v) =>
            {
                Recall(v, v.Other!, "kind", $"{v.M} came over to listen to music with me", v.Me, 0.55, 56);
                Recall(v, v.Me, "story", $"A late night of music at {v.O}'s", v.Other, 0.5, 52);
                return $"{v.O} and {v.M} are better friends since that evening of music";
            }),
            A("bear", "Put up with it", "No fuss, and not much peace", (v) => 0.35 - Soc(v) * 0.2 + Dil(v) * 0.1, (v) => { Mood(v, v.Me, "Loud music next door", -3, "tense", 14); return $"{v.M} put up with {v.O}'s music"; }).Then(2, 4, (v) =>
            {
                var fond = Fun(v) > 0.45;
                Recall(v, v.Me, "story", fond ? $"I have come to like {v.O}'s music" : $"{v.O} plays music late at night", v.Other, fond ? 0.3 : -0.25, 44);
                if (fond) Cheer(v.Me, 14); else Feel(v, v.Me, v.Other!, ("resentment", 14));
                return fond ? $"{v.M} has come to like {v.O}'s music" : $"{v.M} is still annoyed about {v.O}'s music";
            }))
        {
            Still = (v) => Playing(v, v.Other!),
            Past = (v) => $"{v.O} has turned the music off",
            Waits = 45, Hours = (19.75, 23.75),
            Errands = new[]
            {
                D("ask", (v) => To(v.Me, v.Other!, $"Over to {v.O}'s, about the music", 6) with { Until = Now(v) + 100 }, (v) =>
                {
                    Feel(v, v.Other!, v.Me, ("respect", 5), ("familiarity", 5));
                    Mood(v, v.Me, "Quiet", 5, "content", 12);
                    return $"{v.M} asked {v.O} for some quiet, and {v.O} agreed";
                }, (v) => $"{v.M} never got to speak to {v.O} about the music"),
                D("join", (v) => To(v.Me, v.Other!, $"Over to {v.O}'s, for the music", 45, "joke") with { Until = Now(v) + 100 }, (v) =>
                {
                    Tire(v.Me, 10); Cheer(v.Me, 24); Cheer(v.Other!, 14);
                    Both(v, v.Me, v.Other!, ("friendship", 9), ("closeness", 6), ("familiarity", 8));
                    return $"{v.M} and {v.O} spent the evening listening to music";
                }, (v) => $"{v.M} and {v.O} did not get to listen together"),
            },
        },

        new("old_row", "An old quarrel", 4, (v) =>
            {
                if (One(v, v.Me.Memory.Where((m) => m.Kind is "argument" or "offended" or "let_down" or "snubbed" && m.Id != null && m.About != null && Today(v) - m.Day is >= 2 and <= 40 && Who(v, m.About) is { } them && !Together(v.Me, them))) is not { } row) return null;
                var other = Who(v, row.About)!;
                return F(v, v.Me, other).Resentment < 6 ? null : new(other, null, row.Text, row.Id);
            },
            (v) => $"\"{v.What}\", thinks {v.M}. That was {(Of(v, v.Me) is { } m ? Ago(v, m.Day) : "a while back")}, and it still hurts.",
            (v) => Say(v.Me, Of(v, v.Me)?.Kind == "argument" ? $"{v.M} keeps thinking about it, and of all that was not said." : $"{v.M} keeps thinking about it, and {v.O} has never heard how {v.M} feels.", ("gruff", $"\"I've nothing to say about it,\" says {v.M}, and plainly has."), ("old", $"\"Life is too short for this,\" says {v.M}, and is still angry."), ("teen", $"\"I'm fine,\" says {v.M}. \"I'm completely fine.\""), ("keen", $"\"I know exactly what I want to say to {v.O},\" says {v.M}."), ("shy", $"\"I always think of the right words days too late,\" says {v.M}.")),
            A("send", "Write them a letter", "You can choose your words. They may not answer", (v) => 0.35 + Dil(v) * 0.25 - Soc(v) * 0.1, (v) => $"{v.M} has written to {v.O}, and is taking the letter over").Goes("letter").Then(2, 4, (v) =>
            {
                if (Unasked(v)) return $"{v.M} has had no answer to the letter yet";
                if (Luck(v, "lines", 0.45 + Skills.Level(v.Me, "writing") * 0.1 + Fond(v, v.Other) * 0.2))
                {
                    Both(v, v.Me, v.Other!, ("resentment", -22), ("friendship", 8), ("trust", 8));
                    Recall(v, v.Other!, "kind", $"{v.M} wrote to me, and meant it", v.Me, 0.5, 58);
                    if (Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.4;
                    return $"{v.O} has read {v.M}'s letter, and is sorry about the quarrel";
                }
                Recall(v, v.Me, "story", $"{v.O} never answered my letter", v.Other, -0.4, 50);
                return $"{v.O} has not answered {v.M}'s letter";
            }),
            A("go", "Talk to them about it", "It may clear the air, or start another row", (v) => 0.2 + Soc(v) * 0.5, (v) => $"{v.M} is going to talk to {v.O} about the quarrel").Goes("face").Then(3, 5, (v) =>
            {
                // (How it went is how it went, whatever they feel by now.)
                var well = v.Well ?? F(v, v.Other!, v.Me).Resentment + F(v, v.Me, v.Other!).Resentment < 40;
                Recall(v, v.Other!, well ? "kind" : "argument", well ? $"{v.M} came and talked it over with me" : $"{v.M} came to argue with me all over again", v.Me, well ? 0.5 : -0.45, 56);
                return well ? $"{v.O} and {v.M} are on better terms again" : $"{v.O} and {v.M} are still at odds, and {v.O} wants to hear no more about it";
            }),
            A("let", "Let it go", "It may fade, or it may come back", (v) => 0.4 - Soc(v) * 0.15, (v) =>
            {
                Feel(v, v.Me, v.Other!, ("resentment", -12));
                return $"{v.M} has decided to let the quarrel with {v.O} go";
            }).Then(4, 6, (v) =>
            {
                var gone = F(v, v.Me, v.Other!).Resentment < 14;
                if (gone && Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.5;
                Recall(v, v.Me, "story", gone ? $"I am not angry with {v.O} any more" : $"I tried to let it go with {v.O}, and I am still angry", v.Other, gone ? 0.25 : -0.2, 44);
                Both(v, v.Me, v.Other!, ("resentment", gone ? -8 : 3), ("familiarity", 2));
                return gone ? $"{v.M} is not angry with {v.O} any more" : $"{v.M} tried to let it go, and is still angry with {v.O}";
            }))
        {
            Still = (v) => F(v, v.Me, v.Other!).Resentment >= 3,
            Past = (v) => $"{v.M} is not angry with {v.O} any more",
            Errands = new[]
            {
                D("letter", (v) => new Going("door:" + v.Other!.HomeChunkId, $"A letter for {v.O}", 2, v.Me) { Act = "stay" }, (v) =>
                {
                    Feel(v, v.Me, v.Other!, ("resentment", -10));
                    Mood(v, v.Me, "Wrote it all down", 5, "content", 24);
                    return $"{v.M} left the letter at {v.O}'s door";
                }, (v) => $"{v.M} never got the letter to {v.O}"),
                D("face", (v) => To(v.Me, v.Other!, $"To have it out with {v.O}", 18, "apology"), (v) =>
                {
                    Learn(v, v.Me, "charisma", 2);
                    var well = Luck(v, "face", 0.5 + Skills.Level(v.Me, "charisma") * 0.1);
                    Both(v, v.Me, v.Other!, ("resentment", well ? -26 : 8), ("closeness", 5));
                    if (well) { if (Of(v, v.Me) is { } m) m.Slant = (m.Slant ?? 0) * 0.4; } else Reactions.Stage(v.World, "row", v.Me, v.Other!);
                    return Went(well ? $"{v.M} and {v.O} talked the quarrel over, and it helped" : $"{v.M} and {v.O} talked about the quarrel, and it turned into another one", well);
                }, (v) => $"{v.M} and {v.O} did not get to talk about it"),
            },
        },

        new("two_cooks", "A pie contest", 0.4, (v) =>
            {
                if (Skills.Level(v.Me, "cooking") < 2 || v.World.Town == null) return null;
                var other = One(v, GrownOf(Neighbours(v)).Where((a) => Skills.Level(a, "cooking") >= 2 && !BadBlood(v, v.Me, a)));
                return other == null || Saturday(v) - Today(v) < 1 || v.World.Clock.Minute > 18 * 60 && Saturday(v) - Today(v) == 1 ? null : new(other, null, $"{Saturday(v).Written()}");
            },
            (v) => $"{v.M} and {v.O} can both cook, and each of them thinks they are the better one.",
            (v) => Say(v.Other, $"\"Let's settle it,\" says {v.O}. \"A pie each, on the Green, on Saturday.\"", ("gruff", $"\"Saturday,\" says {v.O}. \"The Green. Bring a pie.\""), ("old", $"\"In my day we settled it with pies,\" says {v.O}. \"Saturday, on the Green?\""), ("keen", $"\"A pie each, on the Green, on Saturday,\" says {v.O}. \"With marks out of ten.\""), ("shy", $"\"I'm making a pie for the Green on Saturday,\" says {v.O}. \"You could make one too. If you like.\""), ("wag", $"\"Pies at noon,\" says {v.O}. \"Saturday, on the Green. Come armed.\"")),
            A("enter", "Take part", "One of you will win, and somebody may mind losing", (v) => 0.3 + Dil(v) * 0.25 + Fun(v) * 0.2, (v) => Table(v, v.Me, $"{v.M} and {v.O}'s pies") ? $"{v.M} and {v.O} will each bring a pie to the Green on Saturday" : $"There is something else on the Green on Saturday, so the pie contest is off").Asking().Goes("pies").Then(2, 5, (v) =>
            {
                Both(v, v.Me, v.Other!, ("respect", 8), ("familiarity", 6));
                Recall(v, v.Other!, "story", $"Pies against {v.M}, on the Green", v.Me, 0.35, 52);
                return $"{v.O} and {v.M} respect each other's cooking more since the pie contest";
            }),
            A("share", "Bake one together instead", "A friendly evening, and nobody loses", (v) => 0.15 + Soc(v) * 0.45 + Fond(v, v.Other) * 0.2, (v) => $"{v.O} is coming to {v.M}'s {EveningWord(v)}, to bake a pie together").Goes("share").Then(2, 4, (v) =>
            {
                Recall(v, v.Other!, "kind", $"Baked a pie with {v.M}", v.Me, 0.55, 58);
                Recall(v, v.Me, "story", $"Baked a pie with {v.O}", v.Other, 0.5, 54);
                return $"{v.M} and {v.O} would both like to bake together again";
            }),
            A("eat", "Offer to be the judge", "You get to eat pie, and have to give an honest opinion", (v) => 0.25 + Neat(v) * 0.15 + Fun(v) * 0.15, (v) => Table(v, v.Other!, $"{v.O}'s pies") ? $"{v.O} is making pies on Saturday, on the Green, and {v.M} will judge them" : $"There is something else on the Green on Saturday, so there will be no pies").Goes("judge").Then(2, 4, (v) =>
            {
                var fair = Dil(v) > 0.4;
                Feel(v, v.Other!, v.Me, fair ? ("respect", 12) : ("resentment", 6));
                Recall(v, v.Other!, "story", fair ? $"{v.M} was a fair judge of my pies" : $"{v.M} made fun of my pies", v.Me, fair ? 0.4 : -0.3, 50);
                return fair ? $"{v.O} respects {v.M} for giving an honest opinion of the pies" : $"{v.O} is still annoyed at what {v.M} said about the pies";
            }).Asking())
        {
            // (There has to be time to bake one.)
            Still = (v) => Now(v) < Marks(v) * 1440 + 10 * 60 && !BadBlood(v, v.Me, v.Other!),
            Past = (v) => BadBlood(v, v.Me, v.Other!) ? $"{v.M} and {v.O} have fallen out since, and nobody is baking" : $"It is too late to bake for the Green now, and the pie contest is off",
            Errands = new[]
            {
                D("pies", (v) => Pies(v, v.Me) is { } item ? new Going("event:" + item.Id, $"Pies, on the Green", 40, v.Me, v.Other!) { From = item.StartsAt - 100, Until = item.EndsAt - 15, Carry = true, Tone = "meal" } : null, (v) =>
                {
                    var mine = Skills.Points(v.Me, "cooking") + Life.Hash(v.World, v.Id, "pie") * 34 > Skills.Points(v.Other!, "cooking") + Life.Hash(v.World, v.Id, "their pie") * 34;
                    var (up, down) = mine ? (v.Me, v.Other!) : (v.Other!, v.Me);
                    foreach (var one in new[] { v.Me, v.Other! }) Learn(v, one, "cooking", 4);
                    Life.AddMoodlet(v.World, up, "story-pie", "The better pie", 10, "happy", 2880);
                    Recall(v, down, "story", $"Lost the pie contest to {Life.First(up)}", up, Axis(down.Traits.Sociability) > 0.5 ? 0.15 : -0.3, 52);
                    var crowd = (Pies(v, v.Me)?.Came ?? new()).Select((id) => Who(v, id)).Where((a) => a != null && a != v.Me && a != v.Other).Select((a) => a!).ToList();
                    foreach (var one in crowd) { Feed(one, 25); Recall(v, one, "meal", $"{Life.First(up)}'s pie, on the Green", up, 0.4, 44); }
                    return crowd.Count == 0 ? $"{v.M} and {v.O} tried each other's pies on the Green, and agreed that {Life.First(up)}'s was the better one" : $"{Life.First(up)} won the pie contest against {Life.First(down)}. {Journal.And(crowd.Take(3).Select(Life.First).ToList())} had a taste of both";
                }, (v) => $"The pie contest between {v.M} and {v.O} did not happen") with { Anyway = true, While = (v) => !BadBlood(v, v.Me, v.Other!), Moot = (v) => $"{v.M} and {v.O} have fallen out, and there was no pie contest" },
                D("share", (v) => Round(v, v.Me, "Baking a pie together", 60, "joke", v.Me, v.Other!), (v) =>
                {
                    foreach (var one in new[] { v.Me, v.Other! }) { Learn(v, one, "cooking", 8); Feed(one, 25); }
                    Both(v, v.Me, v.Other!, ("friendship", 8), ("familiarity", 8), ("closeness", 5));
                    return $"{v.M} and {v.O} baked a pie together, and ate it";
                }, (v) => $"The baking evening did not happen: {Absent(v.Me.HomeChunkId, v.Other!, v.Me)} was not there"),
                D("judge", (v) => Pies(v, v.Other!) is { } item ? new Going("event:" + item.Id, $"Judging {v.O}'s pies", 25, v.Me, v.Other!) { From = item.StartsAt - 100, Until = item.EndsAt - 15, Tone = "meal" } : null, (v) =>
                {
                    Feed(v.Me, 45); Cheer(v.Me, 10); Learn(v, v.Other!, "cooking", 6);
                    return $"{v.M} tasted {v.O}'s pies on the Green, and gave an opinion of each";
                }, (v) => $"{v.M} did not get to judge {v.O}'s pies") with { Anyway = true, While = (v) => !BadBlood(v, v.Me, v.Other!), Moot = (v) => $"{v.M} and {v.O} have fallen out, and {v.M} judged no pies" },
            },
        },
    };

    static bool Outside(Agent a) => !Weathers.IsSheltered(a.X, a.Z) && !Channels.RunningActivities(a).Any((action) => action.Type is "shift" or "ride");
    static List<SimObject> Lamps(StoryView v) => v.World.Objects.Where((obj) => obj.ChunkId == v.Me.HomeChunkId && obj.Lit != null).ToList();
    static bool Playing(StoryView v, Agent a) => a.Action is { Type: "use", ObjectId: { } id } && v.World.Objects.FirstOrDefault((obj) => obj.Id == id) is { } piece && ObjectActions.FixtureOf(piece) is "stereo" or "radio" && piece.ChunkId == a.HomeChunkId;
    static List<Agent> Kindly(StoryView v) => GrownOf(Neighbours(v)).Where((a) => a.Id != v.Other!.Id && a.HouseholdId != v.Other.HouseholdId && F(v, a, v.Other).Friendship >= 20 && !LifeGoals.Played(v.World, a)).OrderByDescending((a) => F(v, a, v.Other!).Friendship).ThenBy((a) => a.Id, StringComparer.Ordinal).Take(3).ToList();
    static double Saturday(StoryView v) => Today(v) + (5 - Calendar.WeekdayIndex(Today(v)) + 7) % 7;
    static TownEvent? Pies(StoryView v, Agent host) => v.World.Town?.Events.LastOrDefault((item) => item.HostId == host.Id && item.Kind == "gathering" && item.Day == Marks(v) && item.Title.Contains("pies", StringComparison.Ordinal));
    static bool Table(StoryView v, Agent host, string title) => Gather(v, host, "gathering", title, Marks(v), 12 * 60, 15 * 60, "cinder-green", Others(v).Append(v.Me).Where((a) => a.Id != host.Id).Select((a) => a.Id)) != null;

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
