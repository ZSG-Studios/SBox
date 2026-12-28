# Rebuild the Downtown Trust wall terminal. All dimensions are inches. X faces the street, Z is up.
# Local art only. This exports source, leaving asset compilation to the editor.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = $PSScriptRoot
$inv = [Globalization.CultureInfo]::InvariantCulture
$random = [Random]::new(1249)
# Each UV cell has an eight pixel gutter. A satin finish keeps the fascia readable outdoors.
$paints = @(
 '262421 68 32','171917 72 8','C6B99E 57 18','B59050 40 72',
 '38403F 59 46','2D4240 48 31','786A56 49 55','B8AC98 36 63',
 '161415 22 8','928878 50 43','D7C392 40 34','639F7A 34 12',
 '1D302F 58 24','594D40 62 27','DFD1B6 48 22','514E45 60 35'
)
$size=2048
$cell=512
function Ink($hex){[Drawing.ColorTranslator]::FromHtml('#'+$hex)}
function Brush($hex){[Drawing.SolidBrush]::new((Ink $hex))}
function Label($index,$caption,$font,$px,$y,$colour,$strong=$false){
    $style = if($strong){[Drawing.FontStyle]::Bold}else{[Drawing.FontStyle]::Regular}
    $type=[Drawing.Font]::new($font,[single]$px,$style,[Drawing.GraphicsUnit]::Pixel)
    $fmt=[Drawing.StringFormat]::new()
    $fmt.Alignment='Center'; $fmt.LineAlignment='Center'
    $br=Brush $colour
    $at=[Drawing.PointF]::new(($index%4)*512+256,[math]::Floor($index/4)*512+$y)
    $g.DrawString($caption,$type,$br,$at,$fmt)
    $br.Dispose(); $type.Dispose(); $fmt.Dispose()
}
foreach($kind in 'color','roughness','metalness'){
    $bmp=[Drawing.Bitmap]::new($size,$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.TextRenderingHint='AntiAliasGridFit'
    for($i=0;$i -lt 16;$i++){
        $x=($i%4)*512; $y=[Math]::Floor($i/4)*512
        $paint=$paints[$i].Split(' ')
        if($kind -eq 'color'){$c=Ink $paint[0]}
        else{
            $channel=if($kind -eq 'roughness'){1}else{2}
            $v=[int]([double]$paint[$channel]*2.55)
            $c=[Drawing.Color]::FromArgb($v,$v,$v)
        }
        $br=[Drawing.SolidBrush]::new($c); $g.FillRectangle($br,$x,$y,512,512); $br.Dispose()
        if($kind -eq 'metalness'){continue}
        # Fine rolling marks, sparse scratches and a worn lower edge.
        foreach($light in 0,255){
            $alpha=if($kind -eq 'roughness'){22}elseif($i -in 4,13){10}else{5}
            $pen=[Drawing.Pen]::new([Drawing.Color]::FromArgb($alpha,$light,$light,$light))
            for($j=0;$j -lt 1600;$j++){
                $u=$random.Next(504);$v=$random.Next(504)
                $len=$random.Next(3,112)
                if($i -in 4,13){$g.DrawLine($pen,$x+$u,$y+$v,$x+$u,$y+[Math]::Min(509,$v+$len))}
                else{$g.DrawLine($pen,$x+$u,$y+$v,$x+[Math]::Min(509,$u+$len),$y+$v)}
            }
            $pen.Dispose()
        }
        if($kind -eq 'color'){
            $tint=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Rectangle]::new($x,$y,512,512),[Drawing.Color]::FromArgb(15,255,247,215),[Drawing.Color]::FromArgb(38,15,11,6),90.0)
            $g.FillRectangle($tint,$x,$y,512,512);$tint.Dispose()
            $grit=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(32,26,21,16))
            for($n=0;$n -lt 3200;$n++){
                $g.FillRectangle($grit,$x+$random.Next(510),$y+508-[int](500*[Math]::Pow($random.NextDouble(),3)),1,2)
            }
            $grit.Dispose()
        }
    }
    if($kind -eq 'color'){
        # Painted transom, standby glass, service legends, and a small enamel serial plate.
        Label 12 'DOWNTOWN   TRUST' 'Georgia' 39 256 'F4DFAD' $true
        # Recess shadow falls across the glass, with a reflected edge along the sill.
        for($k=0;$k -lt 68;$k++){
            $shade=[Drawing.Pen]::new([Drawing.Color]::FromArgb([int](156*(1-$k/68)),0,5,6))
            $g.DrawLine($shade,0,(1035+$k),511,(1035+$k))
            $g.DrawLine($shade,(11+$k),1024,(11+$k),1535)
            $shade.Dispose()
        }
        $stripe=Brush 'FF972E'
        $g.FillRectangle($stripe,91,1188,8,111)
        $stripe.Dispose()
        Label 8 'ATM' 'Arial' 121 220 'FFF6E8' $true
        Label 8 'Press Use' 'Arial' 38 342 'D1C8BF' $true
        Label 9 'C A S H' 'Arial' 67 256 '231E18' $true
        Label 10 'CARD' 'Arial' 98 256 '29251A' $true
        Label 15 'DT   /   042' 'Consolas' 53 256 'E8DDC2' $true
    }
    $g.Dispose()
    $bmp.Save((Join-Path $root "atm_$kind.png"),[Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
}
# Extrude a rectangular outline on the YZ plane. A second ring forms the bevel.
$sb=[Text.StringBuilder]::new()
[void]$sb.AppendLine("mtllib atm.mtl")
[void]$sb.AppendLine("usemtl atm")
$script:vi=0
function Face($a,$b,$c,$d,$mat,$front=$false){
    $idx=$script:vi
    $us=($mat%4)*512+12; $vs=[Math]::Floor($mat/4)*512+12
    $uv=@(@(0,1),@(1,1),@(1,0),@(0,0))
    if($front -and $mat -in 9,10,12,15){
        $span=if($mat -eq 12){0.153}elseif($mat -eq 10){0.34}else{0.24}
        $vs+=244*(1-$span)
        for($k=0;$k -lt 4;$k++){$uv[$k][1]*=$span}
    }
    $j=0
    foreach($p in @($a,$b,$c,$d)){
        [void]$sb.AppendLine([string]::Format($inv,'v {0:0.####} {1:0.####} {2:0.####}',$p[1],$p[2],$p[0]))
        $u=($us+488*$uv[$j][0])/2048; $v=1-($vs+488*$uv[$j][1])/2048
        [void]$sb.AppendLine([string]::Format($inv,'vt {0:0.######} {1:0.######}',$u,$v))
        $j++
    }
    # Keep machined edges sharp even when the importer welds neighbouring vertices.
    $u=@(($b[0]-$a[0]),($b[1]-$a[1]),($b[2]-$a[2]))
    $v=@(($c[0]-$a[0]),($c[1]-$a[1]),($c[2]-$a[2]))
    $nx=$u[1]*$v[2]-$u[2]*$v[1]; $ny=$u[2]*$v[0]-$u[0]*$v[2]; $nz=$u[0]*$v[1]-$u[1]*$v[0]
    $len=[Math]::Sqrt($nx*$nx+$ny*$ny+$nz*$nz)
    if($len -lt 1e-9){throw 'Degenerate ATM face'}
    [void]$sb.AppendLine([string]::Format($inv,'vn {0:0.######} {1:0.######} {2:0.######}',($ny/$len),($nz/$len),($nx/$len)))
    $normal=1+$idx/4
    [void]$sb.AppendLine(('f {0}/{0}/{3} {1}/{1}/{3} {2}/{2}/{3}' -f ($idx+1),($idx+2),($idx+3),$normal))
    [void]$sb.AppendLine(('f {0}/{0}/{3} {1}/{1}/{3} {2}/{2}/{3}' -f ($idx+1),($idx+3),($idx+4),$normal))
    $script:vi+=4
}
function Block($name,[double]$back,[double]$x,[double]$y,[double]$z,[double]$w,[double]$h,$mat,[double]$bevel=0.04,$label=-1){
    [void]$sb.AppendLine("o $name")
    [void]$sb.AppendLine("usemtl atm")
    $b=[Math]::Min($bevel,[Math]::Min(($x-$back)*0.6,[Math]::Min($h,$w)*0.3))
    $lo=$y-$w/2; $hi=$y+$w/2; $bot=$z-$h/2; $top=$z+$h/2
    $sides=@(@($back,$lo,$bot),@($back,$hi,$bot),@($back,$hi,$top),@($back,$lo,$top))
    $rim=@(@(($x-$b),$lo,$bot),@(($x-$b),$hi,$bot),@(($x-$b),$hi,$top),@(($x-$b),$lo,$top))
    $face=@(@($x,($lo+$b),($bot+$b)),@($x,($hi-$b),($bot+$b)),@($x,($hi-$b),($top-$b)),@($x,($lo+$b),($top-$b)))
    Face $sides[3] $sides[2] $sides[1] $sides[0] $mat
    for($i=0;$i -lt 4;$i++){
        $next=($i+1)%4
        Face $sides[$i] $sides[$next] $rim[$next] $rim[$i] $mat
        if($b -gt 0){Face $rim[$i] $rim[$next] $face[$next] $face[$i] $mat}
    }
    if($label -lt 0){$label=$mat}
    Face $face[0] $face[1] $face[2] $face[3] $label $true
}
# A nearly flat frustum. The deep-looking reveal is a band of raking light,
# dark overhead return and two side gradients, all within 0.6 inches.
function Reveal($name,[double]$x,[double]$y,[double]$z,[double]$w,[double]$h,[double]$depth,[double]$lip){
    [void]$sb.AppendLine("o $name")
    [void]$sb.AppendLine("usemtl atm")
    $a=$w/2; $b=$h/2
    $ring=@(@($x,($y-$a),($z-$b)),@($x,($y+$a),($z-$b)),@($x,($y+$a),($z+$b)),@($x,($y-$a),($z+$b)))
    $x-=$depth; $a-=$lip; $b-=$lip
    $inner=@(@($x,($y-$a),($z-$b)),@($x,($y+$a),($z-$b)),@($x,($y+$a),($z+$b)),@($x,($y-$a),($z+$b)))
    # Return the rim to the backing plate so neither opening exposes thin air from the side.
    $outer=foreach($p in $ring){ ,@(($x-.12),$p[1],$p[2]) }
    $rear=foreach($p in $inner){ ,@(($x-.12),$p[1],$p[2]) }
    $tone=@(7,6,0,13)
    for($i=0;$i -lt 4;$i++){
        $next=($i+1)%4
        Face $ring[$i] $ring[$next] $inner[$next] $inner[$i] $tone[$i]
        Face $outer[$i] $outer[$next] $ring[$next] $ring[$i] 0
        Face $rear[$next] $rear[$i] $inner[$i] $inner[$next] 1
        Face $outer[$next] $outer[$i] $rear[$i] $rear[$next] 1
    }
}
# Rear gasket against masonry, with an aged satin enamel flange.
Block gasket -.08 .24 0 48 32.5 36.5 1 .10
Block casting .18 .90 0 48 32 36 2 .29
Block brass .88 .95 0 48 30.95 34.95 3 .03
Block enamel .94 1.01 0 48 30.66 34.66 0 .03
Block face 1 1.09 0 48 30.22 34.25 4 .03
Block sign 1.08 1.21 0 62.57 29.9 4.42 5 .06 12
Block divider 1.09 1.32 0 60.23 29.98 .18 3
Block surround 1.08 1.39 0 49.6 29.88 20.78 1 .12
# The screen plane is at X=1.51. 24 x 18 inches, centred at Z=49.6.
Block standby 1.38 1.51 0 49.6 24.08 18.08 1 .02 8
Reveal glass 2.04 0 49.6 26.1 20.1 .55 1.05
foreach($s in -1,1){
    Block rail 1.38 2.04 ($s*13.99) 49.6 1.88 20.1 0 .10
    Block pinstripe 2.033 2.064 ($s*14.54) 49.6 .084 19.85 3 .01
    Block gasket 1.38 2.04 0 (49.6+$s*10.2) 29.84 .35 0 .06
    foreach($z in 30.57,65.43){
        Block fastener .91 1.01 ($s*15.45) $z .36 .36 6 .06
        Block slot 1 1.03 ($s*15.45) $z .245 .045 0 .01
    }
}
Block trim 1.07 1.45 0 39.06 29.9 .23 3
Block lower 1.08 1.32 0 34.98 29.95 7.82 7 .07
Block cash_label 1.30 1.37 -5.24 37.54 6.8 1.58 7 .02 9
Block bay 1.30 1.4 -5.24 34.45 17.8 4.46 1 .04
Reveal cash 2.1 -5.24 34.45 17.8 4.46 .65 .94
Block shutter 1.38 1.5 -5.24 34.89 15.6 1.48 4 .06
Block nose 1.30 2.36 -5.24 32.24 18.03 .43 6 .09
# Speaker perforations in the lower brushed plate.
foreach($s in -1,1){
    for($k=0;$k -lt 5;$k++){
        Block perforation 1.32 1.345 (-5.24+$s*(4.05+$k*.32)) 37.56 .115 .61 0 .01
    }
}
Block reader 1.32 1.58 9.28 35 9.23 6.99 0 .14
Block card_label 1.58 1.68 9.28 37.13 4.24 1.3 3 .04 10
Block light 1.56 1.92 9.28 35.35 7.85 1.6 11 .13
Block throat 1.91 2.24 9.28 35.35 7.44 1.29 0 .11
Block slit 2.2 2.26 9.28 35.35 6.25 .32 1 .02
Block serial 1.57 1.64 9.28 32.88 5.34 1.04 6 .02 15
[IO.File]::WriteAllText((Join-Path $root 'atm.obj'),$sb.ToString().Replace("`r`n","`n"),[Text.UTF8Encoding]::new($false))
