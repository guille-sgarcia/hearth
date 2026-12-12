namespace Hearth.Core.Sim.Look;

/// <summary>rand.ts streamFrom: a `next()` stream over the world's mulberry32 state.</summary>
public sealed class RngStream
{
    double state;

    public RngStream(double state)
    {
        this.state = JsInt.ToUint32(state);
    }

    public double Next()
    {
        var roll = Rng.NextRng(state);
        state = roll.State;
        return roll.Value;
    }

    public double State => state;

    public System.Func<double> AsFunc() => Next;
}
