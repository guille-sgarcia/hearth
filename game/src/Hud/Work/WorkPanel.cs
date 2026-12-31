using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// Work and skills (core/Sim/Work). <see cref="Root"/>: the post and what the next one asks for, other places
/// taking people on, the nine skills and what they bring, and what there is to sell, mend and keep.
/// <see cref="Ask"/>: the small card when something comes up at work, there until it is answered or has passed.
/// </summary>
public sealed class WorkPanel
{
    const float Width = 420, AskWidth = 360, Wrap = Width - 90;
    static readonly (string Id, string Label, string Icon)[] TABS = { ("work", "Work", "briefcase"), ("skills", "Skills", "star"), ("trade", "Trade", "hand-coins"), ("home", "Living", "house-line") };

    readonly GameHud hud;
    public PanelContainer Root { get; }
    public PanelContainer Ask { get; }
    readonly VBoxContainer body, askBody;
    readonly ScrollContainer scroll;
    readonly Dictionary<string, Button> tabs = new();
    string tab = "work", drawn = "", asked = "";
    Vector2 frame;
    float shelf;

    public WorkPanel(GameHud hud)
    {
        this.hud = hud;
        Root = Make<PanelContainer>("Sheet", "Work");
        Root.Visible = false;
        var column = Column(8);
        Root.AddChild(column);
        column.AddChild(Header("briefcase", Text("PanelTitle", "Work and skills"), () => Toggle(false)));
        var strip = Row(4);
        foreach (var (id, label, icon) in TABS)
        {
            tabs[id] = Button("TopicPill", label, () => Open(id), null, toggle: true).With(icon);
            strip.AddChild(tabs[id]);
        }
        column.AddChild(strip);
        scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, FollowFocus = true };
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
        margin.AddThemeConstantOverride("margin_right", 12);
        body = Column(6);
        margin.AddChild(body);
        scroll.AddChild(margin);
        column.AddChild(scroll);

        Ask = Make<PanelContainer>("Card", "WorkAsk");
        Ask.Visible = false;
        askBody = Column(6);
        Ask.AddChild(askBody);
    }

    public void Open(string id)
    {
        tab = id;
        drawn = "";
        if (hud.State != null) Fill(hud.State);
        scroll.ScrollVertical = 0;
    }

    public void Toggle(bool on, string? at = null)
    {
        if (on)
        {
            hud.ClosePopups(Root);
            Open(at ?? tab);
        }
        Show(Root, on, new Vector2(Root.Size.X, Root.Size.Y));
        if (on && KeyboardNav) Callable.From(() => FirstFocus(Root)?.GrabFocus()).CallDeferred();
    }

    public void Paint(HudState s)
    {
        // (A partner's question goes first; there is room for one card there.)
        PaintAsk(s, s.Family?.Ask == null ? s.WorkAsk : null);
        if (Root.Visible) Fill(s);
    }

    void Send(string what, string target = "")
    {
        if (hud.State != null) hud.Post(new HudCommand.Work(hud.State.AgentId, what, target));
    }

    void PaintAsk(HudState s, WorkAsk? ask)
    {
        var key = ask == null ? "" : $"{ask.Id}|{ask.Who}|{ask.Name}|{ask.Place}";
        if (key == asked) return;
        asked = key;
        if (ask == null) { Show(Ask, false); return; }
        Clear(askBody);
        var top = Row(8);
        top.AddChild(HudIcons.Tile("briefcase", 18, HudTheme.Green));
        top.AddChild(Text("CardTitle", ask.Name.Length > 0 ? $"{ask.Name}, at the {ask.Place}" : $"At the {ask.Place}"));
        askBody.AddChild(top);
        askBody.AddChild(Wrapped("BodyLabel", ask.Text, AskWidth - 40));
        foreach (var (answer, which) in new[] { (ask.First, "first"), (ask.Second, "second") })
        {
            var face = Column(1);
            face.AddChild(Text("GoalTitle", answer.Label));
            face.AddChild(Wrapped("NoteLabel", answer.Hint, AskWidth - 76));
            var card = Composed("GoalCard", face, () => hud.Post(new HudCommand.Work(ask.Who, "answer", which)), answer.Hint);
            card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            askBody.AddChild(card);
        }
        if (ask.By.Length > 0) askBody.AddChild(Wrapped("MetaLabel", ask.By, AskWidth - 40));
        Show(Ask, true);
        Place();
    }

    static Label Wrapped(string variation, string text, float width)
    {
        var label = Text(variation, text, wrap: true);
        label.CustomMinimumSize = new Vector2(width, 0);
        return label;
    }

    void Head(string text) => body.AddChild(Text("SectionLabel", text));
    void Say(string text, string variation = "NoteLabel") { if (text.Length > 0) body.AddChild(Wrapped(variation, text, Width - 60)); }

    void Offer(string title, string note, string price, string why, System.Action press)
    {
        var face = Column(1);
        var head = Row(6);
        var name = Wrapped("GoalTitle", title, Wrap - 80);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(name);
        var cost = Text("SectionLabel", price);
        cost.AddThemeColorOverride("font_color", HudTheme.Green);
        cost.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        head.AddChild(cost);
        face.AddChild(head);
        if (note.Length > 0 || why.Length > 0) face.AddChild(Wrapped("NoteLabel", why.Length == 0 ? note : note.Length == 0 ? why : $"{note}. {why}", Wrap));
        var card = Composed("GoalCard", face, press, why.Length > 0 ? why : title);
        card.Disabled = why.Length > 0;
        if (card.Disabled) face.Modulate = new Color(1, 1, 1, 0.55f);
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        body.AddChild(card);
    }

    void Fill(HudState s)
    {
        foreach (var (id, button) in tabs) button.SetPressedNoSignal(id == tab);
        var work = s.Work;
        var next = work == null ? "none" : string.Join("|", tab, s.AgentId, tab switch
        {
            "work" => string.Join("|", work.Title, work.Place, work.Hours, work.Rung, work.Standing, work.Boss, work.Crew, work.Today, work.Way, string.Join(",", work.Needs), string.Join(",", work.Openings)),
            "skills" => string.Join(",", work.Skills.Select((skill) => $"{skill.Id}{skill.Level}{Math.Floor(skill.Part * 20)}{skill.Why}")),
            "trade" => string.Join(",", work.Goods) + string.Join(",", work.Repairs) + work.Stall,
            _ => work.Table + work.Heads + string.Join(",", work.Worn),
        });
        if (next == drawn) return;
        drawn = next;
        Clear(body);
        if (work == null) Say("Work is for grown people, in a game with the day's costs.");
        else if (tab == "work") FillWork(work);
        else if (tab == "skills") FillSkills(work);
        else if (tab == "trade") FillTrade(work);
        else FillHome(work);
        Callable.From(Place).CallDeferred();
    }

    void FillWork(HudWork work)
    {
        body.AddChild(Text("CardTitle", work.Title));
        if (work.Rungs > 0)
        {
            Say($"At the {work.Place}, {work.Hours}");
            Say($"Post {work.Rung + 1} of {work.Rungs} · Standing: {work.Standing.ToLowerInvariant()}{(work.Today.Length > 0 ? $" · {work.Today}" : "")}", "BodyLabel");
            Say($"{work.Boss}. {work.Crew}.");
            Head("How to go about it");
            var ways = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            foreach (var way in Careers.WAYS)
            {
                var pill = Button("TopicPill", way.Label, () => Send("way", way.Id), way.Effect, toggle: true);
                pill.SetPressedNoSignal(way.Id == work.Way);
                ways.AddChild(pill);
            }
            body.AddChild(ways);
            Say(Careers.WAYS.First((way) => way.Id == work.Way).Effect);
            if (work.Raise.Length > 0)
            {
                Head("The next post");
                Say(work.Raise, "BodyLabel");
                foreach (var need in work.Needs)
                {
                    var line = Wrapped("NoteLabel", $"{(need.Done ? "Done" : "Still")}: {need.Label}", Width - 60);
                    if (need.Done) line.AddThemeColorOverride("font_color", HudTheme.DutyGreen);
                    body.AddChild(line);
                }
            }
            else Say("There is no higher post here.");
            var row = Row(6);
            if (work.Raise.Length > 0) row.AddChild(Button(work.Needs.All((need) => need.Done) ? "PrimaryButton" : "MenuPill", "Ask for it", () => Send("raise"), "Ask the boss for the next post now. Asked too soon, it costs a little goodwill"));
            row.AddChild(Button("MenuPill", "Ask for the day off", () => Send("dayoff"), "One day a week, if the boss has nothing against them"));
            body.AddChild(row);
        }
        Head(work.Rungs > 0 ? "Other places taking people on" : "Places taking people on");
        if (work.Openings.Count == 0) Say("Nobody this week.");
        foreach (var open in work.Openings)
            Offer($"{open.Title}, {open.Place}", $"{Hearth.Core.Sim.Time.FormatClock(open.Start)} to {Hearth.Core.Sim.Time.FormatClock(open.End)}. Wants {Skills.Label(open.Skill).ToLowerInvariant()}. {(open.Chance >= 0.99 ? "Sure to be taken on" : open.Chance >= 0.7 ? "Likely" : open.Chance >= 0.45 ? "An even chance" : "A long shot")}",
                $"{open.Marks} an hour", open.Why, () => Send("apply", open.CareerId));
    }

    static string Picture(string skill) => skill switch
    {
        "cooking" => "cooking-pot", "charisma" => "chats", "writing" => "pencil-simple", "logic" => "magnifying-glass", "handiness" => "wrench",
        "gardening" => "plant", "music" => "music-notes", "painting" => "palette", "fitness" => "barbell", _ => "star",
    };

    void FillSkills(HudWork work)
    {
        Say("Learnt by doing. A lesson helps, every other day.");
        foreach (var skill in work.Skills)
        {
            var row = Row(8);
            var words = Column(1);
            words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            var name = Row(6);
            name.AddChild(HudIcons.Icon(Picture(skill.Id), 16, HudTheme.Green));
            name.AddChild(Text("GoalTitle", $"{skill.Label} · {skill.Level}"));
            words.AddChild(name);
            var bar = Make<ProgressBar>("NeedBar");
            (bar.ShowPercentage, bar.MaxValue, bar.Step, bar.Value) = (false, 1, 0.001, skill.Part);
            bar.CustomMinimumSize = new Vector2(0, 5);
            bar.MouseFilter = Control.MouseFilterEnum.Ignore;
            var fill = new StyleBoxFlat { BgColor = HudTheme.DutyGreen, AntiAliasing = true };
            fill.SetCornerRadiusAll(3);
            bar.AddThemeStyleboxOverride("fill", fill);
            words.AddChild(bar);
            var line = skill.Now.Length > 0 && skill.Next.Length > 0 ? $"{skill.Now}. {skill.Next}" : skill.Now + skill.Next;
            words.AddChild(Wrapped("NoteLabel", line, Width - 175));
            row.AddChild(words);
            var lesson = Button("MenuPill", $"Lesson · {skill.Marks}", () => Send("lesson", skill.Id), skill.Why.Length > 0 ? skill.Why : $"An hour with somebody who knows, for {skill.Marks} marks");
            lesson.Disabled = skill.Why.Length > 0;
            lesson.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(lesson);
            body.AddChild(row);
        }
    }

    void FillTrade(HudWork work)
    {
        Head("To sell");
        if (work.Stall) Say("At the market now: buyers come by themselves, at the full price.", "BodyLabel");
        if (work.Goods.Count == 0) Say("Nothing yet. Paint or write at the desk, pick herbs from a plant, carve or put up preserves at the counter.");
        else Say("Sell now to a dealer, or stand at the Saturday market on the green for the full price.");
        foreach (var good in work.Goods) Offer(good.Label, good.Note, $"Sell · {good.Marks}", "", () => Send("sell", good.Id));
        Head("Neighbours asking");
        if (work.Repairs.Count == 0) Say("Nothing of theirs is broken today.");
        foreach (var job in work.Repairs) Offer(job.Label, job.Note, job.Taken ? "" : "Take it", job.Taken ? "Go over and mend it" : work.Skills.First((skill) => skill.Id == "handiness").Level < 1 ? "Handiness level 1 is wanted" : "", () => Send("repair", job.Id));
    }

    void FillHome(HudWork work)
    {
        Head("How the home lives");
        foreach (var (id, label, note, each) in new[] { ("plain", "Plain", "Food and no more. On a full purse, they feel it", 0.0), ("well", "Well", "Better food and small comforts: a lift all day", Upkeep.WELL), ("fine", "Finely", "The best of everything: a real lift all day", Upkeep.FINE) })
            Offer(label, note, each == 0 ? "No more" : $"{each * work.Heads} a day", id == work.Table ? "This is how it is now" : "", () => Send("table", id));
        Head("Wear");
        Say(work.Worn.Count == 0 ? "Nothing at home is near breaking." : $"Getting worn: {string.Join(", ", work.Worn).ToLowerInvariant()}.", "BodyLabel");
        Say("What breaks can be mended by hand at the piece, or for marks from the purse.");
    }

    public void ClickedAt(Vector2 at)
    {
        if (Root.Visible && !Root.GetGlobalRect().HasPoint(at) && at.Y < frame.Y - shelf && !Ask.GetGlobalRect().HasPoint(at)) Toggle(false);
    }

    public void Layout(Vector2 size, float over)
    {
        (frame, shelf) = (size, over);
        Place();
    }

    void Place()
    {
        if (frame.X <= 0) return;
        var width = Mathf.Min(Width, frame.X - 32);
        scroll.CustomMinimumSize = Vector2.Zero;
        var around = Root.GetCombinedMinimumSize().Y;
        scroll.CustomMinimumSize = new Vector2(0, Mathf.Clamp(body.GetCombinedMinimumSize().Y, 0, Mathf.Max(0, frame.Y - shelf - 112 - around)));
        Root.Size = new Vector2(width, 0);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 16 - Root.Size.X, frame.Y - shelf - 16 - Root.Size.Y);
        Ask.Size = new Vector2(AskWidth, 0);
        Ask.Size = new Vector2(AskWidth, Ask.GetCombinedMinimumSize().Y);
        Ask.Position = new Vector2((frame.X - Ask.Size.X) / 2, 96);
    }
}
