# Regenerate the checked-in Windows icon from the same two meter colors as the bar.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$stream = [IO.MemoryStream]::new()
$icon = [IO.BinaryWriter]::new($stream)
try {
    $icon.Write([uint16]0)
    $icon.Write([uint16]1)
    $icon.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    foreach ($size in $sizes) {
        $image = [Drawing.Bitmap]::new($size, $size)
        $g = [Drawing.Graphics]::FromImage($image)
        $path = [Drawing.Drawing2D.GraphicsPath]::new()
        $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new(0,0,64,64), [Drawing.Color]::FromArgb(39,54,82), [Drawing.Color]::FromArgb(17,23,43), 58.0)
        $png = [IO.MemoryStream]::new()
        try {
            $g.SmoothingMode = 'AntiAlias'
            $g.ScaleTransform($size/64.0, $size/64.0)
            $path.AddArc(2,2,28,28,180,90)
            $path.AddArc(34,2,28,28,270,90)
            $path.AddArc(34,34,28,28,0,90)
            $path.AddArc(2,34,28,28,90,90)
            $path.CloseFigure()
            $g.FillPath($bg, $path)
            $meters = @(
                @(18,33,[Drawing.Color]::FromArgb(93,226,211)),
                @(32,18,[Drawing.Color]::FromArgb(133,193,255)),
                @(46,26,[Drawing.Color]::FromArgb(184,160,255))
            )
            foreach ($meter in $meters) {
                $pen = [Drawing.Pen]::new($meter[2], 8.5)
                try {
                    $pen.StartCap = $pen.EndCap = 'Round'
                    $g.DrawLine($pen, $meter[0], $meter[1], $meter[0], 46)
                } finally { $pen.Dispose() }
            }
            $image.Save($png, [Drawing.Imaging.ImageFormat]::Png)
            $icon.Write([byte]($size % 256))
            $icon.Write([byte]($size % 256))
            $icon.Write([uint16]0)
            $icon.Write([uint16]1)
            $icon.Write([uint16]32)
            $icon.Write([uint32]$png.Length)
            $icon.Write([uint32]$offset)
            $position = $stream.Position
            $stream.Position = $offset
            $icon.Write($png.ToArray())
            $offset = $stream.Position
            $stream.Position = $position
        } finally {
            $png.Dispose()
            $bg.Dispose()
            $path.Dispose()
            $g.Dispose()
            $image.Dispose()
        }
    }
    [IO.File]::WriteAllBytes((Join-Path $assets 'monitor.ico'), $stream.ToArray())
} finally { $icon.Dispose(); $stream.Dispose() }
