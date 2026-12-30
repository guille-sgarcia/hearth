using Hearth.Core.Sim;
using Hearth.Core.Building;
using V=Hearth.Core.Building.Validate;
using System.Diagnostics;
const string lot="alder-house";
foreach(var key in args.Skip(1)){
 var parts=key.Split('-');var id=parts[1];var seed=int.Parse(parts[0]);var kind=parts[2];
 var sw=Stopwatch.StartNew();
 BuildLife.ResetPublished();Occupy.SetWalkField(null);
 var w=Worlds.CreateLane(seed);
 var p=w.Agents.Single(a=>a.Id==id);
 var h=p.HouseholdId!;
 HomeHousing.SwitchHousehold(w,h);
 if(p.Role!="player"){
   w.Agents.Single(a=>a.Role=="player").Role="resident";p.Role="player";Actions.CancelAction(w,p);p.Queue=null;
 }
 BuildLife.PublishHousehold(w);
 for(int k=0;k<40;k++)SimLoop.Simulate(w,.05);
 if(kind!="lane"){
  var money=w.Economy.Households.Single(e=>e.Id==h).Marks;
  if(money<40)BuildLife.RefundPurse(w,40-money);
  if(!HomePlots.Buy(w,h,lot).Ok)throw new Exception("buy");
  var m=BuildLife.OpenHome(w,lot).Value;
  if(kind=="hut"){
    m=V.TryAddRoom(m,"main",new(38,-22),new(46,-14)).Value;
    m=V.TryAddOpening(m,new Opening{Id="front",WallId="main-north",Along=3.4,Kind="door",Width=1.2,Height=2.05}).Value;
    foreach(var (item,dx) in new[]{("bed",-2.1),("fridge",.7),("toilet",2.7)}){
      var e=Catalog.ShelfEntry(item)!;
      m=V.TryAddFurniture(m,new FurniturePiece{Id=item,Kind=e.Kind!,Catalog=e.Catalog,Footprint=e.Footprint!,Position=new(42+dx,-20.5)}).Value;
    }
  }else{
    var session=new BuildingSession("lane",m);
    if(!Play.ApplyEdit(session,StarterHome.Build(m),BuildLife.PursePort(w)).Ok)throw new Exception("cottage");
    m=session.Model;
  }
  w.Building=m;w.BuildRevision++;BuildLife.PublishHousehold(w);
  var move=HomeHousing.MoveHome(w,h,lot);
  if(!move.Ok)throw new Exception(move.Reason);
 }
 if(kind=="bench"){
  var f=w.Objects.First(a=>a.ChunkId==lot && (a.Fixture=="larder"||a.Kind=="fridge"));
  var starts=(from x in Enumerable.Range(0,20) from z in Enumerable.Range(0,7) select (X:80+x*3.0,Z:-8+z*2.0)).ToArray();
  int invalid=0;foreach(var pt in starts)if(Grid.BodyBlocked(pt.X,pt.Z))invalid++;
  Console.WriteLine($"goal {f.UseX} {f.UseZ} invalid {invalid}");
  for(int b=0;b<3;b++){
   List<double> times=new();int fail=0;
   foreach(var pt in starts){
    var ts=Stopwatch.GetTimestamp();var path=Grid.FindPath(pt.X,pt.Z,f.UseX,f.UseZ,0,null,true);
    times.Add(Stopwatch.GetElapsedTime(ts).TotalMilliseconds);if(path==null)fail++;
   }
   Console.WriteLine($"benchmark pass {b} fail {fail} mean {times.Average():F3} max {times.Max():F3} p95 {times.Order().ElementAt(132):F3}");
  }
  Console.WriteLine($"done {key}");continue;
 }
 w.Clock.TimeScale=Time.PACE_SCALE[3];
 var days=new HashSet<double>();
 double hunger=100,energy=100,wash=100;
 var trace=new List<string>();string? prev=null;
 for(int i=0;i<14*1440/.45;i++){
  SimLoop.Simulate(w,.05);
  var a=p.Channels?.Posture??p.Action;
  if(a?.Type=="shift"||p.Action?.Type=="shift")days.Add(w.Clock.Day);
  hunger=Math.Min(hunger,p.Needs.Hunger);energy=Math.Min(energy,p.Needs.Energy);
  var hy=Needs.MotiveLevelsOf(p).Hygiene;wash=Math.Min(wash,hy);
  var what=$"{a?.Type} {a?.Next?.Type} {a?.Next?.ObjectId} {a?.Next?.Label}";
  if(prev!=what || i%120==0){
   if(trace.Count<12000)trace.Add($"{w.Clock.Day} {w.Clock.Minute,5:F0} {p.X,6:F2} {p.Z,6:F2} {p.Needs.Hunger,4:F0} {p.Needs.Energy,4:F0} {hy,4:F0} {what}");prev=what;
  }
 }
 if(seed==1||hunger==0||energy==0||wash==0||days.Count<7)File.WriteAllLines(Path.Combine(args[0],key+".txt"),trace);
 Console.WriteLine($"done {key} {hunger:R} {energy:R} {wash:R} {days.Count} {Headway.UsesOf(w).Count} {sw.Elapsed.TotalSeconds:F1}");
}
