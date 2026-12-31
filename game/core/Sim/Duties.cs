using System;
using System.Collections.Generic;
using System.Linq;
using Hearth.Core.Economy;

namespace Hearth.Core.Sim;

public sealed record DutyFace(string Name, string Role, double X, double Z);

public sealed record DutyChoice(string Id, string Label)
{
    public string? Detail { get; init; }
    public bool NoteOnly { get; init; }
    /// <summary>What it belongs to, where there is more than one thing on the board: a case's title. Lines of one group stand together.</summary>
    public string? Group { get; init; }
}

public sealed record DutyView(
    string WorkplaceId, string Name, string Kind, string Attendance, string Routine, bool RoutineDone, string Demand,
    List<DutyFace> Faces, List<DutyChoice> Choices, string? Choice, bool Running, bool Open, string? Laid)
{
    /// <summary>The cases on the board with something in them for the played person to do, each with the game it is of.</summary>
    public IReadOnlyList<string> Waiting { get; init; } = Array.Empty<string>();
}

/// <summary>Kind is "attend", "skip" or "choose".</summary>
public sealed record DutyOrder(string Kind, string WorkplaceId, string? Attendance = null, string? ChoiceId = null);

public readonly record struct DutyHours(double Open, double Close);

/// <summary>duties.ts: work that comes from a place on Cinder Lane.</summary>
public static class Duties
{
    static readonly string[] ATTENDANCE = { "follow", "assign", "alone", "watch" };

    static readonly Dictionary<string, string> KIND = new()
    {
        ["harbor"] = "desk", ["bakery"] = "counter", ["clinic"] = "clinic", ["kiln-market"] = "design", ["reading-room"] = "class",
        ["ellison-stall"] = "shop", ["dye-works"] = "craft", ["orchard-rows"] = "craft", ["ferry"] = "crossing", ["press"] = "press",
    };

    const double ROUTINE_MINUTES = 4;
    const double ALONE_MINUTES = 8;
    const double LATE_MINUTES = 90;

    sealed record BoardFace(string Name, string Role, double Side);

    sealed record Board(string Routine, BoardFace[] Faces, DutyChoice[] Choices, string Alone, Func<string?, string?, string> Text);

    static readonly Dictionary<string, Board> BOARDS = new()
    {
        ["harbor"] = new("Copy the slips",
            new BoardFace[] { new("Nia", "customer", -1.55), new("Cal", "coworker", 1.55) },
            new DutyChoice[] { new("clear", "Clear Nia's slip"), new("hold", "Stay for the late boat") },
            "clear",
            (carried, _) => carried == "clear" ? "Yesterday's slip is filed. A coaster left a new one. Nia is not back."
                : carried == "hold" ? "The late boat's slip is still open. Nia came back for it."
                : "A slip from the morning boat is on the desk. Nia is waiting at the counter."),
        ["bakery"] = new("Keep the oven",
            new BoardFace[] { new("Ludo", "customer", -1.55), new("Sera", "customer", 1.55) },
            new DutyChoice[] { new("ludo", "Serve Ludo"), new("sera", "Serve Sera") },
            "ludo",
            (carried, _) => carried == "ludo" ? "Ludo is back, and brought a neighbor. Sera left a note and did not stay."
                : carried == "sera" ? "Sera is back for another tart. Ludo took a loaf from the stall instead."
                : "Ludo is asking for a loaf. Sera wants the tart. The oven is hot."),
        ["clinic"] = new("Write the visit",
            new BoardFace[] { new("Perrin", "patient", 1.4) },
            new DutyChoice[] { new("see", "See Perrin now"), new("home", "Send Perrin home with a wrap") },
            "see",
            (carried, _) => carried == "see" ? "Perrin is walking. Ivo is in the chair with a cut hand."
                : carried == "home" ? "Perrin is back. The ankle is worse than yesterday."
                : "Perrin is in the chair with a turned ankle."),
        ["kiln-market"] = new("Tend the fire",
            new BoardFace[] { new("Bess", "client", -1.45) },
            new DutyChoice[] { new("lay", "Set a piece in the yard"), new("again", "Fire yesterday's form") },
            "again",
            (carried, laid) => carried == "lay" ? $"Bess wants another {laid ?? "piece"} like the one set out yesterday."
                : carried == "again" ? "Bess wants a change. Yesterday's form is still on the yard."
                : "Bess is waiting on a form for tomorrow's firing."),
        ["reading-room"] = new("Take the roll",
            new BoardFace[] { new("Nell", "student", 1.45) },
            new DutyChoice[] { new("tides", "Teach the tide tables"), new("oven", "Teach the oven book") },
            "tides",
            (carried, _) => carried == "tides" ? "Nell asked to go further on the tide tables."
                : carried == "oven" ? "Nell asked to go further on the oven book."
                : "Nell and two others are in the seats. The hour has not started."),
        ["ellison-stall"] = new("Count the purse",
            new BoardFace[] { new("Bram", "keeper", 1.35) },
            new DutyChoice[] { new("stay", "Stay and serve"), new("leave", "Leave Bram running") },
            "leave",
            (carried, _) => carried == "stay" ? "You served the lane yesterday. Bram has the morning off, and the pot is yours."
                : carried == "leave" ? "Bram sold through yesterday. The pot is on again, and the purse is ahead."
                : "Bram is at the stall. The broth pot is on."),
        ["dye-works"] = new("Stir the vats",
            new BoardFace[] { new("Rue", "coworker", -1.5) },
            new DutyChoice[] { new("blue", "Set the blue vat"), new("rust", "Set the rust vat") },
            "blue",
            (carried, _) => carried == "blue" ? "The stall asked for the blue skein again."
                : carried == "rust" ? "The stall asked for the rust skein again."
                : "Two vats are hot. The order has not named a color."),
        ["orchard-rows"] = new("Sort the fruit",
            new BoardFace[] { new("Tam", "coworker", 1.5) },
            new DutyChoice[] { new("apples", "Send the apples to the bakery"), new("pears", "Send the pears to the stall") },
            "apples",
            (carried, _) => carried == "apples" ? "The bakery asked for apples again. The pears are still in the crate."
                : carried == "pears" ? "The stall asked for pears again. The apples are still in the crate."
                : "An apple crate and a pear crate are on the table."),
        ["ferry"] = new("Check the lines",
            new BoardFace[] { new("Odell", "passenger", -1.45) },
            new DutyChoice[] { new("take", "Take Odell across"), new("hold", "Hold for the next boat") },
            "take",
            (carried, _) => carried == "take" ? "Odell crossed yesterday. A new passenger, Wynn, is at the rail."
                : carried == "hold" ? "Odell is still at the rail. The boat they wanted has gone."
                : "Odell is at the rail with a bag, waiting to cross."),
        ["press"] = new("Ink the plate",
            new BoardFace[] { new("Wes", "coworker", 1.5) },
            new DutyChoice[] { new("notice", "Run the lane notice"), new("tide", "Run the tide table") },
            "notice",
            (carried, _) => carried == "notice" ? "The lane notice is stacked by the door. Wes has a fresh plate."
                : carried == "tide" ? "The tide table is stacked by the door. Wes has a fresh plate."
                : "A plate is locked. Wes is at the feed, waiting on which sheet."),
    };

    public static string DutyKind(string workplaceId) => KIND.TryGetValue(workplaceId, out var kind) ? kind : "craft";

    public static DutyPost BlankPost(string workplaceId) => new()
    {
        WorkplaceId = workplaceId,
        Attendance = "watch",
        Carried = null,
        RoutineDone = false,
        Choice = null,
        Objective = null,
        Running = false,
        Worked = 0,
        Banked = 0,
        WantsBuild = false,
        Laid = null,
        LayFrom = 0,
        Late = false,
    };

    public static DutyState SeedDuties() => new() { Posts = Workplaces.WORK_SITES.Select((site) => BlankPost(site.Id)).ToList() };

    /// <summary>Keep a save's choices and fill any place added since it was written.</summary>
    public static DutyState EnsureDuties(DutyState? state)
    {
        var saved = new Dictionary<string, DutyPost>();
        foreach (var post in state?.Posts ?? new List<DutyPost>()) saved[post.WorkplaceId] = post;
        return new DutyState
        {
            Posts = Workplaces.WORK_SITES.Select((site) =>
            {
                if (!saved.TryGetValue(site.Id, out var was)) return BlankPost(site.Id);
                var post = (DutyPost)was.ShallowCopy();
                post.JsonKeyOrder = null;
                post.WorkplaceId = site.Id;
                post.Attendance = ATTENDANCE.Contains(was.Attendance) ? was.Attendance : "watch";
                return post;
            }).ToList(),
        };
    }

    public static DutyPost? DutyPostOf(World world, string workplaceId) => workplaceId == Station.Id ? world.Life?.Police?.Post : world.Duties?.Posts.FirstOrDefault((post) => post.WorkplaceId == workplaceId);

    static Board? BoardOf(string workplaceId) => BOARDS.TryGetValue(workplaceId, out var board) ? board : null;

    static Spot StandingSpot(WorkSite site, double side) => new(site.DoorX + side, site.MinZ + 1.35);

    public static double MinuteOfDay(double minute) => ((minute % 1440) + 1440) % 1440;

    public static DutyHours? DutyWindow(string workplaceId, bool late)
    {
        var site = Workplaces.WorkSiteById(workplaceId);
        var career = Careers.CareerOf(site?.CareerId ?? "");
        if (career == null) return null;
        var open = career.ShiftStartSeconds / 60;
        var close = career.ShiftEndSeconds / 60;
        if (late) close = Math.Min(1440, close + LATE_MINUTES);
        return new DutyHours(open, close);
    }

    public static bool DutyOpen(World world, string workplaceId, bool late = false)
    {
        var window = DutyWindow(workplaceId, late);
        if (window == null) return false;
        var minute = MinuteOfDay(world.Clock.Minute);
        return minute >= window.Value.Open && minute < window.Value.Close;
    }

    public static DutyView? DutyViewOf(World world, string workplaceId)
    {
        if (workplaceId == Station.Id) return PoliceDay.View(world);
        var site = Workplaces.WorkSiteById(workplaceId);
        var board = BoardOf(workplaceId);
        var post = DutyPostOf(world, workplaceId);
        if (site == null || board == null || post == null) return null;
        return new DutyView(
            workplaceId, site.Name, DutyKind(workplaceId), post.Attendance, board.Routine, post.RoutineDone,
            board.Text(post.Carried, post.Laid), DayFaces(site, board, post.Carried),
            RankChoices.Add(world, workplaceId, DayChoices(post.WorkplaceId, board, !string.IsNullOrEmpty(post.Choice) ? null : post.Carried)),
            post.Choice, post.Running, DutyOpen(world, workplaceId, post.Late), post.Laid);
    }

    public static List<(string WorkplaceId, DutyFace Face)> DutyFaces(World world)
    {
        var listed = new List<(string, DutyFace)>();
        foreach (var site in Workplaces.AllSites)
        {
            var view = DutyViewOf(world, site.Id);
            if (view == null) continue;
            foreach (var face in view.Faces) listed.Add((site.Id, face));
        }
        return listed;
    }

    static void Note(World world, string workplaceId, string text)
    {
        var player = world.Agents.FirstOrDefault((agent) => agent.Role == "player");
        if (player == null) return;
        Memories.RecordMemory(world, player, new MemoryInput { Text = text, Place = workplaceId, Weight = 28, Slant = 0.15 });
    }

    public static void MarkAttendance(World world, string workplaceId, string attendance)
    {
        var post = DutyPostOf(world, workplaceId);
        if (post == null || !ATTENDANCE.Contains(attendance)) return;
        post.Attendance = attendance;
    }

    public static void SkipRoutine(World world, string workplaceId)
    {
        var post = DutyPostOf(world, workplaceId);
        if (post == null) return;
        post.RoutineDone = true;
    }

    static void ApplyChoice(World world, DutyPost post, string choiceId)
    {
        var board = BoardOf(post.WorkplaceId);
        if (board == null || !board.Choices.Any((choice) => choice.Id == choiceId)) return;
        post.Objective = choiceId;
        if (choiceId == "lay")
        {
            post.WantsBuild = true;
            post.LayFrom = world.Building?.Furniture?.Count ?? 0;
            post.Choice = null;
            return;
        }
        post.Choice = choiceId;
        post.WantsBuild = false;
        if ((post.WorkplaceId == "harbor" || post.WorkplaceId == "ferry") && choiceId == "hold") post.Late = true;
        if (post.WorkplaceId == "ellison-stall" && choiceId == "leave") post.Attendance = "alone";
        var label = board.Choices.FirstOrDefault((choice) => choice.Id == choiceId)?.Label ?? choiceId;
        var site = Workplaces.WorkSiteById(post.WorkplaceId);
        Note(world, post.WorkplaceId, $"{label} at the {site?.Name ?? "workplace"}.");
    }

    public static void ChooseDuty(World world, string workplaceId, string choiceId)
    {
        if (workplaceId == Station.Id) { PoliceDay.Order(world, choiceId); return; }
        if (string.IsNullOrEmpty(choiceId)) return;
        if (choiceId.StartsWith("rank-", StringComparison.Ordinal)) { RankChoices.Choose(world, workplaceId, choiceId); return; }
        var post = DutyPostOf(world, workplaceId);
        if (post == null) return;
        ApplyChoice(world, post, choiceId);
    }

    public static void SettleLay(World world)
    {
        foreach (var post in world.Duties?.Posts ?? new List<DutyPost>())
        {
            if (!post.WantsBuild && post.Objective != "lay") continue;
            if (post.Choice == "lay")
            {
                post.WantsBuild = false;
                continue;
            }
            var pieces = world.Building?.Furniture ?? new List<Hearth.Core.Building.FurniturePiece>();
            var added = pieces.Skip((int)Math.Max(0, post.LayFrom)).ToList();
            post.WantsBuild = false;
            if (added.Count == 0) continue;
            var piece = added[^1];
            var name = (piece.Catalog ?? piece.Kind).Replace("_", " ");
            post.Laid = name;
            post.Choice = "lay";
            post.Objective = "lay";
            var site = Workplaces.WorkSiteById(post.WorkplaceId);
            Note(world, post.WorkplaceId, $"Set a {name} out for {site?.Name ?? "the firing"}.");
        }
    }

    static readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> NEXT_LABEL = new()
    {
        ["harbor"] = new()
        {
            ["clear"] = new() { ["clear"] = "File the new coaster slip", ["hold"] = "Wait on Nia" },
            ["hold"] = new() { ["clear"] = "Close the late slip", ["hold"] = "Hold the boat again" },
        },
        ["bakery"] = new()
        {
            ["ludo"] = new() { ["ludo"] = "Serve Ludo and the neighbor", ["sera"] = "Answer Sera's note" },
            ["sera"] = new() { ["sera"] = "Bake Sera another tart", ["ludo"] = "Send a loaf after Ludo" },
        },
        ["ferry"] = new()
        {
            ["take"] = new() { ["take"] = "Take Wynn across", ["hold"] = "Hold the rail" },
            ["hold"] = new() { ["take"] = "Take Odell on the next boat", ["hold"] = "Hold again" },
        },
        ["press"] = new()
        {
            ["notice"] = new() { ["notice"] = "Run the notice again", ["tide"] = "Set the tide table" },
            ["tide"] = new() { ["tide"] = "Run the tide table again", ["notice"] = "Set the lane notice" },
        },
        ["dye-works"] = new()
        {
            ["blue"] = new() { ["blue"] = "Run the blue skein again", ["rust"] = "Switch the vat to rust" },
            ["rust"] = new() { ["rust"] = "Run the rust skein again", ["blue"] = "Switch the vat to blue" },
        },
        ["orchard-rows"] = new()
        {
            ["apples"] = new() { ["apples"] = "Send apples to the bakery again", ["pears"] = "Send the pears this time" },
            ["pears"] = new() { ["pears"] = "Send pears to the stall again", ["apples"] = "Send the apples this time" },
        },
    };

    static List<DutyChoice> DayChoices(string workplaceId, Board board, string? carried)
    {
        Dictionary<string, string>? labels = null;
        if (!string.IsNullOrEmpty(carried) && NEXT_LABEL.TryGetValue(workplaceId, out var byCarried)) byCarried.TryGetValue(carried, out labels);
        if (labels == null) return board.Choices.ToList();
        return board.Choices.Select((choice) => new DutyChoice(choice.Id, labels.TryGetValue(choice.Id, out var label) ? label : choice.Label)).ToList();
    }

    static List<DutyFace> DayFaces(WorkSite site, Board board, string? carried)
    {
        var faces = new List<BoardFace>();
        foreach (var face in board.Faces)
        {
            if (site.Id == "bakery" && carried == "sera" && face.Name == "Ludo") continue;
            if (site.Id == "bakery" && carried == "ludo" && face.Name == "Sera") continue;
            if (site.Id == "ferry" && carried == "take" && face.Name == "Odell")
            {
                faces.Add(new BoardFace("Wynn", "passenger", face.Side));
                continue;
            }
            faces.Add(face);
        }
        return faces.Select((face) =>
        {
            var spot = StandingSpot(site, face.Side);
            return new DutyFace(face.Name, face.Role, spot.X, spot.Z);
        }).ToList();
    }

    /// <summary>Midnight: yesterday's choice is what the place asks for today.</summary>
    public static void RollDuties(World world)
    {
        foreach (var post in world.Duties?.Posts ?? new List<DutyPost>())
        {
            if (!string.IsNullOrEmpty(post.Choice)) post.Carried = post.Choice;
            var carried = post.Carried;
            post.Choice = null;
            post.Objective = null;
            post.RoutineDone = false;
            post.Worked = 0;
            post.Banked = 0;
            post.WantsBuild = false;
            post.Late = (post.WorkplaceId == "harbor" || post.WorkplaceId == "ferry") && carried == "hold";
        }
    }

    static bool SomeoneStanding(World world, string workplaceId) =>
        world.Agents.Any((agent) => agent.Action?.Type == "shift" && agent.Action.WorkplaceId == workplaceId);

    public static void AdvanceDuties(World world, double simMinutes)
    {
        if (!(simMinutes > 0) || world.Duties == null) return;
        foreach (var post in world.Duties.Posts)
        {
            var open = DutyOpen(world, post.WorkplaceId, post.Late);
            post.Running = open;
            if (!open) continue;
            post.Worked += simMinutes;
            if (!post.RoutineDone && post.Worked >= ROUTINE_MINUTES) post.RoutineDone = true;
            if (post.Attendance == "alone" && string.IsNullOrEmpty(post.Choice) && post.Worked >= ALONE_MINUTES)
            {
                var board = BoardOf(post.WorkplaceId);
                var pick = post.Objective ?? board?.Alone;
                if (!string.IsNullOrEmpty(pick) && pick != "lay") ApplyChoice(world, post, pick);
            }
            if (post.WorkplaceId == "ellison-stall") continue;
            if (post.Attendance != "alone" || SomeoneStanding(world, post.WorkplaceId)) continue;
            var site = Workplaces.WorkSiteById(post.WorkplaceId);
            var wage = site != null ? Workplaces.WageOf(site) : 0;
            if (wage <= 0) continue;
            var holderId = Careers.HolderOf(world, post.WorkplaceId);
            var holder = world.Agents.FirstOrDefault((agent) => agent.Id == holderId);
            if (holder == null) continue;
            post.Banked += simMinutes;
            while (post.Banked + 1e-2 >= 60)
            {
                post.Banked -= 60;
                Link.DepositWage(world, holder, wage);
            }
        }
    }

    public static void ApplyDuty(World world, DutyOrder order)
    {
        if (order.Kind == "attend")
        {
            MarkAttendance(world, order.WorkplaceId, order.Attendance!);
            return;
        }
        if (order.Kind == "skip")
        {
            SkipRoutine(world, order.WorkplaceId);
            return;
        }
        ChooseDuty(world, order.WorkplaceId, order.ChoiceId!);
    }
}
