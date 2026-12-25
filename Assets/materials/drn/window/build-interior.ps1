# HELD (Windows, D-67): replaces Assets/materials/drn/window/build-interior.ps1. interior.vmat stays as it is.
# The old textures are one soft glow near the top over near-black, so a pane shows an orange oval and no room.
# This draws a room in one-point perspective (ceiling lamp, back wall with a doorway and a picture, side walls,
# boarded floor, a table) and self-lights every surface, so the lower panes show something too.
# Original procedural art. UVs run 0..1 across one pane. Windows PowerShell 5.1 compatible.
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging;
public static class DrnInteriorRoom {
    const int N = 256;
    // The back wall, as a rectangle in pane UVs. Everything outside it is ceiling, floor or a side wall.
    const double L = 0.22, R = 0.78, T = 0.24, D = 0.68;
    static int B(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }
    static bool In(double u, double v, double l, double t, double r, double b) { return u >= l && u < r && v >= t && v < b; }
    public static void Build(string dir) {
        var rnd = new Random(7);
        using (var col = new Bitmap(N, N, PixelFormat.Format24bppRgb))
        using (var mask = new Bitmap(N, N, PixelFormat.Format24bppRgb)) {
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) {
                double u = (x + 0.5) / N, v = (y + 0.5) / N;
                double r, g, b, lit;
                // How far a point lies towards each edge of the pane, measured from the back wall (0) to the edge (1).
                double left = u < L ? (L - u) / L : 0, right = u > R ? (u - R) / (1 - R) : 0;
                double up = v < T ? (T - v) / T : 0, down = v > D ? (v - D) / (1 - D) : 0;
                double side = Math.Max(left, right);
                if (up > side && up > down) { r = 0.50; g = 0.42; b = 0.32; lit = 0.55; }                       // ceiling
                else if (down > side && down > up) {                                                           // floor boards
                    double across = (u - 0.5) / (0.28 + 0.22 * down);
                    double seam = Math.Abs(across * 4 - Math.Round(across * 4)) < 0.05 ? 0.6 : 1;
                    r = 0.36 * seam; g = 0.23 * seam; b = 0.14 * seam; lit = 0.45;
                }
                else if (side > 0) {                                                                           // side walls
                    double k = left > 0 ? 0.80 : 0.66;
                    r = 0.56 * k; g = 0.43 * k; b = 0.30 * k; lit = 0.50;
                }
                else { r = 0.68; g = 0.54; b = 0.36; lit = 0.60; }                                              // back wall
                // Skirting and corner lines, so the box reads.
                bool corner = (side == 0 && up == 0 && down == 0 && (u - L < 0.008 || R - u < 0.008 || v - T < 0.008))
                    || (side == 0 && v > D - 0.025 && v <= D);
                if (corner) { r *= 0.55; g *= 0.55; b *= 0.55; }
                // A doorway on the back wall, and a framed picture.
                if (In(u, v, 0.60, 0.36, 0.73, D)) { bool frame = !In(u, v, 0.615, 0.375, 0.715, D); r = frame ? 0.30 : 0.14; g = frame ? 0.19 : 0.10; b = frame ? 0.11 : 0.08; lit = 0.30; }
                if (In(u, v, 0.29, 0.34, 0.47, 0.49)) { bool frame = !In(u, v, 0.305, 0.355, 0.455, 0.475); r = frame ? 0.18 : 0.30; g = frame ? 0.12 : 0.40; b = frame ? 0.07 : 0.46; lit = 0.45; }
                // A table standing on the floor in front of the back wall.
                if (In(u, v, 0.27, 0.62, 0.53, 0.655) || In(u, v, 0.29, 0.655, 0.31, 0.80) || In(u, v, 0.49, 0.655, 0.51, 0.80)) { r = 0.20; g = 0.12; b = 0.07; lit = 0.25; }
                // The ceiling lamp: a cord, a shade and its light on the back wall.
                double dx = (u - 0.5) / 0.30, dy = (v - 0.24) / 0.30, halo = Math.Exp(-(dx * dx + dy * dy) * 1.8);
                r += 0.22 * halo; g += 0.17 * halo; b += 0.09 * halo; lit += 0.20 * halo;
                if (In(u, v, 0.496, 0.0, 0.504, 0.14)) { r = 0.12; g = 0.10; b = 0.08; lit = 0.2; }
                if (v >= 0.14 && v < 0.20 && Math.Abs(u - 0.5) < 0.025 + (v - 0.14) * 0.9) { r = 1.0; g = 0.90; b = 0.66; lit = 1.0; }
                double grain = (rnd.NextDouble() - 0.5) * 0.012;
                col.SetPixel(x, y, Color.FromArgb(B(r + grain), B(g + grain), B(b + grain)));
                int m = B(lit);
                mask.SetPixel(x, y, Color.FromArgb(m, m, m));
            }
            col.Save(dir + "/interior_color.png", ImageFormat.Png);
            mask.Save(dir + "/interior_selfillum.png", ImageFormat.Png);
        }
    }
}
'@
[DrnInteriorRoom]::Build($dir)
Get-ChildItem $dir -Filter 'interior_*.png' | ForEach-Object { Write-Output "$($_.Name): $($_.Length) bytes" }
