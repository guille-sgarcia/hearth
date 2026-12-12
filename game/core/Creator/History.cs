using System;
using System.Collections.Generic;

namespace Hearth.Core.Creator;

/// <summary>history.ts: snapshot undo. Each step keeps the whole state before and after it; states are immutable.</summary>
public sealed class History<T>
{
    public const int HISTORY_LIMIT = 200;

    sealed class Step
    {
        public string Label = "";
        public string? Group;
        public T Before = default!;
        public T After = default!;
    }

    T present;
    readonly List<Step> past = new();
    readonly List<Step> future = new();
    readonly int limit;
    string? open;
    bool lost;

    public History(T initial, int limit = HISTORY_LIMIT)
    {
        present = initial;
        this.limit = limit;
    }

    public T Present() => present;

    /// <summary>Change the present without recording a step.</summary>
    public void Set(T state) => present = state;

    public void Push(string label, T after, string? group = null)
    {
        var last = past.Count > 0 ? past[^1] : null;
        if (group != null && open == group && last != null && last.Group == group && future.Count == 0)
        {
            last.After = after;
        }
        else
        {
            past.Add(new Step { Label = label, Group = group, Before = present, After = after });
            while (past.Count > Math.Max(1, limit))
            {
                past.RemoveAt(0);
                lost = true;
            }
        }
        open = group;
        future.Clear();
        present = after;
    }

    /// <summary>Close the open group: the next push is a new step even in the same group.</summary>
    public void EndGroup() => open = null;

    public bool Undo()
    {
        open = null;
        if (past.Count == 0) return false;
        var step = past[^1];
        past.RemoveAt(past.Count - 1);
        future.Add(step);
        present = step.Before;
        return true;
    }

    public bool Redo()
    {
        open = null;
        if (future.Count == 0) return false;
        var step = future[^1];
        future.RemoveAt(future.Count - 1);
        past.Add(step);
        present = step.After;
        return true;
    }

    public bool CanUndo() => past.Count > 0;
    public bool CanRedo() => future.Count > 0;
    public string? UndoLabel() => past.Count > 0 ? past[^1].Label : null;
    public string? RedoLabel() => future.Count > 0 ? future[^1].Label : null;
    /// <summary>Steps that can be undone.</summary>
    public int Depth() => past.Count;
    /// <summary>True once a step has fallen off the far end.</summary>
    public bool Trimmed() => lost;
}
