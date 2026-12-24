using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Control = Godot.Control;
using static Hearth.Hud.HudParts;

namespace Hearth.Hud;

/// <summary>
/// Live mode's speech bubbles: a small paper tag over whoever speaks (the topic, then the line) and a
/// one-word reaction over each listener ("Ha!", "Hm.", "Oh…", "Excuse me?"), so a conversation can be
/// read from across the room. Fed by <see cref="HudState.Talks"/>; placed every frame over the drawn
/// head (<see cref="GameHud.Anchor"/>, else the captured spot) with the HUD's projection, and faded every
/// frame as the line gets old: the age the state was captured with runs on at the sim's pace between captures.
/// </summary>
public sealed class TalkBubbles
{
    readonly GameHud hud;
    public Control Root { get; }
    readonly Dictionary<string, (PanelContainer Panel, HudTalk Talk, string Key)> shown = new();
    /// <summary>When the state in hand was painted (ms ticks), and the sim minutes per real second it ran at.</summary>
    ulong paintedAt;
    double pace;

    public TalkBubbles(GameHud hud)
    {
        this.hud = hud;
        Root = new Control { Name = "TalkBubbles", MouseFilter = Control.MouseFilterEnum.Ignore };
        Root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
    }

    public void Paint(HudState s)
    {
        paintedAt = Godot.Time.GetTicksMsec();
        pace = s.TimeScale;
        var seen = new HashSet<string>();
        foreach (var talk in s.Talks)
        {
            seen.Add(talk.AgentId);
            var key = $"{talk.Topic}|{talk.Line}|{talk.Reaction}|{talk.Say}|{talk.Speaker}";
            if (shown.TryGetValue(talk.AgentId, out var old) && old.Key == key)
            {
                shown[talk.AgentId] = (old.Panel, talk, key);
                continue;
            }
            old.Panel?.QueueFree();
            var panel = Build(talk);
            Root.AddChild(panel);
            panel.Modulate = new Color(1, 1, 1, 0);
            panel.CreateTween().TweenProperty(panel, "modulate:a", 1f, 0.18f);
            shown[talk.AgentId] = (panel, talk, key);
        }
        foreach (var id in shown.Keys.Where((id) => !seen.Contains(id)).ToList())
        {
            var panel = shown[id].Panel;
            shown.Remove(id);
            var tween = panel.CreateTween();
            tween.TweenProperty(panel, "modulate:a", 0f, 0.25f);
            tween.TweenCallback(Callable.From(panel.QueueFree));
        }
    }

    /// <summary>How tall the bubble over this person is now, for a line that goes above it.</summary>
    public float HeightOver(string agentId) => shown.TryGetValue(agentId, out var held) && IsInstanceValid(held.Panel) && held.Panel.Visible ? held.Panel.Size.Y + 6 : 0;

    static PanelContainer Build(HudTalk talk)
    {
        var panel = Make<PanelContainer>("TalkBubble");
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        var column = Column(0);
        if (talk.Speaker)
        {
            column.AddChild(Text("TalkTopic", talk.Label.ToUpperInvariant()));
            var line = Text("TalkLine", talk.Line, wrap: true);
            line.CustomMinimumSize = new Vector2(Math.Min(210, 24 + talk.Line.Length * 5.6f), 0);
            column.AddChild(line);
        }
        else
        {
            var word = Text("TalkReaction", talk.Say.Length > 0 ? talk.Say : Word(talk.Reaction));
            word.AddThemeColorOverride("font_color", Tone(talk.Reaction));
            column.AddChild(word);
        }
        panel.AddChild(column);
        return panel;
    }

    /// <summary>A listener's reaction as one word over their head.</summary>
    public static string Word(string reaction) => reaction switch
    {
        "lands" => "Ha! ♥",
        "flat" => "Hm.",
        "awkward" => "Oh… um.",
        "offends" => "Excuse me?",
        _ => "…",
    };

    static Color Tone(string reaction) => reaction switch
    {
        "lands" => HudTheme.DutyGreen,
        "awkward" => HudTheme.InkA(0.6f),
        "offends" => HudTheme.RentRed,
        _ => HudTheme.InkA(0.72f),
    };

    /// <summary>Keep each bubble over its head (every frame), fading it as the line ages.</summary>
    public void Place()
    {
        if (shown.Count == 0) return;
        var scale = hud.AppliedScale;
        var since = (Godot.Time.GetTicksMsec() - paintedAt) / 1000.0;
        foreach (var (panel, talk, _) in shown.Values)
        {
            if (!IsInstanceValid(panel)) continue;
            var head = new Vector3((float)talk.X, (float)talk.Y, (float)talk.Z);
            if (hud.Anchor?.Invoke(talk.AgentId) is { } drawn) head = new Vector3(drawn.X, (float)talk.Y, drawn.Z);
            var spot = hud.Project?.Invoke(head);
            if (spot is not { } p) { panel.Visible = false; continue; }
            panel.Visible = true;
            p /= scale;
            var size = panel.GetCombinedMinimumSize();
            panel.Size = size;
            panel.Position = hud.OffBoard(new Vector2(p.X - size.X / 2, p.Y - size.Y - 6), size);
            var fade = Fade(talk.Age + since * pace);
            panel.SelfModulate = new Color(1, 1, 1, (float)fade);
        }
    }

    /// <summary>A bubble's opacity at this age (sim minutes): whole, then fading over the last 0.8 minutes to a quarter.</summary>
    public static double Fade(double age) => Math.Clamp((HudCapture.TALK_SHOWN - age) / 0.8, 0.25, 1);

    static bool IsInstanceValid(GodotObject node) => GodotObject.IsInstanceValid(node);
}
