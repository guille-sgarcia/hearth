using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>Someone in the tree as the panel shows them: what they are to the one in the middle, and how they are.</summary>
public sealed record TreeCell(string Id, string Name, string Word, string Note, bool Gone, bool Little, IReadOnlyList<string> Parents);

/// <summary>The family around one person, oldest generation first; empty generations are left out.</summary>
public static class FamilyTree
{
    public static List<List<TreeCell>> Around(World world, string id)
    {
        var rows = new List<List<TreeCell>>();
        if (world.Life?.Family is not { } state || Family.PersonOf(world, id) is not { } me) return rows;
        TreePerson? Get(string who) => state.People.FirstOrDefault((person) => person.Id == who);
        IEnumerable<string> ChildrenOf(IEnumerable<string> of) => of.SelectMany((one) => Family.ChildrenOf(world, one)).Select((person) => person.Id).Distinct();
        var parents = me.Parents.Where((one) => Get(one) != null).ToList();
        var grand = parents.SelectMany((one) => Get(one)!.Parents).Where((one) => Get(one) != null).Distinct().ToList();
        var siblings = ChildrenOf(parents).Where((one) => one != id).ToList();
        var partners = (me.Partners ?? new()).AsEnumerable().Reverse().ToList();
        if (Life.PartnerOf(world, id) is { } now && Life.RomanceOf(world, id, now) is "partners" or "living")
        {
            partners.Remove(now);
            partners.Insert(0, now);
        }
        // (An old flame stays in the tree only through a child they had together.)
        partners.RemoveAll((one) => Get(one) is not { } them || Family.Relation(world, id, one) != "partner" && !Family.ChildrenOf(world, id).Any((child) => child.Parents.Contains(one)));
        var children = ChildrenOf(new[] { id }).ToList();
        var below = ChildrenOf(children).ToList();
        void Row(IEnumerable<string> ids)
        {
            var row = ids.Distinct().Select((one) => Cell(world, id, Get(one)!)).ToList();
            if (row.Count > 0) rows.Add(row);
        }
        Row(grand);
        Row(parents);
        Row(siblings.Append(id).Concat(partners));
        Row(children);
        Row(below);
        return rows;
    }

    static TreeCell Cell(World world, string of, TreePerson person)
    {
        var word = person.Id == of ? "" : Family.Relation(world, of, person.Id);
        if (word == "" && person.Id != of) word = "together once";
        var infant = world.Life!.Family!.Infants.FirstOrDefault((one) => one.Id == person.Id);
        var agent = world.Agents.FirstOrDefault((one) => one.Id == person.Id);
        var note = person.Died is { } died ? person.Aged is { } aged ? FormattableString.Invariant($"lived to {Math.Floor(aged):0}") : FormattableString.Invariant($"died on day {died:0}") : person.Left is { } left ? FormattableString.Invariant($"left the lane on day {left:0}")
            : infant != null ? infant.Years < 1 ? "a baby" : FormattableString.Invariant($"{Math.Floor(infant.Years):0}")
            : agent != null ? FormattableString.Invariant($"{Math.Floor(Aging.YearsOf(agent)):0}")
            // (Whom nobody has found yet has not moved anywhere, as far as anybody knows.)
            : world.Life.Crime?.Bodies.Find((body) => body.Who == person.Id) is { } unseen ? FormattableString.Invariant($"{Math.Floor(unseen.Years):0}") : "moved away";
        return new(person.Id, person.Name.Split(' ')[0], word, note, person.Died != null, infant != null, person.Parents);
    }
}
