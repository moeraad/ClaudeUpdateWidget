# Regenerates app.ico and icon.png from the geometry below (256 x 256 design grid).
# Keep icon.svg in step if you change the shapes or colours.
Add-Type -AssemblyName PresentationCore, WindowsBase

function New-Brush($hex) {
    [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($hex))
}

function New-RoundPen($hex, $width) {
    $pen = [Windows.Media.Pen]::new((New-Brush $hex), $width)
    $pen.StartLineCap = $pen.EndLineCap = 'Round'
    $pen.LineJoin = 'Round'
    $pen
}

function New-IconPng([int]$size) {
    # Small sizes get heavier strokes and no faint track, so they stay legible.
    $small = $size -le 24
    $stroke = if ($small) { 30 } else { 22 }

    $visual = [Windows.Media.DrawingVisual]::new()
    $dc = $visual.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size / 256, $size / 256))

    $dc.DrawRoundedRectangle((New-Brush '#211F1C'), $null, [Windows.Rect]::new(8, 8, 240, 240), 56, 56)
    if (-not $small) {
        $dc.DrawEllipse($null, (New-RoundPen '#3A3733' $stroke), [Windows.Point]::new(128, 128), 82, 82)
    }

    # Three quarters of a progress ring, clockwise from the top.
    $arc = [Windows.Media.Geometry]::Parse('M 128,46 A 82,82 0 1 1 46,128')
    $dc.DrawGeometry($null, (New-RoundPen '#D97757' $stroke), $arc)

    $arrow = [Windows.Media.Geometry]::Parse('M 128,86 L 128,166 M 96,136 L 128,168 L 160,136')
    $dc.DrawGeometry($null, (New-RoundPen '#F2EFEA' $stroke), $arrow)

    $dc.Pop()
    $dc.Close()

    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, 'Pbgra32')
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    , $stream.ToArray()
}

$sizes = 16, 20, 24, 32, 48, 64, 128, 256
$images = foreach ($size in $sizes) { , (New-IconPng $size) }

# ICO container with PNG-compressed entries.
$out = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($out)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dimension = [byte]($sizes[$i] % 256)   # 0 means 256
    $writer.Write($dimension); $writer.Write($dimension)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
$writer.Flush()

[IO.File]::WriteAllBytes("$PSScriptRoot\app.ico", $out.ToArray())
[IO.File]::WriteAllBytes("$PSScriptRoot\icon.png", (New-IconPng 512))
"Wrote app.ico ($($sizes -join ', ') px) and icon.png"
