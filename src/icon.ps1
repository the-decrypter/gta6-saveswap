param([Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bitmap = [Drawing.Bitmap]::new(64, 64, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
$graphics = [Drawing.Graphics]::FromImage($bitmap)
$outline = [Drawing.Drawing2D.GraphicsPath]::new()
$fill = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(22, 92, 167))
$ink = [Drawing.Pen]::new([Drawing.Color]::FromArgb(21, 50, 44), 4.2)
$png = [IO.MemoryStream]::new()
try {
    $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $outline.AddArc(1, 1, 24, 24, 180, 90)
    $outline.AddArc(39, 1, 24, 24, 270, 90)
    $outline.AddArc(39, 39, 24, 24, 0, 90)
    $outline.AddArc(1, 39, 24, 24, 90, 90)
    $outline.CloseFigure()
    $graphics.FillPath($fill, $outline)
    $ink.StartCap = $ink.EndCap = [Drawing.Drawing2D.LineCap]::Round
    $ink.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
    $white = [Drawing.Brushes]::White
    $graphics.FillRectangle($white, 13, 12, 9, 40)
    $graphics.FillRectangle($white, 20, 43, 25, 9)
    $graphics.FillPolygon($white, [Drawing.Point[]]@([Drawing.Point]::new(31,12), [Drawing.Point]::new(52,24), [Drawing.Point]::new(31,36)))
    $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
    $writer = [IO.BinaryWriter]::new([IO.File]::Open($Output, [IO.FileMode]::Create))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]1)
        $writer.Write([byte]64)
        $writer.Write([byte]64)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$png.Length)
        $writer.Write([uint32]22)
        $writer.Write($png.ToArray())
    } finally { $writer.Dispose() }
} finally {
    $png.Dispose()
    $ink.Dispose()
    $fill.Dispose()
    $outline.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}
