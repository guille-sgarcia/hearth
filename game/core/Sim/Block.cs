using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

public readonly record struct Span(double From, double To);

/// <summary>block.ts: how full the block feels.</summary>
public static class BlockLife
{
    public const double BUSTLE_PER_HOUR = 0.06;
    public const double DAY_SHIFT = 0.02;
    public const double BUSY_AT = 0.62;
    public const double QUIET_AT = 0.3;

    const int DRIFT_CAP = 8;

    static readonly Dictionary<string, (Span Day, Span? Saturday)> HOURS = new()
    {
        ["harbor"] = (new Span(8, 17), null),
        ["bakery"] = (new Span(5, 13), new Span(9, 13)),
        ["ferry"] = (new Span(8, 17), null),
        ["dye-works"] = (new Span(8, 17), null),
        ["orchard-rows"] = (new Span(8, 17), null),
        ["kiln-market"] = (new Span(8, 17), new Span(9, 16)),
        ["ellison-stall"] = (new Span(8, 17), new Span(9, 16)),
        ["press"] = (new Span(8, 17), null),
        ["clinic"] = (new Span(8, 17), null),
        ["reading-room"] = (new Span(8, 17), null),
    };

    static double Weekday(double day) => ((Math.Floor(day) - 1) % 7 + 7) % 7;

    static double HourOfDay(double minute)
    {
        var wrapped = ((minute % 1440) + 1440) % 1440;
        return wrapped / 60;
    }

    public static Span? ShopSpan(string id, double day)
    {
        if (!HOURS.TryGetValue(id, out var hours)) return null;
        var week = Weekday(day);
        if (week == 6) return null;
        return week == 5 ? hours.Saturday : hours.Day;
    }

    public static bool ShopOpen(string id, double day, double minute)
    {
        var span = ShopSpan(id, day);
        if (span == null) return false;
        var hour = HourOfDay(minute);
        return hour >= span.Value.From && hour < span.Value.To;
    }

    /// <summary>
    /// Residents at which the people half of the pull is half full. It was 4 while the lane had five
    /// people; with nine, 4 kept a shut street above <see cref="QUIET_AT"/> all night.
    /// </summary>
    public const double PEOPLE_HALF = 12;

    public static double StreetPull(double residents, double shopsOpen, double shops)
    {
        var people = residents <= 0 ? 0 : residents / (residents + PEOPLE_HALF);
        var doors = shops <= 0 ? 0 : Math.Min(1, Math.Max(0, shopsOpen) / shops);
        return Clamp01(people * 0.45 + doors * 0.55);
    }

    public static double DayLine(double home, double residents, double doorsOpen, double doors)
    {
        var housed = residents <= 0 ? 0 : Clamp01(home / residents);
        var open = doors <= 0 ? 0 : Clamp01(doorsOpen / doors);
        return Clamp01(housed * 0.45 + open * 0.55);
    }

    public static string BustleTone(double bustle)
    {
        if (bustle >= BUSY_AT) return "busy";
        if (bustle <= QUIET_AT) return "quiet";
        return "steady";
    }

    public static string BlockToneLabel(double bustle)
    {
        var tone = BustleTone(bustle);
        if (tone == "busy") return "busy block";
        if (tone == "quiet") return "quiet block";
        return "steady block";
    }

    public static double Clamp01(double value)
    {
        if (!double.IsFinite(value)) return 0;
        return Math.Max(0, Math.Min(1, value));
    }

    static bool SameIds(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count) return false;
        var left = JsMath.SortStrings(a);
        var right = JsMath.SortStrings(b);
        for (var i = 0; i < left.Count; i++) if (left[i] != right[i]) return false;
        return true;
    }

    static void PushDrift(NeighborhoodRecord record, string line)
    {
        if (record.Drift.Count > 0 && record.Drift[^1] == line) return;
        record.Drift.Add(line);
        while (record.Drift.Count > DRIFT_CAP) record.Drift.RemoveAt(0);
    }

    sealed record Street(List<string> ResidentIds, List<string> OpenShopIds, double Pull);

    /// <summary>The street as it is, reusing the record's own lists while they still say the same (nearly every substep).</summary>
    static Street ReadStreet(World world, NeighborhoodRecord? record = null)
    {
        if (record?.ResidentIds is { } were && record.OpenShopIds is { } open && were.Count == world.Agents.Count)
        {
            var same = true;
            for (var i = 0; i < were.Count && same; i++)
            {
                if (i > 0 && string.CompareOrdinal(were[i - 1], were[i]) >= 0) same = false;
                var here = false;
                foreach (var agent in world.Agents) if (agent.Id == were[i]) { here = true; break; }
                same &= here;
            }
            var at = 0;
            foreach (var site in Workplaces.WORK_SITES)
            {
                if (!same) break;
                if (!ShopOpen(site.Id, world.Clock.Day, world.Clock.Minute)) continue;
                if (at >= open.Count || open[at] != site.Id) same = false;
                at++;
            }
            if (same && at == open.Count) return new Street(were, open, StreetPull(were.Count, open.Count, Workplaces.WORK_SITES.Count));
        }
        var residentIds = JsMath.SortStrings(world.Agents.Select((agent) => agent.Id));
        var openShopIds = Workplaces.WORK_SITES.Where((site) => ShopOpen(site.Id, world.Clock.Day, world.Clock.Minute)).Select((site) => site.Id).ToList();
        return new Street(residentIds, openShopIds, StreetPull(residentIds.Count, openShopIds.Count, Workplaces.WORK_SITES.Count));
    }

    public static NeighborhoodRecord FreshNeighborhood(World world)
    {
        var street = ReadStreet(world);
        return new NeighborhoodRecord
        {
            Bustle = street.Pull,
            Pull = street.Pull,
            ResidentIds = street.ResidentIds,
            OpenShopIds = street.OpenShopIds,
            Drift = new List<string>(),
        };
    }

    /// <summary>cleanNeighborhood(world, raw): a saved record, repaired; a fresh one when it cannot be read.</summary>
    public static NeighborhoodRecord CleanNeighborhood(World world, NeighborhoodRecord? raw)
    {
        if (raw == null) return FreshNeighborhood(world);
        bool Has(string key) => raw.JsonKeyOrder == null || raw.JsonKeyOrder.Contains(key);
        if (!Has("bustle") || !double.IsFinite(raw.Bustle)) return FreshNeighborhood(world);
        var residentIds = (raw.ResidentIds ?? new List<string>()).Where((id) => !string.IsNullOrEmpty(id)).ToList();
        var openShopIds = (raw.OpenShopIds ?? new List<string>()).Where((id) => !string.IsNullOrEmpty(id)).ToList();
        var drift = (raw.Drift ?? new List<string>()).Where((line) => line != null).ToList();
        if (drift.Count > DRIFT_CAP) drift = drift.Skip(drift.Count - DRIFT_CAP).ToList();
        var pull = Has("pull") && double.IsFinite(raw.Pull) ? Clamp01(raw.Pull) : Clamp01(raw.Bustle);
        return new NeighborhoodRecord
        {
            Bustle = Clamp01(raw.Bustle),
            Pull = pull,
            ResidentIds = residentIds,
            OpenShopIds = openShopIds,
            Drift = drift,
        };
    }

    public static void DriftNeighborhood(World world, double simMinutes, bool newDay = false)
    {
        world.Neighborhood ??= FreshNeighborhood(world);
        var record = world.Neighborhood;
        var street = ReadStreet(world, record);
        if (!ReferenceEquals(record.ResidentIds, street.ResidentIds) && !SameIds(record.ResidentIds, street.ResidentIds))
        {
            if (street.ResidentIds.Count > record.ResidentIds.Count) PushDrift(record, "Someone moved onto the block");
            else if (street.ResidentIds.Count < record.ResidentIds.Count) PushDrift(record, "Someone left the block");
            else PushDrift(record, "Who lives on the block changed");
        }
        var before = BustleTone(record.Bustle);
        var minutes = double.IsFinite(simMinutes) && simMinutes > 0 ? simMinutes : 0;
        var room = BUSTLE_PER_HOUR * (minutes / 60);
        var delta = street.Pull - record.Bustle;
        var step = JsMath.Sign(delta) * Math.Min(Math.Abs(delta), room);
        record.Bustle = Clamp01(record.Bustle + step);
        if (newDay)
        {
            var home = world.Agents.Count((agent) => Commute.AtHome(agent));
            var target = DayLine(home, street.ResidentIds.Count, street.OpenShopIds.Count, Workplaces.WORK_SITES.Count);
            var lean = target - record.Bustle;
            var nudge = JsMath.Sign(lean) * Math.Min(Math.Abs(lean), DAY_SHIFT);
            if (Math.Abs(nudge) > 1e-6)
            {
                record.Bustle = Clamp01(record.Bustle + nudge);
                PushDrift(record, "A new day shifted the block");
            }
        }
        record.Pull = street.Pull;
        record.ResidentIds = street.ResidentIds;
        record.OpenShopIds = street.OpenShopIds;
        var after = BustleTone(record.Bustle);
        if (after == before) return;
        if (after == "busy") PushDrift(record, "The block grew busier");
        else if (after == "quiet") PushDrift(record, "The block grew quieter");
    }
}
