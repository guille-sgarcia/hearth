using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Hearth.Menu;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;

namespace Hearth.Hud.Rest;

/// <summary>
/// Bottom right: the menu on its tape (Journal, People, Build, View, More), and under it the clock and the four paces.
/// View and More open a column of labels over it; the clock opens the week.
/// </summary>
public sealed partial class TownBlock : Control
{
    readonly GameHud hud;
    readonly ButtonTape menu = new() { Name = "Menus" };
    readonly WovenLabel clock = new("00:00", Kit.Town, 28, 760, figures: true) { Name = "Clock", High = 46, Icon = "sun", Pad = 20 };
    readonly ClothButton[] paces = new ClothButton[4];
    public readonly ClothButton Journal, People, Build, View, More;
    public readonly LabelColumn ViewList = new("ViewMenu"), MoreList = new("MoreMenu");
    readonly WovenLabel follow, floor, walls, money, places;
    public readonly WovenLabel Work, Family, Homes, Picture;
    int story;
    string wallMode = "cut";

    static readonly string[] PaceIcons = ["pause", "play", "fast-forward", "skip-forward"];

    public TownBlock(GameHud hud)
    {
        this.hud = hud;
        Name = "Town";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(menu);
        AddChild(clock);
        clock.Pressed += () => hud.Week.Toggle(!hud.Week.Open);
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            AddChild(paces[i] = new ClothButton(PaceIcons[i], 46, "") { ActionMode = BaseButton.ActionModeEnum.Press });
            paces[i].Pressed += () => hud.SetPace(SimTime.PACE_SCALE[index]);
        }
        Journal = menu.Add("book-open-text", "Journal", "", () => hud.pages.Toggle(!Kit.Shown(hud.pages.Root)));
        People = menu.Add("users", "People", "", () => hud.menus.TogglePeopleOrHomes(homes: false));
        Build = menu.Add("hammer", "Build", "", () => hud.Post(new HudCommand.Build()));
        View = menu.Add("video-camera", "View", "What the camera shows: whom, which floor, the walls", () => Toggle(ViewList, !Kit.Shown(ViewList)));
        More = menu.Add("dots-three-outline", "More", "Work, family, homes, money, looks, picture and the menu", () => Toggle(MoreList, !Kit.Shown(MoreList)));

        follow = ViewList.Add("video-camera", "Follow", Kit.Town, () => { hud.SetFollow(!follow!.On); hud.Post(new HudCommand.Follow(follow.On)); }, stays: true);
        follow.On = true;
        floor = ViewList.Add("upstairs", "Upper floor", Kit.Town, TurnFloor, stays: true);
        floor.Tip = "Look at the other floor";
        walls = ViewList.Add("wall", "Walls cut away", Kit.Town, TurnWalls, stays: true);
        walls.Tip = "Cut away, hidden or shown";

        Work = MoreList.Add("briefcase", "Work", Kit.Undyed, () => hud.work.Toggle(true));
        Family = MoreList.Add("tree-structure", "Family", Kit.Undyed, () => hud.family.Toggle(true));
        Homes = MoreList.Add("house-line", "Homes", Kit.Undyed, () => hud.homes.Toggle(true));
        places = MoreList.Add("storefront", "Workplaces", Kit.Undyed, () => hud.duty.Toggle());
        places.Tip = "What each workplace needs today, and how you attend";
        Homes.Tip = "Play another household, move house or buy a plot";
        money = MoreList.Add("coins", "Track money", Kit.Undyed, () => hud.Post(new HudCommand.Money(hud.State?.MoneyMode == "tracked" ? "simple" : "tracked")));
        money.Tip = "Simple: one purse. Tracked: paid at the workplace";
        MoreList.Add("t-shirt", "Dress", Kit.Undyed, () => hud.wardrobe.Toggle(true)).Tip = "Change outfits or make over any household member";
        MoreList.Add("palette", "Make over", Kit.Undyed, () => hud.Post(new HudCommand.MakeOver(null))).Tip = "Change how they look";
        Picture = MoreList.Add("sun", "Picture", Kit.Undyed, () => hud.picture.Toggle(true));
        Picture.Tip = "Picture and sound settings";
        MoreList.Add("gear-six", "Menu", Kit.Undyed, () => hud.Post(new HudCommand.Menu())).Tip = "Hold the day: save, load, settings, quit (Esc)";
        foreach (var list in new[] { ViewList, MoreList }) list.Chosen += () => Toggle(list, false);

        clock.MinimumSizeChanged += Lay;
        Lay();
    }

    public TownBlock() : this(null!) { }

    /// <summary>The other floor of the house that is looked at.</summary>
    public void TurnFloor()
    {
        var to = story == 0 ? 1 : 0;
        hud.SetFollow(false);
        Floor(to);
        hud.Post(new HudCommand.Floor(to));
        See(seen);
    }

    /// <summary>Cut away, hidden, whole, and round again.</summary>
    public void TurnWalls()
    {
        wallMode = wallMode switch { "cut" => "down", "down" => "up", _ => "cut" };
        walls.Text = wallMode switch { "down" => "Walls hidden", "up" => "Walls shown", _ => "Walls cut away" };
        hud.Post(new HudCommand.Walls(wallMode));
        See(seen);
    }

    HouseSeen? seen;

    /// <summary>The house in view, or none: the two buttons beside the menu come and go with it.</summary>
    public void See(HouseSeen? now)
    {
        if (now != null && now != seen && now.Story != story) Floor(now.Story);
        seen = now;
        hud.House.Paint(seen, story, wallMode);
    }

    /// <summary>The parts Tab goes through, in order: the menu, the clock, the paces.</summary>
    public IEnumerable<Control> Stops => new Control[] { Journal, People, Build, View, More, clock }.Concat(paces);

    public void Toggle(LabelColumn list, bool open)
    {
        if (open) hud.ClosePopups(list);
        Kit.Show(list, open);
        var button = list == ViewList ? View : More;
        button.On = open;
        if (open) Nav.Into(list);
        else if (list.IsAncestorOf(GetViewport().GuiGetFocusOwner() ?? this)) button.GrabFocus();
    }

    /// <summary>The hints that name a key, with the player's own.</summary>
    public void Tips()
    {
        static string With(string tip, string action) => $"{tip} ({Prefs.Keys.KeyOf(action)})";
        paces[0].Tip = With("Hold the day", "pause");
        paces[1].Tip = With("Day pace", "pace1");
        paces[2].Tip = With("Hurry", "pace2");
        paces[3].Tip = With("Rush", "pace3");
        Journal.Tip = With("What has happened, day by day", "journal");
        People.Tip = With("The household: looks and outfits", "people");
        Build.Tip = With("Edit the house: walls, rooms, furniture", "build");
        clock.Tip = With("The lane's week and news", "news");
        follow.Tip = With("The camera follows the person you play", "follow");
        Family.Tip = With("The family tree, the little ones, and how long a life is", "family");
        Work.Tip = With("Work, skills, what to sell and how the home lives", "work");
    }

    public void SetPace(int index)
    {
        for (var i = 0; i < 4; i++) paces[i].On = i == index;
    }

    /// <summary>The camera follows the played person, or was sent elsewhere.</summary>
    public void SetFollow(bool on)
    {
        follow.On = on;
        if (on) Floor(0);
    }

    void Floor(int to)
    {
        story = to;
        floor.Text = to == 1 ? "Ground floor" : "Upper floor";
        floor.Icon = to == 1 ? "stairs" : "upstairs";
    }

    public void Paint(HudState s)
    {
        clock.Text = s.Clock;
        var held = s.TimeScale <= 0;
        clock.Note = held ? "Paused" : s.Weekday.Length > 3 ? s.Weekday[..3] : s.Weekday;
        clock.Icon = held ? "pause" : SkyIcon(s.Sky, s.Minute);
        clock.On = held;
        SetPace(s.Pace);
        money.Text = s.MoneyMode == "tracked" ? "Simple money" : "Track money";
        MoreList.Offer(Work, s.Work != null);
        MoreList.Offer(Family, s.Family != null);
        MoreList.Offer(places, s.Duties.Count > 0);
    }

    public static string SkyIcon(string sky, double minute)
    {
        var word = sky.ToLowerInvariant();
        return word.Contains("storm") ? "cloud-lightning" : word.Contains("rain") || word.Contains("shower") || word.Contains("drizzle") ? "cloud-rain"
            : word.Contains("snow") ? "snowflake" : word.Contains("fog") || word.Contains("mist") ? "cloud-fog"
            : word.Contains("cloud") || word.Contains("overcast") || word.Contains("grey") ? "cloud" : minute is < 360 or >= 1200 ? "moon" : "sun";
    }

    void Lay()
    {
        menu.Size = menu.GetCombinedMinimumSize();
        clock.Size = clock.GetCombinedMinimumSize();
        var wide = Mathf.Max(menu.Size.X, clock.Size.X + 4 * 56);
        menu.Position = new Vector2(wide - menu.Size.X, 0);
        var y = menu.Size.Y + 14;
        for (var i = 0; i < 4; i++)
        {
            paces[i].Size = new Vector2(46, 46);
            paces[i].Position = new Vector2(wide - 46 - (3 - i) * 56, y);
        }
        clock.Position = new Vector2(wide - 4 * 56 - clock.Size.X, y);
        Size = new Vector2(wide, y + 46);
    }
}

/// <summary>A column of labels over the menu: View, More. Rows 46 high, 8 apart, all as wide as the widest.</summary>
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

    /// <param name="stays">It is pressed again and again (Walls), and the column stays open.</param>
    public WovenLabel Add(string icon, string text, Color cloth, Action pressed, bool stays = false)
    {
        var row = new WovenLabel(text, cloth) { Icon = icon, High = 46, Name = text.Split(' ')[0] };
        row.Pressed += () => { if (!stays) Chosen?.Invoke(); pressed(); };
        AddChild(row);
        return row;
    }

    /// <summary>A row only where the game has what it opens.</summary>
    public void Offer(Control row, bool has) { if (row.Visible != has) row.Visible = has; }
}
