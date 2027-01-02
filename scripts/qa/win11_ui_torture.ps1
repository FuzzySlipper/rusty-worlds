param(
    [string]$OutDir = "C:\Users\agent\crew\ui-torture",
    [string]$DebugUrl = "",
    [int]$DragIterations = 56,
    [string]$WindowTitle = "Crossroads"
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Win11UiInput {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct CURSORINFO {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(out CURSORINFO pci);
    [DllImport("user32.dll")] public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint nFlags);

    public const uint INPUT_MOUSE = 0;
    public const uint INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint KEYEVENTF_SCANCODE = 0x0008;
    public const uint KEYEVENTF_KEYUP = 0x0002;

    public static IntPtr FindWindowByTitle(string contains) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => {
            if (!IsWindowVisible(h)) return true;
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, 256);
            if (sb.ToString().IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0) {
                RECT r;
                if (GetWindowRect(h, out r) && (r.Right - r.Left) > 400 && (r.Bottom - r.Top) > 300) {
                    found = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static void SendMouseFlag(uint flag) {
        var inp = new INPUT[1];
        inp[0].type = INPUT_MOUSE;
        inp[0].U.mi.dwFlags = flag;
        SendInput(1, inp, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void SmoothMove(int x0, int y0, int x1, int y1, int steps, int delayMs) {
        for (int i = 1; i <= steps; i++) {
            double t = (double)i / steps;
            int x = (int)Math.Round(x0 + (x1 - x0) * t);
            int y = (int)Math.Round(y0 + (y1 - y0) * t);
            SetCursorPos(x, y);
            if (delayMs > 0) Thread.Sleep(delayMs);
        }
    }

    public static void ClickAt(int x, int y, bool right = false) {
        SetCursorPos(x, y);
        Thread.Sleep(35);
        SendMouseFlag(right ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(45);
        SendMouseFlag(right ? MOUSEEVENTF_RIGHTUP : MOUSEEVENTF_LEFTUP);
        Thread.Sleep(55);
    }

    public static void TapKey(ushort vk, int holdMs = 45) {
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        var down = new INPUT[1];
        down[0].type = INPUT_KEYBOARD;
        down[0].U.ki.wVk = vk;
        down[0].U.ki.wScan = scan;
        down[0].U.ki.dwFlags = scan != 0 ? KEYEVENTF_SCANCODE : 0;
        SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
        Thread.Sleep(holdMs);
        down[0].U.ki.dwFlags = (scan != 0 ? KEYEVENTF_SCANCODE : 0) | KEYEVENTF_KEYUP;
        SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
        Thread.Sleep(70);
    }

    public static bool IsOsCursorShowing() {
        var ci = new CURSORINFO();
        ci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
        if (!GetCursorInfo(out ci)) return false;
        return (ci.flags & 1) != 0;
    }

    public static void CaptureRect(RECT r, string path) {
        int w = Math.Max(1, r.Right - r.Left);
        int h = Math.Max(1, r.Bottom - r.Top);
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
            using (var g = Graphics.FromImage(bmp)) {
                g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, h));
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
"@

function Invoke-LiveDebug($cmd, $argsJson = "{}") {
    if (-not $DebugUrl) { return $null }
    try {
        $body = @{ command = $cmd; args = (ConvertFrom-Json $argsJson) } | ConvertTo-Json -Compress
        return Invoke-RestMethod -Uri "$DebugUrl/v1/command" -Method Post -ContentType "application/json" -Body $body -TimeoutSec 5
    } catch {
        return $null
    }
}

$hwnd = [Win11UiInput]::FindWindowByTitle($WindowTitle)
if ($hwnd -eq [IntPtr]::Zero) {
    throw "Could not find visible window matching '$WindowTitle'"
}
[Win11UiInput]::ShowWindow($hwnd, 9) | Out-Null
[Win11UiInput]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 300

$rect = New-Object Win11UiInput+RECT
[Win11UiInput]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
$W = $rect.Right - $rect.Left
$H = $rect.Bottom - $rect.Top
$CX = $rect.Left + [int]($W / 2)
$CY = $rect.Top + [int]($H / 2)

Write-Host "Target window: ${W}x${H} at ($($rect.Left), $($rect.Top))"

$VK_ESC = 0x1B
$VK_TAB = 0x09
$VK_Q = 0x51
$VK_I = 0x49
$VK_Y = 0x59
$VK_F3 = 0x72
$VK_Z = 0x5A

$report = [ordered]@{
    window = "${W}x${H}"
    started = (Get-Date).ToString("o")
    dragIterations = $DragIterations
    cursorStates = [ordered]@{}
    steps = @()
    conservation = $null
}

# 1. Baseline gameplay shot
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-00-gameplay.png"))
$report.cursorStates["gameplay"] = [Win11UiInput]::IsOsCursorShowing()

# 2. Escape / Game Menu + Settings tabs
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 350
[Win11UiInput]::SmoothMove($CX, $CY, $CX, $CY - 20, 6, 15)
Start-Sleep -Milliseconds 120
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-01-game-menu.png"))
$report.cursorStates["gameMenu"] = [Win11UiInput]::IsOsCursorShowing()
$report.steps += "Opened Game Menu via real Esc"

# Click Settings button (approx 4th row inside centered main menu)
[Win11UiInput]::ClickAt($CX, $CY - [int]($H * 0.04))
Start-Sleep -Milliseconds 300
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02-settings.png"))
$report.steps += "Opened Settings & captured"
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 180
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 250

# 3. Character Sheet (Y)
[Win11UiInput]::TapKey($VK_Y)
Start-Sleep -Milliseconds 350
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-03-character.png"))
$report.steps += "Opened Character Sheet via Y"
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 250

# 4. Quest Journal (F3)
[Win11UiInput]::TapKey($VK_F3)
Start-Sleep -Milliseconds 350
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-04-journal.png"))
$report.steps += "Opened Quest Journal via F3"
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 250

# 5. Radial Menu (Q) 360-degree vector sweep + inner deadzone cancel
[Win11UiInput]::TapKey($VK_Q)
Start-Sleep -Milliseconds 300
$rad = [int]([Math]::Min($W, $H) * 0.24)
for ($deg = 0; $deg -lt 360; $deg += 45) {
    $a = $deg * [Math]::PI / 180.0
    $tx = $CX + [int]($rad * [Math]::Sin($a))
    $ty = $CY - [int]($rad * [Math]::Cos($a))
    [Win11UiInput]::SmoothMove($CX, $CY, $tx, $ty, 5, 12)
    Start-Sleep -Milliseconds 60
    if ($deg -eq 45) {
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05-radial.png"))
    }
}
# Pull back to inner deadzone and right-click cancel
[Win11UiInput]::SmoothMove($CX + $rad, $CY, $CX, $CY, 6, 12)
[Win11UiInput]::ClickAt($CX, $CY, $true)
Start-Sleep -Milliseconds 200
$report.steps += "Swept Radial 360 degrees (8 wedges) + deadzone right-click cancel"

# Rapid open/Esc stress (10x)
for ($k = 0; $k -lt 10; $k++) {
    [Win11UiInput]::TapKey($VK_Q, 30)
    Start-Sleep -Milliseconds 50
    [Win11UiInput]::TapKey($VK_ESC, 30)
    Start-Sleep -Milliseconds 50
}
$report.steps += "Rapid Radial open/Esc cancel 10x"

# 6. Inventory + 56-iteration Drag-and-Drop Torture Suite
$beforeState = Invoke-LiveDebug "scene.observe"
[Win11UiInput]::TapKey($VK_I)
Start-Sleep -Milliseconds 400
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-06-inventory.png"))

# Sample drag origin across pack area (centered right-hand grid inside pack window)
$srcX = $CX
$srcY = $CY - [int]($H * 0.08)
$corners = @(
    @($rect.Left + 4, $rect.Top + 4),
    @($rect.Right - 4, $rect.Top + 4),
    @($rect.Left + 4, $rect.Bottom - 4),
    @($rect.Right - 4, $rect.Bottom - 4),
    @($rect.Left - 20, $CY),
    @($rect.Right + 20, $CY),
    @($CX, $rect.Top + 28),
    @($CX, $rect.Bottom - 16)
)

for ($i = 0; $i -lt $DragIterations; $i++) {
    $sx = $srcX + (($i % 4) - 2) * 78
    $sy = $srcY + (([int]($i / 4) % 2) * 86)
    $mode = $i % 7

    [Win11UiInput]::SetCursorPos($sx, $sy)
    Start-Sleep -Milliseconds 20
    [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTDOWN)
    Start-Sleep -Milliseconds 25

    $dest = $corners[$i % $corners.Length]
    [Win11UiInput]::SmoothMove($sx, $sy, $dest[0], $dest[1], 6, 8)
    if ($i -eq 1) {
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-07-dnd-mid-drag.png"))
    }

    if ($mode -eq 0) {
        # Escape mid-drag
        [Win11UiInput]::TapKey($VK_ESC, 30)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } elseif ($mode -eq 1) {
        # Tab mid-drag
        [Win11UiInput]::TapKey($VK_TAB, 30)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } elseif ($mode -eq 2) {
        # Radial hotkey mid-drag
        [Win11UiInput]::TapKey($VK_Q, 30)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } elseif ($mode -eq 3) {
        # Right-click mid-drag
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTDOWN)
        Start-Sleep -Milliseconds 25
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTUP)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } else {
        # Release in corner / dead gutter / off-window
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    }
    Start-Sleep -Milliseconds 40
}

[Win11UiInput]::SmoothMove($CX + 180, $CY, $CX, $CY, 5, 10)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-08-inventory-after-torture.png"))
$afterState = Invoke-LiveDebug "scene.observe"
$report.steps += "Executed $DragIterations real-OS drag-and-drop torture iterations"

if ($beforeState -and $afterState) {
    $report.conservation = @{
        before = $beforeState
        after = $afterState
    }
}

# Close Pack cleanly
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 250
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-09-post-close.png"))
$report.finished = (Get-Date).ToString("o")

$reportPath = Join-Path $OutDir "win11-torture-report.json"
$report | ConvertTo-Json -Depth 6 | Set-Content -Path $reportPath -Encoding ASCII
Write-Host "Torture run complete. Report: $reportPath"
