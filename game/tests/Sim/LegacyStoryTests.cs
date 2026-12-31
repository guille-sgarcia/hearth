using System.IO;
using System.IO.Compression;
using System.Linq;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Building;
using Xunit;

namespace Hearth.Core.Tests.Sim;

// Historical writers, checked against Record, Witness, DiscoverLeak and Remember.
// A actor, T target, W witness, L listener, O owner. Each cell is [ids]/About.
// revision  kind              actor                 target     listener    witness     owner
// aa7b775c  insult            [A,T]/T               [A,T]/A    -           [W,A,T]/A   -
// aa7b775c  caught_lie        [A,T]/T               [A,T]/A    -           [W,A,T]/A   -
// aa7b775c  missed_meeting    [A,T]/T               [A,T]/A    -           [W,A,T]/A   -
// aa7b775c  betrayed_secret   [A,L]/L and [A,O]/O   -          [A,L,O]/A   [W,A,L]/A   [A,O]/A
// 932869db  all four          -                     -          -           -           -
// main's Memory has neither Kind nor About. The liar is A, the challenger T.
// A mutual miss used the same pair as a no-show. A witness had no "Saw: "
// prefix on aa7b775c. Later unversioned saves also wrote [A,L,O]/L for A.
public class LegacyStoryTests
{
    internal static World LoadUnversioned(World w) =>
        SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "fixed").Replace("\"storyRoles\":1,", ""));

    static World Fixture(string file)
    {
        using var stream = File.OpenRead(Path.Combine(Gltf.RepoRoot(), "game", "tests", "fixtures", file + ".json.gz"));
        using var reader = new StreamReader(new GZipStream(stream, CompressionMode.Decompress));
        return SaveFormat.LoadWorld(reader.ReadToEnd());
    }

    [Fact]
    public void MainHadNoDirectedStories()
    {
        var w = Fixture("roles-932869db");
        Assert.NotEmpty(w.Agents);
        Assert.DoesNotContain(w.Agents.SelectMany(a => a.Memory), m => m.Kind != null && SocialStories.ActorFirst(m.Kind));
    }

    [Fact]
    public void NextWitnessKeepsTheOriginalOwner()
    {
        var w = Fixture("roles-aa7b775c");
        var seen = w.Agents.Single(a => a.Id == "nia").Memory.Single(m => m.Kind == "betrayed_secret");
        Assert.Equal(("jonah", "tess"), SocialStories.Parties(seen)!.Value);
        Assert.True(Life.Settles(seen));
        Assert.True(Reactions.In(seen, "ren"));
        Assert.False(Reactions.In(seen, "tess"));
        foreach (var (kind, actor, target) in new[] { ("insult", "hugo", "adele"), ("caught_lie", "soren", "mira"),
            ("missed_meeting", "adele", "maren") })
        {
            var hurt = w.Agents.Single(a => a.Id == target).Memory.Single(m => m.Kind == kind);
            Assert.Equal((actor, target), SocialStories.Parties(hurt)!.Value);
            Assert.True(Life.Settles(hurt));
            Assert.DoesNotContain(w.Agents.Single(a => a.Id == actor).Memory, m => m.Kind == kind && Life.Settles(m));
        }
        var missed = w.Agents.Single(a => a.Id == "hugo").Memory.Single(m => m.Kind == "missed_meeting");
        Assert.Equal(("adele", "maren"), SocialStories.Parties(missed)!.Value);
        var saved = SaveFormat.SaveWorld(w, "fixed");
        Assert.Equal(saved, SaveFormat.SaveWorld(SaveFormat.LoadWorld(saved), "fixed"));
    }

    [Theory]
    [InlineData("ren")]
    [InlineData("nia")]
    public void AListlessReportDoesNotMakeTheHolderTheOwner(string id)
    {
        var w = ReactionTests.Calm(317);
        var person = w.Agents.Single(a => a.Id == id);
        person.Memory.Add(new Memory { Id = "unlisted", Kind = "betrayed_secret", About = "jonah",
            Text = "Jonah told Ren a secret belonging to Tess", Day = 1 });
        var loaded = LoadUnversioned(w);
        var fact = loaded.Agents.Single(a => a.Id == id).Memory.Single(m => m.Id == "unlisted");
        Assert.Null(SocialStories.Parties(fact));
        Assert.False(Life.Settles(fact));
    }

    [Fact]
    public void DeadOwnersIdSurvivesALivingNamesake()
    {
        var w = Fixture("roles-aa7b775c");
        var nia = w.Agents.Single(a => a.Id == "nia");
        var seen = nia.Memory.Single(m => m.Kind == "betrayed_secret");
        seen.Participants = new() { "nia", "jonah", "ren" };
        Passing.Die(w, w.Agents.Single(a => a.Id == "tess"));
        var loaded = LoadUnversioned(w);
        var fact = loaded.Agents.Single(a => a.Id == "nia").Memory.Single(m => m.Id == seen.Id);
        Assert.Equal(("jonah", "tess"), SocialStories.Parties(fact)!.Value);
    }

    // CriticGap5Write crowd runs, saved after ordinary reaction ticks.
    [Theory]
    [InlineData("crowd-33c468a2-5009-d7", "m381", "m382")]
    [InlineData("crowd-aa7b775c-5009-d5", "m186", "m189")]
    public void LateWitnessCannotReopenTheOwnersHurt(string file, string original, string report)
    {
        var w = Fixture(file);
        var owner = w.Agents.Single(a => a.Id == "jonah");
        var witness = w.Agents.Single(a => a.Id == "mira");
        var hurt = owner.Memory.Single(m => m.Id == original);
        var seen = witness.Memory.Single(m => m.Id == report);
        Assert.InRange(seen.Minute - hurt.Minute, 0.44, 0.46);
        Assert.NotNull(hurt.StoryId);
        Assert.Equal(hurt.StoryId, seen.StoryId);
        var before = owner.Memory.Count;
        Assert.True(SocialStories.PersonalReport(w, owner, witness, seen));
        Assert.Equal(before, owner.Memory.Count);
    }

    [Fact]
    public void AConfessionDoesNotBlameTheListener()
    {
        var w = Fixture("crowd-aa7b775c-5021-d5");
        var report = w.Agents.Single(a => a.Id == "mira").Memory.Single(m => m.Id == "m239");
        Assert.Equal("jonah", report.About);
        Assert.True(Life.Settles(report));
    }

    [Fact]
    public void NearbyDisclosuresKeepSeparateIdsAndAnAmbiguousWitnessCannotChoose()
    {
        var w = ReactionTests.Calm(317);
        void Add(string holder, string id, double minute, params string[] people) =>
            w.Agents.Single(a => a.Id == holder).Memory.Add(new Memory { Id = id, Kind = "betrayed_secret",
                Day = 1, Minute = minute, About = "jonah", Participants = new(people) });
        Add("ren", "one", 600, "jonah", "ren", "tess");
        Add("ren", "two", 601, "jonah", "ren", "tess");
        Add("nia", "seen", 602, "nia", "ren", "jonah", "tess");
        var loaded = LoadUnversioned(w);
        Memory Find(string id) => loaded.Agents.SelectMany(a => a.Memory).Single(m => m.Id == id);
        Assert.Equal("one", Find("one").StoryId);
        Assert.Equal("two", Find("two").StoryId);
        Assert.Null(SocialStories.Parties(Find("seen")));
    }
}
