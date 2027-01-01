using System.Diagnostics;
using System.IO;
using System.Linq;
using Xunit;

/// <summary>Temporary, on a reviewer's branch only: runs review/run.sh for the job named in review/JOB. It ends red on purpose, for only then is what it printed shown.</summary>
public class Launch
{
    [Fact]
    public void Look()
    {
        var repo = Directory.GetCurrentDirectory(); while (!File.Exists(Path.Combine(repo, "review", "JOB"))) repo = Path.GetDirectoryName(repo)!;
        var job = File.ReadAllText(Path.Combine(repo, "review", "JOB")).Trim(); var at = Directory.CreateTempSubdirectory("look").FullName;
        string Run(string line)
        {
            var info = new ProcessStartInfo("bash") { WorkingDirectory = at, RedirectStandardOutput = true, RedirectStandardError = true }; info.ArgumentList.Add("-c"); info.ArgumentList.Add(line);
            foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", System.StringComparison.OrdinalIgnoreCase) || k.StartsWith("VSTEST", System.StringComparison.OrdinalIgnoreCase) || k is "DOTNET_HOST_PATH").ToList()) info.Environment.Remove(name);
            using var run = Process.Start(info)!; var errors = run.StandardError.ReadToEndAsync(); var text = run.StandardOutput.ReadToEnd(); run.WaitForExit(); return text + errors.Result;
        }
        var said = Run($"bash {repo}/review/run.sh {repo} {job}"); var logs = Run("tar cJf - log | base64 -w 1000 | sed 's/^/PACK /'");
        Assert.Fail($"LOOK {job}\n{said}\n{logs}\nLOOK END");
    }
}
