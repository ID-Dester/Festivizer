# Package the supplied PNG as Windows icon frames. The original has a black
# margin around the 1006 px tile. Keep the tile and mask its outside corners.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = 16,20,24,32,48,256
$source = [Drawing.Bitmap]::new((Join-Path $PSScriptRoot 'Festivizer.png'))
$tile = $source.Clone([Drawing.Rectangle]::new(121,123,1006,1006), [Drawing.Imaging.PixelFormat]::Format32bppArgb)
$source.Dispose()
# Only the outer edge is eligible for transparency. Preserve dark interior pixels.
foreach ($y in 0..1005) {
    $span = if ($y -lt 235 -or $y -gt 770) { 235 } else { 6 }
    foreach ($x in 0..($span-1)) {
        foreach ($column in $x,(1005-$x)) {
            if ($tile.GetPixel($column,$y).B -lt 14) {
                $tile.SetPixel($column,$y,[Drawing.Color]::Transparent)
            }
        }
    }
}
$images = foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'Half'
    # Compensate for lost highlights when the tray reduces a bulb to one pixel.
    $attributes = [Drawing.Imaging.ImageAttributes]::new()
    if ($size -eq 16) { $attributes.SetGamma(0.82) }
    $g.DrawImage($tile, [Drawing.Rectangle]::new(0,0,$size,$size), 0,0,$tile.Width,$tile.Height,
        [Drawing.GraphicsUnit]::Pixel, $attributes)
    $attributes.Dispose()
    $g.Dispose()
    $stream = [IO.MemoryStream]::new()
    $bmp.Save($stream,[Drawing.Imaging.ImageFormat]::Png)
    ,$stream.ToArray()
    $stream.Dispose()
    $bmp.Dispose()
}
$tile.Dispose()
$writer = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'Festivizer.ico')))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Count)
    $offset = 6+16*$sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $writer.Write([uint16](257*($sizes[$i]%256)))
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$images[$i].Length)
        $writer.Write([int]$offset)
        $offset += $images[$i].Length
    }
    foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
} finally { $writer.Dispose() }
