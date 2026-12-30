using System.Collections.Generic;
using System.Linq;
using Godot;
using Hearth.Hud.Cloth;
using Control = Godot.Control;

namespace Hearth.Hud.Rest;

/// <summary>
/// Bottom left: who is played. The hoop, the name on their wool, the mood in a word, the household's marks, and the four
/// lowest needs on a tape. The hoop, the name and the mood open the mood sheet; the marks open the purse.
/// </summary>
public sealed partial class WhoBlock : Control
{
    readonly Hoop hoop = new(124) { Name = "Portrait", Tip = "How they feel · twice: go to them" };
    readonly WovenLabel person = new("", Kit.Undyed, 24, 750) { Name = "PlayedName" };
    readonly WovenLabel mood = new("", Kit.Undyed, 20, 720) { Name = "Mood", Pad = 20 };
    readonly PurseTag purse = new() { Name = "Purse", Tip = "The purse: costs and wishes" };
    readonly NeedsTape tape = new() { Name = "Needs" };
    List<string> row = new();

    /// <param name="need">A need was pressed (its id).</param>
    /// <param name="near">The hoop was pressed twice: go to them.</param>
    public WhoBlock(System.Action feelings, System.Action money, System.Action<string> need, System.Action near)
    {
        Name = "Who";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(tape);
        AddChild(hoop);
        AddChild(person);
        AddChild(mood);
        AddChild(purse);
        hoop.Pressed += feelings;
        person.Pressed += feelings;
        mood.Pressed += feelings;
        purse.Pressed += money;
        tape.Pressed += need;
        hoop.Twice += near;
        foreach (var part in new Control[] { person, mood, purse, tape }) part.MinimumSizeChanged += Lay;
        Lay();
    }

    public WhoBlock() : this(() => { }, () => { }, (_) => { }, () => { }) { }

    /// <summary>The parts Tab goes through, in order.</summary>
    public Control[] Stops => [hoop, person, mood, purse, .. tape.Stops];
    public Control First => hoop;

    /// <summary>The mark of a need, while it stands under the name.</summary>
    public NeedMark? Mark(string need) => tape.Of(need);

    /// <summary>The mood sheet is open.</summary>
    public bool Feeling { set => hoop.On = value; }

    public void Paint(HudState s)
    {
        var first = s.Name.Split(' ')[0];
        hoop.Of(s.AgentId, first, s.Wool);
        person.Text = first;
        person.Most = 260;
        person.Ground = Kit.Wool(s.Wool);
        person.Tip = s.JobLine.Length > 0 ? $"{s.Name} · {s.JobLine}" : s.Name;
        mood.Text = s.Life?.EmotionLabel ?? s.Mood;
        mood.Icon = s.Life != null ? HudIcons.Emotion(s.Life.Emotion) : s.Mood is "Content" or "Steady" ? "smiley" : "smiley-sad";
        mood.Tip = s.Life?.Causes.FirstOrDefault() is { } cause ? cause.Label : "How they feel, and why";
        purse.Marks = s.Marks;
        row = KitRules.Row(s.Needs.Select((n) => (n.Id, n.Value)).ToList(), row);
        tape.Paint(row.Select((id) => s.Needs.First((n) => n.Id == id)).Select((n) => (n.Id, n.Label, n.Value)).ToList(), s.Bound, (id) => s.Needs.First((n) => n.Id == id).Seen);
    }

    static void Put(Control part, float x, float y)
    {
        part.Position = new Vector2(x, y);
        part.Size = part.GetCombinedMinimumSize();
    }

    void Lay()
    {
        Put(hoop, 0, 0);
        Put(person, 136, 33);
        Put(mood, 136 + person.Size.X, 33);
        Put(purse, mood.Position.X + mood.Size.X + 8, 36);
        Put(tape, 136, 84);
        var size = new Vector2(Mathf.Max(purse.Position.X + purse.Size.X, tape.Position.X + tape.Size.X), 128);
        if (size == Size) return;
        Size = size;
    }
}
