using System; using System.Linq; using System.Collections.Generic; using System.Text; using Hearth.Core.Sim; using Xunit;
namespace Hearth.Core.Tests.Sim;
public class ZzUse {
 static string Say(World w, Agent a)=>FormattableString.Invariant($"{Time.FormatClock(w.Clock.Minute)} ({a.X:0.00},{a.Z:0.00},s{a.Story ?? 0}) ")+string.Join(" + ",Channels.RunningActivities(a).Select(q=>FormattableString.Invariant($"{q.Type}/{q.Label}{q.ObjectId}/next {q.Next?.Type} {q.Next?.Label} {q.Next?.ObjectId}{q.Next?.PartnerId}/stuck {q.Stuck:0.0}/way {string.Join(" ",(q.Waypoints??new()).Take(3).Select(p=>FormattableString.Invariant($"{p.X:0.00},{p.Z:0.00}")))}")));
 [Fact] public void Uses() {
  var o=new StringBuilder(); var all=0; var per=new List<string>();
  foreach(var seed in new[]{7,1001,1002,1003,1004,1005,1006,1007,1008,1009,1010,1011}){
   var w=Worlds.CreateLane(seed); Town.SetSeasonDays(w,3); var start=w.Clock.Day; var step=1/Time.DEFAULT_TIMESCALE; var n=0; var past=w.Agents.ToDictionary(a=>a.Id,_=>new Queue<string>());
   while(w.Clock.Day<start+14){ SimLoop.Simulate(w,step);
    foreach(var a in w.Agents){ if(!past.TryGetValue(a.Id,out var q)) past[a.Id]=q=new(); q.Enqueue(Say(w,a)); if(q.Count>24) q.Dequeue(); }
    var u=Headway.UsesOf(w); while(n<u.Count){ var x=u[n++]; all++; o.AppendLine($"U {seed} {x}"); var me=w.Agents.FirstOrDefault(a=>x.ToString().Contains(" "+a.Id+" let go")); if(me==null) continue;
      foreach(var p in past[me.Id].Where((_,i)=>i%3==2)) o.AppendLine("U    "+p);
      foreach(var b in w.Agents.Where(b=>b!=me&&Math.Abs(b.X-me.X)+Math.Abs(b.Z-me.Z)<2.5)) o.AppendLine($"U    near {b.Id} {Say(w,b)}"); } }
   per.Add($"{seed}:{n}"); }
  Assert.Fail("\nU ALL "+all+" ["+string.Join(" ",per)+"]\n"+o); } }
