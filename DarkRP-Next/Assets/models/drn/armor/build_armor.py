"""DarkRP Next body armor: five original vests cut to one shared human skeleton.

Run:  blender -b --python build_armor.py [-- <citizen Assets/models> <output folder> <levels, e.g. 1,2> <preview folder>]
Previews show the real idle and weapon-holding poses, and TEAR lines say how far a pose stretches the vest.
Output defaults to this folder. The fit comes from fit.npz beside this file; fit_armor.py measures it again.

Every player body in this engine (male, female and the human skins) is models/citizen_human/human.vmdl: one skeleton,
one rest pose. The bodies and clothes of the engine's citizen addon are only MEASURED (ray casts and skin weights); none of
their geometry is copied. Each vest clears the thickest of them in every pose, so one mesh fits every body.
Three cuts per level: armor_<n>.fbx over shirts, _over over jackets, coats and thick outfits, _big over a padded costume.
Blender space: metres, front -Y, player's left +X, Z up.
"""
import bpy, sys, os, glob, math
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
CIT = ARGS[0] if ARGS else os.path.expanduser('~/Documents/Codex/2026-12-21/gr/outputs/sbox/game/addons/citizen/Assets/models')
OUT = ARGS[1] if len(ARGS) > 1 else HERE
LEVELS = [int(x) for x in ARGS[2].split(',')] if len(ARGS) > 2 else [1, 2, 3, 4, 5]
PREVIEW = ARGS[3] if len(ARGS) > 3 else None
BODIES = ['citizen_human/bodies/male/citizen_human_body_male.fbx', 'citizen_human/bodies/female/citizen_human_body_female.fbx']
LOD_NAMES = ('LOD1', 'LOD2', 'LOD3')

def fresh(): bpy.ops.wm.read_factory_settings(use_empty=True)

def load(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    return [o for o in bpy.data.objects if o not in before]

# ---- fit ---------------------------------------------------------------------------------------------------------
# fit.npz (made by fit_armor.py): how far the thickest clothing reaches on every line of the vest's grid over all garments
# and poses, and the bone weights of the cloth on that line. TH/ZS: rings round the chest; XS/PH: arcs over the shoulders.
CUTS = ('', '_over', '_big'); STRAP_Z = 1.30
FIT = np.load(os.environ.get('ARMOR_FIT') or os.path.join(HERE, 'fit.npz')); TH, ZS, XS, PH = (FIT[k] for k in ('TH', 'ZS', 'XS', 'PH')); BONES = [str(b) for b in FIT['bones']]

def lerp2(a, xs, ys, x, y, wrap=False):
    fx = (x - xs[0]) / (xs[1] - xs[0]); fy = min(max((y - ys[0]) / (ys[1] - ys[0]), 0), len(ys) - 1.001)
    if wrap: fx %= len(xs)
    else: fx = min(max(fx, 0), len(xs) - 1.001)
    i, j = int(fx), int(fy); u, v = fx - i, fy - j; i %= len(xs); i2 = (i + 1) % len(xs)
    return (a[i, j]*(1-u) + a[i2, j]*u)*(1-v) + (a[i, j+1]*(1-u) + a[i2, j+1]*u)*v

# ---- build -------------------------------------------------------------------------------------------------------
MATS = ['fabric', 'webbing', 'plate']

def top4(w):
    top = sorted(w.items(), key=lambda q: -q[1])[:4]; top = [q for q in top if q[1] > .02*top[0][1]]; t = sum(q for _, q in top)
    return {n: q / t for n, q in top}

class Vest:
    def __init__(self, cut, detail, strap_x=.112):
        self.strap_x, self.detail, self.lift = strap_x, detail, 0      # lift: the panel's thickness, for the strap ends on it
        self.ring, self.strapmap, self.wring, self.wstrap = (FIT[k + cut] for k in ('ring', 'strap', 'wring', 'wstrap'))
        self.v, self.f, self.m, self.uv, self.w = [], [], [], [], []

    # surfaces: (a, b, offset) -> point. a and b are metres along the surface near the front.
    def around(self, a, z, off):
        th = a / .15
        r = lerp2(self.ring, TH, ZS, th, z, True) + off
        return Vector((math.sin(th)*r, -math.cos(th)*r, z))
    def over(self, x, s, off):
        p = s / .16 + math.pi / 2
        r = lerp2(self.strapmap, XS, PH, x, p) + off
        y, z = -math.cos(p)*r, STRAP_Z + math.sin(p)*r
        k = min(max((1.45 - z)/.05, 0), 1); k = k*k*(3-2*k)     # the ends lie on the panels: go over into their surface
        k *= min(max((50 - math.degrees(math.atan2(abs(x), abs(y) + 1e-9)))/12, 0), 1)      # not at the armpit, where the panels do not reach
        if k:
            q = lerp2(self.ring, TH, ZS, math.atan2(x, -y), z, True) + off + self.lift
            y += (math.copysign(math.sqrt(max(q*q - x*x, 0)), y) - y)*k
        return Vector((x, y, z))

    def follow(self, a, b, over):
        """The smoothed weights of the clothing under this point, so the vest and the cloth move together. (Following the
        spine only let the cloth of a moving shoulder blade through; the nearest skin alone tore the panels at the armpit.)
        Over the plate area and on top of the shoulders it is one fixed weighting, so plates, webbing and pouches never bend."""
        w = lerp2(self.wstrap, XS, PH, a, b/.16 + math.pi/2) if over else lerp2(self.wring, TH, ZS, a/.15, b, True)
        return top4({BONES[i]: float(w[i]) for i in np.flatnonzero(w > 1e-4)})

    def pad(self, surf, a0, a1, b0, b1, off, thick, mat='fabric', bevel=.004, corner=.012, step=.018, puff=0, rigid=False,
            shape=None, lod=2, closed=False):
        """A rounded block lying on a surface. shape(s,t) -> (a,b) replaces the plain rectangle (s,t in -1..1).
        lod: the last detail level that still has this piece."""
        if self.detail > lod: return
        step *= (1.35, 2.3, 3.8)[self.detail]
        la, lb = abs(a1-a0), abs(b1-b0); nu, nv = max(2, round(la/step)), max(2, round(lb/step))
        place = shape or (lambda s, t: ((a0+a1)/2 + s*(a1-a0)/2, (b0+b1)/2 + t*(b1-b0)/2))
        def rnd(s, t):
            ra, rb = min(2*corner/la, 1), min(2*corner/lb, 1); x, y = abs(s) - (1-ra), abs(t) - (1-rb)
            if x > 0 and y > 0:
                n = math.hypot(x/ra, y/rb); m = max(x/ra, y/rb)
                s, t = math.copysign(1-ra + x*m/n, s), math.copysign(1-rb + y*m/n, t)
            return s, t
        ia, ib = 1 - 2*bevel/la, 1 - 2*bevel/lb
        base, ab = len(self.v), []
        def put(s, t, o):
            s, t = rnd(s, t); a, b = place(s, t); p = surf(a, b, o); ab.append((a, b))
            self.v.append(p); self.uv.append((a/.09, b/.09)); return len(self.v) - 1
        top = [[put((2*i/nu-1)*ia, (2*j/nv-1)*ib, off + thick + puff*(1-(2*i/nu-1)**2)*(1-(2*j/nv-1)**2)) for j in range(nv+1)] for i in range(nu+1)]
        loop = [(i, 0) for i in range(nu)] + [(nu, j) for j in range(nv)] + [(i, nv) for i in range(nu, 0, -1)] + [(0, j) for j in range(nv, 0, -1)]
        side = [put(2*i/nu-1, 2*j/nv-1, off + thick - bevel) for i, j in loop]
        foot = [put(2*i/nu-1, 2*j/nv-1, off) for i, j in loop]
        def face(*q): self.f.append(q); self.m.append(MATS.index(mat))
        for i in range(nu):
            for j in range(nv): face(top[i][j], top[i+1][j], top[i+1][j+1], top[i][j+1])
        n = len(loop)
        for k in range(n):
            q = (k+1) % n; tk, tq = top[loop[k][0]][loop[k][1]], top[loop[q][0]][loop[q][1]]
            face(side[k], side[q], tq, tk); face(foot[k], foot[q], side[q], side[k])
        if closed:
            under = [[put(2*i/nu-1, 2*j/nv-1, off) for j in range(nv+1)] for i in range(nu+1)]
            for i in range(nu):
                for j in range(nv): face(under[i][j], under[i][j+1], under[i+1][j+1], under[i+1][j])
        over = surf == self.over
        if rigid:       # stiff: one weighting for the whole piece, at its centre or at the given spot
            at = (sum(a for a, _ in ab)/len(ab), sum(b for _, b in ab)/len(ab)) if rigid is True else rigid
            self.w += [self.follow(*at, over)]*len(ab)
        else: self.w += [self.follow(a, b, over) for a, b in ab]

    # ---- garment parts
    def shell(self, thick, z0, wide, neck, mat='fabric'):
        """Front and back panels: full width below the armpit, narrowing to the straps, scooped at the neck."""
        self.lift = thick
        for back in (0, 1):
            mid = math.pi*.15*back
            top = (1.405 if not back else 1.425)
            def shape(s, t, mid=mid, top=top, back=back):
                x = (t+1)/2; scoop = neck*(1.15 if not back else .5)*max(0, 1-(s/.62)**2)
                z = z0 + x*(top - scoop - z0)
                k = min(max((z-1.14)/.12, 0), 1); k = k*k*(3-2*k)      # the armhole: clear of the cloth that folds at the armpit
                half = wide*(1-k) + .120*k
                return mid + s*half, z
            self.pad(self.around, -wide, wide, z0, top, 0, thick, mat, bevel=min(.005, thick*.45), corner=.02, step=.015, puff=.003, shape=shape, closed=True)
            # bound edge along the hem
            self.pad(self.around, mid-wide*.97, mid+wide*.97, z0+.001, z0+.013, thick-.001, .0035, 'webbing', bevel=.001, corner=.004, step=.02, lod=1)
    def straps(self, thick, width, pad=0):
        for sx in (-1, 1):
            x = sx*self.strap_x
            self.pad(self.over, x-width/2, x+width/2, -.165, .175, .001, thick, 'fabric', bevel=.003, corner=.008, step=.014, closed=True)
            if pad: self.pad(self.over, x-width/2-.006, x+width/2+.008, -.075, .075, thick, pad, 'fabric', bevel=.005, corner=.02, step=.014, puff=.004, closed=True, lod=1)
            self.pad(self.over, x-.014, x+.014, -.15, -.095, thick, .006, 'plate', bevel=.0015, corner=.004, step=.008, rigid=True, lod=0)
    def sidebands(self, z, height, thick, mat='webbing', a0=.165, a1=.31):
        for sx in (-1, 1): self.pad(self.around, sx*a0 if sx > 0 else -a1, sx*a1 if sx > 0 else -a0, z, z+height, .001, thick, mat, bevel=.002, corner=.005, step=.016, closed=True)
    def molle(self, mid, half, z0, z1, off, lod=0, rigid=True):
        z = z0
        while z + .02 <= z1:
            self.pad(self.around, mid-half, mid+half, z, z+.021, off+.0015, .0036, 'webbing', bevel=.0012, corner=.002, step=.015, lod=lod, rigid=rigid); z += .036
    def plate(self, mid, half, z0, z1, off, thick, mat='fabric', taper=.55):
        def shape(s, t):
            k = max(0, (t-.45)/.55); return mid + s*half*(1-(1-taper)*k), (z0+z1)/2 + t*(z1-z0)/2
        self.pad(self.around, -half, half, z0, z1, off, thick, mat, bevel=.007, corner=.014, step=.015, puff=.004, shape=shape, rigid=True)
    def pouch(self, a, z, w, h, off, depth, flap=True):
        self.pad(self.around, a-w/2, a+w/2, z, z+h, off, depth, 'fabric', bevel=.005, corner=.008, step=.02, rigid=True)
        if flap:
            self.pad(self.around, a-w/2-.002, a+w/2+.002, z+h*.62, z+h+.004, off+depth, .004, 'fabric', bevel=.0015, corner=.006, step=.02, rigid=True, lod=1)
            self.pad(self.around, a-.009, a+.009, z+h*.5, z+h*.86, off+depth+.004, .002, 'webbing', bevel=.0008, corner=.002, step=.03, rigid=True, lod=0)

BACK = math.pi*.15
def level(v, n):
    if n == 1:      # soft vest: thin, plain, side straps
        v.shell(.009, 1.035, .165, .05); v.straps(.008, .046)
        for z in (1.065, 1.15): v.sidebands(z, .042, .006)
    elif n == 2:    # duty vest: thicker, closed sides, radio, two pouches and a name strip
        v.shell(.015, 1.02, .19, .045); v.straps(.012, .056)
        v.sidebands(1.045, .115, .008, 'fabric', .18, .29); v.sidebands(1.085, .04, .011, 'webbing', .17, .30)
        v.pad(v.around, -.045, .045, 1.305, 1.335, .0165, .004, 'webbing', bevel=.001, corner=.003, step=.014, lod=1, rigid=True)
        v.pad(v.around, BACK-.085, BACK+.085, 1.29, 1.345, .0165, .004, 'webbing', bevel=.001, corner=.003, step=.014, lod=1, rigid=True)
        v.pouch(-.085, 1.06, .062, .085, .015, .02); v.pouch(-.015, 1.06, .062, .085, .015, .02)
        v.pouch(.10, 1.235, .048, .10, .015, .026, False)
    elif n == 3:    # plate carrier: front and back plates, webbing, three magazine pouches
        v.shell(.012, 1.04, .185, .045); v.straps(.012, .056, .007)
        v.sidebands(1.06, .105, .008, 'fabric', .17, .30)
        for m in (0, BACK): v.plate(m, .125, 1.075, 1.365, .010, .024)
        for z in (1.062, 1.095, 1.128): v.sidebands(z+.004, .021, .011, 'webbing', .185, .285)
        v.molle(0, .10, 1.22, 1.33, .036); v.molle(BACK, .11, 1.10, 1.33, .036)
        for a in (-.076, 0, .076): v.pouch(a, 1.075, .068, .125, .034, .026)
    elif n == 4:    # heavy carrier: side plates, shoulder pads, more storage, back pack
        v.shell(.014, 1.02, .185, .04); v.straps(.014, .066, .014)
        v.sidebands(1.03, .135, .008, 'fabric', .165, .305)
        for m in (0, BACK): v.plate(m, .135, 1.055, 1.37, .012, .030)
        for sx in (-1, 1): v.pad(v.around, sx*.2355-.062, sx*.2355+.062, 1.042, 1.158, .008, .008, 'fabric', bevel=.004, corner=.014, step=.018, puff=.002, rigid=(sx*.2355, 1.10))     # thin: hanging arms need the room
        v.molle(0, .108, 1.225, 1.34, .044); v.molle(BACK, .12, 1.07, 1.11, .044)
        for a in (-.078, 0, .078): v.pouch(a, 1.06, .07, .14, .042, .034)
        for sx in (-1, 1): v.molle(sx*.2355, .048, 1.052, 1.15, .017, rigid=(sx*.2355, 1.10))
        v.pad(v.around, BACK-.085, BACK+.085, 1.12, 1.345, .042, .036, 'fabric', bevel=.012, corner=.03, step=.02, puff=.008, rigid=True)
        v.pad(v.around, BACK-.05, BACK+.05, 1.15, 1.24, .080, .010, 'fabric', bevel=.004, corner=.012, step=.025, puff=.002, rigid=True, lod=1)
    else:           # assault armor: bare hard plates, collar, shoulder and groin guards
        v.shell(.016, 1.01, .19, .03); v.straps(.016, .074, .016)
        v.sidebands(1.02, .145, .008, 'fabric', .17, .30)
        for m in (0, BACK):
            v.plate(m, .145, 1.045, 1.375, .013, .020)
            v.plate(m, .128, 1.185, 1.360, .034, .018, 'plate', .6)
            v.pad(v.around, m-.118, m+.118, 1.125, 1.178, .034, .015, 'plate', bevel=.005, corner=.010, step=.02, lod=2, rigid=True)
            v.pad(v.around, m-.108, m+.108, 1.065, 1.118, .034, .014, 'plate', bevel=.005, corner=.010, step=.02, lod=2, rigid=True)
        for sx in (-1, 1):
            v.pad(v.around, sx*.2355-.062, sx*.2355+.062, 1.035, 1.158, .008, .009, 'plate', bevel=.005, corner=.018, step=.02, puff=.002, rigid=(sx*.2355, 1.10))
            # shoulder guard: three lames lying on the shoulder pad like roof tiles, moving with it as one piece
            x_in = v.strap_x + .006
            for k in range(3):
                x0 = sx*(x_in + k*.018); x1 = x0 + sx*.028
                v.pad(v.over, min(x0, x1), max(x0, x1), -.078+k*.004, .078-k*.004, .034-k*.002, .011-k*.0005, 'plate', bevel=.004, corner=.010, step=.014, closed=True, lod=2-(k == 1), rigid=(sx*.12, 0))
        # groin guard hangs from the hem
        v.pad(v.around, -.075, .075, .905, 1.03, .014, .012, 'fabric', bevel=.005, corner=.03, step=.018, puff=.003, rigid=True, closed=True)
        v.pad(v.around, -.052, .052, .925, 1.005, .026, .010, 'plate', bevel=.005, corner=.02, step=.02, rigid=True, lod=1)

COLORS = {1: (.045, .06, .10), 2: (.022, .024, .03), 3: (.30, .22, .13), 4: (.10, .12, .065), 5: (.05, .055, .06)}

def to_object(v, name, arm):
    me = bpy.data.meshes.new(name)
    inv = arm.matrix_world.inverted()
    me.from_pydata([inv @ p for p in v.v], [], v.f)
    for m in MATS: me.materials.append(bpy.data.materials.get(m) or bpy.data.materials.new(m))
    me.polygons.foreach_set('material_index', v.m)
    layer = me.uv_layers.new(name='UVMap')
    for l in me.loops: layer.data[l.index].uv = v.uv[l.vertex_index]
    me.polygons.foreach_set('use_smooth', [True]*len(me.polygons))
    me.set_sharp_from_angle(angle=math.radians(50))
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    o.parent = arm
    for i, w in enumerate(v.w):
        for bone, x in w.items():
            if x > .01: (o.vertex_groups.get(bone) or o.vertex_groups.new(name=bone)).add([i], x, 'REPLACE')
    o.modifiers.new('Armature', 'ARMATURE').object = arm
    return o

def textures():
    """Woven nylon and webbing: grey colour, normal and roughness, tiling."""
    def save(name, rgb):
        h, w = rgb.shape[:2]; im = bpy.data.images.new(name, w, h); px = np.ones((h, w, 4)); px[..., :3] = rgb
        im.colorspace_settings.name = 'Non-Color'; im.pixels = px[::-1].ravel().tolist(); im.filepath_raw = os.path.join(OUT, name + '.png'); im.file_format = 'PNG'; im.save()
    N = 256; y, x = np.mgrid[0:N, 0:N] / N; rng = np.random.default_rng(7)
    for name, c in (('armor_weave', 32), ('armor_webbing', 16)):
        u, v = x*c, y*c; over = (np.floor(u) + np.floor(v)) % 2 == 0
        if name == 'armor_webbing': over = (np.floor(u) + np.floor(v*2)) % 4 < 2
        h = np.where(over, np.sin((u % 1)*np.pi)*.6 + .4*np.sin((v % 1)*np.pi)**.5, np.sin((v % 1)*np.pi)*.6 + .4*np.sin((u % 1)*np.pi)**.5 - .15)
        gx, gy = (np.roll(h, -1, 1) - np.roll(h, 1, 1))*.9, (np.roll(h, -1, 0) - np.roll(h, 1, 0))*.9
        n = np.dstack([-gx, gy, np.ones_like(h)]); n /= np.linalg.norm(n, axis=2, keepdims=True)
        noise = rng.normal(0, .02, (N, N))
        save(name + '_color', np.repeat(np.clip(.62 + .33*h + noise, 0, 1)[..., None], 3, 2))
        save(name + '_normal', n*.5 + .5); save(name + '_roughness', np.repeat(np.clip(.93 - .1*h + noise, 0, 1)[..., None], 3, 2))

def main():
    bodies = [os.path.join(CIT, b) for b in BODIES]
    for cut in CUTS:
        for n in LEVELS:
            fresh(); objs = load(bodies[0]); arm = next(o for o in objs if o.type == 'ARMATURE'); body = [o for o in objs if o.type == 'MESH']
            made = []
            for d in range(3):
                v = Vest(cut, d, .122 if cut else .112); level(v, n); o = to_object(v, f'armor_LOD{d}', arm); made.append(o)
                print('BUILT', n, cut or 'shirt', 'LOD', d, 'tris', sum(len(f)-2 for f in v.f))
            bpy.ops.object.select_all(action='DESELECT')
            for o in made + [arm]: o.select_set(True)
            bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, f'armor_{n}{cut}.fbx'), use_selection=True, object_types={'ARMATURE', 'MESH'},
                add_leaf_bones=False, bake_anim=False, mesh_smooth_type='OFF', use_armature_deform_only=False)
            if PREVIEW: preview(n, cut, made, bodies)
    if 1 in LEVELS: textures()

HOLD = 'retargeted/weapons/human@holditem_2h_pose_standing_01.fbx'

def tears(o, what):
    """How far the pose stretches the vest: an edge much longer than at rest is a tear."""
    e = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).data; rest = o.data; bad = 0; worst = 0
    for q in rest.edges:
        a, b = q.vertices; grow = (e.vertices[a].co - e.vertices[b].co).length - (rest.vertices[a].co - rest.vertices[b].co).length
        grow *= o.matrix_world.median_scale; worst = max(worst, grow); bad += grow > .006
    print('TEAR', what, 'edges stretched over 6 mm:', bad, 'worst mm', round(worst*1000, 1))

def preview(n, cut, made, bodies):
    """Three stills: front, back, and arms raised. The shirt cut is shown on the female body, the coat cut over a coat."""
    sc = bpy.context.scene; arm = made[0].parent
    for o in made[1:]: o.hide_render = True
    def mat(name, c, rough=.8, metal=0):
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name); m.use_nodes = True
        b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = (*c, 1); b.inputs['Roughness'].default_value = rough; b.inputs['Metallic'].default_value = metal
        # the game does not draw the inside of a surface, so neither may these pictures: an open piece must look open
        t = m.node_tree; out = next(q for q in t.nodes if q.type == 'OUTPUT_MATERIAL'); mix = t.nodes.new('ShaderNodeMixShader')
        t.links.new(t.nodes.new('ShaderNodeNewGeometry').outputs['Backfacing'], mix.inputs[0]); t.links.new(b.outputs[0], mix.inputs[1])
        t.links.new(t.nodes.new('ShaderNodeBsdfTransparent').outputs[0], mix.inputs[2]); t.links.new(mix.outputs[0], out.inputs['Surface']); return m
    mat('fabric', COLORS[n], .9); mat('webbing', tuple(x*.45 for x in COLORS[n]), .85); mat('plate', (.06, .065, .07), .4, .3)
    def wear(path, m):
        for o in load(path):
            if o.type != 'MESH' or any(k in o.name.upper() for k in LOD_NAMES): o.hide_render = True; continue
            o.data.materials.clear(); o.data.materials.append(m); mw = o.matrix_world.copy(); o.parent = arm; o.matrix_world = mw
            for q in o.modifiers:
                if q.type == 'ARMATURE': q.object = arm
    for o in list(bpy.data.objects):
        if o.type == 'MESH' and o not in made: o.hide_render = True
    wear(bodies[0 if cut else 1], mat('skin', (.55, .36, .27), .6))
    c = os.path.join(CIT, 'citizen_clothes')
    dress = glob.glob(os.path.join(c, 'seasonal/2024/santa/santa_jacket/**/*m_human.fbx' if cut == '_big' else 'jacket/Puffer*/**/*m_human.fbx' if cut else 'shirt/**/flannel_shirt_f_human.fbx'), recursive=True)
    wear(dress[0], mat('cloth', (.55, .12, .08) if cut else (.5, .5, .5), .8))
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.6, .65, .7, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .5
    for r, e in (((50, 0, -35), 3), ((60, 0, 140), 1.5)):
        l = bpy.data.lights.new('s', 'SUN'); l.energy = e; l.angle = .1; lo = bpy.data.objects.new('s', l); lo.rotation_euler = [math.radians(q) for q in r]; sc.collection.objects.link(lo)
    cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 60
    sc.render.engine = 'CYCLES'; sc.cycles.samples = 16; sc.cycles.use_denoising = True; sc.render.resolution_x, sc.render.resolution_y = 420, 520
    anim = os.path.join(CIT, 'citizen_human/animations')
    arm.animation_data_clear()      # or rendering puts the imported clip back
    def pose(clip):
        src = next(o for o in load(clip) if o.type == 'ARMATURE'); bpy.context.view_layer.update()
        to = arm.matrix_world.inverted() @ src.matrix_world
        for b in arm.pose.bones:      # parents come first
            q = src.pose.bones.get(b.name)
            if q: b.matrix = to @ q.matrix; bpy.context.view_layer.update()
    for tag, yaw, clip in (('front', 25, 'Human@IdlePose_Default.fbx'), ('back', 205, None), ('side', 95, None), ('aim', 40, HOLD)):
        if clip: pose(os.path.join(anim, clip)); tears(made[0], f'{n}{cut} {tag}')
        a = math.radians(yaw); c = Vector((0, 0, 1.2)); cam.location = c + Vector((math.sin(a), -math.cos(a), .12))*1.55
        cam.rotation_euler = (c - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(PREVIEW, f'l{n}{cut}_{tag}.png'); bpy.ops.render.render(write_still=True)

main()
