using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Work and skills (core/Sim/Work), in cards: the post and what the next one asks for, other places taking people on, the nine skills and
/// what they bring, what there is to sell and mend, and how the home lives. A card says what matters now; pressed, it says the rest.
/// <see cref="Ask"/>: the dilemma card when something comes up at work.
/// </summary>
public sealed class WorkPanel : InfoPanel
{
    const float AskWidth = 460;
    static readonly (string Id, string Label)[] TABS = { ("work", "Work"), ("skills", "Skills"), ("trade", "Trade"), ("home", "Living") };

    public GlassPanel Ask { get; }
    readonly VBoxContainer skills = Kit.Column(8), rest = Kit.Column(10), askBody;
    readonly Segments tabs;
    readonly Dictionary<string, SkillCard> cards = new();
    /// <summary>The cards that are unfolded; they stay so when the page is made anew.</summary>
    readonly HashSet<string> opened = new();
    string tab = "work", drawn = "", asked = "";
    Vector2 frameSize;
    float bottomLimit;

    public WorkPanel(GameHud hud) : base(hud, "Work and skills", "Work")
    {
        tabs = new Segments(TABS.Select((t) => t.Label).ToArray(), "Work", (label) => Page(TABS.First((t) => t.Label == label).Id)) { Name = "WorkTabs" };
        Root.Top.AddChild(tabs);
        Root.Body.AddChild(rest);
        Root.Body.AddChild(skills);
        skills.Visible = false;
        skills.AddChild(Kit.Words("Learnt by doing. A lesson helps, every other day.", 18, 560, Kit.Soft, wrap: true));
        foreach (var id in Skills.IDS)
        {
            var card = new SkillCard(id, this);
            cards[id] = card;
            skills.AddChild(card.Card);
        }

        // (Put by with its x, it is one of the notices until it is taken up again or its time is over.)
        Ask = new GlassPanel("At work", AskWidth) { Name = "WorkAsk", Visible = false };
        Ask.Closed += () => { putBy = up; Again(); };
        askBody = Ask.Body;
    }

    /// <summary>The page it is on.</summary>
    public string Tab => tab;
    public bool IsOpen => Kit.Shown(Root);
    protected override Control ButtonOnTray => tab == "skills" ? hud.SkillsButton : hud.WorkButton;

    void Page(string id)
    {
        tab = id;
        tabs.Chosen = TABS.First((t) => t.Id == id).Label;
        Root.Rewind();
        if (!Open) return;
        if (hud.State is { } s) Fill(s);
        Fit();
        // (The row under it marks Work or Skills.)
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    /// <summary>Opens it at a page, or turns to that page when it is open.</summary>
    public void Toggle(bool on, string? at)
    {
        var turned = on && Open;
        if (on && at != null && TABS.Any((t) => t.Id == at)) Page(at);
        Toggle(on);
        // (Already open it only turned its page: the keyboard goes into it all the same.)
        if (turned) Nav.Into(First, Root);
    }

    public new void Paint(HudState s)
    {
        PaintAsk(s, s.WorkAsk);
        base.Paint(s);
    }

    void Send(string what, string target = "")
    {
        if (hud.State != null) hud.Post(new HudCommand.Work(hud.State.AgentId, what, target));
    }

    /// <summary>What came up at work, was put by, and waits still.</summary>
    public WorkAsk? PutBy { get; private set; }
    /// <summary>The same with its name in front: "Mira, at the Harbor".</summary>
    public string PutByTitle { get; private set; } = "";
    string putBy = "", up = "";

    /// <summary>The notice was pressed: the card is up again.</summary>
    internal void TakeUp()
    {
        putBy = "";
        Again();
        Nav.Into(askBody.GetChildren().OfType<GlassCard>().FirstOrDefault(), Ask);
    }

    /// <summary>Another day was put in: nothing of the one before is left standing.</summary>
    internal void Forget()
    {
        (asked, putBy, up, PutBy) = ("", "", "", null);
        Kit.Gone(Ask);
    }

    void Again()
    {
        if (hud.State is not { } s) return;
        PaintAsk(s, s.WorkAsk);
        hud.story.Paint(s);
        hud.aside.Paint(s);
        hud.LayoutFixed();
    }

    void PaintAsk(HudState s, WorkAsk? waits)
    {
        if (waits == null) putBy = "";
        var whose = waits == null ? "" : waits.Name.Length > 0 ? waits.Name : s.Name.Split(' ')[0];
        PutByTitle = waits == null ? "" : $"{whose}, at the {waits.Place}";
        PutBy = waits != null && $"{waits.Id}|{waits.Who}" == putBy ? waits : null;
        var ask = PutBy == null ? waits : null;
        if (ask != null) up = $"{ask.Id}|{ask.Who}";
        var key = ask == null ? "" : $"{ask.Id}|{ask.Who}|{PutByTitle}";
        if (key == asked) return;
        asked = key;
        if (ask == null) { Kit.Show(Ask, false); return; }
        HudParts.Clear(askBody);
        Ask.Title = PutByTitle;
        askBody.AddChild(StoryCardView.Words(ask.Text, 19, 560, Kit.Ink, AskWidth - 52));
        foreach (var (answer, which) in new[] { (ask.First, "first"), (ask.Second, "second") })
        {
            var pick = which;
            var face = Kit.Column(2);
            face.AddChild(StoryCardView.Words(answer.Label, 20, 700, Kit.Ink, AskWidth - 84));
            face.AddChild(StoryCardView.Words(answer.Hint, 18, 540, Kit.Soft, AskWidth - 84));
            askBody.AddChild(new GlassCard(face, () => hud.Post(new HudCommand.Work(ask.Who, "answer", $"{pick}|{ask.Id}")), answer.Hint) { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        }
        if (ask.By.Length > 0) askBody.AddChild(StoryCardView.Words(ask.By, 18, 560, Kit.Soft, AskWidth - 52));
        Kit.Show(Ask, true);
        Place(frameSize, bottomLimit);
    }

    protected override void Fill(HudState s)
    {
        var work = s.Work;
        skills.Visible = work != null && tab == "skills";
        rest.Visible = !skills.Visible;
        if (skills.Visible) { FillSkills(work!); return; }
        var duty = s.Duties.FirstOrDefault((d) => d.WorkplaceId == s.OnDuty);
        var next = work == null ? "none" : string.Join("|", tab, s.AgentId, tab switch
        {
            "work" => string.Join("|", s.OnShift, duty?.WorkplaceId, duty?.Attendance, duty?.RoutineDone, duty?.Running, duty?.Open, duty?.Choice, duty?.Demand,
                work.Title, work.Place, work.Hours, work.Rung, work.Standing, work.Boss, work.Crew, work.Today, work.Way, work.Raise, string.Join(",", work.Needs), string.Join(",", work.Openings)),
            "trade" => string.Join(",", work.Goods) + string.Join(",", work.Repairs) + work.Stall + Handy(work),
            _ => work.Table + work.Heads + string.Join(",", work.Worn),
        });
        if (next == drawn) return;
        drawn = next;
        using var kept = Nav.Keep(Root);
        HudParts.Clear(rest);
        if (work == null) Tell("Work is for grown people, in a game with the day's costs.");
        else if (tab == "work") FillWork(work, duty, s.OnShift);
        else if (tab == "trade") FillTrade(work);
        else FillHome(work);
    }

    // ---- Parts

    void Head(string text) => rest.AddChild(Kit.Words(text, 21, 720));
    void Tell(string text) => rest.AddChild(Kit.Words(text, 18, 560, Kit.Soft, wrap: true));

    /// <summary>A small icon and a line.</summary>
    static Control Line(string icon, string text, Color tone)
    {
        var row = Kit.Row(8);
        row.AddChild(Kit.Icon(icon, 18, tone));
        var words = Kit.Words(text, 18, 560, tone, wrap: true);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(words);
        return row;
    }

    /// <summary>A card that is read, with buttons of its own on it.</summary>
    static Control Sheet(Control inside)
    {
        var sheet = new GlassSheet(14) { Glaze = Glaze.Card, MouseFilter = Control.MouseFilterEnum.Ignore };
        sheet.AddChild(inside);
        return sheet;
    }

    /// <summary>A card that is pressed to do what it says.</summary>
    void Offer(string icon, string title, string note, string price, string why, string tip, System.Action press, bool chosen = false)
    {
        var heading = new Heading(Kit.Icon(icon, 26, Kit.IconInk));
        heading.Set(title, why.Length == 0 ? note : note.Length == 0 ? why : $"{note}. {why}");
        if (price.Length > 0)
        {
            var cost = Kit.Words(price, 18, 720, Kit.Plus, figures: true);
            cost.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            heading.Row.AddChild(cost);
        }
        var card = new GlassCard(heading.Row, press, tip) { On = chosen };
        card.Refuse(why.Length > 0 ? why : null);
        rest.AddChild(card);
    }

    /// <summary>A card with an icon, a title and what matters now; pressed, it opens and says the rest.</summary>
    sealed class Fold
    {
        public readonly GlassCard Card;
        /// <summary>Always there, under the title; and only while it is open.</summary>
        public readonly VBoxContainer Front = Kit.Column(6), More = Kit.Column(8);
        readonly HBoxContainer top = Kit.Row(12);
        readonly Label title = Kit.Words("", 21, 740, wrap: true), note;
        readonly TextureRect caret = Kit.Icon("caret-down", 20, Kit.IconInk);
        readonly HashSet<string> opened;
        readonly string id;
        Control? act;

        /// <param name="whole">Its note takes the lines it needs; else it is one line, and the whole of it stands in the card.</param>
        public Fold(string icon, string id, HashSet<string> opened, bool whole)
        {
            (this.id, this.opened) = (id, opened);
            var row = Kit.Row(12);
            var picture = Kit.Icon(icon, 26, Kit.IconInk);
            picture.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(picture);
            var column = Kit.Column(4);
            column.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            top.AddChild(title);
            top.AddChild(caret);
            column.AddChild(top);
            note = Kit.Words("", 18, 560, Kit.Soft, wrap: whole);
            if (!whole) note.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            column.AddChild(note);
            column.AddChild(Front);
            column.AddChild(More);
            row.AddChild(column);
            Card = new GlassCard(row, () =>
            {
                if (!opened.Remove(id)) opened.Add(id);
                Lay();
            });
            Lay();
        }

        /// <summary>Something before the arrow: how far along it is.</summary>
        public void Side(Control part)
        {
            top.AddChild(part);
            top.MoveChild(part, caret.GetIndex());
        }

        /// <summary>The button of its open part: down from the card goes to it, and up from it back.</summary>
        public Control Act { set { More.AddChild(act = value); Lay(); } }

        public void Set(string name, string now)
        {
            Say(title, name);
            Say(note, now);
            // (Cut on purpose: the card says all of it.)
            note.TooltipText = now;
        }

        void Lay()
        {
            More.Visible = opened.Contains(id);
            Front.Visible = Front.GetChildCount() > 0;
            caret.Texture = HudIcons.Get(More.Visible ? "caret-up" : "caret-down");
            if (act == null) return;
            Card.FocusNeighborBottom = More.Visible ? Card.GetPathTo(act) : new NodePath();
            act.FocusNeighborTop = act.GetPathTo(Card);
        }

        /// <summary>A line that is always there.</summary>
        public void Add(Control line) { Front.AddChild(line); Front.Visible = true; }
    }

    // ---- Work

    Control Board(DutyView duty, bool onShift)
    {
        var column = Kit.Column(10);
        var heading = new Heading(Kit.Icon("storefront", 26, Kit.IconInk));
        heading.Set(onShift ? $"On duty · {duty.Name}" : duty.Name, duty.RoutineDone ? "Routine done" : duty.Running ? "In progress" : duty.Open ? "Open" : "Closed");
        column.AddChild(heading.Row);
        if (duty.Demand.Length > 0) column.AddChild(Kit.Words(duty.Demand, 18, 560, wrap: true));
        var place = duty.WorkplaceId;
        var modes = Kit.Flow(6);
        foreach (var (id, label, hint) in DutyPanel.Modes)
        {
            var pill = LifePanel.Button(label, "", () => hud.Post(new HudCommand.Duty(new DutyOrder("attend", place, Attendance: id))));
            (pill.On, pill.Tip) = (duty.Attendance == id, hint);
            modes.AddChild(pill);
        }
        column.AddChild(modes);
        if (duty.Choices.Count > 0)
        {
            column.AddChild(GlassSheet.Divider());
            var choices = Kit.Flow(6);
            foreach (var choice in duty.Choices)
            {
                var pill = LifePanel.Button(choice.Label, "", () => hud.Post(new HudCommand.Duty(new DutyOrder("choose", place, ChoiceId: choice.Id))));
                pill.On = duty.Choice == choice.Id;
                choices.AddChild(pill);
            }
            column.AddChild(choices);
        }
        return Sheet(column);
    }

    void FillWork(HudWork work, DutyView? duty, bool onShift)
    {
        if (duty != null) rest.AddChild(Board(duty, onShift));
        if (work.Rungs > 0)
        {
            var post = new Fold("briefcase", "post", opened, whole: true);
            post.Set(work.Title, $"At the {work.Place}, {work.Hours}");
            post.Side(new Pips(work.Rungs) { Share = work.Rung + 1 });
            post.Add(Kit.Words($"Standing: {work.Standing.ToLowerInvariant()}{(work.Today.Length > 0 ? $" · {work.Today}" : "")}", 18, 560, wrap: true));
            post.More.AddChild(Line("flag", $"Post {work.Rung + 1} of {work.Rungs}", Kit.Soft));
            post.More.AddChild(Line("star", work.Boss, Kit.Soft));
            post.More.AddChild(Line("users", work.Crew, Kit.Soft));
            rest.AddChild(post.Card);

            if (work.Raise.Length > 0)
            {
                var next = new Fold("arrow-up", "next", opened, whole: true);
                next.Set("The next post", work.Raise);
                next.Side(new Pips(work.Needs.Count) { Share = work.Needs.Count((need) => need.Done) });
                next.Add(work.Needs.FirstOrDefault((need) => !need.Done) is { } first ? Line("minus", $"Still: {first.Label}", Kit.Soft) : Line("check-circle", "All they ask for is done", Kit.Plus));
                foreach (var need in work.Needs)
                    next.More.AddChild(Line(need.Done ? "check-circle" : "minus", $"{(need.Done ? "Done" : "Still")}: {need.Label}", need.Done ? Kit.Plus : Kit.Soft));
                rest.AddChild(next.Card);
            }
            else Tell("There is no higher post here.");

            var actions = Kit.Flow(8);
            if (work.Raise.Length > 0)
            {
                var ask = new Pill("Ask for it", work.Needs.All((need) => need.Done) ? Kit.Green : Kit.Clear, 19, 680)
                {
                    Tip = "Ask the boss for the next post now. Asked too soon, it costs a little goodwill",
                };
                ask.Pressed += () => Send("raise");
                actions.AddChild(ask);
            }
            var off = new Pill("Ask for the day off", Kit.Clear, 19, 640) { Tip = "One day a week, if the boss has nothing against them" };
            off.Pressed += () => Send("dayoff");
            actions.AddChild(off);
            rest.AddChild(actions);

            Head("How to go about it");
            var ways = Kit.Flow(8);
            foreach (var way in Careers.WAYS)
            {
                var pill = new Pill(way.Label, Kit.Clear, 19, 640) { On = way.Id == work.Way, Tip = way.Effect };
                pill.Pressed += () => Send("way", way.Id);
                ways.AddChild(pill);
            }
            rest.AddChild(ways);
            Tell(Careers.WAYS.First((way) => way.Id == work.Way).Effect);
        }
        else
        {
            var none = new Heading(Kit.Icon("briefcase", 26, Kit.IconInk));
            none.Set(work.Title, "");
            rest.AddChild(Sheet(none.Row));
        }

        Head(work.Rungs > 0 ? "Other places taking people on" : "Places taking people on");
        if (work.Openings.Count == 0) Tell("Nobody this week.");
        foreach (var open in work.Openings)
        {
            var chance = open.Chance >= 0.99 ? "Sure to be taken on" : open.Chance >= 0.7 ? "Likely" : open.Chance >= 0.45 ? "An even chance" : "A long shot";
            var wants = $"Wants {Skills.Label(open.Skill).ToLowerInvariant()}";
            Offer(IconOf(open.Skill), $"{open.Title}, {open.Place}",
                $"{Hearth.Core.Sim.Time.FormatClock(open.Start)} to {Hearth.Core.Sim.Time.FormatClock(open.End)} · {wants.ToLowerInvariant()} · {chance.ToLowerInvariant()}",
                $"{open.Marks:0} an hour", open.Why, $"{wants}. {chance}", () => Send("apply", open.CareerId));
        }
    }

    // ---- Skills

    static string IconOf(string skill) => skill switch
    {
        "cooking" => "cooking-pot", "charisma" => "chats", "writing" => "pencil-simple", "logic" => "magnifying-glass", "handiness" => "wrench",
        "gardening" => "plant", "music" => "music-notes", "painting" => "palette", "fitness" => "barbell", _ => "star",
    };

    void FillSkills(HudWork work)
    {
        for (var i = 0; i < work.Skills.Count; i++)
        {
            if (!cards.TryGetValue(work.Skills[i].Id, out var card)) continue;
            card.Set(work.Skills[i]);
            // (The line over them is the first.)
            if (card.Card.GetIndex() != i + 1) skills.MoveChild(card.Card, i + 1);
        }
    }

    /// <summary>One skill. It is kept, so the keyboard stays on it when the order changes.</summary>
    sealed class SkillCard
    {
        readonly Fold fold;
        readonly Pips level = new(5);
        readonly VBoxContainer lines = Kit.Column(6);
        readonly Pill lesson;
        HudSkill? last;
        public GlassCard Card => fold.Card;

        public SkillCard(string id, WorkPanel panel)
        {
            fold = new Fold(IconOf(id), id, panel.opened, whole: false);
            fold.Side(level);
            fold.More.AddChild(lines);
            lesson = LifePanel.Button("Lesson", "book-open-text", () => panel.Send("lesson", id));
            lesson.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
            fold.Act = lesson;
            Card.Name = $"Skill_{id}";
        }

        public void Set(HudSkill skill)
        {
            // (A twentieth of a level is the least that shows.)
            skill = skill with { Part = Math.Floor(skill.Part * 20) / 20 };
            if (skill == last) return;
            last = skill;
            fold.Set($"{skill.Label} · {skill.Level}", KitRules.SkillLine(skill.Now, skill.Next));
            level.Share = skill.Level + skill.Part;
            Card.Tip = string.Join("\n", new[] { $"Level {skill.Level} of 5", skill.Now, skill.Next }.Where((line) => line.Length > 0));
            HudParts.Clear(lines);
            if (skill.Now.Length > 0) foreach (var line in skill.Now.Split(". ")) lines.AddChild(Line("check-circle", line, Kit.Plus));
            if (skill.Next.Length > 0) lines.AddChild(Line("arrow-up", skill.Next, Kit.Soft));
            lines.AddChild(Line("book-open-text", skill.Why.Length > 0 ? skill.Why : $"An hour with somebody who knows, for {skill.Marks:0} marks", Kit.Soft));
            lesson.Text = $"Lesson · {skill.Marks:0}";
            lesson.Tip = $"An hour with somebody who knows, for {skill.Marks:0} marks";
            lesson.Refuse(skill.Why.Length > 0 ? skill.Why : null);
        }
    }

    // ---- Trade and the home

    static bool Handy(HudWork work) => work.Skills.First((skill) => skill.Id == "handiness").Level >= 1;

    void FillTrade(HudWork work)
    {
        Head("To sell");
        if (work.Stall) rest.AddChild(Line("storefront", "At the market now: buyers come by themselves, at the full price.", Kit.Ink));
        Tell(work.Goods.Count == 0 ? "Nothing yet. Paint or write at the desk, pick herbs from a plant, carve or put up preserves at the counter."
            : "Sell now to a dealer, or stand at the Saturday market on the green for the full price.");
        foreach (var good in work.Goods) Offer("hand-coins", good.Label, good.Note, $"Sell · {good.Marks:0}", "", $"Sell it now for {good.Marks:0}", () => Send("sell", good.Id));

        Head("Neighbours asking");
        if (work.Repairs.Count == 0) Tell("Nothing of theirs is broken today.");
        foreach (var job in work.Repairs)
        {
            var why = job.Taken ? "Go over and mend it" : Handy(work) ? "" : "Handiness level 1 is wanted";
            Offer("wrench", job.Label, job.Note, job.Taken ? "" : "Take it", why, job.Label, () => Send("repair", job.Id));
        }
    }

    void FillHome(HudWork work)
    {
        Head("How the home lives");
        foreach (var (id, icon, label, note, each) in new[]
        {
            ("plain", "fork-knife", "Plain", "Food and no more. On a full purse, they feel it", 0.0),
            ("well", "cooking-pot", "Well", "Better food and small comforts: a lift all day", Upkeep.WELL),
            ("fine", "wine", "Finely", "The best of everything: a real lift all day", Upkeep.FINE),
        })
        {
            var now = id == work.Table;
            Offer(icon, label, note, each == 0 ? "No more" : $"{each * work.Heads:0} a day", now ? "This is how it is now" : "", label, () => Send("table", id), chosen: now);
        }

        Head("Wear");
        var wear = new Heading(Kit.Icon("wrench", 26, Kit.IconInk));
        wear.Set(work.Worn.Count == 0 ? "Nothing at home is near breaking." : $"Getting worn: {string.Join(", ", work.Worn).ToLowerInvariant()}.",
            "What breaks can be mended by hand at the piece, or for marks from the purse.");
        rest.AddChild(Sheet(wear.Row));
    }

    // ---- Places

    public void ClickedAt(Vector2 at)
    {
        if (Open && !Root.GetGlobalRect().HasPoint(at) && at.Y < bottomLimit && (!Ask.Visible || !Ask.GetGlobalRect().HasPoint(at))) Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        (frameSize, bottomLimit) = (frame, bottom);
        if (frame.X <= 0) return;
        Fit();

        // (Only how high it is: where it stands hangs on all that is open, GameHud.SeatQuestion.)
        var at = Ask.Position;
        Ask.Fit(at, 440);
        Ask.Position = at;
    }
}
