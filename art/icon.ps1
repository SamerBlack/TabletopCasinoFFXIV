# Makes the icon from the renderer test's own picture of the wheel. Run the tests first, then:
#   powershell -NoProfile -ExecutionPolicy Bypass -File art/icon.ps1
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
$wheel = [Drawing.Image]::FromFile("$root\tests\bin\Debug\net10.0-windows\wheel.bmp")
$icon = New-Object Drawing.Bitmap 512, 512
$g = [Drawing.Graphics]::FromImage($icon)
$g.SmoothingMode = 'AntiAlias'
$g.InterpolationMode = 'HighQualityBicubic'
$scale = 512 / 372
$brush = New-Object Drawing.TextureBrush $wheel
$brush.TranslateTransform(-294 * $scale, -84 * $scale)
$brush.ScaleTransform($scale, $scale)
$corner = 192
$path = New-Object Drawing.Drawing2D.GraphicsPath
$path.AddArc(0, 0, $corner, $corner, 180, 90)
$path.AddArc(511 - $corner, 0, $corner, $corner, 270, 90)
$path.AddArc(511 - $corner, 511 - $corner, $corner, $corner, 0, 90)
$path.AddArc(0, 511 - $corner, $corner, $corner, 90, 90)
$path.CloseFigure()
$g.FillPath($brush, $path)
$icon.Save("$root\TabletopCasino\images\icon.png", [Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $icon.Dispose(); $wheel.Dispose()
