param([ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts\visual-tests'
New-Item -ItemType Directory -Path $output -Force | Out-Null

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class GlassSceneNative {
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
  [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr value);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint processId);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect rect);
  [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
  [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr destination, int x, int y, int width, int height, IntPtr source, int sourceX, int sourceY, uint operation);
  public static IntPtr[] FindWindows(int processId) {
    var found = new List<IntPtr>();
    EnumWindows((h, _) => { uint pid; GetWindowThreadProcessId(h, out pid); if (pid == (uint)processId && IsWindowVisible(h)) found.Add(h); return true; }, IntPtr.Zero);
    return found.ToArray();
  }
  public static bool Capture(IntPtr destination, int x, int y, int width, int height) {
    var source = GetDC(IntPtr.Zero);
    try { return BitBlt(destination, 0, 0, width, height, source, x, y, 0x40CC0020); }
    finally { ReleaseDC(IntPtr.Zero, source); }
  }
}
'@

[GlassSceneNative]::SetThreadDpiAwarenessContext([IntPtr](-4)) | Out-Null

function Get-NativeRect([IntPtr]$Handle) {
    $rect = New-Object GlassSceneNative+Rect
    [GlassSceneNative]::GetWindowRect($Handle, [ref]$rect) | Out-Null
    return $rect
}

function Save-Region([string]$Path, [int]$X, [int]$Y, [int]$Width, [int]$Height) {
    $bitmap = New-Object System.Drawing.Bitmap($Width, $Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    try { [GlassSceneNative]::Capture($dc, $X, $Y, $Width, $Height) | Out-Null }
    finally { $graphics.ReleaseHdc($dc) }
    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}

function Save-Window([IntPtr]$Handle, [string]$Path, [int]$Padding = 20) {
    $rect = Get-NativeRect $Handle
    Save-Region $Path ($rect.Left - $Padding) ($rect.Top - $Padding) (($rect.Right - $rect.Left) + 2 * $Padding) (($rect.Bottom - $rect.Top) + 2 * $Padding)
}

function New-TestScene([string]$Scene, [int]$Width, [int]$Height) {
    $bitmap = New-Object System.Drawing.Bitmap($Width, $Height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    if ($Scene -eq 'a') {
        $rect = [System.Drawing.Rectangle]::new(0, 0, $Width, $Height)
        $gradient = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(7, 16, 28), [System.Drawing.Color]::FromArgb(26, 43, 66), 90)
        $graphics.FillRectangle($gradient, $rect)
        $gradient.Dispose()
        $random = [Random]::new(41)
        for ($index = 0; $index -lt 18; $index++) {
            $buildingWidth = $random.Next(90, 210)
            $buildingHeight = $random.Next([int]($Height * .25), [int]($Height * .75))
            $left = [int]($index * $Width / 17) - 30
            $top = $Height - $buildingHeight
            $building = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(12, 22, 35))
            $graphics.FillRectangle($building, $left, $top, $buildingWidth, $buildingHeight)
            $building.Dispose()
            for ($y = $top + 28; $y -lt $Height - 20; $y += 34) {
                for ($x = $left + 18; $x -lt $left + $buildingWidth - 15; $x += 27) {
                    if ($random.NextDouble() -gt .55) {
                        $color = if ($random.NextDouble() -gt .25) { [System.Drawing.Color]::FromArgb(220, 178, 86) } else { [System.Drawing.Color]::FromArgb(78, 155, 205) }
                        $light = [System.Drawing.SolidBrush]::new($color)
                        $graphics.FillRectangle($light, $x, $y, 6, 9)
                        $light.Dispose()
                    }
                }
            }
        }
    } elseif ($Scene -eq 'b') {
        $graphics.Clear([System.Drawing.Color]::FromArgb(247, 249, 250))
        for ($index = 0; $index -lt 18; $index++) {
            $y = 90 + $index * 42
            $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(205, 213, 217), 2)
            $graphics.DrawLine($pen, 80, $y, $Width - 80, $y)
            $pen.Dispose()
        }
    } else {
        $rect = [System.Drawing.Rectangle]::new(0, 0, $Width, $Height)
        $gradient = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, [System.Drawing.Color]::FromArgb(240, 54, 104), [System.Drawing.Color]::FromArgb(26, 175, 229), 25)
        $graphics.FillRectangle($gradient, $rect)
        $gradient.Dispose()
        $yellow = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(235, 193, 42))
        $green = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(46, 208, 143))
        $graphics.FillEllipse($yellow, [int]($Width * .08), [int]($Height * .12), [int]($Width * .38), [int]($Height * .5))
        $graphics.FillEllipse($green, [int]($Width * .55), [int]($Height * .35), [int]($Width * .4), [int]($Height * .48))
        $yellow.Dispose()
        $green.Dispose()
    }
    $graphics.Dispose()
    return $bitmap
}

$virtualScreen = [System.Windows.Forms.SystemInformation]::VirtualScreen
$backdrop = New-Object System.Windows.Forms.Form
$backdrop.FormBorderStyle = 'None'
$backdrop.Bounds = $virtualScreen
$backdrop.TopMost = $true
$backdrop.BackgroundImageLayout = 'Stretch'
$backdrop.Show()
[System.Windows.Forms.Application]::DoEvents()

$oldCursor = New-Object GlassSceneNative+Point
[GlassSceneNative]::GetCursorPos([ref]$oldCursor) | Out-Null
$executable = Join-Path $root "desktop\CodexUsageDock\bin\$Configuration\net8.0-windows\CodexUsageDock.exe"

try {
    foreach ($scene in @('a', 'b', 'c')) {
        $image = New-TestScene $scene $virtualScreen.Width $virtualScreen.Height
        $backdrop.BackgroundImage = $image
        $backdrop.Refresh()
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 300

        # Keep the initial widget capture free of an already-open hover card left by the previous scene.
        [GlassSceneNative]::SetCursorPos(($virtualScreen.Left + 24), ($virtualScreen.Top + 24)) | Out-Null
        $process = Start-Process -FilePath $executable -ArgumentList '--demo' -PassThru -WindowStyle Normal
        try {
            Start-Sleep -Seconds 3
            $windows = [GlassSceneNative]::FindWindows($process.Id)
            $main = $windows | Sort-Object { $rect = Get-NativeRect $_; $rect.Right - $rect.Left } | Select-Object -First 1
            Save-Window $main (Join-Path $output "scene-$scene-widget.png")

            $mainRect = Get-NativeRect $main
            [GlassSceneNative]::SetCursorPos([int](($mainRect.Left + $mainRect.Right) / 2), [int](($mainRect.Top + $mainRect.Bottom) / 2)) | Out-Null
            # The morph itself is 440 ms; allow DWM one extra composition interval after Acrylic handoff.
            Start-Sleep -Milliseconds 1300
            $summary = [GlassSceneNative]::FindWindows($process.Id) | Where-Object { $_ -ne $main } | Select-Object -First 1
            if ($summary) {
                $summaryRect = Get-NativeRect $summary
                $left = [Math]::Min($mainRect.Left, $summaryRect.Left) - 18
                $top = [Math]::Min($mainRect.Top, $summaryRect.Top) - 18
                $right = [Math]::Max($mainRect.Right, $summaryRect.Right) + 18
                $bottom = [Math]::Max($mainRect.Bottom, $summaryRect.Bottom) + 18
                Save-Region (Join-Path $output "scene-$scene-summary.png") $left $top ($right - $left) ($bottom - $top)
            }

            1..2 | ForEach-Object {
                [GlassSceneNative]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
                Start-Sleep -Milliseconds 35
                [GlassSceneNative]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
                Start-Sleep -Milliseconds 55
            }
            Start-Sleep -Milliseconds 1500
            Save-Window $main (Join-Path $output "scene-$scene-main.png")

            [GlassSceneNative]::SetCursorPos(($virtualScreen.Left + 24), ($virtualScreen.Top + 24)) | Out-Null
            [GlassSceneNative]::SetForegroundWindow($main) | Out-Null
            Start-Sleep -Milliseconds 120
            [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
            Start-Sleep -Milliseconds 800
            Save-Window $main (Join-Path $output "scene-$scene-returned-widget.png")
        } finally {
            if (!$process.HasExited) { Stop-Process -Id $process.Id -Force }
        }
        $backdrop.BackgroundImage = $null
        $image.Dispose()
    }
} finally {
    [GlassSceneNative]::SetCursorPos($oldCursor.X, $oldCursor.Y) | Out-Null
    $backdrop.Close()
    $backdrop.Dispose()
}

Get-ChildItem $output -Filter 'scene-*.png' | Sort-Object Name | Select-Object Name, Length
