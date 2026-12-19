param([string]$In, [string]$Out, [double]$Target = 0.64, [double]$Margin = 0.04, [int]$Long = 512)
# Item icon v3 (user decision 2026-12-18): no outline, halo or stroke. Crops each raw render tight to the object
# with an even margin (Margin of each side's length), scales so the long side is $Long px, and lifts luminance with a
# gamma so the median solid pixel lands on $Target (keeps hue; caps at 0.96) so dark metal reads on dark plates.
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Px3 {
  public static int[] Read(Bitmap b){ var d=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb); var a=new int[b.Width*b.Height]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); return a; }
  public static Bitmap Make(int w,int h,int[] a){ var b=new Bitmap(w,h,PixelFormat.Format32bppArgb); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb); Marshal.Copy(a,0,d.Scan0,a.Length); b.UnlockBits(d); return b; }
  public static Rectangle Bbox(Bitmap b, int thr){ var a=Read(b); int x0=b.Width,y0=b.Height,x1=-1,y1=-1; for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){ if(((a[y*b.Width+x]>>24)&255)>thr){ if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y; } } return x1<0?Rectangle.Empty:Rectangle.FromLTRB(x0,y0,x1+1,y1+1); }
  public static string Lift(Bitmap src, string outPath, double target){
    var a=Read(src); var lum=new List<double>();
    for(int i=0;i<a.Length;i++){ int A=(a[i]>>24)&255; if(A<200) continue; int R=(a[i]>>16)&255,G=(a[i]>>8)&255,B=a[i]&255; lum.Add((0.2126*R+0.7152*G+0.0722*B)/255.0); }
    lum.Sort(); double med=lum.Count>0?lum[lum.Count/2]:0.5;
    double gamma = med>0.01 && med<target ? Math.Log(target)/Math.Log(med) : 1.0; gamma=Math.Max(gamma,0.35);
    var o=new int[a.Length];
    for(int i=0;i<a.Length;i++){ int A=(a[i]>>24)&255;
      double R=((a[i]>>16)&255)/255.0,G=((a[i]>>8)&255)/255.0,B=(a[i]&255)/255.0;
      double L=0.2126*R+0.7152*G+0.0722*B; double k=L>1e-4?Math.Pow(L,gamma)/L:1;
      R=Math.Min(0.96,R*k); G=Math.Min(0.96,G*k); B=Math.Min(0.96,B*k);
      o[i]=(A<<24)|((int)(R*255)<<16)|((int)(G*255)<<8)|(int)(B*255); }
    Make(src.Width,src.Height,o).Save(outPath, ImageFormat.Png);
    return String.Format("median {0:F2} gamma {1:F2}", med, gamma);
  }
}
"@
New-Item -ItemType Directory -Force $Out | Out-Null
foreach ($f in Get-ChildItem $In -Filter *.raw.png) {
  $name = $f.Name -replace '\.raw\.png$',''
  $src = [System.Drawing.Bitmap]::FromFile($f.FullName)
  if ($name -eq 'crowbar_icon') { $src.RotateFlip('Rotate270FlipNone') }
  $bb = [Px3]::Bbox($src, 8)
  $s = $Long / ([Math]::Max($bb.Width, $bb.Height) * (1 + 2*$Margin))
  $ow = [int][Math]::Round($bb.Width * $s); $oh = [int][Math]::Round($bb.Height * $s)
  $W = [int][Math]::Round($ow * (1 + 2*$Margin)); $H = [int][Math]::Round($oh * (1 + 2*$Margin))
  $dst = New-Object System.Drawing.Bitmap $W,$H,([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g=[System.Drawing.Graphics]::FromImage($dst); $g.InterpolationMode='HighQualityBicubic'; $g.PixelOffsetMode='HighQuality'
  $g.DrawImage($src, (New-Object System.Drawing.Rectangle ([int](($W-$ow)/2)),([int](($H-$oh)/2)),$ow,$oh), $bb, 'Pixel'); $g.Dispose()
  $r = [Px3]::Lift($dst, (Join-Path $Out "$name.png"), $Target)
  Write-Output "$name ${W}x${H} $r"
  $src.Dispose(); $dst.Dispose()
}
