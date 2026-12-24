# Generate a true multi-resolution app icon from the same three layers used in the title bar.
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
            @{ Color = '#2752CB'; Coordinates = @(1,22, 5,19.6, 16,26.2, 27,19.6, 31,22, 16,31) },
            @{ Color = '#2D85FA'; Coordinates = @(1,16, 5,13.6, 16,20.2, 27,13.6, 31,16, 16,25) },
            @{ Color = '#65BDFF'; Coordinates = @(1,10, 16,1, 31,10, 16,19) }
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
