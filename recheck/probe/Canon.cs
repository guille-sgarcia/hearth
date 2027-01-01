using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Hearth.Core.Sim;
static class Canon
{
    /// <summary>The save with every object's entries in one order: what it says, not how it is written.</summary>
    public static string Of(string json) { using var d = JsonDocument.Parse(json); var s = new StringBuilder(); Put(d.RootElement, s, 0); return s.ToString(); }
    static void Put(JsonElement e, StringBuilder s, int depth)
    {
        if (e.ValueKind == JsonValueKind.Object) { s.Append('{'); foreach (var p in e.EnumerateObject().Where(p => depth > 0 || p.Name is not ("check" or "checked")).OrderBy(p => p.Name, StringComparer.Ordinal)) { if (p.Value.ValueKind == JsonValueKind.Null || p.Name == "meals" && p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() == 0) continue; s.Append(p.Name).Append(':'); Put(p.Value, s, depth + 1); s.Append(','); } s.Append('}'); }
        else if (e.ValueKind == JsonValueKind.Array) { s.Append('['); foreach (var x in e.EnumerateArray()) { Put(x, s, depth + 1); s.Append(','); } s.Append(']'); }
        else s.Append(e.GetRawText());
    }
    public static string Now(World w) => Of(SaveFormat.SaveWorld(w, "x"));
    public static string Hash(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..12];
    /// <summary>day SEED DAYS PACE SAVES : the day as it goes; SAVES=1: saved and opened at every start and end of a ride and in the middle.</summary>
    public static void Day(int seed, int days, int pace, bool saves, TextWriter o)
    {
        var w = Worlds.CreateFurnishedLane(seed); w.Clock.TimeScale = Time.PACE_SCALE[pace]; double next = 360; var before = new Dictionary<string, bool>(); var stages = new int[3]; var riding = 0;
        while (w.Clock.Day <= days)
        {
            SimLoop.Simulate(w, Time.SUBSTEP); int st = -1;
            foreach (var a in w.Agents) { var r = G.Rides(a); var was = before.GetValueOrDefault(a.Id); if (r && !was) st = 0; else if (!r && was) st = 2; before[a.Id] = r; }
            if (st < 0 && before.Values.Any(r => r) && ++riding % 97 == 0) st = 1;
            if (st >= 0) { stages[st]++; if (saves) w = SaveFormat.LoadWorld(SaveFormat.SaveWorld(w, "x")); }
            if (G.Now(w) - 1440 >= next) { next += 360; o.WriteLine($"DAY\t{seed}\tp{pace}\t{G.At(w)}\trng {w.Rng}\t{Hash(Now(w))}"); }
        }
        o.WriteLine($"STAGES\t{seed}\tp{pace}\tboarding {stages[0]} riding {stages[1]} out {stages[2]}\t{(saves ? "saved each time" : "never saved")}");
    }
}
static class Trace
{
    /// <summary>trace SEED PACE KIND WATCH DAY FROM TO : who is where on the road, every step.</summary>
    public static void Run(int seed, int pace, string kind, string watch, int day, double from, double to, TextWriter o)
    {
        var w = kind == "furnished" ? Worlds.CreateFurnishedLane(seed) : Worlds.CreateLane(seed); w.Clock.TimeScale = Time.PACE_SCALE[pace]; var n = 0;
        while (w.Clock.Day < day || w.Clock.Day == day && w.Clock.Minute < to * 60)
        {
            if (watch == "eye" && w.Agents.FirstOrDefault(a => a.Role == "player") is { } me) w.Watch = new Watch { X = me.X, Z = me.Z };
            if (w.Clock.TimeScale <= 0) w.Clock.TimeScale = Time.PACE_SCALE[pace];
            var was = w.Agents.ToDictionary(a => a, a => G.Say(a)); var had = Stranded.Recoveries(w); SimLoop.Simulate(w, Time.SUBSTEP); if (Stranded.Recoveries(w) != had) foreach (var a in w.Agents) if (G.Say(a) != was.GetValueOrDefault(a)) o.WriteLine($"RESCUE {G.At(w)} {was.GetValueOrDefault(a)} => {G.Say(a)}"); if (w.Clock.Day < day || w.Clock.Minute < from * 60 || n++ % 3 != 0) continue;
            o.WriteLine($"{G.At(w)} " + string.Join(" | ", w.Agents.Where(a => G.Rides(a) || (a.Story ?? 0) == 0 && a.Z < -2.6 && a.Z > -10.2).Select(a => $"{G.Say(a)} yaw {a.Yaw:0.0} stuck {G.Post(a)?.Stuck:0.0}" + (G.Rides(a) ? $" to {G.Post(a)!.Waypoints![^1].X:0.0},{G.Post(a)!.Waypoints![^1].Z:0.0}" : ""))));
        }
    }
}
