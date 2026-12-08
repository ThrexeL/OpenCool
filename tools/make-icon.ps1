Add-Type -AssemblyName System.Drawing

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = [System.Collections.Generic.List[byte[]]]::new()

foreach ($size in $sizes) {
    $bmp = [System.Drawing.Bitmap]::new($size, $size)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $margin = [math]::Max(1, [math]::Round($size * 0.09))
    $brush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(45, 212, 191))
    $g.FillEllipse($brush, $margin, $margin, $size - 2 * $margin, $size - 2 * $margin)

    $pen = [System.Drawing.Pen]::new([System.Drawing.Color]::White, [math]::Max(1.2, $size * 0.075))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $arcMargin = $size * 0.28
    $g.DrawArc($pen, $arcMargin, $arcMargin, $size - 2 * $arcMargin, $size - 2 * $arcMargin, 150, 240)
    $center = $size / 2
    $g.DrawLine($pen, $center, $center, $center + $size * 0.20, $center - $size * 0.20)

    $hole = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::White)
    $g.FillEllipse($hole, $center - $size * 0.055, $center - $size * 0.055, $size * 0.11, $size * 0.11)

    $g.Dispose()
    $memory = [System.IO.MemoryStream]::new()
    $bmp.Save($memory, [System.Drawing.Imaging.ImageFormat]::Png)
    $images.Add($memory.ToArray())
    $memory.Dispose()
    $bmp.Dispose()
}

$count = $images.Count
$offset = 6 + 16 * $count
$bytes = [System.Collections.Generic.List[byte]]::new()
$bytes.AddRange([byte[]](0, 0, 1, 0, [byte]($count -band 0xFF), [byte](($count -shr 8) -band 0xFF)))
for ($i = 0; $i -lt $count; $i++) {
    $size = $sizes[$i]
    $data = $images[$i]
    $dimension = if ($size -ge 256) { 0 } else { $size }
    $bytes.AddRange([byte[]]($dimension, $dimension, 0, 0))
    $bytes.AddRange([BitConverter]::GetBytes([uint16]1))
    $bytes.AddRange([BitConverter]::GetBytes([uint16]32))
    $bytes.AddRange([BitConverter]::GetBytes([uint32]$data.Length))
    $bytes.AddRange([BitConverter]::GetBytes([uint32]$offset))
    $offset += $data.Length
}
foreach ($data in $images) { $bytes.AddRange($data) }

New-Item -ItemType Directory -Force assets | Out-Null
[System.IO.File]::WriteAllBytes((Join-Path (Get-Location) 'assets\opencool.ico'), $bytes.ToArray())
"wrote assets/opencool.ico: $($bytes.Count) bytes, $count images ($($sizes -join ', '))"
