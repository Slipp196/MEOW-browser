$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'baner-glavnaya.jpg'
$target = Join-Path $root 'assets/brand/MeowBanner.jpg'
if (-not (Test-Path -LiteralPath $source)) { return }
$image = [System.Drawing.Image]::FromFile($source)
try {
    $bitmap = [System.Drawing.Bitmap]::new($image.Width, $image.Height)
    try {
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try { $graphics.DrawImage($image, 0, 0, $image.Width, $image.Height) }
        finally { $graphics.Dispose() }
        $codec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
        $parameters = [System.Drawing.Imaging.EncoderParameters]::new(1)
        try {
            $parameters.Param[0] = [System.Drawing.Imaging.EncoderParameter]::new([System.Drawing.Imaging.Encoder]::Quality, [long]92)
            $bitmap.Save($target, $codec, $parameters)
        } finally { $parameters.Dispose() }
    } finally { $bitmap.Dispose() }
} finally { $image.Dispose() }
