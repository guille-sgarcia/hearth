using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hearth.Core.Menu;
using Xunit;

namespace Hearth.Core.Tests.Menu;

/// <summary>Nobody leaves past an unfinished save without having said so.</summary>
public class SaveDeskTests
{
    static Task<SaveDesk.Day> Day(string text = "day") => Task.FromResult(new SaveDesk.Day("game", text, new SaveCard()));

    [Fact]
    public void AWriterThirtySecondsLateIsWaitedFor()
    {
        var written = false;
        var desk = new SaveDesk((_, _, _) => { Thread.Sleep(30_000); written = true; });
        _ = desk.Keep(Day(), null, "", null);
        var told = 0;
        var clock = Stopwatch.StartNew();
        desk.Finish((_) => told++);
        Assert.True(written);
        Assert.InRange(clock.Elapsed.TotalSeconds, 29, 60);
        Assert.InRange(told, 4, 12);
    }

    [Fact]
    public async Task ALateSaveIsAskedAboutAndGoneOnWithOnceItIsThere()
    {
        using var late = new ManualResetEventSlim();
        var desk = new SaveDesk((_, _, _) => late.Wait());
        var said = new List<string>();
        var answer = new TaskCompletionSource<Parting>();
        var leaving = desk.Leave(() => desk.Keep(Day(), null, "", null), () => said.Add("saving"), (wrong) => { said.Add(wrong ?? "slow"); return answer.Task; }, 0.05);
        await Task.Delay(400);
        Assert.False(leaving.IsCompleted);
        Assert.Equal(new[] { "saving", "slow" }, said);
        late.Set();
        // (Nobody answered; the save came through by itself.)
        Assert.True(await leaving.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.False(desk.Busy);
    }

    [Fact]
    public async Task AFailedSaveIsAChoice()
    {
        var full = true;
        var desk = new SaveDesk((_, _, _) => { if (full) throw new IOException("the disk is full"); });
        Task<bool> Leave(Func<string?, Parting> answer) => desk.Leave(() => desk.Keep(Day(), null, "", null), () => { }, (wrong) => Task.FromResult(answer(wrong)));
        Assert.False(await Leave((_) => Parting.Stay));
        Assert.True(await Leave((_) => Parting.Go));
        var asked = new List<string?>();
        // Room is made, and it is tried again.
        Assert.True(await Leave((wrong) => { asked.Add(wrong); full = false; return Parting.Again; }));
        Assert.Equal(new[] { "the disk is full" }, asked);
    }

    [Fact]
    public async Task OnlyThePlayerGivesASaveUp()
    {
        using var never = new ManualResetEventSlim();
        var desk = new SaveDesk((_, _, _) => never.Wait());
        Assert.True(await desk.Leave(() => desk.Keep(Day(), null, "", null), () => { }, (_) => Task.FromResult(Parting.Go), 0.05));
        Assert.True(desk.Busy);
        await Task.Run(() => desk.Finish()).WaitAsync(TimeSpan.FromSeconds(20));
        never.Set();
    }

    [Fact]
    public async Task OneSaveGivenUpGivesNoOtherUp()
    {
        using var late = new ManualResetEventSlim();
        var desk = new SaveDesk((_, _, _) => late.Wait());
        // Off to the title screen without a save that takes long; then another game is played and saved.
        Assert.True(await desk.Leave(() => desk.Keep(Day(), null, "", null), () => { }, (_) => Task.FromResult(Parting.Go), 0.05));
        _ = desk.Keep(Day(), null, "", null);
        var finish = Task.Run(() => desk.Finish());
        await Task.Delay(300);
        Assert.False(finish.IsCompleted);
        late.Set();
        await finish.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.False(desk.Busy);
    }

    [Fact]
    public async Task SavesGoOneAfterAnother()
    {
        var order = new List<string>();
        var desk = new SaveDesk((id, _, _) => { if (id == "first") Thread.Sleep(200); lock (order) order.Add(id!); });
        var (first, second) = (desk.Keep(Day(), "first", "", null), desk.Keep(Day(), "second", "", null));
        Assert.Null(await second);
        Assert.Equal(new[] { "first", "second" }, order);
        Assert.True(first.IsCompleted);
        // One that fails does not hold up the next.
        Assert.NotNull(await desk.Keep(Task.FromException<SaveDesk.Day>(new InvalidOperationException("no day")), "third", "", null));
        Assert.Null(await desk.Keep(Day(), "fourth", "", null));
    }
}
