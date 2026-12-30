using System;
using System.IO;
using System.Linq;
using Hearth.Core.Menu;
using Xunit;

namespace Hearth.Core.Tests.Menu;

public sealed class ProblemReportsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "hearth-problems-" + Guid.NewGuid().ToString("N"));
    static readonly DateTime At = new(2026, 12, 30, 9, 0, 0, DateTimeKind.Utc);
    ProblemReports Make() => new(dir, () => "Hearth 0.1.0", "/home/ada");
    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    [Fact]
    public void AReportSaysWhatBrokeAndWhatCameBeforeButNotWhoseMachineItIs()
    {
        var reports = Make();
        for (var n = 1; n <= ProblemReports.LINES + 5; n++) reports.Heard($"line {n}.");
        var path = reports.Write("A task failed", "System.Exception: no\n   at Oven in /home/ada/hearth/Oven.cs:line 3", At)!;
        var text = File.ReadAllText(path);
        Assert.Equal("problem-20261230-090000.txt", Path.GetFileName(path));
        Assert.Contains("Hearth 0.1.0", text);
        Assert.Contains("~/hearth/Oven.cs:line 3", text);
        Assert.DoesNotContain("ada", text);
        Assert.DoesNotContain("line 5.", text);
        Assert.Contains("line 6.", text);
    }

    [Fact]
    public void OneFaultIsWrittenOnceAndARunWritesOnlyAFew()
    {
        var reports = Make();
        Assert.NotNull(reports.Write("Broke", "A\nat B\nfor Mira", At));
        Assert.Null(reports.Write("Broke", "A\nat B\nfor Hugo", At));
        for (var n = 0; n < 20; n++) reports.Write("Broke", $"other {n}", At);
        Assert.Equal(ProblemReports.A_RUN, Directory.GetFiles(reports.Folder).Length);
    }

    [Fact]
    public void OnlyTheNewestStay()
    {
        for (var run = 0; run < 4; run++)
        {
            var reports = Make();
            for (var n = 0; n < ProblemReports.A_RUN; n++) reports.Write("Broke", $"{run} {n}", At.AddMinutes(run * 10 + n));
        }
        var left = Directory.GetFiles(Path.Combine(dir, ProblemReports.FOLDER)).Select(Path.GetFileName).OrderBy((name) => name).ToList();
        Assert.Equal(ProblemReports.KEPT, left.Count);
        Assert.Equal("problem-20261230-092000.txt", left[0]);
    }

    [Fact]
    public void ARunThatNeverClosedIsNoticedOnTheNext()
    {
        Assert.False(Make().Began());
        Assert.True(Make().Began());
        Make().Ended();
        Assert.False(Make().Began());
        // Another copy that is still open has not crashed: the test's own parent stands in for a program of another name.
        File.WriteAllText(Path.Combine(dir, "running.txt"), "not a number");
        Assert.True(Make().Began());
    }
}
