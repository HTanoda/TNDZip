# Copyright (c) 2026 HIROKI TANODA (TND). All rights reserved.
# 開発機だけで走らせる。角を丸めた単色の地に白い「ZIP」の字を描いた app.ico (16 / 32 / 48 / 256) を作る。
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\src\TndZip.App\Assets\app.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-Frame([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::Transparent)

    $radius = [single]($size * 0.22)
    $d = $radius * 2
    $w = [single]($size - 1)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc([single]0, [single]0, $d, $d, 180, 90)
    $path.AddArc([single]($w - $d), [single]0, $d, $d, 270, 90)
    $path.AddArc([single]($w - $d), [single]($w - $d), $d, $d, 0, 90)
    $path.AddArc([single]0, [single]($w - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    $fill = New-Object System.Drawing.SolidBrush([System.Drawing.ColorTranslator]::FromHtml('#0F5FD7'))
    $g.FillPath($fill, $path)

    $fontSize = [single]($size * 0.36)
    $font = New-Object System.Drawing.Font('Segoe UI', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $fmt = New-Object System.Drawing.StringFormat
    $fmt.Alignment = 'Center'
    $fmt.LineAlignment = 'Center'
    $rect = New-Object System.Drawing.RectangleF([single]0, [single]0, [single]$size, [single]$size)
    $g.DrawString('ZIP', $font, [System.Drawing.Brushes]::White, $rect, $fmt)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose(); $font.Dispose(); $fill.Dispose(); $path.Dispose()
    return , $ms.ToArray()
}

$sizes = @(16, 32, 48, 256)
$frames = foreach ($s in $sizes) { , (New-Frame $s) }

$dir = Split-Path -Parent $Out
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$frames[$i].Length); $bw.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $bw.Write($f) }
$bw.Dispose(); $fs.Dispose()
Write-Host "wrote $Out"
