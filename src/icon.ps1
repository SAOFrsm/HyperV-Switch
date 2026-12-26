# Multi-resolution Delta mark matching the title bar.
param([Parameter(Mandatory=$true)][string]$Path)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$sizes = @(16,20,24,32,40,48,64,128,256)
$frames = New-Object 'System.Collections.Generic.List[byte[]]'
foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $buffer = [IO.MemoryStream]::new()
    try {
        $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
        $g.ScaleTransform(($size / 32.0), ($size / 32.0))
        $layers = @(
            @{ Color = '#0A2722'; Coordinates = @(0,8, 8,0, 32,0, 32,24, 24,32, 0,32) },
            @{ Color = '#66FFB9'; Coordinates = @(4,24, 15,5, 19,5, 8,24) },
            @{ Color = '#41EC97'; Coordinates = @(11,24, 19,10, 28,24, 23,24, 19,18, 16,24) }
        )
        foreach ($layer in $layers) {
            $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($layer.Color))
            try {
                $v = $layer.Coordinates
                [Drawing.PointF[]]$points = for ($i=0; $i -lt $v.Length; $i+=2) { [Drawing.PointF]::new($v[$i],$v[$i+1]) }
                $g.FillPolygon($brush, $points)
            } finally { $brush.Dispose() }
        }
        $bitmap.Save($buffer, [Drawing.Imaging.ImageFormat]::Png)
        $frames.Add($buffer.ToArray())
    } finally { $g.Dispose(); $bitmap.Dispose(); $buffer.Dispose() }
}
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + 16 * $sizes.Length
    for ($i = 0; $i -lt $sizes.Length; $i++) {
        $dimension = [byte]($sizes[$i] % 256)
        $writer.Write($dimension); $writer.Write($dimension)
        $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
        $offset += $frames[$i].Length
    }
    foreach ($frame in $frames) { $writer.Write($frame) }
    $writer.Flush()
    $bytes = $stream.ToArray()
    if (-not [IO.File]::Exists($Path) -or
        [Convert]::ToBase64String([IO.File]::ReadAllBytes($Path)) -ne [Convert]::ToBase64String($bytes)) {
        [IO.File]::WriteAllBytes($Path, $bytes)
    }
} finally { $writer.Dispose(); $stream.Dispose() }
