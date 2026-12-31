using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Xunit;

namespace Hearth.Core.Tests.Sim;

/// <summary>The records of crime and justice (core/Sim/Crime) and the calls the police side goes by: docs/swarm/crime-contract.md.</summary>
public class CrimeRecordsTests
{
    const string TOWN = Crime.TOWN, DOER = CrimeSample.DOER, VICTIM = CrimeSample.VICTIM;
    static string Text(World world) => SaveFormat.SaveWorld(world, "x");
    static World Again(World world) => SaveFormat.LoadWorld(Text(world));
    static string Ground(Case item) => $"{item.Place}/ground";

    static void Days(World world, double days)
    {
        world.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(world) + days * 1440;
        while (Life.Now(world) < end) SimLoop.Simulate(world, 4);
    }

    /// <summary>Everything there is to find, found and read.</summary>
    static void Solve(World world, Case item)
    {
        foreach (var spot in Detecting.Spots(world, item.Id)) Detecting.Search(world, item.Id, spot.Id, TOWN, 120, 1);
        foreach (var clue in Crime.File(world, item.Id)!.Clues) Detecting.ReadInLab(world, clue.Id, TOWN);
        foreach (var who in new[] { CrimeSample.NEIGHBOUR, CrimeSample.HEARER })
            foreach (var topic in new[] { "saw", "heard" }) Detecting.Ask(world, item.Id, who, TOWN, topic, "calm", 1);
        Detecting.Ask(world, item.Id, DOER, TOWN, "where", "calm", 1);
        Assert.Null(Detecting.Name(world, item.Id, DOER, TOWN));
    }

    // ---- the setting

    [Fact]
    public void ALaneWithoutCrimeCarriesNothingOfItAndOldSavesAreTheirs()
    {
        var world = CrimeSample.Lane();
        Assert.Null(world.Life!.Crime);
        Assert.Equal("mine", Crime.DarkOf(world));
        Assert.False(Crime.Petty(world));
        Assert.DoesNotContain("\"crime\"", Text(world));
        Assert.Equal("mine", Crime.DarkOf(Again(world)));
        // Looking changes nothing.
        Assert.Empty(Crime.Files(world));
        Assert.Empty(Crime.EventsSince(world, 0));
        Assert.Null(world.Life.Crime);
    }

    [Fact]
    public void ANewGameBeginsAsTheOneConstantSays()
    {
        var world = Again(NewGames.Begin(7, null));
        Assert.Equal(Crime.NEW_GAMES, Crime.DarkOf(world));
        Assert.Equal(Crime.NEW_GAMES == "everyone", Crime.Petty(world));
        world = Again(CrimeSample.NewGame(7));
        Assert.Equal("everyone", Crime.DarkOf(world));
        Assert.True(Crime.Petty(world));
        Assert.False(Crime.SetDark(world, "always"));
    }

    [Fact]
    public void TurnedOffWithACaseOpenNothingOfItIsLeft()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Solve(world, item);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        var small = Crime.Happened(world, "theft", "ellison-stall", 101, 5, 0, null, "ren");
        Assert.True(Crime.SetDark(world, "off"));
        var state = world.Life!.Crime!;
        Assert.Equal("off", Crime.DarkOf(Again(world)));
        Assert.Same(small, Assert.Single(state.Cases));
        Assert.Empty(state.Clues);
        Assert.Empty(state.Custody);
        Assert.Empty(state.Events);
        Assert.False(Law.Kept(world, DOER));
    }

    // ---- saving

    [Fact]
    public void ACaseInHandIsTheSameAfterSaving()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Solve(world, item);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        var text = Text(world);
        var back = SaveFormat.LoadWorld(text);
        Assert.Null(Soak.Difference(text, Text(back)));
        Assert.True(Law.Kept(back, DOER));
        Assert.Equal(JsonSerializer.Serialize(Crime.File(world, item.Id)), JsonSerializer.Serialize(Crime.File(back, item.Id)));
        Days(world, 1.2);
        Days(back, 1.2);
        Assert.Equal(world.Life!.Crime!.Custody[0].State, back.Life!.Crime!.Custody[0].State);
    }

    [Fact]
    public void ADamagedCaseIsDroppedOrPutRight()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Solve(world, item);
        Law.Arrest(world, item.Id, DOER, TOWN);
        var raw = Text(world);
        // Every field of every part, turned into each wrong thing.
        var places = new List<string[]>();
        void Walk(JsonNode? node, string[] path)
        {
            if (path.Length > 0) places.Add(path);
            if (node is JsonObject o) foreach (var (key, value) in o) Walk(value, path.Append(key).ToArray());
            if (node is JsonArray { Count: > 0 } a) Walk(a[0], path.Append("0").ToArray());
        }
        Walk(JsonNode.Parse(raw)!["world"]!["life"]!["crime"], Array.Empty<string>());
        Assert.True(places.Count > 80);
        foreach (var path in places)
            foreach (var with in new Func<JsonNode?>[] { () => null, () => JsonValue.Create(-7), () => JsonValue.Create("nonsense"), () => new JsonArray(), () => new JsonObject() })
            {
                var root = JsonNode.Parse(raw)!;
                var at = root["world"]!["life"]!["crime"]!;
                foreach (var step in path[..^1]) at = at is JsonArray l ? l[int.Parse(step)]! : at[step]!;
                if (at is JsonArray list) list[int.Parse(path[^1])] = with(); else at[path[^1]] = with();
                var back = SaveFormat.LoadWorld(root.ToJsonString());
                Crime.Tick(back);
                foreach (var file in Crime.Files(back)) foreach (var spot in Detecting.Spots(back, file.Id)) Detecting.Search(back, file.Id, spot.Id, TOWN, 60, 1);
                var once = Text(back);
                Assert.Null(Soak.Difference(once, Text(SaveFormat.LoadWorld(once))));
            }
    }

    // ---- finding out

    [Fact]
    public void ACaseIsNobodysUntilThePoliceAreTold()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world, report: false);
        Assert.Null(Crime.File(world, item.Id));
        Assert.Empty(Detecting.Spots(world, item.Id));
        Assert.NotNull(Detecting.Search(world, item.Id, Ground(item), TOWN, 60, 1).Refused);
        Assert.False(Crime.Lead(world, item.Id, TOWN));
        Assert.True(Crime.Report(world, item.Id, "nia"));
        Assert.False(Crime.Report(world, item.Id, "nia"));
        Assert.Equal("open", Crime.File(world, item.Id)!.State);
        // Not for his own household or a stranger to run, but for anyone else grown.
        Assert.NotNull(Crime.MayLead(world, item.Id, VICTIM));
        Assert.True(Crime.Lead(world, item.Id, "soren"));
    }

    [Fact]
    public void TheFileNeverSaysWhoDidIt()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        string File() => JsonSerializer.Serialize(Crime.File(world, item.Id)) + JsonSerializer.Serialize(Detecting.Spots(world, item.Id)) + JsonSerializer.Serialize(Crime.EventsSince(world, 0));
        Assert.DoesNotContain("aren", File());
        // The cloth is found, and says nothing of whose it is until the lab has read it.
        var found = Assert.Single(Detecting.Search(world, item.Id, Ground(item), TOWN, 60, 1).Found);
        Assert.True(found.NeedsLab);
        Assert.Null(found.Points);
        Assert.DoesNotContain("aren", File());
        Assert.Equal(DOER, Detecting.ReadInLab(world, found.Id, TOWN)!.Points);
        Assert.Contains("aren", File());
    }

    [Fact]
    public void TheSpotsAreTheSameWithSomethingThereOrNot()
    {
        var bare = CrimeSample.Lane();
        var home = CrimeSample.P(bare, VICTIM).HomeChunkId;
        var nothing = Crime.Happened(bare, "attempt", home, 26, -17, 0, VICTIM, DOER);
        Crime.Report(bare, nothing.Id, "nia");
        var full = CrimeSample.Lane();
        var item = CrimeSample.Stage(full);
        var spots = Detecting.Spots(full, item.Id);
        Assert.Equal(Detecting.Spots(bare, nothing.Id), spots);
        Assert.True(spots.Count >= 4);
        Assert.All(Detecting.Spots(bare, nothing.Id), (spot) => Assert.Empty(Detecting.Search(bare, nothing.Id, spot.Id, TOWN, 240, 1).Found));
    }

    [Fact]
    public void TimeAndSkillFindWhatIsThereAndNothingElse()
    {
        double Minutes(double skill)
        {
            var world = CrimeSample.Lane();
            var item = CrimeSample.Stage(world);
            for (var spent = 1; spent < 200; spent++) if (Detecting.Search(world, item.Id, $"{item.Place}/way", TOWN, 1, skill).Found.Count > 0) return spent;
            return double.PositiveInfinity;
        }
        var (good, poor) = (Minutes(1), Minutes(0));
        Assert.True(good > 5 && good < poor && poor < 60, $"{good} against {poor}");
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        var before = world.Life!.Crime!.Clues.Count;
        Solve(world, item);
        Assert.Equal(before, world.Life.Crime.Clues.Count);
        Assert.All(Crime.File(world, item.Id)!.Clues, (clue) => Assert.Equal("test", Crime.ClueOf(world, clue.Id)!.Source));
        // Nobody walks into a house without a reason; with enough against her they may into hers.
        Assert.Null(Detecting.MaySearch(world, item.Id, "willow-house"));
        Assert.NotNull(Detecting.MaySearch(world, item.Id, "ash-house"));
        Assert.Null(Detecting.MaySearch(world, item.Id, "cinder-green"));
    }

    [Fact]
    public void ATraceThatFadesIsGone()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        world.Clock.Day += 3;
        Crime.Tick(world);
        Assert.Empty(Detecting.Search(world, item.Id, $"{item.Place}/way", TOWN, 240, 1).Found);
        Assert.Single(Detecting.Search(world, item.Id, Ground(item), TOWN, 240, 1).Found);
    }

    [Fact]
    public void AWitnessSaysWhatTheySawAndCoversForWhoTheyLove()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Assert.Empty(Detecting.Ask(world, item.Id, CrimeSample.BYSTANDER, TOWN, "saw", "calm", 1).Statement!.Clues);
        Assert.Single(Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 0.6).Statement!.Clues);
        Assert.NotNull(Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1).Refused);

        var fond = CrimeSample.Lane();
        var same = CrimeSample.Stage(fond);
        var row = SocialModel.Feelings(fond, CrimeSample.NEIGHBOUR, DOER);
        (row.Friendship, row.Closeness, row.Resentment) = (100, 100, 0);
        var said = Detecting.Ask(fond, same.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "firm", 0.5).Statement!;
        Assert.Empty(said.Clues);
        Assert.True(said.Uneasy);
        Assert.Empty(Crime.File(fond, same.Id)!.Clues);
    }

    [Fact]
    public void AFalseAlibiShowsAgainstWhatWasSeen()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        var where = Detecting.Ask(world, item.Id, DOER, TOWN, "where", "calm", 0).Statement!;
        Assert.Equal("willow-house", where.Claims);
        Assert.Empty(Detecting.Clashes(world, item.Id));
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Assert.Equal(where.Id, Assert.Single(Detecting.Clashes(world, item.Id)).StatementId);
        // Naming the same place is no alibi yet: it takes somebody to say that they were together.
        Assert.Equal("cinder-green", Detecting.Ask(world, item.Id, CrimeSample.BYSTANDER, TOWN, "where", "calm", 0).Statement!.Claims);
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "where", "calm", 0);
        Assert.False(Law.Weigh(world, item.Id, CrimeSample.BYSTANDER).Vouched);
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "about", "calm", 0, CrimeSample.BYSTANDER);
        Assert.True(Law.Weigh(world, item.Id, CrimeSample.BYSTANDER).Vouched);
        Assert.False(Law.Weigh(world, item.Id, DOER).Vouched);
    }

    /// <summary>She says she was at home. Somebody who was there says no; somebody who loves her may say yes.</summary>
    [Fact]
    public void WhoWasThereSaysWhetherTheyWereToo()
    {
        var (no, quiet, yes) = (0, 0, 0);
        for (var seed = 1; seed <= 24; seed++)
        {
            var world = CrimeSample.Lane(seed);
            var item = CrimeSample.Stage(world);
            item.Stays.RemoveAll((stay) => stay.Who == "ren");
            item.Stays.Add(new Stay { Who = "ren", Place = "willow-house", From = item.At - 60, Until = item.At + 60 });
            Detecting.Ask(world, item.Id, DOER, TOWN, "where", "calm", 0);
            var row = SocialModel.Feelings(world, "ren", DOER);
            var loves = seed % 2 == 0;
            (row.Friendship, row.Closeness, row.Resentment) = loves ? (100, 100, 0) : (20, 10, 10);
            var said = Detecting.Ask(world, item.Id, "ren", TOWN, "about", "calm", 0.5, DOER).Statement!;
            var truth = item.Statements[^1];
            if (!loves) { no++; Assert.Equal(DOER, truth.Denies); Assert.Contains("was not", said.Text); Assert.NotEmpty(Detecting.Clashes(world, item.Id)); }
            else if (truth.Backs == DOER) { yes++; Assert.True(truth.False); Assert.True(Law.Weigh(world, item.Id, DOER).Vouched); }
            else { quiet++; Assert.True(truth.Kept); Assert.Null(truth.Denies); }
        }
        Assert.True(no == 12 && quiet > 0 && yes > 0, $"{no} {quiet} {yes}");
    }

    // ---- the law

    [Fact]
    public void AnArrestTakesEnoughAndTheHearingSendsHerToJailAndOutAgain()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Assert.Null(Detecting.Name(world, item.Id, DOER, TOWN));
        Assert.Equal(0, Law.Weigh(world, item.Id, DOER).Total);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Refused);
        Solve(world, item);
        Assert.True(Law.Weigh(world, item.Id, DOER).Total >= Law.PROVED);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        Assert.True(Law.Kept(world, DOER));
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.True(item.Hearing!.Guilty);
        Assert.Equal(("solved", "jail"), (item.State, Law.CustodyOf(world, DOER)!.State));
        world.Clock.Day += Law.DaysFor("attempt");
        Crime.Tick(world);
        Assert.Equal("parole", Law.CustodyOf(world, DOER)!.State);
        Assert.False(Law.Kept(world, DOER));
        world.Clock.Day += Law.PAROLE_DAYS;
        Crime.Tick(world);
        Assert.Null(Law.CustodyOf(world, DOER));
        Assert.Equal(new[] { "arrested", "hearing", "jailed", "paroled", "free" }, Crime.EventsSince(world, 0).Select((row) => row.Kind).Where((kind) => kind is "arrested" or "hearing" or "jailed" or "paroled" or "free"));
    }

    [Fact]
    public void AWrongArrestIsPossibleAndCanBePutRight()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        // Things that truly happened and point the wrong way: Ren had quarrelled with him, and had been there earlier.
        foreach (var (kind, shows, strength, text) in new[] { ("quarrel", "motive", 0.9, "Ren had words with Hugo"), ("print", "chance", 0.9, "A hand print on the gate"), ("thing", "means", 0.5, "Ren's glove") })
            Crime.Leave(world, new Clue { CaseId = item.Id, Kind = kind, Shows = shows, Strength = strength, Text = text, Place = item.Place, Spot = Ground(item), Points = "ren", Maker = "ren", Source = "test" });
        Detecting.Search(world, item.Id, Ground(item), TOWN, 240, 1);
        Detecting.Name(world, item.Id, "ren", TOWN);
        var custody = Law.Arrest(world, item.Id, "ren", TOWN).Custody!;
        world.Clock.Day += 2;
        Crime.Tick(world);
        Assert.Equal("jail", custody.State);
        Assert.True(Law.Release(world, custody.Id, TOWN, true));
        Assert.False(Law.Kept(world, "ren"));
        Assert.Equal(("open", true, "cleared"), (item.State, item.PutRight, item.Suspects.Single((row) => row.Who == "ren").State));
        Solve(world, item);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
    }

    [Fact]
    public void ANameComesOffTheBoardForAReasonOnly()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        foreach (var who in new[] { DOER, CrimeSample.BYSTANDER }) Detecting.Name(world, item.Id, who, TOWN);
        Assert.Contains("has not said", Detecting.Clear(world, item.Id, CrimeSample.BYSTANDER, TOWN));
        Detecting.Ask(world, item.Id, CrimeSample.BYSTANDER, TOWN, "where", "calm", 0);
        Assert.Contains("borne out", Detecting.Clear(world, item.Id, CrimeSample.BYSTANDER, TOWN));
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "where", "calm", 0);
        Assert.Contains("borne out", Detecting.Clear(world, item.Id, CrimeSample.BYSTANDER, TOWN));
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "about", "calm", 0, CrimeSample.BYSTANDER);
        Assert.Null(Detecting.Clear(world, item.Id, CrimeSample.BYSTANDER, TOWN));
        Assert.Equal("cleared", item.Suspects.Single((row) => row.Who == CrimeSample.BYSTANDER).State);
        // Her own word stands against what was seen.
        Detecting.Ask(world, item.Id, DOER, TOWN, "where", "calm", 0);
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Assert.Contains("does not hold", Detecting.Clear(world, item.Id, DOER, TOWN));
    }

    [Fact]
    public void TheFileSaysWhatAHearingWouldMissAndStaysOpenAfterAnAcquittal()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Detecting.Name(world, item.Id, DOER, TOWN);
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Detecting.Ask(world, item.Id, CrimeSample.HEARER, TOWN, "heard", "calm", 1);
        var weight = Crime.File(world, item.Id)!.Suspects.Single().Weight;
        Assert.True(weight.MayArrest && !weight.Holds);
        Assert.Contains(weight.Lacks, (line) => line.Contains("how it was done", StringComparison.Ordinal));
        Assert.Contains(weight.Lacks, (line) => line.Contains("where they were", StringComparison.Ordinal));
        var first = Law.Arrest(world, item.Id, DOER, TOWN).Custody!;
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.Equal(("acquitted", "open", "named"), (first.Ended, item.State, item.Suspects.Single().State));
        // The same again is no charge. More is found, and it can be tried again.
        Assert.Contains("heard all that", Law.Arrest(world, item.Id, DOER, TOWN).Refused);
        var cloth = Assert.Single(Detecting.Search(world, item.Id, Ground(item), TOWN, 60, 1).Found);
        Assert.Contains(Law.Weigh(world, item.Id, DOER).Lacks, (line) => line.Contains("lab", StringComparison.Ordinal));
        Detecting.ReadInLab(world, cloth.Id, TOWN);
        weight = Law.Weigh(world, item.Id, DOER);
        Assert.True(weight.Holds);
        Assert.Empty(weight.Lacks);
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        world.Clock.Day += 1;
        Crime.Tick(world);
        Assert.Equal("solved", item.State);
    }

    /// <summary>An arrest is a suspicion, and takes a name in the file; the hearing is the proof. The same for everybody who may arrest.</summary>
    [Fact]
    public void AnArrestTakesANameAndAVerdictTakesProof()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        // Two descriptions that fit her, and what she says does not hold: a good deal, and still nobody has named her.
        foreach (var text in new[] { "Somebody small", "Somebody slight" })
            Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Shows = "chance", Strength = 0.6, Text = text, Fits = new() { DOER, "tess" }, Holder = CrimeSample.BYSTANDER, Source = "test", Place = item.Place });
        Detecting.Ask(world, item.Id, CrimeSample.BYSTANDER, TOWN, "saw", "calm", 1);
        Detecting.Name(world, item.Id, DOER, TOWN);
        var weight = Law.Weigh(world, item.Id, DOER);
        Assert.True(weight.Total >= Law.ARREST && !weight.Named && !weight.MayArrest);
        Assert.Contains("by name", Law.Arrest(world, item.Id, DOER, TOWN).Refused);
        // One witness who does is enough to take her in, and not enough to keep her.
        Detecting.Ask(world, item.Id, CrimeSample.NEIGHBOUR, TOWN, "saw", "calm", 1);
        Assert.InRange(Law.Weigh(world, item.Id, DOER).Total, Law.ARREST, Law.PROVED - 1);
        // (Two people whom the descriptions fit: neither is ahead of the other, until one of them is out of it.)
        Assert.Equal("Somebody else is as likely", Law.Arrest(world, item.Id, DOER, TOWN).Refused);
        item.Suspects.Add(new Suspect { Who = "tess", State = "cleared", Cleared = 100 });
        Assert.NotNull(Law.Arrest(world, item.Id, DOER, TOWN).Custody);
        world.Clock.Day += 1;
        world.Clock.Minute = 11 * 60;
        Crime.Tick(world);
        Assert.False(item.Hearing!.Guilty);
        Assert.Equal("open", item.State);
        Assert.Equal(item.Hearing.Proof, item.Suspects.Single((row) => row.Who == DOER).Acquitted);
        Assert.Equal(item.Suspects.Single((row) => row.Who == DOER).Acquitted, SaveFormat.LoadWorld(Text(world)).Life!.Crime!.Cases[0].Suspects[0].Acquitted);
    }

    [Fact]
    public void ACaseGoesColdAndCanBeTakenUpAgain()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        world.Clock.Day += Crime.COLD_AFTER;
        Crime.Tick(world);
        Assert.Equal("cold", item.State);
        Assert.NotNull(Detecting.Search(world, item.Id, Ground(item), TOWN, 60, 1).Refused);
        Assert.True(Crime.Reopen(world, item.Id, "soren"));
        Assert.Single(Detecting.Search(world, item.Id, Ground(item), "soren", 60, 1).Found);
    }

    // ---- the hard lines

    [Fact]
    public void NobodyYoungHasAPartInIt()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        var child = CrimeSample.P(world, "ren");
        (child.AgeYears, child.Life!.Stage) = (15, "teen");
        foreach (var kind in Crime.KINDS.Where(Crime.IsDark))
        {
            Assert.Throws<ArgumentException>(() => Crime.Happened(world, kind, "cinder-green", 25, 10, 0, "ren", DOER));
            Assert.Throws<ArgumentException>(() => Crime.Happened(world, kind, "cinder-green", 25, 10, 0, VICTIM, "ren"));
        }
        Assert.Throws<ArgumentException>(() => Crime.Leave(world, new Clue { CaseId = item.Id, Kind = "seen", Holder = "ren", Text = "x", Source = "test" }));
        foreach (var topic in Detecting.TOPICS) Assert.NotNull(Detecting.Ask(world, item.Id, "ren", TOWN, topic, "calm", 1, DOER).Refused);
        Assert.NotNull(Detecting.Name(world, item.Id, "ren", TOWN));
        Assert.False(Crime.Officer(world, "ren"));
    }

    [Fact]
    public void NoChildIsLeftAloneByAnArrest()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Solve(world, item);
        // A child in her house, and every other grown-up gone.
        var child = CrimeSample.P(world, "ren");
        Life.Relocate(world, child, CrimeSample.P(world, DOER).HouseholdId);
        (child.AgeYears, child.Life!.Stage) = (9, "child");
        Assert.Null(Law.MayArrest(world, item.Id, DOER, TOWN));
        foreach (var other in world.Agents.Where((agent) => agent.Id != DOER)) (other.AgeYears, other.Life!.Stage) = (15, "teen");
        Assert.Contains("child", Law.MayArrest(world, item.Id, DOER, TOWN));
    }

    [Fact]
    public void WhoIsGoneTakesWhatTheyKnewWithThem()
    {
        var world = CrimeSample.Lane();
        var item = CrimeSample.Stage(world);
        Crime.Lead(world, item.Id, "soren");
        Passing.Die(world, CrimeSample.P(world, CrimeSample.NEIGHBOUR));
        Passing.Die(world, CrimeSample.P(world, "soren"));
        Assert.Null(item.Lead);
        Assert.Equal("faded", world.Life!.Crime!.Clues.Single((clue) => clue.Kind == "seen").State);
        var text = Text(world);
        Assert.Null(Soak.Difference(text, Text(SaveFormat.LoadWorld(text))));
    }
}
