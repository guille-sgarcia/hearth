using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// For one push: records the sim's traces on GitHub (<see cref="Snapshots"/>) and writes those that changed into the log,
/// to be read before they are committed. It fails on purpose, as only then its words are kept. Goes again with the next push.
/// </summary>
public class RecordTraces
{
    readonly ITestOutputHelper output;

    public RecordTraces(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void RecordAndSay()
    {
        var names = Directory.GetFiles(Path.GetDirectoryName(Snapshots.PathOf("x"))!, "*.json").Select(path => Path.GetFileName(path)!).OrderBy(name => name, StringComparer.Ordinal).ToList();
        var before = names.ToDictionary(name => name, Snapshots.Read);
        Environment.SetEnvironmentVariable(Snapshots.REGEN_VARIABLE, "1");
        try
        {
            var golden = new GoldenTests(output);
            foreach (var seed in new[] { 7, 42 })
            {
                foreach (var days in new[] { 1, 2 }) golden.TwoDaysMatchTheSnapshot($"golden-seed{seed}-{days}day.json");
                new LifeGoldenTests().TwoDaysWithLivesMatchTheGoldenTrace(seed);
            }
            foreach (var (seed, hours) in new[] { (7, 0), (7, 6), (42, 30), (7, 48) }) new SaveTests().AWorldTheSimMadeSavesLikeItsSnapshot(seed, hours);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Snapshots.REGEN_VARIABLE, null);
        }
        foreach (var name in names)
        {
            var now = File.ReadAllBytes(Snapshots.PathOf(name));
            if (Snapshots.Read(name) == before[name]) continue;
            using var packed = new MemoryStream();
            using (var zip = new GZipStream(packed, CompressionLevel.SmallestSize, leaveOpen: true)) zip.Write(now);
            output.WriteLine($"TRACE {name} {Convert.ToHexString(SHA256.HashData(now))}");
            foreach (var line in Convert.ToBase64String(packed.ToArray()).Chunk(4000)) output.WriteLine("DATA " + new string(line));
            output.WriteLine("END");
        }
        Assert.Fail("recorded; the traces are in the output");
    }
}
