"""DarkRP Next post office street furniture: collection mailbox, personal mailbox and notice board. Original designs.

Run (no window):  blender -b --factory-startup -t 8 -P build_post.py -- <output folder> [textures] [models]
Writes post_box_*.png and post_board_*.png (two 1K PBR sheets), and mailbox.obj, mailbox_personal.obj, bulletin_board.obj.
Model space is s&box units: +X front, Y width, Z up, origin on the ground at the centre.
OBJ space is Y-up like our other props: obj x = model Y, obj y = model Z, obj z = model X.
"""
import bpy, math, os, sys, random
from mathutils import Vector

ARGS = sys.argv[sys.argv.index('--') + 1:]
OUT, JOBS = os.path.abspath(ARGS[0]), ARGS[1:] or ['textures', 'models']
S = 1024 / 12.0     # a sheet is 85.33 units square: 12 pixels per unit
FONT = 'C:/Windows/Fonts/bahnschrift.ttf'

# Sheet areas: x, y, width, height in units from the bottom left. Strips run the full width.
BOX = dict(low_front=(1, 1, 18.72, 25.5), low_side=(22, 1, 16.72, 25.5), band_front=(1, 28.5, 19.1, 7), band_side=(22, 28.5, 17.1, 7),
           own_side=(42, 1, 33.14, 18), own_front=(42, 21, 17.14, 18),
           blue=(0, 42.5, S, 13), white=(0, 57, S, 4), brass=(0, 62.5, S, 5), dark=(0, 69, S, 6), void=(0, 76.5, S, 3))
BOARD = dict(cork=(1, 1, 69.4, 39), head=(1, 41.5, 74.4, 10), note_a=(72.5, 1, 11, 12.5), note_b=(72.5, 14.5, 11, 12.5), note_c=(72.5, 28, 11, 12.5),
             blue=(0, 53, S, 13), white=(0, 67.5, S, 4), brass=(0, 73, S, 5), dark=(0, 79, S, 5.5))

# ---------------------------------------------------------------- textures: small relief scenes seen straight from above

def material(name, color, rough, metal=0.0, vary=.06, scale=1.5, bump=.02, bump_scale=9, dirt=None, cork=False):
    """One surface; node outputs are kept so each pass can send another one to the emission shader."""
    m = bpy.data.materials.new(name); m.use_nodes = True; t = m.node_tree; n, l = t.nodes, t.links; n.clear()
    def node(kind, **k):
        q = n.new(kind)
        for a, v in k.items(): setattr(q, a, v)
        return q
    def math_(op, a, b, clamp=False):
        q = node('ShaderNodeMath', operation=op, use_clamp=clamp)
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)): q.inputs[i].default_value = v
            else: l.new(v, q.inputs[i])
        return q.outputs[0]
    def noise(sc, detail=4):
        q = node('ShaderNodeTexNoise'); q.inputs['Scale'].default_value = sc; q.inputs['Detail'].default_value = detail
        l.new(geo.outputs['Position'], q.inputs['Vector']); return q.outputs[0]
    def mix(f, a, b):
        q = node('ShaderNodeMix', data_type='RGBA'); l.new(f, q.inputs[0])
        for i, v in ((6, a), (7, b)):
            if isinstance(v, tuple): q.inputs[i].default_value = (*v, 1)
            else: l.new(v, q.inputs[i])
        return q.outputs[2]
    geo = node('ShaderNodeNewGeometry')
    big, fine = noise(scale / 8), noise(bump_scale, 3)
    f = math_('ADD', math_('MULTIPLY', math_('SUBTRACT', big, .5), 2), .5, True)
    lo, hi = tuple(c * (1 - vary) for c in color), tuple(min(1, c * (1 + vary)) for c in color)
    col = mix(f, lo, hi); rgh = math_('ADD', math_('MULTIPLY', math_('SUBTRACT', big, .5), .25), rough, True); height = fine
    if cork:        # grains: two sizes of cells, some dark
        v = node('ShaderNodeTexVoronoi'); v.inputs['Scale'].default_value = 2.6; l.new(geo.outputs['Position'], v.inputs['Vector'])
        sep = node('ShaderNodeSeparateColor'); l.new(v.outputs['Color'], sep.inputs[0])
        col = mix(math_('MULTIPLY', sep.outputs[0], .4), col, tuple(c * 1.45 for c in color))
        col = mix(math_('MULTIPLY', math_('GREATER_THAN', sep.outputs[1], .9), .4), col, tuple(c * .45 for c in color))
        height = math_('ADD', fine, math_('MULTIPLY', v.outputs['Distance'], -.8))
    if dirt is not None:        # street dirt rising from the bottom of the panel
        xyz = node('ShaderNodeSeparateXYZ'); l.new(geo.outputs['Position'], xyz.inputs[0])
        up = math_('SUBTRACT', 1, math_('DIVIDE', math_('SUBTRACT', xyz.outputs[1], dirt), 9), True)
        d = math_('MULTIPLY', math_('MULTIPLY', math_('POWER', up, 1.8), math_('ADD', noise(.6), .15)), .75, True)
        col = mix(d, col, (.10, .085, .065)); rgh = math_('ADD', rgh, math_('MULTIPLY', d, .35), True)
    b = node('ShaderNodeBump'); b.inputs['Strength'].default_value = 1; b.inputs['Distance'].default_value = bump; l.new(height, b.inputs['Height'])
    half = node('ShaderNodeVectorMath', operation='MULTIPLY_ADD'); l.new(b.outputs[0], half.inputs[0]); half.inputs[1].default_value = half.inputs[2].default_value = (.5, .5, .5)
    ao = node('ShaderNodeAmbientOcclusion', samples=16); ao.inputs['Distance'].default_value = 1.6
    met = node('ShaderNodeValue'); met.outputs[0].default_value = metal
    e = node('ShaderNodeEmission'); o = node('ShaderNodeOutputMaterial'); l.new(e.outputs[0], o.inputs[0])
    m['passes'] = 1; PASS[m.name] = dict(color=col, normal=half.outputs[0], roughness=rgh, metalness=met.outputs[0], ao=ao.outputs['AO'], to=e.inputs[0], links=l)
    return m

PASS = {}

def mesh(name, verts, faces, mat, bevel=0.0, seg=3):
    me = bpy.data.meshes.new(name); me.from_pydata(verts, [], faces); me.materials.append(mat); o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
    if bevel:
        q = o.modifiers.new('b', 'BEVEL'); q.width = bevel; q.segments = seg; q.limit_method = 'ANGLE'
        for p in me.polygons: p.use_smooth = True
        w = o.modifiers.new('w', 'WEIGHTED_NORMAL'); w.keep_sharp = True
    return o

def rrect(x0, y0, x1, y1, r, seg=6):
    pts = []
    for cx, cy, a in ((x1 - r, y1 - r, 0), (x0 + r, y1 - r, 90), (x0 + r, y0 + r, 180), (x1 - r, y0 + r, 270)):
        for i in range(seg + 1):
            t = math.radians(a + 90 * i / seg); pts.append((cx + r * math.cos(t), cy + r * math.sin(t)))
    return pts

def plate(pts, z0, z1, mat, bevel=.06):
    k = len(pts); v = [(x, y, z0) for x, y in pts] + [(x, y, z1) for x, y in pts]
    return mesh('plate', v, [tuple(range(k, 2 * k))] + [(i, (i + 1) % k, k + (i + 1) % k, k + i) for i in range(k)], mat, bevel)

def frame(outer, inner, z0, z1, mat, bevel=.06):
    k = len(outer); v = [(x, y, z) for z in (z0, z1) for ring in (outer, inner) for x, y in ring]; f = []
    for i in range(k):
        j = (i + 1) % k
        f += [(2*k + i, 2*k + j, 3*k + j, 3*k + i), (i, j, 2*k + j, 2*k + i), (k + j, k + i, 3*k + i, 3*k + j)]
    return mesh('frame', v, f, mat, bevel)

def base(area, mat, z=0.0, grow=.45):
    x, y, w, h = area; return mesh('base', [(x - grow, y - grow, z), (x + w + grow, y - grow, z), (x + w + grow, y + h + grow, z), (x - grow, y + h + grow, z)], [(0, 1, 2, 3)], mat)

def words(text, cx, cy, height, mat, z=0.0, raise_=.16, spacing=1.12):
    c = bpy.data.curves.new(text, 'FONT'); c.body = text; c.font = bpy.data.fonts.load(FONT, check_existing=True); c.size = 1; c.space_character = spacing
    c.align_x = 'CENTER'; c.offset = .022; c.resolution_u = 6; o = bpy.data.objects.new(text, c); bpy.context.collection.objects.link(o); bpy.context.view_layer.update()
    y0, y1 = min(p[1] for p in o.bound_box), max(p[1] for p in o.bound_box); k = height / (y1 - y0)
    c.size = k; c.offset = .022 * k; c.extrude = raise_; c.bevel_depth = .05; c.bevel_resolution = 1; c.materials.append(mat)
    bpy.context.view_layer.update(); xs = [p[0] for p in o.bound_box]; ys = [p[1] for p in o.bound_box]
    o.location = (cx - (min(xs) + max(xs)) / 2, cy - (min(ys) + max(ys)) / 2, z); return o

def mail(cx, cy, height, mat, z=0.0):
    """The word MAIL from plain strokes. Letters are drawn on a 1-high grid; overlapping strokes share one top."""
    s = .2; strokes = []
    def bar(x, *q): strokes.append([(x + a, b) for a, b in q])
    bar(0, (0, 0), (s, 0), (s, 1), (0, 1)); bar(0, (.9 - s, 0), (.9, 0), (.9, 1), (.9 - s, 1)); bar(0, (.35, .28), (.55, .28), (.235, 1), (0, 1)); bar(0, (.35, .28), (.55, .28), (.9, 1), (.665, 1))
    bar(1.08, (0, 0), (.215, 0), (.54, 1), (.33, 1)); bar(1.08, (.655, 0), (.87, 0), (.54, 1), (.33, 1)); bar(1.08, (.2, .2), (.67, .2), (.62, .37), (.25, .37))
    bar(2.13, (0, 0), (s, 0), (s, 1), (0, 1)); bar(2.55, (0, 0), (s, 0), (s, 1), (0, 1)); bar(2.55, (0, 0), (.6, 0), (.6, .19), (0, .19)); w = 3.15
    for i, q in enumerate(strokes): plate([(cx + (a - w/2)*height, cy + (b - .5)*height) for a, b in q], z - .01, z + .16 + i*.004, mat, .05)       # a hair apart, so no two tops share a plane

def disc(x, y, r, z1, mat, n=28): return plate([(x + r * math.cos(math.tau * i / n), y + r * math.sin(math.tau * i / n)) for i in range(n)], -.01, z1, mat, min(.12, z1 / 2))

def envelope(cx, cy, w, h, mat, dark):
    x0, x1, y0, y1 = cx - w/2, cx + w/2, cy - h/2, cy + h/2; plate(rrect(x0, y0, x1, y1, .35), -.01, .16, mat, .07)
    g = .16; d = w * .055       # the flap is one bent line
    mesh('flap', [(x0 + .5, y1 - .45, g + .01), (cx, cy - h*.08, g + .01), (x1 - .5, y1 - .45, g + .01), (x1 - .5, y1 - .45 - d*1.5, g + .01), (cx, cy - h*.08 - d*1.5, g + .01), (x0 + .5, y1 - .45 - d*1.5, g + .01)],
         [(0, 5, 4, 1), (1, 4, 3, 2)], dark)

def bake(name):
    sc = bpy.context.scene; sc.render.engine = 'CYCLES'; sc.cycles.device = 'CPU'; sc.cycles.use_denoising = False; sc.cycles.max_bounces = 0
    sc.render.resolution_x = sc.render.resolution_y = 1024; sc.render.film_transparent = False; sc.world = None; sc.cycles.filter_width = 1.1
    sc.render.image_settings.file_format = 'PNG'; sc.render.image_settings.color_depth = '8'; sc.render.dither_intensity = 0
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); bpy.context.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = S; cam.location = (S/2, S/2, 20)
    for p in ('color', 'normal', 'roughness', 'metalness', 'ao'):
        for k in PASS.values(): k['links'].new(k[p], k['to'])
        sc.view_settings.view_transform = 'Standard' if p == 'color' else 'Raw'; sc.cycles.samples = 20 if p == 'ao' else 32
        sc.render.image_settings.color_mode = 'RGB' if p in ('color', 'normal') else 'BW'
        sc.render.filepath = os.path.join(OUT, f'{name}_{p}.png'); bpy.ops.render.render(write_still=True); print('WROTE', sc.render.filepath)

def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True); PASS.clear()

BLUE, WHITE, BRASS, DARK = (.017, .066, .22), (.74, .75, .73), (.66, .42, .14), (.035, .038, .045)

def common(R):
    blue = material('blue', BLUE, .38, bump=.006, bump_scale=5); white = material('white', WHITE, .35, vary=.03, bump=.004, bump_scale=5)
    mesh('gutter', [(-9, -9, -.7), (S + 9, -9, -.7), (S + 9, S + 9, -.7), (-9, S + 9, -.7)], [(0, 1, 2, 3)], blue)       # so small mips never pick up black
    brass = material('brass', BRASS, .3, 1, vary=.1, bump=.004, bump_scale=14); dark = material('dark', DARK, .6, .0, vary=.15, bump=.02, bump_scale=12)
    base(R['blue'], blue); base(R['white'], white); base(R['brass'], brass); base(R['dark'], dark); return blue, white, brass, dark

def sheet_box():
    fresh(); blue, white, brass, dark = common(BOX); base(BOX['void'], material('void', (.004, .004, .005), .9))
    low = material('low', BLUE, .38, bump=.006, bump_scale=5, dirt=1.0)
    # Lower front: a collection door set in a gap, three hinge knuckles, a lock plate and a raised letter.
    x, y, w, h = BOX['low_front']; cx = x + w/2
    o, i = rrect(cx - 6.9, y + 2.4, cx + 6.9, y + h - 2.4, 1.2), rrect(cx - 6.65, y + 2.65, cx + 6.65, y + h - 2.65, .95)
    face = base(BOX['low_front'], low, -.35); face.data.materials[0] = dark
    k = len(o); outer = rrect(x - .45, y - .45, x + w + .45, y + h + .45, .05); frame(outer, o, -.35, 0, low, .07); plate(i, -.35, .02, low, .09)
    for t in (.2, .5, .8): plate(rrect(cx - 7.25, y + h*t - .9, cx - 6.3, y + h*t + .9, .3), -.01, .3, brass, .14)
    envelope(cx, y + h*.6, 6.2, 4.1, white, blue)
    # Lower side: one shallow pressed panel.
    x, y, w, h = BOX['low_side']; cx = x + w/2; base(BOX['low_side'], low, -.16)
    frame(rrect(x - .45, y - .45, x + w + .45, y + h + .45, .05), rrect(cx - 5.9, y + 2.4, cx + 5.9, y + h - 2.4, 1.2), -.16, 0, low, .15)
    for a in ('band_front', 'band_side'):
        x, y, w, h = BOX[a]; base(BOX[a], white); mail(x + w/2, y + h/2, 4.2, blue)
    # The personal box is drawn at twice the size: panel, white band, word.
    for a, tw in (('own_side', None), ('own_front', 1)):
        x, y, w, h = BOX[a]; cx = x + w/2; base(BOX[a], blue); plate([(x - .45, y + 5), (x + w + .45, y + 5), (x + w + .45, y + 12.4), (x - .45, y + 12.4)], -.05, .12, white, .08)
        for q in (4.6, 12.2): plate([(x - .45, y + q), (x + w + .45, y + q), (x + w + .45, y + q + .6), (x - .45, y + q + .6)], -.05, .24, brass, .12)
        mail(cx, y + 8.7, 3.6 if tw else 4.4, blue, .12)
        if tw:      # the door gap runs around the whole front
            gap = material('gap', (.004, .008, .02), .8); frame(rrect(x + 1.55, y + 1.3, x + w - 1.55, y + h - .5, 1), rrect(x + 1.85, y + 1.6, x + w - 1.85, y + h - .8, .8), .0, .13, gap, 0)
    bake('post_box')

def sheet_board():
    fresh(); random.seed(4); blue, white, brass, dark = common(BOARD); base(BOARD['cork'], material('cork', (.36, .19, .085), .92, vary=.12, scale=1, bump=.09, bump_scale=7, cork=True))
    x, y, w, h = BOARD['cork']; hole = material('hole', (.05, .025, .012), .95)
    frame(rrect(x - 1, y - 1, x + w + 1, y + h + 1, .1), rrect(x + .02, y + .02, x + w - .02, y + h - .02, .05), 0, .5, blue, 0)
    for _ in range(70): a, b = random.uniform(x + 2, x + w - 2), random.uniform(y + 2, y + h - 2); mesh('hole', [(a - .07, b - .07, .02), (a + .07, b - .07, .02), (a + .07, b + .07, .02), (a - .07, b + .07, .02)], [(0, 1, 2, 3)], hole)
    x, y, w, h = BOARD['head']; base(BOARD['head'], white); words('NOTICES', x + w/2, y + h/2, 5.7, blue, spacing=1.2)
    for s in (0, 1):        # a brass rule on each side of the word
        a, b = (x + 3.5, x + w/2 - 21.5) if not s else (x + w/2 + 21.5, x + w - 3.5); plate(rrect(a, y + h/2 - .4, b, y + h/2 + .4, .38), -.01, .16, brass, .08)
    ink = material('ink', (.05, .055, .07), .8, vary=.2); tint = {'note_a': (.80, .78, .70), 'note_b': (.78, .67, .36), 'note_c': (.52, .66, .78)}
    for a, c in tint.items():       # paper with a heading bar, lines for writing, no words
        x, y, w, h = BOARD[a]; base(BOARD[a], material(a, c, .85, vary=.05, scale=3, bump=.01, bump_scale=3))
        def bar(u0, v0, u1, v1, m=ink): mesh('bar', [(x+u0, y+v0, .01), (x+u1, y+v0, .01), (x+u1, y+v1, .01), (x+u0, y+v1, .01)], [(0, 1, 2, 3)], m)
        bar(1.3, h - 3, w - 2.6, h - 2.1, blue if a != 'note_c' else ink); v = h - 4.4
        if a == 'note_b': bar(1.3, 4.6, w - 1.3, h - 3.9, dark); v = 3.6
        while v > 1.3: bar(1.3, v - .22, w - 1.3 - random.choice((0, .4, 1.1, 2.8)), v); v -= .85
    bake('post_board')

# ---------------------------------------------------------------- models

class Part:
    """Faces with their own UVs. Every plain face takes a piece of a strip; faces with an area get that area."""
    def __init__(self, sheet): self.v, self.f, self.uv, self.flat, self.R = [], [], [], [], sheet; self.n = 0
    def face(self, pts, uv): b = len(self.v); self.v += [tuple(p) for p in pts]; self.f.append(tuple(range(b, b + len(pts)))); self.uv.append([(u / S, w / S) for u, w in uv])
    def strip(self, pts, strip):
        """Longest edge along the strip, at true size; squeezed only when the face is higher than the strip."""
        p = [Vector(q) for q in pts]; e = max((p[(i + 1) % len(p)] - p[i] for i in range(len(p))), key=lambda q: q.length).normalized()
        nor = sum(((p[i] - p[0]).cross(p[i + 1] - p[0]) for i in range(1, len(p) - 1)), Vector()).normalized(); k = nor.cross(e)
        a, b = [q.dot(e) for q in p], [q.dot(k) for q in p]; x, y, w, h = self.R[strip]; m = .35; self.n += 1
        ka, kb = min(1, (w - 2*m) / max(max(a) - min(a), 1e-6)), min(1, (h - 2*m) / max(max(b) - min(b), 1e-6))
        ox = x + m + random.random() * max(0, w - 2*m - (max(a) - min(a)) * ka); oy = y + m + random.random() * max(0, h - 2*m - (max(b) - min(b)) * kb)
        self.face(pts, [(ox + (i - min(a)) * ka, oy + (j - min(b)) * kb) for i, j in zip(a, b)])

    def tube(self, w, d, r, levels, strip, seg=3, at=(0, 0), top=True, bottom=False, areas=None):
        """Upright rounded box: width Y, depth X. levels = (z, grow). areas = (front, side, back) areas for the main level pair."""
        def ring(z, g):
            q = [(x + at[0], y + at[1], z) for x, y in rrect(-d/2 - g, -w/2 - g, d/2 + g, w/2 + g, max(r + g, .05), seg)]; return q
        rings = [ring(z, g) for z, g in levels]; k = len(rings[0]); main = max(range(len(levels) - 1), key=lambda i: levels[i + 1][0] - levels[i][0])
        for li in range(len(rings) - 1):
            lo, hi = rings[li], rings[li + 1]
            if areas and li == main:
                # Sides meet in the middle of each rounded corner; seg is even here.
                g = levels[li][1]; h2 = seg // 2; c = seg + 1
                for q, name in enumerate(('right', 'back', 'left', 'front')):       # corner q middle to corner q+1 middle: +Y, -X, -Y, +X
                    ids = [(q*c + h2 + i) % k for i in range(c + 1)]; area = areas[{'front': 0, 'left': 1, 'right': 1, 'back': 2}[name]]
                    run = [0.0]
                    for a, b in zip(ids, ids[1:]): run.append(run[-1] + math.dist(lo[a], lo[b]))
                    for i in range(c):
                        a, b = ids[i], ids[i + 1]; quad = [lo[a], lo[b], hi[b], hi[a]]
                        if area in ('blue', 'white', 'brass', 'dark'): self.strip(quad, area); continue
                        x, y, aw, ah = self.R[area]; u0, u1 = x + aw*run[i]/run[-1], x + aw*run[i + 1]/run[-1]; self.face(quad, [(u0, y), (u1, y), (u1, y + ah), (u0, y + ah)])
            else:
                for i in range(k): j = (i + 1) % k; self.strip([lo[i], lo[j], hi[j], hi[i]], strip)
        if top: self.strip(rings[-1], strip)
        if bottom: self.strip(rings[0][::-1], strip)

    def box(self, x0, x1, y0, y1, z0, z1, strip, ch=.12, skip=''):
        """Box with chamfered edges, its corners cut; faces named in skip (x X y Y z Z) are hidden and left out."""
        lo, hi = (x0, y0, z0), (x1, y1, z1); c = {}
        def pt(s, ax): return tuple((hi[i] if s[i] > 0 else lo[i]) - (0 if i == ax else s[i]*ch) for i in range(3))
        for s in [(a, b, d) for a in (-1, 1) for b in (-1, 1) for d in (-1, 1)]:
            for ax in range(3): c[s, ax] = pt(s, ax)
        mid = Vector([(a + b)/2 for a, b in zip(lo, hi)])
        def add(p):
            q = [Vector(i) for i in p]; nor = (q[1] - q[0]).cross(q[2] - q[0])
            self.strip(p if nor.dot(sum(q, Vector())/len(q) - mid) > 0 else p[::-1], strip)
        for ax in range(3):
            b, d = [i for i in range(3) if i != ax]
            for s in (-1, 1):
                if 'xXyYzZ'[ax*2 + (s > 0)] in skip: continue
                q = []
                for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1)): t = [0]*3; t[ax] = s; t[b] = u; t[d] = v; q.append(c[tuple(t), ax])
                add(q)
            for u in (-1, 1):       # the chamfers along this axis
                for v in (-1, 1):
                    if 'xXyYzZ'[b*2 + (u > 0)] in skip or 'xXyYzZ'[d*2 + (v > 0)] in skip: continue
                    t0, t1 = [0]*3, [0]*3
                    for t, s in ((t0, -1), (t1, 1)): t[ax] = s; t[b] = u; t[d] = v
                    add([c[tuple(t0), b], c[tuple(t1), b], c[tuple(t1), d], c[tuple(t0), d]])
        if not skip:
            for s in [k[0] for k in c if k[1] == 0]: add([c[s, 0], c[s, 1], c[s, 2]])

    def arch(self, w, d, z, eave, rise, strip, seg=14, ch=.3, under=True):
        """The set's shared roof: a shallow barrel across Y with a straight eave."""
        R = (w*w/4 + rise*rise) / (2*rise); a = math.asin(min(1, w/2/R)); zc = z + eave + rise - R
        def sec(g): return [(w/2 - g, z + g)] + [((R - g)*math.sin(t), zc + (R - g)*math.cos(t)) for t in [math.asin((w/2 - g)/(R - g))*(1 - 2*i/seg) for i in range(seg + 1)]] + [(-w/2 + g, z + g)]
        o, i = sec(0), sec(ch); k = len(o); X = d/2
        for q in range(k):
            r = (q + 1) % k
            if q == k - 1 and not under: continue
            self.strip([(X - ch, *o[q]), (-X + ch, *o[q]), (-X + ch, *o[r]), (X - ch, *o[r])], strip)
            self.strip([(X, *i[q]), (X - ch, *o[q]), (X - ch, *o[r]), (X, *i[r])], strip); self.strip([(-X, *i[q]), (-X + ch, *o[q]), (-X + ch, *o[r]), (-X, *i[r])][::-1], strip)
        self.strip([(X, *p) for p in i], strip); self.strip([(-X, *p) for p in i[::-1]], strip)

    def knob(self, x, y, z, r, depth, strip, n=12, axis='x', sign=1):
        """Round boss on a face: axis x (front or back) or y (a side)."""
        def P(t, rad, h): a, b = rad*math.cos(t), rad*math.sin(t); return (x + sign*h, y + a, z + b) if axis == 'x' else (x + a, y + sign*h, z + b)
        T = [math.tau*i/n for i in range(n)]; prof = [(r, 0), (r, depth*.7), (r*.78, depth)]
        flip = (axis == 'x') == (sign > 0)
        def add(q): self.strip(q if flip else q[::-1], strip)
        for (r0, h0), (r1, h1) in zip(prof, prof[1:]):
            for i in range(n): a, b = T[i], T[(i + 1) % n]; add([P(a, r0, h0), P(b, r0, h0), P(b, r1, h1), P(a, r1, h1)])
        add([P(t, prof[-1][0], prof[-1][1]) for t in T])

    def slot(self, x, z, w, h, out, rim=.75):
        """Letter opening on the front: brass rim, dark inside, brass hood above."""
        a, b = w/2, h/2; self.strip([(x + .06, -a, z - b), (x + .06, a, z - b), (x + .06, a, z + b), (x + .06, -a, z + b)], 'void')
        O, I = [(-a - rim, z - b - rim), (a + rim, z - b - rim), (a + rim, z + b + rim), (-a - rim, z + b + rim)], [(-a, z - b), (a, z - b), (a, z + b), (-a, z + b)]
        c = rim*.25; M, X = [(y + c*(1 if y < 0 else -1), q + c*(1 if q < z else -1)) for y, q in O], x + rim*.8
        for i in range(4):
            j = (i + 1) % 4
            self.strip([(x, *O[i]), (x, *O[j]), (X - c, *O[j]), (X - c, *O[i])], 'brass'); self.strip([(X - c, *O[i]), (X - c, *O[j]), (X, *M[j]), (X, *M[i])], 'brass')
            self.strip([(X, *M[i]), (X, *M[j]), (X, *I[j]), (X, *I[i])], 'brass'); self.strip([(X, *I[i]), (X, *I[j]), (x, *I[j]), (x, *I[i])], 'brass')
        z1 = z + b + rim*.9; z0 = z + b*.55; y = a + rim*.7; t = rim*.3; e = X + out      # hood: a bent plate with two cheeks
        self.strip([(x, -y, z1 + t), (e, -y, z0 + t), (e, y, z0 + t), (x, y, z1 + t)], 'brass'); self.strip([(X - .02, -y, z1 - .2), (X - .02, y, z1 - .2), (e, y, z0), (e, -y, z0)], 'brass')
        self.strip([(e, -y, z0), (e, y, z0), (e, y, z0 + t), (e, -y, z0 + t)], 'brass')
        self.strip([(x, -y, z1 - .2), (e, -y, z0), (e, -y, z0 + t), (x, -y, z1 + t)], 'brass'); self.strip([(x, y, z1 - .2), (x, y, z1 + t), (e, y, z0 + t), (e, y, z0)], 'brass')

    def write(self, name, comment, mat):
        me = bpy.data.meshes.new(name); me.from_pydata(self.v, [], self.f); layer = me.uv_layers.new(name='UVMap'); i = 0
        for u in self.uv:
            for q in u: layer.data[i].uv = q; i += 1
        import bmesh
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0005); bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
        for f in bm.faces: f.smooth = True
        for e in bm.edges: e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(4) < math.radians(50)
        bm.to_mesh(me); bm.free(); o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o)
        w = o.modifiers.new('w', 'WEIGHTED_NORMAL'); w.keep_sharp = True; w.weight = 80; t = o.modifiers.new('t', 'TRIANGULATE'); t.keep_custom_normals = True
        ev = o.evaluated_get(bpy.context.evaluated_depsgraph_get()); m = bpy.data.meshes.new_from_object(ev); o.modifiers.clear(); o.data = m; me = m
        L = [f'# DarkRP Next {comment}, generated by models/drn/comms/build_post.py (original design)']; V, T, N = {}, {}, {}; F = []
        def idx(d, k): return d.setdefault(k, len(d) + 1)
        fmt = lambda q: ' '.join(f'{0.0 + round(c, 4):g}' for c in q); uv = me.uv_layers[0].data; cn = me.corner_normals
        for p in me.polygons:
            F.append('f ' + ' '.join(f'{idx(V, fmt(me.vertices[me.loops[c].vertex_index].co.yzx))}/{idx(T, fmt(uv[c].uv))}/{idx(N, fmt(cn[c].vector.yzx))}' for c in p.loop_indices))
        L += ['v ' + k for k in V] + ['vt ' + k for k in T] + ['vn ' + k for k in N] + ['usemtl ' + mat] + F
        open(os.path.join(OUT, name + '.obj'), 'w', newline='\n').write('\n'.join(L) + '\n')
        co = [v.co for v in me.vertices]; print('MODEL', name, len(me.polygons), 'triangles', [(round(min(c[i] for c in co), 2), round(max(c[i] for c in co), 2)) for i in range(3)])

def collection_box():
    p = Part(BOX); w, d, r = 20, 18, 3; ring = dict(w=w, d=d, r=r)
    p.tube(**ring, levels=[(0, .7), (3.2, .7), (3.7, .2), (4, .2)], strip='dark', seg=6, top=False)
    p.tube(**ring, levels=[(3.9, 0), (29.5, 0)], strip='blue', seg=6, top=False, areas=('low_front', 'low_side', 'low_side'))
    for z in (29.4, 37): p.tube(**ring, levels=[(z, -.02), (z + .15, .5), (z + .45, .5), (z + .6, -.02)], strip='brass', seg=6, top=False)
    p.tube(**ring, levels=[(29.8, .25), (37.2, .25)], strip='white', seg=6, top=False, areas=('band_front', 'band_side', 'white'))
    p.tube(**ring, levels=[(37.4, 0), (46.4, 0)], strip='blue', seg=6, top=False, areas=('blue', 'blue', 'blue'))
    p.tube(**ring, levels=[(45.9, 0), (46.2, .45), (47.02, .45)], strip='brass', seg=6, top=False)
    p.arch(22.4, 20, 47, 1.5, 4.6, 'blue', seg=16); p.slot(9, 41.3, 12.6, 1.8, 1.5)
    p.knob(9, 4.6, 16.75, 1.0, .5, 'brass', 16); p.knob(9.48, 4.6, 16.75, .38, .06, 'void', 8)
    p.write('mailbox', 'street collection mailbox', 'post_box')

def personal_box():
    p = Part(BOX); body = dict(w=9, d=17, r=1)
    p.tube(8, 8, 1, [(0, 0), (.8, 0), (1.1, -.3)], 'dark')
    for x in (-2.8, 2.8):
        for y in (-2.8, 2.8): p.tube(.9, .9, .3, [(1.05, 0), (1.4, 0), (1.5, -.1)], 'brass', seg=1, at=(x, y))
    p.tube(3.2, 3.2, .6, [(1, 0), (37.05, 0)], 'blue', top=False)
    p.tube(3.2, 3.2, .6, [(1.05, .7), (1.9, .7), (2.3, .1)], 'brass', top=False); p.tube(3.2, 3.2, .6, [(35.2, .1), (35.7, .7), (37.02, .7)], 'brass', top=False)
    p.tube(**body, levels=[(36.7, -.3), (37, 0), (46, 0)], strip='blue', seg=4, top=False, bottom=True, areas=('own_front', 'own_side', 'blue'))
    p.tube(**body, levels=[(45.6, 0), (45.75, .25), (46.02, .25)], strip='brass', seg=4, top=False); p.arch(10.4, 18.4, 46, .8, 2.4, 'blue', seg=12, ch=.18)
    p.slot(8.5, 44.35, 4.4, .75, .7, .32); p.knob(8.5, 0, 38.3, .5, .7, 'brass', 12)
    p.knob(-5.6, -4.5, 44.3, .6, 1.1, 'brass', 12, 'y', -1); p.box(-5.85, -5.35, -5.55, -5.3, 44.3, 52.4, 'brass', .06); p.box(-5.6, -2.0, -5.57, -5.28, 50, 52.5, 'white', .05)
    p.write('mailbox_personal', 'personal mailbox', 'post_box')

def notice_board():
    p = Part(BOARD); rot = random.Random(9)
    for y in (-39, 39):
        p.tube(5.4, 11, 1.2, [(0, 0), (1.5, 0), (2, -.5)], 'dark', at=(0, y)); p.tube(3.6, 3.6, .6, [(1.9, 0), (82.05, 0)], 'blue', at=(0, y), top=False)
        p.tube(3.6, 3.6, .6, [(1.95, .7), (2.9, .7), (3.3, .1)], 'brass', at=(0, y), top=False); p.tube(3.6, 3.6, .6, [(80.6, .1), (81, .6), (82.02, .6)], 'brass', at=(0, y), top=False)
    p.box(-2, 2, -37.4, 37.4, 27.5, 30, 'blue', .25, 'yY'); p.box(-2, 2, -37.4, 37.4, 69, 71.1, 'blue', .25, 'yY')
    for a, b in ((-37.3, -34.7), (34.7, 37.3)): p.box(-2, 2, a, b, 29.9, 69.1, 'blue', .25, 'zZ')
    for z in (71, 81.4): p.box(-2.25, 2.25, -37.4, 37.4, z, z + .62, 'brass', .15, 'yY')
    for s in (-1, 1):       # both faces are alike
        def quad(area, X, w, z0, z1): x, y, aw, ah = BOARD[area]; p.face([(s*X, -s*w, z0), (s*X, s*w, z0), (s*X, s*w, z1), (s*X, -s*w, z1)], [(x, y), (x + aw, y), (x + aw, y + ah), (x, y + ah)])
        quad('cork', 1.2, 34.7, 30, 69); quad('head', 1.85, 37.2, 71.5, 81.5)
        for y0, y1, z0, z1 in ((-34.7, 34.7, 30, 30.5), (-34.7, 34.7, 68.5, 69), (-34.7, -34.2, 30.5, 68.5), (34.2, 34.7, 30.5, 68.5)):       # a brass bead inside the frame
            X = 1.55; p.box(min(s*1.15, s*X), max(s*1.15, s*X), y0, y1, z0, z1, 'brass', .1, 'x' if s > 0 else 'X')
        for area, y, z, w, h, lean in (('note_a', -25, 53, 11, 12.5, -3), ('note_c', -10.5, 45, 11, 12.5, 2), ('note_b', 3.5, 54, 11, 12.5, -1.5), ('note_a', 25.5, 47.5, 11, 12.5, 3), ('note_c', 14.5, 41, 8.8, 10, -4)):
            c, n = math.cos(math.radians(lean)), math.sin(math.radians(lean)); x, v, aw, ah = BOARD[area]
            def at(u, q, X): a, b = u*w, q*h; return (s*X, s*(y + a*c - b*n), z + a*n + b*c)
            rows = [(.5, 1.27), (-.15, 1.29), (-.5, 1.55)]      # the bottom edge lifts a little
            for (t, X0), (b, X1) in zip(rows, rows[1:]):
                q = [at(-.5, b, X1), at(.5, b, X1), at(.5, t, X0), at(-.5, t, X0)]; uv = [(x, v + ah*(b + .5)), (x + aw, v + ah*(b + .5)), (x + aw, v + ah*(t + .5)), (x, v + ah*(t + .5))]
                p.face(q, uv); p.face(q[::-1], uv[::-1])
            X, Y, Z = at(0, .5 - .9/h, 1.27); p.knob(X, Y, Z, .38, .45, 'brass', 8, 'x', s)
    p.arch(84, 9, 82, 1.4, 4.2, 'blue', seg=18); p.write('bulletin_board', 'notice board', 'post_board')

if 'textures' in JOBS or 'box' in JOBS: sheet_box()
if 'textures' in JOBS or 'board' in JOBS: sheet_board()
if 'models' in JOBS:
    fresh(); random.seed(1); collection_box(); personal_box(); notice_board(); bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'post.blend')) if 'blend' in JOBS else None
