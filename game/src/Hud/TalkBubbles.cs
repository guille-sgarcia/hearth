using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Control = Godot.Control;
using Hearth.Hud.Glass;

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
    readonly Dictionary<string, (Pill Panel, HudTalk Talk, string Key)> shown = new();
    /// <summary>When the state in hand was painted (ms ticks), and the sim minutes per real second it ran at.</summary>
    ulong paintedAt;
    double pace;
    int? last;
    readonly Dictionary<string, Rect2> bodies = new();
    /// <summary>How far each bubble went from the middle over its head to be off the others. It stays there while it can, and does not jump to and fro as they pass.</summary>
    readonly Dictionary<string, Vector2> aside = new();

    public TalkBubbles(GameHud hud)
    {
        this.hud = hud;
        Root = new Control { Name = "TalkBubbles", MouseFilter = Control.MouseFilterEnum.Ignore };
        Root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        // One made now and thrown away: the first line anybody says would otherwise hold up its frame (20 ms).
        Build(new HudTalk("", 0, 0, 0, "", "A", "a", "", true, 0), null).Free();
    }

    public void Paint(HudState s)
    {
        last = null;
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
            var panel = Build(talk, s.People.GetValueOrDefault(talk.AgentId)?.Wool);
            Root.AddChild(panel);
            panel.Size = panel.GetCombinedMinimumSize();
            panel.Modulate = new Color(1, 1, 1, 0);
            panel.CreateTween().TweenProperty(panel, "modulate:a", 1f, 0.18f);
            shown[talk.AgentId] = (panel, talk, key);
        }
        foreach (var id in shown.Keys.Where((id) => !seen.Contains(id)).ToList())
        {
            var panel = shown[id].Panel;
            shown.Remove(id);
            aside.Remove(id);
            var tween = panel.CreateTween();
            tween.TweenProperty(panel, "modulate:a", 0f, 0.25f);
            tween.TweenCallback(Callable.From(panel.QueueFree));
        }
    }

    /// <summary>How tall the bubble over this person is now, for a line that goes above it.</summary>
    public float HeightOver(string agentId) => shown.TryGetValue(agentId, out var held) && IsInstanceValid(held.Panel) && held.Panel.Visible ? held.Panel.Size.Y + 6 : 0;

    static Pill Build(HudTalk talk, string? wool)
    {
        var text = talk.Speaker ? $"{talk.Label} · {talk.Line}" : talk.Say.Length > 0 ? talk.Say : Word(talk.Reaction);
        var bubble = new Pill("", Kit.Wool(wool)) { Icon = talk.Speaker ? "chats" : "" }.Plain();
        var words = Kit.Words(text, 18, 620, bubble.Words);
        var wraps = Kit.WidthOf(words) > 420;
        if (wraps)
        {
            words.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            words.CustomMinimumSize = new Vector2(420, 0);
        }
        words.MaxLinesVisible = 2;
        bubble.High = wraps ? 62 : 44;
        bubble.Add(words);
        return bubble;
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

    /// <summary>Keep each bubble over its head (every frame), fading it as the line ages.</summary>
    public void Place()
    {
        if (shown.Count == 0) return;
        var scale = hud.AppliedScale;
        var signature = new HashCode();
        signature.Add(hud.LayoutKey);
        bodies.Clear();
        if (hud.State is { } state)
            foreach (var id in state.People.Keys)
            {
                if (hud.HeadOf(id) * (hud.OldScale / scale) is not { } top) continue;
                signature.Add(top.Round());
                var feet = hud.Anchor?.Invoke(id) is { } pos ? hud.Project?.Invoke(pos) / scale : null;
                signature.Add(feet?.Round());
                bodies[id] = new Rect2(top.X - 56, top.Y, 112, Mathf.Max(135, (feet?.Y ?? top.Y) - top.Y));
            }
        var key = signature.ToHashCode();
        if (pace == 0 && last == key) return;
        last = key;
        var since = (Godot.Time.GetTicksMsec() - paintedAt) / 1000.0;
        foreach (var (panel, talk, _) in shown.Values)
        {
            if (!IsInstanceValid(panel)) continue;
            var head = new Vector3((float)talk.X, (float)talk.Y, (float)talk.Z);
            if (hud.Anchor?.Invoke(talk.AgentId) is { } drawn) head = new Vector3(drawn.X, (float)talk.Y, drawn.Z);
            var spot = hud.HeadOf(talk.AgentId) * hud.OldScale ?? hud.Project?.Invoke(head);
            if (spot is not { } p) { panel.Visible = false; continue; }
            p /= scale;
            var size = panel.Size;
            var over = new Vector2(Mathf.Clamp(p.X - size.X / 2, 24, hud.FrameSize.X - size.X - 24), p.Y - size.Y - 6);
            var fade = Fade(talk.Age + since * pace);
            panel.SelfModulate = new Color(1, 1, 1, (float)fade);
            if (aside.TryGetValue(talk.AgentId, out var was))
            {
                var there = new Rect2(over + was, size);
                if (!hud.CardOpen && there.Position.Y >= 12 && !bodies.Any((b) => b.Key != talk.AgentId && there.Intersects(b.Value)) && hud.OffHeads(there, Vector2.Zero, []) == Vector2.Zero)
                {
                    panel.Position = there.Position;
                    panel.Visible = true;
                    continue;
                }
            }
            panel.Position = over;
            foreach (var (other, body) in bodies)
            {
                if (other == talk.AgentId || !panel.GetRect().Intersects(body)) continue;
                var x = p.X > body.GetCenter().X ? body.End.X + 8 : body.Position.X - size.X - 8;
                panel.Position = x >= 20 && x + size.X <= hud.FrameSize.X - 20
                    ? new Vector2(x, panel.Position.Y) : new Vector2(panel.Position.X, body.Position.Y - size.Y - 8);
            }
            // (Off one of them it may have come onto the next one's head.)
            var off = hud.CardOpen ? null : hud.OffHeads(panel.GetRect(), Vector2.Zero, []);
            if (off is { } by) panel.Position += by;
            panel.Visible = off != null && panel.Position.Y >= 12;
            // (While the ring is open none is shown: they come back where they were.)
            if (panel.Visible) aside[talk.AgentId] = panel.Position - over;
            else if (!hud.CardOpen) aside.Remove(talk.AgentId);
        }
    }

    /// <summary>A bubble's opacity at this age (sim minutes): whole, then fading over the last 0.8 minutes to a quarter.</summary>
    public static double Fade(double age) => Math.Clamp((HudCapture.TALK_SHOWN - age) / 0.8, 0.25, 1);

    static bool IsInstanceValid(GodotObject node) => GodotObject.IsInstanceValid(node);
}
