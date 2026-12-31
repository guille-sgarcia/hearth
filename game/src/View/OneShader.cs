using System.Collections.Generic;
using Godot;

namespace Hearth.View;

/// <summary>
/// One shader for one code. The engine makes what the card needs anew for every <see cref="Shader"/>, two of the same words too; what
/// <see cref="Play.Preparing"/> had made behind its bar is of use to the street only if the street's materials take those very shaders.
/// (Not for a shader whose code is changed later: <see cref="People.Surfaces.CutOut"/>.)
/// </summary>
public static class OneShader
{
    static readonly Dictionary<string, Shader> Made = new();

    public static Shader Of(string code)
    {
        lock (Made) return Made.TryGetValue(code, out var shader) ? shader : Made[code] = new Shader { Code = code };
    }

    /// <summary>This one is there already: whoever asks for its code gets it.</summary>
    public static void Keep(Shader shader)
    {
        lock (Made) Made.TryAdd(shader.Code, shader);
    }
}
