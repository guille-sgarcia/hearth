namespace Hearth.Sim;

public sealed class House
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "house";
    public double MinX { get; set; }
    public double MinZ { get; set; }
    public double MaxX { get; set; }
    public double MaxZ { get; set; }
    public double? DoorX { get; set; }
    public string Plaster { get; set; } = "#e4d0bc";
    public string Roof { get; set; } = "#a24b38";
    public string Floor { get; set; } = "#b8885c";
}

public sealed class Prop
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Fixture { get; set; } = "";
    public string ChunkId { get; set; } = "";
    public string Label { get; set; } = "";
    public double X { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; }
    public double UseX { get; set; }
    public double UseZ { get; set; }
    public double? Servings { get; set; }
    public double? Capacity { get; set; }
    public int Story { get; set; }
    public string? OccupantId { get; set; }
    public bool? Lit { get; set; }
}

public sealed class Career
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int ShiftStartSeconds { get; set; }
    public int ShiftEndSeconds { get; set; }
    public int Marks { get; set; }
    public int BlockSimSeconds { get; set; } = Rules.HourSimSeconds;
    public string StepId { get; set; } = "";
    public string StepTitle { get; set; } = "";
}

public sealed class WorkSite
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Verb { get; set; } = "";
    public string CareerId { get; set; } = "";
    public double MinX { get; set; }
    public double MaxX { get; set; }
    public double MinZ { get; set; } = 3.15;
    public double MaxZ { get; set; } = 8.55;
    public double DoorX { get; set; }
    public double UseX { get; set; }
    public double UseZ { get; set; } = 6.15;
}

public sealed class LaneJob
{
    public string CharacterId { get; set; } = "";
    public string CareerId { get; set; } = "";
    public string WorkplaceId { get; set; } = "";
}

public static class Catalog
{
    public static readonly House[] Houses =
    [
        H("ash-house", "Ash House", "house", 4, 3, 16, 13, 10, "#e4d0bc", "#a24b38", "#b8885c"),
        H("birch-house", "Birch House", "house", -18, 3, -7, 12, -12.5, "#d5ddd0", "#3c4454", "#c4a27a"),
        H("cedar-house", "Cedar House", "house", -34, 4, -24, 12, -29, "#f0e4d2", "#6a4632", "#c9a56e"),
        H("cinder-green", "Cinder Green", "pavilion", 20, 6, 31, 15, null, "#f3e6d4", "#e07a5f", "#d8c4a4"),
        H("maple-house", "Maple House", "house", 4, -24, 16, -12, 10, "#e7c98a", "#8c4a32", "#c49a62"),
        H("willow-house", "Willow House", "house", -18, -24, -7, -12, -12.5, "#c9d5c4", "#3e5a46", "#b89a6e"),
        H("moss-house", "Moss House", "house", -34, -23, -24, -12, -29, "#e0b7a6", "#5c4638", "#c4a078"),
        H("orchard-house", "Orchard House", "house", 20, -23, 32, -12, 26, "#f4e2c4", "#b85c38", "#d2b48a"),
    ];

    public static readonly Career[] Careers =
    [
        C("harbor-clerk", "Harbor clerk", 8, 16, 6, "slip-runner", "Slip runner"),
        C("print-shop", "Print shop", 8, 16, 4, "apprentice", "Apprentice"),
        C("stall-keeper", "Stall keeper", 8, 16, 3, "keeper", "Keeper"),
        C("bakery", "Bakery", 5, 13, 5, "oven-hand", "Oven hand"),
        C("ferry", "Ferry", 9, 17, 4, "pole-hand", "Pole hand"),
        C("dye-works", "Dye works", 10, 18, 5, "vat-hand", "Vat hand"),
        C("orchard", "Orchard", 8, 16, 4, "picker", "Picker"),
        C("kiln-tender", "Kiln market", 8, 16, 6, "kiln-hand", "Kiln hand"),
        C("clinic", "Lane clinic", 9, 17, 7, "visitor", "Visitor"),
        C("reading-room", "Reading room", 10, 16, 5, "reader", "Reader"),
    ];

    public static readonly WorkSite[] Sites =
    [
        S("harbor", "Harbor", "Keep the ledger", "harbor-clerk", 50),
        S("bakery", "Bakery", "Bake", "bakery", 58.4),
        S("ferry", "Ferry", "Take the wheel", "ferry", 66.8),
        S("dye-works", "Dye works", "Stir the vats", "dye-works", 75.2),
        S("orchard-rows", "Orchard", "Sort the fruit", "orchard", 83.6),
        S("kiln-market", "Kiln market", "Fire the kiln", "kiln-tender", 92),
        S("ellison-stall", "Ellison stall", "Tend the stall", "stall-keeper", 100.4),
        S("press", "Print shop", "Run the press", "print-shop", 108.8),
        S("clinic", "Lane clinic", "See the visit", "clinic", 117.2),
        S("reading-room", "Reading room", "Take the class", "reading-room", 125.6),
    ];

    public static readonly LaneJob[] Jobs =
    [
        new() { CharacterId = "mira", CareerId = "harbor-clerk", WorkplaceId = "harbor" },
        new() { CharacterId = "jonah", CareerId = "bakery", WorkplaceId = "bakery" },
        new() { CharacterId = "adele", CareerId = "print-shop", WorkplaceId = "press" },
        new() { CharacterId = "ren", CareerId = "dye-works", WorkplaceId = "dye-works" },
        new() { CharacterId = "nia", CareerId = "ferry", WorkplaceId = "ferry" },
        new() { CharacterId = "soren", CareerId = "orchard", WorkplaceId = "orchard-rows" },
        new() { CharacterId = "maren", CareerId = "kiln-tender", WorkplaceId = "kiln-market" },
        new() { CharacterId = "tess", CareerId = "clinic", WorkplaceId = "clinic" },
        new() { CharacterId = "hugo", CareerId = "reading-room", WorkplaceId = "reading-room" },
    ];

    public static Career? CareerById(string id) => Careers.FirstOrDefault(item => item.Id == id);
    public static WorkSite? SiteById(string id) => Sites.FirstOrDefault(item => item.Id == id);
    public static LaneJob? JobFor(string characterId) => Jobs.FirstOrDefault(item => item.CharacterId == characterId);
    public static House? HouseById(string id) => Houses.FirstOrDefault(item => item.Id == id);

    public static List<Prop> TemplateObjects()
    {
        var props = new List<Prop>
        {
            P("ash-fridge", "fridge", "ash-house", "Ash larder", 5.15, 4.15, 0, 6.55, 4.15, 10),
            P("ash-counter", "counter", "ash-house", "Kitchen counter", 6.83, 7.725, 0, 6.83, 6.95, null),
            P("ash-washer", "washer", "ash-house", "Washer", 4.55, 5.45, 0, 5.55, 5.45, null),
            P("ash-dryer", "dryer", "ash-house", "Dryer", 4.55, 6.15, 0, 5.55, 6.15, null),
            P("ash-bed", "bed", "ash-house", "Ash bed", 13.55, 4.55, 0, 13.55, 6.35, null),
            P("ash-lamp", "lamp", "ash-house", "Lamp", 12.35, 4.55, 0, 11.55, 4.55, null),
            P("ash-desk", "desk", "ash-house", "Writing desk", 14.55, 7.15, Math.PI, 13.15, 7.15, null),
            P("ash-sofa", "sofa", "ash-house", "Lounge", 7.1, 11.35, Math.PI, 7.1, 10.05, null),
            P("ash-phone", "phone", "ash-house", "Phone", 8.85, 10.55, 0, 8.85, 9.9, null),
            P("ash-table", "counter", "ash-house", "Table", 10.35, 10.25, 0, 11.35, 10.25, null),
            P("ash-grill", "grill", "ash-house", "Yard grill", 13.35, 2.6, 0, 13.25, 1.88, null),
            P("ash-yard-bench", "bench", "ash-house", "Yard bench", 5.35, 2.6, Math.PI, 5.35, 1.95, null),
            P("ash-television", "television", "ash-house", "Television", 11.9, 12.25, Math.PI, 11.9, 11.6, null),
            P("ash-bookcase", "bookcase", "ash-house", "Bookcase", 5.35, 8.45, 0, 5.35, 9.3, null),
            P("ash-seat", "sofa", "ash-house", "Dining chair", 10.35, 11.05, Math.PI, 10.35, 11.72, null),
            P("ash-toilet", "toilet", "ash-house", "Toilet", 14.7, 12.15, Math.PI, 14.7, 11.35, null),
            P("ash-sink", "sink", "ash-house", "Sink", 15.25, 10.7, -Math.PI / 2, 14.45, 10.7, null),
            P("ash-shower", "shower", "ash-house", "Shower", 13.55, 11.85, Math.PI, 13.55, 10.9, null),
            P("ash-tub", "tub", "ash-house", "Tub", 14.15, 8.86, 0, 12.85, 8.86, null),
            P("ash-stereo", "bench", "ash-house", "Stereo", 7.8, 9.55, 0, 7.8, 8.7, null),
            P("ash-desk-chair", "sofa", "ash-house", "Desk chair", 13.95, 7.15, Math.PI / 2, 13.3, 7.15, null),
            P("birch-bed", "bed", "birch-house", "Birch bed", -10.2, 10.15, 0, -12.15, 10.15, null),
            P("birch-cupboard", "cupboard", "birch-house", "Birch cupboard", -16.35, 4.35, 0, -14.7, 4.35, 8),
            P("cedar-bench", "bench", "cedar-house", "Cedar bench", -29, 8.3, 0, -29, 6.85, null),
            P("cedar-cupboard", "cupboard", "cedar-house", "Cedar cupboard", -32.2, 5.35, 0, -30.6, 5.35, 6),
            P("green-counter", "counter", "cinder-green", "Cafe counter", 25.6, 12.7, 0, 25.6, 11.15, null),
            P("green-bench", "bench", "cinder-green", "Park bench", 22.4, 4.15, 0, 22.4, 3.15, null),
            P("maple-bed", "bed", "maple-house", "Maple bed", 13.4, -21.2, 0, 13.4, -19.3, null),
            P("maple-cupboard", "cupboard", "maple-house", "Maple cupboard", 5.6, -21.6, 0, 7.1, -21.6, 6),
            P("willow-bed", "bed", "willow-house", "Willow bed", -9.2, -21.1, 0, -9.2, -19.2, null),
            P("willow-cupboard", "cupboard", "willow-house", "Willow cupboard", -16.3, -21.5, 0, -14.7, -21.5, 6),
            P("moss-bed", "bed", "moss-house", "Moss bed", -25.6, -20.2, 0, -25.6, -18.3, null),
            P("moss-cupboard", "cupboard", "moss-house", "Moss cupboard", -32.3, -20.5, 0, -30.7, -20.5, 5),
            P("orchard-bed", "bed", "orchard-house", "Orchard bed", 29.4, -20.2, 0, 29.4, -18.3, null),
            P("orchard-cupboard", "cupboard", "orchard-house", "Orchard cupboard", 21.6, -20.5, 0, 23.2, -20.5, 5),
            P("ash-bedroom-bookcase", "bookcase", "ash-house", "Bedroom bookcase", 16, 3.2, 0, 15.2, 3.2, null),
            P("ash-loft-sofa", "sofa", "ash-house", "Loft sofa", 7.2, 12.1, Math.PI, 7.2, 10.8, null, 1),
            P("ash-loft-bookcase", "bookcase", "ash-house", "Loft bookcase", 10.4, 12.67, 0, 10.4, 11.85, null, 1),
        };
        foreach (var prop in props)
        {
            prop.Fixture = Rules.FixtureFor(prop.Id, prop.Kind);
            if (prop.Kind == "lamp") prop.Lit = true;
            if (prop.Servings is not null) prop.Capacity = prop.Servings;
        }
        return props;
    }

    static House H(string id, string name, string kind, double minX, double minZ, double maxX, double maxZ, double? doorX, string plaster, string roof, string floor) =>
        new()
        {
            Id = id, Name = name, Kind = kind, MinX = minX, MinZ = minZ, MaxX = maxX, MaxZ = maxZ,
            DoorX = doorX, Plaster = plaster, Roof = roof, Floor = floor,
        };

    static Career C(string id, string name, int startHour, int endHour, int marks, string stepId, string title) =>
        new()
        {
            Id = id, Name = name,
            ShiftStartSeconds = startHour * Rules.HourSimSeconds,
            ShiftEndSeconds = endHour * Rules.HourSimSeconds,
            Marks = marks, StepId = stepId, StepTitle = title,
        };

    static WorkSite S(string id, string name, string verb, string careerId, double minX)
    {
        const double width = 6.4;
        var maxX = minX + width;
        var doorX = (minX + maxX) / 2;
        return new WorkSite
        {
            Id = id, Name = name, Verb = verb, CareerId = careerId,
            MinX = minX, MaxX = maxX, DoorX = doorX, UseX = doorX,
        };
    }

    static Prop P(string id, string kind, string chunk, string label, double x, double z, double yaw, double useX, double useZ, double? servings, int story = 0) =>
        new()
        {
            Id = id, Kind = kind, ChunkId = chunk, Label = label,
            X = x, Z = z, Yaw = yaw, UseX = useX, UseZ = useZ, Servings = servings, Story = story,
        };
}
