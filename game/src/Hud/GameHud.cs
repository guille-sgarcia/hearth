using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Menu;
using SimTime = Hearth.Core.Sim.Time;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The play HUD (src/hud/hud.ts, action-menu.ts and picture.ts): the shelf along the bottom (portrait,
/// mood, money, needs, clock and pace, camera glance, bonds and the journal), the workplace board, the
/// E prompt, the action card and queue, toasts, and the People, Homes and Picture pop-ups.
///
/// <para>Add it anywhere in the tree and <see cref="Attach"/> a session. It draws on its own canvas
/// layer, scaled for the window (<see cref="UiScale"/>), so it reads the same at 1080p and 4K.</para>
/// </summary>
public partial class GameHud : CanvasLayer
{
    /// <summary>The design height: at 900 logical pixels tall the HUD is drawn 1:1.</summary>
    public const float DesignHeight = 900f;
    const float ShelfHeight = 92f;

    IHudSession? session;
    HudState? state;
    long painted = -1;
    readonly ConcurrentQueue<string> notices = new();
    readonly HudPopups popups = new();

    /// <summary>Screen point of a world point (the play camera's <c>UnprojectPosition</c>), or null behind it. Places the action card.</summary>
    public Func<Vector3, Vector2?>? Project { get; set; }

    /// <summary>Where a person is drawn now (their feet), for talk bubbles that follow the figure between captures; null: the captured spot.</summary>
    public Func<string, Vector3?>? Anchor { get; set; }

    /// <summary>Picture settings changed in the panel (already saved to user://picture.json): apply them.</summary>
    public event Action<Hearth.View.PictureSettings>? PictureChanged;

    /// <summary>The HUD's own scale; 0 follows the window (height / 900, at least 1).</summary>
    public float UiScale
    {
        get => (float)Prefs.Now.Interface;
        set { Prefs.Now.Interface = value; Prefs.Save(); }
    }

    /// <summary>The scale in use now.</summary>
    public float AppliedScale { get; private set; } = 1;

    /// <summary>What happens now is not for the player (the title screen, a menu): no lines, no pop-ups.</summary>
    internal bool Muted;

    // The workplace board and the alerts stand in these, and are put away while a pop-up lies over them.
    readonly Control dutyPlace = Place("DutyPlace"), asidePlace = Place("AsidePlace");
    static Control Place(string name) => new() { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore };
    int openStamp;

    // ---- Parts
    Control frame = null!;
    PanelContainer shelf = null!;
    HBoxContainer shelfColumns = null!;
    Label moodWord = null!;
    Panel moodRing = null!;
    PanelContainer moodPlate = null!;
    readonly StyleBoxFlat ringBox = HudTheme.Arch(Colors.White, HudTheme.Lamp), plateBox = HudTheme.Box(HudTheme.Lamp, 6, 7, 1);
    Portrait portrait = null!;
    Label purseValue = null!;
    Label nameLabel = null!, jobLabel = null!, purseLabel = null!, rentNote = null!;
    Button tenureButton = null!, switchButton = null!;
    GridContainer needsGrid = null!;
    readonly Dictionary<string, (Label Name, ProgressBar Bar, StyleBoxFlat Fill, TextureRect Icon)> needRows = new();
    readonly Button[] paceButtons = new Button[4];
    Label clockLabel = null!, phaseLabel = null!, laneLabel = null!;
    Button followButton = null!, floorButton = null!, wallsButton = null!;
    HBoxContainer bonds = null!;
    string bondsKey = "";
    Button buildButton = null!, journalButton = null!, familyButton = null!, workButton = null!, moneyButton = null!, homesButton = null!, peopleButton = null!, pictureButton = null!;
    // The shelf's buttons: all eight in a 4×2 grid when the window is wide enough; on a narrow one
    // the grid keeps Make over, People and Build, and the rest go in the More pop-up.
    GridContainer journal = null!;
    Button[] journalButtons = null!, overflowButtons = null!;
    Button moreButton = null!;
    PanelContainer morePanel = null!;
    VBoxContainer moreList = null!;
    bool compact, tight;
    float fullNeed;
    PanelContainer prompt = null!;
    Label promptLabel = null!;
    VBoxContainer toasts = null!;
    double shownMarks = double.NaN;
    Tween? marksTween;

    internal DutyPanel duty = null!;
    internal LifePanel life = null!;
    internal HouseholdMenus menus = null!;
    internal PicturePanel picture = null!;
    internal ActionCard card = null!;
    internal TalkBubbles talk = null!;
    internal GoalsPanel goals = null!;
    internal PursePanel purse = null!;
    internal PopLines pops = null!;
    internal AsideColumn aside = null!;
    internal JournalPanel pages = null!;
    internal FamilyPanel family = null!;
    internal WorkPanel work = null!;
    internal StoryCardView story = null!;

    /// <summary>Pace to go back to when Space lets the day run again (main.ts paceMemory).</summary>
    double paceMemory = SimTime.DEFAULT_TIMESCALE;
    string walls = "cut";

    public HudState? State => state;
    public IHudSession? Session => session;

    public void Attach(IHudSession next)
    {
        if (session != null) session.Notice -= OnNotice;
        if (session != null) session.Popped -= OnPop;
        session = next;
        session.Notice += OnNotice;
        session.Popped += OnPop;
        painted = -1;
    }

    void OnNotice(string line) { if (!Muted) notices.Enqueue(line); }
    void OnPop(Hearth.Core.Sim.Pop pop) { if (!Muted) pops?.Add(pop); }

    /// <summary>A live portrait texture; null for the painted one.</summary>
    public Texture2D? PortraitTexture
    {
        get => portrait.Live;
        set => portrait.Live = value;
    }

    public override void _Ready()
    {
        Layer = 10;
        frame = new Control { Name = "Frame", TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Prefs.Theme() };
        AddChild(frame);
        BuildShelf();
        Tips();

        prompt = Make<PanelContainer>("PromptPanel", "Prompt");
        prompt.MouseFilter = Control.MouseFilterEnum.Ignore;
        promptLabel = Text("PromptLabel");
        prompt.AddChild(promptLabel);
        prompt.Visible = false;
        frame.AddChild(prompt);

        toasts = Column(6);
        toasts.Name = "Toasts";
        toasts.Alignment = BoxContainer.AlignmentMode.Begin;
        frame.AddChild(toasts);

        talk = new TalkBubbles(this);
        frame.AddChild(talk.Root);
        pops = new PopLines(this);
        frame.AddChild(pops.Root);
        duty = new DutyPanel(this);
        frame.AddChild(dutyPlace);
        dutyPlace.AddChild(duty.Root);
        life = new LifePanel(this);
        frame.AddChild(life.Root);
        aside = new AsideColumn(this);
        frame.AddChild(asidePlace);
        asidePlace.AddChild(aside.Root);
        card = new ActionCard(this);
        frame.AddChild(card.Queue);
        frame.AddChild(card.Root);
        menus = new HouseholdMenus(this);
        frame.AddChild(menus.People);
        frame.AddChild(menus.Homes);
        picture = new PicturePanel(this);
        frame.AddChild(picture.Root);
        goals = new GoalsPanel(this);
        frame.AddChild(goals.Root);
        purse = new PursePanel(this);
        frame.AddChild(purse.Root);

        pages = new JournalPanel(this);
        frame.AddChild(pages.Recap);
        frame.AddChild(pages.Root);
        family = new FamilyPanel(this);
        frame.AddChild(family.Ask);
        frame.AddChild(family.Root);
        popups.Register(family.Root, (open) => family.Toggle(open));
        work = new WorkPanel(this);
        frame.AddChild(work.Ask);
        frame.AddChild(work.Root);
        popups.Register(work.Root, (open) => work.Toggle(open));
        story = new StoryCardView(this);
        frame.AddChild(story.Root);
        frame.AddChild(story.Folded);
        popups.Register(pages.Root, (open) => pages.Toggle(open));
        popups.Register(menus.People, (open) => menus.TogglePeople(open));
        popups.Register(menus.Homes, (open) => menus.ToggleHomes(open));
        popups.Register(picture.Root, (open) => picture.Toggle(open));
        popups.Register(goals.Root, (open) => goals.Toggle(open));
        popups.Register(purse.Root, (open) => purse.Toggle(open));
        popups.Register(card.Root, (open) => { if (!open) card.Close(); });
        frame.AddChild(morePanel);
        popups.Register(morePanel, ToggleMore);

        GetViewport().SizeChanged += Relayout;
        Prefs.Changed += Preferred;
        Relayout();
    }

    /// <summary>Where a person's head is on the HUD's frame, or null when they are out of sight or behind the camera.</summary>
    internal Vector2? HeadOf(string agentId)
    {
        Vector3? at = Anchor?.Invoke(agentId);
        if (at == null)
        {
            var talking = state?.Talks.FirstOrDefault((t) => t.AgentId == agentId);
            if (talking != null) at = new Vector3((float)talking.X, (float)talking.Y - 2.05f, (float)talking.Z);
            else if (Spots?.Invoke(agentId) is { } spot) at = spot;
        }
        if (at is not { } feet || Project?.Invoke(feet + new Vector3(0, 2.05f, 0)) is not { } p) return null;
        return p / AppliedScale;
    }

    /// <summary>A stand-in for <see cref="Anchor"/> without drawn figures (the preview).</summary>
    internal Func<string, Vector3?>? Spots { get; set; }

    /// <summary>The rent's button, blinked for the eye (an alert about the rent).</summary>
    internal void PulseTenure()
    {
        var tween = tenureButton.CreateTween().SetLoops(3);
        tween.TweenProperty(tenureButton, "modulate", new Color(1f, 0.75f, 0.5f), 0.18f);
        tween.TweenProperty(tenureButton, "modulate", Colors.White, 0.22f);
    }

    /// <summary>What does not fit just now (<see cref="HudFit"/>).</summary>
    internal System.Collections.Generic.List<string> Fit() => HudFit.Check(frame);

    internal void ClosePopups(Control? except = null) => popups.CloseAll(except);

    internal void Post(HudCommand command) => session?.Post(command);

    internal void EmitPicture(Hearth.View.PictureSettings settings) => PictureChanged?.Invoke(settings);

    void Relayout()
    {
        if (frame == null) return;
        var size = GetViewport().GetVisibleRect().Size;
        // (Never so large that the shelf cannot fit its three parts.)
        var scale = Prefs.ScaleFor(size);
        AppliedScale = scale;
        Scale = new Vector2(scale, scale);
        frame.Position = Vector2.Zero;
        frame.Size = size / scale;
        LayoutFixed();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Relayout;
        Prefs.Changed -= Preferred;
    }

    /// <summary>The player changed a setting or a key.</summary>
    void Preferred()
    {
        frame.Theme = Prefs.Theme();
        Tips();
        Relayout();
    }

    /// <summary>The hints that name a key, with the player's own.</summary>
    void Tips()
    {
        static string With(string tip, string action) => $"{tip} ({Prefs.Keys.KeyOf(action)})";
        paceButtons[0].TooltipText = With("Hold the day", "pause");
        paceButtons[1].TooltipText = With("Day pace", "pace1");
        paceButtons[2].TooltipText = With("Hurry", "pace2");
        paceButtons[3].TooltipText = With("Rush", "pace3");
        buildButton.TooltipText = With("Edit the house: walls, rooms, furniture", "build");
        journalButton.TooltipText = With("What has happened, day by day", "journal");
        familyButton.TooltipText = With("The family tree, the little ones, and how long a life is", "family");
        workButton.TooltipText = With("Work, skills, what to sell and how the home lives", "work");
        followButton.TooltipText = With("The camera follows the person you play", "follow");
    }

    /// <summary>Places the parts that hang off the frame's edges.</summary>
    internal void LayoutFixed()
    {
        var size = frame.Size;
        shelf.Position = new Vector2(0, size.Y - ShelfHeight);
        shelf.Size = new Vector2(size.X, ShelfHeight);
        var promptSize = prompt.GetCombinedMinimumSize();
        prompt.Size = promptSize;
        prompt.Position = new Vector2((size.X - promptSize.X) / 2, size.Y - ShelfHeight - 14 - promptSize.Y);
        var toastWidth = Mathf.Min(560, size.X - 32);
        toasts.Size = new Vector2(toastWidth, 0);
        toasts.Position = new Vector2((size.X - toastWidth) / 2, 16);
        duty.Layout(size, ShelfHeight);
        life.Layout(size, ShelfHeight);
        goals.Layout(size, ShelfHeight);
        purse.Layout(size, ShelfHeight);
        aside.Layout(size, ShelfHeight);
        menus.Layout(size, ShelfHeight);
        picture.Layout(size, ShelfHeight);
        pages.Layout(size, ShelfHeight);
        family.Layout(size, ShelfHeight);
        work.Layout(size, ShelfHeight);
        story.Layout(size);
        // Too narrow for the bonds beside the journal (style.css hid them under 1120px).
        bonds.Visible = size.X >= 1300;
        FitShelf(size.X);
        var moreSize = new Vector2(Mathf.Max(150, morePanel.GetCombinedMinimumSize().X), morePanel.GetCombinedMinimumSize().Y);
        morePanel.Size = moreSize;
        morePanel.Position = new Vector2(size.X - 16 - moreSize.X, size.Y - ShelfHeight - 12 - moreSize.Y);
        StepAside();
        // (Last: the queue keeps to what the others leave of the row over the shelf.)
        card.Layout(size, ShelfHeight, prompt.Visible ? promptSize.Y + 14 : 0);
    }

    /// <summary>What a pop-up would lie over goes away until it closes. (The action card moves itself instead.)</summary>
    void StepAside()
    {
        var open = popups.Open().Where((p) => p != card.Root).Select((p) => new Rect2(p.Position, p.Size)).ToList();
        dutyPlace.Visible = !open.Any((r) => r.Intersects(new Rect2(duty.Root.Position, duty.Root.Size)));
        asidePlace.Visible = !open.Any((r) => r.Intersects(new Rect2(aside.Root.Position, aside.Root.Size)));
    }

    /// <summary>The town board, where it stands in the frame (nothing: an empty box).</summary>
    Rect2 Board => aside.Under?.Invoke() is > 0 and var board ? new Rect2(frame.Size.X - BoardWidth, 0, BoardWidth, board / AppliedScale) : new Rect2();

    /// <summary>A bubble or a line over someone, moved off the town board.</summary>
    internal Vector2 OffBoard(Vector2 at, Vector2 size) => CardPlace.Beside(new Rect2(at, size), Board);

    /// <summary>What stands on the frame now, for a part that must keep clear of it.</summary>
    internal IEnumerable<Rect2> Standing()
    {
        if (duty.Root.IsVisibleInTree()) yield return new Rect2(duty.Root.Position, duty.Root.Size);
        if (aside.Root.IsVisibleInTree() && aside.Showing) yield return new Rect2(aside.Root.Position, aside.Root.Size);
        if (life.Root.Visible) yield return new Rect2(life.Root.Position, life.Root.Size);
        if (family.Ask.Visible) yield return new Rect2(family.Ask.Position, family.Ask.Size);
        if (work.Ask.Visible) yield return new Rect2(work.Ask.Position, work.Ask.Size);
        if (story.Root.Visible) yield return new Rect2(story.Root.Position, story.Root.Size);
        if (Board is { Size.Y: > 0 } board) yield return board;
        foreach (var p in popups.Open()) if (p != card.Root) yield return new Rect2(p.Position, p.Size);
    }

    /// <summary>The town board's corner, its margin included.</summary>
    const float BoardWidth = 292f;

    /// <summary>Folds the shelf's less used buttons into More when the full grid would run off the edge.</summary>
    void FitShelf(float width)
    {
        if (!compact)
        {
            fullNeed = shelf.GetCombinedMinimumSize().X;
            if (fullNeed > width) SetCompact(true);
        }
        else if (fullNeed <= width)
        {
            SetCompact(false);
            fullNeed = shelf.GetCombinedMinimumSize().X;
            if (fullNeed > width) SetCompact(true);
        }
        // Still too wide folded (a small window, a large interface): shorter bars, closer parts, and long lines end in "…".
        if (!compact) SetTight(false);
        else if (!tight && shelf.GetCombinedMinimumSize().X > width) { looseNeed = shelf.GetCombinedMinimumSize().X; SetTight(true); }
        else if (tight && looseNeed <= width) SetTight(false);
    }

    float looseNeed;

    void SetTight(bool on)
    {
        if (tight == on) return;
        tight = on;
        shelfColumns.AddThemeConstantOverride("separation", on ? 14 : 24);
        foreach (var (_, bar, _, _) in needRows.Values) bar.CustomMinimumSize = new Vector2(on ? 46 : 66, 6);
        foreach (var b in journal.GetChildren().OfType<Button>()) b.CustomMinimumSize = new Vector2(on ? 46 : 52, 0);
        FitLines();
    }

    /// <summary>The shelf's lines of words at their own width, or no wider than there is room for when it is tight.</summary>
    void FitLines()
    {
        foreach (var (label, most) in new[] { (nameLabel, 150f), (jobLabel, 150f), (purseLabel, 150f), (rentNote, 150f), (phaseLabel, 248f), (laneLabel, 248f) })
        {
            var full = label.GetThemeFont("font").GetStringSize(label.Text, HorizontalAlignment.Left, -1, label.GetThemeFontSize("font_size")).X;
            var cut = tight && full > most;
            label.TextOverrunBehavior = cut ? TextServer.OverrunBehavior.TrimEllipsis : TextServer.OverrunBehavior.NoTrimming;
            label.CustomMinimumSize = cut ? new Vector2(most, 0) : Vector2.Zero;
            label.TooltipText = cut ? label.Text : "";
            label.MouseFilter = cut ? Control.MouseFilterEnum.Pass : Control.MouseFilterEnum.Ignore;
        }
    }

    void SetCompact(bool on)
    {
        if (compact == on && journal.GetChildCount() > 0) return;
        compact = on;
        if (!on && morePanel.Visible) ToggleMore(false);
        foreach (var b in journalButtons.Append(moreButton)) b.GetParent()?.RemoveChild(b);
        if (on)
        {
            journal.Columns = 4;
            foreach (var b in journalButtons.Except(overflowButtons)) { AsTile(b, true); journal.AddChild(b); }
            AsTile(moreButton, true);
            journal.AddChild(moreButton);
            foreach (var b in overflowButtons) { AsTile(b, false); moreList.AddChild(b); }
        }
        else
        {
            journal.Columns = 10;
            foreach (var b in journalButtons) { AsTile(b, true); journal.AddChild(b); }
        }
    }

    /// <summary>A shelf button as a tile (picture over word), or as a row of the More pop-up.</summary>
    void AsTile(Button b, bool tile)
    {
        b.ThemeTypeVariation = tile ? "ShelfTile" : "Button";
        b.CustomMinimumSize = tile ? new Vector2(tight ? 46 : 52, 0) : Vector2.Zero;
        b.Alignment = tile ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        b.IconAlignment = tile ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        b.VerticalIconAlignment = tile ? VerticalAlignment.Top : VerticalAlignment.Center;
        b.AddThemeConstantOverride("h_separation", tile ? 2 : 10);
    }

    /// <summary>Opens or closes the More pop-up (the shelf's folded buttons).</summary>
    void ToggleMore(bool open)
    {
        if (open) ClosePopups(morePanel);
        moreButton.SetPressedNoSignal(open);
        HudParts.Show(morePanel, open, new Vector2(morePanel.Size.X, morePanel.Size.Y));
        if (open && KeyboardNav) Callable.From(() => FirstFocus(morePanel)?.GrabFocus()).CallDeferred();
    }

    /// <summary>Opens More, when the shelf is folded (a preview's <c>--open=more</c>).</summary>
    internal void OpenMore() { if (compact) ToggleMore(true); }

    /// <summary>True while the shelf's less used buttons are folded into More.</summary>
    internal bool Compact => compact;

    void BuildShelf()
    {
        shelf = Make<PanelContainer>("Shelf", "Shelf");
        shelf.Theme = HudTheme.Night();
        frame.AddChild(shelf);
        var columns = shelfColumns = new HBoxContainer { Name = "Columns", MouseFilter = Control.MouseFilterEnum.Ignore };
        columns.AddThemeConstantOverride("separation", 24);
        shelf.AddChild(columns);

        // ---- Who: mood, portrait and purse, identity, needs.
        var who = Row(12);
        who.Name = "Who";
        who.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        who.SizeFlagsStretchRatio = 1;
        columns.AddChild(who);

        // The portrait rises out of the shelf, as on the web.
        var portraitCol = new Control { CustomMinimumSize = new Vector2(74, ShelfHeight), MouseFilter = Control.MouseFilterEnum.Ignore };
        var portraitFrame = Make<PanelContainer>("PortraitFrame");
        portraitFrame.ClipChildren = CanvasItem.ClipChildrenMode.AndDraw;
        portraitFrame.Position = new Vector2(0, -34);
        portraitFrame.Size = new Vector2(74, 98);
        portraitFrame.MouseFilter = Control.MouseFilterEnum.Ignore;
        portrait = new Portrait { CustomMinimumSize = new Vector2(74, 98), MouseFilter = Control.MouseFilterEnum.Ignore };
        portraitFrame.AddChild(portrait);
        portraitCol.AddChild(portraitFrame);
        // The window's ring takes the mood's colour, and the word stands on its sill.
        moodRing = new Panel { Position = portraitFrame.Position, Size = portraitFrame.Size, MouseFilter = Control.MouseFilterEnum.Ignore };
        moodRing.AddThemeStyleboxOverride("panel", ringBox);
        portraitCol.AddChild(moodRing);
        moodPlate = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        moodPlate.AddThemeStyleboxOverride("panel", plateBox);
        moodWord = Text("MoodLabel");
        moodPlate.AddChild(moodWord);
        portraitCol.AddChild(moodPlate);
        var funds = Row(6);
        funds.Alignment = BoxContainer.AlignmentMode.Center;
        funds.Position = new Vector2(0, 68);
        funds.Size = new Vector2(74, 20);
        funds.AddChild(new Coin { CustomMinimumSize = new Vector2(14, 14), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore });
        purseValue = Text("PurseLabel");
        funds.AddChild(purseValue);
        portraitCol.AddChild(funds);
        // The purse opens: what the home costs, and what it could have.
        var openPurse = Button("PurseButton", "", () => purse.Toggle(!purse.Root.Visible), "The purse: what the home costs, and what it could have");
        openPurse.Name = "Purse";
        openPurse.Position = new Vector2(2, 66);
        openPurse.Size = new Vector2(72, 24);
        portraitCol.AddChild(openPurse);
        who.AddChild(portraitCol);

        var identity = Column(1);
        identity.Alignment = BoxContainer.AlignmentMode.Center;
        identity.SizeFlagsVertical = Control.SizeFlags.Fill;
        nameLabel = Text("NameLabel");
        jobLabel = Text("MetaLabel");
        purseLabel = Text("MetaLabel");
        rentNote = Text("RentNote");
        rentNote.Visible = false;
        identity.AddChild(nameLabel);
        identity.AddChild(jobLabel);
        identity.AddChild(purseLabel);
        identity.AddChild(rentNote);
        var homeRow = Row(4);
        homeRow.AddThemeConstantOverride("separation", 4);
        tenureButton = Button("PillButton", "", () => Post(new HudCommand.Tenure()), "Buy the home (it ends the rent; a house wants a little upkeep), or sell it and rent again");
        switchButton = Button("PillButton", "", () => Post(new HudCommand.SwitchHome(null)), "Play the other household; the street stays as it is");
        homeRow.AddChild(tenureButton);
        homeRow.AddChild(switchButton);
        homeRow.AddChild(Button("PillButton", "Move", () => Post(new HudCommand.Homes()), "Move house or buy a plot"));
        var homeHolder = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        homeHolder.AddThemeConstantOverride("margin_top", 3);
        homeHolder.AddChild(homeRow);
        identity.AddChild(homeHolder);
        who.AddChild(identity);

        needsGrid = new GridContainer { Columns = 2, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        needsGrid.AddThemeConstantOverride("h_separation", 12);
        needsGrid.AddThemeConstantOverride("v_separation", 5);
        who.AddChild(needsGrid);

        // ---- Time: pace, clock, camera glance.
        var timebar = Row(10);
        timebar.Name = "Timebar";
        timebar.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        columns.AddChild(timebar);
        var strip = Make<PanelContainer>("PaceStrip");
        strip.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        var paces = Row(2);
        strip.AddChild(paces);
        string[] paceTips = { "Hold the day (Space)", "Day pace (1)", "Hurry (2)", "Rush (3)" };
        for (var i = 0; i < 4; i++)
        {
            var index = i;
            var button = Button("PaceButton", "", () => SetPace(SimTime.PACE_SCALE[index]), paceTips[i], toggle: true);
            button.CustomMinimumSize = new Vector2(30, 28);
            button.ActionMode = BaseButton.ActionModeEnum.Press;
            button.With(i switch { 0 => "pause", 1 => "play", 2 => "fast-forward", _ => "skip-forward" }).IconAlignment = HorizontalAlignment.Center;
            paceButtons[i] = button;
            paces.AddChild(button);
        }
        timebar.AddChild(strip);
        var clock = Column(1);
        clock.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        clockLabel = Text("ClockLabel");
        phaseLabel = Text("FaintLabel");
        laneLabel = Text("FaintLabel");
        clock.AddChild(clockLabel);
        clock.AddChild(phaseLabel);
        clock.AddChild(laneLabel);
        timebar.AddChild(clock);
        var glance = Row(2);
        glance.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        followButton = Button("ShelfTile", "Follow", null, "The camera follows the person you play", toggle: true);
        followButton.ButtonPressed = true;
        followButton.Toggled += (on) => Post(new HudCommand.Follow(on));
        floorButton = Button("ShelfTile", "Upper", () =>
        {
            var story = floorButton.Text == "Upper" ? 1 : 0;
            floorButton.Text = story == 1 ? "Ground" : "Upper";
            SetFollow(false);
            Post(new HudCommand.Floor(story));
        }, "Look at the other floor");
        wallsButton = Button("ShelfTile", "Cut", () =>
        {
            walls = walls switch { "cut" => "down", "down" => "up", _ => "cut" };
            wallsButton.Text = walls switch { "down" => "Hide", "up" => "Show", _ => "Cut" };
            Post(new HudCommand.Walls(walls));
        }, "Walls: cut away, hidden or shown");
        followButton.Over("video-camera", 18);
        floorButton.Over("stairs", 18);
        wallsButton.Over("wall", 18);
        foreach (var b in new[] { followButton, floorButton, wallsButton }) b.CustomMinimumSize = new Vector2(46, 0);
        glance.AddChild(followButton);
        glance.AddChild(floorButton);
        glance.AddChild(wallsButton);
        timebar.AddChild(glance);

        // ---- Side: bonds and the journal.
        var side = Row(16);
        side.Name = "Side";
        side.Alignment = BoxContainer.AlignmentMode.End;
        side.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        side.SizeFlagsStretchRatio = 1;
        columns.AddChild(side);
        bonds = Row(14);
        bonds.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        side.AddChild(bonds);
        journal = new GridContainer { Columns = 4, MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        journal.AddThemeConstantOverride("h_separation", 2);
        journal.AddThemeConstantOverride("v_separation", 2);
        homesButton = Button("ShelfTile", "Homes", () => menus.TogglePeopleOrHomes(homes: true), "Play another household on the lane");
        moneyButton = Button("ShelfTile", "Track money", () =>
        {
            var next = state?.MoneyMode == "tracked" ? "simple" : "tracked";
            Post(new HudCommand.Money(next));
        }, "Simple: one purse. Tracked: paid at the workplace");
        var makeOver = Button("ShelfTile", "Make over", () => Post(new HudCommand.MakeOver(null)), "Change how they look");
        peopleButton = Button("ShelfTile", "People", () => menus.TogglePeopleOrHomes(homes: false), "The household: looks and outfits");
        pictureButton = Button("ShelfTile", "Picture", () => picture.Toggle(!picture.Root.Visible), "Picture settings");
        var menu = Button("ShelfTile", "Menu", () => Post(new HudCommand.Menu()), "Hold the day: save, load, settings, quit (Esc)");
        buildButton = Button("ShelfTile", "Build", () => Post(new HudCommand.Build()), "Edit the house: walls, rooms, furniture (B)");
        journalButton = Button("ShelfTile", "Journal", () => pages.Toggle(!pages.Root.Visible || pages.Root.Modulate.A < 1), "What has happened, day by day (J)");
        familyButton = Button("ShelfTile", "Family", () => family.Toggle(!family.Root.Visible || family.Root.Modulate.A < 1), "The family tree, the little ones, and how long a life is (F)");
        workButton = Button("ShelfTile", "Work", () => work.Toggle(!work.Root.Visible || work.Root.Modulate.A < 1), "Work, skills, what to sell and how the home lives (K)");
        journalButtons = new[] { journalButton, workButton, familyButton, homesButton, moneyButton, makeOver, buildButton, peopleButton, pictureButton, menu };
        overflowButtons = new[] { workButton, familyButton, homesButton, moneyButton, makeOver, pictureButton, menu };
        moreButton = Button("ShelfTile", "More", () => ToggleMore(!morePanel.Visible || morePanel.Modulate.A < 1), "Work, family, homes, money, looks, picture and the menu", toggle: true);
        morePanel = Make<PanelContainer>("MenuPanel", "MoreMenu");
        morePanel.Visible = false;
        moreList = Column(4);
        morePanel.AddChild(moreList);
        // A button in More closes it once pressed (its own pop-up, if any, opens in its place).
        foreach (var b in overflowButtons) b.Pressed += () => { if (morePanel.Visible && morePanel.IsAncestorOf(b)) ToggleMore(false); };
        foreach (var (b, icon) in new[] { (journalButton, "book-open-text"), (workButton, "briefcase"), (familyButton, "tree-structure"), (homesButton, "house-line"), (moneyButton, "coins"),
            (makeOver, "t-shirt"), (buildButton, "hammer"), (peopleButton, "users"), (pictureButton, "gear-six"), (menu, "door-open"), (moreButton, "dots-three-outline") })
            b.Over(icon);
        SetCompact(false);
        side.AddChild(journal);
    }

    internal Button HomesButton => homesButton;
    internal Button PeopleButton => peopleButton;
    internal Button PictureButton => pictureButton;
    internal Button JournalButton => journalButton;
    internal Button FamilyButton => familyButton;
    internal bool AnyPopup => popups.AnyOpen();

    static FontVariation Spaced(FontVariation face, float spacing)
    {
        face.SpacingGlyph = (int)Math.Round(spacing);
        return face;
    }

    /// <summary>main.ts setPace: the pace buttons, Space and 1–3.</summary>
    public void SetPace(double scale)
    {
        if (scale > 0) paceMemory = scale;
        Post(new HudCommand.Pace(scale));
        var index = SimTime.MatchingPace(scale);
        for (var i = 0; i < 4; i++) paceButtons[i].SetPressedNoSignal(i == index);
    }

    /// <summary>The Follow button, when the camera is panned free or brought back (hud.setFollow).</summary>
    public void SetFollow(bool on)
    {
        followButton.SetPressedNoSignal(on);
        if (on) floorButton.Text = "Upper";
    }

    /// <summary>Show or hide the whole HUD (the creator hides it), eased.</summary>
    public void SetHidden(bool hidden)
    {
        var tween = frame.CreateTween();
        if (!hidden) frame.Visible = true;
        tween.TweenProperty(frame, "modulate:a", hidden ? 0f : 1f, Ease);
        if (hidden) tween.TweenCallback(Callable.From(() => frame.Visible = false));
        if (hidden) ClosePopups();
    }

    /// <summary>Open the action card on an object id, "person:ID", "stair:ID", or the floor (with its point).</summary>
    public void OpenCard(string target, Vector3? ground = null, int story = 0) => card.Open(target, ground, story);

    public void CloseCard() => card.Close();

    // ---- Toasts

    /// <summary>A short line at the top (hud.toast). Repeats of the line on show restart its timer.</summary>
    public void Toast(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (var child in toasts.GetChildren().OfType<PanelContainer>())
        {
            if (child.GetMeta("text", "").AsString() == text && !child.HasMeta("leaving"))
            {
                child.SetMeta("born", (double)Godot.Time.GetTicksMsec());
                return;
            }
        }
        var panel = Make<PanelContainer>("ToastPanel");
        panel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        panel.SetMeta("text", text);
        panel.SetMeta("born", (double)Godot.Time.GetTicksMsec());
        var label = Text("ToastLabel", text);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        panel.Modulate = new Color(1, 1, 1, 0);
        toasts.AddChild(panel);
        // At most three at once: the oldest goes first.
        var live = toasts.GetChildren().OfType<PanelContainer>().Where((p) => !p.HasMeta("leaving")).ToList();
        if (live.Count > 3) Dismiss(live[0]);
        var tween = panel.CreateTween().SetParallel();
        tween.TweenProperty(panel, "modulate:a", 1f, Ease).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        panel.PivotOffset = new Vector2(panel.GetCombinedMinimumSize().X / 2, 0);
        tween.TweenProperty(panel, "scale", Vector2.One, Ease).From(new Vector2(0.9f, 0.9f)).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    void Dismiss(PanelContainer panel)
    {
        if (panel.HasMeta("leaving")) return;
        panel.SetMeta("leaving", true);
        var tween = panel.CreateTween();
        tween.TweenProperty(panel, "modulate:a", 0f, 0.3f);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }

    // ---- Every frame

    public override void _Process(double delta)
    {
        while (notices.TryDequeue(out var line)) Toast(line);
        var now = (double)Godot.Time.GetTicksMsec();
        foreach (var child in toasts.GetChildren().OfType<PanelContainer>())
        {
            if (now - child.GetMeta("born", now).AsDouble() > 2600) Dismiss(child);
        }
        var next = session?.State;
        if (next != null && next.Stamp != painted)
        {
            painted = next.Stamp;
            state = next;
            Paint(next);
        }
        // A pop-up opened or went: the rest makes room.
        var stamp = 17;
        foreach (var p in popups.Open()) stamp = stamp * 31 + (int)p.GetInstanceId();
        if (stamp != openStamp) { openStamp = stamp; LayoutFixed(); }
        card.Place();
        pages.Tick(delta);
        aside.Fit(frame.Size, ShelfHeight);
        talk.Place();
        pops.Place(delta);
    }

    void Paint(HudState s)
    {
        nameLabel.Text = s.Name;
        jobLabel.Text = s.JobLine;
        jobLabel.Visible = s.JobLine.Length > 0;
        // With a life, the shelf's word is the emotion (the life panel says why); without, the needs' mood.
        moodWord.Text = s.Life != null ? s.Life.EmotionLabel : s.Mood;
        var mood = HudTheme.OnDusk(s.Life != null ? LifePanel.Tone(s.Life.Emotion) : HudTheme.MoodTone(s.Mood));
        ringBox.BorderColor = plateBox.BgColor = mood;
        moodPlate.Size = moodPlate.GetCombinedMinimumSize();
        moodPlate.Position = new Vector2((74 - moodPlate.Size.X) / 2, 53);
        portrait.SetLook(s.Look);
        purseLabel.Text = s.PurseLabel;
        rentNote.Text = s.RentNote;
        rentNote.Visible = s.RentNote.Length > 0;
        // (Four lines and the buttons are taller than the shelf: what is owed takes the place of the rent.)
        purseLabel.Visible = !rentNote.Visible;
        CountMarks(s.Marks);
        tenureButton.Text = s.TenureLabel;
        switchButton.Text = s.SwitchLabel;
        switchButton.Visible = s.SwitchLabel.Length > 0;
        moneyButton.Text = s.MoneyMode == "tracked" ? "Simple money" : "Track money";

        clockLabel.Text = s.Clock;
        phaseLabel.Text = s.PhaseLine;
        laneLabel.Text = s.LaneLine;
        for (var i = 0; i < 4; i++) paceButtons[i].SetPressedNoSignal(i == s.Pace);
        if (s.TimeScale > 0) paceMemory = s.TimeScale;

        PaintNeeds(s.Needs);
        PaintBonds(s.Bonds);

        var hadPrompt = prompt.Visible;
        if (s.Prompt != promptLabel.Text || s.Prompt.Length == 0 != !prompt.Visible)
        {
            promptLabel.Text = s.Prompt;
            if (s.Prompt.Length > 0 && !hadPrompt) HudParts.Show(prompt, true);
            else if (s.Prompt.Length == 0 && hadPrompt) HudParts.Show(prompt, false);
        }
        duty.Paint(s);
        life.Paint(s);
        menus.Refresh(s);
        pages.Paint(s);
        card.Paint(s);
        talk.Paint(s);
        goals.Paint(s);
        purse.Paint(s);
        aside.Paint(s);
        FitLines();
        family.Paint(s);
        work.Paint(s);
        story.Paint(s);
        LayoutFixed();
    }

    /// <summary>The purse counts to its new value instead of jumping.</summary>
    void CountMarks(double marks)
    {
        if (double.IsNaN(shownMarks) || Math.Abs(marks - shownMarks) > 5000)
        {
            shownMarks = marks;
            purseValue.Text = ((long)marks).ToString();
            return;
        }
        if (marks == shownMarks) return;
        marksTween?.Kill();
        var from = shownMarks;
        shownMarks = marks;
        marksTween = purseValue.CreateTween();
        marksTween.TweenMethod(Callable.From<double>((v) => purseValue.Text = ((long)Math.Round(v)).ToString()), from, marks, 0.6)
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    void PaintNeeds(List<HudNeed> needs)
    {
        var ids = string.Join(",", needs.Select((n) => n.Id));
        if (ids != string.Join(",", needRows.Keys))
        {
            Clear(needsGrid);
            needRows.Clear();
            // (All seven of a real life make four rows: they stand closer, or the last runs off the shelf.)
            var close = needs.Count > 6;
            needsGrid.AddThemeConstantOverride("v_separation", close ? 2 : 5);
            foreach (var need in needs)
            {
                var row = Row(6);
                var icon = HudIcons.Icon(HudIcons.Need(need.Id), 17, HudTheme.CreamA(0.9f));
                row.AddChild(icon);
                var words = Column(close ? 0 : 3);
                var name = Text("NeedName", need.Label);
                var bar = Make<ProgressBar>("NeedBar");
                bar.ShowPercentage = false;
                bar.MinValue = 0;
                bar.MaxValue = 100;
                bar.Value = need.Value;
                bar.CustomMinimumSize = new Vector2(tight ? 46 : 66, 6);
                bar.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                bar.MouseFilter = Control.MouseFilterEnum.Pass;
                var fill = (StyleBoxFlat)bar.GetThemeStylebox("fill").Duplicate();
                bar.AddThemeStyleboxOverride("fill", fill);
                words.AddChild(name);
                words.AddChild(bar);
                row.AddChild(words);
                row.MouseFilter = Control.MouseFilterEnum.Pass;
                needsGrid.AddChild(row);
                needRows[need.Id] = (name, bar, fill, icon);
            }
        }
        foreach (var need in needs)
        {
            var (name, bar, fill, icon) = needRows[need.Id];
            var value = Math.Round(need.Value);
            var low = value < 28;
            var tone = low ? HudTheme.OnDusk(HudTheme.Low) : HudTheme.NeedTone(need.Id).Lightened(0.12f);
            if (fill.BgColor != tone) fill.BgColor = tone;
            name.AddThemeColorOverride("font_color", low ? HudTheme.OnDusk(HudTheme.Low) : HudTheme.CreamA(0.8f));
            icon.SelfModulate = low ? HudTheme.OnDusk(HudTheme.Low) : HudTheme.CreamA(0.9f);
            bar.TooltipText = $"{need.Label} {value}";
            if (Math.Abs(bar.Value - value) >= 0.5)
            {
                var tween = bar.CreateTween();
                tween.TweenProperty(bar, "value", value, 0.45).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            }
        }
    }

    void PaintBonds(List<HudBond> list)
    {
        var key = string.Join("|", list.Select((b) => $"{b.FirstName}:{b.Word}:{b.Title}:{b.Stage}"));
        if (key == bondsKey) return;
        bondsKey = key;
        Clear(bonds);
        foreach (var bond in list.Take(5))
        {
            var item = Column(0);
            item.MouseFilter = Control.MouseFilterEnum.Pass;
            // The life stage of the pair ("Dating", "Rivals") says more than the warmth word when there is one.
            item.TooltipText = bond.Stage.Length > 0 ? $"{bond.Stage} · {bond.Title}" : bond.Title;
            item.AddChild(Text("BondName", bond.FirstName));
            var word = Text("BondWord", bond.Stage.Length > 0 ? bond.Stage : bond.Word);
            if (bond.Stage is "Rivals" or "Enemies") word.AddThemeColorOverride("font_color", HudTheme.OnDusk(HudTheme.Low));
            else if (bond.Stage is "Crush" or "Flirting" or "Dating" or "Partners" or "Living together") word.AddThemeColorOverride("font_color", HudTheme.OnDusk(HudTheme.NeedTone("fun")));
            item.AddChild(word);
            bonds.AddChild(item);
        }
    }

    // ---- Keys: Escape closes pop-ups; Space and 1–3 set the pace (main.ts).

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true } k && k.Keycode is Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right) KeyboardNav = true;
        else if (e is InputEventMouseButton { Pressed: true }) KeyboardNav = false;
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && popups.AnyOpen())
        {
            ClosePopups();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventMouseButton { Pressed: true } click)
        {
            var at = click.Position / AppliedScale;
            menus.ClickedAt(at);
            pages.ClickedAt(at);
            family.ClickedAt(at);
            work.ClickedAt(at);
            if (morePanel.Visible && !morePanel.GetGlobalRect().HasPoint(at) && !moreButton.GetGlobalRect().HasPoint(at)) ToggleMore(false);
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || session == null) return;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        // Keyboard play starts at the shelf's first button (or the open pop-up's). (Tab plays the next person: PlayInput.)
        if (key.Keycode is Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right && Prefs.ActionOf(e) is null or "next")
        {
            if (GetViewport().GuiGetFocusOwner() != null) return;
            KeyboardNav = true;
            var open = new Control[] { card.Root, picture.Root, pages.Root, family.Root, work.Root, menus.People, menus.Homes, morePanel }.FirstOrDefault((c) => c.Visible);
            (open != null ? FirstFocus(open) : FirstFocus(shelf))?.GrabFocus();
            GetViewport().SetInputAsHandled();
            return;
        }
        switch (Prefs.ActionOf(e))
        {
            case "journal":
                pages.Toggle(!pages.Root.Visible);
                break;
            case "family":
                family.Toggle(!family.Root.Visible);
                break;
            case "work":
                work.Toggle(!work.Root.Visible);
                break;
            case "pause":
                SetPace((state?.TimeScale ?? 0) <= 0 ? paceMemory : 0);
                break;
            case "pace1": SetPace(SimTime.PACE_SCALE[1]); break;
            case "pace2": SetPace(SimTime.PACE_SCALE[2]); break;
            case "pace3": SetPace(SimTime.PACE_SCALE[3]); break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }

    /// <summary>The gold coin beside the purse.</summary>
    sealed partial class Coin : Control
    {
        public override void _Draw()
        {
            var c = Size / 2;
            var r = Mathf.Min(Size.X, Size.Y) / 2;
            DrawCircle(c, r, Color.FromHtml("#a87a22"), true, -1, true);
            DrawCircle(c + new Vector2(-0.4f, -0.4f), r - 1.2f, HudTheme.Coin, true, -1, true);
            DrawCircle(c + new Vector2(-r * 0.3f, -r * 0.3f), r * 0.42f, Color.FromHtml("#ffe7a3"), true, -1, true);
        }
    }
}
