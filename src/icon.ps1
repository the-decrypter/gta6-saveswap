param(
    [Parameter(Mandatory)][string]$Output,
    [string]$SourceLogo = (Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\logo.png')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 24, 32, 48, 64, 256)
$frames = New-Object System.Collections.Generic.List[byte[]]
$master = if (Test-Path -LiteralPath $SourceLogo) { [Drawing.Image]::FromFile($SourceLogo) } else { $null }

try {
    foreach ($sz in $sizes) {
        $bmp = [Drawing.Bitmap]::new($sz, $sz, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [Drawing.Graphics]::FromImage($bmp)
        $ms = [IO.MemoryStream]::new()
        try {
            $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::HighQuality
            $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
            $g.Clear([Drawing.Color]::Transparent)

            if ($null -ne $master) {
                $g.DrawImage($master, 0, 0, $sz, $sz)
            } else {
                $r = [Math]::Max(3, [int]($sz * 0.22))
                $path = [Drawing.Drawing2D.GraphicsPath]::new()
                $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
                $path.AddArc($sz - $r * 2, 0, $r * 2, $r * 2, 270, 90)
                $path.AddArc($sz - $r * 2, $sz - $r * 2, $r * 2, $r * 2, 0, 90)
                $path.AddArc(0, $sz - $r * 2, $r * 2, $r * 2, 90, 90)
                $path.CloseFigure()
                $grad = [Drawing.Drawing2D.LinearGradientBrush]::new(
                    [Drawing.Rectangle]::new(0, 0, $sz, $sz),
                    [Drawing.Color]::FromArgb(25, 114, 200),
                    [Drawing.Color]::FromArgb(15, 76, 146),
                    45.0)
                $g.FillPath($grad, $path)
                $grad.Dispose()
                $path.Dispose()

                $s = $sz / 64.0
                $white = [Drawing.Brushes]::White
                $g.FillRectangle($white, [single](14 * $s), [single](13 * $s), [single](8.5 * $s), [single](38 * $s))
                $g.FillRectangle($white, [single](14 * $s), [single](42.5 * $s), [single](28 * $s), [single](8.5 * $s))
                $pts = [Drawing.PointF[]]@(
                    [Drawing.PointF]::new([single](31 * $s), [single](13 * $s)),
                    [Drawing.PointF]::new([single](51 * $s), [single](24.5 * $s)),
                    [Drawing.PointF]::new([single](31 * $s), [single](36 * $s))
                )
                $g.FillPolygon($white, $pts)
            }

            $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png)
            $frames.Add($ms.ToArray())
        } finally {
            $ms.Dispose()
            $g.Dispose()
            $bmp.Dispose()
        }
    }

    $writer = [IO.BinaryWriter]::new([IO.File]::Open($Output, [IO.FileMode]::Create))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $dim = if ($sizes[$i] -eq 256) { [byte]0 } else { [byte]$sizes[$i] }
            $data = $frames[$i]
            $writer.Write($dim)
            $writer.Write($dim)
            $writer.Write([byte]0)
            $writer.Write([byte]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([uint32]$data.Length)
            $writer.Write([uint32]$offset)
            $offset += $data.Length
        }
        foreach ($data in $frames) { $writer.Write($data) }
    } finally { $writer.Dispose() }
} finally {
    if ($null -ne $master) { $master.Dispose() }
}
