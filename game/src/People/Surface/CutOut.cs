using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
using Godot;

namespace Hearth.People.Surfaces;

/// <summary>
/// Shaders that cut leaves, flowers and hairs out of flat cards. With several samples a pixel their edges are spread over the
/// samples, but the engine then draws them with the glass, back to front and each one shaded in full however many lie in front
/// of it. With one sample a pixel there is nothing to spread over: the same shader without it is drawn with the walls, where
/// only what is seen is shaded. (Foliage was a third of a Medium frame in rain.)
/// </summary>
public static class CutOut
{
    static readonly object Gate = new();
    static readonly List<(WeakReference<Shader> Shader, string Code)> Known = new();
    static bool _spread = true;

    /// <summary>A shader of this code, kept to the picture's way of cutting if it is one that cuts.</summary>
    public static Shader Made(string code)
    {
        if (!code.Contains("alpha_to_coverage")) return new Shader { Code = code };
        // (Made and written before the gate is taken: figures come here from their own threads, and nobody may hold it while the engine works.)
        while (true)
        {
            var spread = Volatile.Read(ref _spread);
            var shader = new Shader { Code = spread ? code : Plain(code) };
            lock (Gate)
            {
                if (_spread != spread) continue;
                Known.RemoveAll((one) => !one.Shader.TryGetTarget(out _));
                Known.Add((new WeakReference<Shader>(shader), code));
                return shader;
            }
        }
    }

    /// <summary>The code a shader was made of, whichever way it cuts now: what tells one from another, and what is kept in files.</summary>
    public static string CodeOf(Shader shader)
    {
        lock (Gate)
            foreach (var (known, code) in Known)
                if (known.TryGetTarget(out var one) && ReferenceEquals(one, shader)) return code;
        return shader.Code;
    }

    /// <summary>Spread the edges over the samples (more than one a pixel), or cut them clean.</summary>
    public static void Spread(bool spread)
    {
        (WeakReference<Shader> Shader, string Code)[] all;
        lock (Gate)
        {
            if (_spread == spread) return;
            _spread = spread;
            all = [.. Known];
        }
        foreach (var (known, code) in all)
            if (known.TryGetTarget(out var shader) && GodotObject.IsInstanceValid(shader)) shader.Code = spread ? code : Plain(code);
    }

    static string Plain(string code) => Regex.Replace(code.Replace(", alpha_to_coverage", ""), @"^\s*ALPHA_(ANTIALIASING_EDGE|TEXTURE_COORDINATE) = .*;\s*$", "", RegexOptions.Multiline);
}
