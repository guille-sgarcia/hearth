using Hearth.Core.Sim;
using Hearth.Core.Building;
using Act=Hearth.Core.Sim.Action;
string Desc(Agent a) {
 Act? p = a.Channels?.Posture ?? a.Action;
 return $"{a.Id}({a.X:F3},{a.Z:F3}) {p?.Type} {p?.Next?.Label ?? p?.Next?.ObjectId ?? p?.Next?.PartnerId ?? p?.Next?.Type} {(p?.Waypoints is { Count: >0 } way ? $"-> {way[0].X:F3},{way[0].Z:F3} end {way[^1].X:F2},{way[^1].Z:F2} n{way.Count}" : "")}";
}
foreach(var seed in args.Skip(1).Select(int.Parse)){
 BuildLife.ResetPublished();
 Occupy.SetWalkField(null);
 var w=Worlds.CreateLane(seed);
 BuildLife.PublishHousehold(w);
 w.Clock.TimeScale=Time.PACE_SCALE[3];
 var log=new Queue<string>();
 var events=new List<string>();
 int n=0;
 for(int i=0;i<5*1440/.45;i++){
   SimLoop.Simulate(w,.05);
   foreach(var a in w.Agents){
    if(a.Life?.Walk is not {} watch) continue;
    if(watch.Lost<1 && watch.Pressed<2 && !(seed==5&&a.Id=="hugo"&&w.Clock.Day==3&&w.Clock.Minute>1065&&w.Clock.Minute<1110))continue;
    var act=a.Channels?.Posture??a.Action;
    if(seed==5 && a.Id=="hugo" && w.Clock.Day==3 && w.Clock.Minute>1065 && w.Clock.Minute<1110){
      var item=w.Town!.Events.FirstOrDefault(e=>e.Kind=="music"&&e.Day==3);
      if(item!=null){
        var s=Happenings.SpotFor(w,item,a);
        var info=string.Join(" ",w.Agents.Where(b=>b!=a && Math.Abs(b.X-s.X)<4 && Math.Abs(b.Z-s.Z)<4).Select(b=>$"{b.Id}({b.X:F2},{b.Z:F2})"));
        events.Add($"{w.Clock.Minute:F2} {Desc(a)} nextThink {a.ThinkAt-4320:F2} target {s.X:F2},{s.Z:F2} action {act?.GetHashCode()} nearby {info}");
      }
    }
    var near=string.Join(" | ",w.Agents.Where(b=>a!=b&&Math.Abs(a.X-b.X)<3 && Math.Abs(a.Z-b.Z)<3).Select(Desc));
    log.Enqueue($"{w.Clock.Day}/{w.Clock.Minute:F2} {Desc(a)} [{watch.Left:F2} lost{watch.Lost} stuck{act?.Stuck} plan{act?.Replans}] {near}");
    if(log.Count>500)log.Dequeue();
   }
   foreach(var use in Headway.UsesOf(w).Skip(n)){
    ++n;
    Console.WriteLine($"seed {seed} {use}");
    File.WriteAllLines(Path.Combine(args[0],$"seed{seed}-{n}.txt"),log);
   }
 }
 if(events.Count>0)File.WriteAllLines(Path.Combine(args[0],"hugo.txt"),events);
 Console.WriteLine($"done {seed} {n}");
}
