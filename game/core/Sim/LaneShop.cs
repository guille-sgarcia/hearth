using System;
using System.Linq;
using Hearth.Core.Economy;
using Hearth.Core.Js;

namespace Hearth.Core.Sim;

/// <summary>lane-shop.ts: the Ellison stall Jonah keeps.</summary>
public static class LaneShop
{
    public const string LANE_SHOP_ID = "ellison-stall";
    public const string SHOP_KEEPER_ID = "jonah";
    const string KEEPER_CAREER = "stall-keeper";

    static Career? KeeperCareer() => Catalog.CAREERS.FirstOrDefault((career) => career.Id == KEEPER_CAREER);

    public static bool ShopOpen(double day, double minuteOfDay)
    {
        var span = BlockLife.ShopSpan(LANE_SHOP_ID, day);
        if (span == null) return false;
        var minute = ((minuteOfDay % 1440) + 1440) % 1440;
        return minute >= span.Value.From * 60 && minute < span.Value.To * 60;
    }

    static double OpenMinutes(double start, double elapsed)
    {
        double total = 0;
        var cursor = start;
        var left = elapsed;
        var guard = 0;
        while (left > 1e-6 && guard < 4)
        {
            guard += 1;
            var day = Math.Floor(cursor / 1440);
            var dayEnd = (day + 1) * 1440;
            var slice = Math.Min(left, dayEnd - cursor);
            var span = BlockLife.ShopSpan(LANE_SHOP_ID, day);
            if (span != null) total += Shift.MinutesInShift(cursor, slice, span.Value.From * 60, span.Value.To * 60);
            cursor += slice;
            left -= slice;
        }
        return total;
    }

    static double ShiftMinutes(double start, double elapsed)
    {
        var career = KeeperCareer();
        if (career == null) return 0;
        var careerOpen = career.ShiftStartSeconds / 60;
        var careerClose = career.ShiftEndSeconds / 60;
        double total = 0;
        var cursor = start;
        var left = elapsed;
        var guard = 0;
        while (left > 1e-6 && guard < 4)
        {
            guard += 1;
            var day = Math.Floor(cursor / 1440);
            var dayEnd = (day + 1) * 1440;
            var slice = Math.Min(left, dayEnd - cursor);
            var span = BlockLife.ShopSpan(LANE_SHOP_ID, day);
            if (span != null)
            {
                var open = Math.Max(span.Value.From * 60, careerOpen);
                var close = Math.Min(span.Value.To * 60, careerClose);
                if (close > open) total += Shift.MinutesInShift(cursor, slice, open, close);
            }
            cursor += slice;
            left -= slice;
        }
        return total;
    }

    static bool StallShiftStanding(World world) =>
        world.Agents.Any((agent) => Channels.RunningActivities(agent).Any((action) => action.Type == "shift" && action.WorkplaceId == LANE_SHOP_ID));

    public static double ShopHourlyMarks()
    {
        var career = KeeperCareer();
        return career != null && career.Steps.Count > 0 ? career.Steps[0].Marks : 0;
    }

    public static double BuyFromOpenStall(World world, Agent agent)
    {
        if (!ShopOpen(world.Clock.Day, world.Clock.Minute)) return 0;
        var site = Workplaces.WorkSiteById(LANE_SHOP_ID);
        if (site == null || Workplaces.InsideWorkplace(agent.X, agent.Z)?.Id != site.Id) return 0;
        var price = ShopHourlyMarks();
        if (price <= 0 || !Link.SpendPurse(world, agent, price, site.Id, "stall-broth")) return 0;
        return price;
    }

    public static double? TendOffer(World world, Agent agent)
    {
        if (agent.Id != SHOP_KEEPER_ID || !ShopOpen(world.Clock.Day, world.Clock.Minute)) return null;
        if (agent.Needs.Hunger < 36 || agent.Needs.Energy < 30) return null;
        var site = Workplaces.WorkSiteById(LANE_SHOP_ID);
        if (site == null) return null;
        var distance = JsMath.Hypot(site.UseX - agent.X, site.UseZ - agent.Z);
        if (distance < 1.4) return null;
        return 46 - distance * 0.02;
    }

    public static double OperateShop(World world, double simMinutes)
    {
        if (!(simMinutes > 0)) return 0;
        var career = KeeperCareer();
        var step = career != null && career.Steps.Count > 0 ? career.Steps[0] : null;
        var keeper = world.Agents.FirstOrDefault((agent) => agent.Id == SHOP_KEEPER_ID);
        if (career == null || step == null || keeper == null) return 0;
        var now = world.Clock.Day * 1440 + world.Clock.Minute;
        var from = now - simMinutes;
        var worked = OpenMinutes(from, simMinutes);
        if (StallShiftStanding(world)) worked -= ShiftMinutes(from, simMinutes);
        if (worked <= 0) return 0;
        var banked = (world.ShopBank ?? 0) + worked * Shift.ECONOMY_SECONDS_PER_SIM_MINUTE;
        double paid = 0;
        while (banked + 1e-2 >= step.BlockSimSeconds)
        {
            banked -= step.BlockSimSeconds;
            Link.DepositWage(world, keeper, step.Marks);
            paid += step.Marks;
        }
        world.ShopBank = Math.Max(0, banked);
        if (paid > 0)
        {
            Memories.RecordMemory(world, keeper, new MemoryInput
            {
                Text = $"The Ellison stall paid {JsNumber.Format(paid)} marks",
                Place = LANE_SHOP_ID,
                Weight = 20,
                Slant = 0.2,
            });
        }
        return paid;
    }
}
