using System;
using static Hearth.Core.Building.Model;

namespace Hearth.Core.Building;

public sealed record PursePort(Func<double, bool> Charge, Action<double> Refund);

/// <summary>play.ts</summary>
public static class Play
{
    /// <summary>
    /// Apply an edit and move the purse by the change in marks already stored on the shell.
    /// A placement the purse cannot cover does not land.
    /// </summary>
    public static BuildingResult<HouseholdModel> ApplyEdit(BuildingSession session, BuildingResult<HouseholdModel> result, PursePort purse)
    {
        if (!result.Ok) return result;
        var before = Cost.ChargedTotal(session.Model);
        var after = Cost.ChargedTotal(result.Value);
        var delta = after - before;
        if (delta > 0 && !purse.Charge(delta)) return Fail("purse", "The purse cannot cover that");
        if (delta < 0) purse.Refund(-delta);
        session.Remember();
        session.Replace(result.Value);
        return result;
    }

    public static bool UndoEdit(BuildingSession session, PursePort purse)
    {
        if (!session.CanUndo()) return false;
        var before = Cost.ChargedTotal(session.Model);
        session.Undo();
        var delta = Cost.ChargedTotal(session.Model) - before;
        if (delta > 0 && !purse.Charge(delta))
        {
            session.Redo();
            return false;
        }
        if (delta < 0) purse.Refund(-delta);
        return true;
    }

    public static bool RedoEdit(BuildingSession session, PursePort purse)
    {
        if (!session.CanRedo()) return false;
        var before = Cost.ChargedTotal(session.Model);
        session.Redo();
        var delta = Cost.ChargedTotal(session.Model) - before;
        if (delta > 0 && !purse.Charge(delta))
        {
            session.Undo();
            return false;
        }
        if (delta < 0) purse.Refund(-delta);
        return true;
    }
}
