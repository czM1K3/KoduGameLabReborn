# Drives the running game for smoke tests: starts it, clicks, types and takes window screenshots.
# Usage:
#   powershell -File tools/Drive-Game.ps1 -Steps "<step>;<step>;..." [-OutDir <folder>] [-Exe <path>]
# Steps:
#   start            start Boku.exe (from its own folder)
#   wait:<seconds>   sleep
#   click:<x>,<y>    left click at window coordinates (window rect, title bar included)
#   rclick:<x>,<y>   right click
#   move:<x>,<y>     move the mouse
#   wheel:<notches>  mouse wheel at the current cursor position (+ = away from the user)
#   key:<keys>       SendKeys syntax, for typing text (key:Hello)
#   press:<Key>      hold a key 100 ms (Keys enum name, "Control+Z" for chords); use for
#                    Enter/Esc/Tab/F-keys, which the game polls once per frame
#   rawkey:<keys>    SendKeys to whatever window has focus (file dialogs), without activating the game
#   shot:<name>      save the window as <OutDir>/<name>.png
#   screen:<name>    save the whole primary screen
#   kill             stop the game
# Example (sign in, New World, blank world, screenshot):
#   "start;wait:22;click:648,495;wait:6;click:400,306;wait:6;click:390,328;wait:15;shot:editor;kill"
# Coordinates assume the default 1040x639 window. Needs an interactive desktop session.
param(
    [Parameter(Mandatory = $true)][string]$Steps,
    [string]$OutDir = (Join-Path $env:TEMP 'kodu-shots'),
    [string]$Exe
)

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Exe) { $Exe = Join-Path $scriptDir '..\Boku\bin\Debug\net9.0\Boku.exe' }
$Exe = (Resolve-Path $Exe).Path

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class KoduDriveWin32 {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, int flags, int extra);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
}
"@

New-Item -ItemType Directory -Force $OutDir | Out-Null

function Get-GameRect {
    $p = Get-Process Boku -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $p) { throw "Boku is not running" }
    [KoduDriveWin32]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
    $r = New-Object KoduDriveWin32+RECT
    [KoduDriveWin32]::GetWindowRect($p.MainWindowHandle, [ref]$r) | Out-Null
    $r
}

function Send-Click([string]$at, [int]$down, [int]$up) {
    $r = Get-GameRect
    $x, $y = $at.Split(',')
    [KoduDriveWin32]::SetCursorPos($r.Left + [int]$x, $r.Top + [int]$y) | Out-Null
    Start-Sleep -Milliseconds 150
    [KoduDriveWin32]::mouse_event($down, 0, 0, 0, 0)
    Start-Sleep -Milliseconds 120
    [KoduDriveWin32]::mouse_event($up, 0, 0, 0, 0)
}

# Note: no variable may be called $s/$S here, PowerShell names are case-insensitive.
foreach ($step in $Steps.Split(';')) {
    $kind, $arg = $step.Trim().Split(':', 2)
    switch ($kind) {
        'start'  { Start-Process $Exe -WorkingDirectory (Split-Path $Exe) | Out-Null }
        'wait'   { Start-Sleep -Milliseconds ([double]$arg * 1000) }
        'move'   { $r = Get-GameRect; $x, $y = $arg.Split(','); [KoduDriveWin32]::SetCursorPos($r.Left + [int]$x, $r.Top + [int]$y) | Out-Null }
        'click'  { Send-Click $arg 2 4 }
        'rclick' { Send-Click $arg 8 16 }
        'press'  {
            # Held for 100 ms: the game polls Keyboard.GetState() once per frame, so SendKeys'
            # instant down+up is missed for non-character keys. Names: System.Windows.Forms.Keys
            # (Enter, Escape, Tab, F4, Delete, Left, ...); "Control+Z" holds the modifier.
            Get-GameRect | Out-Null
            $names = $arg.Split('+')
            $vks = $names | ForEach-Object { [byte][int][System.Windows.Forms.Keys]$_ }
            # SDL identifies keys by scan code (scan 0 only works for a few keys), so send one.
            $ext = @(0x21,0x22,0x23,0x24,0x25,0x26,0x27,0x28,0x2D,0x2E)   # PgUp..Down, Insert, Delete: extended keys
            foreach ($vk in $vks) {
                $flags = if ($ext -contains $vk) { 1 } else { 0 }
                [KoduDriveWin32]::keybd_event($vk, [byte][KoduDriveWin32]::MapVirtualKey($vk, 0), $flags, 0); Start-Sleep -Milliseconds 30
            }
            Start-Sleep -Milliseconds 100
            [array]::Reverse($vks)
            foreach ($vk in $vks) {
                $flags = if ($ext -contains $vk) { 3 } else { 2 }
                [KoduDriveWin32]::keybd_event($vk, [byte][KoduDriveWin32]::MapVirtualKey($vk, 0), $flags, 0); Start-Sleep -Milliseconds 30
            }
        }
        'wheel'  { Get-GameRect | Out-Null; [KoduDriveWin32]::mouse_event(0x0800, 0, 0, [int]$arg * 120, 0) }
        'rawkey' { [System.Windows.Forms.SendKeys]::SendWait($arg) }   # to the focused window (e.g. a file dialog)
        'screen' {
            # Whole primary screen, for windows outside the game (file dialogs, message boxes).
            $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
            $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
            $file = Join-Path $OutDir "$arg.png"
            $bmp.Save($file)
            $g.Dispose(); $bmp.Dispose()
            "screen $file"
        }
        'key'    { Get-GameRect | Out-Null; [System.Windows.Forms.SendKeys]::SendWait($arg) }
        'shot'   {
            $r = Get-GameRect
            Start-Sleep -Milliseconds 300
            $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
            $file = Join-Path $OutDir "$arg.png"
            $bmp.Save($file)
            $g.Dispose(); $bmp.Dispose()
            "shot $file"
        }
        'kill'   { Get-Process Boku -ErrorAction SilentlyContinue | Stop-Process -Force }
        default  { throw "Unknown step '$step'" }
    }
}
