using System;
using Hearth.Core.Sim.Look;
using Xunit;

namespace Hearth.Core.Tests.Sim.Look;

public class StreamPackTests
{
    static float[] Body(int points)
    {
        var rng = new Random(4);
        var v = new float[points * 3];
        for (int i = 0; i < points; i++)
        {
            float t = i / (float)points;
            v[i * 3] = MathF.Sin(t * 400) * 0.3f + (float)rng.NextDouble() * 0.001f;
            v[i * 3 + 1] = t * 1.8f;
            v[i * 3 + 2] = MathF.Cos(t * 400) * 0.2f;
        }
        return v;
    }

    [Fact]
    public void FloatsComeBackWithinATwentiethOfAMillimetre()
    {
        var v = Body(20000);
        var p = StreamPack.Floats(v, 3);
        var back = StreamPack.Floats(p);
        Assert.Equal(v.Length, back.Length);
        for (int i = 0; i < v.Length; i++) Assert.InRange(MathF.Abs(v[i] - back[i]), 0, 5e-5f);
        Assert.True(p.Size < v.Length * 4 / 2, $"{p.Size} bytes for {v.Length * 4}");
    }

    [Fact]
    public void AConstantStreamTakesNextToNothingAndIsExact()
    {
        var v = new float[40000];
        Array.Fill(v, 0.35f);
        var p = StreamPack.Floats(v, 4);
        Assert.True(p.Size < 600);
        Assert.All(StreamPack.Floats(p), x => Assert.Equal(0.35f, x));
    }

    [Fact]
    public void JumpsAcrossTheWholeRangeSurvive()
    {
        float[] v = [0, 1, 0, 1, 1, 0, 0.5f, 0.25f];
        var back = StreamPack.Floats(StreamPack.Floats(v, 1));
        for (int i = 0; i < v.Length; i++) Assert.Equal(v[i], back[i], 4);
    }

    [Fact]
    public void WholeNumbersComeBackExactly()
    {
        var rng = new Random(9);
        var v = new int[30001];
        for (int i = 0; i < v.Length; i++) v[i] = rng.Next(0, 300000);
        v[5] = int.MaxValue; v[6] = int.MinValue; v[7] = -1;
        Assert.Equal(v, StreamPack.Ints(StreamPack.Ints(v, 3)));
    }

    [Fact]
    public void EmptyStreamsAreFine()
    {
        Assert.Empty(StreamPack.Floats(StreamPack.Floats(ReadOnlySpan<float>.Empty, 3)));
        Assert.Empty(StreamPack.Ints(StreamPack.Ints(ReadOnlySpan<int>.Empty, 3)));
    }
}
