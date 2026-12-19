# Builds the DarkRP Next window interior card textures (Assets, 2026-12-18) for interior.vmat: a dim room seen through
# a pane, with a soft warm glow from a ceiling light near the top, so panes with nothing behind them never show a void.
# Original procedural art. UVs are expected 0..1 across one pane (the glow is centred, not tiling).
# Windows PowerShell 5.1 compatible.
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging;
public static class DrnInteriorTex {
    const int N = 256;
    static int B(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }
    // Glow: a soft ellipse near the top centre (the ceiling light), plus a faint wash down the back wall.
    static double Glow(double u, double v) {
        double dx = (u - 0.5) / 0.42, dy = (v - 0.22) / 0.30;
        double g = Math.Exp(-(dx * dx + dy * dy) * 1.6);
        double wall = Math.Max(0, 1 - v) * 0.25;
        return Math.Min(1, g + wall);
    }
    public static void Build(string dir) {
        var rnd = new Random(7);
        using (var col = new Bitmap(N, N, PixelFormat.Format24bppRgb))
        using (var mask = new Bitmap(N, N, PixelFormat.Format24bppRgb)) {
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) {
                double u = (x + 0.5) / N, v = (y + 0.5) / N;
                double g = Glow(u, v);
                double floor = v > 0.78 ? (v - 0.78) / 0.22 : 0;          // darker floor band at the bottom
                double grain = (rnd.NextDouble() - 0.5) * 0.012;         // keeps it from banding
                // Dark warm grey room, warmed by the glow.
                double r = 0.09 + 0.30 * g - 0.04 * floor + grain;
                double gg = 0.075 + 0.22 * g - 0.035 * floor + grain;
                double b = 0.065 + 0.12 * g - 0.03 * floor + grain;
                col.SetPixel(x, y, Color.FromArgb(B(r), B(gg), B(b)));
                int m = B(g * g);
                mask.SetPixel(x, y, Color.FromArgb(m, m, m));
            }
            col.Save(dir + "/interior_color.png", ImageFormat.Png);
            mask.Save(dir + "/interior_selfillum.png", ImageFormat.Png);
        }
    }
}
'@
[DrnInteriorTex]::Build($dir)
Get-ChildItem $dir -Filter 'interior_*.png' | ForEach-Object { Write-Output "$($_.Name): $($_.Length) bytes" }
