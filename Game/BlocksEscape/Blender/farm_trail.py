# The level trail's pictures (LevelMap): stepping stones, a gate, a repeating piece of path, and decorations for along it:
# farm_trail.py -- <out folder> <samples> [names starting with this]   (some only: their lines in stands.txt are replaced)
import os; HERE = os.path.dirname(os.path.abspath(__file__))
src = open(os.path.join(HERE, "farm_land.py"), encoding="utf8").read().split("# ---------------------------------------------------------------- the ten islands")[0]
import sys; A = sys.argv[sys.argv.index("--")+1:]; ONLY = A[2] if len(A) > 2 else ""; sys.argv = sys.argv[:sys.argv.index("--")+1] + [A[0], "100", A[1]]
exec(src); PX = 100  # pixels per unit
M["gold2"] = mat("gold2", "#FFC93C", .35, 0, None, .3); M["goldR"] = mat("goldR", "#C97F1C", .5); M["mossT"] = mat("mossT", "#7CC04A", .5, 0, None, .2); M["mossR"] = mat("mossR", "#4C8A2C", .6); M["bark"] = mat("bark", "#6E4527", .8)
def rings():
    m = mat("rings", "#C98A55", .5); nt = m.node_tree; b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"); tc = nt.nodes.new("ShaderNodeTexCoord"); w_ = nt.nodes.new("ShaderNodeTexWave"); w_.wave_type = "RINGS"; w_.rings_direction = "Z"; w_.inputs["Scale"].default_value = 3.2; w_.inputs["Distortion"].default_value = 1.6; w_.inputs["Detail"].default_value = 2
    cr = nt.nodes.new("ShaderNodeValToRGB"); e = cr.color_ramp.elements; e[0].color = lin("#BC7C49"); e[1].color = lin("#D49A64"); nt.links.new(tc.outputs["Object"], w_.inputs[0]); nt.links.new(w_.outputs[0], cr.inputs[0]); nt.links.new(cr.outputs[0], b.inputs["Base Color"]); M["rings"] = m
rings()
def disc(m, r_, r2, h, z, k=0, bevel=.05):
    bm = bmesh.new(); n = 64; f = bm.faces.new([bm.verts.new((r_*(1+k*mnoise.noise(Vector((math.cos(a)*1.5, math.sin(a)*1.5, 3))))*math.cos(a), r_*(1+k*mnoise.noise(Vector((math.cos(a)*1.5, math.sin(a)*1.5, 3))))*math.sin(a), 0)) for a in [i/n*2*math.pi for i in range(n)]])
    q = bmesh.ops.extrude_face_region(bm, geom=[f]); up = [v for v in q["geom"] if isinstance(v, bmesh.types.BMVert)]; bmesh.ops.translate(bm, vec=(0, 0, h), verts=up); bmesh.ops.scale(bm, vec=(r2/r_, r2/r_, 1), verts=up); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); put(mesh("disc", bm, m, True, 0, bevel), T(0, 0, z))
def stone(side, top): return lambda: (disc(side, .66, .62, .30, 0, .10), disc(top, .56, .52, .07, .28, .10, .03))
def gate():
    for sx in (-1, 1): put(box("post", "wood", .22, .22, 1.05, .05), T(sx*1.12, 0, .5)); put(box("cap", "woodD", .28, .28, .08, .03), T(sx*1.12, 0, 1.05))
    for z in (.22, .50, .78): put(box("rail", "planks", 2.02, .08, .15, .03), T(0, 0, z))
    for sx in (-1, 0, 1): put(box("up", "woodD", .12, .11, .72, .02), T(sx*.93, 0, .5))
    for sx in (-1, 1): put(box("cross", "woodD", 1.02, .10, .10, .02), T(sx*.465, -.01, .5) @ Rot("Y", sx*33))
    for sx in (-1, 1): tuft(sx*1.12, -.14, .34, 5)
def many(*items):
    def fn():
        for me, x, y, s, *z in items: at_(me, x, y, s, z[0] if z else 0)
    return fn
def bales(): [put(BALE, T(x, y, .5*q+z) @ Rot("Z", a) @ S3(q, q, q)) for x, y, z, q, a in ((-.42, 0, 0, .8, 25), (.44, -.08, 0, .76, -18), (0, 0, .66, .7, 5))]
def onebale(): put(BALE, T(0, 0, .42) @ Rot("Z", 28) @ S3(.84, .84, .84))
def patch(cols, n=6):
    def fn():
        for i in range(n): a = i*2.4; q = .16+.34*math.sqrt(i/n); flower(q*math.cos(a)*1.2, q*math.sin(a), R.uniform(.13, .17), cols[i % len(cols)], .16)
        for i in range(4): tuft(R.uniform(-.5, .5), R.uniform(-.3, .3), .3, 5)
    return fn
def rocks2(): rock(0, 0, (.48, .38, .34), "rock", 61); rock(.52, -.18, (.24, .2, .17), "rockD", 62); tuft(-.4, -.2, .32, 5); tuft(.3, -.34, .28, 5)
ITEMS = {"stone": stone("bark", "rings"), "stone_done": stone("mossR", "mossT"), "stone_now": stone("goldR", "gold2"), "gate": gate,
    "deco_tree": many((TREES[0], 0, 0, .40)), "deco_fruit": many((FRUIT, 0, 0, .40, 40)), "deco_pine": many((PINE, 0, 0, .72)), "deco_pines": many((PINE, -.42, .2, .6), (PINE, .4, .1, .66, 50), (PINE, -.02, -.3, .5, 20)),
    "deco_bales": bales, "deco_bale": onebale, "deco_mill": many((MILL, 0, 0, .95)), "deco_stall": many((STALL, 0, 0, .95, 8)), "deco_crate": many((CRATE, 0, 0, .55, 5)), "deco_pumpkins": many((PUMP, -.36, .1, 1.05), (PUMP, .36, .04, 1.15, 40), (PUMP, 0, -.3, .85, 80)),
    "deco_cabbages": many((CAB, -.4, .12, 1.15), (CAB, .4, .1, 1.2, 40), (CAB, 0, -.26, 1.1, 80)), "deco_wheat": many(*[(WHEAT[i % 3], R.uniform(-.55, .55), .3-i*.05, 1.05) for i in range(14)]), "deco_pond": many((POND, 0, 0, .25)), "deco_barn": many((BARN, 0, -.3, .42)),
    "deco_bush1": many((BUSHES[("pink", "pink", "lemon")], 0, 0, .74)), "deco_bush2": many((BUSHES[("white", "blue")], 0, 0, .74)), "deco_bush3": many((BUSHES[("orange", "white", "pink")], 0, 0, .74)),
    "deco_flowers1": patch(("white", "lemon")), "deco_flowers2": patch(("pink", "white", "blue")), "deco_flowers3": patch(("orange", "lemon", "pink")), "deco_rocks": rocks2}
for i, (cols, n, seed) in enumerate(((("white",), 0, 4), (("white", "lemon"), 3, 9), (("pink", "white"), 3, 14), (("white",), 0, 21))): ITEMS[f"hedge{i+1}"] = many((proto(lambda c=cols, n=n, q=seed: bush(0, 0, 1, c, n, q), 3), 0, 0, .8))  # stand in a row, in front of the trail's ends
ITEMS = {k: v for k, v in ITEMS.items() if k.startswith(ONLY)}
for o in list(bpy.data.objects):
    if o.type == "MESH": bpy.data.objects.remove(o)
bpy.ops.mesh.primitive_plane_add(size=60); bpy.context.object.is_shadow_catcher = True; KEEP = set(bpy.data.objects)
cam.data.type = "ORTHO"; cam.data.sensor_fit = "HORIZONTAL"; cam.location = (0, -cosp*60, sinp*60); cam.rotation_euler = (math.pi/2-PITCH_, 0, 0); cam.data.clip_end = 300; Ld.energy = 2.7; Ld.angle = .22; bg.inputs[1].default_value = .72
sc.render.film_transparent = True; sc.render.image_settings.color_mode = "RGBA"; sc.render.resolution_percentage = 100; sc.cycles.samples = SM; sc.render.use_persistent_data = False
def save(a, name):
    o = bpy.data.images.new("o", a.shape[1], a.shape[0], alpha=True); o.alpha_mode = "CHANNEL_PACKED"; o.pixels.foreach_set(a.astype("f").ravel()); o.filepath_raw = os.path.join(OUTP, name+".png"); o.file_format = "PNG"; o.save()
P_ = os.path.join(OUTP, "stands.txt"); lines = [l for l in open(P_).read().splitlines() if l and not l.startswith(ONLY)] if ONLY else []
for name, fn in ITEMS.items():
    R.seed(len(name)*7+ord(name[-1])); fn(); bpy.context.view_layer.update(); xs, ys = [], []
    for o in set(bpy.data.objects)-KEEP:
        for c in o.bound_box: v = o.matrix_world @ Vector(c); xs.append(v.x); ys.append(v.y*sinp+v.z*cosp)
    x0, x1, y0, y1 = min(xs)-.15, max(xs)+.9, min(ys)-.7, max(ys)+.15; w_, h_ = math.ceil((x1-x0)*PX), math.ceil((y1-y0)*PX); sc.render.resolution_x, sc.render.resolution_y = w_, h_; cam.data.ortho_scale = w_/PX; cam.location = ((x0+x1)/2, -cosp*60+(y0+y1)/2*sinp, sinp*60+(y0+y1)/2*cosp)
    f = os.path.join(OUTP, name+".png"); sc.render.filepath = f; bpy.ops.render.render(write_still=True); im = bpy.data.images.load(f); im.alpha_mode = "CHANNEL_PACKED"; a = np.empty(w_*h_*4, "f"); im.pixels.foreach_get(a); a = a.reshape(h_, w_, 4)
    ok = a[..., 3] > .03; yy, xx = np.where(ok); save(a[yy.min():yy.max()+1, xx.min():xx.max()+1], name)
    lines.append(f"{name} {-x0*PX-xx.min():.1f} {yy.max()+1+y0*PX:.1f} {xx.max()-xx.min()+1} {yy.max()-yy.min()+1}"); print("ITEM", lines[-1], "%.1f" % (time.time()-T0), flush=True)
    for o in set(bpy.data.objects)-KEEP: bpy.data.objects.remove(o)
open(P_, "w").write("\n".join(lines)+"\n")
# The path: sand with uneven edges, repeating every 256 rows; 8 more at each end keep the joints clean.
rng = np.random.default_rng(3)
def noise(h, w, fy, fx):  # smooth and periodic
    q = np.fft.fft2(rng.standard_normal((h, w))); ky, kx = np.fft.fftfreq(h)[:, None]*h, np.fft.fftfreq(w)[None]*w; n = np.fft.ifft2(q*np.exp(-(ky/fy)**2-(kx/fx)**2)).real; return n/n.std()
h, w = 256, 128; x = np.abs((np.arange(w)+.5)/w*2-1)[None]; side = (np.arange(w) < w/2)[None]; e1, e2 = noise(h, 1, 7, 1), noise(h, 1, 7, 1); edge = .74+.05*np.where(side, e1, e2); d = (edge-x)*w/2
sand = np.array(lin("#DFB777")[:3])[None, None]*(1+.055*noise(h, w, 9, 6)+.03*noise(h, w, 40, 24))[..., None]; rim = np.clip(d/9, 0, 1)[..., None]; sand = sand*(.80+.20*rim); sand = np.where(sand <= .0031308, sand*12.92, 1.055*np.clip(sand, 1e-6, 1)**(1/2.4)-.055)
al = np.clip(d+.5, 0, 1); sh = np.clip(1+d/12, 0, 1)*.20; out = al+sh*(1-al); rgb = (sand*al[..., None]+np.array((.08, .17, .05))*(sh*(1-al))[..., None])/np.maximum(out, 1e-4)[..., None]; a = np.dstack((np.clip(rgb, 0, 1), out)); save(np.concatenate((a[-8:], a, a[:8])), "trail"); print("TRAIL done %.1f" % (time.time()-T0))
