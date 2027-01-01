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
/// And for whoever goes by keys or the pad: on the title they begin on Continue, where Enter does nothing until there is something to go on with, and is never taken for New game;
/// and once they have moved, the focus stays where they put it.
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
            foreach (var pad in new[] { false, true })
                foreach (var saves in new[] { "no saves", "saves", "saves that cannot be listed" })
                    foreach (var (title, downs, to) in new[] { (true, 0, ""), (true, 1, "New game"), (true, 2, "Load game"), (true, 3, "Settings"), (false, 2, "Load game"), (false, 3, "Settings") })
                        if (await Keys(pad, title, saves, downs, to) is { } what) { wrong++; GD.Print($"FAIL menu rows: {(title ? "title" : "pause")} by {(pad ? "pad" : "keys")}, {saves}, moved {downs}: {what}"); }
        }
        catch (Exception error) { wrong++; GD.Print($"FAIL menu rows: {error}"); }
        finally { MenuLayer.Before = null; }
        GD.Print(wrong == 0 ? "PASS menu rows" : $"FAIL menu rows: {wrong} menus");
        WayOut.Quit(GetTree(), wrong == 0 ? 0 : 1);
    }

    static void Late(ManualResetEventSlim read, string saves) =>
        MenuLayer.Before = () => { read.Wait(20000); if (saves == "saves that cannot be listed") throw new System.IO.IOException("the disk is asleep, and has been for so long that this takes more than one line to say"); };

    async System.Threading.Tasks.Task Press(bool pad, bool enter)
    {
        foreach (var down in new[] { true, false })
        {
            Input.ParseInputEvent(pad ? new InputEventJoypadButton { ButtonIndex = enter ? JoyButton.A : JoyButton.DpadDown, Pressed = down }
                : new InputEventKey { Keycode = enter ? Key.Enter : Key.Down, PhysicalKeycode = enter ? Key.Enter : Key.Down, Pressed = down });
            await Frames(2);
        }
    }

    /// <param name="downs">So many times down from where the focus begins, while the saves are still being read.</param>
    /// <param name="to">The choice it is on then, and has to stay on.</param>
    async System.Threading.Tasks.Task<string?> Keys(bool pad, bool title, string saves, int downs, string to)
    {
        Prefs.Now.TextSize = 1;
        Prefs.Now.ReducedMotion = true;
        // (A pad was in the hand already as the menu came; a keyboard is first touched now, and its first press only takes the focus.)
        HudParts.KeyboardNav = Hearth.Hud.Glass.Nav.On = pad;
        using var read = new ManualResetEventSlim();
        Late(read, saves);
        var host = new FakeMenuHost(session, saves == "no saves");
        var menu = new MenuLayer(host);
        AddChild(menu);
        string On() => GetViewport().GuiGetFocusOwner() is { } one ? one.Name.ToString() : "nothing";
        try
        {
            if (title) menu.OpenTitle(); else menu.OpenPause();
            await Frames(10);
            if (!pad) await Press(pad, false);
            if (!menu.Reading) return "the saves were there already: nothing was tried";
            var first = title ? "Continue" : "Goon";
            if (On() != first) return $"the focus begins on {On()}";
            for (var i = 0; i < downs; i++) await Press(pad, false);
            if (downs > 0 && On() != to.Replace(" ", "")) return $"{downs} down from {first} is {On()}";
            if (downs == 0)
            {
                await Press(pad, true);
                if (menu.Page != "" || host.Last != "") return $"Enter while the saves are read did something: {menu.Page}{host.Last}";
            }
            read.Set();
            for (var i = 0; i < 2000 && menu.Reading; i++) await Frames(1);
            if (menu.Reading) return "the saves never came";
            await Frames(10);
            var wanted = downs > 0 ? to.Replace(" ", "") : saves == "saves" ? "Continue" : "Newgame";
            // (Enter on Continue came too soon, and is kept until it is known what there is to go on with.)
            if (downs == 0 && host.Last.StartsWith("load ") != (saves == "saves")) return $"Enter while the saves were read {(saves == "saves" ? "was lost" : $"did {host.Last}")}";
            if (On() != wanted) return $"the focus is on {On()} once the saves are read, not on {wanted}";
            if (downs > 0) return null;
            await Press(pad, true);
            await Frames(4);
            return saves == "saves" ? host.Last.StartsWith("load ") && menu.Page == "" ? null : $"Enter on Continue did not go on: {menu.Page}{host.Last}" : menu.Page == "new" ? null : $"Enter on New game opened {menu.Page}{host.Last}";
        }
        finally { read.Set(); GetViewport().GuiGetFocusOwner()?.ReleaseFocus(); HudParts.KeyboardNav = Hearth.Hud.Glass.Nav.On = false; RemoveChild(menu); menu.QueueFree(); }
    }

    async System.Threading.Tasks.Task<string?> Try(double text, bool title, string saves)
    {
        Prefs.Now.TextSize = text;
        // (In its place at once, not on its way there.)
        Prefs.Now.ReducedMotion = true;
        using var read = new ManualResetEventSlim();
        Late(read, saves);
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
