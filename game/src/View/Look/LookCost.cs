using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace Hearth.View;

/// <summary>
/// What each piece of the look costs to draw (<c>--cost</c> in <see cref="LookPreview"/>): the same view drawn with one piece
/// after another left out, all of them in turn, round after round, so whatever else the machine is doing falls on each alike.
/// On a software renderer the process's own processor time is the figure to read: the drawing is all done there, and other
/// programs hardly touch it. On a graphics card read the GPU's.
/// </summary>
public sealed class LookCost
{
    /// <summary>What can be left out. <c>plain</c> is one flat colour for every surface, with a plain sky: the baseline.</summary>
    public static readonly string[] All = { "full", "plain", "land", "road", "pools", "finish", "grain", "sky", "clouds", "radiance", "tufts", "glass", "post", "fog" };

    readonly string[] _variants;
    readonly int _rounds;
    readonly Godot.Environment _env;
    readonly LaneMaterials _look;
    readonly Rid _view;
    readonly List<(ShaderMaterial Mat, Shader Own)> _mats;
    readonly Dictionary<(Shader, string), Shader> _cut = new();
    readonly List<double>[] _cpu, _gpu;
    readonly (bool Fog, bool Volume, bool Adjust, bool Glow) _was;
    readonly int[] _order;
    readonly Random _dice = new(7);
    int _step = -1, _frame;
    TimeSpan _from;

    /// <summary>Frames drawn before a variant is timed.</summary>
    const int Settle = 2;
    /// <summary>Frames timed at a go. (The sky's light is redrawn over some eight: time that many when that is the question.)</summary>
    readonly int _timed;

    public LookCost(string variants, int rounds, int timed, Godot.Environment env, LaneMaterials look, Rid view)
    {
        _variants = variants is "" or "all" ? All : variants.Split(',');
        _timed = timed;
        _order = Enumerable.Range(0, _variants.Length).ToArray();
        (_rounds, _env, _look, _view) = (rounds, env, look, view);
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        _mats = FinishShader.All().Append(look.Glass.Pane).Select((m) => (m, m.Shader)).ToList();
        _cpu = _variants.Select((_) => new List<double>()).ToArray();
        _gpu = _variants.Select((_) => new List<double>()).ToArray();
        _was = (env.FogEnabled, env.VolumetricFogEnabled, env.AdjustmentEnabled, env.GlowEnabled);
    }

    static string Swap(string code, string from, string to)
    {
        if (!code.Contains(from)) throw new InvalidOperationException($"The look's shaders have changed: no \"{from}\" to leave out.");
        return code.Replace(from, to);
    }

    static string Body(string code, string head, string body) => code[..code.LastIndexOf(head, StringComparison.Ordinal)] + head + " {\n" + body + "\n}\n";

    /// <summary>A shader's code without one piece of it.</summary>
    static string Without(string code, string piece)
    {
        var land = code.Contains("uniform vec4 paths[9]");
        var paint = code.Contains("flat int v_kind");
        var sky = code.Contains("shader_type sky");
        var tufts = code.Contains("uniform sampler2D bare");
        if (sky) return piece switch
        {
            "plain" or "sky" => Body(code, "void sky()", "COLOR = mix(horizon, zenith, clamp(EYEDIR.y * 2.0, 0.0, 1.0));"),
            "clouds" => Swap(code, "if (cloud > 0.001) {", "if (false) {"),
            "radiance" => code.Replace("TIME", "1.0"),
            _ => code,
        };
        if (tufts) return code;
        if (piece is "plain" or "glass" && code.Contains("uniform float glow")) return Body(code, "void fragment()", "ALBEDO = vec3(0.04, 0.05, 0.06); ROUGHNESS = 0.05; ALPHA = 0.6;");
        if (piece is "plain" or "land" && land) return Body(code, "void fragment()", "ALBEDO = vec3(0.10, 0.14, 0.05); ROUGHNESS = 0.94;");
        if (piece is "plain" or "finish" && paint) return Swap(code, "if (v_kind > 0) {", "if (false) {");
        if (piece == "road" && land) return Swap(code, "if (tar > 0.0) {", "if (false) {");
        if (piece == "pools" && land) return Swap(code, "if (wet > 0.0) {", "if (false) {");
        if (piece == "grain" && (land || paint))
            return code.Replace("textureLod(grain,", "no_grain(").Replace("float hash1(", "vec4 no_grain(vec2 p, float mip) { return vec4(0.5); }\nfloat hash1(");
        return code;
    }

    void Take(string piece)
    {
        foreach (var (mat, own) in _mats)
        {
            if (!_cut.TryGetValue((own, piece), out var shader))
            {
                var code = Without(own.Code, piece);
                _cut[(own, piece)] = shader = code == own.Code ? own : new Shader { Code = code };
            }
            if (mat.Shader != shader) mat.Shader = shader;
        }
        if (_look.Tufts is { } tufts) RenderLayers.Set(tufts, piece is "tufts" or "plain" ? 0u : 1u);
        _env.AdjustmentEnabled = _was.Adjust && piece != "post";
        _env.GlowEnabled = _was.Glow && piece != "post";
        _env.FogEnabled = _was.Fog && piece != "fog";
        _env.VolumetricFogEnabled = _was.Volume && piece != "fog";
    }

    /// <summary>One frame on. True once every variant has had its rounds.</summary>
    public bool Tick(string view)
    {
        if (_step < 0) { _step = 0; _frame = 0; Take(_variants[0]); return false; }
        // (The first round only has the shaders made, and is not counted.)
        var warm = _step >= _variants.Length;
        var at = _order[_step % _variants.Length];
        _frame++;
        using var me = Process.GetCurrentProcess();
        if (_frame == Settle) _from = me.TotalProcessorTime;
        if (_frame > Settle && warm) _gpu[at].Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(_view));
        if (_frame < (warm ? Settle + _timed : 1)) return false;
        if (warm) _cpu[at].Add((me.TotalProcessorTime - _from).TotalMilliseconds / _timed);
        _frame = 0;
        _step++;
        if (_step == _variants.Length) GD.Print($"[cost] {view}: shaders made at {Time.GetTicksMsec() / 1000} s");
        var over = _step >= _variants.Length * (_rounds + 1);
        if (warm && _step % _variants.Length == 0) Tell(view, _step / _variants.Length - 1);
        // Another order each round, so nothing is always timed after the same neighbour.
        if (_step % _variants.Length == 0) _dice.Shuffle(_order);
        Take(over ? "full" : _variants[_order[_step % _variants.Length]]);
        return over;
    }

    void Tell(string view, int rounds)
    {
        // (Other work on the machine only ever makes a frame longer, so the quick ones are the true ones: a fifth of the way up.)
        static double At(List<double> all, double share) { var of = new List<double>(all); of.Sort(); return of.Count == 0 ? 0 : of[(int)((of.Count - 1) * share)]; }
        var full = At(_cpu[0], 0.5);
        for (var i = 0; i < _variants.Length; i++)
        {
            var own = At(_cpu[i], 0.5);
            GD.Print($"[cost] {rounds} {view} {_variants[i],-9} work {own,6:0} ms  least {At(_cpu[i], 0),6:0}  is {own / full,5:0.00}  saves {full - own,6:0}  gpu {At(_gpu[i], 0.2),6:0} median {At(_gpu[i], 0.5),6:0}");
        }
    }
}
