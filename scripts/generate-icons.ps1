param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$desktopAssetDir = Join-Path $root 'desktop\CodexUsageDock\Assets'
New-Item -ItemType Directory -Path $desktopAssetDir -Force | Out-Null

function New-UsageIcon([int]$size) {
    $bitmap = [System.Drawing.Bitmap]::new($size,$size,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.Clear([System.Drawing.Color]::Transparent)

    $padding = [Math]::Max(1,[int]($size * 0.08))
    $radius = [Math]::Max(2,[int]($size * 0.24))
    $rect = [System.Drawing.Rectangle]::new($padding,$padding,($size-2*$padding),($size-2*$padding))
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 2 * $radius
    $path.AddArc($rect.Left,$rect.Top,$diameter,$diameter,180,90)
    $path.AddArc($rect.Right-$diameter,$rect.Top,$diameter,$diameter,270,90)
    $path.AddArc($rect.Right-$diameter,$rect.Bottom-$diameter,$diameter,$diameter,0,90)
    $path.AddArc($rect.Left,$rect.Bottom-$diameter,$diameter,$diameter,90,90)
    $path.CloseFigure()
    $backgroundBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255,13,25,43))
    $graphics.FillPath($backgroundBrush,$path)

    $ringPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(255,54,211,153),[single][Math]::Max(1,$size*0.09))
    $ringRect = [System.Drawing.RectangleF]::new([single]($size*0.27),[single]($size*0.27),[single]($size*0.46),[single]($size*0.46))
    $graphics.DrawArc($ringPen,$ringRect,-90,285)
    $dotBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(255,54,211,153))
    $dotSize = $size * 0.18
    $graphics.FillEllipse($dotBrush,($size-$dotSize)/2,($size-$dotSize)/2,$dotSize,$dotSize)

    $backgroundBrush.Dispose(); $ringPen.Dispose(); $dotBrush.Dispose(); $path.Dispose(); $graphics.Dispose()
    return $bitmap
}

$iconBitmap = New-UsageIcon 64
$iconHandle = $iconBitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($iconHandle)
$stream = [System.IO.File]::Create((Join-Path $desktopAssetDir 'app.ico'))
$icon.Save($stream)
$stream.Dispose(); $icon.Dispose(); $iconBitmap.Dispose()

Write-Output 'Generated desktop icon.'
