// Generate read-only HUD snapshots from the integrated crime and station rules. Never linked into the game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Hearth.Core.Sim;
using Hearth.Core.Tests.Sim;
using Hearth.Hud;

var views = new Dictionary<string, JusticePage>();
void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
JusticePage Capture(World world, Agent player, JusticeRoute route, string? key = null)
{
    JusticeData.Apply(world, player, route, null);
    var page = JusticeData.Read(world, player)?.Page ?? throw new Exception($"Missing {route}");
    views.Add(key ?? route.Page, page);
    Console.WriteLine($"{page.Title}: {page.Head}, {page.Meter}, {page.Lines.Count} rows");
    return page;
}

// CrimePathTests.ThePlayerPlansStepByStepAndCanLetItGo and WhoeverIsMeantCanLockUpTellThePoliceOrMakePeace.
var lane = CrimeSample.Lane();
var me = CrimeSample.P(lane, "maren");
var target = CrimeSample.P(lane, "hugo");
void PlayAs(Agent who)
{
    foreach (var agent in lane.Agents) agent.Role = agent == who ? "player" : "resident";
}
PlayAs(me);
me.Life!.Traits = ["grudge-holder", "hot-headed"];
foreach (var (a, b) in new[] { (me, target), (target, me) })
{
    var row = SocialModel.Feelings(lane, a.Id, b.Id);
    (row.Resentment, row.Friendship, row.Trust, row.Familiarity) = (88, 4, 4, 60);
}
var (lo, hi) = Relationships.PairKey(me.Id, target.Id);
var bond = Life.BondOf(lane, lo, hi);
if (bond == null) lane.Life!.Bonds.Add(bond = new PairBond { A = lo, B = hi, Stage = "acquaintance" });
(bond.Feud, bond.EnemiesSince) = ("enemies", Life.Now(lane) - 21 * 1440);
Crime.SetDark(lane, "mine");
Check(PlotCards.Thoughts(lane, me).Any(t => t.Target == target.Id), "No recorded motive");
JusticeData.Apply(lane, me, new("plan"), new("begin", target.Id));
lane.Clock.Day++;
lane.Clock.Minute = 18 * 60;
(me.Needs.Hunger, me.Needs.Energy) = (80, 80);
var home = Commute.HomeDoor(me);
Actions.CancelAction(lane, me);
(me.X, me.Z, me.Story) = (home.X, home.Z, 0);
var why = JusticeData.Apply(lane, me, new("step", Detail: "habits"), new("step", "habits"));
Check(why == null, why ?? "");
lane.Clock.TimeScale = Time.PACE_SCALE[3];
for (int i = 0; i < 500 && PlotCards.Of(lane, me)?.Doing == true; i++) SimLoop.Simulate(lane, 1);
var card = Capture(lane, me, new("plan"));
Check(card.Share == PlotCards.Of(lane, me)!.Risk, "Wrong risk");
Capture(lane, me, new("risk"));
foreach (var route in card.Lines.Select(l => l.Open).OfType<JusticeRoute>())
{
    JusticeData.Apply(lane, me, route, null);
    Check(JusticeData.Read(lane, me)?.Page?.Foot.Any(l => l.Send?.Verb == "drop") == true, "Missing exit from step");
}
PlayAs(target);
Danger.Give(lane, Plots.PlanOf(lane, me.Id)!, "watched", "Maren stood across the way for a good while, watching the house", null);
Capture(lane, target, new("warning"));
JusticeData.Apply(lane, target, new("warning"), new("lock"));
Check(Danger.Locked(lane, target.HouseholdId), "Lock failed");
PlayAs(me);
JusticeData.Apply(lane, me, new("risk"), new("drop"));
Check(PlotCards.Of(lane, me) == null, "Give it up failed");
JusticeData.Apply(lane, me, null, new("dark", "off"));
JusticeData.Apply(lane, me, null, new("petty", "on"));
var options = JusticeData.Read(lane, me)!;
Check(!options.Plan && !options.Warning && options.Options == new StoryOptions("off", true), "Switches not independent");

var w = CrimeSample.Lane();
var officer = CrimeSample.P(w, "mira");
Careers.TakeOn(w, officer, Careers.Police);
for (int i = 0; i < 3; i++) Check(Careers.StepUp(w, officer), "No promotion");
var id = CrimeSample.Stage(w).Id;
w.Clock.Minute = 12 * 60;
Shift.BeginShift(officer, Station.Id, w);
Careers.SetWay(w, officer, "steady");
var desk = Capture(w, officer, new("desk"));
Check(desk.Assignment?.Text == JusticeData.Own && desk.Assignment.Send != null, "Own duties not selected");
var change = desk.Assignment!.Send;
Check(JusticeData.Apply(w, officer, desk.Route, change) == null, "Cannot help");
var helping = JusticeData.Read(w, officer)!.Page!.Assignment;
Check(helping?.Text == JusticeData.Help && officer.Life?.Work?.Way == "help", "Wrong duty selected");
Check(JusticeData.Apply(w, officer, desk.Route, change) != null && officer.Life?.Work?.Way == "help", "Duplicate press reversed duty");
Check(JusticeData.Apply(w, officer, desk.Route, helping!.Send) == null && officer.Life?.Work?.Way == null, "Cannot resume duties");
Skills.Practice(officer, "fitness", 20);
var rank = Capture(w, officer, new("career"));
Check(rank.Lines.Any(l => l.Text == $"Logic {Skills.Level(officer, "logic")} of 4"), "Missing skill progress");
Check(rank.Lines.Last().Icon == "check-circle" &&
    rank.Lines.SkipWhile(l => l.Icon != "check-circle").All(l => l.Icon == "check-circle"), "Completed conditions out of order");
Capture(w, officer, new("files"));
var search = Capture(w, officer, new("search", id));
Check(search.Lines.Select(l => l.Send?.Target).SequenceEqual(Detecting.Spots(w, id).Select(s => s.Id)), "Incomplete scene search");
Check(Capture(w, officer, new("clues", id), "empty").Lines.Count == 1, "Unfound evidence visible");
var spot = Detecting.Spots(w, id).First();
(officer.X, officer.Z) = (spot.X, spot.Z);
Check(JusticeData.Apply(w, officer, new("search", id), new("search", spot.Id)) == null, "Search refused");
Investigation.Advance(w, officer, officer.Action!, 25);
var sample = Crime.File(w, id)!.Clues.Single();
Check(sample.NeedsLab && sample.Points == null, "Sample already identified");
JusticeData.Apply(w, officer, new("clues", id), null);
var unread = JusticeData.Read(w, officer)!.Page!;
Check(unread.Lines.First().Person == null && unread.Lines.First().Note.EndsWith("Needs the lab"), "Lab result shown early");
var lab = Station.Lab(w);
(officer.X, officer.Z) = (lab.X, lab.Z);
Check(JusticeData.Apply(w, officer, new("clues", id), new("lab", sample.Id)) == null, "Lab refused");
Investigation.Advance(w, officer, officer.Action!, 30);
var suspect = Crime.File(w, id)!.Clues.Single().Points ?? throw new Exception("Lab did not identify the sample");
var person = CrimeSample.P(w, suspect);
Detecting.Name(w, id, suspect, officer.Id);
var weak = Capture(w, officer, new("person", id, suspect), "thin");
var early = Law.Weigh(w, id, suspect);
Check(!early.Holds && weak.CourtMark == Law.PROVED / 100 && weak.Advice.Contains(early.Lacks.First()), "Missing court shortfall");
// Use the officer's actual interview clock, not a made-up duration for the person being questioned.
(officer.X, officer.Z) = (person.X, person.Z);
var question = new JusticeRoute("way", id, suspect, "saw");
Check(JusticeData.Apply(w, officer, question, new("ask", suspect, "calm", "saw")) == null, "Interview refused");
var minutes = officer.Action!.PoliceOrder!.Left;
Capture(w, person, new("custody"), "question");
Investigation.Advance(w, officer, officer.Action, minutes);
foreach (var (who, topic) in new[] { (CrimeSample.NEIGHBOUR, "saw"), (CrimeSample.HEARER, "heard") })
    Detecting.Ask(w, id, who, officer.Id, topic, "calm", 1);
foreach (var page in new[] { "case", "clues", "people", "statements", "ask" }) Capture(w, officer, new(page, id));
var evidence = Capture(w, officer, new("person", id, suspect));
var charge = Capture(w, officer, new("charge", id, suspect));
var verdict = Duties.DutyViewOf(w, Station.Id)!.Choices.Single(c => c.Id == $"arrest|{id}|{suspect}").Detail;
Check(Law.Weigh(w, id, suspect).Holds && evidence.Advice == verdict && charge.Advice == verdict &&
    evidence.CourtMark == Law.PROVED / 100 && charge.CourtMark == evidence.CourtMark, "Hearing advice disagrees with station");
Check(Law.Weigh(w, id, suspect).MayArrest, "Insufficient evidence");
(officer.X, officer.Z) = (person.X, person.Z);
Check(JusticeData.Apply(w, officer, new("charge", id, suspect), new("arrest", suspect)) == null, "Arrest refused");
Investigation.Advance(w, officer, officer.Action!, 5);
Capture(w, person, new("custody"), "held");
var hearing = Law.CustodyOf(w, suspect)!.Until;
w.Clock.Day = Math.Floor(hearing / 1440);
w.Clock.Minute = hearing % 1440;
Law.Tick(w, Crime.StateOf(w), hearing);
Check(Law.CustodyOf(w, suspect)?.State == "jail", "No sentence");
Capture(w, person, new("custody"), "jail");
Check(JusticeData.Apply(w, person, new("custody"), new("jail", "work")) == null && Jail.Card(w, suspect)?.Way == "work", "Missing jail action");
File.WriteAllText(args.Single(), JsonSerializer.Serialize(views));
