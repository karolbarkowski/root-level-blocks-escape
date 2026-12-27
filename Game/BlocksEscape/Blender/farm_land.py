# The level map's first step: ten places on the farm, one per region:
# farm_land.py -- <out> <percent> <samples> [places | paths]
# They lie on the game's own meadow (transparent here, with their shadows). To a .png it draws them all together; to a
# folder each place and each stretch of path as its own picture, with frames_<part>.txt saying where in the 1080 x 2400
# layout each belongs (name, x, y, width, height, from the top left; for a place also where its front edge is). MapArtSetup packs them.
import os; HERE = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(HERE, "farm_props.py"), encoding="utf8").read().split("PROPS = {")[0].replace("LEAN = .62; YAW = -22", "LEAN = 0; YAW = -24")
import sys, time; T0 = time.time(); A = sys.argv[sys.argv.index("--")+1:]; OUTP, PC, SM = A[0], int(A[1]), int(A[2]); sys.argv = sys.argv[:sys.argv.index("--")+1] + [A[0]]
exec(src); bpy.data.objects.remove(G); PART = A[3] if len(A) > 3 else ""
LAYER = ""; put_ = put
def put(me, M4, par=None): o = put_(me, M4, par); o["layer"] = LAYER; return o
# leaves and planks keep their own shade after being joined
for m in bpy.data.materials:
    if not m.use_nodes: continue
    for n in [n for n in m.node_tree.nodes if n.type == "OBJECT_INFO"]:
        geo = m.node_tree.nodes.new("ShaderNodeNewGeometry")
        for l in list(n.outputs["Random"].links): m.node_tree.links.new(geo.outputs["Random Per Island"], l.to_socket)
def proto(fn, seed=1):
    """Whatever fn builds at the origin, joined into one mesh."""
    R.seed(seed); old = set(bpy.data.objects); fn(); new = [o for o in bpy.data.objects if o not in old and not o.hide_render]
    for o in set(bpy.data.objects) - old - set(new): bpy.data.objects.remove(o)
    bpy.context.view_layer.update(); dg = bpy.context.evaluated_depsgraph_get(); baked = {}; V, LV, LS, LT_, MI, SM_ = [], [], [], [], [], []; mats = []; nv = nl = 0
    for o in new:  # each different mesh is evaluated once, then copied into place
        key = o.data.name
        if key not in baked:
            me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); c = np.empty(len(me.vertices)*3, "f"); me.vertices.foreach_get("co", c); lv = np.empty(len(me.loops), "i"); me.loops.foreach_get("vertex_index", lv)
            n = len(me.polygons); ls, mi, sm = np.empty(n, "i"), np.empty(n, "i"), np.empty(n, "?"); me.polygons.foreach_get("loop_start", ls); me.polygons.foreach_get("material_index", mi); me.polygons.foreach_get("use_smooth", sm)
            for m in o.data.materials:
                if m not in mats: mats.append(m)
            remap = np.array([mats.index(m) for m in o.data.materials] or [0]); baked[key] = (c.reshape(-1, 3), lv, ls, remap[np.clip(mi, 0, len(remap)-1)], sm); bpy.data.meshes.remove(me)
        c, lv, ls, mi, sm = baked[key]; M4 = np.array(o.matrix_world); V.append(c @ M4[:3, :3].T + M4[:3, 3]); LV.append(lv+nv); LS.append(ls+nl); MI.append(mi); SM_.append(sm); nv += len(c); nl += len(lv)
    V, LV, LS, MI, SM_ = [np.concatenate(q) for q in (V, LV, LS, MI, SM_)]; me = bpy.data.meshes.new("proto"); me.vertices.add(nv); me.vertices.foreach_set("co", V.astype("f").ravel()); me.loops.add(nl); me.loops.foreach_set("vertex_index", LV.astype("i")); me.polygons.add(len(LS)); me.polygons.foreach_set("loop_start", LS.astype("i"))
    for m in mats: me.materials.append(m)
    me.polygons.foreach_set("material_index", MI.astype("i")); me.polygons.foreach_set("use_smooth", SM_); me.update(calc_edges=True)
    bpy.data.batch_remove(new); print("PROTO %.1f" % (time.time()-T0), nv, flush=True); return me
PITCH_ = math.radians(58); sinp, cosp = math.sin(PITCH_), math.cos(PITCH_)
def pos(px, py): return (px-540)/100, (1225-py)/100/sinp  # screen pixels to the ground
def ground_mat(name, a, b_, c):
    m = mat(name, b_, .85); nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); tc = nt.nodes.new("ShaderNodeTexCoord"); n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 1.6; n.inputs["Detail"].default_value = 4; n.inputs["Distortion"].default_value = 1.0
    cr = nt.nodes.new("ShaderNodeValToRGB"); e = cr.color_ramp.elements; e[0].position, e[0].color = .36, lin(a); e[1].position, e[1].color = .64, lin(c); e.new(.5).color = lin(b_); nt.links.new(tc.outputs["Object"], n.inputs[0]); nt.links.new(n.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], b.inputs["Base Color"]); M[name] = m; return m
ground_mat("gGrass", "#7FC043", "#8FCB4B", "#A0D65A"); ground_mat("gGreen", "#559C38", "#66AC3E", "#79BC48"); ground_mat("gGold", "#DDAE3E", "#EBC252", "#F5D46C"); ground_mat("gSand", "#D3A566", "#DFB777", "#EAC78B"); ground_mat("gSoil", "#7F5030", "#8E5D39", "#9C6B45"); ground_mat("gOlive", "#86B548", "#98C255", "#AACD66")
ground_mat("earth", "#8A5A3A", "#A06B47", "#B57F58"); ground_mat("stone", "#7D6A60", "#94817A", "#A9978F")
M["stripeR"] = mat("stripeR", "#E2483C", .6); M["apple"] = mat("apple", "#E5382C", .3); M["pump"] = mat("pump", "#F58A24", .4, .06); M["wheat"] = mat("wheat", "#F2C445", .6, .10); M["cloud"] = mat("cloud", "#FFFFFF", .9, 0, None, 0, .4); M["path"] = mat("path", "#E3C48C", .9); M["cab"] = mat("cab", "#9AD968", .5, .1)
def wob(a, k): return 1 + .30*mnoise.noise(Vector((math.cos(a)*1.4, math.sin(a)*1.4, k*3.7))) + .07*mnoise.noise(Vector((math.cos(a)*4, math.sin(a)*4, k*5.1)))
def island(x, y, rx, ry, top, k):
    """A low patch of ground with a soft, uneven edge."""
    n = 120; bm = bmesh.new(); rings = []
    for r, z in ((.93, .055), (.975, .045), (1.0, .02), (1.01, -.02)):
        rings.append([bm.verts.new((rx*wob(a, k)*r*math.cos(a), ry*wob(a, k)*r*math.sin(a), z)) for a in [i/n*2*math.pi for i in range(n)]])
    bm.faces.new(rings[0])
    for p, q in zip(rings, rings[1:]):
        for i in range(n): bm.faces.new((p[i], q[i], q[(i+1) % n], p[(i+1) % n]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); put(mesh("patch", bm, top), T(x, y, 0))
def trail(pts, w_=.24):
    """A sandy path through the points, with pebbles and grass along its edges."""
    c = []; P4 = [pts[0]] + pts + [pts[-1]]
    for i in range(len(pts)-1):
        a, b_, d, e = [Vector(q) for q in P4[i:i+4]]
        for j in range(24): t = j/24; c.append(.5*((2*b_)+(d-a)*t+(2*a-5*b_+4*d-e)*t*t+(3*b_-a-3*d+e)*t**3))
    global LAYER; bm = bmesh.new(); L_ = []
    for i, q in enumerate(c):
        LAYER = f"path{min(i//48, 8)+1}"
        d = (c[min(i+1, len(c)-1)]-c[max(i-1, 0)]).normalized(); nrm = Vector((-d.y, d.x)); row = []
        for u, z in ((-1.06, -.01), (-.9, .018), (0, .026), (.9, .018), (1.06, -.01)): e = q+nrm*u*w_*(1+.28*mnoise.noise(Vector((q.x*1.7, q.y*1.7, u*2)))); row.append((e.x, e.y, z))
        L_.append(row)
        if i % 2 == 0:
            for sy in (-1, 1):
                e = q+nrm*sy*w_*R.uniform(1.1, 1.5)
                if any(math.hypot((e.x-a)/c_, (e.y-b_)/d_) < 1.12 for a, b_, c_, d_ in Q.values()): continue
                if R.random() < .45: tuft(e.x, e.y, R.uniform(.26, .38), 5)
                elif R.random() < .35: z = R.uniform(.05, .09); rock(e.x, e.y, (z*1.3, z, z*.7), "rock", i+sy)
    bm.free()
    for g_ in range(9):  # from the middle of a place to the middle of the next
        bm = bmesh.new(); rows_ = [[bm.verts.new(v) for v in row] for row in L_[g_*48:g_*48+49]]
        for p, q in zip(rows_, rows_[1:]):
            for j in range(4): bm.faces.new((p[j], p[j+1], q[j+1], q[j]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces); LAYER = f"path{g_+1}"; put(mesh("trail", bm, "gSand"), Matrix.Identity(4))
def inside(k, rx, ry, dx, dy, m_=.86): a = math.atan2(dy/ry, dx/rx); return math.hypot(dx/rx, dy/ry) < m_*wob(a, k)
# ---------------------------------------------------------------- models
TREES = [proto(lambda s=s: tree(0, 0, 1, seed=s), s) for s in (1, 2)]
def fruit():
    tree(0, 0, 1, seed=5)
    for i in range(26):
        a, h = i*2.4, R.uniform(-.2, .8); q = 1.75*math.sqrt(1-h*h*.8); put(sphere("ap", "apple", 2), T(q*math.cos(a), q*math.sin(a)-.15, 3.0+h*1.3) @ S3(.21, .21, .21))
FRUIT = proto(fruit, 5); BUSHES = {c: proto(lambda c=c: bush(0, 0, 1, c, 7, 3), 3) for c in (("pink", "pink", "lemon"), ("white", "blue"), ("orange", "white", "pink"))}
def pine():
    put(cyl("pt", "trunk", .2, .16, .8, 16), T(0, 0, .35))
    for i, (r, z) in enumerate(((1.05, .95), (.84, 1.6), (.60, 2.2), (.36, 2.75))):
        put(cyl("pc", "treeD", r*.9, .06, .95, 24, .02), T(0, 0, z))
        for k in range(3):
            n = int(26*r)+6
            for q in range(n): a = (q+.5*k)/n*6.283; put(LT, T(0, 0, z+.38-k*.26) @ Rot("Z", math.degrees(a)) @ T(0, r*(.12+.26*k), 0) @ Rot("X", -42) @ S3(.42*r+.1, .42*r+.12, .5))
PINE = proto(pine); BARN = proto(lambda: barn(0, 0), 7); POND = proto(lambda: pond(0, 0), 8); CRATE = proto(lambda: crate(0, 0), 2)
def bale():
    put(cyl("hb", "hay", .5, .5, .9, 40, .08), Rot("X", 90))
    for i in range(170): a = R.uniform(0, 6.28); put(HY[i % 4], Rot("Z", 0) @ T(.49*math.cos(a), R.uniform(-.42, .42), .49*math.sin(a)) @ Rot("Y", 90-math.degrees(a)+R.uniform(-8, 8)) @ Rot("X", R.choice((80, -80))) @ S3(.7, .6, .5))
    for r in (.12, .24, .36): torus(r, .022, T(0, -.46, 0) @ Rot("X", 90), "wheat")
BALE = proto(bale, 3)
def wheat():
    for i in range(9): dx, dy = R.uniform(-.16, .16), R.uniform(-.12, .12); put(cyl("ws", "hay", .014, .014, .5, 6, 0), T(dx, dy, .25)); put(sphere("we", "wheat", 2), T(dx, dy, .55) @ Rot("X", R.uniform(-15, 15)) @ Rot("Y", R.uniform(-15, 15)) @ S3(.05, .05, .13))
WHEAT = [proto(wheat, s) for s in (1, 2, 3)]
def pumpkin():
    for i in range(7): a = i*.8976; put(sphere("pk", "pump", 3), T(math.cos(a)*.13, math.sin(a)*.13, .2) @ S3(.2, .2, .22))
    put(cyl("pst", "leafB", .04, .03, .14, 10), T(0, 0, .45))
    for i in range(4): put(LA, T(0, 0, .04) @ Rot("Z", i*90+30) @ Rot("X", 12) @ S3(.5, .55, .5))
PUMP = proto(pumpkin)
def cabbage():
    for i in range(8): put(LY, T(0, 0, .03) @ Rot("Z", i*45) @ Rot("X", 28) @ S3(.36, .3, .3))
    put(sphere("cb", "cab", 3), T(0, 0, .15) @ S3(.16, .16, .14))
CAB = proto(cabbage)
def windmill():
    put(cyl("mill", "trim", .62, .42, 1.9, 40, .04), T(0, 0, .95)); put(cyl("cap", "red", .54, .05, .55, 40, .03), T(0, 0, 2.15)); put(cyl("band", "woodD", .655, .64, .16, 40, .02), T(0, 0, .1))
    put(box("door", "woodD", .30, .06, .5, .03), T(0, -.60, .3) @ Rot("X", 6)); put(box("win", "dark", .2, .06, .2, .02), T(0, -.51, 1.25) @ Rot("X", 6)); H_ = T(0, -.62, 1.85) @ Rot("Y", 24)
    put(sphere("hub", "woodD", 3), H_ @ S3(.1, .1, .1))
    for i in range(4):
        q = H_ @ Rot("Y", 90*i); put(box("arm", "woodD", .06, .05, 1.25, .01), q @ T(0, 0, .62)); put(box("sail", "trim", .30, .03, .92, .01), q @ T(.16, 0, .76))
        for z in (.45, .76, 1.07): put(box("bar", "wood", .30, .05, .03, .005), q @ T(.16, 0, z))
MILL = proto(windmill)
def stall():
    put(box("counter", "wood", 1.7, .7, .55, .04), T(0, 0, .28))
    for sx in (-1, 1):
        for sy in (-1, 1): put(box("pole", "woodD", .08, .08, 1.5, .02), T(sx*.82, sy*.38, .75))
    for i in range(8): put(box("aw", "stripeR" if i % 2 else "trim", .24, 1.15, .06, .025), T(-.84+i*.24, -.08, 1.55) @ Rot("X", 24)); put(sphere("sc", "stripeR" if i % 2 else "trim", 3), T(-.84+i*.24, -.60, 1.30) @ S3(.12, .035, .12))
    for i in range(16): put(sphere("gd", ("apple", "pump", "lemon", "cab")[i//4], 2), T(-.66+(i//4)*.44+R.uniform(-.1, .1), -.15+(i % 2)*.2-.05, .62+.08*(i % 3)) @ S3(.1, .1, .1))
STALL = proto(stall)
def bridge(p, q):
    d = Vector((q[0]-p[0], q[1]-p[1])); L_ = d.length; a = math.degrees(math.atan2(d.y, d.x)); n = max(4, round(L_/.17)); B0 = T(p[0], p[1], 0) @ Rot("Z", a); sag = lambda t: .06-.26*math.sin(math.pi*t)
    for i in range(n): t = (i+.5)/n; put(box("bp", "wood", L_/n-.03, .50, .07, .015), B0 @ T(L_*t, R.uniform(-.02, .02), sag(t)) @ Rot("Z", R.uniform(-3, 3)))
    for sy in (-1, 1):
        for t in (0, .33, .67, 1): put(box("bpst", "woodD", .08, .08, .42, .02), B0 @ T(L_*t, sy*.25, sag(t)+.2))
        for i in range(12): t = (i+.5)/12; put(cyl("rope", "hay", .022, .022, L_/12+.03, 8, 0), B0 @ T(L_*t, sy*.25, sag(t)+.36) @ Rot("Y", 90))
def rail(pts):
    for (xa, ya), (xb, yb) in zip(pts, pts[1:]):
        a = math.degrees(math.atan2(yb-ya, xb-xa)); L_ = math.hypot(xb-xa, yb-ya)
        for z in (.13, .28): put(box("rl", "wood", L_, .035, .07, .012), T((xa+xb)/2, (ya+yb)/2, z) @ Rot("Z", a))
    for x, y in pts: put(box("rp", "wood", .09, .09, .42, .02), T(x, y, .2))
def at_(me, x, y, s, rz=0): put(me, T(x, y, 0) @ Rot("Z", rz) @ S3(s, s, s))
def rim(X, Y, rx, ry, k, n, s=.34):
    n = int(n*2.6)
    for i in range(n):
        a = i/n*6.283+R.uniform(-.12, .12); w_ = R.uniform(.94, 1.03)*wob(a, k); tuft(X+rx*w_*math.cos(a), Y+ry*w_*math.sin(a), s*R.uniform(.8, 1.15), 5)
def blooms(X, Y, rx, ry, k, n, cols, s=.10):
    for i in range(n):
        a, r = R.uniform(0, 6.28), .85*math.sqrt(R.random()); flower(X+rx*r*math.cos(a), Y+ry*r*math.sin(a), s*R.uniform(.85, 1.2), R.choice(cols), .10)
def rows(X, Y, rx, ry, k, me, dy, dx, s, soil=True, keep=lambda x, y: True):
    y = -ry; j = 0
    while y < ry:
        xs = [q for q in np.arange(-rx, rx, .06) if inside(k, rx, ry, q, y, .84) and keep(q, y)]
        if len(xs) > 4:
            if soil: put(sphere("row", "gSoil", 3), T(X+(xs[0]+xs[-1])/2, Y+y, 0) @ S3((xs[-1]-xs[0])/2+.08, dy*.40, .07))
            for x in np.arange(xs[0], xs[-1]+.01, dx): at_(me if not isinstance(me, list) else R.choice(me), X+x, Y+y+R.uniform(-.03, .03), s*R.uniform(.9, 1.1), R.uniform(0, 360))
        y += dy; j += 1
# ---------------------------------------------------------------- the ten islands: centre in screen pixels, half width, half depth
P_ = {"meadow": (285, 640, 2.15, 1.42), "orchard": (795, 700, 2.2, 1.42), "pond": (800, 1050, 2.15, 1.42), "barnyard": (280, 1000, 2.25, 1.5), "hayloft": (290, 1370, 2.2, 1.42),
      "hilltop": (800, 1400, 2.1, 1.4), "garden": (790, 1745, 2.2, 1.42), "woodland": (275, 1725, 2.15, 1.42), "market": (300, 2070, 2.1, 1.3), "harvest": (795, 2085, 2.2, 1.36)}
TOPS = dict(meadow="gGrass", orchard="gGreen", pond="gGrass", barnyard="gSand", hayloft="gGold", hilltop="gOlive", garden="gGrass", woodland="gGreen", market="gSand", harvest="gGold")
Q = {n: (*pos(v[0], v[1]), v[2], v[3]) for n, v in P_.items()}
for k, (n, (X, Y, rx, ry)) in enumerate(Q.items()): R.seed(k+3); LAYER = f"place{k+1}"; island(X, Y, rx, ry, TOPS[n], k+1)
order = list(P_); R.seed(77); way = []
for i, n in enumerate(order):
    X, Y, rx, ry = Q[n]; way.append((X, Y-.35))
    if i+1 < len(order):
        X2, Y2 = Q[order[i+1]][:2]
        way.append(((X+X2)/2+R.uniform(-.1, .1), (Y+Y2)/2-.35+R.uniform(-.25, .25)) if abs(X2-X) > 2 else ((X+X2)/2+(.55 if X > 0 else -.55), (Y+Y2)/2-.1))
trail(way)
def I(n): global LAYER; k = order.index(n); LAYER = f"place{k+1}"; R.seed(k+40); return (*Q[n], k+1)
X, Y, rx, ry, k = I("meadow"); blooms(X, Y, rx, ry, k, 34, ("white", "pink", "lemon", "blue", "orange"), .125); rim(X, Y, rx, ry, k, 22); at_(BUSHES[("white", "blue")], X-.95, Y+.6, .62); at_(BUSHES[("pink", "pink", "lemon")], X+.75, Y+.55, .55); at_(TREES[0], X-.1, Y+.85, .23)
X, Y, rx, ry, k = I("orchard"); rim(X, Y, rx, ry, k, 20)
for dx, dy in ((-1.25, .55), (-.4, .85), (.5, .85), (1.3, .5), (-.8, -.15), (.1, .1), (.95, -.2)): at_(FRUIT, X+dx, Y+dy, .20, R.uniform(0, 360))
X, Y, rx, ry, k = I("pond"); put(POND, T(X-.05, Y+.12, .055) @ S3(.44, .44, .44)); rim(X, Y, rx, ry, k, 20); at_(PINE, X+1.6, Y+.55, .36); at_(BUSHES[("white", "blue")], X-1.6, Y+.45, .40)
X, Y, rx, ry, k = I("barnyard"); at_(BARN, X-.1, Y+.25, .56); rail([(X-1.85, Y+.2), (X-1.7, Y-.45), (X-1.25, Y-.9)]); rail([(X+1.15, Y-.9), (X+1.7, Y-.45), (X+1.9, Y+.2)]); at_(BALE, X+1.25, Y+.45, .5, 25); rim(X, Y, rx, ry, k, 12, .28); at_(TREES[1], X-1.45, Y+.75, .19)
X, Y, rx, ry, k = I("hayloft"); rim(X, Y, rx, ry, k, 12, .28); rows(X, Y, rx, ry, k, WHEAT, .27, .19, .62, False, lambda x, y: y > .05)
for dx, dy, q, z in ((-1.0, -.15, .72, 30), (-.15, -.3, .80, -20), (.75, -.2, .74, 15)): put(BALE, T(X+dx, Y+dy, .5*q) @ Rot("Z", z) @ S3(q, q, q))
put(BALE, T(X-.55, Y-.15, 1.02) @ Rot("Z", 5) @ S3(.68, .68, .68))
X, Y, rx, ry, k = I("hilltop"); put(sphere("hill", "gOlive", 5, .12, 3), T(X, Y+.35, -.12) @ S3(1.45, .95, .75)); put(MILL, T(X-.05, Y+.35, .52) @ S3(.78, .78, .78)); rim(X, Y, rx, ry, k, 18)
for dx, dy, s in ((-1.35, -.2, .36), (-1.0, -.45, .22), (1.3, .1, .32), (1.0, -.5, .2)): rock(X+dx, Y+dy, (s, s*.8, s*.75), "rock", int(dx*9)+40)
X, Y, rx, ry, k = I("garden")
for j, (c, dy) in enumerate((("pink", .85), ("lemon", .5), ("blue", .15), ("orange", -.2))):
    h = 1.75*math.sqrt(1-(dy/1.45)**2); put(sphere("bed", "gSoil", 3), T(X, Y+dy, 0) @ S3(h, .16, .08))
    for q in np.arange(-h+.12, h-.05, .235): flower(X+q, Y+dy+R.uniform(-.03, .03), .135, c, .22, 25)
rim(X, Y, rx, ry, k, 22)
X, Y, rx, ry, k = I("woodland"); rim(X, Y, rx, ry, k, 20)
for dx, dy, s in ((-1.4, .4, .46), (-.85, .8, .52), (-.2, .95, .56), (.5, .85, .52), (1.15, .6, .48), (-1.0, -.05, .44), (-.35, .3, .50), (.35, .25, .52), (1.45, .0, .42), (.95, -.15, .42)): at_(PINE, X+dx, Y+dy, s, R.uniform(0, 360))
X, Y, rx, ry, k = I("market"); at_(STALL, X-.55, Y+.35, .80, 10); at_(STALL, X+.95, Y+.45, .66, -12); at_(CRATE, X-1.5, Y-.15, .34); at_(CRATE, X+.35, Y-.1, .28, 30); rim(X, Y, rx, ry, k, 12, .28)
X, Y, rx, ry, k = I("harvest"); rows(X, Y+.1, rx, ry, k, PUMP, .42, .40, .78, True, lambda x, y: y > -.45); rim(X, Y, rx, ry, k, 14, .28)
print("LAND built %.1f" % (time.time()-T0), len(bpy.data.objects), flush=True)
# ---------------------------------------------------------------- camera, light
bpy.ops.mesh.primitive_plane_add(size=120); bpy.context.object.is_shadow_catcher = True
cam.data.type = "ORTHO"; cam.data.sensor_fit = "VERTICAL"; cam.data.ortho_scale = 24; cam.location = (0, -cosp*60, sinp*60); cam.rotation_euler = (math.pi/2-PITCH_, 0, 0); cam.data.clip_end = 300
Ld.energy = 2.7; Ld.angle = .22; bg.inputs[1].default_value = .72
sc.render.film_transparent = True; sc.render.image_settings.color_mode = "RGBA"; sc.render.resolution_x, sc.render.resolution_y = 1080, 2400; sc.render.resolution_percentage = PC; sc.cycles.samples = SM
if OUTP.endswith(".png"): sc.render.filepath = OUTP; bpy.ops.render.render(write_still=True)
else:
    import json; sc.render.use_persistent_data = True; sc.render.use_border = sc.render.use_crop_to_border = True; bpy.context.view_layer.update(); lines = []; layers = {}
    for o in bpy.data.objects:
        if o.get("layer"): layers.setdefault(o["layer"], []).append(o); o.hide_render = True
    for name in sorted(layers):
        if not name.startswith(PART[:-1]): continue
        xs, ys = [], []
        for o in layers[name]:
            o.hide_render = False
            for c in o.bound_box: v = o.matrix_world @ Vector(c); xs.append(540+v.x*100); ys.append(1200-(v.y*sinp+v.z*cosp)*100)
        x0, x1, y0, y1 = max(0, int(min(xs)-12)), min(1080, int(max(xs)+80)), max(0, int(min(ys)-12)), min(2400, int(max(ys)+60))
        sc.render.border_min_x, sc.render.border_max_x, sc.render.border_min_y, sc.render.border_max_y = x0/1080, x1/1080, 1-y1/2400, 1-y0/2400
        f = os.path.join(OUTP, name+".png"); sc.render.filepath = f; bpy.ops.render.render(write_still=True)
        for o in layers[name]: o.hide_render = True
        im = bpy.data.images.load(f); w_, h_ = im.size; a = np.empty(w_*h_*4, "f"); im.alpha_mode = "CHANNEL_PACKED"; im.pixels.foreach_get(a); a = a.reshape(h_, w_, 4); ok = a[..., 3] > .03; yy, xx = np.where(ok); a = a[yy.min():yy.max()+1, xx.min():xx.max()+1]
        k_ = PC/100; o = bpy.data.images.new("o", a.shape[1], a.shape[0], alpha=True); o.alpha_mode = "CHANNEL_PACKED"; o.pixels.foreach_set(a.astype("f").ravel()); o.filepath_raw = f; o.file_format = "PNG"; o.save()
        lines.append(f"{name} {x0+xx.min()/k_:.1f} {y0+(h_-1-yy.max())/k_:.1f} {a.shape[1]/k_:.1f} {a.shape[0]/k_:.1f}")
        if name.startswith("place"):  # the middle of its front edge, without the shadow
            hard = a[..., 3] > .94; yh = np.where(hard.sum(1) > hard.shape[1]*.12)[0]; xh = np.where(hard.any(0))[0]; fx, fy = lines[-1].split()[1:3]
            lines[-1] += f" {float(fx)+(xh.min()+xh.max())/2/k_:.1f} {float(fy)+(hard.shape[0]-1-yh.min())/k_:.1f}"
        print("LAYER", lines[-1], "%.1f" % (time.time()-T0), flush=True)
    open(os.path.join(OUTP, f"frames_{PART}.txt"), "w").write("\n".join(lines)+"\n")
print("LAND done %.1f" % (time.time()-T0))
