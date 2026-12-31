using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Xunit;

namespace Hearth.Core.Tests.Menu;

public class ArrivalTests
{
    /// <summary>The engine's: what is posted waits for the next frame.</summary>
    sealed class Frames : SynchronizationContext
    {
        readonly Queue<(SendOrPostCallback Do, object? With)> waiting = new();
        public override void Post(SendOrPostCallback d, object? state) => waiting.Enqueue((d, state));
        public void Next() { for (var n = waiting.Count; n > 0; n--) { var (what, with) = waiting.Dequeue(); what(with); } }
    }

    [Fact]
    public void WhatIsReadAlreadyStillWaitsForTheScreenToBeUp()
    {
        var was = SynchronizationContext.Current;
        var frames = new Frames();
        SynchronizationContext.SetSynchronizationContext(frames);
        try
        {
            bool up = false; string? shown = null;
            async void Arrive(Task<string> work) { var found = await Arrival.Later(work); shown = up ? found : "nothing, for there was no screen"; }
            Arrive(Task.FromResult("the saves"));
            up = true;
            for (int i = 0; i < 4; i++) frames.Next();
            Assert.Equal("the saves", shown);
        }
        finally { SynchronizationContext.SetSynchronizationContext(was); }
    }
}
