namespace Hearth.Core.Sim.Look;

/// <summary>look/apply.ts. TODO(look port): validate the wearing and derive the appearance (wornLook).</summary>
public static class LookApply
{
    public static void SetWearing(Agent agent, Wearing wearing)
    {
        agent.Wearing = wearing;
    }
}
