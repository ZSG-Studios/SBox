"""Measures how much room every garment needs under a vest and writes fit.npz, which build_armor.py cuts the vests to.

Run:  blender -b --python fit_armor.py [-- <citizen Assets/models> <output folder> <work folder>]
Run it again when the engine gains clothes or poses, then run build_armor.py. About three minutes; eight Blender processes
without a window. Output defaults to this folder.

The engine's bodies, clothes and animations are only measured. A grid of lines runs outward from the body axis (ring) and
over the shoulders (strap). Each line moves with the average skin weights of the cloth it meets, and in every pose the
radius the cloth reaches is kept. The poses are standing, holding weapons, walking, crouching and seated ones and twelve
made-up corpses. The largest radius per line, smoothed outward only, is the fit; the weights go into the vest as well.
The plate area and the tops of the shoulders each get one fixed weighting (HARD, rigidise), so plates tilt but never bend.
Such a plate cannot clear a folded belly: sitting, corpses and one hunched idle may add only 5 mm (rare, room).
Garments are split into cuts by cut_of, which must stay the same as DrnWornArmor.Cut.
"""
import bpy,sys,os,glob,math,pickle,subprocess,tempfile
import numpy as np
from mathutils import Vector,Matrix
from mathutils.bvhtree import BVHTree

ARGS=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
HERE=os.path.dirname(os.path.abspath(__file__)); JOBS=8
CITIZEN=ARGS[0] if ARGS else os.path.expanduser('~/Documents/Codex/2026-12-21/gr/outputs/sbox/game/addons/citizen/Assets/models')
OUT=ARGS[1] if len(ARGS)>1 else HERE
WORK=ARGS[2] if len(ARGS)>2 else os.path.join(tempfile.gettempdir(),'drn-armor-fit')
STEP=ARGS[3] if len(ARGS)>3 else ''
PART=int(ARGS[4]) if len(ARGS)>4 else 0

if not STEP:
    for d in('c','s'):
        os.makedirs(f'{WORK}/{d}',exist_ok=True)
        for f in glob.glob(f'{WORK}/{d}/*'): os.remove(f)
    for step,jobs in(('cache',JOBS),('solve',JOBS),('fit',1)):
        run=[subprocess.Popen([bpy.app.binary_path,'-b','--threads','1','--python-exit-code','1','--python',os.path.abspath(__file__),'--',CITIZEN,OUT,WORK,step,str(k)],stdout=open(f'{WORK}/{step}{k}.txt','w'),stderr=subprocess.STDOUT) for k in range(jobs)]
        if any([p.wait() for p in run]): sys.exit(f'{step} failed, see {WORK}/{step}*.txt')
    print('fit written to',OUT+'/fit.npz')
    sys.exit()

if STEP=='cache':
    C,k,n=CITIZEN,PART,JOBS
    def fresh(): bpy.ops.wm.read_factory_settings(use_empty=True)
    def load(p):
        b=set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=p); return [o for o in bpy.data.objects if o not in b]
    def rest(a): return {b.name:np.array(a.matrix_world@b.matrix_local) for b in a.data.bones}
    CC=C+'/citizen_clothes/'
    G=[C+'/citizen_human/bodies/male/citizen_human_body_male.fbx',C+'/citizen_human/bodies/female/citizen_human_body_female.fbx']
    for d in ('shirt','jacket','jumper','full_outfit','dress'): G+=sorted(glob.glob(CC+d+'/**/*human*.fbx',recursive=True))
    G+=[CC+x for x in ('seasonal/2024/santa/santa_jacket/Models/Santa_Jacket_m_human.fbx','seasonal/2025/easter_farmer/easter_dungarees/Models/easter_dungarees_m_human.fbx','seasonal/2025/valentines_bear/bear_jumper/Models/bear_jumper_m_human.fbx','seasonal/2025/wizard_outfit/Wizard_Gown/Models/wizard_gown_m_human.fbx','vest/Chefs_Apron/Models/chefs_apron_m_human.fbx')]
    A=C+'/citizen_human/animations/'
    P=[(t,A+f,fr) for t,f,fr in [
     ('stand','Human@IdlePose_Default.fbx',1),('stand','rust@idle.fbx',2),('stand','rust@cust_idle_breathe.fbx',3),('stand','rust@cust_idle_02.fbx',3),('stand','rust@lr300_idle.fbx',1),('stand','rust@m92_idle.fbx',1),('stand','rust@lr300_idle_relax.fbx',1)]
     +[('stand','retargeted/human@idlepose_%s.fbx'%x,1) for x in ('01_l','01_r','02','03','05','06')]
     +[('stand','retargeted/weapons/human@%s_pose_standing%s_01.fbx'%x,1) for x in (('pistol_2h','_idle'),('smg_2h','_idle'),('shotgun_2h','_idle'),('rpg_2h','_idle'),('holditem_2h',''),('holditem_rh',''),('melee_weapons_2h',''))]
     +[('walk','rust@walk_%s.fbx'%x,4) for x in ('n','s','e','w')]+[('walk','Human@WalkFast_NE.fbx',4)]
     +[('crouch','rust@crouch_idle.fbx',2),('crouch','rust@crouch_n.fbx',4),('crouch','rust@crouch_e.fbx',3),('crouch','rust@lr300_crouch.fbx',1),('crouch','rust@m92_crouch.fbx',1),('crouch','rust@lr300_crouchlow.fbx',1)]
     +[('seat','retargeted/human@%s.fbx'%x,1) for x in ('sitpose_default','sitpose_01','sitpose_02_l','sitpose_02_r','sitgroundpose_default','sitgroundpose_01','sitgroundpose_02','sitgroundpose_03')]]
    jobs=[('g',x) for x in G]+[('p',x) for x in P]
    for i,(kind,x) in enumerate(jobs):
        if i%n!=k: continue
        fresh()
        try:
            objs=load(x if kind=='g' else x[1]); a=next((o for o in objs if o.type=='ARMATURE'),None)
            if kind=='g':
                V=[];F=[];W=[];b=0; names=[q.name for q in a.data.bones] if a else sorted({g.name for o in objs if o.type=='MESH' for g in o.vertex_groups}); ix={q:j for j,q in enumerate(names)}
                for o in objs:
                    if o.type!='MESH' or any(q in o.name.upper() for q in('LOD1','LOD2','LOD3')) or 'hands' in o.name.lower(): continue
                    mw=np.array(o.matrix_world); v=np.empty(len(o.data.vertices)*3); o.data.vertices.foreach_get('co',v); v=v.reshape(-1,3)
                    V.append(v@mw[:3,:3].T+mw[:3,3]); w=np.zeros((len(v),len(names)),np.float32); gn=[ix.get(g.name) for g in o.vertex_groups]
                    for q in o.data.vertices:
                        for g in q.groups:
                            if gn[g.group] is not None: w[q.index,gn[g.group]]+=g.weight
                    W.append(w/np.maximum(w.sum(1,keepdims=True),1e-6)); o.data.calc_loop_triangles(); t=np.empty(len(o.data.loop_triangles)*3,int); o.data.loop_triangles.foreach_get('vertices',t); F.append(t.reshape(-1,3)+b); b+=len(v)
                r=rest(a) if a else {q:np.eye(4) for q in names}; np.savez(f'{WORK}/c/g_{os.path.basename(x)[:-4]}.npz',v=np.vstack(V),f=np.vstack(F),w=np.vstack(W),bones=names,rest=np.array([r[q] for q in names]),path=x[len(C):].replace('\\','/'))
                print('OK g',os.path.basename(x),b,[o.name for o in objs if o.type=='MESH'][:6])
            else:
                t,f,fr=x; act=a.animation_data.action if a.animation_data else None; s,e=act.frame_range if act else (1,1); names=[q.name for q in a.pose.bones]; M=[]
                for j in range(fr):
                    bpy.context.scene.frame_set(int(round(s+(e-s)*j/fr))); M.append([np.array(a.matrix_world@q.matrix) for q in a.pose.bones])
                r=rest(a); np.savez(f'{WORK}/c/p_{t}_{os.path.basename(f)[:-4]}.npz',m=np.array(M),bones=names,rest=np.array([r[q] for q in names]),tag=t)
                print('OK p',t,os.path.basename(f),s,e)
        except Exception as ex: sys.exit(f'{x}: {ex!r}')
    sys.exit()

_b=np.load(WORK+'/c/g_citizen_human_body_male.npz',allow_pickle=True)
BONES=[str(x) for x in _b['bones']]; REST=_b['rest'].astype(float); IX={b:i for i,b in enumerate(BONES)}; INV=np.linalg.inv(REST)
ARM=np.array([b.startswith(('arm_','hand','finger','hold')) for b in BONES])
LEG=np.array([b.startswith(('leg_','ankle','ball','foot')) for b in BONES])
BODYV,BODYW=_b['v'].astype(float),np.zeros((len(_b['v']),len(BONES)),np.float32)
for _j,_n in enumerate(BONES): BODYW[:,_j]=_b['w'][:,_j]
def cut_of(p):
    p=p.lower()
    if '/vest/' in p: return None
    if 'santa_jacket' in p: return '_big'
    return '_over' if bulky(p) else ''
CUTS=('','_over','_big')
# hoods and fur collars: what lies round the neck hangs over the straps, as it does on a real vest
def hooded(n): return any(k in n for k in('hoodie','raincoat','wind_breaker','winter_coat'))
def bulky(p):
    p=p.lower(); 
    if 'loose_jumper' in p: return False
    if 'hoodie' in p: return True
    if '/full_outfit/' in p or 'gown' in p or 'bear_jumper' in p: return True
    return any(k in p for k in('/jacket/','/jumper/','jacket','coat','cardigan'))
class G: pass
def garments(cut=None,sel=None):
    out=[]; names=[os.path.basename(f)[2:-4] for f in sorted(glob.glob(WORK+'/c/g_*.npz'))]
    for n in names:
        if sel and not sel(n): continue
        z=np.load(f'{WORK}/c/g_{n}.npz',allow_pickle=True); g=G(); g.name=n.replace('_human',''); g.path='/'+str(z['path'])
        if 'skirt' in n: continue
        g.cut=cut_of(g.path)
        if g.cut is None or cut is not None and g.cut!=cut: continue
        w=np.zeros((len(z['v']),len(BONES)),np.float32)
        for j,b in enumerate(z['bones']):
            if str(b) in IX: w[:,IX[str(b)]]+=z['w'][:,j]
        g.v=z['v']; f=z['f']; t=w.sum(1,keepdims=True)
        if t.max()<.5:      # shipped without skin: the nearest skin of the body
            from mathutils.kdtree import KDTree
            kd=KDTree(len(BODYV)); [kd.insert(Vector(q),i) for i,q in enumerate(BODYV)]; kd.balance(); w=BODYW[[kd.find(Vector(q))[1] for q in g.v]]; t=w.sum(1,keepdims=True)
        w=w/np.maximum(t,1e-6)
        keep=((np.abs(g.v[:,0])<.42)&(g.v[:,2]>.80)&(g.v[:,2]<1.60)); f=f[keep[f].all(1)]
        used=np.unique(f); mp=np.full(len(g.v),-1); mp[used]=np.arange(len(used)); g.f=mp[f]; g.v=g.v[used].astype(float); g.w=w[used]
        NK=np.array([b.startswith(('neck','head')) for b in BONES]); g.neck=g.w[:,NK].sum(1)[g.f].mean(1); g.arm=g.w[:,ARM].sum(1)[g.f].mean(1)
        fem='_f_' in n or 'female' in n; male_only=(n.replace('_m_','_f_') in names and '_m_' in n) or n.endswith('_male') or n.endswith('human_male')
        g.body='f' if fem else 'm' if male_only else 'mf'; out.append(g)
    return out
CHILD={}
def poses(tags=None):
    out=[]
    for f in sorted(glob.glob(WORK+'/c/p_*.npz')):
        z=np.load(f,allow_pickle=True); t=str(z['tag'])
        if tags and t not in tags: continue
        ix={str(b):i for i,b in enumerate(z['bones'])}
        for k,m in enumerate(z['m']):
            D=np.tile(np.eye(4),(len(BONES),1,1)); root=m[ix['pelvis']]@INV[IX['pelvis']]
            for i,b in enumerate(BONES): D[i]=m[ix[b]]@INV[i] if b in ix else root
            out.append((t,os.path.basename(f)[2:-4]+f'#{k}',np.linalg.inv(root)@D))
    if not tags or 'corpse' in tags: out+=corpses()
    return out
def rot(p,axis,deg): return np.array(Matrix.Translation(p)@Matrix.Rotation(math.radians(deg),4,Vector(axis))@Matrix.Translation(-Vector(p)))
def corpses(n=12):
    """Ragdoll: only pelvis, spine_0, spine_2 and arms are bodies; limits from the engine's human joint list."""
    rng=np.random.default_rng(26); out=[]; P=lambda b:Vector(REST[IX[b]][:3,3])
    def swing(p,along,lim,tw):
        a=np.cross(along,rng.normal(size=3)); a/=np.linalg.norm(a); return rot(p,a,lim*rng.uniform(.4,1))@rot(p,along,rng.uniform(-tw,tw))
    for k in range(n):
        s0=swing(P('spine_0'),(0,0,1),20,20); s2=s0@swing(P('spine_2'),(0,0,1),25,20); D=np.tile(np.eye(4),(len(BONES),1,1))
        A={s:s2@swing(P('arm_upper_'+s),np.array(P('arm_lower_'+s)-P('arm_upper_'+s))/ (P('arm_lower_'+s)-P('arm_upper_'+s)).length,60,19) for s in 'LR'}
        for i,b in enumerate(BONES):
            if b in('spine_0','spine_1'): D[i]=s0
            elif b.startswith(('spine_2','neck','head','clav')): D[i]=s2
            elif b.startswith(('arm_','hand','finger','hold')): D[i]=A['L' if '_L' in b else 'R']
        out.append(('corpse',f'ragdoll#{k}',D))
    return out
def skin(v,w,D):
    M=np.tensordot(w,D[:,:3,:],axes=(1,0)); return np.einsum('nij,nj->ni',M[:,:,:3],v)+M[:,:,3]
def tree(v,f): return BVHTree.FromPolygons(v.tolist(),f.tolist(),all_triangles=True)

def layers(t,o,d,r0,r1,gap):
    """Outermost cloth lying on the body along a line: a layer more than gap above the one below (hood, standing collar) hangs over the vest."""
    r=0.; a=r0; o=Vector(o); d=Vector(d)
    for _ in range(12):
        h=t.ray_cast(o+d*a,d,r1-a)
        if h[0] is None: break
        q=a+h[3]; a=q+.0006
        if h[1].dot(d)>.1:
            if r and q-r>gap: break
            r=q
    return r

TH=np.radians(np.arange(0,360,6.)); ZS=np.arange(.89,1.471,.02); XS=np.arange(-.20,.201,.02); PH=np.radians(np.arange(0,181,7.5)); SZ=1.30
def lines():
    o=[];d=[]
    for a in TH:
        for z in ZS: o.append((0,0,z)); d.append((math.sin(a),-math.cos(a),0))
    for x in XS:
        for p in PH: o.append((x,0,SZ)); d.append((0,-math.cos(p),math.sin(p)))
    return np.array(o,float),np.array(d,float)
NR=len(TH)*len(ZS)
def field(gs,mode):
    """Smoothed average of the cloth's own weights on each line."""
    o,d=lines(); W=np.zeros((len(o),len(BONES)))
    for g in gs:
        f=g.f[g.arm<.75]; t=tree(g.v,f)
        for i in range(len(o)):
            h=t.ray_cast(Vector(o[i]+d[i]*.27),Vector(-d[i]),.27)
            if h[0] is not None: W[i]+=g.w[f[h[2]]].mean(0)
    A=ARM.nonzero()[0]; L=np.array([i for i in A if '_L' in BONES[i]]); Rr=np.array([i for i in A if '_R' in BONES[i]])
    s2=IX['spine_2']
    for idx,c in((L,'clavicle_L'),(Rr,'clavicle_R')):
        a=W[:,idx].sum(1); W[:,idx]=0; W[:,IX[c]]+=a
    pel=[i for i,b in enumerate(BONES) if b.startswith('leg_')]; W[:,IX['pelvis']]+=W[:,pel].sum(1); W[:,pel]=0
    hd=[i for i,b in enumerate(BONES) if b.startswith(('neck','head'))]; W[:,s2]+=W[:,hd].sum(1); W[:,hd]=0
    ok=[IX[b] for b in('pelvis','spine_0','spine_1','spine_2','clavicle_L','clavicle_R')]; k=np.zeros(len(BONES),bool); k[ok]=1; W[:,~k]=0
    if mode=='spine':
        for c in('clavicle_L','clavicle_R'): W[:,s2]+=W[:,IX[c]]; W[:,IX[c]]=0
    n=W.sum(1,keepdims=True)>0; W/=np.maximum(W.sum(1,keepdims=True),1e-9)
    def blur(a,m,wrap,it):
        for _ in range(it):
            for ax in(0,1):
                w='wrap' if wrap and ax==0 else 'edge'; pd=[(0,0)]*3; pd[ax]=(1,1); s=np.pad(a*m,pd,w); q=np.pad(m,pd,w); sl=lambda i:tuple(slice(i,(-2+i) or None) if x==ax else slice(None) for x in range(3))
                s=.25*s[sl(0)]+.5*s[sl(1)]+.25*s[sl(2)]; q=.25*q[sl(0)]+.5*q[sl(1)]+.25*q[sl(2)]; a=np.where(q>1e-9,s/np.maximum(q,1e-9),a); m=(q>1e-9)*1.
        return a
    r=blur(W[:NR].reshape(len(TH),len(ZS),-1),n[:NR].reshape(len(TH),len(ZS),1)*1.,True,5); s=blur(W[NR:].reshape(len(XS),len(PH),-1),n[NR:].reshape(len(XS),len(PH),1)*1.,False,4)
    return np.concatenate([r.reshape(NR,-1),s.reshape(len(XS)*len(PH),-1)])
HARD={'spine_1':.65,'spine_2':.35}      # the one weighting of everything stiff, front and back
def soft_step(x): x=np.clip(x,0,1); return x*x*(3-2*x)
def core(a,z):
    """1 on the plate area, 0 from 4 cm outside it."""
    half=.145-.065*np.clip((z-1.29)/.085,0,1); dx=max(abs(a)-half,0); dz=max(1.045-z,z-1.375,0); return float(soft_step(1-math.hypot(dx,dz)/.04))
def rigidise(W,hard):
    """One weighting over the plate area and one over the top of each shoulder, so nothing stiff can bend; the cloth's own weights around them."""
    W=W.copy(); h=np.zeros(len(BONES))
    for b,x in hard.items(): h[IX[b]]=x
    for i,a in enumerate(TH):
        s=(a+math.pi)%(2*math.pi)-math.pi; s=s if abs(s)<math.pi/2 else (a-math.pi)
        for j,z in enumerate(ZS):
            k=core(s*.15,z); q=i*len(ZS)+j; W[q]=W[q]*(1-k)+h*k
    R=W[NR:].reshape(len(XS),len(PH),-1); mid=len(PH)//2
    for sx in(-1,1):
        c=R[int(np.argmin(abs(XS-sx*.12))),mid].copy()
        for i,x in enumerate(XS):
            if x*sx<=.03: continue
            for j,p in enumerate(PH):
                k=float(soft_step(1-(abs(p-math.pi/2)*.16-.08)/.045)); R[i,j]=R[i,j]*(1-k)+c*k
    W[NR:]=R.reshape(-1,W.shape[1]); return W
if STEP=='solve':
    k,n=PART,JOBS
    gs=garments(); o,d=lines(); up=np.array([True]*len(o)); up[:NR]=o[:NR,2]>1.33; side=np.zeros(len(o),bool); side[:NR]=(np.abs(d[:NR,0])>.8)&(o[:NR,2]>1.0)&(o[:NR,2]<1.21); fl={c:rigidise(field([g for g in gs if g.cut==c],'cloth'),HARD) for c in CUTS}
    PS=[('rest','rest',np.tile(np.eye(4),(len(BONES),1,1)))]+poses(); out={}
    for pi,(tag,pn,D) in enumerate(PS):
        if pi%n!=k: continue
        for c in fl:
            M=np.tensordot(fl[c],D[:,:3,:],axes=(1,0)); O=np.einsum('nij,nj->ni',M[:,:,:3],o)+M[:,:,3]; Q=np.einsum('nij,nj->ni',M[:,:,:3],d); ln=np.linalg.norm(Q,axis=1); Q/=ln[:,None]
            lim=.34 if c=='_big' else .27; S=O+Q*(lim*ln)[:,None]
            for g in gs:
                if g.cut!=c: continue
                gv=skin(g.v,g.w,D); t=tree(gv,g.f[(g.arm<.6)&(g.neck<(2 if c=='_big' else .6))]); r=np.zeros(len(o),np.float32)
                for i in range(len(o)):
                    if up[i] and c!='_big': r[i]=layers(t,O[i],Q[i],.02,.27*ln[i],.08 if c=='_big' else .02)/ln[i]; continue
                    q=Vector(-Q[i]); h=t.ray_cast(Vector(S[i]),q,lim)
                    if h[0] is not None and h[1].dot(q)<-.15: r[i]=lim-h[3]/ln[i]
                out[tag,pn,g.name]=r
    pickle.dump((out,fl,{g.name:(g.cut,g.body) for g in gs}),open(f'{WORK}/s/{k}.pk','wb'))
    sys.exit()

# STEP 'fit'
np.set_printoptions(linewidth=240)
R={}
for f in glob.glob(WORK+'/s/*.pk'): o,fl,info=pickle.load(open(f,'rb')); R.update(o)
P=sorted({k[:2] for k in R}); nz=len(ZS); np_=len(PH)
def front(a): return abs((a+math.pi)%(2*math.pi)-math.pi)
def rmask(a,z):
    f=front(a); d=min(f,math.pi-f); k=min(max((z-1.14)/.12,0),1); k=k*k*(3-2*k); lo=.90 if f<.6 else 1.0
    return z>lo and z<(1.42 if f<1.57 else 1.44) and (z<1.17 or d*.15<.21*(1-k)+.124*k)
rm=np.array([[rmask(a,z) for z in ZS] for a in TH]); SM=lambda c:np.array([[(.09 if c=='' else .11)<abs(x)<.185 and abs(p-math.pi/2)<1.2 for p in PH] for x in XS])
def fill(a,m,wrap):
    a=np.where(m,a,0.).astype(float); m=m.copy()
    while not m.all():
        s=np.zeros_like(a); n=np.zeros_like(a)
        for ax in(0,1):
            for q in(1,-1):
                b,c=np.roll(a*m,q,ax),np.roll(m*1.,q,ax)
                if not(wrap and ax==0): sl=[slice(None)]*2; sl[ax]=0 if q==1 else -1; b[tuple(sl)]=0; c[tuple(sl)]=0
                s+=b; n+=c
        new=(~m)&(n>0); a[new]=(s/np.maximum(n,1))[new]; m|=new
    return a
def around(a,wrap,f):
    for ax in(0,1):
        p=np.pad(a,[(1,1) if i==ax else (0,0) for i in(0,1)],'wrap' if wrap and ax==0 else 'edge'); sl=lambda i:tuple(slice(i,(i-2) or None) if x==ax else slice(None) for x in(0,1)); a=f(p[sl(0)],p[sl(1)],p[sl(2)])
    return a
grow=lambda x,y,z:np.maximum(np.maximum(x,y),z); soft=lambda x,y,z:.25*x+.5*y+.25*z
side=lambda a:((front(a) if front(a)<math.pi/2 else math.pi-front(a))*.15)
out={}
for c in CUTS:
    names=[g for g in info if info[g][0]==c]; A=np.array([[R[p+(g,)] for g in names] for p in P]); rare=np.array([p[0] in('corpse','seat') or 'idlepose_06' in p[1] for p in P]); room=np.concatenate([np.array([[.005+.2*(1-core(side(a),z))*(z>1.2) for z in ZS] for a in TH]).ravel(),np.full(len(XS)*np_,.2)]) # a stiff plate cannot clear every folded pose: at most 5 mm more for sitting, corpses and one hunched idle
    ma=A[~rare].max(0); mx=np.maximum(ma,np.minimum(A[rare].max(0),ma+room)); t2=np.sort(mx,0)[-2] if len(names)>1 else mx.max(0); e=np.minimum(mx.max(0),t2+(.015 if c=='' else .028))
    if c!='_big':
        q=np.sort(mx[[not hooded(g) for g in names]],0); e[NR:]=np.minimum(q[-1],q[-2]+.006)[NR:]
    ring=e[:NR].reshape(len(TH),nz); st=e[NR:].reshape(len(XS),np_)
    out[c]=[]
    for a,m,w in((ring,rm,True),(st,SM(c),False)):
        a=fill(a,m&(a>0),w); b=around(around(a,w,grow) if w else np.maximum(np.maximum(a,np.pad(a,((0,0),(1,0)),'edge')[:,:-1]),np.pad(a,((0,0),(0,1)),'edge')[:,1:]),w,soft); b=around(b,w,soft)*.5+b*.5; b=np.maximum(b,a)+.0025; out[c].append(b)
keep=[i for i,b in enumerate(BONES) if max(fl[c][:,i].max() for c in CUTS)>1e-4]; f4=np.float32
np.savez_compressed(OUT+'/fit.npz',TH=TH,ZS=ZS,XS=XS,PH=PH,bones=[BONES[i] for i in keep],**{f'ring{c}':out[c][0].astype(f4) for c in CUTS},**{f'strap{c}':out[c][1].astype(f4) for c in CUTS},**{f'wring{c}':fl[c][:NR].reshape(len(TH),nz,-1)[:,:,keep].astype(f4) for c in CUTS},**{f'wstrap{c}':fl[c][NR:].reshape(len(XS),np_,-1)[:,:,keep].astype(f4) for c in CUTS})
