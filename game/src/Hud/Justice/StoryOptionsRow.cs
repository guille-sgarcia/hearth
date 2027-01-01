using System;
using System.Collections.Generic;
using Godot;
using Hearth.Hud.Glass;
using Control = Godot.Control;

namespace Hearth.Hud;

public sealed record JusticeRequest(string AgentId, JusticeRoute? Route, JusticeAction? Action = null) : HudCommand("justice");

/// <summary>The Options owner supplies the current switches and posts the returned order on the sim thread.</summary>
public sealed class StoryOptionsRow
{
    public VBoxContainer Row { get; } = Kit.Column(8);
    readonly Dictionary<string, Pill> choices = new();
    readonly CheckRow petty;

    public StoryOptionsRow(StoryOptions options, Action<JusticeAction> send)
    {
        Row.AddChild(Kit.Words("Dark stories", 21, 740));
        var line = new HFlowContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("h_separation", 6);
        line.AddThemeConstantOverride("v_separation", 6);
        Row.AddChild(line);
        foreach (var (id, label) in new[] { ("off", "Off"), ("mine", "Only if I start it"), ("everyone", "Everyone (rare)") })
        {
            var button = LifePanel.Button(label, "", () => { Choose(id); send(new("dark", id)); });
            choices.Add(id, button);
            line.AddChild(button);
        }
        petty = new CheckRow("Small crimes", options.Petty, value => send(new("petty", value ? "on" : "off")));
        Row.AddChild(GlassSheet.Divider());
        Row.AddChild(petty);
        Set(options);
    }

    void Choose(string key)
    {
        foreach (var (id, pill) in choices) pill.On = id == key;
    }

    public void Set(StoryOptions options)
    {
        Choose(options.Dark);
        petty.On = options.Petty;
    }
}
