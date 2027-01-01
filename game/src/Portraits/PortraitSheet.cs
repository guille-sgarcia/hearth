using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Hearth.Core.Sim;
using Hearth.People;
using Hearth.Play;
using Control = Godot.Control;

namespace Hearth.Portraits;

/// <summary>
/// Sheets of portraits, for looking at them:
/// <c>godot --path game scenes/PortraitSheet.tscn -- --into=FILE.png [--who=mira,child,elder,adele] [--moods=calm,glad] [--modes=0,1,2,3]</c>.
/// A row for each person; for every treatment (or mood) the picture at 256 units, at 124 and at 38 in a hoop's round.
/// </summary>
public sealed partial class PortraitSheet : Control
{
    readonly Easel _easel = new();
    readonly Dictionary<string, string> _args = new();

    public override void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs()) { var s = arg.TrimStart('-').Split('=', 2); _args[s[0]] = s.Length > 1 ? s[1] : "1"; }
        HumanAsset.Load();
        FigureShaders.Ready();
        AddChild(_easel);
        Run();
    }

    async Task Frames(int n) { for (var i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    async void Run()
    {
        try { await Make(); }
        catch (Exception error) { GD.PrintErr($"Sheet: {error}"); }
        GetTree().Quit();
    }

    async Task Make()
    {
        var world = Worlds.CreateLane(7);
        Life.Ensure(world);
        Family.Pair(world, "mira", "soren");
        foreach (var (years, name, body) in new[] { (8.0, "child", "feminine"), (15.0, "teen", "masculine"), (4.0, "toddler", "masculine") }) Expect.Give(world, "mira", "soren", years, name, body);
        GD.Print($"Sheet: there are {string.Join(", ", world.Agents.Select((a) => $"{a.Id} {a.LifeStage} {a.Appearance.Skin} {a.Appearance.Hair}"))}");
        var ids = _args.GetValueOrDefault("who", "mira,child,maren,adele").Split(',');
        var moods = _args.GetValueOrDefault("moods", "calm").Split(',');
        var modes = _args.GetValueOrDefault("modes", "0,1,2,3").Split(',').Select(int.Parse).ToArray();
        const int Cell = 256, Wide = Cell + 140, High = Cell + 14;
        using var sheet = Image.CreateEmpty(Wide * moods.Length * modes.Length + 14, High * ids.Length + 14, false, Image.Format.Rgba8);
        sheet.Fill(new Color("#dcc8a2"));
        var big = _args.GetValueOrDefault("into", "user://sheet.png");
        for (var row = 0; row < ids.Length; row++)
        {
            var agent = world.Agents.FirstOrDefault((a) => a.Id == ids[row].Split(':')[0] || a.Name.StartsWith(ids[row].Split(':')[0], StringComparison.OrdinalIgnoreCase));
            if (agent == null) { GD.Print($"Sheet: nobody called {ids[row]}; there are {string.Join(", ", world.Agents.Select((a) => $"{a.Id} {a.Name} {a.LifeStage}"))}"); continue; }
            // (NAME:STAGE:HAIR:SKIN)
            var parts = ids[row].Split(':');
            if (parts.Length > 2) { agent.Appearance.Hair = parts[2]; if (parts.Length > 3) agent.Appearance.Skin = "#" + parts[3]; }
            var stage = ids[row].Contains(':') ? ids[row].Split(':')[1] : agent.LifeStage;
            var person = Person.Build(LookBridge.ToDrawn(agent.Appearance, agent.Id, stage));
            GD.Print($"Sheet: {agent.Id} {stage} {agent.Appearance.Skin} {agent.Appearance.Hair}");
            person.Frozen = true;
            _easel.Stage.AddChild(person);
            for (var m = 0; m < moods.Length; m++)
            {
                var sit = Sitting.For(stage, 30, moods[m], (agent.Id.Sum((c) => c) * 37 % 100) / 100f, 0);
                person.Mood = sit.Face;
                person.SetPose(PoseKind.Idle, 0);
                person.Rotation = new Vector3(0, sit.Turn, 0);
                person.Arrange = sit.Bones;
                person.LookAway = sit.Gaze;
                for (var i = 0; i < 900 && (i < 8 || !person.Figure.NearIn && !person.Figure.NearLost || person.Figure.FacePending); i++) { person.Figure.KeepNear(0); await Frames(1); }
                await Frames(4);
                var marks = person.Figure.Plan.Marks;
                var skull = person.Figure.Skeleton;
                Vector3 OfHead(Vector3 rest) => skull.GlobalTransform * (skull.GetBoneGlobalPose(Bone.Head) * (rest - person.Figure.Plan.Joints[Bone.Head]));
                var spots = new FaceSpots(person.Figure.Person);
                float chin = OfHead(new Vector3(0, spots.Chin, spots.MouthZ)).Y, top = OfHead(new Vector3(0, marks.Crown + 0.03f, spots.EyeZ - 0.09f)).Y;
                Vector3 eyes = OfHead(new Vector3(0, spots.EyeY, spots.EyeZ));
                float tall = 0.5f;
                for (var round = 0; round < 3; round++)
                {
                    tall = _easel.Aim(eyes with { X = (eyes.X * 2 + person.GlobalPosition.X) / 3 }, top, chin, 0.075f, 0.735f);
                    await Frames(1);
                    _easel.Render();
                    await Frames(3);
                    using var raw = _easel.RawPicture.GetImage();
                    raw.Resize(128, 128);
                    var data = raw.GetData();
                    var first = 0;
                    for (; first < 128; first++) { var n = 0; for (var x = 0; x < 128; x++) if (data[(first * 128 + x) * 4 + 3] > 100) n++; if (n >= 2) break; }
                    var off = first / 128f - 0.075f;
                    if (Math.Abs(off) < 0.012f) break;
                    top -= off * tall;
                }
                var at = _easel.On(eyes);
                for (var k = 0; k < modes.Length; k++)
                {
                    _easel.Paint(modes[k], new Color(Core.Sim.Look.Wools.For(world, agent).Hex), new Vector3(at.X, at.Y, 0.075f / tall * (float)marks.Scale), sit.Air, (float)row);
                    await Frames(3);
                    using var art = _easel.Picture.GetImage();
                    if (art.GetFormat() != Image.Format.Rgba8) art.Convert(Image.Format.Rgba8);
                    art.SavePng(big.Replace(".png", $"-{ids[row].Replace(':', '-')}-{moods[m]}-{modes[k]}.png"));
                    var x0 = 14 + (m * modes.Length + k) * Wide;
                    var y0 = 14 + row * High;
                    Blit(sheet, art, x0, y0, Cell, false);
                    Blit(sheet, art, x0 + Cell + 6, y0 + 20, 124, true);
                    Blit(sheet, art, x0 + Cell + 6 + 43, y0 + 170, 38, true);
                }
            }
            person.QueueFree();
            await Frames(2);
        }
        sheet.SavePng(big);
        GD.Print($"Sheet: {big}");
    }

    static void Blit(Image sheet, Image art, int x, int y, int side, bool round)
    {
        using var small = (Image)art.Duplicate();
        small.GenerateMipmaps();
        small.Resize(side, side, Image.Interpolation.Trilinear);
        small.ClearMipmaps();
        if (round)
            for (var v = 0; v < side; v++)
                for (var u = 0; u < side; u++)
                {
                    var d = new Vector2(u + 0.5f - side / 2f, v + 0.5f - side / 2f).Length() - side / 2f;
                    var c = small.GetPixel(u, v);
                    small.SetPixel(u, v, c with { A = Math.Clamp(-d, 0, 1) });
                }
        sheet.BlendRect(small, new Rect2I(0, 0, side, side), new Vector2I(x, y));
    }
}
