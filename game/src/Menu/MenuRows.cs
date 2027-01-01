using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Godot;
using Hearth.Hud;

namespace Hearth.Menu;

/// <summary>
/// <c>HudPreview --menu-rows</c>: nothing in a menu that is up may come, go or move because the saves are read late. A click is aimed at what is seen, and lands a moment later.
/// It asks only what any menu can answer, however it looks: every button there was before the saves were read is the same one in the same place after, and there is no other.
/// </summary>
public sealed partial class MenuRows : Node
{
    readonly FakeHudSession session;
    public MenuRows(FakeHudSession session) => this.session = session;

    static IEnumerable<BaseButton> Buttons(Node root) => root.FindChildren("*", "", true, false).OfType<BaseButton>().Where((one) => one.IsVisibleInTree());
    static Dictionary<ulong, (string Name, Rect2 At)> Look(Node root) => Buttons(root).ToDictionary((one) => one.GetInstanceId(), (one) => ((string)one.Name, one.GetGlobalRect()));

    async System.Threading.Tasks.Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override async void _Ready()
    {
        var wrong = 0;
        try
        {
            GetTree().Root.Size = new Vector2I(1280, 720);
            foreach (var text in new[] { 1, Hearth.Core.Menu.GameSettings.TEXT_SIZES.Max() })
                foreach (var title in new[] { true, false })
                    foreach (var saves in new[] { "no saves", "saves", "saves that cannot be listed" })
                        if (await Try(text, title, saves) is { } what) { wrong++; GD.Print($"FAIL menu rows: {(title ? "title" : "pause")}, {saves}, text {text}: {what}"); }
        }
        catch (Exception error) { wrong++; GD.Print($"FAIL menu rows: {error}"); }
        finally { MenuLayer.Before = null; }
        GD.Print(wrong == 0 ? "PASS menu rows" : $"FAIL menu rows: {wrong} menus");
        WayOut.Quit(GetTree(), wrong == 0 ? 0 : 1);
    }

    async System.Threading.Tasks.Task<string?> Try(double text, bool title, string saves)
    {
        Prefs.Now.TextSize = text;
        // (In its place at once, not on its way there.)
        Prefs.Now.ReducedMotion = true;
        using var read = new ManualResetEventSlim();
        MenuLayer.Before = () => { read.Wait(20000); if (saves == "saves that cannot be listed") throw new System.IO.IOException("the disk is asleep, and has been for so long that this takes more than one line to say"); };
        var menu = new MenuLayer(new FakeMenuHost(session, saves == "no saves"));
        AddChild(menu);
        try
        {
            if (title) menu.OpenTitle(); else menu.OpenPause();
            await Frames(10);
            if (!menu.Reading) return "the saves were there already: nothing was tried";
            var before = Look(menu);
            if (before.Count < 4) return $"only {before.Count} buttons";
            read.Set();
            for (var i = 0; i < 2000 && menu.Reading; i++) await Frames(1);
            if (menu.Reading) return "the saves never came";
            await Frames(10);
            var after = Look(menu);
            foreach (var (id, was) in before)
            {
                if (!after.TryGetValue(id, out var now)) return $"{was.Name} went, or is another button now";
                if (was.At.Position.DistanceTo(now.At.Position) > 0.5f || (was.At.Size - now.At.Size).Length() > 0.5f) return $"{was.Name} moved from {was.At} to {now.At}";
            }
            return after.FirstOrDefault((one) => !before.ContainsKey(one.Key)) is { Key: not 0 } more ? $"{more.Value.Name} came" : null;
        }
        finally { read.Set(); RemoveChild(menu); menu.QueueFree(); }
    }
}
