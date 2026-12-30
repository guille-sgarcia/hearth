using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearth.Core.Sim.Look;

/// <summary>
/// Whose face a person has. A face is put together from five parts (the face itself, the eyes, the nose, the mouth, the jaw), each taken
/// from one of the sculpted heads (<c>game/people/heads.bin</c>): "mira" is all of Mira's; "nia.f2.adele.f1.f4" is Nia's cheekbones, another's
/// eyes, Adele's nose. The first residents have their own. Everyone else is given one when they are made, kept in their look
/// (<see cref="PersonLook.Head"/>); a child has each part from one parent or the other. Read out of names alone: no number is drawn from the world's.
/// </summary>
public static class Heads
{
    /// <summary>What the drawn look calls it.</summary>
    public const string KEY = "head";
    public const int PARTS = 5, FACE = 0, EYES = 1, NOSE = 2, MOUTH = 3, JAW = 4;

    public static readonly string[] WOMEN = { "mira", "nia", "adele", "maren", "tess", "f1", "f2", "f3", "f4" };
    public static readonly string[] MEN = { "jonah", "hugo", "ren", "soren", "m1", "m2", "m3", "m4" };
    /// <summary>The town's first residents: each has the face of that name.</summary>
    public static readonly IReadOnlySet<string> FIRST = new HashSet<string> { "mira", "jonah", "adele", "ren", "nia", "soren", "maren", "tess", "hugo" };
    static readonly HashSet<string> ALL = new(WOMEN.Concat(MEN));

    static uint Hash(string s)
    {
        uint h = 2166136261;
        foreach (var c in s) h = unchecked((h ^ c) * 16777619);
        h ^= h >> 15; h = unchecked(h * 0x2c1b3c6d); h ^= h >> 12; h = unchecked(h * 0x297a2d39);
        return h ^ (h >> 15);
    }

    /// <summary>The five parts of a head as written, or null where it is none.</summary>
    public static string[]? Read(string? head)
    {
        if (string.IsNullOrEmpty(head)) return null;
        var parts = head.Split('.');
        if (parts.Length == 1) parts = Enumerable.Repeat(parts[0], PARTS).ToArray();
        return parts.Length == PARTS && parts.All(ALL.Contains) ? parts : null;
    }

    public static string Write(string[] parts) => parts.All((one) => one == parts[0]) ? parts[0] : string.Join('.', parts);

    /// <summary>A face for someone new, always the same for the same name.</summary>
    public static string Of(string seed, string frame)
    {
        var from = frame == "masculine" ? MEN : WOMEN;
        // (Two heads give most of it, so that it hangs together as one person's; a third one feature at most.)
        string one = from[Hash(seed + ":one") % from.Length], two = from[(Array.IndexOf(from, one) + 1 + Hash(seed + ":two") % (from.Length - 1)) % from.Length], three = from[Hash(seed + ":three") % from.Length];
        var parts = new string[PARTS];
        for (var i = 0; i < PARTS; i++) parts[i] = (Hash($"{seed}:{i}") % 100) switch { < 46 => one, < 84 => two, _ => three };
        // (Nobody new is the whole image of a resident.)
        if (parts.All((p) => p == parts[0])) parts[1 + Hash(seed + ":turn") % (PARTS - 1)] = parts[0] == one ? two : one;
        return Write(parts);
    }

    /// <summary>A child's face: each part from one parent or the other, something from both, and now and then a feature of their own.</summary>
    public static string Child(string a, string b, string seed, string frame)
    {
        if (Read(a) is not { } mother) return Read(b) != null ? Child(b, b, seed, frame) : Of(seed, frame);
        var father = Read(b) ?? mother;
        var parts = new string[PARTS];
        var mine = 0;
        for (var i = 0; i < PARTS; i++) { var first = Hash($"{seed}:from{i}") % 2 == 0; parts[i] = first ? mother[i] : father[i]; if (first) mine++; }
        if (mine is 0 or PARTS) { var turn = Hash(seed + ":both") % PARTS; parts[turn] = mine == 0 ? mother[turn] : father[turn]; }
        if (Hash(seed + ":own") % 100 < 35) { var at = Hash(seed + ":ownpart") % PARTS; parts[at] = Read(Of(seed, frame))![at]; }
        return Write(parts);
    }

    /// <summary>One part of it anew (a creator's shuffle of the eyes alone).</summary>
    public static string With(string? head, int part, string seed, string frame)
    {
        var parts = Read(head) ?? Read(Of(seed, frame))!;
        var from = (frame == "masculine" ? MEN : WOMEN).Where((one) => one != parts[part]).ToArray();
        parts[part] = from[Hash($"{seed}:with{part}") % from.Length];
        return Write(parts);
    }

    /// <summary>The face of someone in this world: the one kept in their look, a first resident's own, their parents', or one from their name.</summary>
    public static string For(World world, string id, PersonLook? person, int deep = 0)
    {
        if (Read(person?.Head) != null) return person!.Head!;
        if (FIRST.Contains(id)) return id;
        var kin = world.Life?.Family?.People?.FirstOrDefault((one) => one.Id == id);
        var frame = person?.Frame ?? kin?.Frame ?? "feminine";
        if (kin is { Parents.Count: > 0 } && kin.Adopted != true && deep < 6)
        {
            string Parent(string parent) => For(world, parent, world.Agents.FirstOrDefault((one) => one.Id == parent)?.Look?.Person, deep + 1);
            return Child(Parent(kin.Parents[0]), Parent(kin.Parents[^1]), $"{world.Seed}:{id}", frame);
        }
        return Of($"{world.Seed}:{id}", frame);
    }

    /// <summary>Keep it with them, where it is not yet (someone from a save before there were any). The first residents' is their name's.</summary>
    public static bool Fill(World world, string id, LookV2? look)
    {
        if (look?.Person is not { } person || Read(person.Head) != null || FIRST.Contains(id)) return false;
        person.Head = For(world, id, person);
        return true;
    }
}
