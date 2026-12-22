# Draws the Audio2MP3 icon (waveform + MP3 badge) and writes a multi-size .ico (PNG-compressed frames).
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1 -Out src\Audio2MP3.App\Assets\app.ico
param([string]$Out = "$PSScriptRoot\..\src\Audio2MP3.App\Assets\app.ico")

Add-Type -AssemblyName System.Drawing

function New-RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0

    # background: dark blue -> purple squircle
    $bg = New-RoundedRect (6 * $s) (6 * $s) (244 * $s) (244 * $s) (56 * $s)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $size, $size), ([System.Drawing.Color]::FromArgb(255, 21, 54, 120)), ([System.Drawing.Color]::FromArgb(255, 106, 76, 147))
    $g.FillPath($grad, $bg)

    # waveform bars (accent blue -> white)
    $heights = 50, 92, 140, 104, 68, 112, 58
    $barW = 22 * $s
    $gap = 10 * $s
    $total = $heights.Count * $barW + ($heights.Count - 1) * $gap
    $x = (($size - $total) / 2)
    $midY = 96 * $s
    $barBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 150, 205, 255))
    foreach ($h in $heights) {
        $hh = $h * $s
        $bar = New-RoundedRect $x ($midY - $hh / 2) $barW $hh ($barW / 2)
        $g.FillPath($barBrush, $bar)
        $x += $barW + $gap
    }

    # MP3 badge
    $badge = New-RoundedRect (44 * $s) (154 * $s) (168 * $s) (70 * $s) (22 * $s)
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))), $badge)
    if ($size -ge 24) {
        $font = New-Object System.Drawing.Font 'Arial Black', ([float](42 * $s)), ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
        $fmt = New-Object System.Drawing.StringFormat
        $fmt.Alignment = 'Center'; $fmt.LineAlignment = 'Center'
        $rect = New-Object System.Drawing.RectangleF (44 * $s), (154 * $s), (168 * $s), (72 * $s)
        $g.DrawString('MP3', $font, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 21, 38, 80))), $rect, $fmt)
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()
foreach ($sz in $sizes) {
    $bmp = Draw-Icon $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    if ($sz -eq 256) { $bmp.Save((Join-Path $PSScriptRoot 'icon-preview.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $bmp.Dispose()
}

$dir = Split-Path $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$pngs[$i].Length); $bw.Write([UInt32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close(); $fs.Close()
Write-Host "Wrote $Out"
