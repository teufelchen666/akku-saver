# Erzeugt das App-Icon (src\AkkuSaver.ico) ohne externe Abhaengigkeiten.
# Aufruf:  powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$outIcon = Join-Path $root 'src\AkkuSaver.ico'
$previewPng = Join-Path $env:TEMP 'akku-saver-icon-preview.png'

function New-RoundRectPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    if ($d -gt $w) { $d = $w }
    if ($d -gt $h) { $d = $h }
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$master = 256
$bmp = New-Object System.Drawing.Bitmap($master, $master, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$g.Clear([System.Drawing.Color]::Transparent)

# Gruener Hintergrund (abgerundetes Quadrat)
$bgRect = New-Object System.Drawing.RectangleF(6, 6, 244, 244)
$bgPath = New-RoundRectPath 6 6 244 244 58
$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($bgRect, [System.Drawing.Color]::FromArgb(255, 52, 211, 153), [System.Drawing.Color]::FromArgb(255, 5, 150, 105), 60)
$g.FillPath($bgBrush, $bgPath)

$white = [System.Drawing.Color]::White

# Batterie-Kappe (rechts)
$capPath = New-RoundRectPath 206 108 24 40 9
$capBrush = New-Object System.Drawing.SolidBrush($white)
$g.FillPath($capBrush, $capPath)

# Batterie-Korpus (Umriss)
$bodyPath = New-RoundRectPath 34 82 168 92 22
$bodyPen = New-Object System.Drawing.Pen($white, 15)
$bodyPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
$g.DrawPath($bodyPen, $bodyPath)

# Fuellung ~80 %
$fillW = 126 * 0.80
$fillPath = New-RoundRectPath 52 100 $fillW 56 10
$g.FillPath($capBrush, $fillPath)

# Dezenter Glanz oben
$glossRect = New-Object System.Drawing.RectangleF(30, 14, 196, 90)
$glossBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($glossRect, [System.Drawing.Color]::FromArgb(46, 255, 255, 255), [System.Drawing.Color]::FromArgb(0, 255, 255, 255), 90)
$g.FillEllipse($glossBrush, $glossRect)

$bmp.Save($previewPng, [System.Drawing.Imaging.ImageFormat]::Png)

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = @()
foreach ($sz in $sizes) {
    $ib = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $ig = [System.Drawing.Graphics]::FromImage($ib)
    $ig.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $ig.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $ig.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $ig.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $ig.DrawImage($bmp, 0, 0, $sz, $sz)
    $ms = New-Object System.IO.MemoryStream
    $ib.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += , @($sz, $ms.ToArray())
    $ms.Dispose()
    $ig.Dispose()
    $ib.Dispose()
}

New-Item -ItemType Directory -Path (Split-Path -Parent $outIcon) -Force | Out-Null
$fs = [System.IO.File]::Create($outIcon)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)                  # reserved
$bw.Write([UInt16]1)                  # type = icon
$bw.Write([UInt16]$frames.Count)      # count
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $sz = [int]$f[0]
    $data = [byte[]]$f[1]
    if ($sz -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$sz) }
    if ($sz -ge 256) { $bw.Write([byte]0) } else { $bw.Write([byte]$sz) }
    $bw.Write([byte]0)                # palette
    $bw.Write([byte]0)                # reserved
    $bw.Write([UInt16]1)              # planes
    $bw.Write([UInt16]32)             # bpp
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write([byte[]]$f[1]) }
$bw.Flush(); $bw.Close(); $fs.Close()

$g.Dispose(); $bmp.Dispose()
Write-Output ("Icon geschrieben: " + $outIcon + " (" + (Get-Item $outIcon).Length + " Bytes)")
Write-Output ("Vorschau: " + $previewPng)
