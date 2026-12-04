# Phase 7 acceptance helpers for driving the real WinUI 3 desktop app.
# Dot-source this file, then call the functions. Requires an interactive desktop.
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class LcNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr ctx);
    public const uint LEFTDOWN = 0x0002;
    public const uint LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
}
"@

# The app is per-monitor DPI aware (physical pixels), but a fresh PowerShell
# process is DPI-unaware and clamps SetCursorPos to the virtualized screen.
# Switch this thread to per-monitor v2 so UIA rects and mouse coordinates share
# the same physical pixel space.
[void][LcNative]::SetThreadDpiAwarenessContext([IntPtr](-4))

$script:AppExe = 'C:\Users\matte\Videos\LECTUREcompanion\windows\src\LectureCompanion.App\bin\Debug\net10.0-windows10.0.26100.0\win-x64\LectureCompanion.App.exe'
$script:ShotDir = 'C:\Users\matte\Videos\LECTUREcompanion\reports\phase7\acceptance'

function Start-LcApp {
    $existing = Get-Process LectureCompanion.App -ErrorAction SilentlyContinue
    if ($existing) { return $existing | Select-Object -First 1 }
    Start-Process -FilePath $script:AppExe | Out-Null
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Milliseconds 500
        $p = Get-Process LectureCompanion.App -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($p -and $p.MainWindowHandle -ne 0) { return $p }
    }
    throw 'LectureCompanion.App did not open a window.'
}

function Get-LcApp {
    $p = Get-Process LectureCompanion.App -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $p) { throw 'LectureCompanion.App is not running.' }
    return $p
}

function Get-LcRoot {
    $p = Get-LcApp
    return [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
}

function Bring-LcToFront {
    $p = Get-LcApp
    [void][LcNative]::ShowWindow($p.MainWindowHandle, 3)   # SW_MAXIMIZE
    # Force it above other windows; SetForegroundWindow alone is often refused.
    $swp = 0x0001 -bor 0x0002 -bor 0x0040                  # NOSIZE | NOMOVE | SHOWWINDOW
    [void][LcNative]::SetWindowPos($p.MainWindowHandle, [IntPtr](-1), 0, 0, 0, 0, $swp)  # HWND_TOPMOST
    [void][LcNative]::SetForegroundWindow($p.MainWindowHandle)
    Start-Sleep -Milliseconds 700
}

function Find-LcElement {
    param($Root, [string]$Name, $ControlType = $null, [switch]$Exact)
    $conditions = New-Object System.Collections.Generic.List[System.Windows.Automation.Condition]
    if ($Name) {
        $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $Name)))
    }
    if ($ControlType) {
        $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $ControlType)))
    }
    if ($conditions.Count -eq 0) { throw 'Find-LcElement needs a name or control type.' }
    $cond = if ($conditions.Count -eq 1) { $conditions[0] }
            else { New-Object System.Windows.Automation.AndCondition($conditions.ToArray()) }
    return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Invoke-LcElement {
    param($Element)
    if (-not $Element) { throw 'Element not found.' }
    try {
        $pattern = $Element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $pattern.Invoke()
        return
    } catch {
        # Fall back to a real mouse click at the element center.
    }
    $r = $Element.Current.BoundingRectangle
    $x = [int]($r.Left + $r.Width / 2)
    $y = [int]($r.Top + $r.Height / 2)
    Invoke-LcMouseClick -X $x -Y $y
}

function Invoke-LcByName {
    param([string]$Name, $ControlType = $null, [int]$TimeoutSeconds = 10)
    $root = Get-LcRoot
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $el = Find-LcElement -Root $root -Name $Name -ControlType $ControlType
        if ($el) { Invoke-LcElement -Element $el; return $el }
        Start-Sleep -Milliseconds 250
        $root = Get-LcRoot
    } while ((Get-Date) -lt $deadline)
    throw "Element '$Name' was not found."
}

function Find-LcElementById {
    param($Root, [string]$AutomationId, $ControlType = $null)
    $conditions = New-Object System.Collections.Generic.List[System.Windows.Automation.Condition]
    $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $AutomationId)))
    if ($ControlType) {
        $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $ControlType)))
    }
    $cond = if ($conditions.Count -eq 1) { $conditions[0] }
            else { New-Object System.Windows.Automation.AndCondition($conditions.ToArray()) }
    return $Root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Set-LcValue {
    param([string]$Name, [string]$Value, [string]$AutomationId, [int]$TimeoutSeconds = 10)
    $root = Get-LcRoot
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $el = if ($AutomationId) { Find-LcElementById -Root $root -AutomationId $AutomationId }
              else { Find-LcElement -Root $root -Name $Name }
        if ($el) {
            $pattern = $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
            $pattern.SetValue($Value)
            return $el
        }
        Start-Sleep -Milliseconds 250
        $root = Get-LcRoot
    } while ((Get-Date) -lt $deadline)
    throw "Editable element '$Name$AutomationId' was not found."
}

function Invoke-LcById {
    param([string]$AutomationId, $ControlType = $null, [int]$TimeoutSeconds = 10)
    $root = Get-LcRoot
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $el = Find-LcElementById -Root $root -AutomationId $AutomationId -ControlType $ControlType
        if ($el) { Invoke-LcElement -Element $el; return $el }
        Start-Sleep -Milliseconds 250
        $root = Get-LcRoot
    } while ((Get-Date) -lt $deadline)
    throw "Element with AutomationId '$AutomationId' was not found."
}

function Select-LcListItem {
    param([string]$Name, [int]$TimeoutSeconds = 10)
    $root = Get-LcRoot
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        $el = Find-LcElement -Root $root -Name $Name
        if ($el) {
            try {
                $p = $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
                $p.Select()
                return $el
            } catch {
                Invoke-LcElement -Element $el
                return $el
            }
        }
        Start-Sleep -Milliseconds 250
        $root = Get-LcRoot
    } while ((Get-Date) -lt $deadline)
    throw "List item '$Name' was not found."
}

function Invoke-LcMouseClick {
    param([int]$X, [int]$Y)
    [void][LcNative]::SetCursorPos($X, $Y)
    Start-Sleep -Milliseconds 60
    [LcNative]::mouse_event([LcNative]::LEFTDOWN, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 40
    [LcNative]::mouse_event([LcNative]::LEFTUP, 0, 0, 0, [UIntPtr]::Zero)
}

function Start-LcMouseHold {
    param([int]$X, [int]$Y)
    [void][LcNative]::SetCursorPos($X, $Y)
    Start-Sleep -Milliseconds 60
    [LcNative]::mouse_event([LcNative]::LEFTDOWN, 0, 0, 0, [UIntPtr]::Zero)
}

function Stop-LcMouseHold {
    param([int]$X, [int]$Y)
    if ($PSBoundParameters.ContainsKey('X')) { [void][LcNative]::SetCursorPos($X, $Y) }
    [LcNative]::mouse_event([LcNative]::LEFTUP, 0, 0, 0, [UIntPtr]::Zero)
}

function Get-LcElementCenter {
    param($Element)
    $r = $Element.Current.BoundingRectangle
    return [pscustomobject]@{ X = [int]($r.Left + $r.Width / 2); Y = [int]($r.Top + $r.Height / 2) }
}

function Save-LcScreenshot {
    param([string]$Name, [switch]$NoFocus)
    if (-not $NoFocus) { Bring-LcToFront }
    $p = Get-LcApp
    $rect = New-Object LcNative+RECT
    [void][LcNative]::GetWindowRect($p.MainWindowHandle, [ref]$rect)
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bmp = New-Object System.Drawing.Bitmap($width, $height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bmp.Size)
    $g.Dispose()
    $path = Join-Path $script:ShotDir $Name
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return $path
}

function Save-LcUiTree {
    param([string]$Name)
    $root = Get-LcRoot
    $lines = New-Object System.Collections.Generic.List[string]
    function Walk($el, [int]$depth) {
        try {
            $c = $el.Current
            $rect = $c.BoundingRectangle
            $lines.Add(('{0}{1} | {2} | {3} | {4},{5},{6},{7}' -f ('  ' * $depth), $c.ControlType.ProgrammaticName,
                $c.AutomationId, $c.Name, [int]$rect.Left, [int]$rect.Top, [int]$rect.Width, [int]$rect.Height))
        } catch { }
        $child = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetFirstChild($el)
        while ($child) {
            Walk $child ($depth + 1)
            $child = [System.Windows.Automation.TreeWalker]::ControlViewWalker.GetNextSibling($child)
        }
    }
    Walk $root 0
    $path = Join-Path $script:ShotDir $Name
    $lines | Set-Content -Encoding UTF8 $path
    return $path
}

function Get-LcTexts {
    $root = Get-LcRoot
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Text)
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    foreach ($el in $all) {
        $name = $el.Current.Name
        if ($name) { $name }
    }
}
