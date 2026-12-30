using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Hearth.Core.Sim;
using Hearth.People;

namespace Hearth.Play;

/// <summary>
/// Cuts the lane's first residents ahead of time, for the game to be shipped with (<c>game/tools/export.sh</c>):
/// <c>godot --headless --path game res://scenes/BakeFigures.tscn -- --to=DIR</c> writes their files to DIR as
/// <see cref="FigureCache"/> names them. <c>--notices=FILE</c> also writes what the engine asks to be said of it and its parts. It needs no screen. Fails (exit code 1) unless everybody is there.
/// </summary>
public partial class BakeFigures : Node
{
    public override void _Ready()
    {
        NoScreen.MakeRoom();
        var to = ProjectSettings.GlobalizePath("res://figures");
        foreach (var arg in OS.GetCmdlineUserArgs()) 
        {
            if (arg.StartsWith("--to=")) to = arg[5..];
            if (arg.StartsWith("--notices=")) File.WriteAllText(arg[10..], EngineNotices());
        }
        FigureCache.Elsewhere = Path.GetFullPath(to);
        FigureCache.Quality = 6;
        FigureCache.Say = true;
        var people = 0;
        var wrong = 0;
        HumanAsset.Load();
        foreach (var agent in Worlds.CreateLane(7).Agents)
        {
            people++;
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                PeopleView.Cut(LookBridge.ToDrawn(agent.Appearance, agent.Id, LifeStages.StageOf(agent)), true).Free();
                GD.Print($"Bake: {agent.Id} in {clock.ElapsedMilliseconds} ms");
            }
            catch (Exception error)
            {
                wrong++;
                GD.PrintErr($"Bake: {agent.Id} could not be cut: {error}");
            }
        }
        FigureCache.Settle();
        try { SkinRelief.Bake(to); }
        catch (Exception error) { wrong++; GD.PrintErr($"Bake: no skin relief: {error}"); }
        var files = new DirectoryInfo(to).GetFiles().Where((f) => f.Extension is ".figure" or ".near").ToList();
        GD.Print($"Bake: {people} people, {files.Count} files, {files.Sum((f) => f.Length) >> 20} MB");
        GetTree().Quit(wrong == 0 && files.Count >= people * 2 ? 0 : 1);
    }

    static string EngineNotices()
    {
        var text = new System.Text.StringBuilder(Engine.GetLicenseText().Trim()).Append("\n\nWhat Godot is made with:\n");
        foreach (var part in Engine.GetCopyrightInfo())
            foreach (var piece in part["parts"].AsGodotArray<Godot.Collections.Dictionary>())
                text.Append($"\n{part["name"]}\n  {string.Join("\n  ", piece["copyright"].AsStringArray().Select((who) => $"(c) {who}"))}\n  License: {piece["license"]}\n");
        foreach (var (name, words) in Engine.GetLicenseInfo()) text.Append($"\n---- {name}\n\n{words.AsString().Trim()}\n");
        return text.ToString();
    }
}
