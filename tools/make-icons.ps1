# Draws the launcher icons of our own vendo apps: a symbol and the name, white on transparent, 512 x 128.
# Usage: .\make-icons.ps1    (writes csharp\<mod>\icons\<APP>.png)
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$K = 4   # drawn this much larger, then shrunk, for smooth edges
$white = [Drawing.Brushes]::White
$clear = New-Object Drawing.SolidBrush ([Drawing.Color]::Transparent)

function New-Line([float]$width) {
    $p = New-Object Drawing.Pen ([Drawing.Color]::White), $width
    $p.StartCap = $p.EndCap = 'Round'; $p.LineJoin = 'Round'
    $p
}
function Get-Point([float]$x, [float]$y) { New-Object Drawing.PointF $x, $y }
function Clear-Shape($g, [scriptblock]$draw) { $g.CompositingMode = 'SourceCopy'; & $draw; $g.CompositingMode = 'SourceOver' }

# Symbols are drawn in a 100 x 100 box.
$puzzle = {
    param($g)
    $g.FillRectangle($white, 8, 28, 64, 64)
    $g.FillEllipse($white, 27, 6, 26, 26)     # knob on top
    $g.FillEllipse($white, 68, 47, 26, 26)    # knob on the right
    Clear-Shape $g { $g.FillEllipse($clear, 4, 48, 24, 24); $g.FillEllipse($clear, 28, 72, 24, 24) }
}
$sliders = {
    param($g)
    $line = New-Line 9
    foreach ($s in @(@(20, 66), @(50, 32), @(80, 58))) {
        $y = $s[0]; $x = $s[1]
        $g.DrawLine($line, 8, $y, 92, $y)
        Clear-Shape $g { $g.FillEllipse($clear, $x - 17, $y - 17, 34, 34) }
        $g.FillEllipse($white, $x - 12, $y - 12, 24, 24)
    }
}
$stopwatch = {
    param($g)
    $g.FillRectangle($white, 38, 2, 24, 9)
    $g.FillRectangle($white, 45, 8, 10, 12)
    $g.DrawLine((New-Line 9), 82, 22, 87, 27)
    $g.DrawEllipse((New-Line 10), 15, 22, 70, 70)
    $g.DrawLine((New-Line 8), 50, 57, 64, 40)
    $g.FillEllipse($white, 43, 50, 14, 14)
}
$flask = {
    param($g)
    $g.DrawLine((New-Line 9), 34, 9, 66, 9)
    [Drawing.PointF[]]$glass = (Get-Point 41 12), (Get-Point 41 38), (Get-Point 14 86), (Get-Point 20 93), (Get-Point 80 93), (Get-Point 86 86), (Get-Point 59 38), (Get-Point 59 12)
    $g.DrawLines((New-Line 8), $glass)
    [Drawing.PointF[]]$liquid = (Get-Point 28 62), (Get-Point 72 62), (Get-Point 86 88), (Get-Point 80 94), (Get-Point 20 94), (Get-Point 14 88)
    $g.FillPolygon($white, $liquid)
    Clear-Shape $g { $g.FillEllipse($clear, 36, 70, 11, 11); $g.FillEllipse($clear, 54, 74, 8, 8) }
}

$bullet = {
    param($g)
    $tip = New-Object Drawing.Drawing2D.GraphicsPath
    $tip.AddBezier((Get-Point 32 42), (Get-Point 33 22), (Get-Point 42 8), (Get-Point 50 3))
    $tip.AddBezier((Get-Point 50 3), (Get-Point 58 8), (Get-Point 67 22), (Get-Point 68 42))
    $tip.CloseFigure()
    $g.FillPath($white, $tip)
    $g.FillRectangle($white, 28, 48, 44, 36)
    $g.FillRectangle($white, 24, 89, 52, 8)
}

function Save-Icon([string]$mod, [string]$name, [scriptblock]$symbol) {
    $big = New-Object Drawing.Bitmap (512 * $K), (128 * $K)
    $g = [Drawing.Graphics]::FromImage($big)
    $g.SmoothingMode = 'AntiAlias'

    # The name as a shape, so that its real size is known: 62 high, or less if it's too wide.
    $text = New-Object Drawing.Drawing2D.GraphicsPath
    $text.AddString($name, (New-Object Drawing.FontFamily 'Segoe UI Black'), 0, 100, (Get-Point 0 0), [Drawing.StringFormat]::GenericTypographic)
    $b = $text.GetBounds()
    $size = 84; $gap = 20
    $scale = [Math]::Min(62 / $b.Height, (440 - $size - $gap) / $b.Width)
    $left = (512 - $size - $gap - $b.Width * $scale) / 2

    $g.ScaleTransform($K, $K)
    $start = $g.Save()
    $g.TranslateTransform($left, (128 - $size) / 2)
    $g.ScaleTransform($size / 100, $size / 100)
    & $symbol $g
    $g.Restore($start)
    $g.TranslateTransform($left + $size + $gap, 64)
    $g.ScaleTransform($scale, $scale)
    $g.TranslateTransform(-$b.X, -$b.Y - $b.Height / 2)
    $g.FillPath($white, $text)
    $g.Dispose()

    # Shrink by averaging the opacity. Every pixel is white, or the edges would get dark in game.
    $rect = New-Object Drawing.Rectangle 0, 0, $big.Width, $big.Height
    $data = $big.LockBits($rect, 'ReadOnly', 'Format32bppArgb')
    $from = New-Object byte[] ($data.Stride * $big.Height)
    [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $from, 0, $from.Length)
    $big.UnlockBits($data)
    $to = [IconShrink]::Run($from, 512, 128, $K)
    $small = New-Object Drawing.Bitmap 512, 128
    $data = $small.LockBits((New-Object Drawing.Rectangle 0, 0, 512, 128), 'WriteOnly', 'Format32bppArgb')
    [Runtime.InteropServices.Marshal]::Copy($to, 0, $data.Scan0, $to.Length)
    $small.UnlockBits($data)

    $folder = "$PSScriptRoot\..\csharp\$mod\icons"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $small.Save("$folder\$name.png", [Drawing.Imaging.ImageFormat]::Png)
    "$mod\icons\$name.png"
}

Add-Type @'
public static class IconShrink {
    public static byte[] Run(byte[] from, int w, int h, int k) {
        var to = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) {
                int sum = 0, at = (y * w + x) * 4;
                for (int j = 0; j < k; j++)
                    for (int i = 0; i < k; i++) sum += from[((y * k + j) * w * k + x * k + i) * 4 + 3];
                to[at] = to[at + 1] = to[at + 2] = 255;
                to[at + 3] = (byte)(sum / (k * k));
            }
        return to;
    }
}
'@

Save-Icon 'modr-cs' 'MODR' $puzzle
Save-Icon 'tweakr' 'TWEAKR' $sliders
Save-Icon 'timr' 'TIMR' $stopwatch
Save-Icon 'apptest' 'TESTR' $flask
Save-Icon 'tunr' 'TUNR' $bullet
