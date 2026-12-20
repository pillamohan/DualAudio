$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Drawing
$stream=[IO.File]::Create((Join-Path $PSScriptRoot "..\src\DualAudio.ico"))
$writer=[IO.BinaryWriter]::new($stream)
$sizes=16,24,32,48,64,128,256
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset=6+16*$sizes.Count
$images=@()
foreach ($size in $sizes) {
    $image=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($image)
    $g.SmoothingMode="AntiAlias"
    $g.ScaleTransform(($size/64.0),($size/64.0))
    $brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(54,89,222))
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(0,0,30,30,180,90)
    $path.AddArc(34,0,30,30,270,90)
    $path.AddArc(34,34,30,30,0,90)
    $path.AddArc(0,34,30,30,90,90)
    $path.CloseFigure()
    $g.FillPath($brush,$path)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,5)
    $pen.StartCap="Round"
    $pen.EndCap="Round"
    $i=0
    foreach ($h in 5,13,20,10,5) {
        $g.DrawLine($pen,(14+9*$i),(32-$h),(14+9*$i),(32+$h))
        $i++
    }
    $ms=[IO.MemoryStream]::new()
    $image.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $bytes=$ms.ToArray()
    $images+=,$bytes
    $writer.Write([byte]($size%256))
    $writer.Write([byte]($size%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([int]$bytes.Length)
    $writer.Write([int]$offset)
    $offset+=$bytes.Length
    $g.Dispose()
    $brush.Dispose()
    $pen.Dispose()
    $path.Dispose()
    $image.Dispose()
    $ms.Dispose()
}
foreach($bytes in $images){$writer.Write([byte[]]$bytes)}
$writer.Dispose()