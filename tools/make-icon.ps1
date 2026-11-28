# Draws the EdgeNotes icon (three pastel "paper" pills, like the deck at rest)
# and saves a multi-size Windows .ico (16-256 px, PNG frames).
#
# Usage (from the repo root):
#   powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
# Output: src\EdgeNotes\Assets\EdgeNotes.ico

param([string]$Out = (Join-Path $PSScriptRoot "..\src\EdgeNotes\Assets\EdgeNotes.ico"))

Add-Type -AssemblyName System.Drawing

$sizes  = 16, 20, 24, 32, 40, 48, 64, 128, 256
$colors = @(
    [System.Drawing.Color]::FromArgb(0xBF, 0xE6, 0xD1),   # mint
    [System.Drawing.Color]::FromArgb(0xF8, 0xDF, 0x8F),   # yellow
    [System.Drawing.Color]::FromArgb(0xF6, 0xC9, 0xD6)    # pink
)

# Small sizes are stored as classic bitmaps (most compatible); 128/256 as PNG (smaller file).
function ConvertTo-IcoBitmap([System.Drawing.Bitmap]$bmp) {
    $size = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    # BITMAPINFOHEADER (height is doubled: colour image + transparency mask)
    $w.Write([UInt32]40); $w.Write([Int32]$size); $w.Write([Int32]($size * 2))
    $w.Write([UInt16]1); $w.Write([UInt16]32); $w.Write([UInt32]0)
    $w.Write([UInt32]0); $w.Write([Int32]0); $w.Write([Int32]0); $w.Write([UInt32]0); $w.Write([UInt32]0)
    # Colour pixels, bottom row first, BGRA
    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    # Transparency mask (1 bit per pixel, rows padded to 4 bytes); alpha already does the work, so all 0.
    $maskRow = [int]([Math]::Ceiling($size / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $size)))
    $w.Flush()
    return ,$ms.ToArray()
}

function New-PillPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $w   = [Math]::Max(3.0, $size * 0.22)           # pill width
    $h   = $size * 0.80                              # pill height
    $gap = [Math]::Max(1.0, $size * 0.085)
    $left = ($size - (3 * $w + 2 * $gap)) / 2
    $top  = ($size - $h) / 2
    # A thin darker outline keeps the pills visible on light taskbars too.
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(70, 40, 36, 30)), ([Math]::Max(0.8, $size / 64.0))

    for ($i = 0; $i -lt 3; $i++) {
        $x = $left + $i * ($w + $gap)
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc([single]$x, [single]$top, [single]$w, [single]$w, 180, 180)
        $path.AddArc([single]$x, [single]($top + $h - $w), [single]$w, [single]$w, 0, 180)
        $path.CloseFigure()
        $brush = New-Object System.Drawing.SolidBrush $colors[$i]
        $g.FillPath($brush, $path)
        $g.DrawPath($pen, $path)
        $brush.Dispose(); $path.Dispose()
    }
    $pen.Dispose(); $g.Dispose()

    if ($size -le 64) {
        $bytes = ConvertTo-IcoBitmap $bmp
    } else {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bytes = $ms.ToArray()
    }
    $bmp.Dispose()
    return ,$bytes
}

$frames = foreach ($s in $sizes) { ,(New-PillPng $s) }

# ICO file = 6-byte header + 16-byte entry per frame + the PNG data.
$fs = [System.IO.File]::Create((Resolve-Path -LiteralPath (Split-Path $Out) | Join-Path -ChildPath (Split-Path $Out -Leaf)))
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $data = $frames[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }      # 0 means 256 in the ICO format
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $frames) { $bw.Write($data) }
$bw.Close()
"Wrote $Out ($((Get-Item $Out).Length) bytes, sizes: $($sizes -join ', '))"
