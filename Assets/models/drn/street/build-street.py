# Original DarkRP Next street cover: cast lid, seated iron frame and square concrete apron.
# blender -b --factory-startup -P build-street.py
# Writes the OBJ and PNG files beside this script. All shapes and textures are generated here.
#
# Plan space is (p, q, up): p = world +X, q = world +Y. The lid is exported in door-leaf space, whose
# local X is up (DowntownSlides turns the leaf -90 about Y). Frame and apron are exported Z up, 0 = road.
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector

OUT = os.path.dirname(os.path.abspath(__file__))
PREVIEW = '--no-textures' in sys.argv
SPAN = 64.0        # planar width of the iron atlas in units (32 texels per unit at 2048)
APRON = 68.0       # planar width of the apron texture
LID_R = 26.45      # the map's opening is 27.0
FACE = 1.338       # half the fitted leaf depth: the walkable top of the lid
UNDER = -FACE + 0.14
FRAME_IN, FRAME_OUT, FRAME_TOP = 26.72, 30.5, 0.2
APRON_HALF, APRON_TOP = 33.2, 0.09
SEG = 96
TAU = math.tau

# ---- mesh collection: faces are (points, normals or None, region) ----
class Part:
    def __init__(self): self.faces = []
    def add(self, pts, region): self.faces.append(([Vector(p) for p in pts], region))

def lathe(part, profile, region, seg=SEG):
    """Revolve (radius, height) pairs. Profile order: outside on the left when walking it from the inside out."""
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        for i in range(seg):
            a, b = i * TAU / seg, (i + 1) * TAU / seg
            P = lambda r, z, t: (r * math.cos(t), r * math.sin(t), z)
            q = [P(r0, z0, a), P(r1, z1, a), P(r1, z1, b), P(r0, z0, b)]
            if r0 < 1e-6: q = q[:3]
            elif r1 < 1e-6: q = [q[0], q[1], q[3]]
            reg = region if abs(r1 - r0) > abs(z1 - z0) * .6 else 'side'
            part.add(q, reg)

def slab(part, ring_low, ring_high, region='top'):
    """A raised pad: a chamfered wall from ring_low up to ring_high, and its cap. Rings run counter-clockwise."""
    n = len(ring_low)
    for i in range(n):
        j = (i + 1) % n
        part.add([ring_low[i], ring_low[j], ring_high[j], ring_high[i]], region)
    part.add(ring_high, region)

def sector(r0, r1, a0, a1, z, inset=0.0, steps=3):
    r0 += inset; r1 -= inset
    pts = [(r1 * math.cos(t), r1 * math.sin(t), z) for t in np.linspace(a0 + inset / r1, a1 - inset / r1, steps)]
    pts += [(r0 * math.cos(t), r0 * math.sin(t), z) for t in np.linspace(a1 - inset / r0, a0 + inset / r0, steps)]
    return pts

# ---- lid ----
FIELD = FACE - 0.16
CREST = FACE + 0.10
RINGS = [(20.35, 23.3, 36, 0.0), (16.55, 19.5, 30, 0.5), (12.75, 15.7, 24, 0.0)]
SLOT_R, SLOT_HALF, SLOT_W = 21.8, 1.75, .62      # two pick slots, on the p axis

def lugs():
    for r0, r1, n, shift in RINGS:
        step = TAU / n
        gap = .85 / ((r0 + r1) / 2)
        for i in range(n):
            mid = (i + shift) * step
            if r0 > 20 and min(abs(math.remainder(mid, TAU)), abs(math.remainder(mid - math.pi, TAU))) < step * .6: continue
            yield r0, r1, mid - step / 2 + gap / 2, mid + step / 2 - gap / 2

def text_mesh(body, size, z0, z1):
    cu = bpy.data.curves.new('t', 'FONT'); cu.body = body; cu.size = size; cu.align_x = 'CENTER'; cu.align_y = 'CENTER'
    cu.resolution_u = 2; cu.extrude = (z1 - z0) / 2; cu.space_character = 1.16
    ob = bpy.data.objects.new('t', cu); bpy.context.collection.objects.link(ob); bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    ys = [v.co.y for v in me.vertices]; xs = [v.co.x for v in me.vertices]
    cx, cy = (min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2
    faces = [[(me.vertices[i].co.x - cx, me.vertices[i].co.y - cy, me.vertices[i].co.z + (z0 + z1) / 2) for i in f.vertices]
             for f in me.polygons if f.normal.z > -.5]
    bpy.data.objects.remove(ob); return faces

def lid():
    p = Part()
    # Plate and channels, then a full-depth skirt. Pick slots are cut from the plate below.
    lathe(p, [(LID_R, UNDER + .1), (LID_R, CREST - .12), (LID_R - .12, CREST), (24.75, CREST), (24.6, FIELD), (0, FIELD)][::-1], 'top')
    lathe(p, [(LID_R - 1.7, UNDER), (LID_R - .1, UNDER), (LID_R, UNDER + .1)][::-1], 'under')
    lathe(p, [(LID_R - 1.7, UNDER), (LID_R - 1.9, FACE - 1.1)] + [(r, FACE - 1.1) for r in (21, 17, 13, 9, 5, 0)], "under")
    for r0, r1, a0, a1 in lugs(): slab(p, sector(r0, r1, a0, a1, FIELD), sector(r0, r1, a0, a1, CREST, .14))
    lathe(p, [(11.75, FIELD), (11.6, CREST), (10.75, CREST), (10.6, FIELD)][::-1], 'top', 64)
    for f in text_mesh('SEWER', 5.9, FIELD, CREST - .02): p.add(f, 'top')
    for s in (-1, 1):
        w = 5.2
        slab(p, [(-w, s * 5.6 - .32, FIELD), (w, s * 5.6 - .32, FIELD), (w, s * 5.6 + .32, FIELD), (-w, s * 5.6 + .32, FIELD)],
                [(-w + .1, s * 5.6 - .22, CREST), (w - .1, s * 5.6 - .22, CREST), (w - .1, s * 5.6 + .22, CREST), (-w + .1, s * 5.6 + .22, CREST)])
    # Eight cast webs under the plate, seen from the ladder.
    for i in range(8):
        a = i * TAU / 8 + TAU / 16; c, s = math.cos(a), math.sin(a); half = .55
        R = lambda r, off, z: (r * c - off * s, r * s + off * c, z)
        lo, hi, r0, r1 = UNDER + .3, FACE - 1.1, 4.0, LID_R - 1.8
        p.add([R(r0, half, lo), R(r1, half, lo), R(r1, -half, lo), R(r0, -half, lo)], 'under')
        p.add([R(r0, -half, lo), R(r1, -half, lo), R(r1, -half * 1.3, hi), R(r0, -half * 1.3, hi)], 'side')
        p.add([R(r1, half, lo), R(r0, half, lo), R(r0, half * 1.3, hi), R(r1, half * 1.3, hi)], 'side')
    lathe(p, [(0, UNDER + .12), (4.2, UNDER + .12), (4.4, FACE - 1.1)][::-1], 'under', 32)
    return p

def frame():
    p = Part()
    lathe(p, [(27.0, -4.2), (25.3, -4.2), (25.2, -4.1), (25.2, -2.72), (25.3, -2.62), (FRAME_IN, -2.62), (FRAME_IN, FRAME_TOP - .1),
              (FRAME_IN + .1, FRAME_TOP), (FRAME_OUT - .12, FRAME_TOP), (FRAME_OUT, FRAME_TOP - .1), (FRAME_OUT, -.05)], 'top')
    return p

def apron():
    p = Part()
    def square(half, corner, z, per=6):
        pts = []
        for k in range(4):
            cx, cy = ((1, 1), (-1, 1), (-1, -1), (1, -1))[k]
            for t in np.linspace(k * TAU / 4, (k + 1) * TAU / 4, per):
                pts.append((cx * (half - corner) + corner * math.cos(t), cy * (half - corner) + corner * math.sin(t), z))
        return pts
    # Match every outer point to the ring at the same angle, so the pad is one clean band.
    outer = square(APRON_HALF - .3, 1.2, APRON_TOP); low = square(APRON_HALF, 1.5, -.04)
    def split(pts, n=8):   # extra points along the straight sides
        res = []
        for i, a in enumerate(pts):
            b = pts[(i + 1) % len(pts)]; far = math.dist(a, b) > 6
            for k in range(n if far else 1): res.append(tuple(a[j] + (b[j] - a[j]) * k / n for j in range(3)))
        return res
    outer, low = split(outer), split(low)
    # Tuck the inner edge just under the iron flange.
    inner = [(30.2 * math.cos(math.atan2(y, x)), 30.2 * math.sin(math.atan2(y, x)), APRON_TOP) for x, y, _ in outer]
    n = len(outer)
    for i in range(n):
        j = (i + 1) % n
        p.add([low[i], low[j], outer[j], outer[i]], 'apron'); p.add([outer[i], outer[j], inner[j], inner[i]], 'apron')
    return p

# ---- fix winding, UVs, smooth lathe normals, export ----
def fold(v, size):      # ping-pong into [0, size] so a small rough patch covers long walls without a seam
    v = v % (2 * size); return v if v <= size else 2 * size - v

PATCH = 8.0             # clean cast metal in the atlas corner, outside every ring
def uv_of(p, n, region):
    if region == 'apron': return (p.x / APRON + .5, p.y / APRON + .5)
    if region == 'top': return (p.x / SPAN + .5, p.y / SPAN + .5)
    if region == 'under': a, b = p.x, p.y
    else: a, b = math.atan2(p.y, p.x) * 26.0, p.z * 1.0 + math.hypot(p.x, p.y) * .4
    return ((.6 + fold(a, PATCH)) / SPAN, (.6 + fold(b, PATCH)) / SPAN)

def export(part, name, leaf):
    v, vt, vn, f = [], [], [], []; tris = 0
    for pts, region in part.faces:
        n = Vector((0, 0, 0))
        for a, b in zip(pts, pts[1:] + pts[:1]): n += a.cross(b)
        if n.length < 1e-9: continue
        n.normalize()
        # Keep one side wall continuous when its angle wraps.
        idx = []
        ang0 = math.atan2(pts[0].y, pts[0].x)
        for q in pts:
            u = uv_of(q, n, region)
            if region == 'side':
                a = ang0 + math.remainder(math.atan2(q.y, q.x) - ang0, TAU)
                u = ((.6 + fold(a * 26.0, PATCH)) / SPAN, u[1])
            c = (q.z, q.y, -q.x) if leaf else tuple(q); m = (n.z, n.y, -n.x) if leaf else tuple(n)
            v.append(c); vt.append(u); vn.append(m); idx.append(len(v))
        for k in range(1, len(idx) - 1): f.append((idx[0], idx[k], idx[k + 1])); tris += 1
    with open(os.path.join(OUT, name + '.obj'), 'w', newline='\n') as o:
        o.write(f'# DarkRP Next street cover ({name}), generated by build-street.py\no {name}\nusemtl {name}\n')
        # The engine imports OBJ as Y up: its X, Y, Z are the file's Z, X, Y.
        for c in v: o.write('v %.4f %.4f %.4f\n' % (c[1], c[2], c[0]))
        for c in vt: o.write('vt %.5f %.5f\n' % tuple(c))
        for c in vn: o.write('vn %.4f %.4f %.4f\n' % (c[1], c[2], c[0]))
        for t in f: o.write('f ' + ' '.join(f'{i}/{i}/{i}' for i in t) + '\n')
    lo = [min(c[k] for c in v) for k in range(3)]; hi = [max(c[k] for c in v) for k in range(3)]
    print(f'{name}: {tris} triangles, bounds {[round(x, 3) for x in lo]} .. {[round(x, 3) for x in hi]}')

# ---- textures ----
rng = np.random.default_rng(7)
def noise(n, beta, lo=1.0, hi=None):
    """Tileable filtered noise, zero mean and unit deviation."""
    fx = np.fft.fftfreq(n)[:, None] * n; fy = np.fft.rfftfreq(n)[None, :] * n
    k = np.sqrt(fx * fx + fy * fy); k[0, 0] = 1
    amp = k ** (-beta / 2) * (k >= lo) * ((k <= hi) if hi else 1)
    sp = np.fft.rfft2(rng.standard_normal((n, n))) * amp
    out = np.fft.irfft2(sp, (n, n)); return ((out - out.mean()) / out.std()).astype(np.float32)

def blur(a, s):
    n = a.shape[0]; fx = np.fft.fftfreq(n)[:, None]; fy = np.fft.rfftfreq(n)[None, :]
    return np.fft.irfft2(np.fft.rfft2(a) * np.exp(-2 * (math.pi * s) ** 2 * (fx * fx + fy * fy)), a.shape).astype(np.float32)

def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

def save(name, rgb):
    n = rgb.shape[0]; px = np.ones((n, n, 4), np.float32); px[..., :3] = np.clip(rgb if rgb.ndim == 3 else rgb[..., None], 0, 1)
    im = bpy.data.images.new(name, n, n, alpha=False); im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, name + '.png'); im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)

def normal(h, per_unit, name):
    # Row 0 is v = 0. Source-style map: green points down the image, i.e. towards -v.
    dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * per_unit / 2; dy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * per_unit / 2
    l = 1 / np.sqrt(dx * dx + dy * dy + 1); save(name, np.stack([-dx * l * .5 + .5, dy * l * .5 + .5, l * .5 + .5], -1))

def raster(polys, n, span):
    """Coverage mask of plan-space polygons."""
    m = np.zeros((n, n), np.float32); s = n / span
    for pts in polys:
        q = [((x + span / 2) * s, (y + span / 2) * s) for x, y in pts]
        x0, x1 = int(max(0, min(a for a, _ in q))), int(min(n - 1, max(a for a, _ in q))) + 1
        y0, y1 = int(max(0, min(b for _, b in q))), int(min(n - 1, max(b for _, b in q))) + 1
        X, Y = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5); inside = np.zeros(X.shape, bool)
        for (ax, ay), (bx, by) in zip(q, q[1:] + q[:1]):
            if ay == by: continue
            c = ((ay > Y) != (by > Y)) & (X < (bx - ax) * (Y - ay) / (by - ay) + ax); inside ^= c
        m[y0:y1, x0:x1] = np.maximum(m[y0:y1, x0:x1], inside)
    return m

def iron_textures(n=2048):
    c = (np.arange(n) + .5) / n * SPAN - SPAN / 2; P, Q = np.meshgrid(c, c); R = np.hypot(P, Q)
    band = lambda a, b, e=.05: smooth(a - e, a + e, R) * (1 - smooth(b - e, b + e, R))
    polys = [[(x, y) for x, y, _ in sector(r0, r1, a0, a1, 0, .1, 5)] for r0, r1, a0, a1 in lugs()]
    polys += [[(x, y) for x, y, _ in f] for f in text_mesh('SEWER', 5.9, 0, 1) if max(p[2] for p in f) - min(p[2] for p in f) < 1e-4]
    polys += [[(-5.1, s * 5.6 - .24), (5.1, s * 5.6 - .24), (5.1, s * 5.6 + .24), (-5.1, s * 5.6 + .24)] for s in (-1, 1)]
    crest = np.clip(raster(polys, n, SPAN) + band(24.7, LID_R) + band(10.7, 11.65) + band(FRAME_IN, FRAME_OUT), 0, 1)
    slot = np.zeros((n, n), np.float32)
    for s in (-1, 1):
        d = np.hypot(P - s * SLOT_R, np.maximum(np.abs(Q) - (SLOT_HALF - SLOT_W), 0)); slot = np.maximum(slot, 1 - smooth(SLOT_W - .06, SLOT_W + .06, d))
    lip = np.zeros((n, n), np.float32)
    for s in (-1, 1):
        d = np.hypot(P - s * SLOT_R, np.maximum(np.abs(Q) - (SLOT_HALF - SLOT_W), 0)); lip = np.maximum(lip, smooth(SLOT_W, SLOT_W + .1, d) * (1 - smooth(SLOT_W + .45, SLOT_W + .6, d)))
    crest = np.maximum(crest, lip)
    outside = smooth(FRAME_OUT, FRAME_OUT + .3, R); corner = (P < -SPAN / 2 + PATCH + 1.5) & (Q < -SPAN / 2 + PATCH + 1.5)
    near = blur(crest, 14); low = (1 - crest) * smooth(.12, .75, near)       # how boxed-in a low spot is
    seam = band(LID_R - .1, FRAME_IN + .1, .08)
    ao = np.clip(1 - .55 * low - .8 * seam - .9 * slot, .05, 1); ao[corner] = 1
    big, mid, fine, grain = noise(n, 2.6, 2, 40), noise(n, 1.8, 12, 200), noise(n, 1.0, 80, 500), noise(n, .2, 200, 900)
    # Traffic polishes the crests. Dirt and damp stay in the channels. Rust keeps to edges and joints.
    wear = crest * smooth(-1.1, 1.3, big * .6 + mid * .5 + .35)
    dirt = np.clip((1 - crest) * (.62 + .22 * mid + .15 * big), 0, 1)
    rust = smooth(.75, 2.1, mid * .75 + big * .7 + fine * .3 + 1.0 * low + .8 * seam) * (1 - .75 * wear)
    base = np.array([.205, .200, .196], np.float32); worn = np.array([.385, .378, .365], np.float32)
    soil = np.array([.150, .136, .118], np.float32); red = np.array([.270, .160, .098], np.float32)
    col = base * (1 + .10 * mid + .07 * fine)[..., None]
    for tone, k in ((soil, dirt * .8), (red, rust * .62), (worn, wear * .62)): col = col + (tone * (1 + .08 * fine[..., None]) - col) * k[..., None]
    col *= (.55 + .45 * ao)[..., None]; col = col * (1 - .9 * slot[..., None])
    col *= (1 + .035 * grain)[..., None]
    rough = np.clip(.70 + .16 * dirt + .14 * rust - .27 * wear + .035 * fine + .02 * grain, .3, .97)
    metal = np.clip(.42 + .36 * wear - .34 * dirt - .36 * rust, .03, .85)
    pits = np.minimum(blur(fine, 1.2) + .9, 0)
    h = .010 * mid + .011 * blur(grain, .9) + .02 * pits - .5 * slot + .05 * lip
    save('street_iron_color', col); save('street_iron_rough', rough); save('street_iron_metal', metal); save('street_iron_ao', ao); normal(h, n / SPAN, 'street_iron_normal')

def apron_textures(n=1024):
    c = (np.arange(n) + .5) / n * APRON - APRON / 2; P, Q = np.meshgrid(c, c); R = np.hypot(P, Q); S = np.maximum(abs(P), abs(Q))
    big, mid, fine, grain = noise(n, 2.8, 2, 30), noise(n, 1.8, 8, 120), noise(n, 1.0, 50, 300), noise(n, .1, 120, 500)
    broom = blur(np.repeat(noise(n, 0)[:, :1], n, 1), 1.1) * 2; wander = noise(n, 3.0, 3, 24)
    # A hairline runs from the ring to each corner, where a square pad really cracks.
    crack = np.zeros((n, n), np.float32)
    for k, (sx, sy, on) in enumerate(((1, 1, 1), (-1, 1, .0), (-1, -1, .8), (1, -1, .55))):
        if not on: continue
        along = (P * sx + Q * sy) / math.sqrt(2); off = (P * sx - Q * sy) / math.sqrt(2) + .35 * np.roll(wander, k * 131, 0)
        crack = np.maximum(crack, on * (1 - smooth(.05, .13, abs(off))) * (along > 28))
    edge = smooth(APRON_HALF - 1.6, APRON_HALF, S + .5 * mid); joint = 1 - smooth(FRAME_OUT, FRAME_OUT + 1.1, R + .25 * mid)
    stone = smooth(1.5, 2.1, fine)
    base = np.array([.385, .372, .352], np.float32); dark = np.array([.200, .194, .192], np.float32); red = np.array([.300, .208, .145], np.float32)
    col = base * (1 + .08 * big + .07 * mid + .045 * fine + .015 * broom + .06 * grain)[..., None]
    grime = np.clip(.30 + .16 * big + .55 * edge + .45 * joint, 0, .92)
    col = col + (dark * (1 + .08 * fine[..., None]) - col) * grime[..., None]
    col = col + (red - col) * (np.clip(joint * smooth(-.2, 1.6, big + mid * .6), 0, 1) * .5)[..., None]
    col = col + (.46 - col) * (stone * .22)[..., None]; col *= (1 - .7 * crack)[..., None]
    ao = np.clip(1 - .7 * crack - .35 * joint, 0, 1); rough = np.clip(.86 + .04 * mid - .06 * grime + .03 * fine, .6, .98)
    h = .012 * mid + .012 * blur(grain, .8) + .010 * broom - .12 * crack - .03 * np.maximum(fine - 1.4, 0)
    save('street_apron_color', col); save('street_apron_rough', rough); save('street_apron_ao', ao); normal(h, n / APRON, 'street_apron_normal')

export(lid(), 'manhole_lid', True); export(frame(), 'manhole_frame', False); export(apron(), 'manhole_apron', False)
if not PREVIEW:
    if '--only-apron' not in sys.argv: iron_textures()
    apron_textures()
