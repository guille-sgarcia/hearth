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
        var second = Make();
        Assert.True(second.Began());
        second.Ended();
        Assert.False(Make().Began());
    }

    [Fact]
    public void TheMarkOfAnEarlierVersionStillCounts()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "running.txt"), "not a number");
        Assert.True(Make().Began());
        Assert.False(File.Exists(Path.Combine(dir, "running.txt")));
    }

    [Fact]
    public void ARunThatLeftNoMarkTakesNobodyElsesAway()
    {
        Make().Began();
        // (A still or a script, started and ended while the game is open.)
        Make().Ended();
        Assert.True(Make().Began());
    }

    [Fact]
    public void AnotherCopyThatIsStillOpenHasNotCrashedAndKeepsItsMark()
    {
        // (The test's own parent is a program that goes on: a mark of its number and its start is a copy still open.)
        using var own = System.Diagnostics.Process.GetCurrentProcess();
        Directory.CreateDirectory(dir);
        var living = System.Diagnostics.Process.GetProcesses().First((one) => { try { return one.Id != own.Id && one.StartTime < own.StartTime; } catch (Exception) { return false; } });
        var mark = Path.Combine(dir, $"running-{living.Id}.txt");
        File.WriteAllText(mark, ProblemReports.Mark(living));
        var here = Make();
        Assert.False(here.Began());
        Assert.True(here.AnotherOpen());
        here.Ended();
        Assert.True(File.Exists(mark));
        // The same number used again by a program started since is not that copy.
        File.WriteAllText(mark, $"{living.Id}\n{living.StartTime.ToUniversalTime().AddHours(-5):o}");
        Assert.True(Make().Began());
        Assert.False(File.Exists(mark));
        Assert.False(here.AnotherOpen());
    }

    [Theory]
    [InlineData(@"C:\Users\Ada", @"at c:\users\ADA\hearth\Oven.cs:3")]
    [InlineData(@"C:\Users\Ada", @"{""path"":""C:\\Users\\Ada\\AppData\\x.json""}")]
    [InlineData(@"C:\Users\Ada", @"C:/Users/ada/AppData, file:///c:/users/ada/x")]
    [InlineData(@"C:\Users\Ada", @"D:\Backup\Ada\hearth.zip")]
    [InlineData(@"C:\Users\Ada Lovelace", @"file:///C:/Users/Ada%20Lovelace/x and C:\Users\ADALOV~1\Temp")]
    [InlineData("/Users/ada", "/Users/ada: /Volumes/Macintosh HD/Users/ada/Library")]
    public void NoSpellingOfTheHomeFolderGetsThrough(string home, string said)
    {
        var text = File.ReadAllText(new ProblemReports(dir, () => "Hearth", home).Write("Broke", said, At)!);
        Assert.DoesNotContain("ada", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("lovelace", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SomebodyInTheGameMayHaveThePlayersName()
    {
        var text = File.ReadAllText(new ProblemReports(dir, () => "Hearth", "/home/mira").Write("Broke", "Mira could not sit in /home/mira/x", At)!);
        Assert.Contains("Mira could not sit in ~/x", text);
    }
}
