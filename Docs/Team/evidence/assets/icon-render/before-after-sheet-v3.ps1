param([string]$Old, [string]$New, [string]$OutFile, [int]$Box = 64, [string]$Bg = '#161415', [string]$Plate = '#373032', [string]$Ink = '#FFF6E8', [int]$Scale = 1)
# Before/after sheet: each icon fitted (contain) into a square Box px plate, old row above new row.
Add-Type -AssemblyName System.Drawing
$names = Get-ChildItem $New -Filter *.png | ForEach-Object { $_.BaseName }
$cell = $Box + 20; $pad = 12
$SW = $pad + $names.Count * ($cell + $pad); $SH = 2 * ($cell + 22) + 3 * $pad
$bmp = New-Object System.Drawing.Bitmap $SW, $SH
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'; $g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.ColorTranslator]::FromHtml($Bg))
$plateBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($Plate))
$inkBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($Ink))
$font = New-Object System.Drawing.Font 'Segoe UI', 7.5
$dirs = @($Old, $New)
for ($r = 0; $r -lt 2; $r++) {
  $y = $pad + $r * ($cell + 22 + $pad)
  for ($i = 0; $i -lt $names.Count; $i++) {
    $x = $pad + $i * ($cell + $pad); $px = $x + 10; $py = $y + 10
    $g.FillRectangle($plateBrush, $px, $py, $Box, $Box)
    $p = Join-Path $dirs[$r] ($names[$i] + '.png')
    if (Test-Path $p) {
      $img = [System.Drawing.Image]::FromFile($p)
      $fit = [Math]::Min($Box / $img.Width, $Box / $img.Height)
      $iw = [int]($img.Width * $fit); $ih = [int]($img.Height * $fit)
      $g.DrawImage($img, [int]($px + ($Box - $iw)/2), [int]($py + ($Box - $ih)/2), $iw, $ih); $img.Dispose()
    }
    $g.DrawString(($names[$i] -replace '_icon$',''), $font, $inkBrush, [float]$x, [float]($y + $cell + 2))
  }
}
$g.Dispose()
if ($Scale -gt 1) { $big = New-Object System.Drawing.Bitmap $bmp, ($SW*$Scale), ($SH*$Scale); $bmp.Dispose(); $bmp = $big }
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
Write-Output "$OutFile"
