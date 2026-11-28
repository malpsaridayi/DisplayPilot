param(
    [string]$LogoPath = (Join-Path $PSScriptRoot '..\src\DisplayPilot.App\Assets\DisplayPilot-logo.png'),
    [string]$OutputPath = (Join-Path $PSScriptRoot '..\src\DisplayPilot.App\Assets\DisplayPilot.ico')
)

# Logo PNG'sinden (şeffaf arka planlı) çok boyutlu bir .ico üretir; kare tuvale orantılı sığdırılır.
Add-Type -AssemblyName System.Drawing
$logo = [System.Drawing.Bitmap]::new($LogoPath)
$frames = [System.Collections.Generic.List[byte[]]]::new()
$sizes = @(16, 24, 32, 48, 64, 128, 256)
foreach ($size in $sizes) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $scale = [math]::Min(($size * 0.96) / $logo.Width, ($size * 0.96) / $logo.Height)
        $w = $logo.Width * $scale; $h = $logo.Height * $scale
        $g.DrawImage($logo, [single](($size - $w) / 2), [single](($size - $h) / 2), [single]$w, [single]$h)
        $stream = [System.IO.MemoryStream]::new()
        $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $frames.Add($stream.ToArray())
    }
    finally { $g.Dispose(); $bitmap.Dispose() }
}
$logo.Dispose()

$output = [System.IO.MemoryStream]::new()
$writer = [System.IO.BinaryWriter]::new($output)
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $writer.Write([byte]($(if ($size -ge 256) { 0 } else { $size })))
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$frames[$i].Length); $writer.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($frame in $frames) { $writer.Write($frame) }
$writer.Flush()
[System.IO.File]::WriteAllBytes($OutputPath, $output.ToArray())
"Icon written: $OutputPath"