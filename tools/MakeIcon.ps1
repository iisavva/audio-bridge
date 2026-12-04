# Regenerates AudioBridge.ico from the drawing code in Theme.cs (AppIcon.Paint).
# Needs an already built AudioBridge.exe; run build.ps1 again afterwards to embed the result.
param([string] $Exe, [string] $OutputPath)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Exe) { $Exe = Join-Path $root 'AudioBridge.exe' }
if (-not $OutputPath) { $OutputPath = Join-Path $root 'AudioBridge.ico' }
Add-Type -AssemblyName System.Drawing

# Load from bytes so the EXE stays unlocked for the next build.
$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$paint = $assembly.GetType('AudioBridge.AppIcon').GetMethod('Paint')
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$images = @()
foreach ($n in $sizes) {
    $bitmap = New-Object Drawing.Bitmap $n, $n, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([Drawing.Color]::Transparent)
    [object[]] $arguments = New-Object object[] 2
    $arguments[0] = $graphics
    $arguments[1] = [Drawing.RectangleF]::FromLTRB(0, 0, $n, $n)
    $paint.Invoke($null, $arguments)
    $graphics.Dispose()
    $stream = New-Object IO.MemoryStream
    if ($n -ge 256) {
        # Large entry is stored as PNG, the usual layout for Windows icons.
        $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    } else {
        # Small entries are classic 32-bit DIBs: header, bottom-up BGRA rows, empty AND mask.
        $data = $bitmap.LockBits((New-Object Drawing.Rectangle 0, 0, $n, $n), [Drawing.Imaging.ImageLockMode]::ReadOnly, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $pixels = New-Object byte[] ($data.Stride * $n)
        [Runtime.InteropServices.Marshal]::Copy($data.Scan0, $pixels, 0, $pixels.Length)
        $bitmap.UnlockBits($data)
        $writer = New-Object IO.BinaryWriter $stream
        $maskRow = [int]([Math]::Ceiling($n / 32.0) * 4)
        $writer.Write([uint32]40); $writer.Write([int32]$n); $writer.Write([int32]($n * 2))
        $writer.Write([uint16]1); $writer.Write([uint16]32); $writer.Write([uint32]0)
        $writer.Write([uint32]($n * $n * 4 + $maskRow * $n))
        $writer.Write([int32]0); $writer.Write([int32]0); $writer.Write([uint32]0); $writer.Write([uint32]0)
        for ($y = $n - 1; $y -ge 0; $y--) { $writer.Write($pixels, $y * $data.Stride, $n * 4) }
        $writer.Write((New-Object byte[] ($maskRow * $n)))
        $writer.Flush()
    }
    $bitmap.Dispose()
    $images += , $stream.ToArray()
}

$out = New-Object IO.MemoryStream
$file = New-Object IO.BinaryWriter $out
$file.Write([uint16]0); $file.Write([uint16]1); $file.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $file.Write([byte]$side); $file.Write([byte]$side); $file.Write([byte]0); $file.Write([byte]0)
    $file.Write([uint16]1); $file.Write([uint16]32); $file.Write([uint32]$images[$i].Length); $file.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $file.Write($image) }
$file.Flush()
[IO.File]::WriteAllBytes($OutputPath, $out.ToArray())
Write-Output "Icon: $OutputPath"
