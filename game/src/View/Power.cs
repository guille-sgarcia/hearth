using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Hearth.View;

/// <summary>Whether the machine runs on its battery, where its graphics card is held back. Godot 4 does not say.</summary>
public static class Power
{
    /// <summary>On battery now. False too where it cannot be told.</summary>
    public static bool OnBattery()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return GetSystemPowerStatus(out var status) && status.OnMains == 0;
            if (OperatingSystem.IsMacOS())
            {
                using var ask = Process.Start(new ProcessStartInfo("/usr/bin/pmset", "-g batt") { RedirectStandardOutput = true, UseShellExecute = false });
                if (ask == null || !ask.WaitForExit(1000)) return false;
                return ask.StandardOutput.ReadToEnd().Contains("'Battery Power'", StringComparison.Ordinal);
            }
            const string supplies = "/sys/class/power_supply";
            if (!Directory.Exists(supplies)) return false;
            // (A mouse's battery is one too: only the machine's own, whose scope is not "Device".)
            return Directory.GetDirectories(supplies).Any((one) => Says(one, "type") == "Battery" && Says(one, "scope") != "Device" && Says(one, "status") == "Discharging");
        }
        catch (Exception) { return false; }
    }

    static string Says(string supply, string what)
    {
        var file = Path.Combine(supply, what);
        return File.Exists(file) ? File.ReadAllText(file).Trim() : "";
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PowerStatus
    {
        /// <summary>0 on battery, 1 on mains, 255 not known.</summary>
        public byte OnMains;
        public byte Battery, Percent, Saver;
        public int Seconds, FullSeconds;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetSystemPowerStatus(out PowerStatus status);
}
