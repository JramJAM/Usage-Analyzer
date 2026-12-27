# Recreate the Windows and in-app icons from the same paths with PowerShell on Windows.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $PSScriptRoot '../assets'
$bitmap = [Drawing.Bitmap]::new(256, 256)
$g = [Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.ScaleTransform(4,4)
$rect = [Drawing.RectangleF]::new(0,0,64,64)
$blue = [Drawing.Drawing2D.LinearGradientBrush]::new($rect,[Drawing.Color]::FromArgb(64,159,255),[Drawing.Color]::FromArgb(40,65,192),55.0)
$tile = [Drawing.Drawing2D.GraphicsPath]::new()
$tile.AddArc(1,1,28,28,180,90)
$tile.AddArc(35,1,28,28,270,90)
$tile.AddArc(35,35,28,28,0,90)
$tile.AddArc(1,35,28,28,90,90)
$tile.CloseFigure()
$g.FillPath($blue,$tile)
$mint = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(113,249,217))
foreach ($bar in @(@(13,34,16),@(27,14,36),@(41,25,25))) {
    $x,$y,$h = $bar
    $brush = if ($x -eq 27) { $mint } else { [Drawing.Brushes]::White }
    $g.FillRectangle($brush, $x, ($y+4), 10, ($h-8))
    $g.FillEllipse($brush,$x,($y-1),10,10)
    $g.FillEllipse($brush,$x,($y+$h-10),10,10)
}
$buffer = [IO.MemoryStream]::new()
$bitmap.Save($buffer, [Drawing.Imaging.ImageFormat]::Png)
$png = $buffer.ToArray()
[IO.File]::WriteAllBytes((Join-Path $assets 'usage.png'),$png)
$ico = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $assets 'usage.ico')))
$ico.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
$ico.Write([int]$png.Length)
$ico.Write([int]22)
$ico.Write($png)
$ico.Dispose()
foreach ($item in @($g,$bitmap,$buffer,$tile,$blue,$mint)) { $item.Dispose() }
