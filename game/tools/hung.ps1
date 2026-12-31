# Whose fault is an end that hangs? game/tools/hung.ps1 -Id PROCESS -Log FILE -Out FOLDER, beside a game on Windows that was started with its output going to FILE.
# It waits for the game's last word, "Closed: nothing is left to save". A good end is over about a second later; if the game is still there after -After seconds,
# what every thread is waiting for is written to FOLDER (a minidump of a few megabytes, by Windows' own dbghelp.dll: nothing is installed), and once more a second later. The game's threads
# stand still meanwhile, the one that would cut it short (WayOut.cs, after four seconds) with them, so it cannot be gone in the middle of it.
param([Parameter(Mandatory)][int]$Id, [Parameter(Mandatory)][string]$Log, [Parameter(Mandatory)][string]$Out, [double]$After = 2, [int]$Limit = 900)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class Hung
{
    [DllImport("dbghelp.dll", SetLastError = true)]
    static extern bool MiniDumpWriteDump(IntPtr process, uint id, SafeFileHandle file, uint type, IntPtr exception, IntPtr user, IntPtr callback);
    public static void Write(System.Diagnostics.Process game, string path, uint type)
    {
        using (var file = new FileStream(path, FileMode.Create))
            if (!MiniDumpWriteDump(game.Handle, (uint)game.Id, file.SafeFileHandle, type, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero)) throw new Exception("No dump: " + Marshal.GetLastWin32Error());
    }
}
'@
$game = Get-Process -Id $Id
$null = $game.Handle
New-Item -ItemType Directory -Force $Out | Out-Null
$clock = [Diagnostics.Stopwatch]::StartNew()
function Said {
    # (Read beside the game, which holds the file open.)
    $file = [IO.File]::Open($Log, 'Open', 'Read', 'ReadWrite, Delete')
    try { $null = $file.Seek([Math]::Max(0, $file.Length - 65536), 'Begin'); (New-Object IO.StreamReader $file).ReadToEnd() -match 'Closed: nothing is left to save' } finally { $file.Dispose() }
}
while (-not (Said)) {
    if ($game.HasExited) { "It ended without its last word"; exit 1 }
    if ($clock.Elapsed.TotalSeconds -gt $Limit) { "It did not close within $Limit s"; exit 1 }
    Start-Sleep -Milliseconds 50
}
$closed = [Diagnostics.Stopwatch]::StartNew()
foreach ($at in $After, ($After + 1)) {
    while (-not $game.HasExited -and $closed.Elapsed.TotalSeconds -lt $at) { Start-Sleep -Milliseconds 20 }
    if ($game.HasExited) { "It ended $([Math]::Round($closed.Elapsed.TotalSeconds, 2)) s after its last word"; exit 0 }
    # (Threads and their stacks, what those point to, loaded and unloaded modules, handles, thread times and names.)
    $path = Join-Path $Out "hung-$Id-$at.dmp"
    [Hung]::Write($game, $path, [uint32]0x1064)
    "Still there after $at s: $path, $([Math]::Round((Get-Item $path).Length / 1MB, 1)) MB"
}
