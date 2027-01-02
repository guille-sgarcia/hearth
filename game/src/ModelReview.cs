using Godot;
using Hearth.Build;
using System;
using System.IO;
using System.Linq;

namespace Hearth;

/// <summary>The model sheet runs in its own scene. No interface or world save is loaded.</summary>
public partial class ModelReview : Node3D
{
    public override async void _Ready()
    {
        try
        {
            var args = OS.GetCmdlineUserArgs();
            string Arg(string key) => args.First(a => a.StartsWith(key, StringComparison.Ordinal))[key.Length..];
            string path = Arg("--model="), output = Arg("--sheet=");
            var doc = new GltfDocument();
            var state = new GltfState();
            if (doc.AppendFromFile(path, state) != Error.Ok) throw new InvalidDataException(path);
            var model = (Node3D)doc.GenerateScene(state);
            AddChild(model);
            var box = HouseholdView.LocalBox(model);
            var span = Mathf.Max(.1f, box.Size.Length());
            var centre = box.GetCenter();
            var stem = Arg("--stem=");
            if (HomeCopies.Has(stem)) HomeCopies.Add(model, stem, null);
            var ground = new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = Vector2.One * (span * 30 + 100) },
                Position = centre with { Y = box.Position.Y - .002f },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#bda98e"), Roughness = .83f },
            };
            AddChild(ground);
            var env = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color("#c9dce1"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("#ffefdf"), AmbientLightEnergy = .66f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            };
            AddChild(new WorldEnvironment { Environment = env });
            var sun = new DirectionalLight3D { ShadowEnabled = true, RotationDegrees = new Vector3(-52, -32, 0), LightEnergy = 1.2f };
            AddChild(sun);
            var camera = new Camera3D { Current = true, Near = .01f, Far = 1000 };
            AddChild(camera);
            var yaw = args.Contains("--side") ? 1.88f : .31f;
            Image? sheet = null;
            for (int i = 0; i < 4; i++)
            {
                bool night = i == 2, close = i == 1;
                env.AmbientLightColor = new Color(night ? "#6688bc" : "#ffefdf");
                env.AmbientLightEnergy = night ? .28f : .66f;
                sun.LightColor = new Color(night ? "#ffbb77" : "#ffffff");
                sun.LightEnergy = night ? .56f : 1.2f;
                var distance = i == 3 ? Mathf.Max(15, span * 4) : close ? span * 1.25f : Mathf.Max(6.2f, span * 2);
                var pitch = close ? .28f : .63f;
                camera.Fov = close ? 48 : 40;
                camera.Position = centre + distance * new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
                camera.LookAt(centre);
                for (int frame = 0; frame < 8; frame++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var shot = GetViewport().GetTexture().GetImage();
                var size = shot.GetSize();
                sheet ??= Image.CreateEmpty(size.X * 2, size.Y * 2, false, shot.GetFormat());
                sheet.BlitRect(shot, new Rect2I(Vector2I.Zero, size), new Vector2I(i % 2 * size.X, i / 2 * size.Y));
            }
            if (sheet!.SavePng(output) != Error.Ok) throw new IOException(output);
            sheet.Dispose();
            GetTree().Quit();
        }
        catch (Exception e) { GD.PushError(e.ToString()); WayOut.Quit(GetTree(), 1); }
    }
}
