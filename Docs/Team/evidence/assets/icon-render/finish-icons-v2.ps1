param([string]$In, [string]$Out, [double]$Target = 0.62, [int]$Dark = 5, [int]$Light = 13)
# Brightens each 512x256 icon toward light-metal values and adds a two-tone outline:
# a thin dark inner line (reads on light plates) and a wider light outer line (reads on dark plates).
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Collections.Generic;
public static class Px2 {
  static int[] Read(Bitmap b){ var d=b.LockBits(new Rectangle(0,0,b.Width,b.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb); var a=new int[b.Width*b.Height]; Marshal.Copy(d.Scan0,a,0,a.Length); b.UnlockBits(d); return a; }
  static Bitmap Make(int w,int h,int[] a){ var b=new Bitmap(w,h,PixelFormat.Format32bppArgb); var d=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb); Marshal.Copy(a,0,d.Scan0,a.Length); b.UnlockBits(d); return b; }
  public static string Run(Bitmap src, string outPath, double target, int dark, int light){
    int w=src.Width,h=src.Height; var a=Read(src);
    // 1. luminance of solid pixels -> gain so the median lands on target
    var lum=new List<double>();
    for(int i=0;i<a.Length;i++){ int A=(a[i]>>24)&255; if(A<200) continue; int R=(a[i]>>16)&255,G=(a[i]>>8)&255,B=a[i]&255; lum.Add((0.2126*R+0.7152*G+0.0722*B)/255.0); }
    lum.Sort(); double med=lum.Count>0?lum[lum.Count/2]:0.5; double p95=lum.Count>0?lum[(int)(lum.Count*0.95)]:1;
    // gamma so that med -> target
    double gamma = med>0.01 && med<target ? Math.Log(target)/Math.Log(med) : 1.0; gamma=Math.Max(gamma,0.35);
    var o=new int[a.Length]; var solid=new bool[a.Length];
    for(int i=0;i<a.Length;i++){ int A=(a[i]>>24)&255; solid[i]=A>110;
      double R=((a[i]>>16)&255)/255.0,G=((a[i]>>8)&255)/255.0,B=(a[i]&255)/255.0;
      double L=0.2126*R+0.7152*G+0.0722*B; double L2=Math.Pow(Math.Max(L,1e-4),gamma); double k=L>1e-4?L2/L:1;
      // keep hue: scale, then soft-limit to 0.96
      R=Math.Min(0.96,R*k); G=Math.Min(0.96,G*k); B=Math.Min(0.96,B*k);
      o[i]=(A<<24)|((int)(R*255)<<16)|((int)(G*255)<<8)|(int)(B*255); }
    // 2. distance (px) from each pixel to the nearest solid pixel, up to light+2
    int R2=light+2; var dist=new float[a.Length];
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){ int i=y*w+x; if(solid[i]){dist[i]=0;continue;} float best=999;
      for(int dy=-R2;dy<=R2;dy++){int yy=y+dy; if(yy<0||yy>=h)continue; for(int dx=-R2;dx<=R2;dx++){int xx=x+dx; if(xx<0||xx>=w)continue; if(!solid[yy*w+xx])continue; float dd=(float)Math.Sqrt(dx*dx+dy*dy); if(dd<best)best=dd;}}
      dist[i]=best; }
    // 3. outline layer under the object
    for(int i=0;i<o.Length;i++){ if(solid[i]&&((o[i]>>24)&255)==255) continue; float d=dist[i]; if(d>=light+1.5f) continue;
      double oa, oc;
      if(d<=dark){ oa=0.92; oc=24; } else if(d<=light){ oa=0.88; oc=232; } else { oa=0.88*(light+1.5-d)/1.5; oc=232; }
      if(d>dark && d<dark+1){ double t=d-dark; oc=24+(232-24)*t; }
      int A=(o[i]>>24)&255; double fa=A/255.0; double outA=fa+oa*(1-fa); if(outA<=0) continue;
      int R=(o[i]>>16)&255,G=(o[i]>>8)&255,B=o[i]&255;
      R=(int)((R*fa+oc*oa*(1-fa))/outA); G=(int)((G*fa+oc*oa*(1-fa))/outA); B=(int)((B*fa+(oc+4)*oa*(1-fa))/outA); if(B>255)B=255;
      o[i]=((int)(outA*255)<<24)|(R<<16)|(G<<8)|B; }
    Make(w,h,o).Save(outPath, ImageFormat.Png);
    return String.Format("median {0:F2} -> gamma {1:F2}", med, gamma);
  }
}
"@
New-Item -ItemType Directory -Force $Out | Out-Null
foreach ($f in Get-ChildItem $In -Filter *_icon.png) {
  $b = [System.Drawing.Bitmap]::FromFile($f.FullName)
  $r = [Px2]::Run($b, (Join-Path $Out $f.Name), $Target, $Dark, $Light); $b.Dispose()
  Write-Output "$($f.Name) $r"
}
