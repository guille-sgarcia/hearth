using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Hearth.Hud.Rest;
using Hearth.Menu;
using Caption = Hearth.Hud.Cloth.Caption;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The play HUD, "The Thread" (docs/swarm/hud/final/design.md). At rest: who is played, bottom left (<see cref="WhoBlock"/>, with the
/// <see cref="GuideLine"/> over it); the town, bottom right (<see cref="TownBlock"/>); a label on the thing in reach; alerts; and notices.
/// What opens from those is shown one at a time (<see cref="ClosePopups"/>).
///
/// <para>Add it anywhere in the tree and <see cref="Attach"/> a session. It draws on its own canvas layer, a unit of it
/// being a pixel at 1080 high (<see cref="Cloth.Kit.ScaleFor"/>). The panels still to be replaced stand in <c>old</c>, in the
/// units they were made for (<see cref="OldScale"/>).</para>
/// </summary>
public partial class GameHud : CanvasLayer
{
    /// <summary>The old panels' measure: 1:1 at 900 high.</summary>
    public const float DesignHeight = 900f;

    IHudSession? session;
    HudState? state;
    long painted = -1;
    readonly ConcurrentQueue<string> notices = new();
    readonly HudPopups popups = new();

    /// <summary>Screen point of a world point (the play camera's <c>UnprojectPosition</c>), or null behind it. Places the action card.</summary>
    public Func<Vector3, Vector2?>? Project { get; set; }

    /// <summary>Where a person is drawn now (their feet), for talk bubbles that follow the figure between captures; null: the captured spot.</summary>
    public Func<string, Vector3?>? Anchor { get; set; }
    public Func<string, Vector3?>? FaceAt { get; set; }

    /// <summary>Picture settings changed in the panel (already saved to user://picture.json): apply them.</summary>
    public event Action<Hearth.View.PictureSettings>? PictureChanged;

    /// <summary>The player's choice of size; 0 follows the window.</summary>
    public float UiScale
    {
        get => (float)Prefs.Now.Interface;
        set { Prefs.Now.Interface = value; Prefs.Save(); }
    }

    /// <summary>Pixels to a unit now: a screen point over this is a point on the HUD.</summary>
    public float AppliedScale { get; private set; } = 1;
    /// <summary>The same for the panels still to be replaced.</summary>
    internal float OldScale { get; private set; } = 1;
    /// <summary>The HUD's size in units.</summary>
    internal Vector2 FrameSize => frame.Size;
    /// <summary>How much of the bottom the corner blocks take, in the old panels' units: on the left, and on the right.</summary>
    internal float LeftShelf { get; private set; } = 170;
    internal float RightShelf { get; private set; } = 160;

    /// <summary>What happens now is not for the player (the title screen, a menu): no lines, no pop-ups.</summary>
    internal bool Muted;

    // The workplace board and the queue stand in these, and are put away while a pop-up lies over it.
    readonly Control queuePlace = new() { Name = "QueuePlace", MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Control dutyPlace = new() { Name = "DutyPlace", MouseFilter = Control.MouseFilterEnum.Ignore };
    int laidFor;
    /// <summary>How often it was laid out, and painted, so far.</summary>
    internal int Laid { get; private set; }
    internal int Painted { get; private set; }
    /// <summary>Who the label under the pointer names.</summary>
    internal string Named => person.Shown;
    internal bool Held => Kit.Shown(held);
    internal bool Warmed => warm.Done;

    // ---- Parts
    Control frame = null!, old = null!;
    Dimmer shade = null!;
    WhoBlock who = null!;
    GuideLine guide = null!;
    TownBlock town = null!;
    Housemates mates = null!;
    PersonLabel person = null!;
    LeaveNow leave = null!;
    readonly HeldSign held = new();
    readonly Warm warm = new();
    /// <summary>The floor and the walls, beside the menu while a house is in view.</summary>
    internal HouseView House { get; private set; } = null!;
    ReachLabel reach = null!;
    VBoxContainer toasts = null!;
    internal WeekSheet Week { get; private set; } = null!;

    internal DutyPanel duty = null!;
    internal LifePanel life = null!;
    internal HouseholdMenus menus = null!;
    internal HomesSheet homes = null!;
    internal WardrobeSheet wardrobe = null!;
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

    /// <summary>Pace to go back to when Space lets the day run again (main.ts paceMemory).</summary>
    double paceMemory = SimTime.DEFAULT_TIMESCALE;

    /// <summary>The middle of a drawn piece's top (<c>BedFinder.TopOf</c>), for the label that hangs on it; null: where the sim has it.</summary>
    public Func<string, Vector3?>? TopOf { get; set; }
    public Func<int>? ViewedFloor { get; set; }
    /// <summary>Does what the use key does, for a press on the label of the thing in reach.</summary>
    public Action? UseReach { get; set; }

    /// <summary>Who is under a screen point (<c>PlayInput.PersonAt</c>), for the name under the pointer.</summary>
    public Func<Vector2, string?>? PersonAt { get; set; }
    /// <summary>The house the camera looks into; null on the street.</summary>
    public Func<HouseSeen?>? HouseInView { get; set; }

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

    public override void _Ready()
    {
        Layer = 10;
        frame = new Control { Name = "Frame", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Kit.Theme() };
        AddChild(frame);
        frame.AddChild(held);
        frame.AddChild(warm);
        frame.AddChild(shade = new Dimmer());
        reach = new ReachLabel(this);
        frame.AddChild(reach);
        frame.AddChild(person = new PersonLabel(this));

        old = new Control { Name = "Old", TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Prefs.Theme() };
        talk = new TalkBubbles(this);
        pops = new PopLines(this);
        frame.AddChild(talk.Root);
        frame.AddChild(pops.Root);
        frame.AddChild(old);

        toasts = Kit.Column(8);
        toasts.Name = "Toasts";
        frame.AddChild(toasts);
        aside = new AsideColumn(this);
        frame.AddChild(aside);
        frame.AddChild(aside.World);
        frame.MoveChild(aside.World, 1);
        guide = new GuideLine(this);
        who = new WhoBlock(ToggleFeelings, () => purse.Toggle(!purse.Open),
            (need) => { if (state == null) return; Post(new HudCommand.SeeTo(state.AgentId, need)); leave.Ask(state, need); }, GoTo);
        leave = new LeaveNow(this, who);
        // (Behind the labels: a thread that ran over them would strike out their words.)
        frame.AddChild(leave.Thread);
        frame.AddChild(who);
        frame.AddChild(mates = new Housemates(this));
        town = new TownBlock(this);
        frame.AddChild(town);
        frame.AddChild(House = new HouseView(town));
        town.Resized += () => { if (IsNodeReady()) LayoutFixed(); };

        // Over the corner blocks: what opens (old panels still to be replaced stay in OldPanels).
        var over = new Control { Name = "OldPanels", TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Prefs.Theme() };
        panels = over;
        frame.AddChild(over);
        duty = new DutyPanel(this);
        frame.AddChild(dutyPlace);
        dutyPlace.AddChild(duty.Root);
        dutyPlace.AddChild(duty.Sign);
        life = new LifePanel(this);
        frame.AddChild(life.Root);
        card = new ActionCard(this);
        frame.AddChild(queuePlace);
        queuePlace.AddChild(card.Queue);
        frame.AddChild(card.Root);
        menus = new HouseholdMenus(this);
        over.AddChild(menus.People);
        goals = new GoalsPanel(this);
        frame.AddChild(goals.Root);
        pages = new JournalPanel(this);
        over.AddChild(pages.Recap);
        over.AddChild(pages.Root);
        family = new FamilyPanel(this);
        over.AddChild(family.Ask);
        over.AddChild(family.Root);

        // The Thread's own sheets (native 1080p Kit units, directly on frame).
        purse = new PursePanel(this);
        frame.AddChild(purse.Root);
        homes = new HomesSheet(this);
        frame.AddChild(homes.Root);
        wardrobe = new WardrobeSheet(this);
        frame.AddChild(wardrobe.Root);
        picture = new PicturePanel(this);
        frame.AddChild(picture.Root);
        work = new WorkPanel(this);
        frame.AddChild(work.Ask);
        frame.AddChild(work.Root);
        frame.AddChild(guide);
        frame.AddChild(leave);
        frame.AddChild(town.ViewList);
        frame.AddChild(town.MoreList);
        Week = new WeekSheet(this);
        frame.AddChild(Week);

        popups.Track(duty.Root);
        popups.Register(life.Root, life.Toggle);
        popups.Register(family.Root, (open) => family.Toggle(open));
        popups.Register(work.Root, (open) => work.Toggle(open));
        popups.Register(pages.Root, (open) => pages.Toggle(open));
        popups.Register(menus.People, (open) => menus.TogglePeople(open));
        popups.Register(homes.Root, (open) => homes.Toggle(open));
        popups.Register(wardrobe.Root, (open) => wardrobe.Toggle(open));
        popups.Register(picture.Root, (open) => picture.Toggle(open));
        popups.Register(goals.Root, (open) => goals.Toggle(open));
        popups.Register(purse.Root, (open) => purse.Toggle(open));
        popups.Register(card.Root, (open) => { if (!open) card.Close(); });
        popups.Register(town.ViewList, (open) => town.Toggle(town.ViewList, open));
        popups.Register(town.MoreList, (open) => town.Toggle(town.MoreList, open));
        popups.Register(guide.Sheet, guide.Toggle);
        popups.Register(Week, Week.Toggle);
        popups.Register(leave, leave.Toggle);
        foreach (var part in new Control[] { who, mates, guide.Line, leave }) Kit.Block(part, "left");
        foreach (var part in new Control[] { town, House, aside }) Kit.Block(part, "right");
        duty.Root.AddToGroup(Kit.KeepOff);
        town.Tips();
        standing = [who, mates, town, guide, aside, duty.Root, card.Queue, family.Ask, work.Ask, pages.Recap];

        GetViewport().SizeChanged += Relayout;
        Prefs.Changed += Preferred;
        Nav.Changed += Ordered;
        Relayout();
    }

    /// <summary>What the player opens, one at a time, and in the old panels' measure.</summary>
    Control panels = null!;

    /// <summary>The camera goes to the played person, near enough to see them, and stays with them.</summary>
    void GoTo()
    {
        SetFollow(true);
        Post(new HudCommand.Follow(true, Near: true));
    }

    /// <summary>The mood sheet, opened or closed.</summary>
    internal void ToggleFeelings() => life.Toggle(!Kit.Shown(life.Root));

    /// <summary>Where a person's head is, in the old panels' units, or null when they are out of sight or behind the camera.</summary>
    internal Vector2? HeadOf(string agentId)
    {
        if (FaceAt?.Invoke(agentId) is { } face) return Project?.Invoke(face + Vector3.Up * .34f) / OldScale;
        Vector3? at = Anchor?.Invoke(agentId);
        if (at == null)
        {
            var talking = state?.Talks.FirstOrDefault((t) => t.AgentId == agentId);
            if (talking != null) at = new Vector3((float)talking.X, (float)talking.Y - 2.05f, (float)talking.Z);
            else if (Spots?.Invoke(agentId) is { } spot) at = spot;
        }
        if (at is not { } feet || Project?.Invoke(feet + new Vector3(0, 2.05f, 0)) is not { } p) return null;
        return p / OldScale;
    }

    /// <summary>A stand-in for <see cref="Anchor"/> without drawn figures (the preview).</summary>
    internal Func<string, Vector3?>? Spots { get; set; }

    /// <summary>What does not fit just now (<see cref="HudFit"/>).</summary>
    internal System.Collections.Generic.List<string> Fit() => HudFit.Check(frame);

    internal void ClosePopups(Control? except = null) => popups.CloseAll(except);

    internal void Post(HudCommand command) => session?.Post(command);

    internal void EmitPicture(Hearth.View.PictureSettings settings) => PictureChanged?.Invoke(settings);

    void Relayout()
    {
        if (frame == null) return;
        var size = GetViewport().GetVisibleRect().Size;
        AppliedScale = Kit.ScaleFor(size);
        OldScale = Prefs.ScaleFor(size);
        Kit.Sharpen(AppliedScale);
        Scale = new Vector2(AppliedScale, AppliedScale);
        frame.Position = Vector2.Zero;
        frame.Size = held.Size = size / AppliedScale;
        warm.Again(AppliedScale);
        foreach (var layer in new[] { old, panels })
        {
            layer.Scale = Vector2.One * (OldScale / AppliedScale);
            layer.Size = size / OldScale;
        }
        LayoutFixed();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Relayout;
        Prefs.Changed -= Preferred;
        Nav.Changed -= Ordered;
    }

    /// <summary>The player changed a setting or a key.</summary>
    void Preferred()
    {
        Kit.Theme();
        old.Theme = panels.Theme = Prefs.Theme();
        town.Tips();
        if (State != null) aside.Paint(State);
        Relayout();
    }

    /// <summary>Tab goes round the housemates, the guide line, the name block, the menu and the paces (design section 5).</summary>
    void Ordered()
    {
        if (!Nav.On) return;
        static IEnumerable<Control> Stops(Control parent)
        {
            if (!parent.Visible) yield break;
            if (parent is BaseButton { Disabled: false, FocusMode: Control.FocusModeEnum.All }) yield return parent;
            foreach (var child in parent.GetChildren().OfType<Control>())
                foreach (var stop in Stops(child)) yield return stop;
        }
        Nav.Order([.. popups.Open().SelectMany(Stops), .. Stops(aside), .. Stops(card.Queue), .. mates.Stops, guide.Line, .. who.Stops, .. House.Stops, .. town.Stops, .. Stops(aside.World)]);
    }

    /// <summary>Places what stands in the corners and what opens over it.</summary>
    internal void LayoutFixed()
    {
        var size = frame.Size;
        who.Position = new Vector2(34, size.Y - 24 - who.Size.Y);
        town.Position = new Vector2(size.X - 34 - town.Size.X, size.Y - 26 - town.Size.Y);
        House.Position = new Vector2(town.Position.X - 14 - House.Size.X, size.Y - 26 - House.Size.Y);
        // The housemates over the portrait, and the guide line in the same band beside them.
        mates.Position = new Vector2(36, who.Position.Y - 9 - 51);
        guide.Position = new Vector2(36 + (mates.Size.X > 0 ? mates.Size.X + 16 : 0), who.Position.Y - 9 - 46);
        foreach (var (list, button) in new[] { (town.ViewList, town.View), (town.MoreList, town.More) })
        {
            list.Size = list.GetCombinedMinimumSize();
            var middle = town.Position.X + button.Position.X + button.Size.X / 2;
            list.Position = new Vector2(Mathf.Min(middle - list.Size.X / 2, size.X - 34 - list.Size.X), town.Position.Y - 14 - list.Size.Y).Round();
        }
        Week.Place(size, town.Position.Y - 14);
        var leftBottom = (guide.Visible ? guide.Position.Y : who.Position.Y) - 14;
        var rightBottom = town.Position.Y - 14;
        purse.Place(size, leftBottom);
        homes.Place(size, rightBottom);
        wardrobe.Place(size, rightBottom);
        picture.Place(size, rightBottom);
        work.Place(size, rightBottom);
        // (The evening's card has the corner over the menu while it is there.)
        aside.Place(new Vector2(size.X - 34, town.Position.Y - 14 - pages.RecapTaken * OldScale / AppliedScale));
        var wide = Mathf.Min(700, size.X - 68);
        toasts.Size = new Vector2(wide, 0);
        toasts.Position = new Vector2((size.X - wide) / 2, 24);

        leave.Place(mates.Size.X > 0 ? mates.Position.Y : guide.Visible ? guide.Position.Y : who.Position.Y);

        // The old panels, in their own units, over the corner blocks.
        var by = AppliedScale / OldScale;
        var room = panels.Size;
        LeftShelf = (size.Y - (mates.Size.X > 0 ? mates.Position.Y : guide.Visible ? guide.Position.Y : who.Position.Y)) * by;
        RightShelf = (size.Y - town.Position.Y) * by;
        duty.Layout(size, LeftShelf / by);
        life.Layout(size, 148);
        goals.Layout(size, 148);
        menus.Layout(room, RightShelf);
        pages.Layout(room, RightShelf);
        family.Layout(room, RightShelf);
        // Beside the needs; where there is no room between the corners, over the guide line. More than a row of it folds that line.
        float from = who.Position.X + who.Size.X + 14, to = town.Position.X - 14 - HouseView.Room;
        if (to - from > 190) card.Layout(from, to, size.Y - 28);
        else card.Layout(34, aside.Showing ? aside.Position.X - 14 : size.X - 34, guide.Position.Y - 12);
        guide.Crowded = guide.Position.X + guide.Full + 40 > town.Position.X || to - from > 190 && card.Rows > 1;
        StepAside();
        Ordered();
    }

    /// <summary>
    /// What the places of things hang on: how large each is, and what is open. The rest is laid out again when this changes, not at
    /// every look at the world.
    /// </summary>
    int Shape()
    {
        var shape = new HashCode();
        void Of(Control part)
        {
            shape.Add(part.Visible);
            if (part.Visible) { shape.Add(part.Size); shape.Add(part.GetCombinedMinimumSize()); }
        }
        foreach (var part in standing) Of(part);
        foreach (var p in popups.Open()) { shape.Add(p.GetInstanceId()); shape.Add(p.Position); Of(p); }
        shape.Add(pages.RecapTaken);
        shape.Add(card.Rows);
        shape.Add(guide.Full);
        return shape.ToHashCode();
    }

    Control[] standing = [];

    /// <summary>What a pop-up would lie over goes away until it closes. (The action card moves itself instead.)</summary>
    void StepAside()
    {
        var open = popups.Open().Where((p) => p != card.Root).Select((p) => p.GetGlobalRect()).ToList();
        dutyPlace.Visible = !open.Any((r) => r.Intersects(duty.Root.GetGlobalRect()));
        QueueAside();
        aside.Visible = !open.Any((r) => r.Intersects(aside.GetGlobalRect()));
        mates.Visible = !open.Any((r) => r.Intersects(mates.GetGlobalRect()));
        guide.Line.Visible = !open.Any((r) => r.Intersects(guide.Line.GetGlobalRect()));
        guide.Size = guide.Line.Visible ? guide.Line.Size : Vector2.Zero;
        who.Feeling = life.Root.Visible;
    }

    /// <summary>The queue goes away under whatever is open, the action card too.</summary>
    void QueueAside()
    {
        var there = card.Queue.GetGlobalRect();
        var clear = !popups.Open().Any((p) => p.GetGlobalRect().Intersects(there));
        if (queuePlace.Visible != clear) queuePlace.Visible = clear;
    }

    /// <summary>What stands on the frame now, in the old panels' units, for a part that must keep clear of it.</summary>
    internal IEnumerable<Rect2> Standing()
    {
        var by = AppliedScale / OldScale;
        foreach (var part in new Control[] { who, mates, town, House, guide.Line, aside })
            if (part.IsVisibleInTree() && part.Size.X > 1) yield return new Rect2(part.GetGlobalRect().Position * by, part.GetGlobalRect().Size * by);
        if (duty.Sign.IsVisibleInTree()) yield return new Rect2(duty.Sign.Position * by, duty.Sign.Size * by);
        if (duty.Root.IsVisibleInTree()) yield return new Rect2(duty.Root.Position * by, duty.Root.Size * by);
        if (family.Ask.Visible) yield return new Rect2(family.Ask.Position, family.Ask.Size);
        if (work.Ask.Visible) yield return new Rect2(work.Ask.GetGlobalRect().Position * by, work.Ask.GetGlobalRect().Size * by);
        foreach (var p in popups.Open()) if (p != card.Root) yield return new Rect2(p.GetGlobalRect().Position * by, p.GetGlobalRect().Size * by);
    }

    /// <summary>Something of the HUD stands here (a rectangle in units).</summary>
    internal bool Covered(Rect2 at)
    {
        var by = AppliedScale / OldScale;
        var there = new Rect2(at.Position * by, at.Size * by);
        foreach (var r in Standing()) if (r.Intersects(there)) return true;
        return queuePlace.Visible && card.Rows > 0 && card.Queue.GetGlobalRect().Intersects(at);
    }

    internal void PersonShade(Rect2? hole)
    {
        if (hole is { } r) shade.Dim(.19f, r);
        else shade.Dim(0);
    }

    internal int LayoutKey => System.HashCode.Combine(laidFor, aside.LayoutKey, FrameSize, card.Queue.GetRect(), duty.Expanded, CardOpen, guide.Line.Visible);
    internal bool CardOpen => card.Root.Visible;

    /// <summary>Opens More (a preview's <c>--open=more</c>), or View.</summary>
    internal void OpenMore(bool view = false) => town.Toggle(view ? town.ViewList : town.MoreList, true);

    internal Control HomesButton => town.More;
    internal Control PeopleButton => town.People;
    internal Control PictureButton => town.More;
    internal Control JournalButton => town.Journal;
    internal Control FamilyButton => town.More;
    internal void TrackLayer(Control part) => popups.Track(part);
    internal bool AnyPopup => popups.AnyOpen();

    /// <summary>main.ts setPace: the pace buttons, Space and 1–3.</summary>
    public void SetPace(double scale)
    {
        if (scale > 0) paceMemory = scale;
        Post(new HudCommand.Pace(scale));
        town.SetPace(SimTime.MatchingPace(scale));
    }

    /// <summary>The Follow row of View, when the camera is panned free or brought back (hud.setFollow).</summary>
    public void SetFollow(bool on) => town.SetFollow(on);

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
        foreach (var child in toasts.GetChildren().OfType<Caption>())
        {
            if (child.GetMeta("text", "").AsString() == text && !child.HasMeta("leaving"))
            {
                child.SetMeta("born", (double)Godot.Time.GetTicksMsec());
                return;
            }
        }
        var panel = new Caption(22, 11) { SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        panel.SetMeta("text", text);
        panel.SetMeta("born", (double)Godot.Time.GetTicksMsec());
        var label = Kit.Words(text, 20, 620, Kit.Cream);
        if (Kit.WidthOf(label) > 620) label = Kit.Words(text, 20, 620, Kit.Cream, wrap: true, most: 620);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        panel.AddChild(label);
        panel.Visible = false;
        toasts.AddChild(panel);
        // At most three at once: the oldest goes first.
        var live = toasts.GetChildren().OfType<Caption>().Where((p) => !p.HasMeta("leaving")).ToList();
        if (live.Count > 3) Dismiss(live[0]);
        Kit.Show(panel, true, new Vector2(0, -12));
    }

    static void Dismiss(Caption panel)
    {
        if (panel.HasMeta("leaving")) return;
        panel.SetMeta("leaving", true);
        Kit.Show(panel, false, new Vector2(0, -12));
        panel.GetTree().CreateTimer(0.3).Timeout += () => { if (IsInstanceValid(panel)) panel.QueueFree(); };
    }

    // ---- Every frame

    /// <summary>Set to have the HUD's own work timed: milliseconds of script since then, how many frames, and the longest.</summary>
    internal (double Total, int Frames, double Longest)? Cost;

    public override void _Process(double delta)
    {
        if (Cost is not { } cost)
        {
            if (card.Target == null || CardOpen) { Step(delta); return; }
            var start = Godot.Time.GetTicksUsec();
            Step(delta);
            if (CardOpen) GD.Print($"HUD card opened in {(Godot.Time.GetTicksUsec() - start) / 1000.0:0.000} ms");
            return;
        }
        var from = Godot.Time.GetTicksUsec();
        Step(delta);
        var took = (Godot.Time.GetTicksUsec() - from) / 1000.0;
        Cost = (cost.Total + took, cost.Frames + 1, System.Math.Max(cost.Longest, took));
    }

    void Step(double delta)
    {
        while (notices.TryDequeue(out var line)) if (line != session?.State?.Question?.Line) Toast(line);
        if (toasts.GetChildCount() > 0)
        {
            var now = (double)Godot.Time.GetTicksMsec();
            foreach (var child in toasts.GetChildren().OfType<Caption>()) if (now - child.GetMeta("born", now).AsDouble() > 2600) Dismiss(child);
        }
        var next = session?.State;
        if (next != null && next.Stamp != painted)
        {
            painted = next.Stamp;
            Painted++;
            state = next;
            Paint(next);
        }
        // Something grew, a pop-up opened or went, or the evening's card came: the rest makes room.
        var shape = Shape();
        if (shape != laidFor)
        {
            Laid++;
            LayoutFixed();
            laidFor = Shape();
        }
        looked += delta;
        if (looked >= 0.15)
        {
            looked = 0;
            town.See(HouseInView?.Invoke());
        }
        card.Place();
        toasts.Visible = !CardOpen;
        if (CardOpen) QueueAside();
        pages.Tick(delta);
        aside.Follow();
        talk.Place();
        pops.Place(delta);
        reach.Place();
        person.Tick(delta);
        duty.Follow();
    }

    double looked;

    void Paint(HudState s)
    {
        if (s.TimeScale > 0) paceMemory = s.TimeScale;
        who.Paint(s);
        leave.Paint(s);
        mates.Paint(s);
        guide.Paint(s);
        town.Paint(s);
        Week.Paint(s);
        reach.Paint(s);
        duty.Paint(s);
        life.Paint(s);
        menus.Refresh(s);
        homes.Paint(s);
        wardrobe.Paint(s);
        pages.Paint(s);
        card.Paint(s);
        talk.Paint(s);
        goals.Paint(s);
        purse.Paint(s);
        aside.Paint(s);
        family.Paint(s);
        work.Paint(s);
        person.Paint();
        Kit.Show(held, s.TimeScale <= 0 && !Muted, Vector2.Zero);
    }

    // ---- Keys: Escape closes pop-ups; Space and 1–3 set the pace (main.ts).

    public override void _Input(InputEvent e)
    {
        // Tab at rest is the player's own key ("play the next person"): what a click left the focus on does not swallow it.
        if (e is InputEventKey { Pressed: true, Keycode: Key.Tab } && !Nav.On && !popups.AnyOpen() && GetViewport().GuiGetFocusOwner() is { } left and not (LineEdit or TextEdit)) left.ReleaseFocus();
        Nav.See(e);
        if (e is InputEventMouse mouse) person.Pointer = mouse.Position;
        // Escape takes the keyboard out of the HUD again.
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && Nav.On && !popups.AnyOpen() && !card.Expanded && !duty.Expanded && GetViewport().GuiGetFocusOwner() is { } on && frame.IsAncestorOf(on))
        {
            on.ReleaseFocus();
            Nav.On = false;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (aside.AnswerKey(e)) { GetViewport().SetInputAsHandled(); return; }
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight }
            && !Muted && !popups.AnyOpen() && GetViewport().GuiGetFocusOwner() == null)
        {
            Nav.Into(town.Build);
            GetViewport().SetInputAsHandled();
            return;
        }
        if ((e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B }) && (popups.AnyOpen() || card.Expanded || duty.Expanded))
        {
            var top = popups.Latest;
            if (top == duty.Root) duty.Fold();
            else if (top == card.Waiting) card.FoldQueue();
            else if (top == card.Root) { if (!card.Back()) card.Close(); }
            else if (top == life.Root) { if (!life.Back()) life.Toggle(false); }
            else if (top == goals.Root) { if (!goals.Back()) goals.Toggle(false); }
            else if (top != null) popups.Close(top);
            else ClosePopups();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventMouseButton { Pressed: true } click)
        {
            var at = click.Position / AppliedScale;
            menus.ClickedAt(at);
            homes.ClickedAt(at);
            wardrobe.ClickedAt(at);
            pages.ClickedAt(at);
            family.ClickedAt(at);
            work.ClickedAt(at);
            // (A press anywhere else puts away what hangs over the menu; the button itself does its own closing.)
            foreach (var (part, button) in new (Control, Control)[] { (town.ViewList, town.View), (town.MoreList, town.More), (guide.Sheet, guide.Line) })
                if (Kit.Shown(part) && !part.GetGlobalRect().HasPoint(at) && !button.GetGlobalRect().HasPoint(at)) popups.Close(part);
        }
    }

    /// <summary>The keyboard or the pad goes into the HUD, unless it is there.</summary>
    void Enter()
    {
        if (GetViewport().GuiGetFocusOwner() != null) return;
        Nav.On = true;
        Ordered();
        var open = popups.Open().FirstOrDefault();
        if (open != null) FirstFocus(open)?.GrabFocus(); else who.First.GrabFocus();
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (session != null && e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight }) Enter();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key || session == null) return;
        if (key.CtrlPressed || key.AltPressed || key.MetaPressed) return;
        // An arrow or F6 brings the keyboard into the HUD: to the portrait, or what is open. (Tab plays the next person, PlayInput, and goes on from there once it is in.)
        if (key.Keycode is Key.F6 or Key.Up or Key.Down or Key.Left or Key.Right && Prefs.ActionOf(e) is null)
        {
            Enter();
            return;
        }
        switch (Prefs.ActionOf(e))
        {
            // (One on its way out counts as shut: the key opens it again.)
            case "journal":
                pages.Toggle(!Kit.Shown(pages.Root));
                break;
            case "people":
                menus.TogglePeople(!Kit.Shown(menus.People));
                break;
            case "news":
                Week.Toggle(!Week.Open);
                break;
            case "family":
                family.Toggle(!Kit.Shown(family.Root));
                break;
            case "work":
                work.Toggle(!work.IsOpen);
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
}
