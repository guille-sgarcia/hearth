using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Glass;
using Hearth.Hud.Rest;
using Hearth.Menu;
using Caption = Hearth.Hud.Glass.Caption;
using Control = Godot.Control;
using SimTime = Hearth.Core.Sim.Time;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// The play HUD, in light glass (docs/swarm/hud/KIT.md). Bottom left who is played (<see cref="WhoBlock"/>) and what they do
/// (<see cref="QueueStrip"/>); bottom centre the day (<see cref="DayClock"/>); bottom right a row of panels (<see cref="PanelBar"/>); top right
/// the house and the menu (<see cref="HouseBar"/>) with notices under it (<see cref="AsideColumn"/>); top left the guide
/// (<see cref="GuideLine"/>). What opens from those is shown one at a time (<see cref="ClosePopups"/>).
///
/// <para>Add it anywhere in the tree and <see cref="Attach"/> a session. It draws on its own canvas layer, a unit of it
/// being a pixel at 1080 high (<see cref="Glass.Kit.ScaleFor"/>). Some reckoning is still done in the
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
    /// <summary>Everybody drawn now: the middle of their face and their feet. Asked when a ring opens, not on every frame.</summary>
    public Func<IEnumerable<(string Id, Vector3 Face, Vector3 Feet)>>? Bodies { get; set; }

    /// <summary>Picture settings changed in the panel (already saved to user://picture.json): apply them.</summary>
    public event Action<Hearth.View.PictureSettings>? PictureChanged;

    /// <summary>The player's choice of size; 0 follows the window.</summary>
    public float UiScale
    {
        get => (float)Prefs.Now.Interface;
        // (0.85 as a float is 0.85000002, which is none of the sizes there are.)
        set { Prefs.Now.Interface = Math.Round(value, 3); Prefs.Save(); }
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
    bool asleep;
    /// <summary>
    /// Its own steps and keys rest. It is hidden then, so nothing reaches its parts either. (Not by its process mode: that is told to every one
    /// of its two thousand parts, hidden ones too, and took 12 ms of the frame a menu opens in.)
    /// </summary>
    internal bool Asleep
    {
        get => asleep;
        set
        {
            asleep = value;
            if (!value) Ghost(false);
            SetProcess(!value);
            SetProcessInput(!value);
            SetProcessUnhandledInput(!value);
            SetProcessUnhandledKeyInput(!value);
        }
    }

    // The workplace board and the queue stand in these, and are put away while a pop-up lies over it.
    readonly Control queuePlace = new() { Name = "QueuePlace", MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Control guidePlace = new() { Name = "GuidePlace", MouseFilter = Control.MouseFilterEnum.Ignore };
    readonly Control dutyPlace = new() { Name = "DutyPlace", MouseFilter = Control.MouseFilterEnum.Ignore };
    int laidFor;
    /// <summary>How often it was laid out, and painted, so far.</summary>
    internal int Laid { get; private set; }
    internal int Painted { get; private set; }
    /// <summary>Who the label under the pointer names.</summary>
    internal string Named => person.Shown;
    internal bool Held => clock.Held;
    internal bool Warmed => warm.Done;

    // ---- Parts
    Control frame = null!;
    Dimmer shade = null!;
    WhoBlock who = null!;
    /// <summary>The played person's round: where the keyboard goes when what it was on is gone, since a press there does no harm.</summary>
    internal Control Portrait => who.First;
    GuideLine guide = null!;
    DayClock clock = null!;
    PanelBar bar = null!;
    HouseBar top = null!;
    internal QueueStrip queue = null!;
    Housemates mates = null!;
    PersonLabel person = null!;
    internal NeedsPanel needs = null!;
    readonly Warm warm = new();
    CanvasLayer warmth = null!;
    /// <summary>The lane is still coming in (<c>Main</c>).</summary>
    public Func<bool>? Loading { set => warm.Loading = value; }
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
    internal JusticePanel justice = null!;
    internal WorkPanel work = null!;
    internal StoryCardView story = null!;

    /// <summary>Pace to go back to when Space lets the day run again (main.ts paceMemory).</summary>
    double paceMemory = SimTime.DEFAULT_TIMESCALE;

    /// <summary>The middle of a drawn piece's top (<c>BedFinder.TopOf</c>), for the label that hangs on it; null: where the sim has it.</summary>
    public Func<string, Vector3?>? TopOf { get; set; }
    public Func<int>? ViewedFloor { get; set; }
    /// <summary>Does what the use key does, for a press on the label of the thing in reach.</summary>
    public Action? UseReach { get; set; }

    /// <summary>Who is under a screen point (<c>PlayInput.PersonAt</c>), for the name under the pointer.</summary>
    public Func<Vector2, string?>? PersonAt { get; set; }
    /// <summary>Who is in the picture, the nearest first (<c>PlayInput.Near</c>), for a ring opened without the mouse.</summary>
    public Func<IReadOnlyList<string>>? Near { get; set; }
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
        // (On a layer of its own, that works on while the interface rests behind a menu.)
        warmth = new CanvasLayer { Name = "Warmth", Layer = -100, ProcessMode = ProcessModeEnum.Always };
        warm.Covered = () => Muted;
        warmth.AddChild(warm);
        AddChild(warmth);
        frame.AddChild(shade = new Dimmer { Rests = true });
        reach = new ReachLabel(this);
        frame.AddChild(reach);
        frame.AddChild(person = new PersonLabel(this));

        talk = new TalkBubbles(this);
        pops = new PopLines(this);
        frame.AddChild(talk.Root);
        frame.AddChild(pops.Root);

        toasts = Kit.Column(8);
        toasts.Name = "Toasts";
        frame.AddChild(toasts);
        aside = new AsideColumn(this);
        frame.AddChild(aside);
        frame.AddChild(aside.World);
        frame.MoveChild(aside.World, 1);
        guide = new GuideLine(this);
        frame.AddChild(guidePlace);
        guidePlace.AddChild(guide);
        mates = new Housemates(this);
        who = new WhoBlock(mates, ToggleFeelings, () => purse.Toggle(!purse.Open), GoTo, (cause) => life.Explain(cause));
        frame.AddChild(who);
        frame.AddChild(clock = new DayClock(this));
        frame.AddChild(bar = new PanelBar(this));
        frame.AddChild(top = new HouseBar(this));
        queue = new QueueStrip(this);
        frame.AddChild(queuePlace);
        queuePlace.AddChild(queue);
        foreach (var part in new Control[] { bar, top, queue, guide }) part.Resized += () => { if (IsNodeReady()) LayoutFixed(); };

        // Over the corner blocks: what opens.
        duty = new DutyPanel(this);
        frame.AddChild(dutyPlace);
        dutyPlace.AddChild(duty.Root);
        dutyPlace.AddChild(duty.Sign);
        life = new LifePanel(this);
        frame.AddChild(life.Root);
        card = new ActionCard(this);
        frame.AddChild(card.Root);
        menus = new HouseholdMenus(this);
        frame.AddChild(menus.People);
        goals = new GoalsPanel(this);
        frame.AddChild(goals.Root);
        pages = new JournalPanel(this);
        frame.AddChild(pages.Recap);
        frame.AddChild(pages.Root);
        family = new FamilyPanel(this);
        frame.AddChild(family.Root);
        justice = new JusticePanel(this);
        frame.AddChild(justice.Root);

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
        frame.AddChild(work.Root);
        needs = new NeedsPanel(this);
        frame.AddChild(needs.Root);
        frame.AddChild(top.MoreList);
        frame.AddChild(queue.Waits);
        Week = new WeekSheet(this);
        frame.AddChild(Week.Root);
        // (Questions over all that opens: the day goes on, and one that is not seen is lost. Where they stand: SeatQuestions.)
        frame.AddChild(work.Ask);
        frame.AddChild(family.Ask);
        story = new StoryCardView(this);
        frame.AddChild(story.Root);
        frame.MoveChild(aside, -1);
        prepare = [life, needs, goals, menus, pages, family, Week, work];

        popups.Track(duty.Root);
        popups.Register(life.Root, life.Toggle);
        popups.Register(family.Root, (open) => family.Toggle(open));
        popups.Register(justice.Root, justice.Toggle);
        popups.Register(work.Root, (open) => work.Toggle(open));
        popups.Register(pages.Root, (open) => pages.Toggle(open));
        popups.Register(menus.People, (open) => menus.TogglePeople(open));
        popups.Register(homes.Root, (open) => homes.Toggle(open));
        popups.Register(wardrobe.Root, (open) => wardrobe.Toggle(open));
        popups.Register(picture.Root, (open) => picture.Toggle(open));
        popups.Register(goals.Root, (open) => goals.Toggle(open));
        popups.Register(purse.Root, (open) => purse.Toggle(open));
        popups.Register(card.Root, (open) => { if (!open) card.Close(); });
        popups.Register(top.MoreList, top.Toggle);
        popups.Register(queue.Waits, queue.Toggle);
        popups.Register(Week.Root, Week.Toggle);
        popups.Register(needs.Root, needs.Toggle);
        Kit.Block(bar, "right");
        duty.Root.AddToGroup(Kit.KeepOff);
        Tips();
        trail = new Nav.Trail((held) => popups.Of(held) is { } open ? (open, true) : (Array.Find([aside.World, dutyPlace, .. standing], (p) => p == held || p.IsAncestorOf(held)), false), Portrait, bar.Needs);
        standing = [who, clock, bar, top, guide, aside, duty.Root, queue, family.Ask, work.Ask, story.Root, pages.Recap];

        GetViewport().SizeChanged += Relayout;
        Prefs.Changed += Preferred;
        Nav.Changed += Ordered;
        Relayout();
    }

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

    readonly Dictionary<string, Rect2> heads = new();
    ulong headed = ulong.MaxValue;
    /// <summary>Where everybody's head is drawn, hair and all, in units. Worked out once a frame, and only when something asks.</summary>
    internal IReadOnlyDictionary<string, Rect2> Heads()
    {
        var frames = Engine.GetProcessFrames();
        if (frames == headed) return heads;
        headed = frames;
        heads.Clear();
        if (state is not { } s) return heads;
        foreach (var id in s.People.Keys)
        {
            if (FaceAt?.Invoke(id) is not { } face || Project?.Invoke(face) is not { } middle) continue;
            var half = Vector2.One * HalfHead(face, middle);
            heads[id] = new Rect2(middle / AppliedScale - half, half * 2);
        }
        return heads;
    }

    // (Three ways, so that a head seen from above is not a dot.)
    static readonly Vector3[] HeadWays = [Vector3.Up * .27f, Vector3.Right * .2f, Vector3.Back * .2f];

    /// <summary>Half a head as it is drawn there, in units. <paramref name="at"/> is the face's place in pixels; <paramref name="air"/> makes it that much larger.</summary>
    internal float HalfHead(Vector3 face, Vector2 at, float air = 1)
    {
        var half = 0f;
        foreach (var way in HeadWays) if (Project?.Invoke(face + way * air) is { } p) half = Mathf.Max(half, at.DistanceTo(p));
        return half / AppliedScale;
    }

    internal static ChoiceRing.Box BoxOf(Rect2 r) => new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);

    /// <summary>How far a line over somebody moves to lie on no head, on none of these and under nothing of the HUD; null: nowhere.</summary>
    internal Vector2? OffHeads(Rect2 line, Vector2 now, IReadOnlyList<Rect2> others)
    {
        List<ChoiceRing.Box> keeps = [.. Heads().Values.Select(BoxOf), .. others.Select(BoxOf)];
        var screen = new Rect2(Vector2.Zero, FrameSize);
        bool Free(ChoiceRing.Box at)
        {
            var r = new Rect2(at.X, at.Y, at.W, at.H);
            return screen.Encloses(r) && !Covered(r) && !aside.Covers(r);
        }
        return KitRules.OffHeads(BoxOf(line), (now.X, now.Y), keeps, Free) is { } by ? new Vector2(by.X, by.Y) : null;
    }

    /// <summary>A stand-in for <see cref="Anchor"/> without drawn figures (the preview).</summary>
    internal Func<string, Vector3?>? Spots { get; set; }

    /// <summary>What does not fit just now (<see cref="HudFit"/>).</summary>
    internal System.Collections.Generic.List<string> Fit() => HudFit.Check(frame);

    internal void ClosePopups(Control? except = null)
    {
        // (A ring that is still on its way is not seen yet, and goes too.)
        if (card is { Target: not null } && except != card.Root && !CardOpen) card.Close();
        popups.CloseAll(except);
    }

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
        frame.Size = size / AppliedScale;
        Pane.Follow();
        warmth.Scale = Scale;
        warm.Again(AppliedScale);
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
        Tips();
        if (State != null) aside.Paint(State);
        Relayout();
    }

    void Tips()
    {
        clock.Tips();
        bar.Tips();
        top.Tips();
    }

    /// <summary>Tab goes round the housemates, the guide line, the name block, the menu and the paces (design section 5).</summary>
    void Ordered()
    {
        if (!Nav.On) return;
        static IEnumerable<Control> Stops(Control parent)
        {
            if (!parent.Visible) yield break;
            if (parent is BaseButton { Disabled: false, FocusMode: Control.FocusModeEnum.All } or TextField) yield return parent;
            foreach (var child in parent.GetChildren().OfType<Control>())
                foreach (var stop in Stops(child)) yield return stop;
        }
        Nav.Order([.. popups.Open().SelectMany(Stops), .. Stops(work.Ask), .. Stops(family.Ask), .. Stops(story.Root), .. Stops(aside), .. Stops(pages.Recap), .. Stops(queue), .. guide.Stops, .. who.Stops, .. clock.Stops, .. bar.Stops, .. top.Stops, .. Stops(aside.World)]);
    }

    /// <summary>Where the lower right corner of a panel goes: over the row that opens it.</summary>
    internal Vector2 PanelCorner => new(frame.Size.X - Edge, bar.Position.Y - 16);
    internal float PanelRoom => PanelCorner.Y - top.Position.Y - top.Size.Y - 14;

    /// <summary>The air between the screen's edge and what stands at its sides, and at its top and foot.</summary>
    const float Edge = 22, Foot = 20;

    /// <summary>Places what stands in the corners and what opens over it.</summary>
    internal void LayoutFixed()
    {
        var size = frame.Size;
        who.Position = new Vector2(Edge, size.Y - Foot - who.Size.Y);
        queue.Position = new Vector2(Edge, who.Position.Y - 12 - queue.Size.Y);
        clock.Position = new Vector2((size.X - clock.Size.X) / 2, size.Y - Foot - clock.Size.Y).Round();
        bar.Position = new Vector2(size.X - Edge - bar.Size.X, size.Y - Foot - bar.Size.Y);
        // (Where the three do not stand side by side in the middle, the clock goes to the middle of what is left.)
        if (clock.Position.X < who.Position.X + who.Size.X + 14 || clock.Position.X + clock.Size.X + 14 > bar.Position.X)
            clock.Position = new Vector2((who.Position.X + who.Size.X + bar.Position.X - clock.Size.X) / 2, clock.Position.Y).Round();
        top.Position = new Vector2(size.X - Edge - top.Size.X, Foot);
        guide.Position = new Vector2(Edge, Foot);
        top.MoreList.Size = top.MoreList.GetCombinedMinimumSize();
        top.MoreList.Position = new Vector2(size.X - Edge - top.MoreList.Size.X, top.Position.Y + top.Size.Y + 14).Round();
        var leftBottom = (queue.Visible ? queue.Position.Y : who.Position.Y) - 14;
        var corner = PanelCorner;
        purse.Place(size, leftBottom);
        queue.Waits.Fit(new Vector2(Edge + queue.Waits.Size.X, leftBottom), leftBottom - 24);
        foreach (var place in new Action<Vector2, float>[] { homes.Place, wardrobe.Place, picture.Place, work.Place }) place(size, corner.Y);
        needs.Fit();
        Week.Fit();
        life.Fit();
        menus.Fit();
        goals.Fit();
        justice.Fit();
        var wide = Mathf.Min(620, size.X - 2 * (Edge + 440));
        toasts.Size = new Vector2(wide, 0);
        toasts.Position = new Vector2((size.X - wide) / 2, 24);

        // (For what is still reckoned in the old panels' units.)
        var by = AppliedScale / OldScale;
        LeftShelf = (size.Y - leftBottom) * by;
        RightShelf = (size.Y - bar.Position.Y) * by;
        duty.Place(new Vector2(Edge, leftBottom), leftBottom - Foot);
        pages.Layout();
        family.Layout();
        story.Layout();

        // The notices stand under the house bar, or beside a panel that reaches up to them.
        var from = new Vector2(size.X - Edge, top.Position.Y + top.Size.Y + 14);
        var bottom = corner.Y - pages.RecapTaken;
        var beside = popups.Open().Any((open) => open != card.Root && open.GetGlobalRect().Position.X > size.X / 2);
        aside.Place(from, bottom, beside);
        foreach (var open in popups.Open())
        {
            if (open == card.Root || !open.GetGlobalRect().Intersects(new Rect2(aside.Position, aside.Size))) continue;
            from.X = Mathf.Min(from.X, open.GetGlobalRect().Position.X - 14);
            aside.Place(from, bottom, beside: true);
        }
        StepAside();
        SeatQuestions();
        Ordered();
    }

    /// <summary>The cards on show that wait for an answer.</summary>
    IEnumerable<Control> Questions()
    {
        if (aside.Asks && aside.IsVisibleInTree()) yield return aside;
        if (Kit.Shown(work.Ask)) yield return work.Ask;
        if (Kit.Shown(family.Ask)) yield return family.Ask;
        if (Kit.Shown(story.Root)) yield return story.Root;
    }

    int told;
    readonly List<(Control Card, Vector2 Size, Vector2 At)> seated = new();
    Vector2 seatedFrame;
    /// <summary>
    /// The questions that come by themselves and do not wait for ever. At work, and the partner's: in the middle at the top, or as near to that as
    /// it lies on no open panel, nothing else that stands there and nobody's face. A housemate's stays in its corner (<see cref="aside"/>) unless
    /// something is open there. Each is always in sight, and none lies on another: what else stands there gives way, the guide first. Once
    /// placed they stay while nothing comes in their way.
    /// </summary>
    void SeatQuestions()
    {
        const float air = 14;
        var asks = aside.Asks;
        if (!Questions().Any()) { seated.Clear(); told = 0; return; }
        var by = OldScale / AppliedScale;
        List<ChoiceRing.Box> Air(IEnumerable<Rect2> those) => those.Select((r) => BoxOf(r.Grow(air))).ToList();
        // (The ring goes round them, not they round the ring.)
        var open = Air(popups.Open().Where((p) => p != card.Root).Select((p) => p.GetGlobalRect()));
        var stands = Air(Standing(work.Ask, family.Ask, story.Root, guide, aside).Select((r) => new Rect2(r.Position * by, r.Size * by)));
        if (queuePlace.Visible && queue.Visible) stands.Add(BoxOf(queue.GetGlobalRect().Grow(air)));
        // (Its corner is free as long as no panel reaches into it.)
        var corner = BoxOf(new Rect2(aside.Position, aside.Size));
        // A second question may need the corner to keep clear of the clock and portrait.
        var moves = asks && (Questions().Skip(1).Any() || open.Exists((k) => k.Meets(corner.Grown(-1.5f))));
        if (!moves && aside.Visible) stands.Add(corner.Grown(air));
        List<(Control Card, ChoiceRing.Box Own)> cards = [];
        if (moves) cards.Add((aside, corner));
        foreach (var ask in Questions())
        {
            if (ask == aside) continue;
            var size = ask.GetGlobalRect().Size;
            cards.Add((ask, new((frame.Size.X - size.X) / 2, 84, size.X, size.Y)));
        }
        bool Stays((Control Card, ChoiceRing.Box Own) c, int i) => seated[i].Card == c.Card && seated[i].Size == new Vector2(c.Own.W, c.Own.H) &&
            new ChoiceRing.Box(seated[i].At.X, seated[i].At.Y, c.Own.W, c.Own.H).Grown(-1.5f) is var now && !stands.Exists((k) => k.Meets(now));
        if (seatedFrame != frame.Size || seated.Count != cards.Count || cards.Where((c, i) => !Stays(c, i)).Any())
        {
            var room = new ChoiceRing.Box(Edge, Foot, frame.Size.X - 2 * Edge, frame.Size.Y - 2 * Foot);
            List<ChoiceRing.Box> lead = guide.IsVisibleInTree() ? Air([guide.GetGlobalRect()]) : [];
            List<ChoiceRing.Box> mine = [], faces = [];
            foreach (var (id, head) in Heads())
            {
                var box = BoxOf(head.Grow(6));
                if (room.Meets(box)) (id == state?.AgentId ? mine : faces).Add(box);
            }
            List<ChoiceRing.Box> fixedOnes = moves || !asks ? open : [.. open, corner.Grown(air)];
            var boxes = cards.ConvertAll((c) => c.Own);
            var at = KitRules.QuestionSeats(boxes, room, [.. stands, .. lead, .. mine, .. faces], [.. stands, .. mine, .. faces],
                [.. stands, .. lead, .. mine], [.. stands, .. mine], [.. stands, .. lead], stands)
                ?? KitRules.Seats(boxes, room, fixedOnes)
                // (Larger than all the room beside what the player opened: over that.)
                ?? KitRules.Seats(boxes, room, (IReadOnlyList<ChoiceRing.Box>[])[[]]) ?? boxes.ConvertAll((b) => (Mathf.Max(room.X, b.X), Mathf.Max(room.Y, b.Y)));
            seated.Clear();
            seatedFrame = frame.Size;
            for (var i = 0; i < cards.Count; i++) seated.Add((cards[i].Card, new Vector2(boxes[i].W, boxes[i].H), new Vector2(at[i].Item1, at[i].Item2).Round()));
        }
        foreach (var (card, size, at) in seated)
        {
            if (card.GlobalPosition != at) card.GlobalPosition = at;
            var there = new Rect2(at, size);
            if (guidePlace.Visible && there.Intersects(guide.GetGlobalRect())) guidePlace.Visible = false;
            if (queuePlace.Visible && there.Intersects(queue.GetGlobalRect())) queuePlace.Visible = false;
            if (dutyPlace.Visible && there.Intersects(duty.Root.GetGlobalRect())) dutyPlace.Visible = false;
            // (The short lines at the top, three at most, go under it.)
            if (there.Intersects(new Rect2(toasts.Position, new Vector2(toasts.Size.X, 190)))) toasts.Position = new Vector2(toasts.Position.X, there.End.Y + 10);
        }
        // (A ring that is open goes out of the way of one that has just come.)
        var places = new HashCode();
        foreach (var question in Questions()) places.Add(question.GetGlobalRect());
        var now = places.ToHashCode();
        if (now == told) return;
        told = now;
        if (CardOpen) Callable.From(card.Again).CallDeferred();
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
        // (Wrapped words know their height only once they have been laid out, and what scrolls does not tell it to the panel. Looked at once a frame,
        // never answered from within the layout itself: that can go round for ever in one frame.)
        foreach (var ask in new[] { work.Ask, story.Root }) if (ask.Visible) shape.Add(ask.Body.GetCombinedMinimumSize());
        return shape.ToHashCode();
    }

    Control[] standing = [];
    Nav.Trail? trail;

    /// <summary>What a pop-up would lie over goes away until it closes. (The action card moves itself instead.)</summary>
    void StepAside()
    {
        var open = popups.Open().Where((p) => p != card.Root).Select((p) => p.GetGlobalRect()).ToList();
        dutyPlace.Visible = !open.Any((r) => r.Intersects(duty.Root.GetGlobalRect()));
        QueueAside();
        // (With a question on it, it goes elsewhere instead: SeatQuestions.)
        aside.Visible = aside.Asks || aside.Position.X > Edge && !open.Any((r) => r.Intersects(aside.GetGlobalRect()));
        // (The board of the workplace too: in a low window it needs the whole side.)
        if (duty.Expanded) open.Add(duty.Root.GetGlobalRect());
        guidePlace.Visible = !open.Any((r) => r.Intersects(guide.GetGlobalRect()));
        bar.Lit();
        LitSubpages();
        who.Feeling = life.Root.Visible;
    }

    void LitSubpages()
    {
        if (family.Open) bar.People.On = true;
        if (justice.Open) bar.Journal.On = true;
    }

    /// <summary>The queue goes away under whatever is open, the action card too.</summary>
    void QueueAside()
    {
        var there = queue.GetGlobalRect();
        var clear = !popups.Open().Any((p) => p.GetGlobalRect().Intersects(there));
        if (queuePlace.Visible != clear) queuePlace.Visible = clear;
    }

    /// <summary>What stands on the frame now, in the old panels' units, for a part that must keep clear of it.</summary>
    /// <param name="but">Left out.</param>
    internal IEnumerable<Rect2> Standing(params Control[] but)
    {
        var by = AppliedScale / OldScale;
        foreach (var part in new Control[] { who, clock, bar, top, guide, aside })
            if (!but.Contains(part) && part.IsVisibleInTree() && part.Size.X > 1) yield return new Rect2(part.GetGlobalRect().Position * by, part.GetGlobalRect().Size * by);
        if (duty.Sign.IsVisibleInTree()) yield return new Rect2(duty.Sign.Position * by, duty.Sign.Size * by);
        if (duty.Root.IsVisibleInTree()) yield return new Rect2(duty.Root.Position * by, duty.Root.Size * by);
        if (family.Ask.Visible && !but.Contains(family.Ask)) yield return new Rect2(family.Ask.GetGlobalRect().Position * by, family.Ask.GetGlobalRect().Size * by);
        if (pages.Recap.Visible) yield return new Rect2(pages.Recap.GetGlobalRect().Position * by, pages.Recap.GetGlobalRect().Size * by);
        if (work.Ask.Visible && !but.Contains(work.Ask)) yield return new Rect2(work.Ask.GetGlobalRect().Position * by, work.Ask.GetGlobalRect().Size * by);
        if (story.Root.Visible && !but.Contains(story.Root)) yield return new Rect2(story.Root.GetGlobalRect().Position * by, story.Root.GetGlobalRect().Size * by);
        foreach (var p in popups.Open()) if (p != card.Root) yield return new Rect2(p.GetGlobalRect().Position * by, p.GetGlobalRect().Size * by);
    }

    // A notice pushed down by a question can reach the labels over the street.
    Rect2 Notices => toasts.Visible && toasts.GetChildCount() > 0
        ? new Rect2(toasts.Position, toasts.GetCombinedMinimumSize().Max(new Vector2(toasts.Size.X, 0))) : default;

    /// <summary>Something of the HUD stands here (a rectangle in units).</summary>
    internal bool Covered(Rect2 at)
    {
        var by = AppliedScale / OldScale;
        if (Notices.Intersects(at)) return true;
        var there = new Rect2(at.Position * by, at.Size * by);
        foreach (var r in Standing()) if (r.Intersects(there)) return true;
        return queuePlace.Visible && queue.Visible && queue.GetGlobalRect().Intersects(at);
    }

    internal void PersonShade(Rect2? hole)
    {
        if (hole is { } r) shade.Dim(.19f, r);
        else shade.Dim(0);
    }

    internal int LayoutKey => System.HashCode.Combine(HashCode.Combine(laidFor, Notices), aside.LayoutKey, FrameSize, queue.GetRect(), duty.Expanded, CardOpen, guidePlace.Visible, guide.Size);
    internal bool CardOpen => card.Root.Visible;

    /// <summary>Opens More (a preview's <c>--open=more</c>).</summary>
    internal void OpenMore() => top.Toggle(true);

    internal Control WeekButton => clock.Hour;
    internal Control HomesButton => top.Homes;
    internal Control PeopleButton => bar.People;
    internal Control GoalsButton => bar.Goals;
    internal Control WorkButton => bar.Work;
    internal Control SkillsButton => bar.Skills;
    internal Control MoodButton => bar.Mood;
    internal Control NeedsButton => bar.Needs;
    internal Control JournalButton => bar.Journal;
    internal Control FamilyButton => top.More;
    internal void TrackLayer(Control part) => popups.Track(part);
    internal bool AnyPopup => popups.AnyOpen();

    /// <summary>main.ts setPace: the pace buttons, Space and 1–3.</summary>
    public void SetPace(double scale)
    {
        if (scale > 0) paceMemory = scale;
        Post(new HudCommand.Pace(scale));
        clock.SetPace(SimTime.MatchingPace(scale));
    }

    /// <summary>The camera button, when the camera is panned free or brought back (hud.setFollow).</summary>
    public void SetFollow(bool on) => top.SetFollow(on);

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

    /// <summary>The ring by a key or the pad: over what is in reach, else the nearest person in view; once more, over the next of them.</summary>
    void Choices()
    {
        // (A door or the workplace has one thing to do and no ring: the pad's button does what the label says.)
        if (Nav.Pad && card.Target == null && state?.Reach is { Kind: not ("object" or "person"), Verb.Length: > 0 } && UseReach != null) { UseReach(); return; }
        var reach = state?.Reach switch
        {
            { Kind: "object" } thing => thing.Id,
            { Kind: "person" } other => Hearth.Core.Sim.SocialOffers.PERSON_TARGET + other.Id,
            _ => "",
        };
        var next = KitRules.NextTarget(reach, Near?.Invoke() ?? [], card.Target);
        if (next.Length == 0) { Toast("Nobody is in view, and nothing is at hand"); return; }
        Nav.On = true;
        if (next != card.Target) OpenCard(next);
    }

    /// <summary>What the played person's own tile and the orange pill say already, and what comes up as a card (<see cref="StoryCardView"/>).</summary>
    bool Known(string line) => line.EndsWith(" has something to decide") && (State?.Story is not { } up || line.StartsWith(up.Title + ": ")) || State is { } s && s.Name.Split(' ')[0] is { Length: > 0 } me && (line == $"{me} is starving" || line == $"{me} is exhausted");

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
        var label = Kit.Words(text, 20, 620, Kit.Ink);
        if (Kit.WidthOf(label) > 620) label = Kit.Words(text, 20, 620, Kit.Ink, wrap: true, most: 620);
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

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut) KitButton.LetGo();
    }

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
        if (took > 10) Hearth.View.LongFrames.Did("the HUD in all", from);
    }

    void Step(double delta)
    {
        var warming = prepared < prepare.Length || warmHome || warmBook;
        var started = warming ? Godot.Time.GetTicksUsec() : 0;
        while (notices.TryDequeue(out var line)) if (line != session?.State?.Question?.Line && !Known(line)) Toast(line);
        if (toasts.GetChildCount() > 0)
        {
            var now = (double)Godot.Time.GetTicksMsec();
            foreach (var child in toasts.GetChildren().OfType<Caption>()) if (now - child.GetMeta("born", now).AsDouble() > 2600) Dismiss(child);
        }
        var next = session?.State;
        // (Not between the press and the letting go of a button: made anew, it would lose the press. In the frame after that it is.)
        if (next != null && next.Stamp != painted && !KitButton.Held)
        {
            KitButton.LetGo();
            painted = next.Stamp;
            Painted++;
            state = next;
            Paint(next);
            Changed(next);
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
            guide.Look(looked);
            looked = 0;
            top.See(HouseInView?.Invoke());
        }
        if (!Muted && Nav.Alone == null) trail?.Step(GetViewport());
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
        if (next != null) Compile();
        if (!warming || next == null || AnyPopup) return;
        // While nobody sees it, as much as goes into a short while. In play one thing now and then, once the lane is in and on a quiet frame:
        // a panel takes the frame it is made ready in for itself.
        if (Unseen?.Invoke() == true)
            do Ready(next); while (!Prepared && Godot.Time.GetTicksUsec() - started < 25000);
        else if (warm.Loading?.Invoke() != true && ++rested > 20 && Godot.Time.GetTicksUsec() - started < 750) Ready(next);
    }

    /// <summary>Makes the next thing ready that would otherwise hold up its first opening. (What is opened before its turn readies itself.)</summary>
    void Ready(HudState next)
    {
        rested = 0;
        var since = Godot.Time.GetTicksUsec();
        var what = "ring";
        if (!card.Prepare())
        {
            if (prepared < prepare.Length) { what = prepare[prepared].GetType().Name; prepare[prepared++].Prepare(next); }
            else if (warmHome) { (warmHome, what) = (false, "Family again"); family.Prepare(next); }
            else if (warmBook) { (warmBook, what) = (false, "Journal again"); pages.Prepare(next); }
        }
        Hearth.View.LongFrames.Did(what + " made ready", since);
    }

    /// <summary>Something lies over all of the HUD and the lane (the cover of a start, the menu while a day is opened).</summary>
    public Func<bool>? Unseen { get; set; }
    /// <summary>Family or the Journal holds something else now: filled again before it is opened.</summary>
    void Changed(HudState next)
    {
        if (next.Family is { } home && !ReferenceEquals(warmedKin, home.Kin))
        {
            warmedKin = home.Kin;
            warmHome = !family.Open && prepared == prepare.Length;
        }
        if (!ReferenceEquals(warmedBook, next.Journal))
        {
            warmedBook = next.Journal;
            warmBook = !pages.Open && prepared == prepare.Length;
        }
    }

    /// <summary>
    /// What first runs when something is opened is compiled beside the game from the first moment, the menu behind Escape before the rest:
    /// whoever presses a key while its code is being compiled waits for it.
    /// </summary>
    void Compile()
    {
        if (compiled) return;
        compiled = true;
        Warm.Compile(typeof(Hearth.Menu.MenuLayer), typeof(Hearth.Menu.GameMenus), typeof(ActionCard), typeof(RingOffers), typeof(ChoiceRing), typeof(KitRules), typeof(Dimmer), typeof(Nav), typeof(Kit),
            typeof(Pill), typeof(RoundButton), typeof(HeadRound), typeof(Likeness), typeof(GlassPanel), typeof(GlassCard), typeof(Snap),
            typeof(InfoPanel), typeof(HouseholdMenus), typeof(NeedsPanel), typeof(LifePanel), typeof(GoalsPanel), typeof(JournalPanel), typeof(FamilyPanel), typeof(StoryCardView),
            typeof(Hearth.Build.BuildHud), typeof(Hearth.Build.BuildMode), typeof(Hearth.Build.Thumbs));
    }

    // ---- Getting ready behind a menu, where its own steps rest

    /// <summary>The next part to paint; frames it has stood there unseen; who it is being painted for.</summary>
    int ahead, unseen, paused;
    string? paintingFor;

    /// <summary>Another day was put in, behind a menu, and the state is of that one: nothing of the day before is left standing, and it is painted anew.</summary>
    public void Another()
    {
        (ahead, unseen, paintingFor) = (0, 0, null);
        notices.Clear();
        foreach (var child in toasts.GetChildren()) { toasts.RemoveChild(child); child.QueueFree(); }
        pages.Forget();
        family.Forget();
        story.Forget();
        work.Forget();
        aside.Forget();
    }

    /// <summary>
    /// A frame of it, while a menu lies over the game and this rests. At the title one small thing now and then: the player reads and chooses
    /// meanwhile. While a day is opened (<paramref name="hurry"/>) as much as goes into a short while, and then it stands there unseen for two
    /// frames, so that what is only made when it is drawn is made too.
    /// </summary>
    public void GetReady(bool hurry)
    {
        if (!asleep || session?.State is not { } next) return;
        Compile();
        if (!hurry && ++paused % 4 != 0) return;
        // (The first state of another day may still be of whoever was played in the one before.)
        if (paintingFor != next.AgentId) (ahead, unseen, paintingFor) = (0, 0, next.AgentId);
        state = next;
        var from = Godot.Time.GetTicksUsec();
        if (painters.Length == 0) NameParts();
        do
        {
            if (ahead < painters.Length) PaintAhead(next);
            else if (!Prepared) Ready(next);
            else
            {
                if (hurry) { Ghost(true); unseen++; }
                return;
            }
        }
        while (hurry && Godot.Time.GetTicksUsec() - from < 25000);
    }

    void PaintAhead(HudState next)
    {
        var (name, paint) = painters[ahead++];
        var from = Godot.Time.GetTicksUsec();
        // (The evening's card and a question come up by themselves: when somebody is there to see them.)
        if (name is not ("pages.CheckRecap" or "family.CheckQuestion" or "story.Paint")) paint(next);
        Hearth.View.LongFrames.Did($"{name} ahead", from);
        if (ahead < painters.Length) return;
        Painted++;
        Changed(next);
        LayoutFixed();
        laidFor = Shape();
    }

    /// <summary>Drawn, and not to be seen or pressed.</summary>
    void Ghost(bool on)
    {
        if (frame == null || on == ghost) return;
        ghost = on;
        frame.Modulate = on ? Colors.Transparent : Colors.White;
        frame.MouseBehaviorRecursive = on ? Control.MouseBehaviorRecursiveEnum.Disabled : Control.MouseBehaviorRecursiveEnum.Inherited;
        frame.FocusBehaviorRecursive = on ? Control.FocusBehaviorRecursiveEnum.Disabled : Control.FocusBehaviorRecursiveEnum.Inherited;
        if (on) Visible = true;
    }
    bool ghost;

    /// <summary>All that is made ready for a day is ready: behind a menu for this very day.</summary>
    public bool Ahead => Prepared && (!asleep || paintingFor != null && ahead == painters.Length && unseen >= 2);
    /// <summary>Who the last state painted is of.</summary>
    public string? PaintedFor => state?.AgentId;

    /// <summary>It has been drawn once, and every panel has been filled once.</summary>
    public bool Prepared => Painted > 0 && prepared == prepare.Length && !warmHome && !warmBook;
    int rested;
    bool compiled;

    double looked;
    InfoPanel[] prepare = [];
    int prepared;
    bool warmHome, warmBook;
    IReadOnlyDictionary<string, HudKin>? warmedKin;
    HudJournal? warmedBook;

    /// <summary>While its work is timed: the part that took longest in one go, and whether memory was being cleared up meanwhile.</summary>
    internal (string Part, double Took, bool Cleared) Slowest;
    (string Name, System.Action<HudState> Paint)[] painters = [];

    void Paint(HudState s)
    {
        if (s.TimeScale > 0) paceMemory = s.TimeScale;
        if (painters.Length == 0) NameParts();
        if (Cost == null)
        {
            foreach (var (name, paint) in painters)
            {
                var from = Godot.Time.GetTicksUsec();
                paint(s);
                if (Hearth.View.LongFrames.On && Godot.Time.GetTicksUsec() - from > 5000) Hearth.View.LongFrames.Did(name, from);
            }
            return;
        }
        foreach (var (name, paint) in painters)
        {
            var (from, cleared) = (Godot.Time.GetTicksUsec(), System.GC.CollectionCount(0));
            paint(s);
            var took = (Godot.Time.GetTicksUsec() - from) / 1000.0;
            if (took > Slowest.Took) Slowest = (name, took, System.GC.CollectionCount(0) != cleared);
        }
    }

    /// <summary>What a painting is made of, in its order.</summary>
    void NameParts() =>
        painters =
        [
            ("who.Paint", (s) => who.Paint(s)),
            ("needs.Paint", (s) => needs.Paint(s)),
            ("guide.Paint", (s) => guide.Paint(s)),
            ("clock.Paint", (s) => clock.Paint(s, Muted)),
            ("bar.Paint", (s) => bar.Paint(s)),
            ("LitSubpages", (s) => LitSubpages()),
            ("top.Paint", (s) => top.Paint(s)),
            ("queue.Paint", (s) => queue.Paint(s)),
            ("Week.Paint", (s) => Week.Paint(s)),
            ("reach.Paint", (s) => reach.Paint(s)),
            ("duty.Paint", (s) => duty.Paint(s)),
            ("life.Paint", (s) => life.Paint(s)),
            ("menus.Paint", (s) => menus.Paint(s)),
            ("homes.Paint", (s) => homes.Paint(s)),
            ("wardrobe.Paint", (s) => wardrobe.Paint(s)),
            ("pages.CheckRecap", (s) => pages.CheckRecap(s.Journal)),
            ("pages.Paint", (s) => pages.Paint(s)),
            ("card.Paint", (s) => card.Paint(s)),
            ("talk.Paint", (s) => talk.Paint(s)),
            ("goals.Paint", (s) => goals.Paint(s)),
            ("purse.Paint", (s) => purse.Paint(s)),
            ("work.Paint", (s) => work.Paint(s)),
            ("story.Paint", (s) => story.Paint(s)),
            ("aside.Paint", (s) => aside.Paint(s)),
            ("family.CheckQuestion", (s) => family.CheckQuestion(s.Family?.Ask)),
            ("family.Paint", (s) => family.Paint(s)),
            ("justice.Paint", (s) => justice.Paint(s)),
            ("person.Paint", (s) => person.Paint()),
        ];

    // ---- Keys: Escape closes pop-ups; Space and 1–3 set the pace (main.ts).

    public override void _Input(InputEvent e)
    {
#if DEBUG
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F8 } && justice.Preview())
        {
            GetViewport().SetInputAsHandled();
            return;
        }
#endif
        // (A sheet over all of it has the keys, and the mouse.)
        if (Nav.Alone != null) return;
        // Tab at rest is the player's own key ("play the next person"); with a panel open it goes on in the panel.
        Nav.See(e, GetViewport(), open: popups.AnyOpen());
        if (e is InputEventKey { Pressed: true, Keycode: Key.Tab } && popups.AnyOpen() && GetViewport().GuiGetFocusOwner() == null) { Enter(); return; }
        if (e is InputEventMouse mouse) person.Pointer = mouse.Position;
        // Escape takes the keyboard out of the HUD again.
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } && Nav.On && !popups.AnyOpen() && !duty.Expanded && GetViewport().GuiGetFocusOwner() is { } on && frame.IsAncestorOf(on))
        {
            on.ReleaseFocus();
            Nav.On = false;
            GetViewport().SetInputAsHandled();
            return;
        }
        if (aside.AnswerKey(e)) { GetViewport().SetInputAsHandled(); return; }
        // (From wherever the focus is: A would press that.)
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.RightShoulder } && state != null && !Muted && frame.Visible && !Nav.Typing(GetViewport()))
        {
            Choices();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight }
            && !Muted && !popups.AnyOpen() && GetViewport().GuiGetFocusOwner() == null)
        {
            Nav.Into(bar.Needs);
            GetViewport().SetInputAsHandled();
            return;
        }
        // (A ring on its way is called off.)
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B } && card.Target != null && !CardOpen && !popups.AnyOpen())
        {
            card.Close();
            GetViewport().SetInputAsHandled();
            return;
        }
        if ((e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || e is InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B }) && (popups.AnyOpen() || duty.Expanded))
        {
            var last = popups.Latest;
            if (last == duty.Root) duty.Fold();
            else if (last == card.Root) { if (!card.Back()) card.Close(); }
            else if (last == life.Root) { if (!life.Back()) life.Toggle(false); }
            else if (last == menus.People) { if (!menus.Back()) menus.TogglePeople(false); }
            else if (last == family.Root) { if (!family.Back()) family.Toggle(false); }
            else if (last == justice.Root) { if (!justice.Back()) justice.Toggle(false); }
            else if (last == needs.Root) { if (!needs.Back()) needs.Toggle(false); }
            else if (last == goals.Root) { if (!goals.Back()) goals.Toggle(false); }
            else if (last != null) popups.Close(last);
            else ClosePopups();
            GetViewport().SetInputAsHandled();
            return;
        }
        // (With none open Escape opens the pause menu: not when it was meant for a panel that shut a moment before.)
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && popups.JustShut) { GetViewport().SetInputAsHandled(); return; }
        // (The left button alone: the wheel and the right one move the camera, and the panel stays.)
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            var at = click.Position / AppliedScale;
            // (An answer to a question beside what is open does not shut that.)
            foreach (var question in Questions()) if (question.GetGlobalRect().HasPoint(at)) return;
            menus.ClickedAt(at);
            homes.ClickedAt(at);
            wardrobe.ClickedAt(at);
            pages.ClickedAt(at);
            family.ClickedAt(at);
            justice.ClickedAt(at);
            work.ClickedAt(at);
            // (A press anywhere else puts away what hangs over the menu; the button itself does its own closing.)
            foreach (var (part, button) in new (Control, Control)[] { (top.MoreList, top.More), (queue.Waits, queue) })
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
            case "ring":
                Choices();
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
