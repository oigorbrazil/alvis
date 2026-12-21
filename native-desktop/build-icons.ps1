# Build the native launcher icons from the original Alvis artwork.
# Run with PowerShell on Windows when the branding changes.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$drawable = Join-Path $PSScriptRoot '../mobile/android/res/drawable'
$source = [Drawing.Bitmap]::new((Join-Path $drawable 'alvis.png'))
$sizes = 16,20,24,32,40,48,64,96,128,256
$frames = @()
try {
    # Paint the tile at full resolution before downsampling so the outside
    # stays transparent and the rounded corners remain smooth at taskbar size.
    $tile = [Drawing.Bitmap]::new(1080,1080)
    $surface = [Drawing.Graphics]::FromImage($tile)
    $surface.SmoothingMode = 'AntiAlias'
    $outline = [Drawing.Drawing2D.GraphicsPath]::new()
    $diameter = 636
    $far = $tile.Width - $diameter
    $outline.AddArc(0,0,$diameter,$diameter,180,90)
    $outline.AddArc($far,0,$diameter,$diameter,270,90)
    $outline.AddArc($far,$far,$diameter,$diameter,0,90)
    $outline.AddArc(0,$far,$diameter,$diameter,90,90)
    $outline.CloseFigure()
    $brush = [Drawing.TextureBrush]::new($source)
    $brush.ScaleTransform(($tile.Width / $source.Width),($tile.Height / $source.Height))
    $surface.FillPath($brush,$outline)
    $brush.Dispose()
    $outline.Dispose()
    $surface.Dispose()
    foreach ($size in ($sizes + 432)) {
        $icon = [Drawing.Bitmap]::new($size,$size)
        $g = [Drawing.Graphics]::FromImage($icon)
        $g.InterpolationMode = 'HighQualityBicubic'
        $g.PixelOffsetMode = 'HighQuality'
        $g.DrawImage($tile,0,0,$size,$size)
        $g.Dispose()
        if ($size -eq 432) {
            $icon.Save((Join-Path $drawable 'alvis_launcher.png'), [Drawing.Imaging.ImageFormat]::Png)
        } else {
            $stream = [IO.MemoryStream]::new()
            $icon.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
            $frames += ,($stream.ToArray())
            $stream.Dispose()
        }
        $icon.Dispose()
    }
} finally {
    $source.Dispose()
    if ($tile) { $tile.Dispose() }
}

# ICONDIR and one ICONDIRENTRY per native size, followed by the PNG frames.
$file = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([int16]0)
    $writer.Write([int16]1)
    $writer.Write([int16]$sizes.Length)
    $offset = 6 + 16 * $sizes.Length
    for ($i = 0; $i -lt $sizes.Length; $i++) {
        $side = [byte]($sizes[$i] % 256)
        $writer.Write($side)
        $writer.Write($side)
        $writer.Write([int16]0)
        $writer.Write([int16]1)
        $writer.Write([int16]32)
        $writer.Write([int]$frames[$i].Length)
        $writer.Write([int]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
    $writer.Flush()
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'Alvis.ico'),$file.ToArray())
} finally {
    $writer.Dispose()
    $file.Dispose()
}
