using System.Text.Json.Nodes;
using Hearth.Core.Sim;
using Hearth.Core.Building;
using V = Hearth.Core.Building.Validate;
using Act = Hearth.Core.Sim.Action;
namespace Critic;
static class Kit
{
    public const string LOT = "alder-house";
    public static double Hyp(double x, double z) => Math.Sqrt(x * x + z * z);
    public static double Marks(World w, string h) => w.Economy.Households.Single(e => e.Id == h).Marks;
    public static void Give(World w, string h, double marks) => w.Economy = w.Economy with { Households = w.Economy.Households.Select(e => e.Id == h ? Hearth.Core.Economy.Money.CreditMarks(e, marks) : e).ToList() };
    public static HouseholdModel Must(BuildingResult<HouseholdModel> r) => r.Ok ? r.Value : throw new Exception(string.Join(";", r.Issues.Select(i => i.Message)));
    public static HouseholdModel Hut(HouseholdModel m)
    {
        m = Must(V.TryAddRoom(m, "main", new(38, -22), new(46, -14)));
        m = Must(V.TryAddOpening(m, new Opening { Id = "front", WallId = "main-north", Along = 3.4, Kind = "door", Width = 1.2, Height = 2.05 }));
        foreach (var (item, dx) in new[] { ("bed", -2.1), ("fridge", .7), ("toilet", 2.7) })
        {
            var e = Catalog.ShelfEntry(item);
            m = Must(V.TryAddFurniture(m, new FurniturePiece { Id = item, Kind = e.Kind, Catalog = e.Catalog, Footprint = e.Footprint, Position = new(42 + dx, -20.5) }));
        }
        return m;
    }
    // Same way of setting up a life as the author's recorder, so that the figures compare.
    public static (World w, Agent p) Start(int seed, string id, string home)
    {
        BuildLife.ResetPublished();
        Occupy.SetWalkField(null);
        var w = Worlds.CreateLane(seed);
        var p = w.Agents.Single(a => a.Id == id);
        var h = p.HouseholdId;
        HomeHousing.SwitchHousehold(w, h);
        if (p.Role != "player")
        {
            w.Agents.Single(a => a.Role == "player").Role = "resident";
            p.Role = "player";
            Actions.CancelAction(w, p);
            p.Queue = null;
        }
        BuildLife.PublishHousehold(w);
        for (int k = 0; k < 40; k++) SimLoop.Simulate(w, .05);
        if (home != "lane")
        {
            var money = Marks(w, h);
            if (money < 40) BuildLife.RefundPurse(w, 40 - money);
            if (!HomePlots.Buy(w, h, LOT).Ok) throw new Exception("buy");
            var m = BuildLife.OpenHome(w, LOT).Value;
            if (home == "hut") m = Hut(m);
            else
            {
                var s = new BuildingSession("lane", m);
                if (!Play.ApplyEdit(s, StarterHome.Build(m), BuildLife.PursePort(w)).Ok) throw new Exception("cottage");
                m = s.Model;
            }
            w.Building = m; w.BuildRevision++;
            BuildLife.PublishHousehold(w);
            var move = HomeHousing.MoveHome(w, h, LOT);
            if (!move.Ok) throw new Exception(move.Reason);
        }
        w.Clock.TimeScale = Time.PACE_SCALE[3];
        return (w, p);
    }
    public static string Say(Act a) => a == null ? "nothing" : $"{a.Type}{(a.Next != null ? ">" + a.Next.Type : "")} {a.Next?.Label ?? a.Label ?? a.Next?.ObjectId ?? a.ObjectId ?? a.Next?.PartnerId ?? a.PartnerId ?? a.Next?.Aim?.Place ?? a.Aim?.Place ?? a.Next?.HostHouseholdId ?? a.EventId} {a.Clip ?? a.Next?.Clip}".Trim();
    public static string T(double m) => $"{Math.Floor(m / 60):00}:{Math.Floor(m % 60):00}";
    // First place two saves differ. Key order and empty lists do not count.
    public static string Diff(string a, string b) => a == b ? null : Diff(JsonNode.Parse(a), JsonNode.Parse(b), "");
    static bool Nil(JsonNode n) => n is null or JsonArray { Count: 0 };
    static string Diff(JsonNode a, JsonNode b, string at)
    {
        if (Nil(a) && Nil(b)) return null;
        if (a is JsonObject x && b is JsonObject y)
        {
            foreach (var k in x.Select(p => p.Key).Union(y.Select(p => p.Key)).OrderBy(k => k, StringComparer.Ordinal))
                if (Diff(x[k], y[k], at + "." + k) is { } d) return d;
            return null;
        }
        if (a is JsonArray p1 && b is JsonArray q1)
        {
            var p = p1.ToList(); var q = q1.ToList();
            if (at.EndsWith("objects")) { p = p.OrderBy(o => (string)o["id"], StringComparer.Ordinal).ToList(); q = q.OrderBy(o => (string)o["id"], StringComparer.Ordinal).ToList(); }
            if (p.Count != q.Count) return $"{at}: {p.Count} against {q.Count} items";
            for (int i = 0; i < p.Count; i++) if (Diff(p[i], q[i], $"{at}[{i}]") is { } d) return d;
            return null;
        }
        var s = a?.ToJsonString() ?? "null"; var t = b?.ToJsonString() ?? "null";
        return s == t ? null : $"{at}: {(s.Length > 60 ? s[..60] : s)} against {(t.Length > 60 ? t[..60] : t)}";
    }
}
