using System.Collections.Generic;

namespace Hearth.Core.Economy;

/// <summary>Lane-wide cumulative amounts by transaction kind. The last week stays itemised
/// for wages, dues and feedback. Moving a line here never changes a purse or posts income.</summary>
public sealed record LedgerTotals
{
    public long Entries { get; set; }
    public double Wages { get; set; }
    public double WorkedSeconds { get; set; }
    public double Rent { get; set; }
    public double RentUnpaid { get; set; }
    public double Spending { get; set; }
    public double Moving { get; set; }
    public double Payroll { get; set; }
    public double ClosingOwed { get; set; }
    public double ClosingPaid { get; set; }
    public double ClosingUnpaid { get; set; }
    public double Reopening { get; set; }

    void Add(LedgerEntry entry)
    {
        Entries++;
        switch (entry)
        {
            case WageEntry e: Wages += e.Marks; WorkedSeconds += e.SimSeconds; break;
            case RentEntry e: Rent += e.Marks; RentUnpaid += e.Unpaid; break;
            case SpendEntry e: Spending += e.Marks; break;
            case MoveEntry e: Moving += e.Marks; break;
            case PayrollEntry e: Payroll += e.Marks; break;
            case CloseEntry e:
                ClosingOwed += e.Owed;
                ClosingPaid += e.Purse;
                ClosingUnpaid += e.Unpaid ?? (e.Owed - e.Purse);
                break;
            case ReopenEntry e: Reopening += e.Marks; break;
        }
    }

    static double At(LedgerEntry e) => e switch
    {
        WageEntry x => x.At, RentEntry x => x.At, SpendEntry x => x.At, MoveEntry x => x.At,
        PayrollEntry x => x.At, CloseEntry x => x.At, ReopenEntry x => x.At, _ => double.PositiveInfinity
    };

    public static LedgerTotals AllTime(EconomyState state)
    {
        var totals = state.Archived is { } old ? old with { } : new LedgerTotals();
        foreach (var entry in state.Ledger) totals.Add(entry);
        return totals;
    }

    public static EconomyState Compact(EconomyState state, double now)
    {
        var before = now - 7 * 86400;
        if (before <= 0 || !state.Ledger.Exists(e => At(e) < before)) return state;
        var totals = state.Archived is { } old ? old with { } : new LedgerTotals();
        var recent = new List<LedgerEntry>();
        foreach (var entry in state.Ledger)
            if (At(entry) < before) totals.Add(entry);
            else recent.Add(entry);
        return state with { Ledger = recent, Archived = totals };
    }
}
