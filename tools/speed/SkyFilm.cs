using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Hearth.Core.View;
using Hearth.View;

namespace Hearth;

// SPEED_FILM="SECONDS:WHAT;...": once everybody is drawn, do these things at these moments of a film and write down every frame.
// WHAT: hour=H (the clock jumps) · weather=KIND · pace=0..3 · save · load · dolly=FROM,TO,SECONDS · end
// Two balls before the lens are lit by no lamp and no sun, only by what the sky (and the bounce) lends: a matt one and a shiny one.
// · recipe=CHANGES (PictureRecipe.With) · lamp=on|off: those near by
// · lawn=PART+PART: the ground's shader without those parts (see Lawn), full for all of it
// · jump=H,HOW: the clock jumps, and in the frame that shows it the bounced light is: plain, left alone · again, thrown away and begun anew ·
//   five / ten, averaged over so few frames for the next forty · quick, sent round anew over five frames and left so
// · look=X,Z,YAW,PITCH,DISTANCE[,HEIGHT]
// SPEED_FILM_SHINE=0.05: how rough the shiny ball is (a window pane is .05).
// SPEED_FILM_SCALE=0.6: the picture is drawn on this share of the lines throughout (Auto is off).
// SPEED_FILM_QUIET=1: no pictures, only what each frame cost the card. SPEED_FILM_CROP=X,Y,W,H: this part of the pictures, at full size.
// SPEED_FILM_TO: the folder. SPEED_FILM_KEEP: a picture every so many frames (and each of the forty after something was done).
public partial class Main
{
    sealed class Film
    {
        public readonly Queue<(double At, string What)> Steps = new();
        public readonly List<string> Rows = new();
        public readonly List<(string Name, Image Picture)> Kept = new();
        public double Clock = -6, DollyAt = -1, From, To, For;
        public int Frame, Since = 1000, Every = 15;
        public string How = "";
        public long HowAt;
        public double HourWas = -1;
        public bool Begun, Balls = true, Quiet = System.Environment.GetEnvironmentVariable("SPEED_FILM_QUIET") == "1";
        public int[]? Crop = System.Environment.GetEnvironmentVariable("SPEED_FILM_CROP") is { Length: > 0 } crop ? crop.Split(',').Select(int.Parse).ToArray() : null;
        public string To_ = "";
        public MeshInstance3D? Matt, Shiny;
        public string Was = "";
        public ulong Last;
        public long Mine, All;
        public double Held;
    }

    Film? _film;
    bool _filmAsked;
    const uint LentOnly = 1u << 19;

    void FilmTick(double delta)
    {
        if (!_filmAsked)
        {
            _filmAsked = true;
            if (System.Environment.GetEnvironmentVariable("SPEED_FILM") is { Length: > 0 } text)
            {
                _film = new Film { To_ = System.Environment.GetEnvironmentVariable("SPEED_FILM_TO")!, Balls = System.Environment.GetEnvironmentVariable("SPEED_FILM_BALLS") != "0" };
                if (int.TryParse(System.Environment.GetEnvironmentVariable("SPEED_FILM_KEEP"), out var every)) _film.Every = every;
                foreach (var step in text.Split(';'))
                {
                    var parts = step.Split(':', 2);
                    _film.Steps.Enqueue((double.Parse(parts[0], CultureInfo.InvariantCulture), parts[1]));
                }
            }
        }
        if (_film is not { } film) return;
        // (Begun, it goes on: a save that loads is part of the film.)
        if (!film.Begun)
        {
            if (_people.Agents == 0 || _people.Built < _people.Agents || LaneBatches.Frames() < 2) return;
            film.Begun = true;
            if (float.TryParse(System.Environment.GetEnvironmentVariable("SPEED_FILM_SCALE"), CultureInfo.InvariantCulture, out var share))
            {
                typeof(PictureSettings).GetProperty("Following")!.SetValue(null, false);
                PictureSettings.SetScale(GetViewport(), share);
            }
            GD.Print($"Film: begins, {_people.BuildQueue} still to be cut, batches done: {_view.Batches.Done}");
        }
        var view = GetViewport().GetViewportRid();
        if (film.Frame == 0) RenderingServer.ViewportSetMeasureRenderTime(view, true);
        if (film.Balls && film.Matt == null)
        {
            film.Matt = Ball(0, 1);
            film.Shiny = Ball(1, float.TryParse(System.Environment.GetEnvironmentVariable("SPEED_FILM_SHINE"), System.Globalization.CultureInfo.InvariantCulture, out var rough) ? rough : .35f);
        }
        if (film.Matt != null)
        {
            var eye = _camera.GlobalTransform;
            film.Matt.GlobalPosition = eye * new Vector3(-.5f, -.75f, -3);
            film.Shiny!.GlobalPosition = eye * new Vector3(.5f, -.75f, -3);
            if (film.Frame % 20 == 0)
                foreach (var node in GetTree().Root.FindChildren("*", "Light3D", true, false))
                    if (node is Light3D light && (light.LightCullMask & LentOnly) != 0) light.LightCullMask &= ~LentOnly;
        }
        film.Clock += delta;
        film.Frame++;
        if (film.How != "" && film.HourWas >= 0 && Math.Abs(_air.Hour - film.HourWas) > .3) { film.HowAt = film.Frame; GD.Print($"Film: {film.Frame} {film.Clock:F3} hour shown, light {film.How}"); }
        film.HourWas = _air.Hour;
        if (film.HowAt > 0)
        {
            var env = _air.World.Environment;
            var age = film.Frame - film.HowAt;
            if (film.How is "again" or "quick" && age == 0) env.SdfgiEnabled = false;
            if (film.How is "again" or "quick" && age == 1) env.SdfgiEnabled = true;
            if (film.How is "five" or "quick" && age == 0) RenderingServer.EnvironmentSetSdfgiFramesToConverge(RenderingServer.EnvironmentSdfgiFramesToConverge.In5Frames);
            if (film.How == "ten" && age == 0) RenderingServer.EnvironmentSetSdfgiFramesToConverge(RenderingServer.EnvironmentSdfgiFramesToConverge.In10Frames);
            if (film.How is "five" or "ten" && age == 40) RenderingServer.EnvironmentSetSdfgiFramesToConverge(RenderingServer.EnvironmentSdfgiFramesToConverge.In30Frames);
            if (age == 40) (film.How, film.HowAt) = ("", 0);
        }
        if (film.Clock < 0) return;
        var now = Godot.Time.GetTicksUsec();
        using var picture = film.Quiet ? null : GetViewport().GetTexture().GetImage();
        // (The picture is the frame before's, and so is what is written beside it.)
        if (film.Was.Length > 0) film.Rows.Add($"{film.Frame},{film.Clock:F4},{(now - film.Last) / 1000.0:F2},{RenderingServer.ViewportGetMeasuredRenderTimeGpu(view):F3},{film.Was}{(picture == null ? "" : "," + Measure(picture))}");
        film.Last = now;
        film.Since++;
        if (picture != null && (film.Since <= 40 || film.Frame % film.Every == 0))
        {
            var small = film.Crop is [var cx, var cy, var cw, var ch] ? picture.GetRegion(new Rect2I(cx, cy, cw, ch)) : (Image)picture.Duplicate();
            if (film.Crop == null) small.Resize(480, 270, Image.Interpolation.Bilinear);
            film.Kept.Add(($"{film.Frame:00000}", small));
        }
        // (What was allocated since the last frame: by this thread, by all; and how long the collector held everything up, and which.)
        var (mine, all, held) = (GC.GetAllocatedBytesForCurrentThread(), GC.GetTotalAllocatedBytes(), GC.GetTotalPauseDuration().TotalMilliseconds);
        film.Was = string.Create(CultureInfo.InvariantCulture, $"{_air.Hour:F4},{_air.Weather},{_camera.TargetDistance:F3},{GetViewport().Scaling3DScale:F2},{mine - film.Mine},{all - film.All},{held - film.Held:F2},{GC.CollectionCount(0)},{GC.CollectionCount(1)},{GC.CollectionCount(2)}");
        (film.Mine, film.All, film.Held) = (mine, all, held);
        if (film.DollyAt >= 0)
        {
            var share = Math.Clamp((film.Clock - film.DollyAt) / film.For, 0, 1);
            _camera.TargetDistance = (float)(film.From + (film.To - film.From) * share);
            _camera.Snap();
        }
        while (film.Steps.Count > 0 && film.Steps.Peek().At <= film.Clock)
        {
            var what = film.Steps.Dequeue().What;
            GD.Print($"Film: {film.Frame} {film.Clock:F3} {what}");
            film.Since = 0;
            var arg = what[(what.IndexOf('=') + 1)..];
            if (what.StartsWith("hour=") || what.StartsWith("jump="))
            {
                if (what[0] == 'j') film.How = arg.Split(',')[1];
                var minute = double.Parse(arg.Split(',')[0], CultureInfo.InvariantCulture) * 60;
                _ = _session.Sim.Ask((world) => { if (minute < world.Clock.Minute) world.Clock.Day += 1; world.Clock.Minute = minute; return true; });
            }
            else if (what.StartsWith("weather=") && WeatherLook.TryParse(arg, out var kind)) _weather = kind;
            else if (what.StartsWith("pace=")) { var pace = int.Parse(arg); _session.SetPaceIndex(pace); GD.Print($"Film: pace {_session.PaceMemory}"); }
            else if (what.StartsWith("look="))
            {
                var n = arg.Split(',').Select((s) => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                _lookAt = new Vector3(n[0], n.Length > 5 ? n[5] : 1.2f, n[1]);
                _follow = false;
                (_camera.Yaw, _camera.Pitch, _camera.TargetDistance) = (n[2], n[3], n[4]);
                _camera.Snap();
            }
            else if (what.StartsWith("lawn=")) Lawn(arg);
            else if (what.StartsWith("recipe=")) PictureSettings.Put(PictureRecipe.Of(PictureSettings.Applied ?? PictureQuality.High).With(arg), GetViewport(), _air.World.Environment, _air.Sun);
            else if (what.StartsWith("lamp="))
            {
                // (Every lamp with a switch within seven metres of what is looked at.)
                var (x, z, on) = (_lookAt!.Value.X, _lookAt.Value.Z, arg == "on");
                _ = _session.Sim.Ask((world) => { foreach (var o in world.Objects) if (o.Lit != null && Math.Abs(o.X - x) < 7 && Math.Abs(o.Z - z) < 7) o.Lit = on; return true; });
            }
            else if (what == "save") _session.QuickSave();
            else if (what == "load") _session.QuickLoad();
            else if (what.StartsWith("dolly="))
            {
                var n = arg.Split(',').Select((s) => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                (film.DollyAt, film.From, film.To, film.For) = (film.Clock, n[0], n[1], n[2]);
            }
            else if (what == "end")
            {
                System.IO.Directory.CreateDirectory(film.To_);
                System.IO.File.WriteAllLines(System.IO.Path.Combine(film.To_, "frames.csv"), film.Rows.Prepend("frame,clock,ms,gpu,hour,weather,distance,scale,own_bytes,all_bytes,gc_ms,gen0,gen1,gen2,matt_r,matt_g,matt_b,shiny_r,shiny_g,shiny_b,dome_r,dome_g,dome_b," + string.Join(',', Enumerable.Range(0, 144).Select((i) => $"t{i}"))));
                foreach (var (name, kept) in film.Kept) kept.SavePng(System.IO.Path.Combine(film.To_, $"{name}.png"));
                GD.Print($"Film: written, {film.Rows.Count} frames");
                _film = null;
                GetTree().Quit();
                return;
            }
        }
    }

    string _lawnWas = "";
    /// <summary>The ground's shader with one part left out (lawn=WHAT): what that part costs is what the frame saves.</summary>
    void Lawn(string without)
    {
        var land = (MeshInstance3D)GetTree().Root.FindChild("Land", true, false);
        var mat = (ShaderMaterial)(land.Mesh.SurfaceGetMaterial(0) ?? land.GetSurfaceOverrideMaterial(0));
        if (_lawnWas == "") _lawnWas = mat.Shader.Code;
        var code = _lawnWas;
        void Cut(string from, string to) { if (!code.Contains(from)) throw new InvalidOperationException($"The ground's shader has no \"{from}\""); code = code.Replace(from, to); }
        foreach (var part in without.Split('+'))
            switch (part)
            {
                case "full": break;
                case "plain": Cut("ALBEDO = col;", "ALBEDO = vec3(0.10, 0.17, 0.035);"); Cut("ROUGHNESS = clamp(rough, 0.04, 1.0);", "ROUGHNESS = 0.94;"); Cut("SPECULAR = spec;", "SPECULAR = 0.22;"); Cut("NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);", ""); break;
                case "paths": Cut("if (p.x > -32.0 && p.x < 38.0", "if (false && p.x < 38.0"); break;
                case "slope": Cut("if (detail > 1.5 && near > 0.0)", "if (false)"); break;
                case "blades": Cut("if (near > 0.0 && detail > 0.5) blades", "if (false) blades"); break;
                case "fine": Cut("if (close > 0.0 && detail > 0.5) fine", "if (false) fine"); break;
                case "clumps": Cut("textureLod(grain, p * 0.37, mip - 1.4)", "vec4(0.5)"); break;
                case "patches": Cut("textureLod(grain, p * 0.011 + vec2(0.13, 0.71), mip - 6.5)", "vec4(0.5)"); break;
                case "fields": Cut("if (out_there > 0.0) {", "if (false) {"); break;
                case "road": Cut("if (tar > 0.0) {", "if (false) {"); break;
                case "flags": Cut("if (on > 0.0) {", "if (false) {"); break;
                case "shore": Cut("if (land < 1.2) {", "if (false) {"); break;
                case "snow": Cut("if (snow > 0.01 && hold > 0.0) {", "if (false) {"); break;
                case "gloss": Cut("specular_schlick_ggx", "specular_disabled"); break;
                case "lambert": Cut("diffuse_burley", "diffuse_lambert"); break;
                default: throw new ArgumentException(part);
            }
        mat.Shader = without == "full" ? new Shader { Code = _lawnWas } : new Shader { Code = code };
    }

    MeshInstance3D Ball(float metal, float rough)
    {
        var ball = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = .3f, Height = .6f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(.6f, .6f, .6f), Metallic = metal, Roughness = rough },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, GIMode = GeometryInstance3D.GIModeEnum.Disabled, Layers = LentOnly,
        };
        AddChild(ball);
        return ball;
    }

    string Measure(Image picture)
    {
        picture.Convert(Image.Format.Rgb8);
        var (wide, high, data) = (picture.GetWidth(), picture.GetHeight(), picture.GetData());
        string Mean(int x0, int y0, int w, int h)
        {
            long r = 0, g = 0, b = 0; var n = 0;
            for (var y = Math.Max(0, y0); y < Math.Min(high, y0 + h); y++)
                for (var x = Math.Max(0, x0); x < Math.Min(wide, x0 + w); x++, n++) { var i = (y * wide + x) * 3; r += data[i]; g += data[i + 1]; b += data[i + 2]; }
            if (n == 0) return "0,0,0";
            return string.Create(CultureInfo.InvariantCulture, $"{r / (double)n:F3},{g / (double)n:F3},{b / (double)n:F3}");
        }
        string At(MeshInstance3D? ball)
        {
            if (ball == null) return "0,0,0";
            var at = _camera.UnprojectPosition(ball.GlobalPosition);
            var size = wide / 60;
            return Mean((int)at.X - size / 2, (int)at.Y - size / 2, size, size);
        }
        var tiles = new string[144];
        for (var t = 0; t < 144; t++)
        {
            long sum = 0; var n = 0;
            for (var y = t / 16 * high / 9; y < (t / 16 + 1) * high / 9; y += 2)
                for (var x = t % 16 * wide / 16; x < (t % 16 + 1) * wide / 16; x += 2, n++) { var i = (y * wide + x) * 3; sum += data[i] * 299 + data[i + 1] * 587 + data[i + 2] * 114; }
            tiles[t] = (sum / 1000.0 / n).ToString("F3", CultureInfo.InvariantCulture);
        }
        return $"{At(film_.Matt)},{At(film_.Shiny)},{Mean(wide / 3, 2, wide / 3, high / 30)},{string.Join(',', tiles)}";
    }
    Film film_ => _film!;
}
