using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

public enum PoliceDuty
{
    Desk, Patrol, LostProperty, Calls, Fines, Statements, LeadPair, PlanShift,
    SearchScene, Lab, Interview, CompareSuspects, Arrest, RunCase, AssignOfficer,
    SetPriorities, ReviewStanding
}

public static partial class Careers
{
    public const string Police = "police";

    // Register with the economy when the station has a routable workplace.
    // Keep all six in Employment.StepIndex so save cleanup never clips a senior rank.
    internal static readonly Career PoliceCareer = new()
    {
        Id = Police, Name = "Police", ShiftStartSeconds = 8 * 3600, ShiftEndSeconds = 16 * 3600,
        Steps = new()
        {
            Rung("cadet", "Cadet", 5), Rung("constable", "Constable", 7),
            Rung("sergeant", "Sergeant", 9), Rung("detective", "Detective", 11),
            Rung("inspector", "Inspector", 13), Rung("chief", "Chief", 15)
        }
    };

    static (int Skill, double Boss, double Days) PoliceAsks(double next) => next switch
    {
        1 => (1, 6, 5), 2 => (2, 18, 7), 3 => (3, 32, 9),
        4 => (4, 45, 11), _ => (5, 60, 14)
    };

    static bool PolicePostTaken(World world, double rank)
    {
        if (rank < 4) return false;
        foreach (var home in world.Economy.Households)
            foreach (var job in home.Employments)
                if (job.CareerId == Police && job.StepIndex == rank) return true;
        return false;
    }

    public static int FirstRank(PoliceDuty duty) => duty switch
    {
        PoliceDuty.Desk or PoliceDuty.Patrol or PoliceDuty.LostProperty => 0,
        PoliceDuty.Calls or PoliceDuty.Fines or PoliceDuty.Statements => 1,
        PoliceDuty.LeadPair or PoliceDuty.PlanShift => 2,
        PoliceDuty.SearchScene or PoliceDuty.Lab or PoliceDuty.Interview or
            PoliceDuty.CompareSuspects or PoliceDuty.Arrest => 3,
        PoliceDuty.RunCase or PoliceDuty.AssignOfficer => 4,
        PoliceDuty.SetPriorities or PoliceDuty.ReviewStanding => 5,
        _ => int.MaxValue
    };

    // Rank permission only. Case and custody rules still have to allow the action.
    public static bool HasPoliceRank(World world, Agent agent, PoliceDuty duty) =>
        On(world) && agent.Life is { } life && !LifeStages.Young(life.Stage) && Law.CustodyOf(world, agent.Id)?.State is not ("held" or "jail") &&
        JobOf(world, agent.Id) is { CareerId: Police, StepIndex: >= 0 and < 6 } job &&
        job.StepIndex >= FirstRank(duty);
}
