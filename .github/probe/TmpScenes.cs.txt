using System; using System.IO; using System.Linq; using BuildLife = Hearth.Core.Sim.BuildLife; using Hearth.Core.Building; using Hearth.Core.Menu; using Hearth.Core.Sim; using Xunit;
using Layout = Hearth.Core.Sim.Layout; namespace Hearth.Core.Tests.Sim;
[Collection("Walk field")]
public class TmpScenes {
  static string Root = "/tmp/hh/saves0";
  static void Keep(World w, string id) { new SaveSlots(Root).Write(id, SaveFormat.SaveWorld(w, "x"), SaveSlots.Describe(w)); Console.WriteLine($"OUT kept {id} day {w.Clock.Day} {w.Clock.Minute:0}"); }
  static World New(string play, double minute) { BuildLife.ResetPublished(); var w = NewGames.Begin(71001, null); Life.Ensure(w); PoliceDay.Register(w); CrimePathTests.MakePlayer(w, play); foreach (var a in w.Agents) { Actions.CancelAction(w, a); a.Carried = null; } w.Clock.Day += 1; w.Clock.Minute = minute; return w; }
  static Agent P(World w, string id) => w.Agents.First(a => a.Id == id);
  static void At(World w, string id, double x, double z, double story = 0) { var a = P(w, id); (a.X, a.Z, a.Story) = (x, z, story); }
  static Case Kill(World w, string place, double x, double z, double story, double hoursAgo) { var c = Crime.Happened(w, "killing", place, x, z, story, "hugo", "soren", null, Life.Now(w) - hoursAgo*60 - 30); c.State = "open"; c.Found = Life.Now(w) - hoursAgo*60; c.FoundBy="nia"; return c; }
  static void Rank(World w, string id) { Careers.TakeOn(w, P(w,id), Careers.Police); while (Life.JobStep(w,id) < 3 && Life.Promote(w, P(w,id), false)) {} }
  [Fact] public void Go() {
    Directory.CreateDirectory(Root);
    foreach (var s in Occupy.WalkField().Stairs) Console.WriteLine($"OUT stair {s.Position.X:0.0},{s.Position.Z:0.0} {s.FromStory}>{s.ToStory} foot {s.Foot.X:0.0},{s.Foot.Z:0.0} land {s.Land.X:0.0},{s.Land.Z:0.0} rot {s.Rotation:0.00} w {s.Width}");
    foreach (var s in Workplaces.AllSites) Console.WriteLine($"OUT site {s.Id} {s.MinX},{s.MinZ} {s.MaxX},{s.MaxZ} use {s.UseX},{s.UseZ} door {s.DoorX}");
    foreach (var c in Layout.STRUCTURES.Where(s=>s.Kind=="house")) Console.WriteLine($"OUT house {c.Id} {c.MinX},{c.MinZ} {c.MaxX},{c.MaxZ} door {Households.DoorStep(c.Id)}");
    var site = Workplaces.WorkSiteById("clinic")!; double cx=(site.MinX+site.MaxX)/2-1.2, cz=(site.MinZ+site.MaxZ)/2;
    foreach (var (n, h) in new[]{("sheet",1.0),("outline",20.0)}) {
      var w = New("mira", 700); Kill(w,"clinic",cx,cz,0,h); At(w,"mira",site.DoorX, site.OutsideZ-1.2); Keep(w,$"shop-{n}-outside");
      At(w,"mira",site.DoorX, site.MinZ+1.0); Keep(w,$"shop-{n}-inside");
    }
    var o = Layout.STRUCTURES.First(s=>s.Id=="orchard-house"); double ox=(o.MinX+o.MaxX)/2, oz=(o.MinZ+o.MaxZ)/2;
    foreach (var (n,h) in new[]{("sheet",1.0),("outline",20.0)}) {
      var w = New("mira", 700); Kill(w,"orchard-house",ox,oz,0,h); var d=Households.DoorStep("orchard-house")!.Value; At(w,"mira",d.X,d.Z); Keep(w,$"house-{n}-outside"); At(w,"mira",ox+1.6,oz+.8); Keep(w,$"house-{n}-inside");
    }
    { // an officer really climbing
      var w = New("mira", 600); Rank(w,"mira"); w.Clock.TimeScale = Time.PACE_SCALE[1]; var me=P(w,"mira");
      var st = Occupy.WalkField().Stairs.First(s=>s.FromStory==0);
      var c = Kill(w, Layout.ChunkContaining(st.Position.X, st.Position.Z)!.Id, st.Land.X, st.Land.Z, 1, 1); c.ReportedBy="nia"; Crime.Lead(w,c.Id,"mira");
      me.Action = new Hearth.Core.Sim.Action { Type="shift", WorkplaceId=Station.Id, Remaining=400 }; Shift.BeginShift(me, Station.Id, w); At(w,"mira",Station.Site.UseX,Station.Site.UseZ);
      Console.WriteLine("OUT climb "+Investigation.Start(w,me,c.Id,"search",Detecting.Spots(w,c.Id)[0].Id,"saw","calm")+" "+c.Place);
      for (int i=0;i<200000 && !(Occupy.OnStair(new Vec2(me.X,me.Z),me.Story??0)!=null && me.Action?.Waypoints is {Count:>0} rr && rr[0].Story==1 && (me.Story??0)==0 && Occupy.StairVisual(me.X,me.Z,me.Story??0) is double y && y is > 1.45 and < 2.1);i++) SimLoop.Simulate(w,Time.SUBSTEP/2);
      Console.WriteLine($"OUT climb at {me.X:0.00},{me.Z:0.00},{me.Story} y {Occupy.StairVisual(me.X,me.Z,me.Story??0)}"); Keep(w,"stairs");
    }
    { var w = New("mira", 600); Rank(w,"mira"); Rank(w,"jonah"); w.Clock.TimeScale = Time.PACE_SCALE[1];
      var c = Kill(w,"cinder-street",40,-7,0,1); Crime.Lead(w,c.Id,"jonah");
      foreach (var id in new[]{"mira","jonah"}) { Actions.CancelAction(w,P(w,id)); Shift.BeginShift(P(w,id), Station.Id, w); }
      At(w,"jonah",76,-16.5); At(w,"mira",76.6,-16.5); Keep(w,"desk-0");
      Console.WriteLine("OUT desk "+Investigation.Start(w,P(w,"jonah"),c.Id,"search",Detecting.Spots(w,c.Id)[0].Id,"saw","calm"));
      for (int i=0;i<200000 && P(w,"mira").Action?.Waypoints==null;i++) SimLoop.Simulate(w,Time.SUBSTEP/2);
      Console.WriteLine($"OUT desk {P(w,"jonah").X:0.00},{P(w,"jonah").Z:0.00} / {P(w,"mira").X:0.00},{P(w,"mira").Z:0.00}"); Keep(w,"desk-1");
      for (int i=0;i<200000 && P(w,"jonah").X<77.3;i++) SimLoop.Simulate(w,Time.SUBSTEP/2); Keep(w,"desk-2");
    }
    { var w = New("mira", 475); Rank(w,"mira"); At(w,"mira",76,-11.2); w.Clock.TimeScale=Time.PACE_SCALE[1]; Actions.AttendWork(w,P(w,"mira"),Station.Id,"follow"); Console.WriteLine($"OUT uniform {P(w,"mira").Action?.Type}"); Keep(w,"uniform"); }
  }
}
