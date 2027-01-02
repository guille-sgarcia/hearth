using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

// What is the player's to say about who lives in the house, and who is with the little ones. None of these happens by itself to the played household.
public static partial class Situations
{
    static Infant? Small(StoryView v) => v.World.Life?.Family?.Infants.FirstOrDefault((one) => one.Id == v.Ref && one.HouseholdId == v.Me.HouseholdId);
    static string Smalls(StoryView v) => Journal.And(Family.InfantsAt(v.World, v.Me.HouseholdId).Select((one) => one.Name.Split(' ')[0]).ToList());
    static string DayWord(StoryView v, double due) => (Math.Floor(due / 1440) - Today(v)) switch { <= 0 => "today", 1 => "tomorrow", _ => "the day after tomorrow" };

    /// <summary>Where the bond of somebody who lives with an ex says they came from, if that is still a home.</summary>
    static PairBond? WayBack(StoryView v) => v.World.Life?.Bonds.FirstOrDefault((bond) => bond.Mover == v.Me.Id && bond.Romance == "ex" && bond.LeftHome != null && Households.HouseholdById(v.World, bond.LeftHome) is { MemberIds.Count: > 0 } && Who(v, bond.A == v.Me.Id ? bond.B : bond.A)?.HouseholdId == v.Me.HouseholdId);

    static string With(StoryView v)
    {
        // (Their children go too where nobody else who raised them stays: Family.OnMoved.)
        var goes = Family.ChildrenOf(v.World, v.Me.Id).Where((child) => child.Died == null && (Who(v, child.Id) is { } one ? one.HouseholdId == v.Me.HouseholdId && !Grown.Is(one) : Family.InfantsAt(v.World, v.Me.HouseholdId).Any((small) => small.Id == child.Id))
            && !child.Parents.Any((id) => id != v.Me.Id && Who(v, id)?.HouseholdId == v.Me.HouseholdId)).Select((child) => child.Name.Split(' ')[0]).ToList();
        return goes.Count == 0 ? "" : $" {Journal.And(goes)} would go too.";
    }

    static IEnumerable<Situation> Care_()
    {
        yield return new("own_place", "A place of one's own", 2, (v) =>
            {
                if (!LifeGoals.Played(v.World, v.Me) || GrownOf(Mates(v)).Count() < 1) return null;
                if (WayBack(v) is { } bond) return new(Who(v, bond.A == v.Me.Id ? bond.B : bond.A), null, Households.HouseholdById(v.World, bond.LeftHome!)!.Name, "back|" + bond.LeftHome);
                if (Lodging.Why(v.World, v.Me) == null || Lodging.EmptyHouses(v.World).FirstOrDefault() is not { } house) return null;
                return new(GrownOf(Mates(v)).OrderByDescending((a) => Family.Relation(v.World, v.Me.Id, a.Id) is "mother" or "father" or "grandmother" or "grandfather" ? 1 : 0).ThenByDescending((a) => Warm(v, v.Me, a)).ThenBy((a) => a.Id, StringComparer.Ordinal).First(),
                    null, Layout.StructureById(house)?.Name ?? house, "new|" + house);
            },
            (v) => v.Ref!.StartsWith("back|", StringComparison.Ordinal) ? $"{v.M} and {v.O} have parted, and still live in one house."
                : Lodging.Why(v.World, v.Me) == "crowded" ? $"There are more people at {HomeName(v, v.Me)} than places for a bed." : $"{v.M} is {Math.Floor(Aging.YearsOf(v.Me)).Written()}, and still lives with {v.O}.",
            (v) => (v.Ref!.StartsWith("back|", StringComparison.Ordinal) ? $"At {v.What} they would have {v.M} back." : $"{v.What} stands empty.") + With(v),
            A("go", (v) => $"{v.M} moves to {v.What}", "A share of the purse goes with them", (v) => 0.2, (v) =>
            {
                var (kind, at) = (v.Ref!.Split('|')[0], v.Ref.Split('|')[1]);
                if (kind == "back") { if (WayBack(v) is not { } pair) return Fell($"There is no room for {v.M} at {v.What} any more"); var to = pair.LeftHome!; (pair.Mover, pair.LeftHome) = (null, null); Life.Relocate(v.World, v.Me, to); }
                else if (Lodging.Settle(v.World, v.Me, at, false) == null) return Fell($"Somebody else has taken {v.What}");
                Link.MirrorPurse(v.World);
                Recall(v, v.Me, "story", $"They helped me carry my things to {v.What}", v.Other, 0.5, 60);
                return $"{v.M} has moved to {v.What}";
            }).Then(4, 6, (v) =>
            {
                Recall(v, v.Me, "story", "The first week with a front door of my own", null, 0.5, 52);
                return $"{v.M} has found a place for everything at {HomeName(v, v.Me)}, and asks after {v.O}";
            }),
            A("stay", (v) => $"{v.M} stays", "Nothing changes, and they know they are wanted", (v) => 0.4, (v) =>
            {
                if (WayBack(v) is { } pair) (pair.Mover, pair.LeftHome) = (null, null);
                Mood(v, v.Me, "Wanted at home", 5, "happy", 30);
                Both(v, v.Me, v.Other!, ("closeness", 4), ("friendship", 3));
                return $"{v.M} is staying at {HomeName(v, v.Me)}";
            }).Then(4, 6, (v) =>
            {
                Recall(v, v.Me, "story", "Stayed at home, and was asked to", v.Other, 0.4, 48);
                return Together(v.Me, v.Other) ? $"{v.M} and {v.O} have got used to the idea that nobody is going anywhere" : $"{v.M} is glad to have stayed at {HomeName(v, v.Me)}";
            }))
        {
            Else = "nobody goes anywhere",
            Still = (v) => LifeGoals.Played(v.World, v.Me) && (v.Ref!.StartsWith("back|", StringComparison.Ordinal) ? WayBack(v) != null : Lodging.Why(v.World, v.Me) != null && Lodging.EmptyHouses(v.World).Contains(v.Ref.Split('|')[1])),
            Past = (v) => $"{v.What} is no longer to be had, and {v.M} is staying at {HomeName(v, v.Me)}",
            Unanswered = (v) => $"Nothing was said about it, and {v.M} is staying at {HomeName(v, v.Me)}",
        };

        yield return new("minding", "Who is with the little ones?", 1, (v) =>
            {
                if (!LifeGoals.Played(v.World, v.Me) || Family.InfantsAt(v.World, v.Me.HouseholdId).FirstOrDefault() is not { } small) return null;
                var grown = GrownOf(Mates(v)).OrderByDescending((a) => Life.PartnerOf(v.World, v.Me.Id) == a.Id ? 1 : 0).ThenBy((a) => a.Id, StringComparer.Ordinal).FirstOrDefault((a) => Career(v, a) != null);
                return new(grown, Care.Kin(v.World, v.Me.HouseholdId, Today(v) + 1), Smalls(v), small.Id);
            },
            (v) => Career(v, v.Me) == null ? $"{v.What} cannot be left alone on a day when everybody has work to go to."
                : v.Other != null ? $"{v.M} and {v.O} both have work to go to, and {v.What} cannot be left alone." : $"{v.M} has work to go to, and {v.What} cannot be left alone.",
            (v) => $"Whatever you choose holds until you change it at the cot.",
            A("me", (v) => $"{v.M} stays at home", "Half pay for five days, then none", (v) => 0.4, (v) => { Care.Settled(v.World, v.Me, "home", v.Me.Id); return $"{v.M} stays at home with {v.What} on working days"; }) with { Now = (v) => Care.PartPay(v.World, v.Me.HouseholdId) },
            A("other", (v) => $"{v.O} stays at home", "Half pay for five days, then none", (v) => 0.4, (v) => { Care.Settled(v.World, v.Me, "home", v.Other!.Id); return $"{v.O} stays at home with {v.What} on working days"; }).When((v) => v.Other != null) with { Now = (v) => Care.PartPay(v.World, v.Me.HouseholdId) },
            A("kin", (v) => $"Ask {v.T} to have them", "Costs nothing, but they will not have every day free", (v) => 0.5, (v) =>
            {
                Care.Settled(v.World, v.Me, "kin", v.Third!.Id);
                Recall(v, v.Third, "story", $"{v.M} trusts me with {v.What}", v.Me, 0.5, 52);
                return $"{v.T} has {v.What} while everybody is at work";
            }).When((v) => v.Third != null),
            A("paid", "A childminder", $"{Care.FEE.Written()} marks for each working day", (v) => 0.3, (v) => { Care.Settled(v.World, v.Me, "paid", null); return $"{v.What} {(Journaled(v.What) ? "go" : "goes")} to a childminder while everybody is at work"; }).When((v) => Purse(v, v.Me) >= Care.FEE))
        {
            Else = "one of them stays at home, and they take turns",
            ElseNow = (v) => Care.AsItIs(v.World, v.Me.HouseholdId).Else,
            Called = true,
            Still = (v) => LifeGoals.Played(v.World, v.Me) && Small(v) != null,
            Past = (v) => $"{v.What} {(Journaled(v.What) ? "need" : "needs")} nobody to mind them any more",
            Unanswered = (v) => $"Nothing was said about it. {Care.AsItIs(v.World, v.Me.HouseholdId).Said(v.What!)}",
        };

        yield return new("left_alone", "A word about the little one", 1, (v) => null,
            (v) => $"{v.O} heard {v.What} crying, and nobody came.",
            (v) => $"“{v.What} cannot be left like that,” {v.O} says.",
            A("sorry", "Say it will not happen again", "They will look in all the same", (v) => 0.5, (v) => { Care.Heard(v.World, v.Me.HouseholdId); Both(v, v.Me, v.Other!, ("trust", 3)); return $"{v.M} promised {v.O} that it would not happen again"; }),
            A("excuse", "Say you were only gone a moment", "They were there, and know how long it was", (v) => 0.2, (v) => { Care.Heard(v.World, v.Me.HouseholdId); Feel(v, v.Other!, v.Me, ("trust", -6), ("friendship", -3)); return $"{v.M} told {v.O} it had only been a moment. {v.O} did not believe it"; }))
        {
            Called = true,
            Still = (v) => Small(v) != null,
            Past = (v) => $"{v.What} is no longer little enough for it to matter",
            Unanswered = (v) => $"{v.M} had nothing to say to {v.O} about {v.What}",
        };

        yield return new("last_word", "A day to do better by", 1, (v) => null,
            (v) => $"{v.What} has been left alone again since {v.O} spoke to {v.M}.",
            (v) => Care.Due(v.World, v.Me.HouseholdId) is { } due ? $"“If it goes on, {v.What} comes to me at ten {DayWord(v, due)}, for a day,” {v.O} says." : $"“It cannot go on,” {v.O} says.",
            A("word", "Somebody will be there", "If it is so until then, it ends there", (v) => 0.6, (v) => { Care.Promise(v.World, v.Me.HouseholdId, true); return $"{v.M} gave {v.O} their word that somebody would always be with {v.What}"; }),
            A("let", "It may be for the best", "They go, and everybody sleeps", (v) => 0.2, (v) => { Care.Promise(v.World, v.Me.HouseholdId, false); return $"{v.M} and {v.O} agreed that {v.What} would stay with {v.O} for a day"; }))
        {
            Else = "it goes by whether it happens again",
            Called = true,
            Still = (v) => Small(v) != null && Care.Due(v.World, v.Me.HouseholdId) != null,
            Past = (v) => $"{v.O} has said no more about {v.What}",
            Unanswered = (v) => $"{v.M} did not answer {v.O}. If it happens again, {v.What} goes to {v.O} for a day",
        };
    }

    /// <summary>More than one of them named: "Edie and Bo".</summary>
    static bool Journaled(string? names) => names?.Contains(" and ", StringComparison.Ordinal) == true;
}
