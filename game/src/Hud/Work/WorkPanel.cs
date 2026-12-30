using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud;

/// <summary>
/// Work and skills (core/Sim/Work), built from The Thread's kit (<see cref="LinenSheet"/>).
/// <see cref="Root"/>: the post and what the next one asks for, other places taking people on, the nine
/// skills and what they bring, what there is to sell and mend, and how the home lives.
/// <see cref="Ask"/>: the dilemma card when something comes up at work.
/// </summary>
public sealed partial class WorkPanel
{
    const float Width = 540, AskWidth = 460;
    static readonly (string Id, string Label, string Icon)[] TABS =
    {
        ("work", "Work", "briefcase"),
        ("skills", "Skills", "star"),
        ("trade", "Trade", "hand-coins"),
        ("home", "Living", "house-line"),
    };

    readonly GameHud hud;
    public LinenSheet Root { get; }
    public LinenSheet Ask { get; }
    readonly VBoxContainer body, askBody;
    readonly ScrollContainer scroll;
    readonly Dictionary<string, WovenLabel> tabs = new();
    string tab = "work", drawn = "", asked = "";
    Vector2 frameSize;
    float bottomLimit;

    public WorkPanel(GameHud hud)
    {
        this.hud = hud;
        Root = new LinenSheet(26) { Name = "Work", Visible = false };
        var column = Kit.Column(10);
        Root.AddChild(column);

        var header = Kit.Row(10);
        header.AddChild(Kit.Icon("briefcase", 24, Kit.Ink));
        var title = Kit.Words("Work and skills", 27, 760, Kit.Ink);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        header.AddChild(title);
        var close = new MiniButton("x", Kit.Ink) { Name = "Close", Tip = "Close" };
        close.Pressed += () => Toggle(false);
        header.AddChild(close);
        column.AddChild(header);

        var strip = Kit.Row(8);
        foreach (var (id, label, icon) in TABS)
        {
            var tabId = id;
            var btn = new WovenLabel(label, Kit.Undyed, 19, 660) { Name = label, Icon = icon, High = 44, Pad = 14 };
            btn.Pressed += () => Open(tabId);
            tabs[id] = btn;
            strip.AddChild(btn);
        }
        column.AddChild(strip);
        column.AddChild(LinenSheet.Divider());

        body = Kit.Column(10);
        scroll = Fields.Scroll(body, 280);
        column.AddChild(scroll);

        Ask = new LinenSheet(24) { Name = "WorkAsk", Visible = false };
        askBody = Kit.Column(10);
        Ask.AddChild(askBody);
    }

    public bool IsOpen => Kit.Shown(Root);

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
            hud.LayoutFixed();
        }
        Kit.Show(Root, on);
        if (on) Nav.Into(Root);
    }

    public void Paint(HudState s)
    {
        PaintAsk(s, s.Family?.Ask == null ? s.Work?.Ask : null);
        if (IsOpen) Fill(s);
    }

    void Send(string what, string target = "")
    {
        if (hud.State != null) hud.Post(new HudCommand.Work(hud.State.AgentId, what, target));
    }

    void PaintAsk(HudState s, WorkAsk? ask)
    {
        var key = ask == null ? "" : ask.Id + s.AgentId + s.Work!.Place;
        if (key == asked) return;
        asked = key;
        if (ask == null) { Kit.Show(Ask, false); return; }
        HudParts.Clear(askBody);

        var top = Kit.Row(10);
        top.AddChild(Kit.Icon("briefcase", 24, Kit.Ink));
        top.AddChild(Kit.Words($"At the {ask.Place}", 24, 760, Kit.Ink));
        askBody.AddChild(top);
        askBody.AddChild(Kit.Words(ask.Text, 19, 560, Kit.Ink, wrap: true, most: AskWidth - 52));
        foreach (var (answer, which) in new[] { (ask.First, "first"), (ask.Second, "second") })
        {
            var pick = which;
            var face = Kit.Column(2);
            face.AddChild(Kit.Words(answer.Label, 20, 700, Kit.Ink, wrap: true, most: AskWidth - 84));
            face.AddChild(Kit.Words(answer.Hint, 18, 540, Kit.Soft, wrap: true, most: AskWidth - 84));
            var card = new ClothCard(face, () => Send("answer", pick), answer.Hint)
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            };
            askBody.AddChild(card);
        }
        Kit.Show(Ask, true);
        Place(frameSize, bottomLimit);
    }

    void Head(string text) => body.AddChild(Kit.Words(text, 21, 720, Kit.Ink));
    void Say(string text, bool soft = true)
    {
        if (text.Length > 0) body.AddChild(Kit.Words(text, soft ? 18 : 19, soft ? 540 : 580, soft ? Kit.Soft : Kit.Ink, wrap: true, most: InnerWidth));
    }

    float InnerWidth => Mathf.Min(Width, Mathf.Max(340, frameSize.X - 68)) - 68;

    void Offer(string title, string note, string price, string why, System.Action press, bool chosen = false)
    {
        var w = InnerWidth;
        var face = Kit.Column(3);
        var head = Kit.Row(8);
        var name = Kit.Words(title, 20, 680, Kit.Ink, wrap: true, most: w - 140);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        head.AddChild(name);
        if (price.Length > 0)
        {
            var cost = Kit.Words(price, 18, 720, Kit.Plus, figures: true);
            cost.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            head.AddChild(cost);
        }
        face.AddChild(head);
        var sub = why.Length == 0 ? note : note.Length == 0 ? why : $"{note}. {why}";
        if (sub.Length > 0) face.AddChild(Kit.Words(sub, 18, 540, Kit.Soft, wrap: true, most: w - 34));

        var card = new ClothCard(face, press, why.Length > 0 ? why : title)
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            On = chosen,
        };
        card.Refuse(why.Length > 0 && !chosen ? why : null);
        if (chosen) card.Refuse(why);
        body.AddChild(card);
    }

    void Fill(HudState s)
    {
        foreach (var (id, btn) in tabs) btn.Ground = id == tab ? Kit.Plum : Kit.Undyed;
        var work = s.Work;
        var duty = s.Duties.FirstOrDefault((d) => d.WorkplaceId == s.DutyHere) ?? s.Duties.FirstOrDefault((d) => d.Running);
        var next = work == null ? "none" : string.Join("|", tab, s.AgentId, duty?.WorkplaceId, duty?.Attendance, duty?.RoutineDone, duty?.Choice, duty?.Demand, tab switch
        {
            "work" => string.Join("|", work.Title, work.Place, work.Hours, work.Rung, work.Standing, work.Boss, work.Crew, work.Today, work.Way, string.Join(",", work.Needs), string.Join(",", work.Openings)),
            "skills" => string.Join(",", work.Skills.Select((skill) => $"{skill.Id}{skill.Level}{Math.Floor(skill.Part * 20)}{skill.Why}")),
            "trade" => string.Join(",", work.Goods) + string.Join(",", work.Repairs) + work.Stall,
            _ => work.Table + work.Heads + string.Join(",", work.Worn),
        });
        if (next == drawn) return;
        drawn = next;
        HudParts.Clear(body);
        if (work == null) Say("Work is for grown people, in a game with the day's costs.");
        else if (tab == "work") FillWork(work, duty);
        else if (tab == "skills") FillSkills(work);
        else if (tab == "trade") FillTrade(work);
        else FillHome(work);
        Callable.From(hud.LayoutFixed).CallDeferred();
    }

    void FillWork(HudWork work, DutyView? duty)
    {
        if (duty != null)
        {
            var card = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var box = new StyleBoxFlat
            {
                BgColor = Kit.BarPaper, BorderColor = new Color(Kit.Seam, 0.85f),
                ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 12,
                AntiAliasingSize = 0.7f,
            };
            box.SetBorderWidthAll(2);
            box.SetCornerRadiusAll(5);
            card.AddThemeStyleboxOverride("panel", box);
            var col = Kit.Column(6);
            var headRow = Kit.Row(8);
            var place = Kit.Words($"On duty · {duty.Name}", 20, 740, Kit.Ink);
            place.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            headRow.AddChild(place);
            headRow.AddChild(Kit.Words(duty.RoutineDone ? "Routine done" : duty.Running ? "In progress" : "Open", 18, 660, duty.RoutineDone ? Kit.Plus : Kit.Soft));
            col.AddChild(headRow);
            if (duty.Demand.Length > 0) col.AddChild(Kit.Words(duty.Demand, 18, 560, Kit.Ink, wrap: true, most: Width - 96));

            var modes = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            modes.AddThemeConstantOverride("h_separation", 6);
            modes.AddThemeConstantOverride("v_separation", 6);
            foreach (var (mid, mlabel) in new[] { ("follow", "Follow"), ("assign", "Step in"), ("alone", "Alone"), ("watch", "Watch") })
            {
                var modeId = mid;
                var wid = duty.WorkplaceId;
                var btn = new WovenLabel(mlabel, Kit.Undyed, 18, 640) { High = 40, Pad = 12, On = duty.Attendance == modeId };
                btn.Pressed += () => hud.Post(new HudCommand.Duty(new DutyOrder("attend", wid, Attendance: modeId)));
                modes.AddChild(btn);
            }
            col.AddChild(modes);

            if (duty.Choices.Count > 0)
            {
                var choices = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
                choices.AddThemeConstantOverride("h_separation", 6);
                choices.AddThemeConstantOverride("v_separation", 6);
                foreach (var ch in duty.Choices)
                {
                    var cid = ch.Id;
                    var wid = duty.WorkplaceId;
                    var btn = new WovenLabel(ch.Label, Kit.Undyed, 18, 640) { High = 40, Pad = 12, On = duty.Choice == cid };
                    btn.Pressed += () => hud.Post(new HudCommand.Duty(new DutyOrder("choose", wid, ChoiceId: cid)));
                    choices.AddChild(btn);
                }
                col.AddChild(choices);
            }
            card.AddChild(col);
            body.AddChild(card);
            body.AddChild(LinenSheet.Divider());
        }

        body.AddChild(Kit.Words(work.Title, 24, 750, Kit.Ink));
        if (work.Rungs > 0)
        {
            Say($"At the {work.Place}, {work.Hours}");
            Say($"Post {work.Rung + 1} of {work.Rungs} · Standing: {work.Standing.ToLowerInvariant()}{(work.Today.Length > 0 ? $" · {work.Today}" : "")}", soft: false);
            Say($"{work.Boss}. {work.Crew}.");

            body.AddChild(LinenSheet.Divider());
            Head("How to go about it");
            var ways = new HFlowContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore };
            ways.AddThemeConstantOverride("h_separation", 8);
            ways.AddThemeConstantOverride("v_separation", 8);
            foreach (var way in Careers.WAYS)
            {
                var w = way;
                var pill = new WovenLabel(w.Label, Kit.Undyed, 19, 640) { High = 44, On = w.Id == work.Way, Tip = w.Effect };
                pill.Pressed += () => Send("way", w.Id);
                ways.AddChild(pill);
            }
            body.AddChild(ways);
            Say(Careers.WAYS.First((way) => way.Id == work.Way).Effect);

            body.AddChild(LinenSheet.Divider());
            if (work.Raise.Length > 0)
            {
                Head("The next post");
                Say(work.Raise, soft: false);
                foreach (var need in work.Needs)
                {
                    var line = Kit.Row(8);
                    line.AddChild(Kit.Icon(need.Done ? "check-circle" : "minus", 18, need.Done ? Kit.Plus : Kit.Soft));
                    line.AddChild(Kit.Words($"{(need.Done ? "Done" : "Still")}: {need.Label}", 18, need.Done ? 660 : 540, need.Done ? Kit.Plus : Kit.Soft, wrap: true, most: InnerWidth - 32));
                    body.AddChild(line);
                }
            }
            else Say("There is no higher post here.");

            var actions = Kit.Row(10);
            if (work.Raise.Length > 0)
            {
                var ready = work.Needs.All((need) => need.Done);
                var ask = new WovenLabel("Ask for it", ready ? Kit.Butter : Kit.Undyed, 19, 680)
                {
                    High = 44,
                    Tip = "Ask the boss for the next post now. Asked too soon, it costs a little goodwill",
                };
                ask.Pressed += () => Send("raise");
                actions.AddChild(ask);
            }
            var off = new WovenLabel("Ask for the day off", Kit.Undyed, 19, 640)
            {
                High = 44,
                Tip = "One day a week, if the boss has nothing against them",
            };
            off.Pressed += () => Send("dayoff");
            actions.AddChild(off);
            body.AddChild(actions);
        }

        body.AddChild(LinenSheet.Divider());
        Head(work.Rungs > 0 ? "Other places taking people on" : "Places taking people on");
        if (work.Openings.Count == 0) Say("Nobody this week.");
        foreach (var open in work.Openings)
        {
            var o = open;
            var chance = o.Chance >= 0.99 ? "Sure to be taken on" : o.Chance >= 0.7 ? "Likely" : o.Chance >= 0.45 ? "An even chance" : "A long shot";
            Offer($"{o.Title}, {o.Place}",
                $"{Hearth.Core.Sim.Time.FormatClock(o.Start)} to {Hearth.Core.Sim.Time.FormatClock(o.End)}. Wants {Skills.Label(o.Skill).ToLowerInvariant()}. {chance}",
                $"{o.Marks:0} an hour", o.Why, () => Send("apply", o.CareerId));
        }
    }

    static string Picture(string skill) => skill switch
    {
        "cooking" => "cooking-pot", "charisma" => "chats", "writing" => "pencil-simple", "logic" => "magnifying-glass", "handiness" => "wrench",
        "gardening" => "plant", "music" => "music-notes", "painting" => "palette", "fitness" => "barbell", _ => "star",
    };

    void FillSkills(HudWork work)
    {
        Say("Learnt by doing. A lesson helps, every other day.");
        var textW = InnerWidth - 156;
        foreach (var skill in work.Skills)
        {
            var sk = skill;
            var row = Kit.Row(10);
            var words = Kit.Column(4);
            words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

            var name = Kit.Row(8);
            name.AddChild(Kit.Icon(Picture(sk.Id), 20, Kit.Ink));
            name.AddChild(Kit.Words($"{sk.Label} · {sk.Level}", 20, 700, Kit.Ink, figures: true));
            words.AddChild(name);

            words.AddChild(new SkillBar((float)sk.Part));
            var line = sk.Now.Length > 0 && sk.Next.Length > 0 ? $"{sk.Now}. {sk.Next}" : sk.Now + sk.Next;
            if (line.Length > 0) words.AddChild(Kit.Words(line, 18, 540, Kit.Soft, wrap: true, most: textW));
            row.AddChild(words);

            var lesson = new WovenLabel($"Lesson · {sk.Marks:0}", Kit.Undyed, 18, 660, figures: true)
            {
                High = 44,
                Pad = 14,
                Tip = sk.Why.Length > 0 ? sk.Why : $"An hour with somebody who knows, for {sk.Marks:0} marks",
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            };
            lesson.Pressed += () => Send("lesson", sk.Id);
            lesson.Refuse(sk.Why.Length > 0 ? sk.Why : null);
            row.AddChild(lesson);
            body.AddChild(row);
        }
    }

    void FillTrade(HudWork work)
    {
        Head("To sell");
        if (work.Stall) Say("At the market now: buyers come by themselves, at the full price.", soft: false);
        if (work.Goods.Count == 0) Say("Nothing yet. Paint or write at the desk, pick herbs from a plant, carve or put up preserves at the counter.");
        else Say("Sell now to a dealer, or stand at the Saturday market on the green for the full price.");
        foreach (var good in work.Goods)
        {
            var g = good;
            Offer(g.Label, g.Note, $"Sell · {g.Marks:0}", "", () => Send("sell", g.Id));
        }

        body.AddChild(LinenSheet.Divider());
        Head("Neighbours asking");
        if (work.Repairs.Count == 0) Say("Nothing of theirs is broken today.");
        foreach (var job in work.Repairs)
        {
            var j = job;
            var why = j.Taken ? "Go over and mend it" : work.Skills.First((skill) => skill.Id == "handiness").Level < 1 ? "Handiness level 1 is wanted" : "";
            Offer(j.Label, j.Note, j.Taken ? "" : "Take it", why, () => Send("repair", j.Id));
        }
    }

    void FillHome(HudWork work)
    {
        Head("How the home lives");
        foreach (var (id, label, note, each) in new[]
        {
            ("plain", "Plain", "Food and no more. On a full purse, they feel it", 0.0),
            ("well", "Well", "Better food and small comforts: a lift all day", Upkeep.WELL),
            ("fine", "Finely", "The best of everything: a real lift all day", Upkeep.FINE),
        })
        {
            var tableId = id;
            var isNow = id == work.Table;
            Offer(label, note, each == 0 ? "No more" : $"{each * work.Heads:0} a day", isNow ? "This is how it is now" : "", () => Send("table", tableId), chosen: isNow);
        }

        body.AddChild(LinenSheet.Divider());
        Head("Wear");
        Say(work.Worn.Count == 0 ? "Nothing at home is near breaking." : $"Getting worn: {string.Join(", ", work.Worn).ToLowerInvariant()}.", soft: false);
        Say("What breaks can be mended by hand at the piece, or for marks from the purse.");
    }

    public void ClickedAt(Vector2 at)
    {
        if (IsOpen && !Root.GetGlobalRect().HasPoint(at) && at.Y < bottomLimit && (!Ask.Visible || !Ask.GetGlobalRect().HasPoint(at)))
            Toggle(false);
    }

    public void Place(Vector2 frame, float bottom)
    {
        (frameSize, bottomLimit) = (frame, bottom);
        if (frame.X <= 0) return;
        var width = Mathf.Min(Width, frame.X - 68);
        var most = bottom - 24;
        scroll.CustomMinimumSize = Vector2.Zero;
        Root.Size = new Vector2(width, 0);
        var around = Root.GetCombinedMinimumSize().Y;
        var scrollH = Mathf.Min(body.GetCombinedMinimumSize().Y + 8, Mathf.Max(120, most - around));
        scroll.CustomMinimumSize = new Vector2(width - 52, scrollH);
        Root.Size = new Vector2(width, Root.GetCombinedMinimumSize().Y);
        Root.Position = new Vector2(frame.X - 34 - Root.Size.X, bottom - Root.Size.Y).Round();

        var askW = Mathf.Min(AskWidth, frame.X - 68);
        Ask.Size = new Vector2(askW, 0);
        Ask.Size = new Vector2(askW, Ask.GetCombinedMinimumSize().Y);
        var askShown = Kit.Shown(Ask);
        var workShown = Kit.Shown(Root);
        if (askShown && workShown)
        {
            if (Root.Size.X + Ask.Size.X + 96 <= frame.X)
            {
                Root.Visible = true;
                var askX = Mathf.Min((frame.X - Ask.Size.X) / 2, Root.Position.X - 24 - Ask.Size.X);
                Ask.Position = new Vector2(Mathf.Max(34, askX), 84).Round();
            }
            else
            {
                // Pending shift decision takes priority when the viewport cannot fit both side by side.
                Root.Visible = false;
                Ask.Position = new Vector2((frame.X - Ask.Size.X) / 2, 84).Round();
            }
        }
        else
        {
            if (workShown && !Root.Visible) Root.Visible = true;
            Ask.Position = new Vector2((frame.X - Ask.Size.X) / 2, 84).Round();
        }
    }

    /// <summary>Stitched progress bar in the kit's paper and line (matching <see cref="NeedMark"/>).</summary>
    sealed partial class SkillBar : Control
    {
        readonly float fill;
        public SkillBar(float part)
        {
            fill = Mathf.Clamp(part, 0f, 1f);
            CustomMinimumSize = new Vector2(120, 12);
            SizeFlagsHorizontal = SizeFlags.ExpandFill;
            MouseFilter = MouseFilterEnum.Ignore;
        }
        public SkillBar() : this(0) { }

        public override void _Draw()
        {
            var r = new Rect2(0, 1, Size.X, 10);
            DrawStyleBox(Back, r);
            var w = Mathf.Max(0, (r.Size.X - 6) * fill);
            if (w > 1) DrawRect(new Rect2(r.Position + new Vector2(3, 3), w, 4), Kit.BarLine);
        }

        static readonly StyleBoxFlat Back = MakeBack();
        static StyleBoxFlat MakeBack()
        {
            var b = new StyleBoxFlat { BgColor = Kit.BarPaper, BorderColor = Kit.BarLine, AntiAliasingSize = 0.7f };
            b.SetBorderWidthAll(2);
            b.SetCornerRadiusAll(3);
            return b;
        }
    }
}
