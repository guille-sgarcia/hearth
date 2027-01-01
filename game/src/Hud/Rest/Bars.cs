using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Hearth.Menu;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Hud.Rest;

/// <summary>Bottom centre: pause, play, fast, skip; under them the weather, the day and the hour, which open the week. Held, it says so in words over it.</summary>
public sealed partial class DayClock : Control, Pane.IGround
{
    const float Wide = 400, High = 132;
    readonly GameHud hud;
    readonly GlassPart panel = new(Glaze.Panel with { Radius = 38 }) { Ground = true };
    readonly RoundButton[] paces = new RoundButton[4];
    readonly Pill clock = new("", Kit.Clear, 25, 720, figures: true) { Name = "Clock", High = 46, Bare = true, Pad = 14, IconSize = 26 };
    readonly Pill held = new("Paused", Kit.Green, 21, 720) { Name = "PausedSign", Icon = "pause", High = 42 };
    static readonly string[] Icons = ["pause", "play", "fast-forward", "skip-forward"];

    public DayClock(GameHud hud)
    {
        this.hud = hud;
        Name = "DayClock";
        MouseFilter = MouseFilterEnum.Ignore;
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.MouseForcePassScrollEvents = false;
        AddChild(panel);
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            AddChild(paces[i] = new RoundButton(Icons[i], 58, "") { Name = $"Pace{i}", ActionMode = BaseButton.ActionModeEnum.Press });
            paces[i].Pressed += () => hud.SetPace(SimTime.PACE_SCALE[index]);
        }
        Nav.Along(paces);
        AddChild(clock);
        // (The wheel over the clock is not for the camera behind it.)
        foreach (var part in Stops) part.MouseForcePassScrollEvents = false;
        clock.Pressed += () => hud.Week.Toggle(!hud.Week.Open);
        clock.MinimumSizeChanged += Lay;
        held.Plain();
        held.Visible = false;
        AddChild(held);
        Size = new Vector2(Wide, High);
        Lay();
    }

    public DayClock() : this(null!) { }

    public IEnumerable<Control> Stops => paces.Cast<Control>().Append(clock);
    public bool Held => Kit.Shown(held);
    /// <summary>The hour, which opens the week.</summary>
    internal Control Hour => clock;

    void Lay()
    {
        (panel.Position, panel.Size) = (Vector2.Zero, Size);
        const float all = 4 * 58 + 3 * 16;
        for (var i = 0; i < 4; i++) (paces[i].Position, paces[i].Size) = (new Vector2((Wide - all) / 2 + i * 74, 12), new Vector2(58, 58));
        clock.Size = clock.GetCombinedMinimumSize();
        clock.Position = new Vector2((Wide - clock.Size.X) / 2, 78).Round();
        held.Size = held.GetCombinedMinimumSize();
        held.Position = new Vector2((Wide - held.Size.X) / 2, -held.Size.Y - 12).Round();
    }

    /// <summary>The hints that name a key, with the player's own.</summary>
    public void Tips()
    {
        paces[0].Tip = Say("Hold the day", "pause");
        paces[1].Tip = Say("Day pace", "pace1");
        paces[2].Tip = Say("Hurry", "pace2");
        paces[3].Tip = Say("Rush", "pace3");
        clock.Tip = Say("The lane's week and news", "news");
    }

    internal static string Say(string tip, string action) => $"{tip} ({Prefs.Keys.KeyOf(action)})";

    public void SetPace(int index)
    {
        for (var i = 0; i < 4; i++) paces[i].On = i == index;
    }

    public void Paint(HudState s, bool muted)
    {
        clock.Text = $"{(s.Weekday.Length > 3 ? s.Weekday[..3] : s.Weekday)} {s.Clock}".Trim();
        clock.Note = double.IsNaN(s.Celsius) ? "" : $"{Math.Round(s.Celsius):0}° {s.Town.Date.Name}".Trim();
        clock.Icon = SkyIcon(s.Sky, s.Minute);
        clock.On = hud.Week.Open;
        SetPace(s.Pace);
        Kit.Show(held, s.TimeScale <= 0 && !muted, new Vector2(0, 8));
    }

    public static string SkyIcon(string sky, double minute)
    {
        var word = sky.ToLowerInvariant();
        return word.Contains("storm") ? "cloud-lightning" : word.Contains("rain") || word.Contains("shower") || word.Contains("drizzle") ? "cloud-rain"
            : word.Contains("snow") ? "snowflake" : word.Contains("fog") || word.Contains("mist") ? "cloud-fog"
            : word.Contains("cloud") || word.Contains("overcast") || word.Contains("grey") ? "cloud" : minute is < 360 or >= 1200 ? "moon" : "sun";
    }
}

/// <summary>
/// Bottom right: one row of round buttons, a panel each. The open one's is green, and pressing it again closes it. A mark on one says
/// something new or low waits behind it.
/// </summary>
public sealed partial class PanelBar : Control
{
    readonly GameHud hud;
    readonly Tray tray = new() { Name = "Panels" };
    public readonly RoundButton Goals, Work, Skills, People, Journal, Mood, Needs;
    double read = double.NaN;

    public PanelBar(GameHud hud)
    {
        this.hud = hud;
        Name = "PanelBar";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(tray);
        tray.MinimumSizeChanged += Lay;
        Goals = tray.Add("star", "Goals", "Goals and wants", () => hud.goals.Toggle(!Kit.Shown(hud.goals.Root)));
        Work = tray.Add("briefcase", "Work", "", () => hud.work.Toggle(!OnTab(false), "work"));
        Skills = tray.Add("trophy", "Skills", "Skills, and what they bring", () => hud.work.Toggle(!OnTab(true), "skills"));
        People = tray.Add("users", "People", "", () => hud.menus.TogglePeopleOrHomes(homes: false));
        Journal = tray.Add("book-open-text", "Journal", "", () => hud.pages.Toggle(!Kit.Shown(hud.pages.Root)));
        Mood = tray.Add("smiley", "Mood", "Mood and life", hud == null ? () => { } : hud.ToggleFeelings);
        Needs = tray.Add("heart", "Needs", "", () => hud.needs.Toggle(!Kit.Shown(hud.needs.Root)));
        Lay();
    }

    public PanelBar() : this(null!) { }

    bool OnTab(bool skills) => hud.work.IsOpen && hud.work.Tab == "skills" == skills;
    public IEnumerable<Control> Stops => [Goals, Work, Skills, People, Journal, Mood, Needs];

    void Lay()
    {
        tray.Size = tray.GetCombinedMinimumSize();
        if (Size != tray.Size) Size = tray.Size;
    }

    public void Tips()
    {
        Journal.Tip = DayClock.Say("What has happened, day by day", "journal");
        People.Tip = DayClock.Say("The household and everyone they know", "people");
        Work.Tip = DayClock.Say("Work, what to sell and how the home lives", "work");
        Needs.Tip = low.Length > 0 ? $"Needs · {low}" : "Needs";
    }

    string low = "";

    public void Paint(HudState s)
    {
        void Offer(RoundButton button, bool has) { if (button.Visible != has) button.Visible = has; }
        Offer(Goals, s.Aims.Count > 0);
        Offer(Work, s.Work != null);
        Offer(Skills, s.Work != null);
        Mood.Icon = HudIcons.Emotion(s.Life?.Emotion ?? "content");
        var said = string.Join(", ", s.Needs.Where((n) => KitRules.IsLow(n.Value, low.Contains(n.Label))).Select((n) => $"{n.Label} low"));
        if (said != low) { low = said; Tips(); }
        Needs.Marked = low.Length > 0;
        Goals.Marked = s.Aims.FirstOrDefault((a) => a.AgentId == s.AgentId) is { Key.Length: 0, Offers.Count: > 0 };
        Lit();
    }

    /// <summary>Which of them is open.</summary>
    public void Lit()
    {
        Goals.On = Kit.Shown(hud.goals.Root);
        Work.On = OnTab(false);
        Skills.On = OnTab(true);
        People.On = Kit.Shown(hud.menus.People);
        Journal.On = Kit.Shown(hud.pages.Root);
        Mood.On = Kit.Shown(hud.life.Root);
        Needs.On = Kit.Shown(hud.needs.Root);
    }
}

/// <summary>Top right: the house (build, homes), what is seen of it (walls, floor, the camera), and the menu with all the rest.</summary>
public sealed partial class HouseBar : Control
{
    readonly GameHud hud;
    readonly Tray tray = new() { Name = "Menus" };
    public readonly RoundButton Build, Homes, Walls, Floor, Camera, More;
    public readonly LabelColumn MoreList = new("MoreMenu");
    readonly Pill family, places, money, picture;
    int story;
    string wallMode = "cut";
    HouseSeen? seen;

    public HouseBar(GameHud hud)
    {
        this.hud = hud;
        Name = "HouseBar";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(tray);
        tray.MinimumSizeChanged += Lay;
        Build = tray.Add("hammer", "Build", "", () => hud.Post(new HudCommand.Build()));
        Homes = tray.Add("house-line", "Homes", "Play another household, move house or buy a plot", () => hud.homes.Toggle(!Kit.Shown(hud.homes.Root)));
        tray.Part();
        Walls = tray.Add("wall", "Walls", "", TurnWalls);
        Floor = tray.Add("upstairs", "Floor", "", TurnFloor);
        Camera = tray.Add("video-camera", "View", "", () => { hud.SetFollow(!follows); hud.Post(new HudCommand.Follow(follows)); });
        tray.Part();
        More = tray.Add("dots-three-outline", "More", "Family, looks, money, picture and the menu", () => Toggle(!Kit.Shown(MoreList)));

        family = MoreList.Add("tree-structure", "Family", Kit.Clear, () => hud.family.Toggle(true));
        places = MoreList.Add("storefront", "Workplaces", Kit.Clear, () => hud.duty.Toggle());
        places.Tip = "What each workplace needs today, and how you attend";
        MoreList.Add("t-shirt", "Dress", Kit.Clear, () => hud.wardrobe.Toggle(true)).Tip = "Change outfits or make over any household member";
        MoreList.Add("palette", "Make over", Kit.Clear, () => hud.Post(new HudCommand.MakeOver(null))).Tip = "Change how they look";
        money = MoreList.Add("coins", "Track money", Kit.Clear, () => hud.Post(new HudCommand.Money(hud.State?.MoneyMode == "tracked" ? "simple" : "tracked")));
        money.Tip = "Simple: one purse. Tracked: paid at the workplace";
        picture = MoreList.Add("sun", "Picture", Kit.Clear, () => hud.picture.Toggle(true));
        picture.Tip = "Picture and sound settings";
        MoreList.Add("gear-six", "Menu", Kit.Clear, () => hud.Post(new HudCommand.Menu())).Tip = "Hold the day: save, load, settings, quit (Esc)";
        MoreList.Chosen += () => Toggle(false);
        Lay();
        Show();
    }

    public HouseBar() : this(null!) { }

    public IEnumerable<Control> Stops => [Build, Homes, Walls, Floor, Camera, More];

    void Lay()
    {
        tray.Size = tray.GetCombinedMinimumSize();
        if (Size != tray.Size) Size = tray.Size;
    }

    /// <summary>The other floor of the house that is looked at.</summary>
    public void TurnFloor()
    {
        story = story == 0 ? 1 : 0;
        hud.SetFollow(false);
        hud.Post(new HudCommand.Floor(story));
        Show();
    }

    /// <summary>Cut away, hidden, whole, and round again.</summary>
    public void TurnWalls()
    {
        wallMode = wallMode switch { "cut" => "down", "down" => "up", _ => "cut" };
        hud.Post(new HudCommand.Walls(wallMode));
        Show();
    }

    /// <summary>The house in view, or none.</summary>
    public void See(HouseSeen? now)
    {
        if (now == seen) return;
        if (now != null) story = now.Story;
        seen = now;
        Show();
    }

    void Show()
    {
        Walls.Icon = wallMode switch { "down" => "foundation", "up" => "house", _ => "wall" };
        Walls.Tip = wallMode switch { "down" => "Walls: hidden · press for whole", "up" => "Walls: whole · press to cut", _ => "Walls: cut · press to hide" };
        Floor.Icon = story == 1 ? "stairs" : "upstairs";
        Floor.Number = seen is { Upper: true } ? $"{story + 1}" : "";
        Floor.Tip = story == 1 ? "Floor 2 · press for floor 1" : "Floor 1 · press for floor 2";
        var why = seen == null ? "No house in view" : seen.Upper ? null : "This house has one floor";
        if (why != refused) Floor.Refuse(refused = why);
    }
    string? refused;

    bool follows = true;

    /// <summary>The camera follows the played person, or was sent elsewhere.</summary>
    public void SetFollow(bool on)
    {
        follows = on;
        // (Marked while the view has been let go: pressing it goes back.)
        Camera.Marked = !on;
        Tips();
        if (on && story == 1) { story = 0; Show(); }
    }

    public void Toggle(bool open)
    {
        if (open) hud.ClosePopups(MoreList);
        Kit.Show(MoreList, open, new Vector2(0, -12));
        More.On = open;
        if (open) Nav.Into(MoreList);
        else if (GetViewport().GuiGetFocusOwner() is { } held && MoreList.IsAncestorOf(held))
        {
            // (With the mouse nothing keeps the focus: left on More, the next Space opened the list again instead of holding the day.)
            if (Nav.On) More.GrabFocus(); else held.ReleaseFocus();
        }
    }

    public void Tips()
    {
        Build.Tip = DayClock.Say("Edit the house: walls, rooms, furniture", "build");
        Camera.Tip = DayClock.Say(follows ? "The camera follows whom you play · press to let go" : "Follow whom you play", "follow");
        family.Tip = DayClock.Say("The family tree, the little ones, and how long a life is", "family");
    }

    public void Paint(HudState s)
    {
        money.Text = s.MoneyMode == "tracked" ? "Simple money" : "Track money";
        MoreList.Offer(family, s.Family != null);
        MoreList.Offer(places, s.Duties.Count > 0);
        Homes.On = Kit.Shown(hud.homes.Root);
    }
}

/// <summary>What the camera looks into: a house, whether it has another floor, and which one is looked at.</summary>
public sealed record HouseSeen(string Id, bool Upper, int Story);

/// <summary>A column of pills under a button. Rows 46 high, 8 apart, all as wide as the widest.</summary>
public sealed partial class LabelColumn : VBoxContainer
{
    /// <summary>A row that does one thing was pressed: the column has done its work.</summary>
    public event Action? Chosen;

    public LabelColumn(string name)
    {
        Name = name;
        Visible = false;
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 8);
    }

    public LabelColumn() : this("Column") { }

    public Pill Add(string icon, string text, Color ground, Action pressed)
    {
        var row = new Pill(text, ground) { Icon = icon, High = 48, Name = text.Split(' ')[0], MouseForcePassScrollEvents = false };
        row.Pressed += () => { Chosen?.Invoke(); pressed(); };
        AddChild(row);
        return row;
    }

    /// <summary>A row only where the game has what it opens.</summary>
    public void Offer(Control row, bool has) { if (row.Visible != has) row.Visible = has; }
}
