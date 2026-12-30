using System;
using System.Threading;
using Godot;

namespace Hearth;

/// <summary>
/// <c>--strain</c>, for finding what lets go of an engine object too early: a thread that does nothing but collect garbage, so the finalizer
/// is always at work beside the picture, the builders and the end. A fault that shows once in thirty starts then shows in most.
/// </summary>
public static class Strain
{
    static volatile bool _on;

    /// <summary>Only for an end that wants to be still; <c>--abrupt</c> is strained to the last.</summary>
    public static void End() => _on &= WayOut.Abrupt;

    public static void Begin()
    {
        if (_on) return;
        _on = true;
        new Thread(() =>
        {
            long rounds = 0;
            while (_on)
            {
                // (The youngest often, everything now and then: what lived through a few rounds dies in the oldest.)
                GC.Collect(rounds++ % 24 == 0 ? 2 : rounds % 6 == 0 ? 1 : 0, GCCollectionMode.Forced, blocking: true);
                Thread.Sleep(1);
            }
        }) { IsBackground = true, Name = "Hearth strain", Priority = ThreadPriority.AboveNormal }.Start();
        GD.Print("Strain: collecting all the time");
    }
}
