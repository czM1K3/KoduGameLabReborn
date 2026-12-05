<#
.SYNOPSIS
  Draws the PlayStation style gamepad button pictures (Boku/Content/Textures/Ui2d/PS*.png).

.DESCRIPTION
  PORT: drawn for the port (no Sony artwork), in the style and layout of the original Xbox pictures so
  the code that draws them needs no change:
    - face buttons: 64x64, a 40 px disc at the top-left (like AButtonWhite.png), white rim, dark face,
      coloured symbol (Cross, Circle, Square, Triangle);
    - Options/Create: 128x128, a 77x62 pill at the top-left (like StartButtonXboxOne.png).
  Everything is drawn 8x larger and scaled down. Windows only (System.Drawing).
#>
param([string]$OutDir = (Join-Path $PSScriptRoot '..\Boku\Content\Textures\Ui2d'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$S = 8   # supersampling

function New-Canvas([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap ($size * $S), ($size * $S), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    return @($bmp, $g)
}

function Save-Scaled($bmp, [int]$size, [string]$name) {
    $out = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($out)
    $g.CompositingMode = 'SourceCopy'
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $attr = New-Object System.Drawing.Imaging.ImageAttributes
    $attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $g.DrawImage($bmp, (New-Object System.Drawing.Rectangle 0, 0, $size, $size), 0, 0, $bmp.Width, $bmp.Height, 'Pixel', $attr)
    $g.Dispose()
    $path = Join-Path $OutDir $name
    $out.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $out.Dispose()
    Write-Host $path
}

function C([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

$white = C '#FFFFFF'
$face  = C '#2A2E33'

# ---- Face buttons: disc 40 px at (1,1) in a 64 px texture, centre (21,21) like AButtonWhite.
function Draw-FaceButton([string]$name, [scriptblock]$symbol) {
    $bmp, $g = New-Canvas 64
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $white), 1 * $S, 1 * $S, 40 * $S, 40 * $S)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $face), 3.5 * $S, 3.5 * $S, 35 * $S, 35 * $S)
    & $symbol $g
    $g.Dispose()
    Save-Scaled $bmp 64 $name
    $bmp.Dispose()
}

function New-SymbolPen([string]$hex) {
    $p = New-Object System.Drawing.Pen (C $hex), (5 * $S)
    $p.StartCap = 'Round'; $p.EndCap = 'Round'; $p.LineJoin = 'Round'
    return $p
}

$cx = 21 * $S; $cy = 21 * $S

Draw-FaceButton 'PSCrossButton.png' {
    param($g)
    $p = New-SymbolPen '#7DB4F0'
    $r = 8 * $S
    $g.DrawLine($p, $cx - $r, $cy - $r, $cx + $r, $cy + $r)
    $g.DrawLine($p, $cx - $r, $cy + $r, $cx + $r, $cy - $r)
}
Draw-FaceButton 'PSCircleButton.png' {
    param($g)
    $p = New-SymbolPen '#F2646E'
    $r = 9 * $S
    $g.DrawEllipse($p, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
}
Draw-FaceButton 'PSSquareButton.png' {
    param($g)
    $p = New-SymbolPen '#E58FD3'
    $r = 8 * $S
    $g.DrawRectangle($p, $cx - $r, $cy - $r, 2 * $r, 2 * $r)
}
Draw-FaceButton 'PSTriangleButton.png' {
    param($g)
    $p = New-SymbolPen '#4FD6B2'
    $r = 10.5 * $S
    $pts = @(
        (New-Object System.Drawing.PointF $cx, ($cy - $r)),
        (New-Object System.Drawing.PointF ($cx + $r * 0.866), ($cy + $r * 0.5 + 1 * $S)),
        (New-Object System.Drawing.PointF ($cx - $r * 0.866), ($cy + $r * 0.5 + 1 * $S))
    )
    $g.DrawPolygon($p, [System.Drawing.PointF[]]$pts)
}

# ---- Options / Create: pill 77x62 at (0,0) in a 128 px texture, like StartButtonXboxOne.
function New-PillPath([float]$x, [float]$y, [float]$w, [float]$h) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $h
    $path.AddArc($x, $y, $d, $d, 90, 180)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 180)
    $path.CloseFigure()
    return $path
}

function Draw-Pill([string]$name, [scriptblock]$glyph) {
    $bmp, $g = New-Canvas 128
    $g.FillPath((New-Object System.Drawing.SolidBrush $white), (New-PillPath 0 0 (77 * $S) (62 * $S)))
    $g.FillPath((New-Object System.Drawing.SolidBrush (C '#475050')), (New-PillPath (5 * $S) (5 * $S) (67 * $S) (52 * $S)))
    $g.FillPath((New-Object System.Drawing.SolidBrush $face), (New-PillPath (8 * $S) (8 * $S) (61 * $S) (46 * $S)))
    & $glyph $g
    $g.Dispose()
    Save-Scaled $bmp 128 $name
    $bmp.Dispose()
}

$pcx = 38.5 * $S; $pcy = 31 * $S
function New-GlyphPen { $p = New-Object System.Drawing.Pen $white, (4 * $S); $p.StartCap = 'Round'; $p.EndCap = 'Round'; return $p }

# Options: three horizontal lines.
Draw-Pill 'PSOptionsButton.png' {
    param($g)
    $p = New-GlyphPen
    foreach ($dy in -8, 0, 8) {
        $g.DrawLine($p, $pcx - 11 * $S, $pcy + $dy * $S, $pcx + 11 * $S, $pcy + $dy * $S)
    }
}
# Create: three short rays fanning upward over a short base line.
Draw-Pill 'PSCreateButton.png' {
    param($g)
    $p = New-GlyphPen
    $by = $pcy + 9 * $S
    $g.DrawLine($p, $pcx - 10 * $S, $by, $pcx + 10 * $S, $by)
    $g.DrawLine($p, $pcx, $by - 7 * $S, $pcx, $by - 19 * $S)
    $g.DrawLine($p, $pcx - 6 * $S, $by - 6 * $S, $pcx - 13 * $S, $by - 15 * $S)
    $g.DrawLine($p, $pcx + 6 * $S, $by - 6 * $S, $pcx + 13 * $S, $by - 15 * $S)
}
