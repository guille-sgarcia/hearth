using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim;

/// <summary>One extra responsibility per shift. These choices leave the entry-level board intact.</summary>
public static class RankChoices
{
    sealed record Option(string Id, string Label, string Skill, int Energy, int Crew, int Boss,
        System.Action<World, Agent>? Do = null);
    static readonly Dictionary<string, Option[][]> Rights = new()
    {
        ["harbor"] = new Option[][]
        {
            new Option[]
            {
                new("manifest", "Correct the manifest yourself", "writing", 5, 0, 4),
                new("readback", "Read the cargo list back with Cal", "charisma", 3, 5, -1)
            },
            new Option[]
            {
                new("late-boat", "Let the late boat unload first and stay late", "logic", 4, -2, 6, (w, a) => Duties.DutyPostOf(w, "harbor")!.Late = true),
                new("on-time", "Keep the original departure order", "charisma", 1, 4, 0, (w, a) => Duties.DutyPostOf(w, "harbor")!.Late = false)
            }
        },
        ["press"] = new Option[][]
        {
            new Option[]
            {
                new("press-0", "Illustrate the front page", "painting", 6, -1, 4),
                new("press-1", "Set large print for older readers", "writing", 3, 5, -1),
            },
            new Option[]
            {
                new("press-2", "Print a serial for market", "writing", 6, -1, 4, (w, a) => Selling.Make(w, a, "story", "A lane serial", Crafts.Quality(w, a, "writing"))),
                new("press-3", "Run a free bulletin", "charisma", 3, 5, -1, (w, a) => Town.Post(w, "work", "A free bulletin is ready at the print shop")),
            },
        },
        ["bakery"] = new Option[][]
        {
            new Option[]
            {
                new("bakery-0", "Prepare the early batch", "fitness", 6, -1, 4),
                new("bakery-1", "Bake lunch for the crew", "cooking", 3, 5, -1, (w, a) => a.Needs.Hunger = Needs.ClampNeed(a.Needs.Hunger + 15)),
            },
            new Option[]
            {
                new("bakery-2", "Take a party order for a bonus", "cooking", 6, -1, 4, (w, a) => Link.DepositWage(w, a, 4)),
                new("bakery-3", "Cater a community supper", "charisma", 3, 5, -1, (w, a) => Town.Post(w, "work", "The bakery is taking supper orders")),
            },
        },
        ["ferry"] = new Option[][]
        {
            new Option[]
            {
                new("ferry-0", "Load freight first", "fitness", 6, -1, 4),
                new("ferry-1", "Board families together", "charisma", 3, 5, -1),
            },
            new Option[]
            {
                new("ferry-2", "Add a late crossing", "fitness", 6, -1, 4, (w, a) => Duties.DutyPostOf(w, "ferry")!.Late = true),
                new("ferry-3", "Moor on time", "handiness", 3, 5, -1, (w, a) => Duties.DutyPostOf(w, "ferry")!.Late = false),
            },
        },
        ["dye-works"] = new Option[][]
        {
            new Option[]
            {
                new("dye-works-0", "Blend a deep indigo", "painting", 6, -1, 4),
                new("dye-works-1", "Mix a sample with Rue", "charisma", 3, 5, -1),
            },
            new Option[]
            {
                new("dye-works-2", "Accept a rush commission", "fitness", 6, -1, 4, (w, a) => Link.DepositWage(w, a, 4)),
                new("dye-works-3", "Frame a swatch for market", "painting", 3, 5, -1, (w, a) => Selling.Make(w, a, "painting", "A dye study", Crafts.Quality(w, a, "painting"))),
            },
        },
        ["orchard-rows"] = new Option[][]
        {
            new Option[]
            {
                new("orchard-rows-0", "Assign a row for windfalls", "gardening", 6, -1, 4, (w, a) => Selling.Make(w, a, "basket", "Windfall apples", .3)),
                new("orchard-rows-1", "Share the heavy rows", "fitness", 3, 5, -1),
            },
            new Option[]
            {
                new("orchard-rows-2", "Graft a new variety", "handiness", 6, -1, 4),
                new("orchard-rows-3", "Preserve fruit before replanting", "cooking", 3, 5, -1, (w, a) => Selling.Make(w, a, "preserve", "Orchard preserve", Crafts.Quality(w, a, "cooking"))),
            },
        },
        ["kiln-market"] = new Option[][]
        {
            new Option[]
            {
                new("kiln-market-0", "Hand polish a bowl", "handiness", 6, -1, 4),
                new("kiln-market-1", "Brush on a matte finish", "painting", 3, 5, -1),
            },
            new Option[]
            {
                new("kiln-market-2", "Book a paid firing", "handiness", 6, -1, 4, (w, a) => Link.DepositWage(w, a, 3)),
                new("kiln-market-3", "Offer neighbours a free firing", "charisma", 3, 5, -1, (w, a) => Town.Post(w, "work", "The kiln is taking neighbours’ pieces today")),
            },
        },
        ["reading-room"] = new Option[][]
        {
            new Option[]
            {
                new("reading-room-0", "Order atlases", "logic", 6, -1, 4),
                new("reading-room-1", "Order practical manuals", "handiness", 3, 5, -1),
            },
            new Option[]
            {
                new("reading-room-2", "Run a writing circle", "writing", 6, -1, 4, (w, a) => Selling.Make(w, a, "story", "Class anthology", Crafts.Quality(w, a, "writing"))),
                new("reading-room-3", "Start a reading group", "charisma", 3, 5, -1, (w, a) => Town.Post(w, "work", "A reading group has started at the reading room")),
            },
        },
        ["clinic"] = new Option[][]
        {
            new Option[]
            {
                new("clinic-0", "Organise ward rounds", "logic", 6, -1, 4),
                new("clinic-1", "Lead rounds with Linnet", "charisma", 3, 5, -1),
            },
            new Option[]
            {
                new("clinic-2", "Schedule a home visit", "charisma", 6, -1, 4, (w, a) => Town.Post(w, "work", "The clinic is taking home visits")),
                new("clinic-3", "Reserve time for walk-ins", "logic", 3, 5, -1),
            },
            new Option[]
            {
                new("clinic-4", "Pair staff for rounds", "charisma", 6, -1, 4, (w, a) => Careers.SetWay(w, a, "help")),
                new("clinic-5", "Arrange supervised training", "logic", 3, 5, -1, (w, a) => Careers.SetWay(w, a, "learn")),
            },
            new Option[]
            {
                new("clinic-6", "Open evening hours", "charisma", 6, -1, 4, (w, a) => Duties.DutyPostOf(w, "clinic")!.Late = true),
                new("clinic-7", "Keep regular clinic hours", "logic", 3, 5, -1, (w, a) => Duties.DutyPostOf(w, "clinic")!.Late = false),
            },
        },
        ["ellison-stall"] = new Option[][]
        {
            new Option[]
            {
                new("ellison-stall-0", "Order preserves", "cooking", 6, -1, 4, (w, a) => Selling.Make(w, a, "preserve", "Stall preserves", .5)),
                new("ellison-stall-1", "Order seasonal fruit", "gardening", 3, 5, -1, (w, a) => Selling.Make(w, a, "basket", "Fruit basket", .45)),
            },
            new Option[]
            {
                new("ellison-stall-2", "Raise market prices by 15% today", "logic", 6, -1, 4, (w, a) => Works.Note(w, "stall:premium")),
                new("ellison-stall-3", "Cut market prices by 10% today", "charisma", 3, 5, -1, (w, a) => Works.Note(w, "stall:discount")),
            },
            new Option[]
            {
                new("ellison-stall-4", "Give paintings the front stall", "painting", 6, -1, 4, (w, a) => Works.Note(w, "stall:painting")),
                new("ellison-stall-5", "Give carvings the front stall", "handiness", 3, 5, -1, (w, a) => Works.Note(w, "stall:carving")),
            },
            new Option[]
            {
                new("ellison-stall-6", "Book a fair tomorrow morning", "logic", 6, -1, 4, (w, a) => Happenings.HostGathering(w, a.Id, "market", "Morning fair", Works.Today(w) + 1, 540, 720, "cinder-green")),
                new("ellison-stall-7", "Book a fair tomorrow evening", "charisma", 3, 5, -1, (w, a) => Happenings.HostGathering(w, a.Id, "market", "Evening fair", Works.Today(w) + 1, 1020, 1200, "cinder-green")),
            },
        },
    };

    static Agent? Worker(World w, string site)
    {
        if (!Careers.On(w) || !Rights.ContainsKey(site)) return null;
        var a = w.Agents.FirstOrDefault(p => p.Role == "player");
        if (a?.Action is not { Type: "shift" } shift || shift.WorkplaceId != site ||
            LifeStages.Young(LifeStages.StageOf(a)) || !Duties.DutyOpen(w, site) ||
            Careers.JobNow(w, a.Id)?.WorkplaceId != site || Works.Did(w, "responsibility:" + a.Id)) return null;
        return a;
    }

    static IEnumerable<Option> Available(World w, Agent a, string site) =>
        Rights[site].Take((int)Life.JobStep(w, a.Id)).SelectMany(pair => pair);

    internal static List<DutyChoice> Add(World w, string site, List<DutyChoice> choices)
    {
        if (Worker(w, site) is { } a)
            foreach (var opt in Available(w, a, site))
                choices.Add(new("rank-" + opt.Id, opt.Label));
        return choices;
    }

    internal static bool Choose(World w, string site, string id)
    {
        if (Worker(w, site) is not { } a || Available(w, a, site).FirstOrDefault(o => "rank-" + o.Id == id) is not { } opt)
            return false;
        Works.Note(w, "responsibility:" + a.Id);
        var book = a.Life!.Work ??= new WorkBook { Since = Works.Today(w) };
        book.Crew = Math.Clamp(book.Crew + opt.Crew, -100, 100);
        book.Boss = Math.Clamp(book.Boss + opt.Boss, -100, 100);
        a.Needs.Energy = Needs.ClampNeed(a.Needs.Energy - opt.Energy);
        if (Skills.Practice(a, opt.Skill, 2)) LiveOffers.LevelUp(w, a, opt.Skill);
        opt.Do?.Invoke(w, a);
        Life.Remember(w, a, "work", opt.Label, null, .35, 30);
        return true;
    }
}
