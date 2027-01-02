namespace Hearth.Core.Sim;

public static partial class Actions
{
    /// <summary>Settle somebody on the bench in their cell, or down for the night on it. They stay at it until they are let out.</summary>
    internal static void InTheCell(World world, Agent agent, bool night)
    {
        CancelAction(world, agent);
        Take(agent, new Action { Type = "linger", Verb = night ? "sleep" : "sit", Clip = night ? "sleep" : "sit", Remaining = 60, Label = night ? Jail.ASLEEP : Jail.SITTING });
    }
}
