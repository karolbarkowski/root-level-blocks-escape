# New look: puffy blocks with modelled faces. One 2048 atlas is shared by every animal and the wood:
#   coats: 640 px squares (5 x 5 cells at 128 px), planar from above and folded down the sides (at half length)
#   details: 128 px tiles for eyes, snouts, ears; the sleeping eye lies one tile above the awake one (vertex alpha 0 marks eyes)
# Vertex colour r = baked ambient occlusion; g = 1 on faces and nightcaps, which a "faceless" material
# hides, and .5 on tails, which it hides too, as does the sleeping one: they would poke through the blanket (Clay.shader).
import bpy, bmesh, math, random, os, sys, numpy as np
from mathutils import Vector, Matrix, Euler
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)); OLD = os.path.join(HERE, "animals.py")  # shapes and body builder
src = open(OLD, encoding="utf8").read().replace("step = 0.26", "step = 0.15").replace("ARC = 3 ", "ARC = 4 ").replace("> 0.09)", "> 0.07)").replace("/ 0.35, 0, 1)", "/ 0.42, 0, 1)")
g = {"__name__": "animals", "__file__": OLD}; exec(src, g)
hexc, blend, ell, poly_sd, outline, corners, build_shape, tail_info = (g[k] for k in ("hexc", "blend", "ell", "poly_sd", "outline", "corners", "build_shape", "tail_info"))
T, Rx, Ry, Rz = g["T"], g["Rx"], g["Ry"], g["Rz"]
SHAPES = {**g["SHAPES"], **g["BIG_SHAPES"]}
OUT = os.path.abspath(os.path.join(HERE, "..", "Assets", "Farm", "Models"))
TEX = 2048; COAT = 640; CELL = 128; TILE = 128
SIDE = 0.5  # side walls take half their length in the coat

class Puffy(g["Body"]):
    def __init__(s, R=.27, HGT=.84, GAP=.05, BULGE=.02, TOP=.09, **kw):
        super().__init__(R=R, HGT=HGT, GAP=GAP, BULGE=BULGE, BULGE_TOP=TOP, SEGS=2, **kw)
        s.RHO = R + .09; c, r = math.cos, math.radians
        q = .62  # the rounding at the foot is tighter than on top
        s.PROFILE = ([(R - q*R*(1-c(r(p))), q*R + q*R*math.sin(r(p)), 0, 0) for p in (-70, -35, 0)]
                     + [(R, HGT*.42, 1, 0)] + [(R*c(r(p)), HGT-R + R*math.sin(r(p)), w, 0) for p, w in ((0, .6), (22, .3), (45, 0), (67, 0), (90, 0))])

# ------------------------------------------------------------------ atlas
atlas = np.ones((TEX, TEX, 4), np.float32); atlas[..., :3] = .5
def coat_origin(i): return (i % 3)*COAT, (i // 3)*COAT
def tile_origin(i):
    if i >= 100: return 1920, 512 + (i-100)*TILE  # the strip on the right, in pairs: awake, asleep
    return 1280 + (i % 5)*TILE, 1280 + (i // 5)*TILE          # 5 x 5 detail tiles
def tile_uv(i, u, v): x, y = tile_origin(i); return ((x + 4 + u*(TILE-8))/TEX, (y + 4 + v*(TILE-8))/TEX)
SW = {}
def swatch(c):
    if c not in SW:
        k = len(SW); x, y = 1920 + (k % 8)*16, (k // 8)*16; assert y < 512; SW[c] = ((x+8)/TEX, (y+8)/TEX); atlas[y:y+16, x:x+16, :3] = hexc(c)
    return SW[c]
# Every colour named in this file has its fixed place, so runs that build only some animals agree on the atlas.
import re as _re
# The slots follow the sorted list of colours below: after adding or removing a colour, export every animal, not just one.
for _c in sorted(set(_re.findall(r'"(#[0-9A-F]{6})"', open(os.path.join(HERE, "farm_blocks.py"), encoding="utf8").read()))): swatch(_c)
def paint_tile(i, base, fn):
    n = TILE*3; ys, xs = np.mgrid[0:n, 0:n]; U = ((xs+.5)/3 - 4)/(TILE-8); V = ((ys+.5)/3 - 4)/(TILE-8)
    col = np.tile(hexc(base), (n*n, 1)); fn(U.ravel(), V.ravel(), col)
    col = col.reshape(TILE, 3, TILE, 3, 3).mean((1, 3)); x, y = tile_origin(i); atlas[y:y+TILE, x:x+TILE, :3] = col
AA = .012
def eye(base, ring=None):
    def fn(U, V, c):
        blend(c, ell(U, V, .5, .5, .47, .47), hexc("#17100E"), AA)
        t = np.clip((.42 - V)/.4, 0, 1)*np.clip((.40 - np.hypot(U-.5, V-.5))/.1, 0, 1)
        c[:] = c + (hexc("#5A3A2C") - c)*(.75*t[:, None])
        blend(c, ell(U, V, .36, .68, .155, .165), hexc("#FFFFFF"), AA); blend(c, ell(U, V, .66, .36, .07, .07), hexc("#FFFFFF"), AA, .9)
    return fn
def shut(base, line):
    def fn(U, V, c):
        a = np.linspace(math.pi*1.1, math.pi*1.9, 18); blend(c, poly_sd(U, V, [(.5+.36*math.cos(t), .66+.36*math.sin(t)) for t in a], .045), hexc(line), AA)
    return fn
def noise(P, seed, f):   # cheap smooth noise from sines
    r = random.Random(seed); s = 0
    for k in range(6):
        a = r.uniform(0, 6.28); w = f*r.uniform(.6, 1.6); s = s + np.sin(P[0]*w*math.cos(a) + P[1]*w*math.sin(a) + r.uniform(0, 6.28))
    return s/6
def paint_coat(i, base, fn):
    ys, xs = np.mgrid[0:COAT, 0:COAT]; X = ((xs+.5)/CELL).ravel(); Y = ((ys+.5)/CELL).ravel()
    col = np.tile(hexc(base), (len(X), 1)); fn(X, Y, col)
    x, y = coat_origin(i); atlas[y:y+COAT, x:x+COAT, :3] = np.clip(col, 0, 1).reshape(COAT, COAT, 3)

SPOTS = []
def cow_coat(X, Y, c):
    c *= (1 + .018*noise((X, Y), 3, 5))[:, None]
    r = random.Random(12); sd = np.full(X.shape, 9.); pts = []
    while len(pts) < 17:
        p = (r.uniform(.1, 4.9), r.uniform(.1, 4.9)); R = r.uniform(.20, .36)
        if all(math.hypot(p[0]-q[0], p[1]-q[1]) > R + q[2] + .22 for q in pts):
            pts.append((*p, R)); a0 = r.uniform(0, 6.28); st = r.uniform(.75, 1.2)
            dx, dy = X-p[0], Y-p[1]; th = np.arctan2(dy, dx); rad = R*(1 + .13*np.sin(2*th+a0) + .10*np.sin(3*th+2*a0))
            sd = np.minimum(sd, np.hypot(dx*st, dy/st) - rad)
    SPOTS[:] = pts
    blend(c, sd, hexc("#3A3436"), .012); blend(c, sd + .05, hexc("#2E292C"), .10)
def pig_coat(X, Y, c):
    c *= (1 + .025*noise((X, Y), 8, 3))[:, None]

def chicken_coat(X, Y, c):
    c *= (1 + .02*noise((X, Y), 21, 3))[:, None]
    for gx in range(11):       # rows of small feather scallops, barely darker than the coat
        for gy in range(11):
            x, y = gx*.5 + (gy % 2)*.25, gy*.5; d = np.hypot(X-x, (Y-y)*1.15); m = np.clip(1 - np.abs(d-.17)/.022, 0, 1)*(Y < y-.03)*np.clip(1-np.abs(X-x)/.16, 0, 1)
            c[:] = c*(1 - .16*m[:, None])
def sheep_coat(X, Y, c):
    r = random.Random(5); pts = [(gx*.27 + (gy % 2)*.135 + r.uniform(-.05, .05), gy*.24 + r.uniform(-.05, .05)) for gx in range(-1, 21) for gy in range(-1, 23)]
    P = np.array(pts); D1 = np.full(X.shape, 9.); D2 = np.full(X.shape, 9.); I = np.zeros(X.shape, int)
    for i, (x, y) in enumerate(P):
        d = np.hypot(X-x, Y-y); n1 = d < D1; D2 = np.where(n1, D1, np.minimum(D2, d)); I = np.where(n1, i, I); D1 = np.where(n1, d, D1)
    edge = np.clip((D2-D1)/.10, 0, 1); dx, dy = X-P[I, 0], Y-P[I, 1]; lit = np.clip(.5 + (dy - dx*.7)*2.2, 0, 1)
    sh = (.80 + .20*edge**.7)*(.93 + .07*lit); c[:] = c*sh[:, None] + (1-sh[:, None])*hexc("#C9B8B4")*.55
def horse_coat(X, Y, c):
    r = random.Random(71); sd = np.full(X.shape, 9.); pts = []  # big soft patches, like a pinto's
    for _ in range(6000):
        if len(pts) == 9: break
        q = (r.uniform(.3, 4.7), r.uniform(.3, 4.7)); R = r.uniform(.28, .46)
        if all(math.hypot(q[0]-o[0], q[1]-o[1]) > R + o[2] + .30 for o in pts):
            pts.append((*q, R)); a0 = r.uniform(0, 6.28); th = np.arctan2(Y-q[1], X-q[0]); sd = np.minimum(sd, np.hypot(X-q[0], Y-q[1]) - R*(1 + .16*np.sin(2*th+a0) + .10*np.sin(3*th+a0*2) + .04*np.sin(5*th)))
    HORSESPOTS[:] = pts; blend(c, sd, hexc("#FBE9D2"), .018, .78)
    c *= (1 + .035*noise((X, Y), 31, 3) + .02*noise((X*.5, Y*4), 32, 5))[:, None]
HORSESPOTS = []
def cat_coat(X, Y, c):
    c *= (1 + .02*noise((X, Y), 41, 3))[:, None]; r = random.Random(7)
    w = Y + .055*np.sin(X*5.2) + .03*np.sin(X*11+1); k = np.floor(w/.36); f = np.abs(np.mod(w, .36)-.18); gap = np.sin(X*2.6 + k*2.1)
    sd = f - .062*np.clip(.75 + gap*.9, 0, 1.25); blend(c, sd, hexc("#E0661A"), .014)
def dog_coat(X, Y, c):
    c *= (1 + .02*noise((X, Y), 51, 3))[:, None]; keep = list(SPOTS); cow = np.ones((X.size, 3)); r = random.Random(33); sd = np.full(X.shape, 9.); pts = []
    for _ in range(4000):
        if len(pts) == 11: break
        q = (r.uniform(.2, 4.8), r.uniform(.2, 4.8)); R = r.uniform(.20, .34)
        if all(math.hypot(q[0]-o[0], q[1]-o[1]) > R + o[2] + .35 for o in pts):
            pts.append((*q, R)); a0 = r.uniform(0, 6.28); th = np.arctan2(Y-q[1], X-q[0]); sd = np.minimum(sd, np.hypot(X-q[0], Y-q[1]) - R*(1 + .10*np.sin(2*th+a0) + .07*np.sin(3*th)))
    DOGSPOTS[:] = pts; blend(c, sd, hexc("#5F779E"), .014)
DOGSPOTS = []
def hay_coat(X, Y, c):
    n = noise((X*1.2, Y*9), 61, 6); c *= (1 + .10*n + .05*noise((X, Y), 62, 3))[:, None]; r = np.random.default_rng(4)
    for _ in range(900):
        x, y, L, a = r.uniform(0, 5), r.uniform(0, 5), r.uniform(.08, .22), r.normal(0, .22); m = (np.abs(X-x) < L+.03) & (np.abs(Y-y) < .14)
        if not m.any(): continue
        u = (X[m]-x)*math.cos(a) + (Y[m]-y)*math.sin(a); v = -(X[m]-x)*math.sin(a) + (Y[m]-y)*math.cos(a); d = np.hypot(np.maximum(np.abs(u)-L, 0), v) - .011
        t = np.clip(.5 - d/.012, 0, 1)[:, None]*.8; c[m] = c[m]*(1-t) + hexc(("#FFE79A", "#C98F35", "#F6D272")[r.integers(3)])*t
    d = np.abs(np.mod(Y - HAYBAND + .5, 1) - .5); blend(c, d - .058, hexc("#8E5A2B"), .03, .45); blend(c, d - .032, hexc("#B0623A"), .010)
    tw = np.mod(X*9 + (np.mod(Y - HAYBAND + .5, 1) - .5)*14, 1); blend(c, np.maximum(d - .030, np.abs(tw-.5)-.12), hexc("#DB9466"), .02, .8)
HAYBAND = .92
COATS = {"Cow": 0, "Pig": 1, "Chicken": 2, "Sheep": 3, "Horse": 4, "Cat": 5, "Dog": 6, "HayBale": 7}
for nm, base, fn in (("Cow", "#FBF6EC", cow_coat), ("Pig", "#FF9DB4", pig_coat), ("Chicken", "#FFD043", chicken_coat), ("Sheep", "#FFF9EE", sheep_coat), ("Horse", "#8E5232", horse_coat),
                     ("Cat", "#FF9A3D", cat_coat), ("Dog", "#97AACB", dog_coat), ("HayBale", "#E2AE4C", hay_coat)): paint_coat(COATS[nm], base, fn)
# tiles: row 0/1 eyes awake/asleep, row 2 snouts and ears
paint_tile(0, "#FBF6EC", eye("")); paint_tile(5, "#FBF6EC", shut("", "#2A1C18"))
paint_tile(1, "#2E292C", eye("")); paint_tile(6, "#2E292C", shut("", "#F3E9DC"))
paint_tile(2, "#FF9DB4", eye("")); paint_tile(7, "#FF9DB4", shut("", "#7A2F45"))
def cow_snout(U, V, c):
    t = np.clip(V*1.1, 0, 1)[:, None]; c[:] = hexc("#EE8F8E")*(1-t) + hexc("#FFB9B0")*t
    for sx in (-1, 1): blend(c, ell(U, V, .5+sx*.2, .60, .085, .105), hexc("#8E3F46"), AA*1.5)
    a = np.linspace(math.pi*1.18, math.pi*1.82, 18); blend(c, poly_sd(U, V, [(.5+.23*math.cos(t), .44+.23*math.sin(t)) for t in a], .02), hexc("#A24D52"), AA*1.5)
def pig_snout(U, V, c):
    t = np.clip(V*1.1, 0, 1)[:, None]; c[:] = hexc("#F4708F")*(1-t) + hexc("#FF9FB4")*t
    for sx in (-1, 1): blend(c, ell(U, V, .5+sx*.17, .52, .085, .15), hexc("#A93A5B"), AA*1.5)
def ear(outer, inner):
    def fn(U, V, c): blend(c, ell(U, V, .5, .46, .34, .36), hexc(inner), .06)
    return fn
def blush(base, c2):
    def fn(U, V, c):
        a = np.clip(1 - np.hypot(U-.5, V-.5)/.5, 0, 1); a = (a*a*(3-2*a))[:, None]*.85; c[:] = c*(1-a) + hexc(c2)*a
    return fn
paint_tile(10, "#EE8F8E", cow_snout); paint_tile(11, "#F4708F", pig_snout)
paint_tile(12, "#4A4144", ear("", "#F6A6A2")); paint_tile(13, "#FF92AB", ear("", "#E8678A"))
paint_tile(15, "#FBF6EC", blush("", "#FF9C94")); paint_tile(16, "#FF9DB4", blush("", "#F9668C"))
paint_tile(3, "#8E5232", eye("")); paint_tile(8, "#8E5232", shut("", "#FFE3C2"))
paint_tile(4, "#FF9A3D", eye("")); paint_tile(9, "#FF9A3D", shut("", "#7A3410"))
def ring_eye(U, V, c):
    blend(c, ell(U, V, .5, .5, .47, .47), hexc("#FFFFFF"), AA); blend(c, ell(U, V, .52, .47, .33, .35), hexc("#17100E"), AA)
    blend(c, ell(U, V, .42, .60, .11, .115), hexc("#FFFFFF"), AA); blend(c, ell(U, V, .62, .36, .05, .05), hexc("#FFFFFF"), AA, .9)
paint_tile(100, "#4A3F46", ring_eye); paint_tile(101, "#4A3F46", shut("", "#FFF4E4"))
paint_tile(102, "#8FA6CC", eye("")); paint_tile(103, "#8FA6CC", shut("", "#26324A"))
paint_tile(104, "#FFD043", eye("")); paint_tile(105, "#FFD043", shut("", "#8A4A12"))
def horse_snout(U, V, c):
    t = np.clip(V*1.1, 0, 1)[:, None]; c[:] = hexc("#E3B78C")*(1-t) + hexc("#F9DDB9")*t
    for sx in (-1, 1): blend(c, ell(U, V, .5+sx*.2, .62, .075, .10), hexc("#8A5638"), AA*1.5)
    a = np.linspace(math.pi*1.2, math.pi*1.8, 18); blend(c, poly_sd(U, V, [(.5+.22*math.cos(t), .44+.20*math.sin(t)) for t in a], .02), hexc("#A06A48"), AA*1.5)
def soft_snout(U, V, c):  # cat and dog: a white muzzle with the mouth under the nose
    t = np.clip(V*1.1, 0, 1)[:, None]; c[:] = hexc("#F1E1D6")*(1-t) + hexc("#FFFBF4")*t; L = hexc("#7A4A44")
    blend(c, poly_sd(U, V, [(.5, .62), (.5, .46)], .018), L, AA*1.5)
    for sx in (-1, 1): a = np.linspace(math.pi, math.pi*2, 14); blend(c, poly_sd(U, V, [(.5+sx*.13+.13*math.cos(t), .46+.13*math.sin(t)) for t in a], .018), L, AA*1.5)
paint_tile(14, "#F9DDB9", horse_snout); paint_tile(17, "#FFFBF4", soft_snout)
paint_tile(18, "#6E3C22", ear("", "#D9A27C")); paint_tile(19, "#F0801F", ear("", "#FFC2B0")); paint_tile(20, "#3E343B", ear("", "#D98F92"))
paint_tile(21, "#FFD043", blush("", "#FF9A3C")); paint_tile(22, "#FF9A3D", blush("", "#FF6A4A")); paint_tile(23, "#8FA6CC", blush("", "#F08CA8")); paint_tile(24, "#8E5232", blush("", "#D9674E"))
def wood(X, Y, base, dark, seed):
    n = noise((X*.35, Y*3.2), seed, 5); m = noise((X*.6, Y*9), seed+1, 6)
    line = np.abs(np.mod(Y*3.1 + .35*np.sin(X*1.3+seed) + .15*n, 1) - .5)
    c = hexc(base)[None]*(1 + .07*n + .05*m)[:, None]; a = np.clip(1 - line/.05, 0, 1)*.5*np.clip(.5+noise((X, Y), seed+2, 2)*1.4, 0, 1)
    return c*(1-a[:, None]) + hexc(dark)*a[:, None]
ys, xs = np.mgrid[0:128, 0:1280]; w = wood(xs.ravel()/128, ys.ravel()/128, "#C47A46", "#7E4524", 5).reshape(128, 1280, 3); atlas[1920:2048, 0:1280, :3] = np.clip(w, 0, 1)
WOOD = lambda x, y: ((10 + (x % 9.8)*128)/TEX, (1924 + min(max(y, 0), 1)*120)/TEX)

# blanket: two patches of half a cell, the turned-down hem, the nightcap and its trim
def patch(star, stitch):
    def fn(U, V, c):
        e = np.maximum(np.abs(U-.5), np.abs(V-.5)); along = np.where(np.abs(U-.5) > np.abs(V-.5), V, U)
        blend(c, np.maximum(np.abs(e-.41) - .016, np.abs(np.mod(along*6, 1) - .5) - .30), hexc(stitch), AA, .8)
        if star:
            a = np.arctan2(V-.5, U-.5) - math.pi/2; blend(c, np.hypot(U-.5, V-.5) - (.17 + .055*np.cos(5*a)), hexc(stitch), AA, .75)
    return fn
QA, QB, HEM, CAP, TRIM = 106, 107, 108, 109, 110
paint_tile(QA, "#7F6CC6", patch(False, "#B4A5EA")); paint_tile(QB, "#A494E2", patch(True, "#DDD4FA"))
for _t, _c in ((HEM, "#E9E2FB"), (CAP, "#6F5BBB"), (TRIM, "#FFF6E6")): paint_tile(_t, _c, lambda U, V, c: None)

# ------------------------------------------------------------------ parts
class Parts:
    def __init__(s): s.bm = bmesh.new(); s.uv = s.bm.loops.layers.uv.new("UVMap"); s.eye = s.bm.verts.layers.int.new("eye"); s.face = s.bm.verts.layers.int.new("face")
    def add(s, ret, M, uvf, eye=0):
        vs = ret["verts"]; faces = {f for v in vs for f in v.link_faces}
        for f in faces:
            for l in f.loops: l[s.uv].uv = uvf(l.vert.co)
        for v in vs: v[s.eye] = eye
        bmesh.ops.transform(s.bm, matrix=M, verts=vs); return vs
    def dome(s, M, scale, uvf, seg=16, rings=8, cut=-.35, eye=0, mod=None):
        ret = bmesh.ops.create_uvsphere(s.bm, u_segments=seg, v_segments=rings, radius=1)
        low = [v for v in ret["verts"] if v.co.z < cut]; keep = [v for v in ret["verts"] if v.co.z >= cut]
        bmesh.ops.delete(s.bm, geom=low, context="VERTS"); ret = {"verts": keep}
        if mod:
            for v in keep: v.co = mod(v.co.copy())
        return s.add(ret, M @ Matrix.Diagonal((*scale, 1)), uvf, eye)
    def tube(s, pts, radii, uvf, seg=8):
        rings = []; n = len(pts); P = [Vector(p) for p in pts]; up = Vector((0, 0, 1))
        for i, p in enumerate(P):
            d = (P[min(i+1, n-1)] - P[max(i-1, 0)]).normalized(); a = d.cross(up if abs(d.z) < .9 else Vector((0, 1, 0))).normalized(); b = d.cross(a)
            rings.append([s.bm.verts.new(p + radii[i]*(math.cos(t)*a + math.sin(t)*b)) for t in [k/seg*2*math.pi for k in range(seg)]])
        tip = s.bm.verts.new(P[-1] + (P[-1]-P[-2]).normalized()*radii[-1]*.7); fs = []
        for r0, r1 in zip(rings, rings[1:]):
            for k in range(seg): fs.append(s.bm.faces.new((r0[k], r1[k], r1[(k+1) % seg], r0[(k+1) % seg])))
        for k in range(seg): fs.append(s.bm.faces.new((rings[-1][k], tip, rings[-1][(k+1) % seg])))
        idx = {v: i/(n-1) for i, r in enumerate(rings) for v in r}; idx[tip] = 1
        bmesh.ops.recalc_face_normals(s.bm, faces=fs)
        for f in fs:  # one colour per face: swatches must not blend into their neighbours in the atlas
            q = uvf(min(idx[l.vert] for l in f.loops))
            for l in f.loops: l[s.uv].uv = q
const = lambda c: (lambda co, q=swatch(c): q)
flat = lambda tile: (lambda co: tile_uv(tile, co.x*.5+.5, co.y*.5+.5))
def leaf(co):  # an ear: pointed at +y, narrow at the base, cupped
    t = (co.y+1)/2; co.x *= (math.sin(math.pi*min(1, t*.80+.20))*.95+.08); co.z -= .5*co.x*co.x; return co
def frame(top, x, y, dome=.0): return T(x, y, top)

def eyes(p, fx, fy, top, dx, dy, tl, tr, sx=.118, sy=.146, lift=0):
    p.dome(T(fx-dx, fy+dy, top), (sx, sy, .055), flat(tl), 16, 8, eye=1); p.dome(T(fx+dx, fy+dy, top+lift), (sx, sy, .055), flat(tr), 16, 8, eye=1)
def cow_head(p, fx, fy, top, cells):
    p.dome(T(fx, fy-.185, top-.015), (.325, .205, .15), flat(10), 20, 10)
    p.dome(T(fx+.205, fy+.165, top-.02), (.19, .215, .045), const("#2E292C"), 18, 6)
    eyes(p, fx, fy, top, .20, .145, 0, 1, lift=.018)
    for sx in (-1, 1):
        hx, hy = fx+sx*.27, fy+.34; pts = []; rad = []
        for i in range(7):
            t = i/6; a = t*1.15; pts.append((hx + sx*(.17*math.sin(a)), hy + .02 + .05*t, top-.07 + .30*t)); rad.append(.078*(1-t)**.6 + .016)
        cs = [swatch("#E9A94A"), swatch("#F6C66B"), swatch("#FFE3A6")]
        p.tube(pts, rad, lambda t: cs[0] if t < .3 else cs[1] if t < .7 else cs[2])
        side = (math.floor(fx + sx*.75 + .5), math.floor(fy + .16 + .5)) not in cells
        M = T(fx+sx*.43, fy+.13, top-.09) @ Rz(-sx*78) @ Rx(18) if side else T(fx+sx*.42, fy+.15, top+.02) @ Rz(-sx*62) @ Rx(28)
        p.dome(M, (.10, .165, .05), flat(12), 12, 8, cut=-2, mod=leaf)
    for dx, L, a in ((-.07, .13, 14), (.0, .17, 0), (.07, .13, -14)): p.dome(T(fx+dx, fy+.37, top+.015) @ Rz(a), (.065, L*.9, .06), const("#FFFDF6"), 10, 6)
def pig_head(p, fx, fy, top, cells):
    p.dome(T(fx, fy-.125, top), (.235, .175, .17), flat(11), 20, 10, mod=lambda c: Vector((c.x, c.y, c.z if c.z < .72 else .72 + (c.z-.72)*.25)))
    eyes(p, fx, fy, top-.005, .245, .13, 2, 2, .112, .14)
    for sx in (-1, 1): p.dome(T(fx+sx*.29, fy+.34, top) @ Rz(-sx*24) @ Rx(24), (.145, .185, .055), flat(13), 12, 8, cut=-2, mod=leaf)
def chicken_head(p, fx, fy, top, cells):
    eyes(p, fx, fy, top-.005, .235, .10, 104, 104, .112, .142)
    p.dome(T(fx, fy-.10, top-.02), (.135, .115, .17), const("#FF9A2E"), 16, 8); p.dome(T(fx, fy-.17, top-.03), (.095, .075, .10), const("#EE7A1B"), 12, 6)
    for sx in (-1, 1): p.dome(T(fx+sx*.055, fy-.275, top-.02), (.055, .085, .06), const("#E8483C"), 12, 6)
    for dx, dy, q in ((-.12, .335, .078), (0, .385, .105), (.12, .335, .078)): p.dome(T(fx+dx, fy+dy, top+.03), (q, q*1.25, q*1.5), const("#EF4B40"), 12, 8)
def sheep_head(p, fx, fy, top, cells):
    p.dome(T(fx, fy-.04, top-.03), (.285, .335, .13), const("#4A3F46"), 24, 10)
    eyes(p, fx, fy, top+.068, .125, .055, 100, 100, .098, .118)
    p.dome(T(fx, fy-.195, top+.045), (.055, .038, .035), const("#E79A9E"), 10, 6)
    for sx in (-1, 1): p.dome(T(fx+sx*.275, fy+.13, top-.01) @ Rz(-sx*100) @ Rx(12), (.082, .15, .045), flat(20), 12, 8, cut=-2, mod=leaf)
    for dx, dy, q in ((-.17, .27, .10), (-.06, .335, .115), (.07, .33, .115), (.18, .265, .10), (0, .235, .11)): p.dome(T(fx+dx, fy+dy, top+.035), (q, q, q*.85), const("#FFF9EE"), 12, 8)
def horse_head(p, fx, fy, top, cells):
    p.dome(T(fx, fy+.10, top-.025), (.075, .29, .045), const("#FBE9D2"), 14, 6)
    p.dome(T(fx, fy-.20, top-.015), (.285, .20, .16), flat(14), 20, 10)
    eyes(p, fx, fy, top-.004, .235, .115, 3, 3, .108, .138)
    for sx in (-1, 1): p.dome(T(fx+sx*.235, fy+.345, top+.0) @ Rz(-sx*14) @ Rx(30), (.092, .18, .05), flat(18), 12, 8, cut=-2, mod=leaf)
    for dx, dy, L, a in ((-.09, .34, .13, 24), (.09, .34, .13, -20), (.0, .33, .17, 5)): p.dome(T(fx+dx, fy+dy, top+.02) @ Rz(a), (.075, L, .07), const("#4A2A1C"), 10, 6)
def cat_head(p, fx, fy, top, cells):
    p.dome(T(fx, fy-.17, top-.02), (.205, .145, .125), flat(17), 20, 10); p.dome(T(fx, fy-.085, top+.075), (.058, .042, .04), const("#F27F8C"), 10, 6)
    eyes(p, fx, fy, top-.004, .235, .09, 4, 4, .115, .142)
    for sx in (-1, 1):
        p.dome(T(fx+sx*.27, fy+.335, top) @ Rz(-sx*20) @ Rx(26), (.15, .165, .055), flat(19), 12, 8, cut=-2, mod=lambda c: Vector((c.x*(1-c.y)*.62, c.y, c.z - .35*c.x*c.x)))
        for a in (8, -14): p.dome(T(fx+sx*.315, fy-.165+a*.0025, top-.0) @ Rz(sx*a), (.105, .011, .014), const("#FFF6E8"), 8, 6)
    for dx, L in ((-.085, .075), (0, .11), (.085, .075)): p.dome(T(fx+dx, fy+.335-abs(dx)*.2, top-.008), (.026, L, .022), const("#D9591A"), 8, 6)
def dog_head(p, fx, fy, top, cells):
    p.dome(T(fx+.215, fy+.12, top-.02), (.18, .20, .042), const("#5F779E"), 18, 6)
    p.dome(T(fx, fy-.29, top-.03), (.066, .10, .075), const("#F27F8C"), 12, 6)
    p.dome(T(fx, fy-.155, top-.02), (.225, .165, .15), flat(17), 20, 10); p.dome(T(fx, fy-.065, top+.095), (.082, .06, .055), const("#2B2A33"), 12, 8)
    eyes(p, fx, fy, top-.004, .215, .12, 102, 102, lift=.018)
    for sx in (-1, 1): p.dome(T(fx+sx*.375, fy+.215, top-.0) @ Rz(180+sx*24) @ Rx(-10), (.12, .22, .06), const("#546B92"), 12, 8, cut=-2, mod=leaf)
# Only the sheep and the chicken have tails: a thin raised one reads as something rude on a block seen from above.
def puff_tail(col, n, q0, spread):
    def fn(p, tail, top):
        if tail is None: return
        c, d, q = tail["c"], tail["dir"], tail["perp"]; R = [(0, 0, 1)] if n == 1 else [(0, 0, 1.1), (0, .7, .85), (0, -.7, .85), (.65, 0, .85), (-.65, 0, .85)][:n]
        for a, b, k in R: o = c + d*(.16 + a*spread) + q*(b*spread); p.dome(T(o[0], o[1], top+.01), (q0*k, q0*k, q0*k*.9), const(col), 12, 8)
    return fn
def feather_tail(p, tail, top):
    if tail is None: return
    c, d = tail["c"], tail["dir"]; ang = math.degrees(math.atan2(d[1], d[0])) - 90
    for a, col in ((-34, "#F2A922"), (34, "#F2A922"), (0, "#FFE07A")): p.dome(T(c[0]-d[0]*.06, c[1]-d[1]*.06, top+.01) @ Rz(ang+a) @ T(0, .17, 0) @ Rx(10), (.085, .19, .05), const(col), 12, 8, cut=-2, mod=leaf)
none = lambda *a: None

ANIMALS = {"Cow": (Puffy(), cow_head, none, 15), "Pig": (Puffy(R=.30), pig_head, none, 16), "Chicken": (Puffy(R=.31), chicken_head, feather_tail, 21),
    "Sheep": (Puffy(R=.29, GAP=.07, SCALLOP=.03), sheep_head, puff_tail("#FFF9EE", 5, .10, .09), None), "Horse": (Puffy(), horse_head, none, 24),
    "Cat": (Puffy(R=.29), cat_head, none, 22), "Dog": (Puffy(R=.28), dog_head, none, 23),
    "HayBale": (Puffy(R=.17, HGT=.80, TOP=.05), none, none, None)}
PADS = {"Cow": "#F4EBDB", "Pig": "#FFA9BD", "Chicken": "#FFD85E", "Sheep": "#CFE3C4", "Horse": "#A9683F", "Cat": "#FFAE5C", "Dog": "#A6BADB"}

def coat_offset(name, uvp, face):
    """Where in the coat this shape is cut from: random slack, with the face on a spot-free place."""
    r = random.Random(name); mn, mx = uvp.min(0), uvp.max(0); best = None
    if name.startswith("Hay"): return -mn + .02  # keeps the twine through the middle of every cell
    for _ in range(400):
        o = np.array([r.uniform(.03 - mn[k], max(.031 - mn[k], 4.97 - mx[k])) for k in (0, 1)]); f = o + face
        sp = SPOTS if name.startswith("Cow") else DOGSPOTS if name.startswith("Dog") else HORSESPOTS if name.startswith("Horse") else (); bad = sum(max(0, q[2] + .47 - math.hypot(f[0]-q[0], f[1]-q[1])) for q in sp)
        if best is None or bad < best[0]: best = (bad, o)
        if bad == 0: break
    return best[1]

def ao(ob_bm, strength=1.0, n=72):
    """Ambient occlusion per vertex against the block itself and the ground."""
    bm2 = ob_bm.copy(); v = [bm2.verts.new(p) for p in ((-9, -9, 0), (9, -9, 0), (9, 9, 0), (-9, 9, 0))]; bm2.faces.new(v)
    tree = BVHTree.FromBMesh(bm2); bm2.free(); ob_bm.normal_update(); rng = random.Random(1); out = {}
    dirs = []
    for i in range(n):
        z = 1 - 2*(i+.5)/n; a = i*2.39996; r = math.sqrt(1-z*z); dirs.append(Vector((r*math.cos(a), r*math.sin(a), z)))
    for v in ob_bm.verts:
        N = v.normal; hit = tot = 0
        for d in dirs:
            w = d.dot(N)
            if w <= .05: continue
            tot += w; h = tree.ray_cast(v.co + N*.012, d, .9)
            if h[0] is not None: hit += w*(1 - (h[3]/.9)**1.0*.75)
        out[v] = 1 - hit/max(tot, 1e-6)
    return out

def finish(p, name, col, soften=0):
    bm = p.bm; occ = {v: a + (1-a)*soften for v, a in ao(bm).items()}
    me = bpy.data.meshes.new(name); eyes = [v[p.eye] for v in bm.verts]; faces = [v[p.face] for v in bm.verts]; vals = [occ[v] for v in bm.verts]
    bm.to_mesh(me); bm.free()
    at = me.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    for i, (a, e, f) in enumerate(zip(vals, eyes, faces)): at.data[i].color = (max(a, .9) if e else a, f/2, 0, 0 if e else 1)
    for f in me.polygons: f.use_smooth = True
    me.materials.append(MAT); ob = bpy.data.objects.new(name, me); col.objects.link(ob); return ob

def build_block(animal, shape, col):
    B, head, tail, bl = ANIMALS[animal]; cells, face = SHAPES[shape]; bc = [(x, -y) for x, y in cells]; fx, fy = face[0], -face[1]
    s = build_shape(bc, B); rings = [np.array(r) for r in s["rings"]]; name = f"{animal}_{shape}"
    mid = next(i for i, q in enumerate(B.PROFILE) if q[1] >= B.HGT-B.R-1e-6)
    nrm = rings[mid] - rings[-1]; nrm /= np.maximum(np.linalg.norm(nrm, axis=1), 1e-6)[:, None]
    uvp = []
    for k, r in enumerate(rings):  # planar on top, then folded outwards by the way down the side
        d = 0 if k >= mid else s["vrow"][mid] - s["vrow"][k]; uvp.append(rings[max(k, mid)] + nrm*d*SIDE)
    allp = np.concatenate(uvp + [s["cap_v"]]); o = coat_offset(name, allp, np.array([fx, fy])); x0, y0 = coat_origin(COATS[animal])
    U = lambda q: ((x0 + (q[0]+o[0])*CELL)/TEX, (y0 + (q[1]+o[1])*CELL)/TEX)
    p = Parts(); bm = p.bm; N = len(rings[0])
    RV = [[bm.verts.new((*q, B.PROFILE[k][1])) for q in rings[k]] for k in range(len(rings))]
    for k in range(len(rings)-1):
        for j in range(N):
            j2 = (j+1) % N; f = bm.faces.new((RV[k][j], RV[k][j2], RV[k+1][j2], RV[k+1][j]))
            for l, q in zip(f.loops, (uvp[k][j], uvp[k][j2], uvp[k+1][j2], uvp[k+1][j])): l[p.uv].uv = U(q)
    CV = [bm.verts.new((*q, z)) for q, z in zip(s["cap_v"], s["cap_z"])]
    for fi in s["cap_f"]:
        a, b, c = [s["cap_v"][q] for q in fi[:3]]
        if (b-a)[0]*(c-a)[1] - (b-a)[1]*(c-a)[0] < 0: fi = list(reversed(fi))
        f = bm.faces.new([CV[q] for q in fi])
        for l, q in zip(f.loops, fi): l[p.uv].uv = U(s["cap_v"][q])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
    top = B.HGT + B.BULGE_TOP
    # blush: soft discs hugging the top
    tree = BVHTree.FromBMesh(bm); body = set(bm.verts)
    for sx in (-1, 1) if bl else ():
        ret = bmesh.ops.create_circle(bm, cap_ends=True, cap_tris=True, segments=14, radius=1); cx, cy = fx+sx*(.375 if animal == "Pig" else .385), fy-.03
        for f in {f for v in ret["verts"] for f in v.link_faces}:
            for l in f.loops: l[p.uv].uv = tile_uv(bl, l.vert.co.x*.5+.5, l.vert.co.y*.5+.5)
        for v in ret["verts"]:
            x, y = cx + v.co.x*.085, cy + v.co.y*.06; h = tree.ray_cast(Vector((x, y, 2)), Vector((0, 0, -1))); v.co = (x, y, (h[0].z if h[0] else top) + .006)
    head(p, fx, fy, top, set(bc)); front = set(bm.verts); tail(p, tail_info(set(bc), fx, fy), top)
    for v in bm.verts: v[p.face] = 0 if v in body else 2 if v in front else 1
    return finish(p, name, col)

def build_blanket(shape, col):
    """The patchwork blanket of a sleeping block, open over the face's cell, with the nightcap."""
    cells, face = SHAPES[shape]; bc = {(x, -y) for x, y in cells}; fx, fy = face[0], -face[1]; one = len(bc) == 1
    k = ANIMALS["Cow"]; ANIMALS["Cow"] = (Puffy(R=.20), none, none, None); src = build_block("Cow", shape, col); ANIMALS["Cow"] = k  # boxier than any animal, so it fits hay too
    me = src.data; me.color_attributes.remove(me.color_attributes["Col"]); p = Parts(); bm = p.bm; bm.from_mesh(me)
    bpy.data.objects.remove(src); p.uv = bm.loops.layers.uv["UVMap"]; p.eye = bm.verts.layers.int["eye"]; p.face = bm.verts.layers.int["face"]; bm.normal_update()
    for v in bm.verts: v.co += v.normal*.022
    def cut(co, no): bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no, dist=1e-4)
    lo = fy - (.33 if one else .46); hi = fy + (.5 if any(abs(x-fx) < .6 and y > fy+.4 for x, y in bc) else 9); hem = .10
    xl, xr = (.5 if any((x-fx)*s > .6 and abs(y-fy) < .6 for x, y in bc) else 9 for s in (-1, 1))  # fully open where the face is at the edge
    for i in range(-12, 13):
        for no in ((1, 0, 0), (0, 1, 0)): cut((i*.5, i*.5, 0), no)
    for q in (lo, lo-hem, fy+.5, fy+.5+hem): cut((0, q, 0), (0, 1, 0))
    for q in (-.5-hem, -.5, .5, .5+hem): cut((fx+q, 0, 0), (1, 0, 0))
    cut((0, 0, .15), (0, 0, 1))
    def inside(c, m): return -xl-m < c.x-fx < xr+m and lo-m < c.y < hi+m
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.calc_center_median().z < .15 or inside(f.calc_center_median(), 0)], context="FACES"); bm.normal_update()
    hems = {f for f in bm.faces if inside(f.calc_center_median(), hem)}
    for f in bm.faces:
        c = f.calc_center_median(); px, py = math.floor(c.x*2), math.floor(c.y*2); t = HEM if f in hems else (QA, QB)[(px+py) % 2]
        for l in f.loops: l[p.uv].uv = tile_uv(t, min(max(l.vert.co.x*2-px, 0), 1), min(max(l.vert.co.y*2-py, 0), 1))
    for v in {v for f in hems for v in f.verts}: v.co += v.normal*.016
    rim = [e for e in bm.edges if e.is_boundary and any(f in hems for f in e.link_faces) and inside((e.verts[0].co+e.verts[1].co)/2, .02)]
    nrm = {v: v.normal.copy() for e in rim for v in e.verts}; at = {v: v.co.copy() for v in nrm}
    ret = bmesh.ops.extrude_edge_only(bm, edges=rim)["geom"]
    for v in (g for g in ret if isinstance(g, bmesh.types.BMVert)):
        o = min(at, key=lambda q: (at[q]-v.co).length_squared); v.co -= nrm[o]*.07
    for f in (g for g in ret if isinstance(g, bmesh.types.BMFace)):
        for l in f.loops: l[p.uv].uv = tile_uv(HEM, .5, .5)
    # nightcap: up from the forehead, then flopping over to the right
    old = set(bm.verts); top = .93; at = lambda t: (lambda co: tile_uv(t, .5, .5)); n = 11; pts = []; rad = []
    for i in range(n):
        t = i/(n-1); a = t*2.5; pts.append((fx - .03 + .33*(1-math.cos(a))*.62, fy + .25 + .17*math.sin(a*.85), top - .03 + .24*math.sin(a))); rad.append(.215*(1-t)**.75 + .035)
    p.tube(pts, rad, lambda t: tile_uv(CAP, .5, .5), 14)
    ring = [(fx - .03 + .205*math.cos(a), fy + .245 + .15*math.sin(a), top + .02) for a in [q/16*2*math.pi for q in range(17)]]; p.tube(ring, [.052]*17, lambda t: tile_uv(TRIM, .5, .5), 8)
    p.dome(T(*pts[-1]) @ T(.02, 0, -.02), (.085, .085, .085), at(TRIM), 12, 8, cut=-2)
    for v in bm.verts: v[p.face] = 0 if v in old else 2
    return finish(p, f"Blanket_{shape}", col, .25)

def rbox(p, M, size, uvf, bevel=.03, seg=2):
    ret = bmesh.ops.create_cube(p.bm, size=1); vs = ret["verts"]
    bmesh.ops.scale(p.bm, vec=size, verts=vs); es = list({e for v in vs for e in v.link_edges})
    r = bmesh.ops.bevel(p.bm, geom=es, offset=bevel, segments=seg, profile=.6, affect="EDGES")
    vs = list({v for f in r["faces"] for v in f.verts} | {v for v in vs if v.is_valid}); stack = list(vs); seen = set(vs)
    while stack:
        for e in stack.pop().link_edges:
            for v in e.verts:
                if v not in seen: seen.add(v); stack.append(v)
    return p.add({"verts": list(seen)}, M, uvf)
def build_gate(animal, col):
    B, head, tail, bl = ANIMALS[animal]; p = Parts(); H = .10
    r = random.Random(animal); k = r.uniform(0, 5)
    for i, (x, y, w, h) in enumerate(((0, .44, .98, .10), (0, -.44, .98, .10), (-.44, 0, .10, .80), (.44, 0, .10, .80))):
        rbox(p, T(x, y, H/2+.01), (w, h, H+.02), (lambda co, i=i: WOOD(k + i + (co.x if i < 2 else co.y), .5 + (co.y if i < 2 else co.x)*2.5)), .028)
    c = PADS[animal]
    ret = bmesh.ops.create_grid(p.bm, x_segments=4, y_segments=4, size=.42); p.add(ret, T(0, 0, H - .015), const(c))
    n0 = len(p.bm.verts); head(p, 0, 0, 0, set()); p.bm.verts.ensure_lookup_table(); V = p.bm.verts[n0:]
    ys = [v.co.y for v in V]; m = (min(ys)+max(ys))/2; k = min(.80, .80/(max(ys)-min(ys)), .86/(2*max(abs(v.co.x) for v in V)))
    for v in V: v.co = (v.co.x*k, (v.co.y-m)*k, v.co.z*.34 + H - .012)   # the whole head, pressed flat into the frame
    return finish(p, f"{animal}Gate", col, .55)
def build_fence(col):
    p = Parts(); H = .60
    rbox(p, T(0, 0, H/2), (.24, .24, H), lambda co: WOOD(2 + co.z, .5 + (co.x+co.y)*1.2), .06, 3); a = finish(p, "FencePost", col)
    obs = [a]
    for nm, L in (("FenceRail", .5), ("FenceRailDiag", .5*math.sqrt(2))):
        p = Parts()
        for i, z in enumerate((.20, .43)): rbox(p, T(0, L/2, z), (.09, L+.02, .15), lambda co, i=i: WOOD(4 + i*2 + co.y, .5 + (co.z+co.x)*2.2), .03)
        obs.append(finish(p, nm, col))
    return obs

def save_atlas():
    os.makedirs(OUT, exist_ok=True); im = bpy.data.images.new("Farm_Atlas", TEX, TEX, alpha=False); im.pixels.foreach_set(atlas.ravel())
    im.filepath_raw = os.path.join(OUT, "Farm_Atlas.png"); im.file_format = "PNG"; im.save(); im.pack(); return im
def export(ob):
    turn = Matrix.Rotation(math.pi, 4, "Z"); ob.data.transform(turn); bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, ob.name + ".fbx"), use_selection=True, object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, axis_forward="-Z", axis_up="Y",
        mesh_smooth_type="OFF", colors_type="LINEAR", add_leaf_bones=False, bake_anim=False, path_mode="STRIP"); ob.data.transform(turn.inverted())
def setup():
    global MAT
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    MAT = bpy.data.materials.new("Farm"); MAT.use_nodes = True; nt = MAT.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    t = nt.nodes.new("ShaderNodeTexImage"); vc = nt.nodes.new("ShaderNodeVertexColor"); vc.layer_name = "Col"; sp = nt.nodes.new("ShaderNodeSeparateColor"); m = nt.nodes.new("ShaderNodeMix"); m.data_type = "RGBA"; m.blend_type = "MULTIPLY"; m.inputs[0].default_value = 1
    nt.links.new(vc.outputs[0], sp.inputs[0]); nt.links.new(t.outputs[0], m.inputs[6]); nt.links.new(sp.outputs[0], m.inputs[7]); nt.links.new(m.outputs[2], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = .5
    return t
if __name__ == "__main__":
    tex = setup(); col = bpy.context.scene.collection; args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
    only = args[0].split(",") if args and args[0] != "all" else list(SHAPES)
    if len(args) > 2: ANIMALS = {k: v for k, v in ANIMALS.items() if k in args[2].split(",")}
    obs = [build_block(a, s, col) for a in ANIMALS for s in only] + [build_gate(a, col) for a in ANIMALS if a != "HayBale"] + (build_fence(col) + [build_blanket(s, col) for s in only] if "Cow" in ANIMALS else [])
    im = save_atlas(); tex.image = im
    for o in obs: export(o)
    print("TRIS", {o.name: sum(len(f.vertices)-2 for f in o.data.polygons) for o in obs})
    # contact sheet
    x = y = 0; row = 0
    for o in obs:
        w = o.dimensions.x + .5; 
        if x + w > 21: x = 0; y -= 4.4
        o.location = (x - min(c[0] for c in o.bound_box), y - max(c[1] for c in o.bound_box), 0); x += w
    sc = bpy.context.scene; cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); col.objects.link(cam); sc.camera = cam
    h = -y + 4.4; cam.data.lens_unit = "FOV"; cam.data.angle = math.radians(30); c = Vector((10.5, -h/2+.4, 0)); d = 42
    cam.location = c + Vector((0, -math.cos(math.radians(70))*d, math.sin(math.radians(70))*d)); cam.rotation_euler = (math.radians(20), 0, 0)
    bpy.ops.mesh.primitive_plane_add(size=80); gm = bpy.data.materials.new("G"); gm.use_nodes = True; next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (.62, .40, .20, 1); bpy.context.object.data.materials.append(gm)
    L = bpy.data.lights.new("Sun", "SUN"); L.energy = 2.6; L.angle = .35; L.color = (1, .95, .85); lo = bpy.data.objects.new("Sun", L); col.objects.link(lo); lo.rotation_euler = (math.radians(38), math.radians(-28), 0)
    w = sc.world or bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; next(n for n in w.node_tree.nodes if n.type == "BACKGROUND").inputs[0].default_value = (.75, .85, 1, 1); next(n for n in w.node_tree.nodes if n.type == "BACKGROUND").inputs[1].default_value = .8
    sc.view_settings.view_transform = "Standard"; sc.render.resolution_x, sc.render.resolution_y = 1500, 1100
    try: sc.render.engine = "BLENDER_EEVEE"
    except TypeError: sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.filepath = args[1] if len(args) > 1 else "C:/tmp/sheet.png"; bpy.ops.render.render(write_still=True)
