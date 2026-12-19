# Builds the DarkRP Next window-frame textures (Assets, 2026-12-18) for frame.vmat: satin painted metal, tileable.
# Original procedural art: periodic value noise (fine paint "orange peel" plus very soft blotches), no features that
# repeat visibly. The colour is near-white on purpose: vertex_tint.shader multiplies it by the vertex colour, so
# Downtown's per-window colour (charcoal, off-white) comes through as set. Windows PowerShell 5.1 compatible.
$ErrorActionPreference = 'Stop'
$dir = $PSScriptRoot
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging;
public static class DrnFrameTex {
    const int N = 512;
    // Periodic value noise: lattice of `cells` per side, wraps exactly at N, smooth (quintic) interpolation.
    static float[] Noise(int cells, int seed) {
        var rnd = new Random(seed); var lat = new float[cells * cells];
        for (int i = 0; i < lat.Length; i++) lat[i] = (float)rnd.NextDouble();
        var o = new float[N * N]; float step = (float)N / cells;
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) {
            float fx = x / step, fy = y / step; int x0 = (int)fx, y0 = (int)fy;
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * tx * (tx * (tx * 6 - 15) + 10); ty = ty * ty * ty * (ty * (ty * 6 - 15) + 10);
            int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells; x0 %= cells; y0 %= cells;
            float a = lat[y0 * cells + x0], b = lat[y0 * cells + x1], c = lat[y1 * cells + x0], d = lat[y1 * cells + x1];
            o[y * N + x] = (a + (b - a) * tx) + ((c + (d - c) * tx) - (a + (b - a) * tx)) * ty;
        }
        return o;
    }
    static void Save(string path, Func<int, int, Color> px) {
        using (var bmp = new Bitmap(N, N, PixelFormat.Format24bppRgb)) {
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) bmp.SetPixel(x, y, px(x, y));
            bmp.Save(path, ImageFormat.Png);
        }
    }
    static int B(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }
    public static void Build(string dir) {
        var peel = Noise(128, 11); var peel2 = Noise(64, 12); var blotch = Noise(16, 13); var blotch2 = Noise(8, 14);
        var h = new float[N * N]; var soft = new float[N * N];
        for (int i = 0; i < h.Length; i++) {
            h[i] = 0.65f * peel[i] + 0.35f * peel2[i] - 0.5f;          // fine paint surface, -0.5..0.5
            soft[i] = 0.6f * blotch[i] + 0.4f * blotch2[i] - 0.5f;     // very low-frequency variation
        }
        // Colour: near white, +-1.25% soft variation and +-1% fine.
        Save(dir + "/frame_color.png", (x, y) => { int i = y * N + x; int v = B(0.92 + 0.025 * soft[i] + 0.02 * h[i]); return Color.FromArgb(v, v, v); });
        // Roughness: satin ~0.45, slightly rougher in the soft blotches.
        Save(dir + "/frame_rough.png", (x, y) => { int i = y * N + x; int v = B(0.45 + 0.04 * soft[i] + 0.04 * h[i]); return Color.FromArgb(v, v, v); });
        // Normal from the fine height, wrapped central differences, gentle strength.
        const float k = 1.0f;
        Save(dir + "/frame_normal.png", (x, y) => {
            float dx = h[y * N + (x + 1) % N] - h[y * N + (x + N - 1) % N];
            float dy = h[((y + 1) % N) * N + x] - h[((y + N - 1) % N) * N + x];
            double nx = -dx * k, ny = -dy * k, nz = 1; double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            return Color.FromArgb(B(nx / l * 0.5 + 0.5), B(ny / l * 0.5 + 0.5), B(nz / l * 0.5 + 0.5));
        });
    }
}
'@
[DrnFrameTex]::Build($dir)
Get-ChildItem $dir -Filter 'frame_*.png' | ForEach-Object { Write-Output "$($_.Name): $($_.Length) bytes" }
