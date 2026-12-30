using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Js;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Sim;

/// <summary>
/// A post at work is something to see: whoever has risen off the first rung goes in wearing a shirt in the place's own
/// colour, and at the top a hat (outdoors) or a chain (at a desk) with it. It is one more outfit among their
/// everyday ones, worn for the shift and changed out of after; the Creator can restyle it like any other.
/// </summary>
public static class WorkWear
{
    public const string POST = "work-post";

    static readonly Dictionary<string, string> COLOURS = new()
    {
        ["harbor-clerk"] = "#2f4f73", ["print-shop"] = "#4a4452", ["stall-keeper"] = "#a8563a", ["bakery"] = "#c99a4b", ["ferry"] = "#2c6e73",
        ["dye-works"] = "#6a3f7a", ["orchard"] = "#5b7a3a", ["kiln-tender"] = "#9a4b2f", ["clinic"] = "#7fa8a0", ["reading-room"] = "#6d2f3a",
    };

    static Pick Of(string id, string? colour = null, string channel = "primary")
    {
        var pick = new Pick { Id = id };
        if (colour != null) pick.C = new OrderedMap<string> { [channel] = colour };
        return pick;
    }

    internal static void On(Agent agent, string careerId, double rung)
    {
        if (agent.Look?.Outfits is not { } outfits || !outfits.TryGetValue("everyday", out var list) || list.Count == 0) return;
        var others = list.Where((outfit) => outfit.Id != POST).ToList();
        if ((rung < 1 && careerId != Careers.Police) || others.Count == 0 || others.Count >= LookSlots.MAX_OUTFITS) return;
        var wear = JsJson.Parse<Outfit>(JsJson.Stringify(others[0]));
        wear.Id = POST;
        wear.Name = "At work";
        var worn = new OrderedMap<Pick>();
        foreach (var (slot, pick) in wear.Wear) if (slot is not ("full" or "outer" or "top" or "bottom")) worn[slot] = pick;
        worn["top"] = Of("top.collar", COLOURS.GetValueOrDefault(careerId, "#4a4452"));
        worn["bottom"] = Of("bottom.trousers", rung >= 2 ? "#23222a" : "#4b4740");
        wear.Wear = worn;
        var outdoors = Workplaces.WORK_SITES.FirstOrDefault((site) => site.CareerId == careerId)?.Dress == "active";
        if (careerId == Careers.Police)
        {
            wear.Name = Careers.StepAt(careerId, rung)!.Title;
            worn["top"] = Of("top.collar", rung < 2 ? "#243b5a" : "#172d49");
            worn["bottom"] = Of("bottom.trousers", "#14233b");
            wear.Acc.Remove("neck");
            wear.Acc.Remove("hat");
            if (rung is 1 or 2 or 5) wear.Acc["hat"] = Of("hat.brim", "#15283f");
            if (rung >= 2) wear.Acc["neck"] = Of("neck.chain", rung switch
            {
                2 => "#996f4c", 3 => "#849ba9", _ => "#dfb65b"
            }, "metal");
        }
        else if (rung >= 2 && outdoors) wear.Acc["hat"] = Of("hat.brim");
        else if (rung >= 2) wear.Acc["neck"] = Of("neck.chain", "#d4b26a", "metal");
        others.Add(wear);
        outfits["everyday"] = others;
        LookApply.SetLook(agent, agent.Look);
    }

    /// <summary>The job is gone or changed: the shirt goes back.</summary>
    internal static void Off(Agent agent)
    {
        if (agent.Look?.Outfits is not { } outfits || !outfits.TryGetValue("everyday", out var list) || list.All((outfit) => outfit.Id != POST) || list.Count < 2) return;
        outfits["everyday"] = list.Where((outfit) => outfit.Id != POST).ToList();
        LookApply.SetLook(agent, agent.Look);
    }

    internal static void PutOn(World world, Agent agent, WorkSite site)
    {
        if (!Careers.On(world) || Dress.DressLocked(world, agent) || Careers.JobNow(world, agent.Id)?.WorkplaceId != site.Id) return;
        if (agent.Look?.Outfits.TryGetValue("everyday", out var list) == true && list.Any((outfit) => outfit.Id == POST))
            Dress.ChangeInto(world, agent, "everyday", "context", POST);
    }
}
