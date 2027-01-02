param(
    [string]$OutDir = "C:\Users\agent\crew\ui-torture",
    [string]$DebugUrl = "http://127.0.0.1:48315",
    [int]$DragIterations = 56,
    [string]$WindowTitle = "Crossroads",
    [string]$StartScene = "street",
    [bool]$TestQuit = $true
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
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT ptScreenPos; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)] public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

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
        RECT c; GetClientRect(hWnd, out c);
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
            SetCursorPos((int)Math.Round(x0 + (x1 - x0) * t), (int)Math.Round(y0 + (y1 - y0) * t));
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
        Thread.Sleep(110);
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
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, h));
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
"@

$execUrl = if ($DebugUrl) { "$($DebugUrl.TrimEnd('/'))/__rusty/product/runtime/debug/execute" } else { "" }
function Debug-Exec($cmd) {
    if (-not $execUrl) { return $null }
    try {
        return (Invoke-WebRequest -Method Post -Uri $execUrl -ContentType "text/plain; charset=utf-8" -Body $cmd -UseBasicParsing).Content
    } catch {
        return "ERR: $($_.Exception.Message)"
    }
}
function Ui-Json($expr) {
    if (-not $execUrl) { return $null }
    $raw = Debug-Exec ("engine.ui.eval " + ($expr -replace "`r?`n", " "))
    try {
        $outer = $raw | ConvertFrom-Json
        return ($outer.value | ConvertFrom-Json)
    } catch {
        return $null
    }
}
function Count-ApplesFromObserve() {
    if (-not $execUrl) { return -1 }
    $raw = Debug-Exec "playtest.observe"
    if (-not $raw -or $raw.StartsWith("ERR:")) { return -1 }
    try {
        $obs = $raw | ConvertFrom-Json
        $sum = 0
        $packStr = [string]$obs.facts.pack
        foreach ($m in [regex]::Matches($packStr, 'apple,(\d+)')) { $sum += [int]$m.Groups[1].Value }
        foreach ($ch in $obs.facts.things.Changed) {
            if ($ch.Id -eq "barrel") {
                $holdsStr = [string]$ch.Parts.holds
                foreach ($m in [regex]::Matches($holdsStr, 'apple,(\d+)')) { $sum += [int]$m.Groups[1].Value }
            }
        }
        return $sum
    } catch {
        return -1
    }
}
function Run-ConsoleLine($line, $waitMs = 350) {
    [Win11UiInput]::TapKey(0xBF, 40) # '/'
    Start-Sleep -Milliseconds 180
    [Win11UiInput]::TypeText($line)
    [Win11UiInput]::TapKey(0x0D, 45)
    Start-Sleep -Milliseconds $waitMs
    [Win11UiInput]::TapKey(0x1B, 40)
    Start-Sleep -Milliseconds 250
}

$hwnd = [Win11UiInput]::FindWindowByTitle($WindowTitle)
if ($hwnd -eq [IntPtr]::Zero) { throw "Could not find visible window matching '$WindowTitle'" }
[Win11UiInput]::ShowWindow($hwnd, 3) | Out-Null
[Win11UiInput]::SetForegroundWindow($hwnd) | Out-Null
Start-Sleep -Milliseconds 450

$rect = [Win11UiInput]::GetClientScreenRect($hwnd)
$W = $rect.Right - $rect.Left
$H = $rect.Bottom - $rect.Top
$CX = $rect.Left + [int]($W / 2)
$CY = $rect.Top + [int]($H / 2)

$VK_ESC = 0x1B; $VK_ENTER = 0x0D; $VK_DOWN = 0x28; $VK_RIGHT = 0x27; $VK_OEM_6 = 0xDD
$VK_Q = 0x51; $VK_E = 0x45; $VK_I = 0x49; $VK_Y = 0x59; $VK_B = 0x42; $VK_F3 = 0x72
$VK_W = 0x57; $VK_LSHIFT = 0xA0

$report = [ordered]@{
    window = "${W}x${H}"
    started = (Get-Date).ToString("o")
    scene = $StartScene
    dragIterations = $DragIterations
    cursorStates = [ordered]@{}
    checks = [ordered]@{}
    steps = @()
}

# Switch to playable scene cleanly via live-debug if available, otherwise console.
if ($execUrl -and $StartScene) {
    [void](Debug-Exec "words.do `"start $StartScene`"")
    Start-Sleep -Milliseconds 1100
}
for ($i = 0; $i -lt 3; $i++) {
    $st = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var p=document.querySelector(".worlds-pack");return JSON.stringify({pl:!!document.pointerLockElement,m:m&&!m.hidden,p:p&&!p.hidden});})()'
    if ($st -and $st.pl) { break }
    if ($st -and ($st.m -or $st.p)) { [Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 250 }
    else { [Win11UiInput]::ClickAt($CX, $CY, $false); Start-Sleep -Milliseconds 250 }
}

# 1. Baseline gameplay capture + Vitals HUD verification
$vitalsBefore = Ui-Json '(function(){var v=document.querySelector(".worlds-vitals");var img=v?v.querySelector(".worlds-vitals__portrait-img"):null;var st=v?v.querySelector("[data-gauge-id=\"stamina\"] .worlds-vitals__track"):null;var hp=v?v.querySelector("[data-gauge-id=\"health\"] .worlds-vitals__track"):null;return JSON.stringify({visible:!!(v&&!v.hidden),portraitW:img?img.naturalWidth:0,gauges:v?v.querySelectorAll(".worlds-vitals__gauge").length:0,hp:hp?Number(hp.getAttribute("aria-valuenow")):-1,stamina:st?Number(st.getAttribute("aria-valuenow")):-1});})()'
$report.checks["vitalsHudVisible"] = ($null -ne $vitalsBefore -and $vitalsBefore.visible)
$report.checks["vitalsPortraitLoaded"] = ($null -ne $vitalsBefore -and $vitalsBefore.portraitW -gt 0)
$report.checks["vitalsGaugesPresent"] = ($null -ne $vitalsBefore -and $vitalsBefore.gauges -ge 2)
$report.checks["staminaBefore"] = if ($vitalsBefore) { $vitalsBefore.stamina } else { -1 }
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-00-gameplay.png"))
$report.cursorStates["gameplay"] = [Win11UiInput]::IsOsCursorShowing()
$report.steps += "Baseline gameplay & Vitals HUD captured"

# 1b. Hold Shift + W to sprint & verify live stamina drain on Vitals HUD
[Win11UiInput]::KeyDown($VK_LSHIFT)
Start-Sleep -Milliseconds 40
[Win11UiInput]::KeyDown($VK_W)
Start-Sleep -Milliseconds 1350
$vitalsSprint = Ui-Json '(function(){var v=document.querySelector(".worlds-vitals");var row=v?v.querySelector("[data-gauge-id=\"stamina\"]"):null;var st=row?row.querySelector(".worlds-vitals__track"):null;var chips=v?[].slice.call(v.querySelectorAll(".worlds-vitals__effect-label")).map(function(e){return e.textContent.trim();}):[];return JSON.stringify({stamina:st?Number(st.getAttribute("aria-valuenow")):-1,draining:row?row.classList.contains("is-draining"):false,chips:chips});})()'
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-00a-sprint.png"))
[Win11UiInput]::KeyUp($VK_W)
[Win11UiInput]::KeyUp($VK_LSHIFT)
Start-Sleep -Milliseconds 1600
$vitalsAfterSprint = Ui-Json '(function(){var v=document.querySelector(".worlds-vitals");var st=v?v.querySelector("[data-gauge-id=\"stamina\"] .worlds-vitals__track"):null;return JSON.stringify({stamina:st?Number(st.getAttribute("aria-valuenow")):-1});})()'
$report.checks["staminaMidSprint"] = if ($vitalsSprint) { $vitalsSprint.stamina } else { -1 }
$report.checks["staminaDrainedOnSprint"] = ($null -ne $vitalsBefore -and $null -ne $vitalsSprint -and $vitalsSprint.stamina -lt ($vitalsBefore.stamina - 5))
$report.checks["staminaDrainingFlag"] = ($null -ne $vitalsSprint -and $vitalsSprint.draining)
$report.checks["staminaAfterRecovery"] = if ($vitalsAfterSprint) { $vitalsAfterSprint.stamina } else { -1 }
$report.checks["staminaRecoveredAfterSprint"] = ($null -ne $vitalsSprint -and $null -ne $vitalsAfterSprint -and $vitalsAfterSprint.stamina -gt $vitalsSprint.stamina)
$report.steps += "Sprint + live stamina drain & recovery verified"

# 2. Escape / Game Menu (crest + sparkling cursor + initial focus on Resume)
[Win11UiInput]::TapKey($VK_ESC)
Start-Sleep -Milliseconds 450
[Win11UiInput]::SmoothMove($CX, $CY, $CX + 90, $CY - 40, 8, 12)
Start-Sleep -Milliseconds 140
$gm = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var cr=document.querySelector(".worlds-game-menu__crest");var ae=document.activeElement;return JSON.stringify({open:m&&!m.hidden,crestW:cr?cr.naturalWidth:0,focus:ae?ae.textContent.trim():""});})()'
$report.checks["gameMenuOpen"] = ($null -ne $gm -and $gm.open)
$report.checks["gameMenuCrestLoaded"] = ($null -ne $gm -and $gm.crestW -gt 0)
$report.checks["gameMenuFocusResume"] = ($null -ne $gm -and $gm.focus -like "Resume*")
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-01-game-menu.png"))
$report.cursorStates["gameMenu"] = [Win11UiInput]::IsOsCursorShowing()

# ArrowDown x3 + Enter -> Settings
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_DOWN, 40)
[Win11UiInput]::TapKey($VK_ENTER, 50)
Start-Sleep -Milliseconds 420
$setChk = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var tr=m?m.querySelector(".worlds-game-menu__tabs"):null;var tabs=tr?[].slice.call(tr.querySelectorAll("button")).map(function(b){return b.textContent.trim();}):[];var tips=m?m.querySelectorAll(".worlds-game-menu__setting-row[data-tooltip]").length:0;var customSliders=m?m.querySelectorAll(".worlds-slider").length:0;var nativeRanges=m?[].slice.call(m.querySelectorAll("input")).filter(function(i){return i.type==="range";}).length:-1;return JSON.stringify({tabsOpen:!!(tr&&!tr.hidden),tabs:tabs,inlineTooltips:tips,customSliders:customSliders,nativeRanges:nativeRanges});})()'
$report.checks["settingsArrowEnter"] = ($null -ne $setChk -and $setChk.tabsOpen)
$report.checks["settingsTabNames"] = if ($setChk) { ($setChk.tabs -join ", ") } else { "" }
$report.checks["settingsNoDupTooltips"] = ($null -ne $setChk -and $setChk.inlineTooltips -eq 0)
$report.checks["settingsNoNativeBlueRanges"] = ($null -ne $setChk -and $setChk.nativeRanges -eq 0)

function Select-SettingsTab($matchText) {
    [void](Debug-Exec ("engine.ui.eval (function(){var btns=[].slice.call(document.querySelectorAll('.worlds-game-menu__tabs button'));var b=btns.find(function(x){return x.textContent.toLowerCase().indexOf('" + $matchText.ToLower() + "')>=0;});if(b)b.click();return b?b.textContent.trim():'';})()"))
    Start-Sleep -Milliseconds 300
}

# Graphics tab (real Rusty Engine presets + display/render sliders & toggles)
Select-SettingsTab "graphics"
$gfxChk = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var nr=m?[].slice.call(m.querySelectorAll("input")).filter(function(i){return i.type==="range";}).length:-1;return JSON.stringify({presets:m?m.querySelectorAll(".worlds-presets__btn").length:0,toggles:m?m.querySelectorAll(".worlds-toggle").length:0,customSliders:m?m.querySelectorAll(".worlds-slider").length:0,nativeRanges:nr});})()'
$report.checks["engineGraphicsPresetsRendered"] = ($null -ne $gfxChk -and $gfxChk.presets -ge 3)
$report.checks["engineGraphicsTogglesRendered"] = ($null -ne $gfxChk -and $gfxChk.toggles -ge 1)
$report.checks["settingsCustomSlidersRendered"] = ($null -ne $gfxChk -and $gfxChk.customSliders -gt 0 -and $gfxChk.nativeRanges -eq 0)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02-settings-graphics.png"))

# Audio tab (real Rusty Engine audio controls)
Select-SettingsTab "audio"
$audChk = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var nr=m?[].slice.call(m.querySelectorAll("input")).filter(function(i){return i.type==="range";}).length:-1;return JSON.stringify({rows:m?m.querySelectorAll(".worlds-game-menu__setting-row").length:0,sliders:m?m.querySelectorAll(".worlds-slider").length:0,nativeRanges:nr});})()'
$report.checks["engineAudioRendered"] = ($null -ne $audChk -and $audChk.rows -ge 1 -and $audChk.nativeRanges -eq 0)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02a-settings-audio.png"))

# Controls tab (real Rusty Engine keybinds + Esc cancels listening without closing Settings)
Select-SettingsTab "controls"
$ctlChk = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");return JSON.stringify({keybinds:m?m.querySelectorAll(".worlds-keybind__slot").length:0});})()'
$report.checks["engineControlsKeybindsRendered"] = ($null -ne $ctlChk -and $ctlChk.keybinds -ge 4)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02b-settings-controls.png"))
[void](Debug-Exec 'engine.ui.eval (function(){var slot=document.querySelector(".worlds-game-menu .worlds-keybind__slot:not(.is-disabled)");if(slot)slot.click();return !!slot;})()')
Start-Sleep -Milliseconds 180
$kbListen = Ui-Json '(function(){var l=document.querySelector(".worlds-game-menu .worlds-keybind__slot.is-listening");return JSON.stringify({listening:!!l});})()'
[Win11UiInput]::TapKey($VK_ESC, 40)
Start-Sleep -Milliseconds 220
$kbAfterEsc = Ui-Json '(function(){var m=document.querySelector(".worlds-game-menu");var tr=m?m.querySelector(".worlds-game-menu__tabs"):null;var l=m?m.querySelector(".worlds-keybind__slot.is-listening"):null;return JSON.stringify({tabsStillOpen:!!(tr&&!tr.hidden),stillListening:!!l});})()'
$report.checks["keybindEscCancelsCleanly"] = ($null -ne $kbListen -and $kbListen.listening -and $null -ne $kbAfterEsc -and $kbAfterEsc.tabsStillOpen -and -not $kbAfterEsc.stillListening)

# Accessibility & Skin tab
Select-SettingsTab "accessibility"
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02c-settings-access.png"))

# Live-swap skin to Dark Stone (Dagger preset) and capture, then restore Tavern Brass
[void](Debug-Exec 'engine.ui.eval (function(){var rows=[].slice.call(document.querySelectorAll(".worlds-game-menu__setting-row"));var r=rows.find(function(x){return x.textContent.indexOf("UI Theme Skin")>=0;});var btns=r?r.querySelectorAll("button"):[];if(btns.length>=2)btns[1].click();return "ok";})()')
Start-Sleep -Milliseconds 350
$skinNext = Ui-Json '(function(){var list=document.querySelector(".worlds-game-menu__settings-list");return JSON.stringify({text:list?list.textContent:""});})()'
$report.checks["skinSwappedStone"] = ($null -ne $skinNext -and $skinNext.text -match "Dark Stone")
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-02d-skin-stone.png"))
[void](Debug-Exec 'engine.ui.eval (function(){var rows=[].slice.call(document.querySelectorAll(".worlds-game-menu__setting-row"));var r=rows.find(function(x){return x.textContent.indexOf("UI Theme Skin")>=0;});var btns=r?r.querySelectorAll("button"):[];if(btns.length>=1)btns[0].click();return "ok";})()')
Start-Sleep -Milliseconds 250

# Exit Settings -> Main -> Gameplay
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 240
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 320

# 3. Character Sheet (Y)
[Win11UiInput]::TapKey($VK_Y); Start-Sleep -Milliseconds 400
$charChk = Ui-Json '(function(){var img=document.querySelector(".worlds-character__portrait-img");return JSON.stringify({portraitW:img?img.naturalWidth:0,portraitH:img?img.naturalHeight:0});})()'
$report.checks["characterPortraitLoaded"] = ($null -ne $charChk -and $charChk.portraitW -gt 0)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-03-character.png"))
$report.cursorStates["character"] = [Win11UiInput]::IsOsCursorShowing()
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 300

# 4. Quest Journal (F3)
[Win11UiInput]::TapKey($VK_F3); Start-Sleep -Milliseconds 400
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-04-journal.png"))
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 300

# 5a. Deadzone hold/release test (no mouse movement -> stays open on release)
[Win11UiInput]::SetCursorPos($CX, $CY)
[Win11UiInput]::KeyDown($VK_Q); Start-Sleep -Milliseconds 420
[Win11UiInput]::KeyUp($VK_Q); Start-Sleep -Milliseconds 260
$rqDead = Ui-Json '(function(){var c=document.querySelector(".worlds-commands");return JSON.stringify({open:c&&!c.hidden});})()'
$report.checks["radialQDeadzoneStaysOpen"] = ($null -ne $rqDead -and $rqDead.open)
if ($rqDead -and $rqDead.open) { [Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 260 }

# 5b. Radial Menu (hold Q across ControlRevisionChange + PointerLockLoss, sweep 360 degrees, capture NE & SW)
[Win11UiInput]::SetCursorPos($CX, $CY)
[Win11UiInput]::KeyDown($VK_Q)
Start-Sleep -Milliseconds 460
$rad = [int]([Math]::Min($W, $H) * 0.22)
$radOpenNe = $false
for ($deg = 0; $deg -lt 360; $deg += 45) {
    $a = $deg * [Math]::PI / 180.0
    $tx = $CX + [int]($rad * [Math]::Sin($a))
    $ty = $CY - [int]($rad * [Math]::Cos($a))
    [Win11UiInput]::SmoothMove($CX, $CY, $tx, $ty, 5, 12)
    Start-Sleep -Milliseconds 95
    if ($deg -eq 45) {
        $rq = Ui-Json '(function(){var c=document.querySelector(".worlds-commands");return JSON.stringify({open:c&&!c.hidden,title:c&&c.querySelector(".title").textContent,pl:!!document.pointerLockElement});})()'
        $radOpenNe = ($null -ne $rq -and $rq.open -and $rq.title -eq "Commands")
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05-radial.png"))
        $report.cursorStates["radial"] = [Win11UiInput]::IsOsCursorShowing()
    }
    if ($deg -eq 225) {
        [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05a-radial-sw.png"))
    }
}
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 120
[Win11UiInput]::KeyUp($VK_Q); Start-Sleep -Milliseconds 240
$report.checks["radialQStayedOpenDuringHold"] = $radOpenNe
# 10x rapid Q stress (open + Esc close)
for ($k = 0; $k -lt 10; $k++) {
    [Win11UiInput]::KeyDown($VK_Q); Start-Sleep -Milliseconds 85; [Win11UiInput]::KeyUp($VK_Q); Start-Sleep -Milliseconds 85
    [Win11UiInput]::TapKey($VK_ESC, 35)
}
$rqStress = Ui-Json '(function(){var c=document.querySelector(".worlds-commands");return JSON.stringify({closed:c&&c.hidden,pl:!!document.pointerLockElement});})()'
$report.checks["radialQ10xClean"] = ($null -ne $rqStress -and $rqStress.closed)

# 6. Walk to barrel, open it, test REAL Hold-E Barrel Radial, then search barrel for real 2-side DnD!
if ($StartScene -eq "street") {
    [void](Debug-Exec 'words.do "go barrel"')
    Start-Sleep -Milliseconds 3400
    [void](Debug-Exec 'words.do "open barrel"')
    Start-Sleep -Milliseconds 400
    # Look directly at the barrel after opening it so E targets the barrel cleanly!
    [void](Debug-Exec 'words.do "search barrel"')
    Start-Sleep -Milliseconds 350
    [Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 300
    [Win11UiInput]::KeyDown($VK_E)
    Start-Sleep -Milliseconds 700
    $re = Ui-Json '(function(){var c=document.querySelector(".worlds-commands");return JSON.stringify({open:c&&!c.hidden,title:c&&c.querySelector(".title").textContent});})()'
    $report.checks["barrelHoldERadialOpen"] = ($null -ne $re -and $re.open -and $re.title -eq "Barrel")
    [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05b-radial-barrel.png"))
    [Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 120
    [Win11UiInput]::KeyUp($VK_E); Start-Sleep -Milliseconds 200

    [void](Debug-Exec 'words.do "search barrel"')
    Start-Sleep -Milliseconds 450
} else {
    [Win11UiInput]::TapKey($VK_I); Start-Sleep -Milliseconds 420
}
$packAudit = Ui-Json '(function(){var sides=[].slice.call(document.querySelectorAll(".worlds-pack .side:not(.gear)"));var ownSlots=sides[1]?sides[1].querySelectorAll(".place").length:(sides[0]?sides[0].querySelectorAll(".place").length:0);var visMarks=[].slice.call(document.querySelectorAll(".worlds-pack .place .mark")).filter(function(m){return !m.hidden && m.offsetWidth>0 && m.textContent.trim()!=="";}).length;var hSlots=[].slice.call(document.querySelectorAll(".worlds-hotbar .place")).map(function(e){var r=e.getBoundingClientRect();return {w:Math.round(r.width),h:Math.round(r.height)};});var uniformHotbar=hSlots.length>0 && hSlots.every(function(s){return Math.abs(s.w-hSlots[0].w)<=1 && Math.abs(s.h-hSlots[0].h)<=1 && Math.abs(s.w-s.h)<=1;});return JSON.stringify({ownSlots:ownSlots,visMarks:visMarks,hotbarSlots:hSlots.length,uniformHotbar:uniformHotbar});})()'
$report.checks["inventory48Slots"] = ($null -ne $packAudit -and $packAudit.ownSlots -ge 48)
$report.checks["inventoryUnnumbered"] = ($null -ne $packAudit -and $packAudit.visMarks -eq 0)
$report.checks["hotbarUniformSquares"] = ($null -ne $packAudit -and $packAudit.uniformHotbar)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-06-inventory.png"))
$report.cursorStates["inventory"] = [Win11UiInput]::IsOsCursorShowing()

# Hotbar filling mode capture
[Win11UiInput]::TapKey($VK_B); Start-Sleep -Milliseconds 300
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-05c-hotbar-fill.png"))
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 250

# Reopen search barrel if B closed it
if ($StartScene -eq "street") {
    $ps2 = Ui-Json '(function(){var p=document.querySelector(".worlds-pack");return JSON.stringify({open:p&&!p.hidden});})()'
    if (-not ($ps2 -and $ps2.open)) {
        [void](Debug-Exec 'words.do "search barrel"')
        Start-Sleep -Milliseconds 400
    }
}

$applesBefore = Count-ApplesFromObserve
$slotRects = Ui-Json '(function(){var sides=[].slice.call(document.querySelectorAll(".worlds-pack .side"));var left=sides[0]?sides[0].querySelector(".place:not(.empty)"):null;var right=sides[1]?sides[1].querySelectorAll(".place.empty")[1]:null;var lr=left?left.getBoundingClientRect():null;var rr=right?right.getBoundingClientRect():null;return JSON.stringify({l:lr,r:rr});})()'
$sx0 = if ($slotRects -and $slotRects.l) { $rect.Left + [int]($slotRects.l.left + $slotRects.l.width / 2) } else { $CX - [int]($W * 0.18) }
$sy0 = if ($slotRects -and $slotRects.l) { $rect.Top + [int]($slotRects.l.top + $slotRects.l.height / 2) } else { $CY - [int]($H * 0.12) }
$txValid = if ($slotRects -and $slotRects.r) { $rect.Left + [int]($slotRects.r.left + $slotRects.r.width / 2) } else { $CX + [int]($W * 0.12) }
$tyValid = if ($slotRects -and $slotRects.r) { $rect.Top + [int]($slotRects.r.top + $slotRects.r.height / 2) } else { $CY - [int]($H * 0.12) }

# Capture invalid crimson cursor mid-drag
[Win11UiInput]::SetCursorPos($sx0, $sy0); Start-Sleep -Milliseconds 30
[Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTDOWN); Start-Sleep -Milliseconds 40
[Win11UiInput]::SmoothMove($sx0, $sy0, $rect.Left + 80, $rect.Top + 80, 8, 12)
Start-Sleep -Milliseconds 120
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-07-dnd-invalid.png"))
$report.cursorStates["dndInvalid"] = [Win11UiInput]::IsOsCursorShowing()

# Move to valid emerald+gold target slot and capture brass fist cursor
[Win11UiInput]::SmoothMove($rect.Left + 80, $rect.Top + 80, $txValid, $tyValid, 8, 12)
Start-Sleep -Milliseconds 120
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-07b-dnd-valid.png"))
$report.cursorStates["dndValid"] = [Win11UiInput]::IsOsCursorShowing()

# Esc mid-drag cancels cleanly without closing Pack
[Win11UiInput]::TapKey($VK_ESC, 35)
[Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
Start-Sleep -Milliseconds 180
$escDragChk = Ui-Json '(function(){var p=document.querySelector(".worlds-pack");var g=p?p.querySelector(".in-hand"):null;return JSON.stringify({packOpen:p&&!p.hidden,ghostHidden:g?g.hidden:true});})()'
$report.checks["escMidDragKeepsPackOpen"] = ($null -ne $escDragChk -and $escDragChk.packOpen -and $escDragChk.ghostHidden)

# 56x real-OS DnD torture across corners, edges, outside window, right-click, Q, Esc (re-opens nothing, never loses items)
$corners = New-Object System.Collections.ArrayList
[void]$corners.Add(@(($rect.Left + 8), ($rect.Top + 8)))
[void]$corners.Add(@(($rect.Right - 8), ($rect.Top + 8)))
[void]$corners.Add(@(($rect.Left + 8), ($rect.Bottom - 8)))
[void]$corners.Add(@(($rect.Right - 8), ($rect.Bottom - 8)))
[void]$corners.Add(@(($rect.Left - 24), $CY))
[void]$corners.Add(@(($rect.Right + 24), $CY))
[void]$corners.Add(@($CX, ($rect.Top + 20)))
[void]$corners.Add(@($CX, ($rect.Bottom - 12)))

for ($i = 0; $i -lt $DragIterations; $i++) {
    $sx = $sx0 + (($i % 2) * 59)
    $sy = $sy0
    $mode = $i % 5
    [Win11UiInput]::SetCursorPos($sx, $sy); Start-Sleep -Milliseconds 18
    [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTDOWN); Start-Sleep -Milliseconds 30
    $dest = $corners[$i % $corners.Count]
    [Win11UiInput]::SmoothMove($sx, $sy, [int]$dest[0], [int]$dest[1], 6, 8)
    if ($mode -eq 0) {
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTDOWN); Start-Sleep -Milliseconds 20
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_RIGHTUP)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } elseif ($mode -eq 1) {
        [Win11UiInput]::TapKey($VK_Q, 28)
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    } else {
        [Win11UiInput]::SendMouseFlag([Win11UiInput]::MOUSEEVENTF_LEFTUP)
    }
    Start-Sleep -Milliseconds 35
}
Start-Sleep -Milliseconds 250
$applesAfter = Count-ApplesFromObserve
$postDrag = Ui-Json '(function(){var p=document.querySelector(".worlds-pack");var g=p?p.querySelector(".in-hand"):null;return JSON.stringify({packOpen:p&&!p.hidden,ghostHidden:g?g.hidden:true});})()'
$report.checks["applesBefore"] = $applesBefore
$report.checks["applesAfter"] = $applesAfter
$report.checks["itemsConserved"] = ($applesBefore -ge 0 -and $applesBefore -eq $applesAfter)
$report.checks["noStuckGhostAfterTorture"] = ($null -ne $postDrag -and $postDrag.ghostHidden)
[Win11UiInput]::SmoothMove($CX + 180, $CY, $sx0, $sy0, 5, 10)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-08-inventory-after-torture.png"))
$report.cursorStates["postTorture"] = [Win11UiInput]::IsOsCursorShowing()

# Close Pack cleanly via Esc
[Win11UiInput]::TapKey($VK_ESC); Start-Sleep -Milliseconds 350
$finalState = Ui-Json '(function(){var q=function(s){var e=document.querySelector(s);return e?!e.hidden:false};return JSON.stringify({pack:q(".worlds-pack"),cmd:q(".worlds-commands"),menu:q(".worlds-game-menu"),char:q(".worlds-character"),jour:q(".worlds-journal"),pl:!!document.pointerLockElement});})()'
$report.checks["cleanPostClose"] = ($null -ne $finalState -and -not $finalState.pack -and -not $finalState.cmd -and -not $finalState.menu -and -not $finalState.char -and -not $finalState.jour)
[Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-09-post-close.png"))

# 7. Working Quit Game verification: open Escape menu -> Quit Game -> Confirm -> verify process exits cleanly!
if ($TestQuit) {
    [Win11UiInput]::TapKey($VK_ESC)
    Start-Sleep -Milliseconds 400
    [void](Debug-Exec 'engine.ui.eval (function(){var btns=[].slice.call(document.querySelectorAll(".worlds-game-menu button"));var b=btns.find(function(x){return x.textContent.trim().toLowerCase().indexOf("quit")>=0;});if(b)b.click();return b?b.textContent.trim():"";})()')
    Start-Sleep -Milliseconds 300
    [Win11UiInput]::CaptureRect($rect, (Join-Path $OutDir "win11-10-quit-confirm.png"))
    [void](Debug-Exec 'engine.ui.eval (function(){var btns=document.querySelectorAll(".worlds-game-menu__confirm-acts button");if(btns.length>=2){btns[1].click();return btns[1].textContent.trim();}return "";})()')
    $exited = $false
    for ($w = 0; $w -lt 40; $w++) {
        Start-Sleep -Milliseconds 250
        if ([Win11UiInput]::FindWindowByTitle($WindowTitle) -eq [IntPtr]::Zero) {
            $exited = $true
            break
        }
    }
    $report.checks["quitCleanExit"] = $exited
    $report.steps += ("Quit Game verification: exited=" + $exited)
}

$report.finished = (Get-Date).ToString("o")

$reportPath = Join-Path $OutDir "win11-torture-report.json"
$report | ConvertTo-Json -Depth 6 | Set-Content -Path $reportPath -Encoding ASCII
Write-Host (Get-Content $reportPath -Raw)
