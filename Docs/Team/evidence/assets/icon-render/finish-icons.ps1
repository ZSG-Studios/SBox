param([string]$In, [string]$Out, [string]$Sheet, [switch]$Rim)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class Px {
  public static int[] Read(Bitmap b){ var r=new Rectangle(0,0,b.Width,b.Height); var d=b.LockBits(r,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb); var a=new int[b.Width*b.Height]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); return a; }
  public static Bitmap Make(int w,int h,int[] a){ var b=new Bitmap(w,h,PixelFormat.Format32bppArgb); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb); Marshal.Copy(a,0,d.Scan0,a.Length); b.UnlockBits(d); return b; }
  public static Rectangle Bbox(Bitmap b, int thr){ var a=Read(b); int x0=b.Width,y0=b.Height,x1=-1,y1=-1; for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){ if(((a[y*b.Width+x]>>24)&255)>thr){ if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y; } } return x1<0?Rectangle.Empty:Rectangle.FromLTRB(x0,y0,x1+1,y1+1); }
  // Brighten (lift mids so dark metal reads on dark plates) and add a soft light rim outside the shape.
  public static Bitmap Finish(Bitmap src, bool rim, int rimPx, int rimAlpha, float lift){
    int w=src.Width,h=src.Height; var a=Read(src); var o=new int[a.Length];
    for(int i=0;i<a.Length;i++){ int A=(a[i]>>24)&255; int R=(a[i]>>16)&255,G=(a[i]>>8)&255,B=a[i]&255;
      R=(int)(255*Math.Pow(R/255.0,lift)); G=(int)(255*Math.Pow(G/255.0,lift)); B=(int)(255*Math.Pow(B/255.0,lift));
      o[i]=(A<<24)|(R<<16)|(G<<8)|B; }
    if(!rim) return Make(w,h,o);
    // dilate alpha by rimPx (disc), rim colour light grey.
    var dil=new int[a.Length];
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){ int m=0; for(int dy=-rimPx;dy<=rimPx&&m<255;dy++){int yy=y+dy; if(yy<0||yy>=h)continue; for(int dx=-rimPx;dx<=rimPx;dx++){ if(dx*dx+dy*dy>rimPx*rimPx)continue; int xx=x+dx; if(xx<0||xx>=w)continue; int A=(a[yy*w+xx]>>24)&255; if(A>m){m=A; if(m==255)break;} } } dil[y*w+x]=m*rimAlpha/255; }
    for(int i=0;i<o.Length;i++){ int A=(o[i]>>24)&255; int RA=dil[i]; if(RA<=A) continue;
      // composite object over rim
      double fa=A/255.0, ra=RA/255.0; double outA=fa+ra*(1-fa); int rc=225;
      int R=(o[i]>>16)&255,G=(o[i]>>8)&255,B=o[i]&255;
      R=(int)((R*fa+rc*ra*(1-fa))/outA); G=(int)((G*fa+rc*ra*(1-fa))/outA); B=(int)((B*fa+rc*ra*(1-fa))/outA);
      o[i]=((int)(outA*255)<<24)|(R<<16)|(G<<8)|B; }
    return Make(w,h,o);
  }
}
"@
New-Item -ItemType Directory -Force $Out | Out-Null
$files = Get-ChildItem $In -Filter *.raw.png
foreach ($f in $files) {
  $name = $f.Name -replace '\.raw\.png$',''
  $src = [System.Drawing.Bitmap]::FromFile($f.FullName)
  if ($name -eq "crowbar_icon") { $src.RotateFlip("Rotate270FlipNone") }
  $bb = [Px]::Bbox($src, 8)
  if ($bb.IsEmpty) { Write-Output "$name EMPTY"; $src.Dispose(); continue }
  # Fit into 512x256 leaving 16px margin (rim needs room).
  $W=512; $H=256; $m=18
  $s = [Math]::Min(($W-2*$m)/$bb.Width, ($H-2*$m)/$bb.Height)
  $dw=[int]($bb.Width*$s); $dh=[int]($bb.Height*$s)
  $dst = New-Object System.Drawing.Bitmap $W,$H,([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g=[System.Drawing.Graphics]::FromImage($dst); $g.InterpolationMode='HighQualityBicubic'; $g.PixelOffsetMode='HighQuality'; $g.CompositingMode='SourceOver'
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle ([int](($W-$dw)/2)),([int](($H-$dh)/2)),$dw,$dh), $bb, 'Pixel'); $g.Dispose()
  $fin = [Px]::Finish($dst, [bool]$Rim, 5, 170, 0.62)
  $fin.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
  $fill = 0; $px=[Px]::Read($fin); foreach($p in $px){ if((($p -shr 24) -band 255) -gt 128){$fill++} }
  Write-Output ("{0} bbox {1} fill {2:P0}" -f $name, $bb, ($fill/$px.Length))
  $src.Dispose(); $dst.Dispose(); $fin.Dispose()
}
