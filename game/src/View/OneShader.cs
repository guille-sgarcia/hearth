using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Hearth.View;

/// <summary>
/// One shader for one code. The engine makes what the card needs anew for every <see cref="Shader"/>, two of the same words too; what
/// <see cref="Play.Preparing"/> had made behind its bar is of use to the street only if the street's materials take those very shaders.
/// (Not for a shader whose code is changed later: <see cref="People.Surfaces.CutOut"/>.)
/// <para>Figures ask from threads of their own. Nothing of the engine's is touched while the lock is held: whoever waits for the lock waits for a
/// look into a table, never for somebody who may be waiting for the main thread. Two that come at once both make one, and the first to be back is everybody's.</para>
/// </summary>
public static class OneShader
{
    static readonly Dictionary<string, Shader> Made = new();
    static readonly List<Kept> Keepers = new();

    public static Shader Of(string code)
    {
        lock (Made) if (Made.TryGetValue(code, out var there)) return there;
        var mine = new Shader { Code = code };
        var one = First(code, mine);
        if (!ReferenceEquals(one, mine)) mine.Dispose();
        return one;
    }

    /// <summary>This one is there already: whoever asks for its code gets it.</summary>
    public static void Keep(Shader shader) => First(shader.Code, shader);

    static Shader First(string code, Shader mine)
    {
        lock (Made) return Made.TryAdd(code, mine) ? mine : Made[code];
    }

    /// <summary>Held by the code, not by the scene: handed back as the game closes (<see cref="WayOut.HandBack"/>).</summary>
    public static void Drop()
    {
        Shader[] all;
        lock (Made)
        {
            all = [.. Made.Values];
            Made.Clear();
            foreach (var one in Keepers) one.Forget();
        }
        foreach (var one in all) one.Dispose();
    }

    /// <summary>
    /// A shader made when it is first asked for and the same one ever after, from any thread. (Not a <see cref="Lazy{T}"/>: that holds a lock while it makes.)
    /// </summary>
    public sealed class Kept
    {
        readonly Func<Shader> _make;
        Shader? _it;

        public Kept(Func<Shader> make)
        {
            _make = make;
            lock (Made) Keepers.Add(this);
        }

        public Shader Value
        {
            get
            {
                if (Volatile.Read(ref _it) is { } there) return there;
                var mine = _make();
                return Interlocked.CompareExchange(ref _it, mine, null) ?? mine;
            }
        }

        internal void Forget() => Volatile.Write(ref _it, null);
    }
}
