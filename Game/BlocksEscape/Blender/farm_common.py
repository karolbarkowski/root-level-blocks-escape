# Shared by farm_backdrop.py and farm_props.py: materials, leaves, flowers, trees, the ground and the game's camera.
# The meadow behind the board as a rendered picture: ray-traced once here, one flat image in the game.
# Same camera angle as BoardCamera (70 degrees down, 30 degree field of view). x right, y up the screen, z up.
import bpy, bmesh, math, random, sys, numpy as np
from mathutils import Vector, Matrix, noise as mnoise
args = sys.argv[sys.argv.index("--")+1:]; OUT = args[0]
FONT = os.path.abspath(os.path.join(HERE, "..", "Assets", "Fonts", "Fredoka-SemiBold.ttf"))
for o in list(bpy.data.objects): bpy.data.objects.remove(o)
sc = bpy.context.scene; COL = sc.collection; R = random.Random(4)
def lin(h):
    h = h.lstrip("#"); c = [int(h[i:i+2], 16)/255 for i in (0, 2, 4)]; return tuple((x/12.92 if x <= .04045 else ((x+.055)/1.055)**2.4) for x in c) + (1,)
def T(x, y, z): return Matrix.Translation((x, y, z))
def Rot(ax, d): return Matrix.Rotation(math.radians(d), 4, ax)
def S3(x, y, z): return Matrix.Diagonal((x, y, z, 1))
# ---------------------------------------------------------------- materials
def mat(name, base, rough=.55, var=0, grad=None, coat=0, sss=0):
    """var: brightness spread between objects. grad: (low colour, z0, z1) blends from low to base by object z."""
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = rough
    if coat: b.inputs["Coat Weight"].default_value = coat; b.inputs["Coat Roughness"].default_value = .15
    if sss: b.inputs["Subsurface Weight"].default_value = sss; b.inputs["Subsurface Scale"].default_value = .15
    if not var and not grad: b.inputs["Base Color"].default_value = lin(base); return m
    rgb = nt.nodes.new("ShaderNodeRGB"); rgb.outputs[0].default_value = lin(base); out = rgb.outputs[0]
    if grad:
        tc = nt.nodes.new("ShaderNodeTexCoord"); sx = nt.nodes.new("ShaderNodeSeparateXYZ"); mr = nt.nodes.new("ShaderNodeMapRange"); mr.inputs[1].default_value, mr.inputs[2].default_value = grad[1], grad[2]
        mx = nt.nodes.new("ShaderNodeMix"); mx.data_type = "RGBA"; mx.inputs[6].default_value = lin(grad[0]); nt.links.new(tc.outputs["Object"], sx.inputs[0]); nt.links.new(sx.outputs[2], mr.inputs[0]); nt.links.new(mr.outputs[0], mx.inputs[0]); nt.links.new(out, mx.inputs[7]); out = mx.outputs[2]
    if var:
        oi = nt.nodes.new("ShaderNodeObjectInfo"); hs = nt.nodes.new("ShaderNodeHueSaturation"); a = nt.nodes.new("ShaderNodeMapRange"); a.inputs[3].default_value, a.inputs[4].default_value = 1-var, 1+var
        h = nt.nodes.new("ShaderNodeMapRange"); h.inputs[3].default_value, h.inputs[4].default_value = .5-var*.07, .5+var*.07
        nt.links.new(oi.outputs["Random"], a.inputs[0]); nt.links.new(oi.outputs["Random"], h.inputs[0]); nt.links.new(a.outputs[0], hs.inputs["Value"]); nt.links.new(h.outputs[0], hs.inputs["Hue"]); nt.links.new(out, hs.inputs["Color"]); out = hs.outputs[0]
    nt.links.new(out, b.inputs["Base Color"]); return m
def wood_mat(name, base, dark, light):
    m = mat(name, base, .5); nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); tc = nt.nodes.new("ShaderNodeTexCoord"); mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (.45, 5, 5)
    n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 1.6; n.inputs["Detail"].default_value = 3; n.inputs["Distortion"].default_value = .8; cr = nt.nodes.new("ShaderNodeValToRGB"); e = cr.color_ramp.elements
    e[0].position, e[0].color = .33, lin(dark); e[1].position, e[1].color = .72, lin(light); k = cr.color_ramp.elements.new(.42); k.color = lin(base); nt.links.new(tc.outputs["Object"], mp.inputs[0]); nt.links.new(mp.outputs[0], n.inputs[0]); nt.links.new(n.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], b.inputs["Base Color"])
    bp = nt.nodes.new("ShaderNodeBump"); bp.inputs["Strength"].default_value = .25; bp.inputs["Distance"].default_value = .05; nt.links.new(n.outputs[0], bp.inputs["Height"]); nt.links.new(bp.outputs[0], b.inputs["Normal"]); return m
M = dict(blade=mat("blade", "#BFE35F", .5, .10, ("#5FA53C", 0, .30)), blade2=mat("blade2", "#9FD353", .5, .10, ("#4E9739", 0, .30)),
    leafA=mat("leafA", "#58A83E", .5, .14), leafB=mat("leafB", "#459739", .5, .14), tree=mat("tree", "#4A9A3A", .55, .13), treeD=mat("treeD", "#2F7D33", .7), bushD=mat("bushD", "#2F7A30", .7),
    white=mat("white", "#FFFFFF", .45, 0, None, 0, .2), yellow=mat("yellow", "#FFD23C", .45), pink=mat("pink", "#FF9CC0", .45, .06), blue=mat("blue", "#A9BEFF", .45, .05), orange=mat("orange", "#FFA45C", .45, .05), lemon=mat("lemon", "#FFE05A", .45, .05), centre=mat("centre", "#FFC21F", .5),
    trunk=wood_mat("trunk", "#8A5330", "#5E351C", "#A56B40"), rock=mat("rock", "#A9A39C", .75, .08), rockD=mat("rockD", "#8D8984", .75, .1), wood=wood_mat("wood", "#B56E3E", "#7C4524", "#CB8650"), woodD=wood_mat("woodD", "#8F5531", "#5F351C", "#A8683E"),
    water=mat("water", "#3FA9D0", .08, 0, None, .6), waterD=mat("waterD", "#2A86B8", .2), pad=mat("pad", "#5DB944", .4, .12), red=wood_mat("red", "#C5352E", "#99231F", "#DA4A3E"), trim=mat("trim", "#FBF1E2", .5), roof=mat("roof", "#6C6A78", .6, .12), metal=mat("metal", "#A8ADB6", .3), wing=mat("wing", "#FF8A1F", .45), black=mat("black", "#2A1D18", .5), text=mat("text", "#FFF6E3", .35, 0, None, .3), textE=mat("textE", "#7A4322", .6))
# ---------------------------------------------------------------- mesh helpers
def mesh(name, bm, m, smooth=True, sub=0, bevel=0):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for f in me.polygons: f.use_smooth = smooth
    me.materials.append(M[m]); me["sub"] = sub; me["bevel"] = bevel; return me
def put(me, M4, par=None):
    o = bpy.data.objects.new(me.name, me); o.matrix_world = M4; COL.objects.link(o)
    if me.get("bevel"): b = o.modifiers.new("b", "BEVEL"); b.width = me["bevel"]; b.segments = 4
    if me.get("sub"): s = o.modifiers.new("s", "SUBSURF"); s.levels = s.render_levels = me["sub"]
    return o
def sphere(name, m, sub=4, rough=0, seed=0, freq=1.5):
    bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1)
    if rough:
        for v in bm.verts: v.co *= 1 + rough*mnoise.noise(v.co*freq + Vector((seed*7.1, 0, 0)))
    return mesh(name, bm, m)
def box(name, m, x, y, z, bevel=.05):
    bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1); bmesh.ops.scale(bm, vec=(x, y, z), verts=bm.verts); return mesh(name, bm, m, True, 0, bevel)
def cyl(name, m, r1, r2, h, seg=32, bevel=.02):
    bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=h); return mesh(name, bm, m, True, 0, bevel)
def blade_mesh(name, m, L=.42, W=.075, bend=.22, n=6):
    bm = bmesh.new(); rows = []
    for i in range(n+1):
        t = i/n; w = W*(math.sin(math.pi*(t*.78+.2))**.8)*(1-t**3)+.002; c = Vector((0, bend*t*t, L*(t-.18*t*t))); rows.append([bm.verts.new(c+Vector((-w, 0, 0))), bm.verts.new(c+Vector((0, -.022*(1-t), 0))), bm.verts.new(c+Vector((w, 0, 0)))])
    for a, b in zip(rows, rows[1:]):
        for k in (0, 1): bm.faces.new((a[k], a[k+1], b[k+1], b[k]))
    return mesh(name, bm, m)
def leaf_mesh(name, m, L=1, W=.42):
    bm = bmesh.new(); rows = []
    for i in range(7):
        t = i/6; w = W*math.sin(math.pi*(t*.86+.09))**.9; z = .16*math.sin(math.pi*t); rows.append([bm.verts.new((-w, L*t, z)), bm.verts.new((0, L*t, z-.07*W/.42)), bm.verts.new((w, L*t, z))])
    for a, b in zip(rows, rows[1:]):
        for k in (0, 1): bm.faces.new((a[k], a[k+1], b[k+1], b[k]))
    return mesh(name, bm, m, True, 1)
BL = [blade_mesh(f"bl{i}", "blade" if i % 2 else "blade2", R.uniform(.36, .50), R.uniform(.060, .078), R.uniform(.02, .14)) for i in range(6)]
LA, LB, LT = leaf_mesh("la", "leafA"), leaf_mesh("lb", "leafB"), leaf_mesh("lt", "tree", 1, .5)
def petal_mesh(m):
    bm = bmesh.new(); bmesh.ops.create_uvsphere(bm, u_segments=20, v_segments=12, radius=1)
    for v in bm.verts: v.co = Vector((v.co.x*(.72+.28*v.co.y), v.co.y, v.co.z*.30 - .22*v.co.y*v.co.y*0 + .10*v.co.y))
    return mesh("petal"+m, bm, m)
PET = {m: petal_mesh(m) for m in ("white", "pink", "blue", "orange", "lemon")}; CEN = sphere("cen", "centre", 3)
def tuft(x, y, s=1, n=None, seed=None):
    """A little fan of blades that grows up the screen, as in the concept art."""
    r = R; n = n or r.randint(5, 8)
    for i in range(n):
        q = 2*i/(n-1) - 1; a = -q*62 + r.uniform(-9, 9); k = s*(1.12 - .42*abs(q))*r.uniform(.88, 1.1); put(r.choice(BL), T(x + q*.07*s, y - .03*abs(q)*s, .01) @ Rot("Z", a) @ Rot("X", -r.uniform(44, 60)) @ S3(k, k, k))
def flower(x, y, s=.2, c="white", z=.22, tilt=None, leaves=True):
    b = T(x, y, z) @ Rot("X", R.uniform(4, 22) if tilt is None else tilt) @ Rot("Y", R.uniform(-10, 10)) @ Rot("Z", R.uniform(0, 72)); n = 5
    for i in range(n): put(PET[c], b @ Rot("Z", 72*i) @ T(0, .60*s, 0) @ S3(.46*s, .50*s, .5*s))
    put(CEN, b @ T(0, 0, .08*s) @ S3(.30*s, .30*s, .22*s))
    if leaves:
        for i in range(R.randint(3, 5)):
            k = s*R.uniform(1.0, 1.6); put(R.choice((LA, LB)), T(x, y, .03) @ Rot("Z", R.uniform(0, 360)) @ Rot("X", R.uniform(5, 25)) @ S3(k, k, k))
def leafball(c, r, me, core, n=230, size=.34, flat=.85):
    put(CORE[core], T(*c) @ S3(r*.90, r*.90, r*.90*flat))
    for i in range(n):
        z = 1 - (i+.5)/n*1.45; a = i*2.39996 + R.uniform(-.2, .2); q = math.sqrt(max(0, 1-z*z)); N = Vector((q*math.cos(a), q*math.sin(a), z)); p = Vector(c) + Vector((N.x, N.y, N.z*flat))*r*.93
        down = Vector((0, 0, -1)); d = (down - N*down.dot(N)); d = d.normalized() if d.length > .05 else Vector((math.cos(a), math.sin(a), 0)); sx = d.cross(N).normalized(); k = size*r**.35*R.uniform(.75, 1.2); lift = R.uniform(.05, .45); d = (d + N*lift).normalized(); N2 = sx.cross(d).normalized()
        put(me, Matrix(((sx.x, d.x, N2.x, p.x), (sx.y, d.y, N2.y, p.y), (sx.z, d.z, N2.z, p.z), (0, 0, 0, 1))) @ S3(k, k, k))
CORE = {"treeD": sphere("coreT", "treeD", 3), "bushD": sphere("coreB", "bushD", 3)}
def tree(x, y, s=1, lean=0, seed=0):
    put(cyl("trunk", "trunk", .42*s, .30*s, 2.6*s, 24, .05), T(x, y, 1.2*s) @ Rot("X", 4)); r = random.Random(seed)
    for i in range(5): put(cyl("root", "trunk", .18*s, .05*s, .8*s, 12, .02), T(x, y, .10) @ Rot("Z", i*72+r.uniform(-20, 20)) @ T(0, .45*s, .02) @ Rot("X", 68))
    for i, (dx, dy, dz, q) in enumerate(((0, .1, 3.3, 1.45), (-1.1, -.2, 2.7, 1.0), (1.05, -.25, 2.75, 1.05), (.1, -.75, 2.6, 1.0), (-.55, .95, 3.0, 1.05), (.75, .9, 3.1, 1.0), (-.25, -.2, 4.1, 1.0))):
        leafball((x+dx*s, y+dy*s, dz*s), q*s, LT, "treeD", int(430*q), .33)
def bush(x, y, s=1, cols=("pink",), nf=5, seed=1):
    r = random.Random(seed)
    for dx, dy, q in ((0, 0, .62), (-.52, -.08, .46), (.52, -.05, .48), (.12, .34, .46), (-.25, -.34, .42), (.32, -.36, .40)): leafball((x+dx*s, y+dy*s, .26*s), q*s, r.choice((LA, LB)), "bushD", 95, .34)
    for i in range(nf):
        a = i*2.4+seed; d = .16+.42*math.sqrt((i+.3)/nf); flower(x+d*s*math.cos(a)*1.25, y+d*s*math.sin(a)*.9, r.uniform(.23, .32)*s**.5, cols[i % len(cols)], 1.02*s - d*.60*s, r.uniform(8, 30), False)
def rock(x, y, s=(.6, .5, .38), m="rock", seed=1, rz=0): put(sphere(f"rock{seed}{x}", m, 4, .34, seed, 1.1), T(x, y, s[2]*.45) @ Rot("Z", rz) @ S3(*s))
# ---------------------------------------------------------------- ground
bpy.ops.mesh.primitive_plane_add(size=120); G = bpy.context.object; gm = bpy.data.materials.new("ground"); gm.use_nodes = True; nt = gm.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); b.inputs["Roughness"].default_value = .9; G.data.materials.append(gm)
tc = nt.nodes.new("ShaderNodeTexCoord")
def nz(scale, detail, dist, vec=(1, 1, 1)):
    mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = vec; n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = scale; n.inputs["Detail"].default_value = detail; n.inputs["Distortion"].default_value = dist; nt.links.new(tc.outputs["Object"], mp.inputs[0]); nt.links.new(mp.outputs[0], n.inputs[0]); return n.outputs[0]
def ramp(src, stops):
    r = nt.nodes.new("ShaderNodeValToRGB"); e = r.color_ramp.elements; e[0].position, e[0].color = stops[0][0], lin(stops[0][1]); e[1].position, e[1].color = stops[-1][0], lin(stops[-1][1])
    for p, c in stops[1:-1]: r.color_ramp.elements.new(p).color = lin(c)
    nt.links.new(src, r.inputs[0]); return r.outputs[0]
def grass(stops): # nearer the concept's softer green
    f = lambda h: '#%02X%02X%02X' % tuple(int(int(h[i:i+2], 16)*k) for i, k in ((1, .97), (3, .885), (5, .88)))
    return [(p, f(c)) for p, c in stops]
def mix(a, bb, f, mode="MIX"):
    m = nt.nodes.new("ShaderNodeMix"); m.data_type = "RGBA"; m.blend_type = mode; m.inputs[0].default_value = f; nt.links.new(a, m.inputs[6]); nt.links.new(bb, m.inputs[7]); return m.outputs[2]
big = ramp(nz(.22, 2, .4), grass([(.36, "#6DB23A"), (.5, "#86C644"), (.64, "#9BD650")])); mid = ramp(nz(1.5, 4, 1.4), grass([(.38, "#5FA636"), (.5, "#86C644"), (.62, "#A4DB58")])); fine = ramp(nz(7, 3, 2.0), grass([(.36, "#64AB38"), (.52, "#88C846"), (.66, "#AEE060")]))
nt.links.new(mix(mix(big, mid, .42), fine, .20), b.inputs["Base Color"])
# ---------------------------------------------------------------- camera: cells across the screen as in a 7-wide level
W, H = 1080, 2400; PITCH, FOV = 70, 30; D = 40.0; cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); COL.objects.link(cam); sc.camera = cam
cam.data.sensor_fit = "VERTICAL"; cam.data.angle_y = math.radians(FOV); cam.location = (0, -math.cos(math.radians(PITCH))*D, math.sin(math.radians(PITCH))*D); cam.rotation_euler = (math.radians(90-PITCH), 0, 0); bpy.context.view_layer.update()
def at(u, v):  # ground point under screen position u, v (0..1, from the bottom left)
    t = math.tan(math.radians(FOV/2)); d = cam.matrix_world.to_3x3() @ Vector(((u*2-1)*t*W/H, (v*2-1)*t, -1)); o = cam.location; k = -o.z/d.z; return o.x+d.x*k, o.y+d.y*k
blocked = []
def P(u, v, r=1.0): x, y = at(u, v); blocked.append((x, y, r)); return x, y
# ---------------------------------------------------------------- light and render
Ld = bpy.data.lights.new("Sun", "SUN"); Ld.energy = 2.75; Ld.angle = .30; Ld.color = (1, .945, .82); lo = bpy.data.objects.new("Sun", Ld); COL.objects.link(lo); lo.rotation_euler = Vector((-.42, .38, .82)).to_track_quat("Z", "Y").to_euler()
w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND"); bg.inputs[0].default_value = (.70, .85, 1, 1); bg.inputs[1].default_value = .50
sc.view_settings.view_transform = "Standard"; sc.view_settings.look = "None"; sc.render.resolution_x, sc.render.resolution_y = W, H
sc.render.engine = "CYCLES"; pr = bpy.context.preferences.addons["cycles"].preferences; pr.compute_device_type = "HIP"; pr.get_devices()
for d in pr.devices: d.use = d.type == "HIP"
sc.cycles.device = "GPU"; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 5
