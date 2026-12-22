using System.Runtime.InteropServices;

namespace Hearth.MotionTool;

/// <summary>This thread's own processor time (ns): what work costs, whatever else the machine is doing.</summary>
static partial class Cpu
{
    struct Spec { public long Sec, Nano; }
    [DllImport("libc", EntryPoint = "clock_gettime")] static extern int Get(int clock, out Spec at);
    public static long Now { get { Get(3, out var t); return t.Sec * 1_000_000_000 + t.Nano; } }
}
