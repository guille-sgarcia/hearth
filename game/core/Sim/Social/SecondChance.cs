using System;
using System.Linq;

namespace Hearth.Core.Sim;

public static partial class SocialStories
{
    const double RepairMinutes = 2 * 1440;
    static bool StrongBond(DirectedFeelings row) => row.Trust >= 80 && row.Closeness >= 75;

    static void ExtendRift(World w, Partnership p, Agent me, Agent other, Memory hurt)
    {
        p.SecondChanceAt = Life.Now(w);
        var line = FormattableString.Invariant($"{Life.First(me)} is still hurt about Day {hurt.Day:0}. Talking it through with {Life.First(other)} or keeping a promise in the next two days could help.");
        var record = ReactionHistory.Record(w, me, other, "second_chance", line: line, trigger: hurt);
        Life.Tell(w, line, new() { me.Id, other.Id }, true, "second_chance", 88, line, record?.EventSource);
    }

    static void TalkItThrough(World w, PairBond bond, Agent a, Agent b)
    {
        if (bond.Partnership is not { SecondChanceAt: not null } p) return;
        var me = p.Hurt == a.Id ? a : b;
        var other = me == a ? b : a;
        var repair = Life.Remember(w, me, "made_amends", $"{Life.First(a)} and {Life.First(b)} talked through what happened", other.Id, 0.7, 68);
        KeptWord(w, me, other, repair);
        Resolve(w, bond, p, me, other);
    }

    internal static void KeptWord(World w, Agent me, Agent other, Memory repair)
    {
        if (Life.BondOf(w, me.Id, other.Id)?.Partnership is not { SecondChanceAt: not null } p ||
            p.Hurt != me.Id || repair.About != other.Id) return;
        p.RepairId = repair.Id;
        var hurt = me.Memory.FirstOrDefault(m => m.Id == p.ReasonId);
        if (hurt != null) hurt.Repaired = true;
    }

    internal static void NewBetrayal(World w, Agent owner, Agent partner, Memory evidence)
    {
        if (Life.BondOf(w, owner.Id, partner.Id)?.Partnership?.SecondChanceAt == null ||
            !Independent(owner) || !Independent(partner) || evidence.About != partner.Id) return;
        var decision = ReactionHistory.Record(w, owner, partner, "breakup", -1, trigger: evidence);
        if (decision != null) decision.Note = "Another betrayal ended their chance to make amends.";
        Life.Breakup(w, owner, partner, evidence, decision: decision);
    }
}
