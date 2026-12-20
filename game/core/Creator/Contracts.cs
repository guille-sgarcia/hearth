using System.Collections.Generic;
using Hearth.Core.Sim;
using Hearth.Core.Sim.Look;

namespace Hearth.Core.Creator;

// src/creator/contracts.ts: the creator's session model. (The stage and the DOM shell are the
// Godot side's to build; only their data shapes that the model uses are here.)

/// <summary>A person being made. AgentId null = new. Touched: what the player changed this session (dropped on commit).</summary>
public sealed record Member
{
    public string? AgentId { get; init; }
    public string First { get; init; } = "";
    public string Family { get; init; } = "";
    public LookV2 Look { get; init; } = new();
    public Wearing Wearing { get; init; } = new();
    public IReadOnlyList<string>? Touched { get; init; }
    /// <summary>The Story tab's starting history (null = none written). Applied once, on commit, as life data.</summary>
    public Backstory? Story { get; init; }

    /// <summary>structuredClone(member).</summary>
    public Member DeepCopy() => this with
    {
        Look = Hearth.Core.Js.JsJson.CloneExact(Look),
        Wearing = Hearth.Core.Js.JsJson.CloneExact(Wearing),
        Touched = Touched == null ? null : new List<string>(Touched),
    };
}

/// <summary>Zone: body, face, hair, skin, makeup, clothes, extras, looks. Scope: person or outfit. Framing: a FRAMINGS key.</summary>
public sealed record View(double Member, string Zone, string Tab, string Occasion, string Outfit, string Scope, bool Sculpt, string Framing, bool Profile);

/// <summary>Partial&lt;View&gt;: the fields a view op sets.</summary>
public sealed record ViewPatch
{
    public double? Member { get; init; }
    public string? Zone { get; init; }
    public string? Tab { get; init; }
    public string? Occasion { get; init; }
    public string? Outfit { get; init; }
    public string? Scope { get; init; }
    public bool? Sculpt { get; init; }
    public string? Framing { get; init; }
    public bool? Profile { get; init; }
}

public sealed record Draft(IReadOnlyList<Member> Members, View View);

public abstract record Op
{
    /// <summary>On the current member.</summary>
    public sealed record Edit(LookEdit Value) : Op;
    /// <summary>Seed makes redo exact; Keep = the padlocked parts.</summary>
    public sealed record Randomize(IReadOnlyList<string> Parts, double Seed, IReadOnlyList<string>? Keep = null) : Op;
    /// <summary>Kind: add, remove or duplicate.</summary>
    public sealed record MemberOp(string Kind, int? Index = null, LookV2? Look = null) : Op;
    public sealed record Name(string? First = null, string? Family = null) : Op;
    /// <summary>The current member's backstory (the Story tab); null clears it.</summary>
    public sealed record Story(Backstory? Value) : Op;
    /// <summary>Never an undo step.</summary>
    public sealed record ViewOp(ViewPatch View) : Op;
}

public static class Zones
{
    public static readonly string[] ZONES = { "body", "face", "hair", "skin", "makeup", "clothes", "extras", "looks", "story" };
}

/// <summary>contracts.ts Session.</summary>
public interface ISession
{
    Draft Draft();
    /// <summary>Same group as the last step replaces it (one drag = one step).</summary>
    void Dispatch(Op op, string? group = null);
    void EndGroup();
    /// <summary>Hover/drag preview of the current member; never in history.</summary>
    void Preview(LookV2? look);
    void Undo();
    void Redo();
    bool CanUndo();
    bool CanRedo();
    string? UndoLabel();
    string? RedoLabel();
    bool Dirty();
    IReadOnlySet<string> Touched();
    (LookV2 Look, Wearing Wearing, Appearance Render) Current();
    System.Action Subscribe(System.Action<Draft> fn);
    List<Member> Commit();
}
