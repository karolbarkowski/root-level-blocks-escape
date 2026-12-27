# Every prop of the scenery and the menu as a picture with a transparent background and its own soft shadow, seen by the
# game's camera from where the prop stands on screen: farm_props.py -- <out folder> <names or all> [percent] [samples]
# Writes <name>.png and <name>.json: the pivot in the picture, pixels per cell, and where and how big it stands on screen.
import os; HERE = os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE, "farm_common.py"), encoding="utf8").read())
import json, os, zlib
import numpy as np
hexc3 = lambda h: np.array([int(h[i:i+2], 16)/255 for i in (1, 3, 5)])
from bpy_extras.object_utils import world_to_camera_view
only = args[1].split(",") if len(args) > 1 else ["all"]; PCT = int(args[2]) if len(args) > 2 else 100; SMP = int(args[3]) if len(args) > 3 else 128
G.is_shadow_catcher = True; sc.render.film_transparent = True; sc.render.image_settings.color_mode = "RGBA"; sc.cycles.samples = SMP; sc.render.resolution_percentage = PCT
fb = {"__name__": "fb", "__file__": os.path.join(HERE, "farm_blocks.py")}; exec(open(fb["__file__"], encoding="utf8").read(), fb)
KEEP = set(bpy.data.objects); FACE = Rot("X", 20)   # turns a flat prop towards the camera
ATLAS = None
def animal_material():
    global ATLAS
    if ATLAS: return ATLAS
    im = bpy.data.images.new("fa", 2048, 2048); im.pixels.foreach_set(fb["atlas"].ravel()); im.pack(); m = bpy.data.materials.new("animals"); m.use_nodes = True; nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = im; nt.links.new(t.outputs[0], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = .45; ATLAS = m; fb["MAT"] = m; return m
def head(kind, M4, body, k=1.0):
    """An animal's head from the blocks, on a round body, facing the camera."""
    animal_material(); p = fb["Parts"](); p.dome(T(0, .02, -.52), (.62, .60, .56), (lambda co, q=fb["swatch"](body): q), 32, 16, cut=-2)
    fb["ANIMALS"][kind][1](p, 0, .02, .0, set()); 
    for v in p.bm.verts:  # wraps the flat face around the head
        d = math.hypot(v.co.x, v.co.y-.02)
        if v.co.z > -.13: v.co.z -= .56*(1 - math.sqrt(max(0, 1 - min(d/.72, .98)**2)))
    o = fb["finish"](p, "head", COL); o.matrix_world = M4 @ S3(k, k, k); return o
def torus(R_, r, M4, m):
    bpy.ops.mesh.primitive_torus_add(major_radius=R_, minor_radius=r, major_segments=48, minor_segments=12); o = bpy.context.object; o.matrix_world = M4; o.data.materials.append(M[m]); [setattr(f, "use_smooth", True) for f in o.data.polygons]
def poly(name, m, pts, h, bevel=.05):
    bm = bmesh.new(); f = bm.faces.new([bm.verts.new((x, y, 0)) for x, y in pts]); r = bmesh.ops.extrude_face_region(bm, geom=[f]); bmesh.ops.translate(bm, vec=(0, 0, h), verts=[v for v in r["geom"] if isinstance(v, bmesh.types.BMVert)]); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return mesh(name, bm, m, False, 0, bevel)
def text(s, size, M4, m, extr, bev, off=0, sp=1.04):
    c = bpy.data.curves.new("t", "FONT"); c.body = s; c.font = bpy.data.fonts.load(FONT, check_existing=True); c.size = size; c.extrude = extr; c.bevel_depth = bev; c.bevel_resolution = 5; c.offset = off; c.align_x = "CENTER"; c.align_y = "CENTER"; c.space_character = sp; c.materials.append(M[m]); o = bpy.data.objects.new("t", c); o.matrix_world = M4; COL.objects.link(o); return o
def solid(ch, size, M4, m, extr, edge=0):
    """A letter as one softly rounded lump, widened by edge. (Bevelling this font's sharp corners directly makes spikes.)"""
    c = bpy.data.curves.new("t", "FONT"); c.body = ch; c.font = bpy.data.fonts.load(FONT, check_existing=True); c.size = size; c.extrude = extr; c.align_x = "CENTER"; c.align_y = "CENTER"
    t = bpy.data.objects.new("t", c); COL.objects.link(t); bpy.context.view_layer.update(); flat = bpy.data.meshes.new_from_object(t.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(t)
    bm = bmesh.new()
    for i in range(16 if edge else 1):
        n = len(bm.verts); bm.from_mesh(flat); bm.verts.ensure_lookup_table(); a = math.radians(22.5*i); bmesh.ops.translate(bm, vec=(edge*math.cos(a), edge*math.sin(a), .004*(i % 3)), verts=bm.verts[n:])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); o = put(mesh("letter", bm, m), M4)
    r = o.modifiers.new("r", "REMESH"); r.mode = "VOXEL"; r.voxel_size = .016; r.use_smooth_shade = True; q = o.modifiers.new("q", "SMOOTH"); q.factor = .5; q.iterations = 9 if edge else 14
def letter(ch, size, M4, m, edge, extr, lift):
    solid(ch, size, M4, "goldE", extr, edge); solid(ch, size, M4 @ T(0, .015, lift), m, extr+.03, edge*.25)
def faceflower(X, s, c, leaves=4):
    for i in range(leaves): k = s*R.uniform(1.3, 1.9); put(R.choice((LA, LB)), X @ T(0, 0, -.06) @ Rot("Z", R.uniform(0, 360)) @ Rot("X", R.uniform(4, 22)) @ S3(k, k, k))
    a = R.uniform(0, 72)
    for i in range(5): put(PET[c], X @ T(0, 0, .06) @ Rot("Z", a+72*i) @ T(0, .60*s, 0) @ S3(.46*s, .50*s, .5*s))
    put(CEN, X @ T(0, 0, .06+.08*s) @ S3(.30*s, .30*s, .22*s))
M["gold"] = mat("gold", "#FFD23C", .30, 0, ("#F58F14", -.50, .30), .35); M["goldE"] = mat("goldE", "#9A4A12", .6); M["cream"] = mat("cream", "#FFF7E6", .35, 0, None, .3)
M["dark"] = mat("dark", "#3A1A14", .8); M["hay"] = mat("hay", "#F2C75C", .7, .1); M["green"] = wood_mat("green", "#77B545", "#5A9438", "#8FCB57"); M["planks"] = wood_mat("planks", "#B96F40", "#8A4F2B", "#C98351"); M["reed"] = mat("reed", "#6FB33F", .5, .12); M["cattail"] = mat("cattail", "#8A5330", .7)
M["leafy"] = mat("leafy", "#7CC34A", .45, .10)
LY = leaf_mesh("ly", "leafy", 1, .36); HY = [blade_mesh(f"hy{i}", "hay", R.uniform(.40, .52), .036, R.uniform(.05, .2)) for i in range(4)]

# ---------------------------------------------------------------- the props: each builds at ground point x, y
def tree_at(s, seed): return lambda x, y: tree(x, y, s, seed=seed)
def rocks(x, y): rock(x, y, (.62, .5, .42), "rock", 3); rock(x+.82, y-.25, (.27, .23, .19), "rockD", 9)
def crate(x, y):
    B0 = T(x, y, 0) @ Rot("Z", 24); put(box("crate", "woodD", 1.25, 1.05, .95, .05), B0 @ T(0, 0, .48))
    for k in range(4): put(box("slat", "wood", 1.30, .235, .10, .03), B0 @ T(0, -.405+k*.27, .99))
    for sx in (-1, 1): put(box("batten", "wood", .15, 1.12, .12, .03), B0 @ T(sx*.52, 0, 1.07))
    for z in (.2, .5, .8): put(box("slatf", "wood", 1.30, .08, .24, .03), B0 @ T(0, -.54, z))
def bucket(x, y):
    for i in range(14): a = i/14*360; put(box("stave", "planks", .175, .07, .62, .02), T(x, y, .31) @ Rot("Z", a) @ T(0, .345, 0) @ Rot("X", -7))
    put(cyl("bb", "woodD", .30, .33, .4, 28, 0), T(x, y, .24)); put(cyl("bw", "water", .335, .335, .02, 32, 0), T(x, y, .50))
    torus(.335, .028, T(x, y, .14), "metal"); torus(.385, .028, T(x, y, .47), "metal")
def water_mat():
    if "pondw" in M: return
    m = mat("pondw", "#3FA9D0", .06, 0, None, .8); nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); tc = nt.nodes.new("ShaderNodeTexCoord"); ln = nt.nodes.new("ShaderNodeVectorMath"); ln.operation = "LENGTH"
    mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (.36, .42, 1); nt.links.new(tc.outputs["Object"], mp.inputs[0]); nt.links.new(mp.outputs[0], ln.inputs[0])
    n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 1.3; n.inputs["Distortion"].default_value = 1.0; nt.links.new(tc.outputs["Object"], n.inputs[0])
    ad = nt.nodes.new("ShaderNodeMath"); ad.operation = "MULTIPLY_ADD"; ad.inputs[1].default_value = .5; nt.links.new(n.outputs[0], ad.inputs[0]); nt.links.new(ln.outputs["Value"], ad.inputs[2])
    cr = nt.nodes.new("ShaderNodeValToRGB"); e = cr.color_ramp.elements; e[0].position, e[0].color = .40, lin("#1F7FB4"); e[1].position, e[1].color = 1.25/1.3, lin("#7FD6DC"); k = e.new(.72); k.color = lin("#3BA5CE"); nt.links.new(ad.outputs[0], cr.inputs[0])
    wv = nt.nodes.new("ShaderNodeTexNoise"); wv.inputs["Scale"].default_value = 2.2; wv.inputs["Distortion"].default_value = 2.4; wv.inputs["Detail"].default_value = 1; nt.links.new(tc.outputs["Object"], wv.inputs[0])
    c2 = nt.nodes.new("ShaderNodeValToRGB"); q = c2.color_ramp.elements; q[0].position, q[0].color = .485, (0, 0, 0, 1); q[1].position, q[1].color = .515, (0, 0, 0, 1); w_ = q.new(.5); w_.color = (.55, .55, .55, 1); nt.links.new(wv.outputs[0], c2.inputs[0])
    mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.inputs[7].default_value = lin("#D9F6F4"); nt.links.new(c2.outputs[0], mx.inputs[0]); nt.links.new(cr.outputs[0], mx.inputs[6]); nt.links.new(mx.outputs[2], b.inputs["Base Color"]); M["pondw"] = m
def pond(x, y):
    water_mat(); wob = lambda a, q=2: 1+.22*mnoise.noise(Vector((math.cos(a)*1.3, math.sin(a)*1.3, q)))
    def disc(m, r, z):
        bm = bmesh.new(); bm.faces.new([bm.verts.new((r*wob(a)*math.cos(a), .86*r*wob(a)*math.sin(a), z)) for a in [i/90*2*math.pi for i in range(90)]]); return mesh("disc", bm, m)
    put(disc("trunk", 2.92, .012), T(x, y, 0)); put(disc("pondw", 2.72, .03), T(x, y, 0))
    for i in range(34):
        a = i/34*2*math.pi; q = R.uniform(.20, .36); rr = 2.86*wob(a); rock(x+rr*math.cos(a), y+.86*rr*math.sin(a), (q*1.25, q, q*.7), R.choice(("rock", "rockD")), 20+i, math.degrees(a))
    for i in range(16): a = R.uniform(0, 6.28); rr = R.uniform(3.05, 3.3)*wob(a); tuft(x+rr*math.cos(a), y+.86*rr*math.sin(a), R.uniform(.6, .9))
    for dx, dy, r, rz in ((.7, .75, .55, 200), (1.5, .0, .46, 40), (.45, -.35, .42, 300), (1.35, -.95, .36, 120), (-.5, .9, .4, 80)):
        bm = bmesh.new(); c = bm.verts.new((0, 0, 0)); vs = [bm.verts.new((r*math.cos(a), r*math.sin(a), .025)) for a in [math.radians(16 + k*328/28) for k in range(29)]]
        for p, q in zip(vs, vs[1:]): bm.faces.new((c, p, q))
        o = put(mesh("pad", bm, "pad"), T(x+dx, y+dy, .06) @ Rot("Z", rz)); so = o.modifiers.new("s", "SOLIDIFY"); so.thickness = .03
    for s, z in ((.34, .15), (.25, .24), (.15, .32)): flower(x+.76, y+.74, s, "white", z, 8, False)
    for dx, dy in ((1.75, 1.2), (1.95, 1.0), (1.6, 1.42)):
        for k in range(4): put(BL[k], T(x+dx, y+dy, 0) @ Rot("Z", R.uniform(0, 360)) @ Rot("X", -9) @ S3(1.5, 1.5, 2.6))
        put(cyl("stem", "reed", .022, .018, 1.3, 8, 0), T(x+dx, y+dy, .65) @ Rot("X", -4)); put(sphere("ct", "cattail", 3), T(x+dx, y+dy+.05, 1.3) @ S3(.07, .07, .22))
def bush_of(s, cols, nf, seed): return lambda x, y: bush(x, y, s, cols, nf, seed)
def flat_rock(x, y): rock(x, y, (.50, .42, .30), "rock", 77)
def barn(x, y, opened=0.0):
    """The front wall faces the viewer, down and to the left; the roof runs away from it. The game looks down so steeply that
    an upright wall would be a thin strip, so the barn leans back up the screen (LEAN per unit of height)."""
    LEAN = .62; YAW = -22; W2, EAVE, KNEE, TOP, DEPTH = 1.62, 1.55, 2.42, 2.86, 2.0; KX = 1.02  # half width, roof profile, length
    old = set(bpy.data.objects); I = Matrix.Identity(4); UP = Rot("X", 90)  # UP stands a flat shape on the wall: its z points at the viewer
    prof = [(-W2, 0), (W2, 0), (W2, EAVE), (KX, KNEE), (0, TOP), (-KX, KNEE), (-W2, EAVE)]
    put(poly("wall", "red", prof, DEPTH, .02), T(0, DEPTH, 0) @ UP)
    def edge(q):  # height of the wall at q
        q = abs(q); return TOP+(KNEE-TOP)*q/KX if q < KX else KNEE+(EAVE-KNEE)*(q-KX)/(W2-KX)
    n = 9; w = 2*W2/n
    for i in range(n):
        a = -W2+i*w+.012; b_ = a+w-.024; mid = [(0, TOP)] if a < 0 < b_ else []
        put(poly("bplank", "red", [(a, .02), (b_, .02), (b_, edge(b_)-.02)] + mid + [(a, edge(a)-.02)], .07, .018), UP)
    def bar(m, xa, za, xb, zb, w_, d, front):  # a board on the wall from one point to another
        put(box("bar", m, math.hypot(xb-xa, zb-za)+w_*.55, w_, d, .03), UP @ T((xa+xb)/2, (za+zb)/2, front+R.uniform(0, .025)) @ Rot("Z", math.degrees(math.atan2(zb-za, xb-xa))))
    for sx in (-1, 1): bar("trim", sx*(W2-.06), .06, sx*(W2-.06), EAVE-.05, .20, .14, .10)
    # roof: rows of dark tiles on four slopes, a white board along the front edge
    slopes = [((-W2-.20, EAVE-.26), (-KX, KNEE+.04)), ((-KX, KNEE+.04), (0, TOP+.08)), ((0, TOP+.08), (KX, KNEE+.04)), ((KX, KNEE+.04), (W2+.20, EAVE-.26))]
    for (xa, za), (xb, zb) in slopes:
        L = math.hypot(xb-xa, zb-za); ang = -math.degrees(math.atan2(zb-za, xb-xa)); S_ = T((xa+xb)/2, 0, (za+zb)/2) @ Rot("Y", ang)
        put(box("under", "roof", L, DEPTH+.30, .10, .01), S_ @ T(0, DEPTH/2-.05, .02)); rows = max(2, round(L/.42)); cols = 5
        for r_ in range(rows):
            for c in range(cols): put(box("tile", "roof", L/rows+.05, (DEPTH+.30)/cols-.015, .09, .03), S_ @ T(-L/2+(r_+.5)*L/rows, -.20+(c+.5)*(DEPTH+.30)/cols, .09+R.uniform(0, .02)) @ Rot("Y", 5 if xa < 0 else -5))
        bar("trim", xa, za+.07, xb, zb+.07, .20, .16, .27)
    put(box("ridge", "roof", .22, DEPTH+.30, .14, .05), T(0, DEPTH/2-.05, TOP+.20))
    def frame(cx, cz, w_, h, t):
        for (xa, za), (xb, zb) in (((-1, 1), (1, 1)), ((-1, -1), (1, -1)), ((-1, -1), (-1, 1)), ((1, -1), (1, 1))): bar("trim", cx+xa*w_/2, cz+za*h/2, cx+xb*w_/2, cz+zb*h/2, t, .12, .13)
    put(box("hole", "dark", .56, .52, .03, 0), UP @ T(0, 2.13, .085)); frame(0, 2.13, .62, .58, .11)  # hayloft window
    for q in (-1, 1): bar("trim", -.24, 2.13-q*.22, .24, 2.13+q*.22, .08, .08, .12)
    DW, DH = 1.62, 1.36; put(box("hole", "dark", DW, DH, .03, 0), UP @ T(0, DH/2+.02, .085))
    for (xa, za), (xb, zb) in (((-DW/2, 0), (-DW/2, DH)), ((DW/2, 0), (DW/2, DH)), ((-DW/2, DH), (DW/2, DH))): bar("trim", xa, za+.03, xb, zb+.03, .085, .11, .13)
    if opened:
        for i in range(90): put(HY[i % 4], T(R.uniform(-.62, .62), -.12-R.uniform(0, .16), R.uniform(.0, .55)) @ Rot("Y", R.uniform(-75, 75)) @ Rot("X", R.uniform(-5, 25)))
    for sx in (-1, 1):  # two leaves on hinges at the frame's sides, opening towards the viewer
        H_ = T(sx*DW/2, -.13, .04) @ Rot("Z", sx*opened) @ UP; lw, lh = DW/2-.02, DH-.06; c = -sx*lw/2
        put(box("leaf", "red", lw, lh, .06, .02), H_ @ T(c, lh/2, 0))
        for cx, cy, w_, h in ((c, .045, lw, .08), (c, lh-.045, lw, .08), (c, lh/2, lw, .07), (-sx*.04, lh/2, .08, lh), (-sx*(lw-.04), lh/2, .08, lh)): put(box("lt", "trim", w_, h, .11, .02), H_ @ T(cx, cy, .02+R.uniform(0, .02)))
        for cy in (lh*.28, lh*.72):
            for q in (-1, 1): put(box("lx", "trim", math.hypot(lw-.13, lh/2-.13), .055, .08, .012), H_ @ T(c, cy, .015) @ Rot("Z", q*math.degrees(math.atan2(lh/2-.13, lw-.13))))
    put(box("extent", "trim", 2*W2+.6, DEPTH+1.1, TOP+.3, 0), T(0, DEPTH/2-.45, TOP/2+.1)); bpy.context.view_layer.update()  # the same picture size, open or shut
    LEANED = T(x, y, 0) @ Matrix(((1, 0, 0, 0), (0, 1, LEAN, 0), (0, 0, 1, 0), (0, 0, 0, 1))) @ Rot("Z", YAW)
    for o in set(bpy.data.objects) - old:  # objects can't hold a slant, their meshes can
        o.data = o.data.copy(); o.data.transform(LEANED @ o.matrix_world); o.matrix_world = I
        if o.name.startswith("extent"): o.hide_render = True
def fence(x, y):
    n = 6; W_ = 6.6; xs = [x - W_/2 + W_*i/(n-1) for i in range(1, n)]  # the first place would stand in the pond
    for q in xs: put(box("post", "wood", .30, .30, 1.10, .07), T(q, y, .5) @ Rot("Z", R.uniform(-5, 5)))
    for a, b_ in zip(xs, xs[1:]):
        for z in (.36, .76): put(box("rail", "wood", b_-a+.1, .10, .19, .04), T((a+b_)/2, y, z) @ Rot("Y", R.uniform(-1.5, 1.5)))
    for q in xs: tuft(q+R.uniform(-.5, .5), y-.22, .55, 5)
def butterfly(x, y):
    B0 = T(x, y, .14)
    for sx in (-1, 1):
        put(sphere("wA", "black", 3), B0 @ Rot("Y", -sx*14) @ T(sx*.21, .08, 0) @ Rot("Z", -sx*38) @ S3(.215, .155, .012)); put(sphere("wB", "wing", 3), B0 @ Rot("Y", -sx*14) @ T(sx*.20, .08, .014) @ Rot("Z", -sx*38) @ S3(.165, .112, .012)); put(sphere("wC", "black", 3), B0 @ Rot("Y", -sx*14) @ T(sx*.135, -.125, .0) @ S3(.125, .115, .012)); put(sphere("wD", "wing", 3), B0 @ Rot("Y", -sx*14) @ T(sx*.13, -.12, .012) @ S3(.09, .08, .012))
        put(sphere("dot", "cream", 2), B0 @ Rot("Y", -sx*14) @ T(sx*.33, .20, .012) @ S3(.024, .024, .012))
    put(sphere("bb", "black", 3), B0 @ T(0, 0, .02) @ S3(.036, .18, .036))
def sign(x, y):
    SG = T(x, y, 0)
    for sx in (-1, 1): put(box("sp", "woodD", .34, .30, .60, .06), SG @ T(sx*1.75, -.98, .30))
    Fm = SG @ T(0, 0, 1.0) @ FACE
    for k in range(3): put(box("board", "planks", 4.7, .62, .30, .07), Fm @ T(0, -.6+k*.6, 0))
    for sy in (-1, 1): put(box("bt", "woodD", 4.95, .20, .46, .08), Fm @ T(0, sy*1.0, 0))
    for sx in (-1, 1): put(box("bs", "woodD", .20, 2.0, .42, .07), Fm @ T(sx*2.36, 0, 0)); put(sphere("nail", "metal", 3), Fm @ T(sx*2.02, 0, .15) @ S3(.10, .10, .06))
    for sx in (-1, 1): faceflower(Fm @ T(sx*2.28, -.86, .22), .30, "white"); faceflower(Fm @ T(sx*2.5, -.45, .22), .19, "pink", 2)
def plank(w_, h): 
    def fn(x, y):
        Fm = T(x, y, .30) @ FACE; put(box("plank", "planks", w_, h, .36, .13), Fm)
        for q in (-.26, .21): put(box("groove", "woodD", w_*.86, .022, .02, .008), Fm @ T(R.uniform(-.1, .1), q*h, .178))
        for sx in (-1, 1): put(sphere("nail", "metal", 3), Fm @ T(sx*(w_/2-.30), 0, .17) @ S3(.095, .095, .055))
    return fn
def button(m, icon=0):
    def fn(x, y):
        Fm = T(x, y, .26) @ FACE; put(box("btn", "woodD", 1.34, 1.34, .30, .16), Fm); put(box("top", m, 1.14, 1.14, .30, .13), Fm @ T(0, 0, .06))
        if icon in (-1, 1): s_ = icon; put(poly("arrow", "cream", [(s_*a, b_) for a, b_ in ((.36, 0), (.02, .32), (.02, .13), (-.34, .13), (-.34, -.13), (.02, -.13), (.02, -.32))][::s_], .10, .035), Fm @ T(0, 0, .20))
        if icon == 2: put(poly("check", "cream", [(-.20, .02), (-.12, .10), (-.05, .02), (.15, .22), (.23, .14), (-.05, -.15)], .08, .025), Fm @ T(.33, .36, .20) @ S3(.95, .95, 1))
    return fn
def title(x, y):
    Fm = T(x, y, 1.0) @ FACE; wall = [(-2.95, -2.0), (2.95, -2.0), (3.05, .55), (1.62, 1.35), (.95, 2.35), (0, 2.85), (-.95, 2.35), (-1.62, 1.35), (-3.05, .55)]
    put(poly("back", "red", wall, .25, .06), Fm @ T(0, 0, -.25))
    for k in range(10):  # planks, cut to the barn's outline
        y0 = -1.96+k*.475; y1 = y0+.45
        def half(yy):
            e = [(2.95, -2.0), (3.05, .55), (1.62, 1.35), (.95, 2.35), (0, 2.85)]
            for (xa, ya), (xb, yb) in zip(e, e[1:]):
                if ya <= yy <= yb: return xa+(xb-xa)*(yy-ya)/(yb-ya)
            return 0
        y1 = min(y1, 2.8); a, b_ = half(y0)-.05, half(y1)-.05
        if a > .1: put(poly("bp", "red", [(-a, y0), (a, y0), (max(b_, .02), y1), (-max(b_, .02), y1)], .12, .035), Fm)
    e = [(-3.22, .42), (-1.68, 1.42), (-1.02, 2.42), (0, 2.98), (1.02, 2.42), (1.68, 1.42), (3.22, .42)]
    for (xa, ya), (xb, yb) in zip(e, e[1:]): put(box("roof", "trim", math.hypot(xb-xa, yb-ya)+.16, .30, .52, .07), Fm @ T((xa+xb)/2, (ya+yb)/2, .08) @ Rot("Z", math.degrees(math.atan2(yb-ya, xb-xa))))
    put(box("base", "planks", 6.1, .42, .46, .09), Fm @ T(0, -2.02, .08))
    H_ = Fm @ T(0, 1.83, .16); put(box("hb", "dark", .70, .70, .04, 0), H_)
    for a, w_, h in (((0, .37), .92, .14), ((0, -.37), .92, .14), ((-.39, 0), .14, .8), ((.39, 0), .14, .8)): put(box("hf", "trim", w_, h, .14, .03), H_ @ T(a[0], a[1], .05))
    for q in (45, -45): put(box("hx", "trim", .98, .11, .10, .02), H_ @ T(0, 0, .04) @ Rot("Z", q))
    xs = [-2.17, -1.60, -1.06, -.42, .06, .67, 1.23, 1.82]  # OUT OF THE along an arch
    xs = [-2.12, -1.50, -.96, -.22, .28, 1.02, 1.56, 2.12]
    for ch, q in zip("OUTOFTHE", xs):
        L_ = Fm @ T(q*.95, .75 - .07*q*q, .20) @ Rot("Z", -8*q)
        letter(ch, .88, L_, "cream", .07, .09, .10)
    for ch, q, a in zip("BARN", (-1.98, -.66, .70, 2.02), (3, 1, -1, -3)):
        L_ = Fm @ T(q, -.72 - .03*q*q, .22) @ Rot("Z", a); letter(ch, 2.0, L_, "gold", .10, .13, .16)
    for sx in (-1, 1):
        faceflower(Fm @ T(sx*2.92, -.42, .30), .40, "white", 5); faceflower(Fm @ T(sx*1.35, -2.0, .36), .20, "pink", 2)
        for i in range(9): k = R.uniform(.55, .85); put(LY, Fm @ T(sx*(2.95+R.uniform(-.12, .16)), -1.75+i*.24, .12+R.uniform(0, .1)) @ Rot("Z", -sx*R.uniform(25, 120)) @ Rot("X", R.uniform(6, 25)) @ S3(k, k, k))
        for i in range(8): put(HY[i % 4], Fm @ T(sx*2.2, -1.98, .36) @ Rot("Z", 180+R.uniform(-95, 95)) @ Rot("X", -78) @ S3(1.7, 1.5, 1.35))  # straw
    head("Cow", Fm @ T(-2.05, 1.62, .42) @ Rot("Z", 9), "#FBF6EC", 1.42); head("Pig", Fm @ T(1.98, 1.58, .40) @ Rot("Z", -9), "#FF9DB4", 1.24); head("Chicken", Fm @ T(3.0, 1.02, .38) @ Rot("Z", -14), "#FFD043", .92)
    for q, w_, c in ((-2.75, .80, "black"), (-1.42, 1.62, "black"), (1.35, 1.58, "pinkh"), (2.45, .98, "pinkh")): put(sphere("hoof", c, 3), Fm @ T(q, w_, .52) @ S3(.23, .19, .16))
M["pinkh"] = mat("pinkh", "#F4849E", .45)
PROPS = {  # name: (u, v on screen, builder)
    "TreeLeft": (.015, .862, tree_at(1.02, 1)), "TreeRight": (.985, .888, tree_at(1.0, 2)), "TreeTop": (.20, .985, tree_at(.85, 3)),
    "Rocks": (.10, .800, rocks), "BushLeft": (.065, .742, bush_of(.95, ("pink", "pink", "orange"), 7, 3)), "Crate": (.945, .812, crate), "Bucket": (.90, .752, bucket),
    "Pond": (.03, .075, pond), "RockFlat": (.33, .118, flat_rock), "Butterfly": (.335, .128, butterfly), "BushPink": (.42, .062, bush_of(.95, ("pink", "pink", "lemon"), 7, 5)),
    "BushWhite": (.215, .165, bush_of(.80, ("white", "blue"), 5, 8)), "BushMixed": (.655, .085, bush_of(.85, ("white", "pink", "orange"), 6, 12)), "Barn": (.90, .045, barn),
    "BarnHalf": (.90, .045, lambda x, y: barn(x, y, 45.0)), "BarnOpen": (.90, .045, lambda x, y: barn(x, y, 105.0)), "Fence": (.535, .034, fence),
    "Sign": (.5, .855, sign), "Plank": (.5, .5, plank(4.9, 1.16)), "PlankSmall": (.5, .3, plank(2.7, .80)), "Tile": (.5, .5, button("planks")), "TileDone": (.5, .5, button("green", 2)),
    "ArrowLeft": (.5, .75, button("planks", -1)), "ArrowRight": (.5, .3, button("planks", 1)), "Title": (.5, .80, title)}
os.makedirs(OUT, exist_ok=True)
for name, (u, v, fn) in PROPS.items():
    if only != ["all"] and name not in only: continue
    R.seed(zlib.crc32(b"Barn" if name.startswith("Barn") else name.encode())); x, y = at(u, v); fn(x, y); bpy.context.view_layer.update()
    new = [o for o in bpy.data.objects if o not in KEEP]; lo = Vector((9, 9)); hi = Vector((-9, -9)); dg = None
    for o in new:
        for c in o.bound_box:
            w3 = o.matrix_world @ Vector(c)
            for g in (w3, Vector((w3.x + .55*max(w3.z, 0) + .1, w3.y - .52*max(w3.z, 0) - .1, 0))):  # the shadow falls down and to the right
                q = world_to_camera_view(sc, cam, g); lo.x, lo.y = min(lo.x, q.x), min(lo.y, q.y); hi.x, hi.y = max(hi.x, q.x), max(hi.y, q.y)
    # A prop may reach past the screen (the pond, the trees): shift the lens so all of it is in the picture.
    pad = Vector((22/W, 22/H)); lo -= pad; hi += pad; w_, h_ = math.ceil((hi.x-lo.x)*W/4)*4, math.ceil((hi.y-lo.y)*H/4)*4; cx, cy = (lo.x+hi.x)/2, (lo.y+hi.y)/2
    fv = cam.data.angle_y; f = .5/math.tan(fv/2)*H  # focal length in pixels
    sc.render.resolution_x, sc.render.resolution_y = w_, h_; cam.data.sensor_fit = "VERTICAL"; cam.data.angle_y = 2*math.atan(.5*h_/f); cam.data.shift_x, cam.data.shift_y = (cx-.5)*W/h_, (cy-.5)*H/h_
    piv = world_to_camera_view(sc, cam, Vector((x, y, 0))); depth = piv.z
    def shot(tag, hide):
        G.hide_render = hide; f_ = os.path.join(OUT, f"_{name}_{tag}.png"); sc.render.filepath = f_; bpy.ops.render.render(write_still=True); im = bpy.data.images.load(f_); im.alpha_mode = "CHANNEL_PACKED"; im.colorspace_settings.name = "Non-Color"
        a = np.empty(im.size[0]*im.size[1]*4, "f"); im.pixels.foreach_get(a); a = a.reshape(im.size[1], im.size[0], 4); bpy.data.images.remove(im); os.remove(f_); return a
    both, solo = shot("both", False), shot("solo", True); ao, ab = solo[..., 3], both[..., 3]
    sh = np.clip((ab - ao)/np.maximum(1 - ao, 1e-3), 0, 1)*(ao < .995); sh = np.clip((sh - .10)/.90, 0, 1); sh = .56*sh/(.35 + .65*sh + 1e-6)*np.clip(sh*4, 0, 1)*1.0
    sh = np.minimum(sh, .52); hh, ww = sh.shape; e = max(4, int(18*PCT/100)); ramp = lambda n: np.clip(np.minimum(np.arange(n), np.arange(n)[::-1])/e, 0, 1)
    sh = sh*ramp(hh)[:, None]*ramp(ww)[None]; al = ao + sh*(1 - ao); tint = hexc3("#14401F"); inside = both[..., :3]*(ao > .995)[..., None] + solo[..., :3]*(ao <= .995)[..., None]
    rgb = (inside*ao[..., None] + tint*(sh*(1 - ao))[..., None])/np.maximum(al, 1e-4)[..., None]; rgb = np.where(al[..., None] < 1e-3, tint, rgb)
    im = bpy.data.images.new("out", ww, hh, alpha=True); im.alpha_mode = "CHANNEL_PACKED"; im.colorspace_settings.name = "Non-Color"; im.pixels.foreach_set(np.dstack([rgb, al]).astype("f").ravel()); im.filepath_raw = os.path.join(OUT, name+".png"); im.file_format = "PNG"; im.save(); bpy.data.images.remove(im)
    json.dump(dict(name=name, w=w_, h=h_, pivotX=piv.x*w_, pivotY=piv.y*h_, pixelsPerCell=f/depth, u=u, v=v, size=20/(H/(f/depth))), open(os.path.join(OUT, name+".json"), "w"))
    cam.data.angle_y = fv; cam.data.shift_x = cam.data.shift_y = 0; sc.render.resolution_x, sc.render.resolution_y = W, H
    for o in new: bpy.data.objects.remove(o)
    print("PROP", name, w_, h_)
