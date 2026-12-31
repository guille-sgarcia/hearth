using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Hearth.Hud.Glass;

/// <summary>
/// Makes ready, a little each frame, what the first opened card would otherwise wait for: the icons and the kit's pictures
/// (loaded beside the game, not in it), and the letters of every style, cut where nobody sees them. It takes no longer than
/// <see cref="Slice"/> of a frame, starts again when the scale of the HUD or the size of its words changes, and rests when done.
/// </summary>
public sealed partial class Warm : Control
{
    /// <summary>
    /// Milliseconds of a frame it may take: much in the first seconds, while the lane is still coming in; after that a little, and only
    /// on one frame of <see cref="Every"/>. (Each letter cut sends its whole sheet to the card again: on every frame that was 2 ms of it.)
    /// </summary>
    double Slice => Early ? 6.0 : 2.0;
    const int Every = 4;
    bool Early => Time.GetTicksMsec() - began < 4000;
    int turn;
    /// <summary>The commonest first; then capitals, figures and points.</summary>
    const string Letters = "etaoinshrdlucmfwypgbvkqxjzABCDEFGHIJKLMNOPRSTUVWYZ0123456789.,·:+-−'’?!()…Q&%/";

    /// <summary>The causes of a mood (<see cref="HudIcons.Cause"/>): their tiles come and go beside the portrait without anything being opened.</summary>
    static readonly string[] Soon = ["fork-knife", "moon", "house-line", "users", "drop", "smiley", "smiley-sad", "chat-teardrop-text", "calendar-heart", "briefcase", "heart", "cloud-rain", "game-controller", "ghost"];

    readonly Queue<(string Path, string Name, bool Icon)> asked = new();
    int waiting = -1;
    int style, letter;
    float cutAt;
    ulong began;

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
        if (!Early && ++turn % Every != 0) return;
        var from = Time.GetTicksUsec();
        while (asked.TryPeek(out var next) && Time.GetTicksUsec() - from < Slice * 1000)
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
        if (style < Kit.Styles.Length) QueueRedraw();
        else if (asked.Count == 0)
        {
            Done = true;
            SetProcess(false);
            QueueRedraw();
            if (OS.IsDebugBuild()) GD.Print($"Kit: {waiting} pictures and the letters of {Kit.Styles.Length} styles ready after {(Time.GetTicksMsec() - began) / 1000.0:0.0} s");
        }
    }

    /// <summary>Has the code of these types compiled on another thread, so that its first use on a frame does not wait for it.</summary>
    public static void Compile(params Type[] types) => System.Threading.Tasks.Task.Run(() =>
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
        foreach (var type in types.SelectMany((t) => t.GetNestedTypes(all).Prepend(t)).Where((t) => !t.ContainsGenericParameters))
            foreach (var method in type.GetMethods(all))
                if (!method.IsAbstract && !method.ContainsGenericParameters) System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
    });

    public override void _Draw()
    {
        var from = Time.GetTicksUsec();
        var x = 0;
        while (style < Kit.Styles.Length && Time.GetTicksUsec() - from < Slice * 1000)
        {
            var (size, weight, figures) = Kit.Styles[style];
            var font = Kit.FontOf(size, weight, figures);
            var points = Kit.SizeOf(size);
            // (A letter is cut once for each quarter of a pixel it can stand on.)
            for (var quarter = 0; quarter < 4; quarter++) DrawChar(font, new Vector2(x++ * 40 + quarter * 0.25f, 0), Letters[letter].ToString(), points);
            if (++letter < Letters.Length) continue;
            letter = 0;
            style++;
        }
    }
}
