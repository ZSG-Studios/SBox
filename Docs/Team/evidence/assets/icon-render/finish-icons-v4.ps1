param([string]$In, [string]$Out, [string[]]$Names = @('ar_4_icon', 'sg_5_icon', 'spaghelli_m4_icon', 'm700_icon', 'ashford_r_7_icon', 'crowbar_icon'),
      [double]$Angle = 40, [double]$Margin = 0.04, [int]$Long = 512, [double]$Target = 0.48)
# Item icon v4 for long items (Assets, 2026-12-18; Coordinator after HUD v2's 86 px cells, 0b81aab): anything wider than
# about 2:1 came out ~20 px tall in a square box. From the same raw model renders as v3 (render-weapon-icons.cs):
#  1. crop to the object and turn it $Angle degrees, barrel up-right, so it fills a square box;
#  2. lift luminance with a gamma so the median solid pixel lands on $Target (as v3);
#  3. stretch contrast per icon: the 5th..95th luminance percentiles go to 0.16..0.88 (hue kept), so dark, flat
#     metal (m700) gets real darks and highlights;
#  4. bake a key/rim light from the upper left INSIDE the silhouette: edges facing the light brighten, falling off over
#     ~14 px at 512 (about 2 px at 78 px). Nothing is drawn outside the object: no outline, halo or stroke.
# Pistols and short items keep their v3 files.
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Px4 {
  public static int[] Read(Bitmap b){ var d=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb); var a=new int[b.Width*b.Height]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); return a; }
  public static Bitmap Make(int w,int h,int[] a){ var b=new Bitmap(w,h,PixelFormat.Format32bppArgb); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb); Marshal.Copy(a,0,d.Scan0,a.Length); b.UnlockBits(d); return b; }
  public static Rectangle Bbox(Bitmap b, int thr){ var a=Read(b); int x0=b.Width,y0=b.Height,x1=-1,y1=-1; for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){ if(((a[y*b.Width+x]>>24)&255)>thr){ if(x<x0)x0=x; if(x>x1)x1=x; if(y<y0)y0=y; if(y>y1)y1=y; } } return x1<0?Rectangle.Empty:Rectangle.FromLTRB(x0,y0,x1+1,y1+1); }
  static float[] Blur(float[] s,int w,int h,int r){ var t=new float[s.Length]; var o=new float[s.Length];
    for(int y=0;y<h;y++){ float acc=0; int n=0; for(int x=-r;x<w;x++){ if(x+r<w){acc+=s[y*w+x+r];n++;} if(x-r-1>=0){acc-=s[y*w+x-r-1];n--;} if(x>=0)t[y*w+x]=acc/(2*r+1);} }
    for(int x=0;x<w;x++){ float acc=0; for(int y=-r;y<h;y++){ if(y+r<h)acc+=t[(y+r)*w+x]; if(y-r-1>=0)acc-=t[(y-r-1)*w+x]; if(y>=0)o[y*w+x]=acc/(2*r+1);} }
    return o; }
  static double Lum(double r,double g,double b){ return 0.2126*r+0.7152*g+0.0722*b; }
  public static string Finish(Bitmap src, string outPath, double target, int rimR){
    int w=src.Width,h=src.Height; var a=Read(src); var R=new double[a.Length]; var G=new double[a.Length]; var B=new double[a.Length]; var A=new float[a.Length];
    for(int i=0;i<a.Length;i++){ A[i]=((a[i]>>24)&255)/255f; R[i]=((a[i]>>16)&255)/255.0; G[i]=((a[i]>>8)&255)/255.0; B[i]=(a[i]&255)/255.0; }
    var lum=new List<double>(); for(int i=0;i<a.Length;i++) if(A[i]>0.78f) lum.Add(Lum(R[i],G[i],B[i])); lum.Sort();
    double med=lum.Count>0?lum[lum.Count/2]:0.5;
    double gamma = med>0.01 && med<target ? Math.Log(target)/Math.Log(med) : 1.0; gamma=Math.Max(gamma,0.35);
    var L2=new List<double>();
    for(int i=0;i<a.Length;i++){ double L=Lum(R[i],G[i],B[i]); double k=L>1e-4?Math.Pow(L,gamma)/L:1; R[i]*=k; G[i]*=k; B[i]*=k; if(A[i]>0.78f) L2.Add(Lum(R[i],G[i],B[i])); }
    L2.Sort(); double p5=L2.Count>0?L2[L2.Count*5/100]:0, p95=L2.Count>0?L2[L2.Count*95/100]:1; if(p95-p5<0.05){p95=p5+0.05;}
    // Rim: wide blur of alpha gives edge proximity and the outward normal; light comes from the upper left.
    var ab=Blur(Blur(A,w,h,rimR/2),w,h,rimR/2); double lx=-0.62, ly=-0.78;
    var o=new int[a.Length];
    for(int y=0;y<h;y++) for(int x=0;x<w;x++){ int i=y*w+x; if(A[i]<=0){o[i]=0;continue;}
      double L=Lum(R[i],G[i],B[i]); double Ln=0.16+(L-p5)/(p95-p5)*0.72; Ln=Math.Max(0.04,Math.Min(0.94,Ln)); double k=L>1e-4?Ln/L:1;
      double r=R[i]*k,g=G[i]*k,b=B[i]*k;
      double gx=(x+1<w?ab[i+1]:0)-(x>0?ab[i-1]:0), gy=(y+1<h?ab[i+w]:0)-(y>0?ab[i-w]:0); double gl=Math.Sqrt(gx*gx+gy*gy);
      if(gl>1e-5){ double nx=-gx/gl, ny=-gy/gl; double facing=Math.Max(0,nx*lx+ny*ly); double edge=Math.Max(0,Math.Min(1,(1-ab[i])*2.2));
        double rim=facing*facing*edge*0.55; r+=(1-r)*rim; g+=(1-g)*rim; b+=(1-b)*rim; }
      r=Math.Min(0.97,r); g=Math.Min(0.97,g); b=Math.Min(0.97,b);
      o[i]=((int)(A[i]*255)<<24)|((int)(r*255)<<16)|((int)(g*255)<<8)|(int)(b*255); }
    Make(w,h,o).Save(outPath, ImageFormat.Png);
    return String.Format("median {0:F2} gamma {1:F2} p5 {2:F2} p95 {3:F2}", med, gamma, p5, p95);
  }
}
"@
New-Item -ItemType Directory -Force $Out | Out-Null
foreach ($name in $Names) {
  $src = [System.Drawing.Bitmap]::FromFile((Join-Path $In "$name.raw.png"))
  if ($name -eq 'crowbar_icon') { $src.RotateFlip('Rotate270FlipNone') }   # as v3: lie horizontally first
  $bb = [Px4]::Bbox($src, 8)
  # Turn the cropped object on a canvas large enough for any angle.
  $D = [int][Math]::Ceiling([Math]::Sqrt($bb.Width * $bb.Width + $bb.Height * $bb.Height)) + 8
  $rot = New-Object System.Drawing.Bitmap $D, $D, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($rot); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
  $g.TranslateTransform($D / 2, $D / 2); $g.RotateTransform(-$Angle)
  $g.DrawImage($src, (New-Object System.Drawing.RectangleF (-$bb.Width / 2), (-$bb.Height / 2), $bb.Width, $bb.Height), (New-Object System.Drawing.RectangleF $bb.X, $bb.Y, $bb.Width, $bb.Height), 'Pixel'); $g.Dispose()
  $rb = [Px4]::Bbox($rot, 8)
  $s = $Long / ([Math]::Max($rb.Width, $rb.Height) * (1 + 2 * $Margin))
  $ow = [int][Math]::Round($rb.Width * $s); $oh = [int][Math]::Round($rb.Height * $s)
  $W = [int][Math]::Round($ow * (1 + 2 * $Margin)); $H = [int][Math]::Round($oh * (1 + 2 * $Margin))
  $dst = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($dst); $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'
  $g.DrawImage($rot, (New-Object System.Drawing.Rectangle ([int](($W - $ow) / 2)), ([int](($H - $oh) / 2)), $ow, $oh), $rb, 'Pixel'); $g.Dispose()
  $r = [Px4]::Finish($dst, (Join-Path $Out "$name.png"), $Target, 14)
  Write-Output "$name ${W}x${H} $r"
  $src.Dispose(); $rot.Dispose(); $dst.Dispose()
}
