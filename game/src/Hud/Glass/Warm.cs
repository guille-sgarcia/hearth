using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// Makes ready, a little each frame, what the first opened card would otherwise wait for: the icons and the kit's pictures
/// (loaded beside the game, not in it), and the letters of every style, cut where nobody sees them. It takes no longer than
/// two milliseconds of a frame, starts again when the scale of the HUD or the size of its words changes, and rests when done.
/// </summary>
public sealed partial class Warm : Control
{
    /// <summary>The lane is still coming in: its frames are long, and nobody plays yet.</summary>
    public Func<bool>? Loading { get; set; }
    /// <summary>A menu lies over the game.</summary>
    public Func<bool>? Covered { get; set; }

    /// <summary>
    /// Milliseconds of a frame it may take: much while the lane is still coming in, less behind a menu; in play a little, and only
    /// on one frame of <see cref="Every"/>. (Each letter cut sends its whole sheet to the card again: on every frame that was 2 ms of it.)
    /// </summary>
    double slice = 2;
    const int Every = 4;
    bool Early => Time.GetTicksMsec() - began is var since && since < 40000 && (since < 4000 || Loading?.Invoke() == true);
    int turn;
    /// <summary>The commonest first; then capitals, figures and points.</summary>
    const string Letters = "etaoinshrdlucmfwypgbvkqxjzABCDEFGHIJKLMNOPRSTUVWYZ0123456789.,·:+-−'’?!()…Q&%/";

    /// <summary>What stands in a style for figures.</summary>
    const string Figures = "0123456789:.,+−-%/ ·";

    /// <summary>The causes of a mood (<see cref="HudIcons.Cause"/>): their tiles come and go beside the portrait without anything being opened.</summary>
    static readonly string[] Soon = ["fork-knife", "moon", "house-line", "users", "drop", "smiley", "smiley-sad", "chat-teardrop-text", "calendar-heart", "briefcase", "heart", "cloud-rain", "game-controller", "ghost"];

    readonly Queue<(string Path, string Name, bool Icon)> asked = new();
    int waiting = -1;
    int style, letter;
    float cutAt;
    ulong began, spent;

    public Warm()
    {
        Name = "Warm";
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Everything is ready.</summary>
    public bool Done { get; private set; }

    /// <summary>The HUD is drawn at another size now: the letters are to be cut for it.</summary>
    public void Again(float scale)
    {
        var now = scale * 1000 + Kit.SizeOf(20);
        if (now == cutAt) return;
        cutAt = now;
        (style, letter) = (0, 0);
        Done = false;
        SetProcess(true);
    }

    public override void _Ready()
    {
        // (Off the canvas: drawing there cuts the letters all the same.)
        Position = new Vector2(-4000, -4000);
        began = Time.GetTicksMsec();
        foreach (var folder in new[] { "res://ui/icons" })
            foreach (var file in ResourceLoader.ListDirectory(folder))
            {
                var icon = folder.EndsWith("icons");
                if (!file.EndsWith(icon ? ".svg" : ".png")) continue;
                var name = icon ? file[..^4] : $"{folder["res://ui/kit/".Length..]}/{file[..^4]}";
                if (icon ? HudIcons.Holds(name) : Kit.Holds(name)) continue;
                asked.Enqueue(($"{folder}/{file}", name, icon));
            }
        // What stands on the screen from the first minute goes before what a panel shows: asked for too early it holds up its frame.
        var all = asked.OrderBy((one) => Array.IndexOf(Soon, one.Name) is >= 0 and var at ? at : Soon.Length).ToList();
        asked.Clear();
        foreach (var one in all) asked.Enqueue(one);
        waiting = asked.Count;
    }

    public override void _Process(double delta)
    {
        var early = Early;
        slice = early ? 8 : 2;
        if (!early && Covered?.Invoke() != true && ++turn % Every != 0) return;
        var from = Time.GetTicksUsec();
        while (asked.TryPeek(out var next) && Time.GetTicksUsec() - from < slice * 1000)
        {
            var state = ResourceLoader.LoadThreadedGetStatus(next.Path);
            if (state == ResourceLoader.ThreadLoadStatus.InProgress) break;
            if (state == ResourceLoader.ThreadLoadStatus.InvalidResource)
            {
                // (Not asked for yet. A few at a time, behind one another.)
                foreach (var one in asked.Take(6)) if (ResourceLoader.LoadThreadedGetStatus(one.Path) == ResourceLoader.ThreadLoadStatus.InvalidResource) ResourceLoader.LoadThreadedRequest(one.Path, "Texture2D");
                break;
            }
            asked.Dequeue();
            if (state != ResourceLoader.ThreadLoadStatus.Loaded || ResourceLoader.LoadThreadedGet(next.Path) is not Texture2D picture) continue;
            if (next.Icon) HudIcons.Hold(next.Name, picture);
            else Kit.Hold(next.Name, picture);
        }
        if (style < Kit.Cuts.Length) QueueRedraw();
        else if (asked.Count == 0)
        {
            Done = true;
            SetProcess(false);
            QueueRedraw();
            if (OS.IsDebugBuild()) GD.Print($"Kit: {waiting} pictures and the letters of {Kit.Cuts.Length} styles ready after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s, {spent / 1000.0:0} ms of them at work");
        }
    }

    /// <summary>
    /// Has the code of these types compiled on a thread of its own, a little at a time, so that its first use on
    /// a frame does not wait for it. (Not on a thread that gives way to all others: a frame that wants what it is in the middle of would wait as long.)
    /// </summary>
    public static void Compile(params Type[] types) => new System.Threading.Thread(() =>
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (var type in types.SelectMany((t) => t.GetNestedTypes(all).Prepend(t)).Where((t) => !t.ContainsGenericParameters))
            foreach (var method in type.GetMethods(all))
            {
                if (method.IsAbstract || method.ContainsGenericParameters) continue;
                // (It is only ahead of time: one that cannot be is compiled when it runs. And an error on this thread would end the game.)
                try { System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle); }
                catch (Exception error) { GD.PushWarning($"Not compiled ahead: {type.Name}.{method.Name}: {error.Message}"); }
                if (clock.ElapsedMilliseconds < 4) continue;
                System.Threading.Thread.Sleep(8);
                clock.Restart();
            }
        if (OS.IsDebugBuild()) GD.Print($"Kit: the code of {types.Length} parts ready {Time.GetTicksMsec() / 1000.0:0.0} s after the start");
    }) { IsBackground = true, Name = "Hearth code ahead" }.Start();

    public override void _Draw()
    {
        var from = Time.GetTicksUsec();
        var x = 0;
        while (style < Kit.Cuts.Length && Time.GetTicksUsec() - from < slice * 1000)
        {
            var (size, weight, figures) = Kit.Cuts[style];
            var letters = figures ? Figures : Letters;
            var font = Kit.FontOf(size, weight, figures);
            var points = Kit.SizeOf(size);
            // (A letter is cut once for each half of a pixel it can stand on.)
            for (var half = 0; half < 2; half++) DrawChar(font, new Vector2(x++ * 40 + half * 0.5f, 0), letters[letter].ToString(), points);
            if (++letter < letters.Length) continue;
            letter = 0;
            style++;
        }
        spent += Time.GetTicksUsec() - from;
    }
}
