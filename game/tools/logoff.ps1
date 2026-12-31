# logoff.ps1 PROCESS on|off : send a game's window what Windows sends at a log-off that happens (on) or is called off (off). Ends nobody's session.
param([int]$Id, [string]$What)
$ErrorActionPreference = 'Stop' # (or a line that breaks is passed over, and the end is 0)
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Window {
  [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, UIntPtr w, IntPtr l, uint flags, uint timeout, out UIntPtr answer);
}
'@
$window = (Get-Process -Id $Id).MainWindowHandle
if ($window -eq [IntPtr]::Zero) { Write-Output 'It has no window'; exit 1 }
$logoff = [IntPtr]([int]::MinValue) # ENDSESSION_LOGOFF
$answer = [UIntPtr]::Zero
$clock = [Diagnostics.Stopwatch]::StartNew()
# (A runner without a card draws a picture in seconds, and the game answers between two.)
$came = [Window]::SendMessageTimeoutW($window, 0x11, [UIntPtr]::Zero, $logoff, 0, 60000, [ref]$answer)
Write-Output "May the session end? $answer after $($clock.ElapsedMilliseconds) ms"
if ($came -eq [IntPtr]::Zero -or $answer.ToUInt64() -ne 1) { exit 1 }
$clock.Restart()
$ends = if ($What -eq 'on') { [UIntPtr][uint32]1 } else { [UIntPtr]::Zero }
$came = [Window]::SendMessageTimeoutW($window, 0x16, $ends, $logoff, 0, 60000, [ref]$answer)
Write-Output "The session ends ($What): answered after $($clock.ElapsedMilliseconds) ms"
if ($came -eq [IntPtr]::Zero) { exit 1 }
exit 0
