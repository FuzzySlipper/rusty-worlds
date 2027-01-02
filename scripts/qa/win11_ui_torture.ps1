param(
    [string]$OutDir = "C:\Users\agent\crew\ui-torture",
    [string]$DebugUrl = "",
    [int]$DragIterations = 56,
    [string]$WindowTitle = "Crossroads",
    [string]$StartScene = "street"
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type -ReferencedAssemblies System.Drawing, System.Windows.Forms -TypeDefinition @"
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
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(out CURSORINFO pci);
    [DllImport("user32.dll")] public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] public static extern short VkKeyScan(char ch);

    public const uint INPUT_MOUSE = 0;
    public const uint INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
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

    public static RECT GetClientScreenRect(IntPtr hWnd) {
        RECT c;
        GetClientRect(hWnd, out c);
        POINT tl = new POINT { X = c.Left, Y = c.Top };
        POINT br = new POINT { X = c.Right, Y = c.Bottom };
        ClientToScreen(hWnd, ref tl);
        ClientToScreen(hWnd, ref br);
        return new RECT { Left = tl.X, Top = tl.Y, Right = br.X, Bottom = br.Y };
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
        Thread.Sleep(60);
    }

    public static void KeyDown(ushort vk) {
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        uint ext = (vk >= 0x21 && vk <= 0x2E) ? KEYEVENTF_EXTENDEDKEY : 0;
        var down = new INPUT[1];
        down[0].type = INPUT_KEYBOARD;
        down[0].U.ki.wVk = vk;
        down[0].U.ki.wScan = scan;
        down[0].U.ki.dwFlags = (scan != 0 ? KEYEVENTF_SCANCODE : 0) | ext;
        SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void KeyUp(ushort vk) {
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        uint ext = (vk >= 0x21 && vk <= 0x2E) ? KEYEVENTF_EXTENDEDKEY : 0;
        var up = new INPUT[1];
        up[0].type = INPUT_KEYBOARD;
        up[0].U.ki.wVk = vk;
        up[0].U.ki.wScan = scan;
        up[0].U.ki.dwFlags = (scan != 0 ? KEYEVENTF_SCANCODE : 0) | ext | KEYEVENTF_KEYUP;
        SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void TapKey(ushort vk, int holdMs = 45) {
        KeyDown(vk);
        Thread.Sleep(holdMs);
        KeyUp(vk);
        Thread.Sleep(85);
    }

    public static void TypeText(string text) {
        foreach (char ch in text) {
            short mapped = VkKeyScan(ch);
            if (mapped == -1) continue;
            ushort vk = (ushort)(mapped & 0xFF);
            bool shift = (mapped & 0x100) != 0;
            if (shift) { KeyDown(0x10); Thread.Sleep(15); }
            TapKey(vk, 25);
            if (shift) { KeyUp(0x10); Thread.Sleep(15); }
        }
        Thread.Sleep(60);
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

function Run-ConsoleLine($line, $waitMs = 350) {
    [Win11UiInput]::TapKey(0xBF, 40) # '/'
    Start-Sleep -Milliseconds 180
    [Win11UiInput]::TypeText($line)
    [Win11UiInput]::TapKey(0x0D, 45) # Enter
    Start-Sleep -Milliseconds $waitMs
    [Win11UiInput]::TapKey(0x1B, 40) # Esc closes typing line back to gameplay
    Start-Sleep -Milliseconds 220
}

$hwnd = [Win11UiInput]::FindWindowByTitle($WindowTitle)
if ($hwnd -eq [IntPtr]::Zero) {
    throw "Could not find visible window matching '$WindowTitle'"
}
[Win11UiInput]::ShowWindow($hwnd, 3) | Out-Null
[Win11UiInput]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 400

$rect = [Win11UiInput]::GetClientScreenRect($hwnd)
$W = $rect.Right - $rect.Left
$H = $rect.Bottom - $rect.Top
$CX = $rect.Left + [int]($W / 2)
$CY = $rect.Top + [int]($H / 2)
Write-Host "Target client area: ${W}x${H} at ($($rect.Left), $($rect.Top))"

$VK_ESC = 0x1B
$VK_ENTER = 0x0D
$VK_TAB = 0x09
$VK_DOWN = 0x28
$VK_OEM_6 = 0xDD # ']'
$VK_Q = 0x51
$VK_I = 0x49
$VK_Y = 0x59
$VK_F3 = 0x72

$report = [ordered]@{
    window = "${W}x${H}"
    started = (Get-Date).ToString("o")
    scene = $StartScene
    dragIterations = $DragIterations
    cursorStates = [ordered]@{}
    steps = @()
}

# Acquire pointer lock cleanly in gameplay.
[Win11UiInput]::ClickAt($CX, $CY, $false)
Start-Sleep -Milliseconds 200

# Switch to playable scene (street) via typing console.
if ($StartScene) {
    Run-ConsoleLine "start $StartScene" 1100
    $report.steps += "Switched to scene '$StartScene'"
}

# 1. Baseline gameplay capture
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-00-gameplay.png"))
$report.cursorStates["gameplay"] = [Win11UiInput]::IsOsCursorShowing()

# 2. Escape / Game Menu (verify hammered-brass crest + custom cursor + Settings + Accessibility & Skin)
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 420
[Win11UiInput]::SmoothMove($CX, $CY, $CX + 90, $CY - 40, 8, 12)
Start-Sleep -Milliseconds 140
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-01-game-menu.png"))
$report.cursorStates["gameMenu"] = [Win11UiInput]::IsOsCursorShowing()
$report.steps += "Opened Game Menu via real Esc"

# Navigate to Settings: Resume(0) -> Save(1) -> Load(2) -> Settings(3)
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_ENTER, 50)
Start-Sleep -Milliseconds 380
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02-settings.png"))

# Cycle Settings tabs with ']' to Accessibility & Skin (Gameplay -> Graphics -> Audio -> Accessibility)
[Win11UiInput]::TapKey($VK_OEM_6, 40)
Start-Sleep -Milliseconds 150
[Win11UiInput]::TapKey($VK_OEM_6, 40)
Start-Sleep -Milliseconds 150
[Win11UiInput]::TapKey($VK_OEM_6, 40)
Start-Sleep -Milliseconds 300
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02b-settings-access.png"))
$report.steps += "Opened Settings via ArrowDown+Enter and cycled tabs to Accessibility & Skin"

# Esc twice: Settings -> Main -> Gameplay
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 220
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 280

# 3. Character Sheet (Y)
[Win11UiInput]::TapKey($VK_Y)
Start-Sleep -Milliseconds 380
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-03-character.png"))
$report.cursorStates["character"] = [Win11UiInput]::IsOsCursorShowing()
$report.steps += "Opened Character Sheet via Y"
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 280

# 4. Quest Journal (F3)
[Win11UiInput]::TapKey($VK_F3)
Start-Sleep -Milliseconds 380
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-04-journal.png"))
$report.steps += "Opened Quest Journal via F3"
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 280

# 5. Radial Menu (hold Q, sweep 360 degrees across wedges, return to center deadzone, release)
[Win11UiInput]::SetCursorPos($CX, $CY)
[Win11UiInput]::KeyDown($VK_Q)
Start-Sleep -Milliseconds 420
$rad = [int]([Math]::Min($W, $H) * 0.22)
for ($deg = 0; $deg -lt 360; $deg += 45) {
    $a = $deg * [Math]::PI / 180.0
    $tx = $CX + [int]($rad * [Math]::Sin($a))
    $ty = $CY - [int]($rad * [Math]::Cos($a))
    [Win11UiInput]::SmoothMove($CX, $CY, $tx, $ty, 5, 12)
    Start-Sleep -Milliseconds 70
    if ($deg -eq 45) {
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05-radial.png"))
        $report.cursorStates["radial"] = [Win11UiInput]::IsOsCursorShowing()
    }
}
[Win11UiInput]::SmoothMove($CX + $rad, $CY, $CX, $CY, 6, 12)
Start-Sleep -Milliseconds 80
[Win11UiInput]::KeyUp($VK_Q)
Start-Sleep -Milliseconds 260
$report.steps += "Held Q Radial, swept 360 degrees (8 wedges), cancelled in deadzone on release"

# Rapid Radial hold/release stress (10x)
for ($k = 0; $k -lt 10; $k++) {
    [Win11UiInput]::KeyDown($VK_Q)
    Start-Sleep -Milliseconds 60
    [Win11UiInput]::KeyUp($VK_Q)
    Start-Sleep -Milliseconds 60
}
$report.steps += "Rapid Radial open/close stress 10x"

# 6. Walk to the street barrel, open it, and search it so real Pack <-> Barrel transfer opens with 20 apples!
if ($StartScene -eq "street") {
    Run-ConsoleLine "go barrel" 400
    Start-Sleep -Milliseconds 3200
    Run-ConsoleLine "open barrel" 350
    Run-ConsoleLine "search barrel" 450
    $report.steps += "Walked to street barrel, opened and searched it (real 2-side transfer)"
} else {
    [Win11UiInput]::TapKey($VK_I)
    Start-Sleep -Milliseconds 420
}
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-06-inventory.png"))
$report.cursorStates["inventory"] = [Win11UiInput]::IsOsCursorShowing()

$corners = New-Object System.Collections.ArrayList
[void]$corners.Add(@(($rect.Left + 8), ($rect.Top + 8)))
[void]$corners.Add(@(($rect.Right - 8), ($rect.Top + 8)))
[void]$corners.Add(@(($rect.Left + 8), ($rect.Bottom - 8)))
[void]$corners.Add(@(($rect.Right - 8), ($rect.Bottom - 8)))
[void]$corners.Add(@(($rect.Left - 24), $CY))
[void]$corners.Add(@(($rect.Right + 24), $CY))
[void]$corners.Add(@($CX, ($rect.Top + 20)))
[void]$corners.Add(@($CX, ($rect.Bottom - 12)))

# Barrel apples start in the upper-left slot of the right-hand container panel (or left/center panel)
$srcX = $CX + [int]($W * 0.04)
$srcY = $CY - [int]($H * 0.14)

for ($i = 0; $i -lt $DragIterations; $i++) {
    $sx = $srcX + (($i % 2) * 84)
    $sy = $srcY
    $mode = $i % 5

    [Win11UiInput]::SetCursorPos($sx, $sy)
    Start-Sleep -Milliseconds 20
    [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTDOWN)
    Start-Sleep -Milliseconds 35

    $dest = $corners[$i % $corners.Count]
    [Win11UiInput]::SmoothMove($sx, $sy, [int]$dest[0], [int]$dest[1], 7, 10)
    if ($i -eq 1) {
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-07-dnd-mid-drag.png"))
    }

    if ($mode -eq 0) {
        # Right-click mid-drag (always cancels safely without toggling Fly or closing Pack)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTDOWN)
        Start-Sleep -Milliseconds 25
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTUP)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } elseif ($mode -eq 1) {
        # Q hotkey mid-drag
        [Win11UiInput]::TapKey($VK_Q, 30)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } else {
        # Release in corner / screen edge / outside window
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    }
    Start-Sleep -Milliseconds 45
}

[Win11UiInput]::SmoothMove($CX + 180, $CY, $CX, $CY, 5, 10)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-08-inventory-after-torture.png"))
$report.steps += "Executed $DragIterations real-OS drag-and-drop torture iterations over corners/edges/off-window/right-click/Q"

# Close Pack cleanly via Esc
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 300
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-09-post-close.png"))
$report.finished = (Get-Date).ToString("o")

$reportPath = Join-Path $OutDir "win11-torture-report.json"
$report | ConvertTo-Json -Depth 6 | Set-Content -Path $reportPath -Encoding ASCII
Write-Host "Torture run complete. Report: $reportPath"
