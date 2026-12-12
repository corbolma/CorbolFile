# Genera corbolfile.ico (multi-risoluzione, PNG interni) e un'anteprima icon-preview.png
# Disegno: fondo ardesia come le altre app Corbol, cartella gialla con la scintilla dell'assistente IA.
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function P([double]$x, [double]$y) { return New-Object System.Drawing.PointF ([float]$x), ([float]$y) }

function New-IconBitmap([int]$s) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)

    $m = [Math]::Max(0.5, $s * 0.03)
    $w = $s - 2 * $m
    $rect = New-Object System.Drawing.RectangleF $m, $m, $w, $w
    $bg = New-RoundRect $m $m $w $w ($s * 0.22)

    # Sfondo: gradiente grigio ardesia (scuro in basso), come CorbolImg
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(255, 30, 41, 59)),
        ([System.Drawing.Color]::FromArgb(255, 51, 65, 85)), 45.0
    $g.FillPath($grad, $bg)
    $hl = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect,
        ([System.Drawing.Color]::FromArgb(60, 255, 255, 255)),
        ([System.Drawing.Color]::FromArgb(0, 255, 255, 255)), 90.0
    $g.FillPath($hl, $bg)

    # Cartella gialla (linguetta dietro, corpo davanti) con una scintilla dell'assistente IA
    $fx = $s * 0.17; $fw = $s * 0.66; $fy = $s * 0.30; $fh = $s * 0.46
    $tab = New-RoundRect $fx ($fy - $s * 0.07) ($fw * 0.42) ($s * 0.14) ([Math]::Max(1.0, $s * 0.04))
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 217, 119, 6))), $tab)
    $back = New-RoundRect $fx $fy $fw $fh ([Math]::Max(1.0, $s * 0.05))
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 217, 119, 6))), $back)
    $fr = New-Object System.Drawing.RectangleF $fx, ($fy + $s * 0.08), $fw, ($fh - $s * 0.08)
    $front = New-RoundRect $fx ($fy + $s * 0.08) $fw ($fh - $s * 0.08) ([Math]::Max(1.0, $s * 0.05))
    $fg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $fr,
        ([System.Drawing.Color]::FromArgb(255, 253, 224, 71)),
        ([System.Drawing.Color]::FromArgb(255, 245, 158, 11)), 90.0
    $g.FillPath($fg, $front)

    # Scintilla a quattro punte in alto a destra (assistente)
    if ($s -ge 20) {
        $cx = $s * 0.74; $cy = $s * 0.27; $R = $s * 0.17; $r = $R * 0.28
        $pts = [System.Drawing.PointF[]]@(
            (P $cx ($cy - $R)), (P ($cx + $r) ($cy - $r)), (P ($cx + $R) $cy), (P ($cx + $r) ($cy + $r)),
            (P $cx ($cy + $R)), (P ($cx - $r) ($cy + $r)), (P ($cx - $R) $cy), (P ($cx - $r) ($cy - $r)))
        $g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 30, 41, 59))), $pts)
        $k = 0.72
        $pts2 = [System.Drawing.PointF[]]@(
            (P $cx ($cy - $R * $k)), (P ($cx + $r * $k) ($cy - $r * $k)), (P ($cx + $R * $k) $cy), (P ($cx + $r * $k) ($cy + $r * $k)),
            (P $cx ($cy + $R * $k)), (P ($cx - $r * $k) ($cy + $r * $k)), (P ($cx - $R * $k) $cy), (P ($cx - $r * $k) ($cy - $r * $k)))
        $g.FillPolygon((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))), $pts2)
    }

    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs += , $ms.ToArray()
    $b.Dispose()
}

# Scrive il file .ico
$out = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $out
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $d = $pngs[$i]
    $bw.Write([byte]($s % 256)); $bw.Write([byte]($s % 256))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$d.Length); $bw.Write([UInt32]$offset)
    $offset += $d.Length
}
foreach ($d in $pngs) { $bw.Write($d) }
$bw.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $dir 'corbolfile.ico'), $out.ToArray())

# Anteprima: tutte le dimensioni affiancate su sfondo chiaro e scuro
$pw = 20; foreach ($s in $sizes) { $pw += $s + 20 }
$prev = New-Object System.Drawing.Bitmap $pw, 620
$pg = [System.Drawing.Graphics]::FromImage($prev)
$pg.Clear([System.Drawing.Color]::FromArgb(245, 245, 245))
$pg.FillRectangle((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(32, 32, 32))), 0, 310, $pw, 310)
$x = 20
foreach ($s in $sizes) {
    $b = New-IconBitmap $s
    $pg.DrawImage($b, $x, 290 - $s); $pg.DrawImage($b, $x, 600 - $s)
    $x += $s + 20; $b.Dispose()
}
$prev.Save((Join-Path $dir 'icon-preview.png'), [System.Drawing.Imaging.ImageFormat]::Png)
Write-Output "Creati corbolfile.ico e icon-preview.png"
