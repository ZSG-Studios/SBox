param([string]$Old, [string]$New, [string]$OutFile, [int]$Box = 52, [string]$Bg = '#1b1f27', [string]$Plate = '#2a303b', [int]$Scale = 1)
# Before/after sheet: each weapon at hotbar size (Box px wide, 2:1 art scaled by width onto a plate), old row above new row.
Add-Type -AssemblyName System.Drawing
$names = Get-ChildItem $New -Filter *.png | ForEach-Object { $_.BaseName }
$cell = 96; $pad = 12
$W = $pad + $names.Count * ($cell + $pad); $H = 2 * ($cell + 28) + 3 * $pad
$bmp = New-Object System.Drawing.Bitmap $W, $H
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
$g.Clear([System.Drawing.ColorTranslator]::FromHtml($Bg))
$plateBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($Plate))
$font = New-Object System.Drawing.Font 'Segoe UI', 7.5
$white = [System.Drawing.Brushes]::Gainsboro
$rows = @(@{Dir=$Old; Label='before'}, @{Dir=$New; Label='after'})
for ($r = 0; $r -lt 2; $r++) {
  $y = $pad + $r * ($cell + 28 + $pad)
  for ($i = 0; $i -lt $names.Count; $i++) {
    $x = $pad + $i * ($cell + $pad)
    $g.FillRectangle($plateBrush, $x + ($cell - 64)/2, $y + ($cell - 64)/2, 64, 64)
    $p = Join-Path $rows[$r].Dir ($names[$i] + '.png')
    if (Test-Path $p) {
      $img = [System.Drawing.Image]::FromFile($p)
      $iw = $Box; $ih = [int]($Box * $img.Height / $img.Width)
      $g.DrawImage($img, [int]($x + ($cell - $iw)/2), [int]($y + ($cell - $ih)/2), $iw, $ih); $img.Dispose()
    }
    $label = $names[$i] -replace '_icon$',''
    $g.DrawString("$label", $font, $white, $x, $y + $cell + 2)
  }
}
$g.Dispose()
if ($Scale -gt 1) { $big = New-Object System.Drawing.Bitmap $bmp, ($W*$Scale), ($H*$Scale); $bmp.Dispose(); $bmp = $big }
$bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
Write-Output "$OutFile $W x $H"
