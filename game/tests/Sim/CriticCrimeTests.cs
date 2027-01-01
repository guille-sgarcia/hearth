using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hearth.Core.Building;
using Hearth.Core.Menu;
using Hearth.Core.Sim;
using Layout = Hearth.Core.Sim.Layout;
using Xunit;
using Xunit.Abstractions;

namespace Hearth.Core.Tests.Sim;

/// <summary>
/// Independent critic suite for swarm/crime @ 257d0733.
/// Covers: (1) Rules broken, (2) Broken lives, (3) Saves & conservation,
/// (4) Sealed trial (360 fresh seeds) & small cases, (5) Playthrough text dumps,
/// (6) Scenes & station geometry, (7) Unstaged ordinary games (28d, 112d, player-wants).
/// </summary>
[Collection("Walk field")]
public class CriticCrimeTests : IDisposable
{
    readonly ITestOutputHelper output;
    public CriticCrimeTests(ITestOutputHelper output) => this.output = output;
    public void Dispose() { BuildLife.ResetPublished(); Occupy.SetWalkField(null); }

    static Agent P(World w, string id) => w.Agents.First(a => a.Id == id);
    static CrimeState S(World w) => Crime.StateOf(w);

    static void MakeDetective(World w, Agent officer, bool asPlayer = false)
    {
        w.Town!.Costs = true;
        PoliceDay.Register(w);
        if (asPlayer) CrimePathTests.MakePlayer(w, officer.Id);
        Careers.TakeOn(w, officer, Careers.Police);
        while (Life.JobStep(w, officer.Id) < 3 && Life.Promote(w, officer, false)) { }
        Skills.Practice(officer, "logic", 90);
        Skills.Practice(officer, "charisma", 60);
    }

    static void AdvanceMinutes(World w, double minutes, double step = 0.5)
    {
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        var end = Life.Now(w) + minutes;
        while (Life.Now(w) < end) SimLoop.Simulate(w, step);
    }

    // =========================================================================
    // 1. RULES BROKEN
    // =========================================================================

    [Fact]
    public void Rule_OnlyCarerCreatedDuringMomentCannotBeKilled()
    {
        var (w, plan) = CrimeDeedTests.Eve(way: "candlestick");
        var target = P(w, CrimePathTests.TARGET);
        // Advance until plan enters "moment"
        CrimePathTests.Play(w, 1, () => plan.State == "moment", step: 0.25);
        Assert.Equal("moment", plan.State);
        // Target becomes the ONLY carer of an infant right during the 2-minute moment
        var family = Family.StateOf(w);
        family.Infants.Add(new Infant { Id = "baby-moment", Name = "Tiny Test", HouseholdId = target.HouseholdId, Years = 0.5 });
        // Remove any other grown-up from target's household
        foreach (var other in w.Agents.Where(a => a.HouseholdId == target.HouseholdId && a.Id != target.Id).ToList())
            Life.Relocate(w, other, w.Households.First(h => h.Id != target.HouseholdId).Id);
        Assert.True(Plots.OnlyCarer(w, target), "Precondition: target is now an only carer");

        // Now let the moment finish
        AdvanceMinutes(w, 10, 0.25);

        bool targetAlive = w.Agents.Any(a => a.Id == target.Id);
        bool orphanLeft = Family.InfantsAt(w, target.HouseholdId).Any() && Family.GrownAt(w, target.HouseholdId).Count == 0;
        output.WriteLine($"DIAG OnlyCarerDuringMoment: plan.State={plan.State} plan.End={plan.End} targetAlive={targetAlive} orphanLeft={orphanLeft}");
        Assert.True(plan.End != "killing" && plan.End != "attempt",
            $"Only carer was attacked/killed during moment: plan.End={plan.End}, targetAlive={targetAlive}");
    }

    [Fact]
    public void Rule_ChildAddedToHouseAfterWayHomeChosen_NoHomeDeed()
    {
        var w = CrimePathTests.Bad();
        var plan = CrimePathTests.Begin(w);
        var target = P(w, CrimePathTests.TARGET);
        // Move target's household to have a second adult so target is NOT only carer, just a house with a child
        var secondAdult = w.Agents.First(a => Grown.Is(a) && a.Id != CrimePathTests.DOER && a.Id != target.Id && a.HouseholdId != target.HouseholdId);
        Life.Relocate(w, secondAdult, target.HouseholdId);

        // Choose "home" way before any child lives there
        plan.Way = "candlestick";
        plan.Place = "home";
        plan.Hour = 19 * 60 + 30;
        foreach (var s in plan.Steps) s.State = "done";
        plan.State = "ready";
        plan.Next = 0;

        // Now a child joins target's household (adoption / move-in) and is currently outside the house
        var child = w.Agents.FirstOrDefault(a => !Grown.Is(a));
        if (child == null)
        {
            child = Lodging.NewPerson(w, Households.HouseholdById(w, target.HouseholdId)!, "kid-1", "Pip Test", target.Look!, 9, new Traits());
            Life.EnsureAgent(w, child);
        }
        else Life.Relocate(w, child, target.HouseholdId);
        // Put child outside on the Green, secondAdult outside, target and doer inside target's house at 19:35
        child.X = 25; child.Z = 8; child.Story = 0;
        secondAdult.X = 25; secondAdult.Z = 8; secondAdult.Story = 0;
        var home = Layout.StructureById(target.HomeChunkId)!;
        double cx = (home.MinX + home.MaxX) / 2, cz = (home.MinZ + home.MaxZ) / 2;
        var doer = P(w, CrimePathTests.DOER);
        target.X = cx; target.Z = cz; target.Story = 0;
        doer.X = cx + 0.5; doer.Z = cz; doer.Story = 0;
        w.Clock.Minute = 19 * 60 + 35;

        AdvanceMinutes(w, 15, 0.25);
        output.WriteLine($"DIAG ChildInHouseAfterWayChosen: plan.State={plan.State} plan.End={plan.End} place={plan.Place}");
        Assert.NotEqual("killing", plan.End);
        Assert.NotEqual("attempt", plan.End);
    }

    [Fact]
    public void Rule_DarkChangedFromEveryoneToMineMidResidentPlan()
    {
        var w = CrimePathTests.Bad("everyone");
        var plan = CrimePathTests.Begin(w);
        plan.Way = "candlestick";
        plan.Place = "home";
        plan.Hour = 19 * 60 + 30;
        foreach (var s in plan.Steps) s.State = "done";
        plan.State = "ready";
        plan.Next = 0;

        // Player switches Dark stories to "Only if I start it" ("mine")
        Assert.True(Crime.SetDark(w, "mine"));
        Assert.Equal("mine", Crime.DarkOf(w));

        // Position doer and target alone at target's home at 19:35
        var doer = P(w, CrimePathTests.DOER);
        var target = P(w, CrimePathTests.TARGET);
        Assert.NotEqual("player", doer.Role);
        var home = Layout.StructureById(target.HomeChunkId)!;
        double cx = (home.MinX + home.MaxX) / 2, cz = (home.MinZ + home.MaxZ) / 2;
        foreach (var a in w.Agents.Where(a => a.Id != doer.Id && a.Id != target.Id && Trail.PlaceOf(a) == target.HomeChunkId))
        { a.X = 25; a.Z = 8; }
        target.X = cx; target.Z = cz; target.Story = 0;
        doer.X = cx + 0.5; doer.Z = cz; doer.Story = 0;
        w.Clock.Minute = 19 * 60 + 35;

        AdvanceMinutes(w, 15, 0.25);
        output.WriteLine($"DIAG DarkEveryoneToMine: plan.State={plan.State} plan.End={plan.End} cases={S(w).Cases.Count}");
        Assert.True(plan.End is not ("killing" or "attempt"),
            $"Resident plan still executed ({plan.End}) after setting changed to 'mine' (Only if I start it)");
    }

    [Fact]
    public void Rule_DarkTurnedOffMidEveryStageCleansEverything()
    {
        // Stage: charged + jailed + body + plan + police order + repute
        var (w, plan) = CrimeDeedTests.Going("killing", "candlestick");
        var item = Crime.CaseOf(w, plan.CaseId)!;
        // Find body & charge doer
        if (S(w).Bodies.Count > 0) Aftermath.Alarm(w, item, P(w, "mira"), Life.Now(w));
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, CrimePathTests.DOER, Crime.TOWN);
        var arr = Law.Arrest(w, item.Id, CrimePathTests.DOER, Crime.TOWN);
        Assert.Null(arr.Refused);
        // Also start a detective PoliceOrder on a second open case or same case
        var officer = P(w, "mira");
        MakeDetective(w, officer);
        w.Clock.Minute = 500;
        Shift.BeginShift(officer, Station.Id, w);
        var err = Investigation.Start(w, officer, item.Id, "search", Detecting.Spots(w, item.Id)[0].Id);
        output.WriteLine($"DIAG Pre-Off: cases={S(w).Cases.Count} custody={S(w).Custody.Count} order={officer.Action?.PoliceOrder?.Task} err={err}");

        Assert.True(Crime.SetDark(w, "off"));
        Assert.Equal("off", Crime.DarkOf(w));
        Assert.Empty(S(w).Cases.Where(c => Crime.IsDark(c.Kind)));
        Assert.Empty(S(w).Clues);
        Assert.Empty(S(w).Custody);
        Assert.Empty(S(w).Plans);
        Assert.Empty(S(w).Grudges);
        Assert.Empty(S(w).Signs);
        Assert.Empty(S(w).Bodies);
        Assert.Empty(Crime.Scenes(w));
        Assert.Null(officer.Action?.PoliceOrder);
        Assert.False(Law.Kept(w, CrimePathTests.DOER));
        Assert.DoesNotContain(Repute.Of(w, CrimePathTests.DOER), r => r.Id == "jailed");
        // Verify no dark memories or moodlets remain
        foreach (var a in w.Agents)
        {
            Assert.DoesNotContain(a.Memory, m => (m.Kind ?? "").StartsWith("dark_"));
            Assert.DoesNotContain(a.Life?.Moodlets ?? new(), m => m.Id.StartsWith("dark:"));
        }
        // Simulate 3 days with Dark=off and verify zero dark events/grudges/plans
        AdvanceMinutes(w, 3 * 1440, 1);
        Assert.Empty(S(w).Plans);
        Assert.Empty(S(w).Grudges);
        Assert.Empty(S(w).Cases.Where(c => Crime.IsDark(c.Kind)));
    }

    [Fact]
    public void Rule_PlotCardsDoWayNullWhenAlreadyDoneDoesNotThrow()
    {
        var w = CrimePathTests.Bad();
        CrimePathTests.MakePlayer(w, CrimePathTests.DOER);
        var me = P(w, CrimePathTests.DOER);
        var plan = CrimePathTests.Begin(w);
        plan.Steps.First(s => s.Id == "way").State = "done";
        // Passing way=null when step "way" is already done
        var ex = Record.Exception(() => PlotCards.Do(w, me, "way", null));
        output.WriteLine($"DIAG PlotCardsDoWayNull: ex={ex?.GetType().Name}: {ex?.Message}");
        Assert.Null(ex);
    }

    // =========================================================================
    // 2. BROKEN LIVES
    // =========================================================================

    [Fact]
    public void Life_JailedPersonDoesNotGetPaidByRunningShifts()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var doer = P(w, CrimeSample.DOER);
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        // Enable ShiftRun for doer (must have a job)
        var job = Careers.JobOf(w, doer.Id);
        if (job == null) { Careers.TakeOn(w, doer, "harbor"); job = Careers.JobOf(w, doer.Id); }
        Assert.NotNull(job);
        Jobs.SetShiftRun(w, doer.Id, true);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        Assert.True(Law.Kept(w, doer.Id));

        double purseBefore = Life.PurseOf(w, doer);
        // Set clock to middle of workday and tick 3 hours
        w.Clock.Minute = 9 * 60;
        Jobs.SettleRunningShifts(w, 180);
        double purseAfter = Life.PurseOf(w, doer);
        output.WriteLine($"DIAG JailedRunningShift: purseBefore={purseBefore} purseAfter={purseAfter} delta={purseAfter - purseBefore}");
        Assert.Equal(purseBefore, purseAfter);
    }

    [Fact]
    public void Life_JailedPersonCannotBeHiredOrRetireInJail()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var doer = P(w, CrimeSample.DOER);
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        // Convict into 20-day jail sentence
        w.Clock.Day += 1; w.Clock.Minute = 10 * 60 + 5;
        Crime.Tick(w);
        Assert.Equal("jail", Law.CustodyOf(w, doer.Id)?.State);

        // Simulate 14 days in jail and check if doer ever gets hired while still in jail
        bool hiredInJail = false;
        string? hiredCareer = null;
        int lostDay = -1;
        for (int d = 0; d < 14; d++)
        {
            AdvanceMinutes(w, 1440, 2);
            if (!Law.Kept(w, doer.Id)) break;
            var curJob = Careers.JobOf(w, doer.Id);
            if (curJob == null && lostDay < 0) lostDay = d;
            if (lostDay >= 0 && curJob != null) { hiredInJail = true; hiredCareer = curJob.CareerId; break; }
        }
        output.WriteLine($"DIAG JailedHired: lostDay={lostDay} hiredInJail={hiredInJail} hiredCareer={hiredCareer}");
        Assert.False(hiredInJail, $"Jailed prisoner was hired into '{hiredCareer}' while still in jail!");
    }

    [Fact]
    public void Life_JailedPersonCannotHostOrBeInvitedToGatheringsOrFunerals()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var doer = P(w, CrimeSample.DOER);
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        Assert.True(Law.Kept(w, doer.Id));

        // 1. Can a jailed person host a gathering?
        var hosted = Happenings.HostGathering(w, doer.Id, "party", "Prison Party");
        // 2. Does FriendsOf invite a jailed person to another's gathering?
        var other = w.Agents.First(a => a.Id != doer.Id && Grown.Is(a) && a.HouseholdId != doer.HouseholdId);
        SocialModel.Nudge(w, other.Id, doer.Id, ("friendship", 80));
        SocialModel.Nudge(w, doer.Id, other.Id, ("friendship", 80));
        var party = Happenings.HostGathering(w, other.Id, "party", "Neighbour Party");
        bool invitedToParty = party?.Invited?.Contains(doer.Id) == true;
        // 3. Funeral host/guest: Passing.Mourn with jailed person as closest
        var close = new List<(Agent Who, double How, string Relation)> { (doer, 95, "partner"), (other, 50, "") };
        Passing.Mourn(w, "dead-test", "Dead Test", other.HouseholdId, 40, close, true);
        var farewell = w.Town!.Events.LastOrDefault(e => e.Kind == "farewell");
        bool jailedHostedFuneral = farewell?.HostId == doer.Id;
        bool jailedInvitedFuneral = farewell?.Invited?.Contains(doer.Id) == true;

        output.WriteLine($"DIAG JailedSocial: hosted={hosted != null} invitedToParty={invitedToParty} jailedHostedFuneral={jailedHostedFuneral} jailedInvitedFuneral={jailedInvitedFuneral}");
        Assert.Null(hosted);
        Assert.False(invitedToParty, "Jailed person was invited to a house party");
        Assert.False(jailedHostedFuneral, "Jailed person was selected to host a funeral");
        Assert.False(jailedInvitedFuneral, "Jailed person was invited to a funeral");
    }

    [Fact]
    public void Life_JailedPersonCannotMoveOutToEmptyHouse()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var doer = P(w, CrimeSample.DOER);
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        w.Clock.Day += 1; w.Clock.Minute = 10 * 60 + 5;
        Crime.Tick(w);
        Assert.Equal("jail", Law.CustodyOf(w, doer.Id)?.State);

        // Ensure doer lives with a parent in a 2+ person household and an empty house exists
        var parent = w.Agents.First(a => a.Id != doer.Id && Grown.Is(a) && a.Role != "player");
        Life.Relocate(w, parent, doer.HouseholdId);
        Family.Ensure(w);
        Family.PersonOf(w, doer.Id)!.Parents = new() { parent.Id };
        // Empty one house if none empty
        var emptyHouses = Lodging.EmptyHouses(w).ToList();
        if (emptyHouses.Count == 0)
        {
            var victimHome = w.Households.First(h => h.Id != doer.HouseholdId && h.Id != "ash" && !Family.Played(w, h.Id));
            foreach (var mid in victimHome.MemberIds.ToList()) Life.Relocate(w, P(w, mid), parent.HouseholdId);
            emptyHouses = Lodging.EmptyHouses(w).ToList();
        }
        string origHome = doer.HouseholdId;
        bool movedInJail = false;
        for (int d = 0; d < 12; d++)
        {
            AdvanceMinutes(w, 1440, 2);
            if (!Law.Kept(w, doer.Id)) break;
            if (doer.HouseholdId != origHome) { movedInJail = true; break; }
        }
        output.WriteLine($"DIAG JailedMoveOut: emptyHouses={emptyHouses.Count} origHome={origHome} nowHome={doer.HouseholdId} movedInJail={movedInJail}");
        Assert.False(movedInJail, $"Jailed prisoner moved out to a new house ({doer.HouseholdId}) while locked in jail!");
    }

    [Fact]
    public void Life_KillerDiesBeforeVerdict_SuspectStateAndCaseClean()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var doer = P(w, CrimeSample.DOER);
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        Assert.Equal("charged", item.State);
        Assert.Equal("charged", item.Suspects.Single(s => s.Who == doer.Id).State);

        // Killer dies before the hearing
        Passing.Die(w, doer);
        var suspectStateAfterDeath = item.Suspects.Single(s => s.Who == doer.Id).State;
        output.WriteLine($"DIAG KillerDiesBeforeVerdict: case.State={item.State} hearing={item.Hearing != null} suspect.State={suspectStateAfterDeath} custody={S(w).Custody.Single().State}/{S(w).Custody.Single().Ended}");
        Assert.Equal("open", item.State);
        Assert.Null(item.Hearing);
        Assert.NotEqual("charged", suspectStateAfterDeath);
    }

    [Fact]
    public void Life_OfficerConflicts_CulpritRelativeWitnessConstableThreat()
    {
        var findings = new List<string>();

        // (A) Officer IS the culprit: can they lead their own murder case and block all other officers?
        {
            var w = CrimeSample.Lane();
            var doer = P(w, CrimeSample.DOER);
            MakeDetective(w, doer);
            var otherDet = P(w, "mira");
            MakeDetective(w, otherDet);
            var item = CrimeSample.Stage(w, "killing");
            // Culprit officer takes lead on their own murder case
            string? mayLead = Crime.MayLead(w, item.Id, doer.Id);
            bool took = Crime.Lead(w, item.Id, doer.Id);
            // Even if clues point to doer, does PoliceRound/Investigation skip naming themselves while holding Lead?
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            w.Clock.Minute = 500;
            Shift.BeginShift(otherDet, Station.Id, w);
            bool otherWorked = Investigation.Decide(w, otherDet);
            output.WriteLine($"DIAG CulpritOfficer: mayLead={mayLead ?? "null"} took={took} otherDetWorked={otherWorked}");
            if (took && !otherWorked) findings.Add("Culprit officer can Lead their own murder case, blocking other detectives and town constable.");
        }

        // (B) Officer is a RELATIVE (spouse/parent) of a suspect in a dark case: can they lead & arrest them?
        {
            var w = CrimeSample.Lane();
            var officer = P(w, "mira");
            var suspect = P(w, CrimeSample.DOER);
            MakeDetective(w, officer);
            Family.Ensure(w);
            Family.Pair(w, officer.Id, suspect.Id);
            var bond = Life.BondOf(w, officer.Id, suspect.Id) ?? new PairBond { A = string.CompareOrdinal(officer.Id, suspect.Id) < 0 ? officer.Id : suspect.Id, B = string.CompareOrdinal(officer.Id, suspect.Id) < 0 ? suspect.Id : officer.Id };
            if (!w.Life!.Bonds.Contains(bond)) w.Life.Bonds.Add(bond);
            bond.Romance = "partners"; bond.Union = "married";
            // Also make them direct parent-child in Family tree so Family.Relation != ""
            Family.PersonOf(w, suspect.Id)!.Parents = new() { officer.Id };
            Assert.NotEqual("", Family.Relation(w, officer.Id, suspect.Id));

            var item = CrimeSample.Stage(w, "killing");
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, item.Id, suspect.Id, officer.Id);
            string? mayLead = Crime.MayLead(w, item.Id, officer.Id);
            string? mayArrest = Law.MayArrest(w, item.Id, suspect.Id, officer.Id);
            output.WriteLine($"DIAG RelativeOfficer: relation={Family.Relation(w, officer.Id, suspect.Id)} mayLead={mayLead ?? "null"} mayArrest={mayArrest ?? "null"}");
            if (mayLead == null || mayArrest == null) findings.Add($"Officer who is {Family.Relation(w, officer.Id, suspect.Id)} of suspect can lead ({mayLead ?? "allowed"}) and arrest ({mayArrest ?? "allowed"}) on dark case.");
        }

        // (C) Officer holds a NON-seen clue (quarrel / bought / slip / manner): OwnAccount misses it and Ask forbids self
        {
            var w = CrimeSample.Lane();
            var officer = P(w, "mira");
            MakeDetective(w, officer);
            var item = CrimeSample.Stage(w, "killing");
            var quarrel = Crime.Leave(w, new Clue { CaseId = item.Id, Kind = "quarrel", Shows = "motive", Strength = 0.62, Points = CrimeSample.DOER, Maker = CrimeSample.DOER, Holder = officer.Id, Source = "memory:m1", Text = "I saw them row", Place = item.Place });
            Crime.Lead(w, item.Id, officer.Id);
            var askSelf = Detecting.Ask(w, item.Id, officer.Id, officer.Id, "heard", "calm", 0.9);
            output.WriteLine($"DIAG WitnessOfficerNonSeen: quarrelState={quarrel.State} askSelfRefused={askSelf.Refused}");
            if (quarrel.State == "there" && askSelf.Refused != null) findings.Add("Officer holding a non-'seen' clue (quarrel/bought/manner/slip) cannot disclose it via OwnAccount or Ask.");
        }

        // (D) Player Constable takes lead on a killing -> deadlocks resident detectives and town constable
        {
            var w = CrimeSample.Lane();
            var constable = P(w, "mira");
            CrimePathTests.MakePlayer(w, constable.Id);
            w.Town!.Costs = true;
            PoliceDay.Register(w);
            Careers.TakeOn(w, constable, Careers.Police);
            Careers.StepUp(w, constable); // rank 1 = Constable
            var detective = P(w, "jonah");
            MakeDetective(w, detective);
            var item = CrimeSample.Stage(w, "killing");
            w.Clock.Minute = 500;
            Shift.BeginShift(constable, Station.Id, w);
            var board = PoliceDay.View(w)!.Choices;
            bool constableOfferedTake = board.Any(c => c.Id == $"take|{item.Id}");
            string? takeRefused = Investigation.Start(w, constable, item.Id, "take");
            if (takeRefused == null) Investigation.Advance(w, constable, constable.Action!, 10);
            Shift.BeginShift(detective, Station.Id, w);
            bool detectiveCanWork = Investigation.Decide(w, detective);
            output.WriteLine($"DIAG ConstableTakesKilling: offeredTake={constableOfferedTake} lead={item.Lead} detectiveCanWork={detectiveCanWork}");
            if (item.Lead == constable.Id && !detectiveCanWork) findings.Add("Constable can take lead on a killing via duty board, blocking resident detectives and town constable while unable to search/lab/arrest.");
        }

        // (E) Player Constable/Detective sees Threat case on duty board: can they interview victim?
        {
            var w = CrimePathTests.Bad();
            var plan = CrimePathTests.Begin(w);
            Danger.Give(w, plan, "watched", "Maren watched the house", null);
            var threat = Danger.TellPolice(w, P(w, CrimePathTests.TARGET))!;
            var det = P(w, "mira");
            MakeDetective(w, det, asPlayer: true);
            w.Clock.Minute = 500;
            Shift.BeginShift(det, Station.Id, w);
            var threatChoices = PoliceDay.View(w)!.Choices.Where(c => c.Id.Contains($"|{threat.Id}")).ToList();
            bool hasStatement = threatChoices.Any(c => c.Id.StartsWith("statement|"));
            output.WriteLine($"DIAG ThreatBoard: choices={string.Join(", ", threatChoices.Select(c => c.Id))}");
            if (!hasStatement) findings.Add("Threat case on player duty board offers NO statement option to ask the victim/witnesses, so a watched threat with no physical note cannot be worked on the board.");
        }

        output.WriteLine("CONFLICTS SUMMARY:\n" + string.Join("\n", findings));
        Assert.Empty(findings);
    }

    [Fact]
    public void Life_BreakupOnConvictionLeavesChildAloneOrRelocatesPrisoner()
    {
        var w = CrimeSample.Lane();
        var doer = P(w, CrimeSample.DOER);
        var partner = P(w, "nia");
        // Partner moves into doer's house so bond.Mover = partner.Id, LeftHome = partner's old home
        string leftHome = partner.HouseholdId;
        var secondHome = w.Households.First(h => h.Id == leftHome);
        // Ensure leftHome stays alive after partner leaves
        var anchor = w.Agents.First(a => a.Id != doer.Id && a.Id != partner.Id && Grown.Is(a) && a.HouseholdId != doer.HouseholdId);
        Life.Relocate(w, anchor, leftHome);
        Life.Relocate(w, partner, doer.HouseholdId);
        var (lo, hi) = string.CompareOrdinal(doer.Id, partner.Id) < 0 ? (doer.Id, partner.Id) : (partner.Id, doer.Id);
        var bond = Life.BondOf(w, doer.Id, partner.Id);
        if (bond == null) { bond = new PairBond { A = lo, B = hi }; w.Life!.Bonds.Add(bond); }
        bond.Romance = "living"; bond.Mover = partner.Id; bond.LeftHome = leftHome;
        // Put an infant in doer's household
        Family.StateOf(w).Infants.Add(new Infant { Id = "baby-breakup", Name = "Tiny B", HouseholdId = doer.HouseholdId, Years = 0.5 });

        var item = CrimeSample.Stage(w, "killing");
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        // Partner is at home, so arrest succeeds without relocating infant
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        Assert.True(Family.InfantsAt(w, doer.HouseholdId).Any());

        // Make partner non-forgiving so Jail.Convicted triggers Life.Breakup
        partner.Life!.Traits = new() { "grudge-holder" };
        // Advance to hearing at 10:00
        w.Clock.Day += 1; w.Clock.Minute = 10 * 60 + 5;
        Crime.Tick(w);
        bool partnerLeft = partner.HouseholdId != doer.HouseholdId;
        bool infantAloneAt10 = Family.InfantsAt(w, doer.HouseholdId).Any() && Family.GrownAt(w, doer.HouseholdId).Count == 0;
        output.WriteLine($"DIAG BreakupOnConviction: partnerLeft={partnerLeft} infantAloneAt10={infantAloneAt10}");
        Assert.False(infantAloneAt10, "After partner broke up and moved out on conviction at 10:00, infant was left in household with zero free adults!");
    }

    // =========================================================================
    // 3. SAVES & CONSERVATION
    // =========================================================================

    [Fact]
    public void Save_RoundTripDeterminismAtEveryStage()
    {
        var diffs = new List<string>();
        void CheckDeterminism(string stage, World w, double simMinutes)
        {
            var json = SaveFormat.SaveWorld(w, "x");
            var w2 = SaveFormat.LoadWorld(json);
            var immediate = Soak.Difference(json, SaveFormat.SaveWorld(w2, "x"));
            if (immediate != null) diffs.Add($"{stage} immediate: {immediate}");
            w.Clock.TimeScale = w2.Clock.TimeScale = Time.PACE_SCALE[3];
            var end = Life.Now(w) + simMinutes;
            while (Life.Now(w) < end)
            {
                SimLoop.Simulate(w, 0.5);
                SimLoop.Simulate(w2, 0.5);
            }
            var after = Soak.Difference(SaveFormat.SaveWorld(w, "x"), SaveFormat.SaveWorld(w2, "x"));
            output.WriteLine($"DIAG SaveStage {stage}: immediate={immediate ?? "IDENTICAL"} after {simMinutes}m={after ?? "IDENTICAL"}");
            if (after != null) diffs.Add($"{stage} after {simMinutes}m: {after}");
        }

        // Stage 1: planning (with errand in progress)
        {
            var w = CrimePathTests.Bad();
            var plan = CrimePathTests.Begin(w);
            plan.Next = 0;
            Assert.Null(Plots.Start(w, plan, "habits"));
            AdvanceMinutes(w, 5, 0.5);
            CheckDeterminism("1-planning", w, 360);
        }
        // Stage 2: ready
        {
            var w = CrimePathTests.Bad();
            var plan = CrimePathTests.Begin(w);
            plan.Way = "candlestick"; plan.Place = "home"; plan.Hour = 19 * 60 + 30;
            foreach (var s in plan.Steps) s.State = "done";
            plan.State = "ready"; plan.Next = 0;
            CheckDeterminism("2-ready", w, 720);
        }
        // Stage 3: moment
        {
            var (w, plan) = CrimeDeedTests.Eve(way: "candlestick");
            CrimePathTests.Play(w, 1, () => plan.State == "moment", step: 0.25);
            CheckDeterminism("3-moment", w, 180);
        }
        // Stage 4: away + unfound body
        {
            var (w, plan) = CrimeDeedTests.Going("killing", "candlestick");
            CheckDeterminism("4-scene-body", w, 720);
        }
        // Stage 5: open investigation with active PoliceOrder
        {
            var w = CrimeSample.Lane();
            var item = CrimeSample.Stage(w, "killing");
            var det = P(w, "mira");
            MakeDetective(w, det);
            w.Clock.Minute = 500;
            Shift.BeginShift(det, Station.Id, w);
            Assert.Null(Investigation.Start(w, det, item.Id, "search", Detecting.Spots(w, item.Id)[0].Id));
            AdvanceMinutes(w, 3, 0.25);
            CheckDeterminism("5-investigation-order", w, 360);
        }
        // Stage 6: charged + hearing goers
        {
            var w = CrimeSample.Lane();
            var item = CrimeSample.Stage(w, "killing");
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, item.Id, CrimeSample.DOER, Crime.TOWN);
            Assert.Null(Law.Arrest(w, item.Id, CrimeSample.DOER, Crime.TOWN).Refused);
            // Advance to 08:30 next morning when hearing goers set out
            w.Clock.Day += 1; w.Clock.Minute = 8 * 60 + 30;
            AdvanceMinutes(w, 5, 0.5);
            CheckDeterminism("6-custody-hearing", w, 360);
        }
        // Stage 7: jail sentence
        {
            var w = CrimeSample.Lane();
            var item = CrimeSample.Stage(w, "killing");
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, item.Id, CrimeSample.DOER, Crime.TOWN);
            Assert.Null(Law.Arrest(w, item.Id, CrimeSample.DOER, Crime.TOWN).Refused);
            w.Clock.Day += 1; w.Clock.Minute = 10 * 60 + 5;
            Crime.Tick(w);
            CheckDeterminism("7-jail", w, 1440);
        }
        // Stage 8: parole -> release
        {
            var w = CrimeSample.Lane();
            var item = CrimeSample.Stage(w, "killing");
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, item.Id, CrimeSample.DOER, Crime.TOWN);
            Assert.Null(Law.Arrest(w, item.Id, CrimeSample.DOER, Crime.TOWN).Refused);
            w.Clock.Day += 1; w.Clock.Minute = 10 * 60 + 5;
            Crime.Tick(w);
            var cust = Law.CustodyOf(w, CrimeSample.DOER)!;
            cust.Until = Life.Now(w) + 60;
            CheckDeterminism("8-parole-release", w, 360);
        }

        Assert.Empty(diffs);
    }

    [Fact]
    public void Save_DamagedCrimeAndPoliceFieldsAreCleanedSafely()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        var det = P(w, "mira");
        MakeDetective(w, det);
        w.Clock.Minute = 500;
        Shift.BeginShift(det, Station.Id, w);
        Investigation.Start(w, det, item.Id, "search", Detecting.Spots(w, item.Id)[0].Id);

        // Add a child agent
        var child = Lodging.NewPerson(w, w.Households[0], "kid-dmg", "Pip Damaged", det.Look!, 10, new Traits());
        Life.EnsureAgent(w, child);

        var raw = SaveFormat.SaveWorld(w, "x");
        var root = JsonNode.Parse(raw)!.AsObject();
        var life = root["world"]!["life"]!.AsObject();
        // Corrupt PoliceBook
        var police = life["police"]!.AsObject();
        police["standing"] = "NaN";
        police["post"] = null;
        police["priority"] = null;
        police["warnings"] = new JsonArray(JsonValue.Create((string?)null));
        // Corrupt Crime: child as Lead, Statement.Who, Hearing.Who
        var c0 = life["crime"]!["cases"]![0]!.AsObject();
        c0["lead"] = child.Id;
        c0["state"] = "charged";
        c0["hearing"] = new JsonObject { ["who"] = child.Id, ["at"] = 999999 };
        c0["statements"] = new JsonArray(new JsonObject { ["id"] = "s99", ["who"] = child.Id, ["takenBy"] = Crime.TOWN, ["at"] = 100, ["topic"] = "saw", ["way"] = "calm", ["text"] = "bad" });

        // Corrupt PoliceOrder on detective's shift
        var agents = root["world"]!["agents"]!.AsArray();
        var detNode = agents.First(n => n!["id"]!.GetValue<string>() == det.Id)!.AsObject();
        var shiftAction = detNode["action"]!.AsObject();
        shiftAction["policeOrder"] = new JsonObject { ["file"] = null, ["task"] = null, ["target"] = null, ["left"] = 5 };

        var loaded = SaveFormat.LoadWorld(root.ToJsonString());
        var findings = new List<string>();
        var lc = loaded.Life!.Crime!.Cases[0];
        if (lc.Lead == child.Id) findings.Add("CrimeSave.Clean allowed a CHILD as Case.Lead");
        if (lc.Statements.Any(s => s.Who == child.Id)) findings.Add("CrimeSave.Clean allowed a CHILD in Case.Statements");
        if (lc.Hearing?.Who == child.Id) findings.Add("CrimeSave.Clean allowed a CHILD in Case.Hearing.Who");
        if (loaded.Life.Police?.Post == null) findings.Add("LifeSave/CrimeSave did not repair null PoliceBook.Post");
        if (loaded.Life.Police != null && !double.IsFinite(loaded.Life.Police.Standing)) findings.Add("LifeSave/CrimeSave did not repair NaN PoliceBook.Standing");

        // Try simulating 60 minutes to see if corrupt PoliceOrder / PoliceBook throws
        var ex = Record.Exception(() => AdvanceMinutes(loaded, 60, 0.5));
        if (ex != null) findings.Add($"Simulating damaged save threw {ex.GetType().Name}: {ex.Message}");
        output.WriteLine("DAMAGED SAVE FINDINGS:\n" + string.Join("\n", findings));
        Assert.Empty(findings);
    }

    [Fact]
    public void Save_OldSaveWithoutCrimeOrPoliceDefaultsToMineAndNoResidentDarkEvents()
    {
        var w = CrimeSample.NewGame(800150, null);
        Life.Ensure(w);
        var raw = SaveFormat.SaveWorld(w, "x");
        var root = JsonNode.Parse(raw)!.AsObject();
        var life = root["world"]!["life"]!.AsObject();
        life.Remove("crime");
        life.Remove("police");
        var stripped = root.ToJsonString();

        // 1. LoadWorld directly
        var loaded = SaveFormat.LoadWorld(stripped);
        Assert.Equal("mine", Crime.DarkOf(loaded));
        Assert.False(Crime.Petty(loaded));

        // 2. AppSave.OpenSave upgrades old played slot with station & Petty=true, keeps Dark=mine
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            AppSave.WriteSave(dir.FullName, stripped);
            var opened = AppSave.OpenSave(dir.FullName)!;
            Assert.Equal("mine", Crime.DarkOf(opened));
            // (Ours: until the settings row is on screen an old game is not given small cases, or the station's staff, unasked.)
            Assert.Equal(Crime.NEW_GAMES == "everyone", Crime.Petty(opened));
            Assert.Equal(Crime.NEW_GAMES == "everyone", opened.Life?.Police != null);

            // Stage a bitter feud between two residents and simulate 14 days: NO resident dark plan may start on "mine"
            var maren = P(opened, "maren");
            var hugo = P(opened, "hugo");
            if (maren.Role != "player")
            {
                CrimeMotiveTests.Nature(opened, maren.Id, "grudge-holder", "hot-headed");
                CrimeMotiveTests.Feud(opened, maren.Id, hugo.Id, 21);
                AdvanceMinutes(opened, 14 * 1440, 2);
                Assert.Empty(opened.Life!.Crime?.Plans ?? new());
                Assert.Empty((opened.Life.Crime?.Cases ?? new()).Where(c => Crime.IsDark(c.Kind)));
            }
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Life_PlayerLastPersonKilledOrJailedAndTwoCasesAtOnce()
    {
        var findings = new List<string>();
        // (A) Player's sole household member killed
        {
            var (w, plan) = CrimeDeedTests.Eve(way: "candlestick");
            var target = P(w, CrimePathTests.TARGET);
            CrimePathTests.MakePlayer(w, target.Id);
            // Make target sole member of their household
            var otherHome = w.Households.First(h => h.Id != target.HouseholdId);
            foreach (var m in w.Agents.Where(a => a.HouseholdId == target.HouseholdId && a.Id != target.Id).ToList())
                Life.Relocate(w, m, otherHome.Id);
            Assert.Single(Households.HouseholdById(w, target.HouseholdId)!.MemberIds);
            // Force killing directly
            var item = Crime.Happened(w, "killing", target.HomeChunkId, target.X, target.Z, 0, target.Id, CrimePathTests.DOER);
            Aftermath.Killed(w, S(w), item, target, Life.Now(w));
            bool hasPlayer = w.Agents.Any(a => a.Role == "player");
            var nextPlayer = w.Agents.FirstOrDefault(a => a.Role == "player");
            output.WriteLine($"DIAG PlayerLastPersonKilled: hasPlayer={hasPlayer} next={nextPlayer?.Id} grown={nextPlayer != null && Grown.Is(nextPlayer)}");
            if (!hasPlayer) findings.Add("Killing player's sole household member left world with no player.");
        }

        // (B) Player's sole household member jailed
        {
            var w = CrimeSample.Lane();
            var doer = P(w, CrimeSample.DOER);
            CrimePathTests.MakePlayer(w, doer.Id);
            var otherHome = w.Households.First(h => h.Id != doer.HouseholdId);
            foreach (var m in w.Agents.Where(a => a.HouseholdId == doer.HouseholdId && a.Id != doer.Id).ToList())
                Life.Relocate(w, m, otherHome.Id);
            var item = CrimeSample.Stage(w, "killing");
            foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
            Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
            var card = Jail.Card(w, doer.Id);
            output.WriteLine($"DIAG PlayerLastPersonJailed: card={card != null} mayGoOn={card?.MayGoOn} goOn={Jail.GoOn(w)}");
            if (card == null || card.MayGoOn) findings.Add("Player's sole person jailed should have valid JailCard with MayGoOn=false.");
        }

        // (C) Two open cases on the same doer: arrested on case 1, check case 2 & After.Of
        {
            var w = CrimeSample.Lane();
            var doer = P(w, CrimeSample.DOER);
            CrimePathTests.MakePlayer(w, doer.Id);
            var c1 = CrimeSample.Stage(w, "attempt");
            var c2 = Crime.Happened(w, "attempt", "cinder-green", 25, 4.2, 0, "nia", doer.Id);
            Crime.Reported(w, c2, "nia");
            // Arrest on c1
            foreach (var c in S(w).Clues.Where(c => c.CaseId == c1.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
            Detecting.Name(w, c1.Id, doer.Id, Crime.TOWN);
            Assert.Null(Law.Arrest(w, c1.Id, doer.Id, Crime.TOWN).Refused);
            // Try arresting on c2 while already held on c1
            Crime.Leave(w, new Clue { CaseId = c2.Id, Kind = "seen", Shows = "chance", Strength = 0.95, Points = doer.Id, Maker = doer.Id, Source = "sight", Text = "Saw them", Place = "cinder-green", State = "found", FoundBy = Crime.TOWN, FoundAt = Life.Now(w) });
            Detecting.Name(w, c2.Id, doer.Id, Crime.TOWN);
            string? c2Arrest = Law.MayArrest(w, c2.Id, doer.Id, Crime.TOWN);
            output.WriteLine($"DIAG TwoCasesSameDoer: c2MayArrest={c2Arrest}");
            if (c2Arrest == null) findings.Add("Same suspect could be arrested simultaneously on two separate cases.");
        }

        Assert.Empty(findings);
    }

    [Fact]
    public void Conservation_VandalismPurseDropAndGoodsTheftAndHush()
    {
        var findings = new List<string>();
        // (A) Vandalism: owner purse drops between Damage and Noticed -> amends pays full item.Marks -> net profit for victim!
        {
            var w = CrimeSample.NewGame(800160, null);
            Life.Ensure(w);
            var owner = P(w, "hugo");
            var vandal = P(w, "maren");
            // Ensure vandal has >= 50 marks, owner has 12 marks
            Life.Spend(w, vandal, Life.PurseOf(w, vandal) - 60);
            Life.Spend(w, owner, Life.PurseOf(w, owner) - 12);
            var item = Crime.Happened(w, "vandalism", owner.HomeChunkId, owner.X, owner.Z, 0, owner.Id, vandal.Id, "the front window");
            item.Marks = 12;
            // Owner spends 10 marks BEFORE noticing the broken window (only 2 left!)
            Life.Spend(w, owner, 10);
            double ownerBeforeNotice = Life.PurseOf(w, owner); // 2
            // (Ours: they notice it themselves, at home, by the game's own rule.)
            Crime.SetPetty(w, true);
            (owner.X, owner.Z, owner.Story) = (Households.DoorStep(owner.HomeChunkId)!.Value.X, (Layout.StructureById(owner.HomeChunkId)!.MinZ + Layout.StructureById(owner.HomeChunkId)!.MaxZ) / 2, 0);
            owner.Action = null; owner.Channels = null;
            w.Clock.Minute += 10;
            S(w).SmallAt = Life.Now(w);
            Scrapes.HalfHour(w, S(w), Life.Now(w));
            Assert.Equal("open", item.State);
            double ownerAfterNotice = Life.PurseOf(w, owner); // 0
            Crime.Leave(w, new Clue { CaseId = item.Id, Kind = "trace", Shows = "chance", Strength = 0.9, Points = vandal.Id, Maker = vandal.Id, Source = "deed", Text = "Print", Place = owner.HomeChunkId, State = "found", FoundBy = Crime.TOWN, FoundAt = Life.Now(w) });
            Crime.Leave(w, new Clue { CaseId = item.Id, Kind = "quarrel", Shows = "motive", Strength = 0.9, Points = vandal.Id, Maker = vandal.Id, Source = "bond", Text = "Feud", Place = owner.HomeChunkId, State = "found", FoundBy = Crime.TOWN, FoundAt = Life.Now(w) });
            Detecting.Name(w, item.Id, vandal.Id, Crime.TOWN);
            double totalBeforeAmends = Life.PurseOf(w, owner) + Life.PurseOf(w, vandal);
            Assert.Null(Settling.Do(w, item.Id, vandal.Id, "amends", Crime.TOWN));
            double totalAfterAmends = Life.PurseOf(w, owner) + Life.PurseOf(w, vandal);
            output.WriteLine($"DIAG VandalismPurseDrop: ownerBeforeNotice={ownerBeforeNotice} afterNotice={ownerAfterNotice} afterAmends={Life.PurseOf(w, owner)} sumBefore={totalBeforeAmends} sumAfter={totalAfterAmends}");
            if (Life.PurseOf(w, owner) > ownerBeforeNotice)
                findings.Add($"Vandalism owner profited from broken window: had {ownerBeforeNotice}, paid {ownerBeforeNotice - ownerAfterNotice}, received {Life.PurseOf(w, owner) - ownerAfterNotice} in amends.");
        }

        // (B) Hush money conservation
        {
            var (w, plan) = CrimeDeedTests.Going("killing", "candlestick");
            var doer = P(w, CrimePathTests.DOER);
            CrimePathTests.MakePlayer(w, doer.Id);
            var witness = P(w, "nia");
            var item = Crime.CaseOf(w, plan.CaseId)!;
            Life.Spend(w, doer, Life.PurseOf(w, doer) - 50);
            double sumBefore = Life.PurseOf(w, doer) + Life.PurseOf(w, witness);
            After.Press(w, item, witness, Life.Now(w));
            Assert.Null(After.Do(w, doer, "pay"));
            double sumAfter = Life.PurseOf(w, doer) + Life.PurseOf(w, witness);
            output.WriteLine($"DIAG HushConservation: sumBefore={sumBefore} sumAfter={sumAfter}");
            if (Math.Abs(sumBefore - sumAfter) > 0.01) findings.Add($"Hush money not conserved: {sumBefore} -> {sumAfter}");
        }

        output.WriteLine("CONSERVATION FINDINGS:\n" + string.Join("\n", findings));
        Assert.Empty(findings);
    }

    [Fact]
    public void Life_PrisonerInCellCanFindBodyWhenChildApproaches()
    {
        var (w, plan) = CrimeDeedTests.Going("killing", "candlestick");
        var item = Crime.CaseOf(w, plan.CaseId)!;
        var body = S(w).Bodies.Single();
        // Put another grown adult (jonah) in jail (Law.Kept == true) on another case, closest to the body
        var prisoner = P(w, "jonah");
        var otherCase = Crime.Happened(w, "attempt", "cinder-green", 25, 4.2, 0, "nia", prisoner.Id);
        Crime.Reported(w, otherCase, "nia");
        Crime.Leave(w, new Clue { CaseId = otherCase.Id, Kind = "seen", Shows = "chance", Strength = 0.95, Points = prisoner.Id, Maker = prisoner.Id, Source = "sight", Text = "Saw", Place = "cinder-green", State = "found", FoundBy = Crime.TOWN, FoundAt = Life.Now(w) });
        Detecting.Name(w, otherCase.Id, prisoner.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, otherCase.Id, prisoner.Id, Crime.TOWN).Refused);
        Assert.True(Law.Kept(w, prisoner.Id));
        // Move all other adults far away, put prisoner in cell at (77.55, -21.5), put body right outside station at (76, -11), put a child at (76, -10)
        foreach (var a in w.Agents) if (a.Id != prisoner.Id) { a.X = -35; a.Z = 20; }
        body.X = 76; body.Z = -11; body.Place = "cinder-street"; body.At = Life.Now(w) - 10;
        prisoner.X = 77.55; prisoner.Z = -21.5; prisoner.Story = 0;
        var child = Lodging.NewPerson(w, w.Households[0], "kid-find", "Pip Find", prisoner.Look!, 9, new Traits());
        Life.EnsureAgent(w, child);
        child.X = 76; child.Z = -10; child.Story = 0;

        Aftermath.Minute(w, S(w), Life.Now(w));
        output.WriteLine($"DIAG PrisonerFindsBody: foundBy={item.FoundBy} prisonerId={prisoner.Id} prisonerKept={Law.Kept(w, prisoner.Id)}");
        Assert.NotEqual(prisoner.Id, item.FoundBy);
    }

    [Fact]
    public void Life_JailedPersonGetsDayReviewNoticeAfterArrest()
    {
        var w = CrimeSample.Lane();
        var doer = P(w, CrimeSample.DOER);
        CrimePathTests.MakePlayer(w, doer.Id);
        var job = Careers.JobOf(w, doer.Id);
        if (job == null) { Careers.TakeOn(w, doer, "kiln"); job = Careers.JobOf(w, doer.Id); }
        var site = Workplaces.AllSites.First(s => s.CareerId == job!.CareerId);
        // Start morning shift, work 2 hours, then get arrested at 11:30
        w.Clock.Minute = 9 * 60;
        Shift.BeginShift(doer, site.Id, w);
        AdvanceMinutes(w, 120, 1);
        var item = CrimeSample.Stage(w, "killing");
        foreach (var c in S(w).Clues.Where(c => c.CaseId == item.Id)) (c.State, c.Read, c.FoundBy, c.FoundAt) = ("found", true, Crime.TOWN, Life.Now(w));
        Detecting.Name(w, item.Id, doer.Id, Crime.TOWN);
        Assert.Null(Law.Arrest(w, item.Id, doer.Id, Crime.TOWN).Refused);
        Actions.TakeNotices(w); // clear arrest notices
        // Advance past shift end (16:00) while locked in jail
        AdvanceMinutes(w, 330, 1);
        var notices = Actions.TakeNotices(w);
        bool gotShiftReview = notices.Any(n => n.Contains("day at the", StringComparison.Ordinal));
        output.WriteLine($"DIAG JailedShiftReview: gotShiftReview={gotShiftReview} notices={string.Join(" | ", notices)}");
        Assert.False(gotShiftReview, "Jailed prisoner received end-of-shift work summary while locked in a cell");
    }

    [Fact]
    public void Conservation_ReopenLostCaseInfiniteMoneyExploit()
    {
        var w = CrimeSample.NewGame(800101, null);
        Life.Ensure(w);
        var owner = w.Agents.First(a => a.Role != "player" && Grown.Is(a) && Life.PurseOf(w, a) >= 30);
        double purseStart = Life.PurseOf(w, owner);
        var item = Crime.Happened(w, "lost", "cinder-green", 25, 4.2, 0, owner.Id, null, $"{Life.First(owner)}'s purse");
        item.Marks = 9;
        Life.Spend(w, owner, 9);
        var clue = Crime.Leave(w, new Clue { CaseId = item.Id, Kind = "thing", Shows = "chance", Strength = 0.85, Source = "deed", Text = "A purse", Place = "cinder-green", Spot = "cinder-green/ground", State = "found", FoundBy = Crime.TOWN, FoundAt = Life.Now(w) });
        Crime.Reported(w, item, owner.Id);

        Assert.Null(Settling.Return(w, item.Id, Crime.TOWN));
        double purseAfterFirstReturn = Life.PurseOf(w, owner);
        Assert.Equal(purseStart, purseAfterFirstReturn);

        // Now reopen the solved lost case and return it again!
        bool reopened = Crime.Reopen(w, item.Id, Crime.TOWN);
        string? secondReturn = reopened ? Settling.Return(w, item.Id, Crime.TOWN) : "not reopened";
        double purseAfterSecondReturn = Life.PurseOf(w, owner);
        output.WriteLine($"DIAG ReopenLostPurse: start={purseStart} after1={purseAfterFirstReturn} reopened={reopened} secondReturn={secondReturn ?? "OK"} after2={purseAfterSecondReturn}");
        Assert.Equal(purseStart, purseAfterSecondReturn);
    }

    // =========================================================================
    // 6. SCENES AND STATION
    // =========================================================================

    [Fact]
    public void Scenes_SouthSideHouseWaySpotsAndAllChunkSpotsReachable()
    {
        var w = CrimeSample.NewGame(800201, null);
        Life.Ensure(w);
        PoliceDay.Register(w);
        var officer = P(w, "mira");
        MakeDetective(w, officer);
        (officer.X, officer.Z, officer.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);

        var problems = new List<string>();
        // Check all houses (STRUCTURES + HomePlots)
        foreach (var house in Layout.STRUCTURES.Where(s => s.Kind == "house").Concat(HomePlots.Sites))
        {
            var door = Households.DoorStep(house.Id);
            var item = Crime.Happened(w, "killing", house.Id, (house.MinX + house.MaxX) / 2, (house.MinZ + house.MaxZ) / 2, 0, "hugo", "maren");
            var spots = Detecting.Around(w, item, house.Id);
            var way = spots.FirstOrDefault(s => s.Id == $"{house.Id}/way");
            if (door.HasValue && way.Id != null)
            {
                double distToDoor = double.Hypot(way.X - door.Value.X, way.Z - door.Value.Z);
                if (distToDoor > 3.0)
                    problems.Add($"{house.Id}/way at ({way.X:F1},{way.Z:F1}) is {distToDoor:F1}m away from actual front door ({door.Value.X:F1},{door.Value.Z:F1})!");
            }
            // Check non-scene search spots (like warrant search of another house!)
            var otherItem = Crime.Happened(w, "killing", "cinder-street", 0, -6, 0, "hugo", "maren");
            foreach (var spot in Detecting.Around(w, otherItem, house.Id))
            {
                bool blocked = Grid.BodyBlocked(spot.X, spot.Z, Grid.BODY_RADIUS, spot.Story);
                var route = PoliceTravel.Route(w, officer, new Waypoint(spot.X, spot.Z, spot.Story));
                double endDist = route is { Count: > 0 } ? double.Hypot(route[^1].X - spot.X, route[^1].Z - spot.Z) : double.PositiveInfinity;
                if (blocked || route == null || endDist > 2.0)
                    problems.Add($"Unreachable/blocked spot {spot.Id} ({spot.Label}) at ({spot.X:F2},{spot.Z:F2},s={spot.Story}): blocked={blocked} route={route != null} endDist={endDist:F2}");
            }
        }
        // Also check cinder-street, cinder-green, ellison-stall
        foreach (var place in new[] { "cinder-street", "cinder-green", "ellison-stall" })
        {
            var otherItem = Crime.Happened(w, "killing", "ash-house", 10, 8, 0, "hugo", "maren");
            foreach (var spot in Detecting.Around(w, otherItem, place))
            {
                bool blocked = Grid.BodyBlocked(spot.X, spot.Z, Grid.BODY_RADIUS, spot.Story);
                var route = PoliceTravel.Route(w, officer, new Waypoint(spot.X, spot.Z, spot.Story));
                double endDist = route is { Count: > 0 } ? double.Hypot(route[^1].X - spot.X, route[^1].Z - spot.Z) : double.PositiveInfinity;
                if (blocked || route == null || endDist > 2.0)
                    problems.Add($"Public spot {spot.Id} ({spot.Label}) at ({spot.X:F2},{spot.Z:F2}): blocked={blocked} route={route != null} endDist={endDist:F2}");
            }
        }
        output.WriteLine("SPOT PROBLEMS:\n" + string.Join("\n", problems));
        Assert.Empty(problems);
    }

    [Fact]
    public void Scenes_UpstairsCaseBlockedForOfficerOnShift()
    {
        var w = CrimeSample.NewGame(800202, null);
        Life.Ensure(w);
        var officer = P(w, "mira");
        MakeDetective(w, officer);
        var item = Crime.Happened(w, "killing", "ash-house", 10, 8, 1, "hugo", "maren"); // Story = 1 (upstairs!)
        Crime.Reported(w, item, "nia");
        w.Clock.Minute = 500;
        (officer.X, officer.Z, officer.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
        Shift.BeginShift(officer, Station.Id, w);

        var groundSpot = Detecting.Spots(w, item.Id).First(s => s.Id == "ash-house/ground");
        Assert.Equal(1, groundSpot.Story);
        string? searchRefused = Investigation.Start(w, officer, item.Id, "search", groundSpot.Id);
        // (Ours: one order at a time, and they truly get up there.)
        for (var n = 0; n < 4000 && officer.Action?.PoliceOrder != null; n++) SimLoop.Simulate(w, Time.SUBSTEP);
        Assert.Equal(1, officer.Story);
        Assert.Equal(1, Crime.File(w, item.Id)!.Statements.Count >= 0 ? Detecting.Spots(w, item.Id).First(s => s.Id == groundSpot.Id).Done : 0);
        string? answerRefused = Investigation.Start(w, officer, item.Id, "answer");
        output.WriteLine($"DIAG UpstairsCase: searchRefused={searchRefused ?? "null"} answerRefused={answerRefused ?? "null"}");
        Assert.Null(searchRefused);
        Assert.Null(answerRefused);
    }

    [Fact]
    public void Scenes_LeftBehindAfterCaseSolvedOrClosed()
    {
        var w = CrimeSample.Lane();
        var item = CrimeSample.Stage(w, "killing");
        item.Found = Life.Now(w);
        Assert.NotEmpty(Crime.Scenes(w));
        // Close / solve the case
        (item.State, item.Closed) = ("solved", Life.Now(w));
        var scenesAfterSolved = Crime.Scenes(w);
        (item.State, item.Closed) = ("closed", Life.Now(w));
        var scenesAfterClosed = Crime.Scenes(w);
        output.WriteLine($"DIAG ScenesAfterClose: solved={scenesAfterSolved.Count} ({string.Join(",", scenesAfterSolved.Select(s => s.Kind))}) closed={scenesAfterClosed.Count}");
        Assert.Empty(scenesAfterSolved);
        Assert.Empty(scenesAfterClosed);
    }

    [Fact]
    public void Station_AllUsePointsAndHearingSeatsAndPatrolClear()
    {
        var w = CrimeSample.NewGame(800203, null);
        Life.Ensure(w);
        PoliceDay.Register(w);
        var officer = P(w, "mira");
        MakeDetective(w, officer);
        var problems = new List<string>();

        // 1. Every Station.Pieces Use point
        foreach (var piece in Station.Pieces.Where(p => p.Use.HasValue))
        {
            var u = piece.Use!.Value;
            bool blocked = Grid.BodyBlocked(u.X, u.Z, Grid.BODY_RADIUS, 0);
            var path = Grid.FindPath(Station.Approach.X, Station.Approach.Z, u.X, u.Z, 0, lived: true);
            if (blocked || path == null)
                problems.Add($"Station piece '{piece.Name}' use ({u.X:F2},{u.Z:F2}): blocked={blocked} path={path != null}");
        }

        // 2. Hearings.Seat(0..4) — check inside station (Z < -13) and unobstructed
        for (int n = 0; n < 5; n++)
        {
            // (Ours: it asks the real seats now, not a copy of the old sum.)
            var seat = Hearings.Seat(w, n);
            double sx = seat.X, sz = seat.Z;
            bool outside = sz > -13.1;
            bool blocked = Grid.BodyBlocked(sx, sz, Grid.BODY_RADIUS, 0);
            if (outside || blocked)
                problems.Add($"Hearing seat {n} at ({sx:F2},{sz:F2}): outsideStation={outside} blocked={blocked}");
        }

        // 3. Jail visiting bar points (cell.X, -18.5)
        foreach (var cell in Station.Cells(w))
        {
            bool blocked = Grid.BodyBlocked(cell.X, -18.5, Grid.BODY_RADIUS, 0);
            var path = Grid.FindPath(Station.Approach.X, Station.Approach.Z, cell.X, -18.5, 0, lived: true);
            if (blocked || path == null)
                problems.Add($"Cell bar visitor spot ({cell.X:F2},-18.5): blocked={blocked} path={path != null}");
        }

        // 4. Out-of-doors "dark" killing allowed inside Police Station / workplaces!
        var (w2, plan) = CrimeDeedTests.Eve(way: "dark");
        var doer = P(w2, CrimePathTests.DOER);
        var target = P(w2, CrimePathTests.TARGET);
        // Put both inside the Police Station lobby at 20:00 (Dark)
        foreach (var a in w2.Agents.Where(a => a.Id != doer.Id && a.Id != target.Id && Trail.PlaceOf(a) == Station.Id)) { a.X = 25; a.Z = 8; }
        target.X = 76; target.Z = -14.3; target.Story = 0;
        doer.X = 76.5; doer.Z = -14.3; doer.Story = 0;
        w2.Clock.Minute = 20 * 60 + 5;
        AdvanceMinutes(w2, 10, 0.25);
        // (Ours: they may walk out, and then it may happen, out there.)
        if ((plan.State == "moment" || plan.End is "killing" or "attempt") && (S(w2).Cases.Count == 0 || !Trail.Outdoors(S(w2).Cases[0].X, S(w2).Cases[0].Z)))
            problems.Add($"'A shove in the dark' (way='dark', Place='out') occurred INSIDE the Police Station! plan.State={plan.State} plan.End={plan.End}");

        output.WriteLine("STATION & SCENE GEOMETRY PROBLEMS:\n" + string.Join("\n", problems));
        Assert.Empty(problems);
    }

    /// <summary>(Ours: found when we ran the sealed trial again.) Wherever on open ground it happened, "The way there" is a place one can stand.</summary>
    [Fact]
    public void Scenes_TheWayThereIsNeverInAHedge()
    {
        var w = CrimeSample.NewGame(800202, null);
        Life.Ensure(w);
        var wrong = new List<string>();
        foreach (var place in new[] { "cinder-street", "cinder-green" })
        {
            var ground = Layout.ChunkById(place)!.Bounds;
            for (var x = ground.MinX + 1; x < ground.MaxX; x += 3.3)
                for (var z = ground.MinZ + 1; z < ground.MaxZ; z += 2.9)
                {
                    if (Grid.BodyBlocked(x, z, Grid.BODY_RADIUS, 0)) continue;
                    var item = new Case { Id = "c0", Kind = "killing", Place = place, X = x, Z = z };
                    foreach (var spot in Detecting.Around(w, item, place).Where(s => s.Id.EndsWith("/way")))
                        if (Grid.BodyBlocked(spot.X, spot.Z, Grid.BODY_RADIUS, 0)) wrong.Add($"{place} {x:F1},{z:F1}: {spot.X:F2},{spot.Z:F2}");
                }
        }
        Assert.Empty(wrong);
    }

    /// <summary>(Ours.) Two behind the front desk: the one with nothing to do steps aside for the one who has been sent out.</summary>
    [Fact]
    public void Station_AColleagueMakesWayBehindTheDesk()
    {
        var stuck = new List<string>();
        foreach (var (from, there) in new[] { (76.0, 76.6), (76.0, 77.06), (76.38, 76.97), (75.7, 76.0), (76.0, 76.38) })
            foreach (var (one, two) in new[] { ("mira", "jonah"), ("jonah", "mira"), ("hugo", "soren") })
            {
                BuildLife.ResetPublished();
                var w = CrimeSample.NewGame(800203, null);
                Life.Ensure(w);
                PoliceDay.Register(w);
                w.Clock.TimeScale = Time.PACE_SCALE[3];
                var (a, b) = (P(w, one), P(w, two));
                (w.Clock.Day, w.Clock.Minute) = (w.Clock.Day + 1, 600);
                foreach (var who in new[] { a, b })
                {
                    MakeDetective(w, who);
                    Actions.CancelAction(w, who);
                    who.Action = new Hearth.Core.Sim.Action { Type = "shift", WorkplaceId = Station.Id, Remaining = 400 };
                }
                (a.X, a.Z, a.Story, b.X, b.Z, b.Story) = (from, -16.5, 0, there, -16.5, 0);
                var item = Crime.Happened(w, "killing", "cinder-street", 40, -7, 0, "tess", "maren");
                Crime.Report(w, item.Id, "tess");
                Crime.Lead(w, item.Id, a.Id);
                Assert.Null(Investigation.Start(w, a, item.Id, "search", Detecting.Spots(w, item.Id)[0].Id, "saw", "calm"));
                for (var i = 0; i < 60 && a.Action is { PoliceOrder: not null, Waypoints: not null }; i++) SimLoop.Simulate(w, 1);
                if (a.Action?.Label == "The way is blocked") stuck.Add($"{one} from {from} past {two} at {there}: {a.X:F2},{a.Z:F2}");
            }
        Assert.Empty(stuck);
    }

    // =========================================================================
    // 4. SEALED TRIAL (360 FRESH SEEDS) & SMALL CASES TRUTH CHECK
    // =========================================================================

    [Fact]
    public void Critic_SealedTrial()
    {
        if (Environment.GetEnvironmentVariable("CRITIC_TRIAL") is not { Length: > 0 } cfg) return;
        var parts = cfg.Split(' ').Select(int.Parse).ToArray();
        int startSeed = parts[0], count = parts[1];

        for (int seed = startSeed; seed < startSeed + count; seed++)
        {
            BuildLife.ResetPublished();
            var real = NaturalCases.Natural(seed, 1).FirstOrDefault();
            if (real == null) { Console.WriteLine($"TRIAL_EMPTY {seed}"); continue; }
            var w = SaveFormat.LoadWorld(real.Save);
            var f = Crime.File(w, real.CaseId)!;
            var officer = w.Agents.Where(b => Grown.Is(b) && b.Id != real.Doer && b.Id != f.Victim &&
                Crime.MayLead(w, f.Id, b.Id) == null && !Disposition.Has(b, "loner"))
                .OrderBy(b => Life.Hash(w, b.Id, "officer")).FirstOrDefault();
            if (officer == null) { Console.WriteLine($"TRIAL_UNSTAFFED {seed} {f.Kind}"); continue; }

            var careful = RunArm(real.Save, f.Id, real.Doer, officer.Id, "careful");
            var resident = RunArm(real.Save, f.Id, real.Doer, officer.Id, "resident");
            var hasty = RunArm(real.Save, f.Id, real.Doer, officer.Id, "hasty");
            var town = RunArm(real.Save, f.Id, real.Doer, null, "town");

            Console.WriteLine($"TRIAL_ROW {seed} {f.Kind} {real.Way} {f.Place} {f.Story:0} {real.Best:0} {real.Innocent:0} | careful {careful} | resident {resident} | hasty {hasty} | town {town}");
        }
    }

    /// <summary>(Ours.) The four ways of working one case of the trial.</summary>
    internal static List<string> Arms(int seed)
    {
        BuildLife.ResetPublished();
        var real = NaturalCases.Natural(seed, 1).First();
        var w = SaveFormat.LoadWorld(real.Save);
        var f = Crime.File(w, real.CaseId)!;
        var officer = w.Agents.Where(b => Grown.Is(b) && b.Id != real.Doer && b.Id != f.Victim && Crime.MayLead(w, f.Id, b.Id) == null && !Disposition.Has(b, "loner")).OrderBy(b => Life.Hash(w, b.Id, "officer")).First();
        return new[] { "careful", "resident", "hasty", "town" }.Select(mode => mode + " " + RunArm(real.Save, f.Id, real.Doer, mode == "town" ? null : officer.Id, mode)).ToList();
    }

    static string RunArm(string save, string caseId, string doer, string? officerId, string mode)
    {
        BuildLife.ResetPublished();
        var w = SaveFormat.LoadWorld(save);
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        w.Life!.Crime!.Calm = double.MaxValue;
        double start = Life.Now(w);
        Agent? a = null;
        if (officerId != null)
        {
            a = P(w, officerId);
            w.Town!.Costs = true;
            PoliceDay.Register(w);
            foreach (var p in w.Agents) p.Role = p == a && mode is "careful" or "hasty" ? "player" : "resident";
            Careers.TakeOn(w, a, Careers.Police);
            while (Life.JobStep(w, a.Id) < 3 && Life.Promote(w, a, false)) { }
            Skills.Practice(a, "logic", 450);
            Skills.Practice(a, "charisma", 450);
        }
        double next = start, lastShift = -1, solvedAt = -1;
        int blocked = 0;
        var stop = start + 7 * 1440;
        while (Life.Now(w) < stop)
        {
            var now = Life.Now(w);
            var file = Crime.File(w, caseId);
            if (file == null || file.State is not ("open" or "charged"))
            {
                if (file?.State == "solved") solvedAt = (now - start) / 1440;
                break;
            }
            if (a != null && mode is "careful" or "hasty")
            {
                var minute = w.Clock.Minute;
                if (lastShift != w.Clock.Day && minute is >= 460 and < 870 && Town.WorkDay(Careers.Police, w.Clock.Day))
                {
                    lastShift = w.Clock.Day;
                    Actions.AttendWork(w, a, Station.Id, "follow");
                }
                if (a.Action is { Type: "shift", WorkplaceId: Station.Id, Waypoints: null, PoliceOrder: null } && now >= next)
                {
                    if (mode == "hasty") RunHasty(w, a, file);
                    else PoliceRound.Next(w, a, file, true);
                    next = now + 5;
                }
            }
            var prevOrder = a?.Action?.PoliceOrder;
            var path = a?.Action?.Waypoints?.ToList();
            SimLoop.Simulate(w, 1);
            if (prevOrder != null && a?.Action?.PoliceOrder == null && a?.Action?.Label == "The way is blocked") 
            {
                blocked++;
                var near = string.Join(",", w.Agents.Where(o => o != a && (o.Story ?? 0) == (a.Story ?? 0) && double.Hypot(o.X - a.X, o.Z - a.Z) < 1.2).Select(o => $"{o.Id}:{o.Action?.Type}:{o.X:F2}:{o.Z:F2}"));
                Console.WriteLine($"TRIAL_BLOCK {mode} {prevOrder.Task} {prevOrder.Target} at {a.X:F2},{a.Z:F2},{a.Story ?? 0} next {(path is { Count: > 0 } ? $"{path[0].X:F2},{path[0].Z:F2},{path[0].Story}" : "-")} end {(path is { Count: > 0 } ? $"{path[^1].X:F2},{path[^1].Z:F2},{path[^1].Story}" : "-")} shut {Grid.BodyBlocked(a.X, a.Z, Grid.BODY_RADIUS, a.Story ?? 0)} near {near}");
            }
        }
        var end = Crime.File(w, caseId);
        var custodies = w.Life.Crime.Custody.Where(c => c.CaseId == caseId).ToList();
        int wrongArrests = custodies.Where(c => c.Who != doer).Select(c => c.Who).Distinct().Count();
        int totalArrests = custodies.Select(c => c.Who).Distinct().Count();
        string outcome = end?.Hearing is { } h
            ? (h.Who == doer ? "right" : "wrong") + (h.Guilty == true ? "-solved" : h.Guilty == false ? "-acquitted" : "-held")
            : end?.State ?? "missing";
        return $"{outcome}:{wrongArrests}/{totalArrests}:{(solvedAt >= 0 ? solvedAt : -1):F2}:{blocked}";
    }

    static void RunHasty(World w, Agent a, CaseFile f)
    {
        bool Try(string task, string target = "", string topic = "saw") =>
            Investigation.Start(w, a, f.Id, task, target, topic, task == "ask" ? "firm" : "calm") == null;
        if (f.State != "open") return;
        if (f.Lead != a.Id && Try("take")) return;
        foreach (var who in f.Clues.Select(c => c.Points).OfType<string>()
                     .Concat(f.Statements.Where(s => s.Topic == "confess").Select(s => s.Who)).Distinct())
            if (who != a.Id && who != f.Victim && !f.Suspects.Any(s => s.Who == who) && Try("name", who)) return;
        foreach (var row in f.Suspects)
            if (row.State == "named" && row.Weight.MayArrest && !row.Weight.Vouched &&
                !(f.Hearing is { Guilty: false } h && h.Who == row.Who && h.Proof >= row.Weight.Total) &&
                Try("arrest", row.Who)) return;
        foreach (var person in PoliceRound.Contacts(w, a, f).Take(5))
            foreach (var topic in new[] { "saw", "heard" })
                if (!f.Statements.Any(s => s.Who == person.Who && s.Topic == topic) && Try("ask", person.Who, topic)) return;
        foreach (var spot in Detecting.Spots(w, f.Id).Take(4))
            if (spot.Done < 1 && Try("search", spot.Id)) return;
        foreach (var sample in f.Clues)
            if (sample.NeedsLab && Try("lab", sample.Id)) return;
    }

    [Fact]
    public void Critic_SmallCasesFairnessAndClueTruth()
    {
        if (Environment.GetEnvironmentVariable("CRITIC_SMALL") is not { Length: > 0 } cfg) return;
        var parts = cfg.Split(' ');
        int startSeed = int.Parse(parts[0]), count = int.Parse(parts[1]);
        string mode = parts.Length > 2 ? parts[2] : "player";

        int totalCases = 0, settledRight = 0, settledWrong = 0, returned = 0, unsolved = 0, truthErrors = 0;
        var byKind = new Dictionary<string, int>();

        for (int seed = startSeed; seed < startSeed + count; seed++)
        {
            BuildLife.ResetPublished();
            var w = CrimeSample.NewGame(seed, null);
            Life.Ensure(w);
            // Keep Dark = everyone for half, off for half
            if (seed % 2 == 0) Crime.SetDark(w, "off");
            var me = w.Agents.First(a => a.Role == "player");
            if (mode == "player")
            {
                PoliceDay.Register(w);
                Careers.TakeOn(w, me, Careers.Police);
                Careers.StepUp(w, me);
            }
            w.Clock.TimeScale = Time.PACE_SCALE[3];
            double end = Life.Now(w) + 28 * 1440;
            double came = -1;
            var seenCases = new Dictionary<string, Case>();
            while (Life.Now(w) < end)
            {
                SimLoop.Simulate(w, 0.5);
                foreach (var item in w.Life!.Crime!.Cases.Where(c => !Crime.IsDark(c.Kind)))
                    seenCases[item.Id] = item;
                if (mode == "player" && w.Agents.FirstOrDefault(a => a.Role == "player") is { } cur)
                {
                    me = cur;
                    if (w.Clock.Minute is >= 480 and < 500 && came != w.Clock.Day && Commute.Today(w, me) != null)
                    {
                        came = w.Clock.Day;
                        Actions.CancelAction(w, me);
                        (me.X, me.Z, me.Story) = (Station.Site.UseX, Station.Site.UseZ, 0);
                        Actions.AttendWork(w, me, Station.Id, "follow");
                    }
                    if (me.Action is { Type: "shift", WorkplaceId: Station.Id, PoliceOrder: null, Waypoints: null })
                        foreach (var file in Crime.Files(w).Where(f => !Crime.IsDark(f.Kind)))
                            if (SmallWork.Decide(w, me, file)) break;
                }
            }
            foreach (var item in seenCases.Values)
            {
                totalCases++;
                byKind[item.Kind] = byKind.GetValueOrDefault(item.Kind) + 1;
                if (item.Kind == "lost") { if (item.Settled == "returned") returned++; else unsolved++; }
                else if (item.Suspects.FirstOrDefault(s => s.State == "guilty") is { } g)
                {
                    if (g.Who == item.Doer) settledRight++;
                    else { settledWrong++; Console.WriteLine($"SMALL_WRONG seed={seed} kind={item.Kind} doer={item.Doer} settled={g.Who} how={item.Settled}"); }
                }
                else unsolved++;

                // Check clue truth for every found clue in this small case
                foreach (var clue in w.Life!.Crime!.Clues.Where(c => c.CaseId == item.Id && c.State == "found"))
                {
                    // Dealer's book clue on theft: was the item actually sold/transferred to Doer?
                    if (clue.Kind == "bought" && item.Kind == "theft" && clue.Points != item.Doer)
                    { truthErrors++; Console.WriteLine($"CLUE_FALSE seed={seed} {item.Id} bought points={clue.Points} doer={item.Doer}"); }
                    // Witness who says "was here" must match Stays
                    if (clue.Source == "sight" && clue.Text.Contains(" was here at about ") && clue.Points != null)
                    {
                        bool stayed = item.Stays.Any(st => st.Who == clue.Points && st.Place == item.Place);
                        if (!stayed) { truthErrors++; Console.WriteLine($"CLUE_FALSE seed={seed} {item.Id} sight '{clue.Text}' not in Stays"); }
                    }
                    // No child as holder or points
                    if (Crime.Find(w, clue.Holder) is { } h && !Grown.Is(h)) { truthErrors++; Console.WriteLine($"CLUE_CHILD seed={seed} {item.Id} holder={clue.Holder}"); }
                    if (Crime.Find(w, clue.Points) is { } pt && !Grown.Is(pt)) { truthErrors++; Console.WriteLine($"CLUE_CHILD seed={seed} {item.Id} points={clue.Points}"); }
                }
            }
        }
        Console.WriteLine($"SMALL_SUMMARY mode={mode} seeds={startSeed}..{startSeed + count - 1} total={totalCases} right={settledRight} wrong={settledWrong} returned={returned} unsolved={unsolved} truthErrors={truthErrors} kinds={string.Join(",", byKind.Select(kv => $"{kv.Key}:{kv.Value}"))}");
        Assert.Equal(0, settledWrong);
        Assert.Equal(0, truthErrors);
    }

    // =========================================================================
    // 7. ORDINARY GAMES WITHOUT STAGING (28d, 112d, AND PLAYER-WANTS)
    // =========================================================================

    [Fact]
    public void Critic_OrdinaryGamesUnstaged()
    {
        if (Environment.GetEnvironmentVariable("CRITIC_ORDINARY") is not { Length: > 0 } cfg) return;
        var parts = cfg.Split(' ');
        int startSeed = int.Parse(parts[0]), count = int.Parse(parts[1]), days = int.Parse(parts[2]);

        for (int seed = startSeed; seed < startSeed + count; seed++)
        {
            BuildLife.ResetPublished();
            var w = CrimeSample.NewGame(seed, null); // Exact new game: Dark=everyone, Petty=true, zero staging!
            w.Clock.TimeScale = Time.PACE_SCALE[3];
            double end = Life.Now(w) + days * 1440;
            int maxGrudges = 0, swornEver = 0;
            var planIds = new HashSet<string>();
            var planEnds = new Dictionary<string, int>();
            var darkCaseKinds = new Dictionary<string, int>();
            int darkSolvedRight = 0, darkSolvedWrong = 0, darkOpenOrCold = 0, smallTotal = 0, smallWrong = 0;
            var invariantErrors = new List<string>();
            double nextCheck = Life.Now(w);

            while (Life.Now(w) < end)
            {
                SimLoop.Simulate(w, 1);
                if (Life.Now(w) < nextCheck) continue;
                nextCheck = Life.Now(w) + 60;
                var st = w.Life!.Crime!;
                maxGrudges = Math.Max(maxGrudges, st.Grudges.Count);
                swornEver = Math.Max(swornEver, w.Life.Bonds.Count(b => b.Sworn != null));
                foreach (var p in st.Plans)
                    if (p.State == "over" && planIds.Add(p.Id))
                        planEnds[p.End ?? "?"] = planEnds.GetValueOrDefault(p.End ?? "?") + 1;
                // Check hard invariants continuously
                foreach (var home in w.Households)
                    if (home.MemberIds.Count > 0 && Family.GrownAt(w, home.Id).Count == 0 &&
                        (w.Agents.Any(a => a.HouseholdId == home.Id && !Grown.Is(a)) || Family.InfantsAt(w, home.Id).Any()))
                        invariantErrors.Add($"d{w.Clock.Day:0}:childAlone:{home.Id}");
                if (!w.Agents.Any(a => a.Role == "player")) invariantErrors.Add($"d{w.Clock.Day:0}:noPlayer");
            }
            var finalState = w.Life!.Crime!;
            foreach (var p in finalState.Plans)
                if (p.State != "over") planEnds["active:" + p.State] = planEnds.GetValueOrDefault("active:" + p.State) + 1;
            foreach (var c in finalState.Cases)
            {
                if (Crime.IsDark(c.Kind))
                {
                    darkCaseKinds[c.Kind] = darkCaseKinds.GetValueOrDefault(c.Kind) + 1;
                    if (c.State == "solved" && c.Hearing != null)
                    {
                        if (c.Hearing.Who == c.Doer) darkSolvedRight++; else darkSolvedWrong++;
                    }
                    else if (c.State is "open" or "cold" or "charged") darkOpenOrCold++;
                }
                else
                {
                    smallTotal++;
                    if (c.Kind != "lost" && c.Suspects.FirstOrDefault(s => s.State == "guilty") is { } g && g.Who != c.Doer) smallWrong++;
                }
            }
            Console.WriteLine($"ORDINARY seed={seed} days={days} pop={w.Agents.Count} grown={w.Agents.Count(Grown.Is)} maxGrudges={maxGrudges} swornPeak={swornEver} plans={planIds.Count} ends={string.Join(",", planEnds.Select(kv => $"{kv.Key}:{kv.Value}"))} dark={string.Join(",", darkCaseKinds.Select(kv => $"{kv.Key}:{kv.Value}"))} right={darkSolvedRight} wrong={darkSolvedWrong} open={darkOpenOrCold} small={smallTotal} smallWrong={smallWrong} invErr={invariantErrors.Count} {string.Join(";", invariantErrors.Take(3))}");
        }
    }

    [Fact]
    public void Critic_PlayerWantsToKill_Unstaged()
    {
        if (Environment.GetEnvironmentVariable("CRITIC_PLAYER_KILL") is not { Length: > 0 } cfg) return;
        var parts = cfg.Split(' ').Select(int.Parse).ToArray();
        int startSeed = parts[0], count = parts[1];

        int couldTemper = 0, reachedThoughts = 0, beganPlan = 0, reachedReady = 0, reachedDeed = 0, killed = 0, attempted = 0, caught = 0;

        for (int seed = startSeed; seed < startSeed + count; seed++)
        {
            BuildLife.ResetPublished();
            var w = CrimeSample.NewGame(seed, null); // Unstaged ordinary new game!
            var me = w.Agents.First(a => a.Role == "player");
            // Pick a target: grown adult in another household, not an only carer
            var target = w.Agents.FirstOrDefault(a => a.Id != me.Id && Grown.Is(a) && a.HouseholdId != me.HouseholdId && !Plots.OnlyCarer(w, a));
            if (target == null) continue;
            double temper = Brooding.Temper(me, "feud");
            if (temper > 0.3) couldTemper++;
            string outcome = temper <= 0.3 ? $"temper-blocked({temper:F2}:{string.Join("+", me.Life!.Traits!)})" : "never-thoughts";

            w.Clock.TimeScale = Time.PACE_SCALE[3];
            double end = Life.Now(w) + 35 * 1440;
            Plan? plan = null;
            bool sawThoughts = false, wasReady = false;
            double nextProvoke = Life.Now(w);
            double nextStepTry = Life.Now(w);

            while (Life.Now(w) < end && temper > 0.3)
            {
                SimLoop.Simulate(w, 0.5);
                if (!w.Agents.Contains(me) || !w.Agents.Contains(target)) break;
                double now = Life.Now(w);
                // Phase 1: before plan begins, player deliberately provokes target using real in-game "insult" / "argue"
                if (plan == null)
                {
                    if (PlotCards.Thoughts(w, me).Any(t => t.Target == target.Id))
                    {
                        if (!sawThoughts) { sawThoughts = true; reachedThoughts++; }
                        var (p, why) = Plots.Begin(w, me, target);
                        if (p != null) { plan = p; beganPlan++; outcome = "planning"; }
                    }
                    else if (now >= nextProvoke && w.Clock.Minute is >= 9 * 60 and <= 20 * 60 && Plots.Free(w, me) && SocialModel.PostureOf(target) != "sleep")
                    {
                        nextProvoke = now + 240;
                        // Walk next to target and perform a real social insult/argue (just as a player clicking the social menu would)
                        (me.X, me.Z, me.Story) = (target.X + 0.8, target.Z, target.Story);
                        var menu = SocialOffers.SocialMenuOf(w, me, target);
                        var hostile = menu.Offers.FirstOrDefault(o => o.Id == "argue") ?? menu.Offers.FirstOrDefault(o => o.Id == "insult");
                        if (hostile != null) SocialOffers.PerformSocial(w, me, target, hostile.Id, ordered: true);
                    }
                }
                else if (plan.State == "planning" && plan.Errand == null && now >= nextStepTry && Plots.Free(w, me))
                {
                    nextStepTry = now + 60;
                    var card = PlotCards.Of(w, me);
                    var nextChoice = card?.Choices.FirstOrDefault(c => c.Not == null && (c.Step != "way" || c.Way is "candlestick" or "dark"));
                    if (nextChoice != null)
                        PlotCards.Do(w, me, nextChoice.Step, nextChoice.Way);
                    else if (card?.Choices.Any(c => c.Step == "way" && c.Not != null && c.Not.Contains("Go home first")) == true)
                    {
                        var door = Commute.HomeDoor(me);
                        Actions.QueueWalk(w, me, door.X, door.Z, 0);
                    }
                }
                else if (plan.State == "ready")
                {
                    if (!wasReady) { wasReady = true; reachedReady++; outcome = "ready"; }
                }
                else if (plan.State == "over")
                {
                    outcome = $"end:{plan.End}";
                    if (plan.End is "killing" or "attempt")
                    {
                        reachedDeed++;
                        if (plan.End == "killing") killed++; else attempted++;
                    }
                    break;
                }
            }
            if (plan?.CaseId is { } cid)
            {
                // Run 10 more days to see if caught
                AdvanceMinutes(w, 10 * 1440, 1);
                var item = Crime.CaseOf(w, cid);
                if (item?.State == "solved" && item.Hearing?.Who == me.Id) caught++;
                outcome += $"|case:{item?.State}";
            }
            Console.WriteLine($"PLAYER_KILL seed={seed} me={me.Id}({string.Join("+", me.Life!.Traits!)}) target={target.Id} temper={temper:F2} outcome={outcome} heat={Brooding.HeatOf(w, me, target.Id):F0}");
        }
        Console.WriteLine($"PLAYER_KILL_SUMMARY seeds={startSeed}..{startSeed + count - 1} temperOk={couldTemper}/{count} thoughts={reachedThoughts} began={beganPlan} ready={reachedReady} deed={reachedDeed} killed={killed} attempt={attempted} caught={caught}");
    }
}
