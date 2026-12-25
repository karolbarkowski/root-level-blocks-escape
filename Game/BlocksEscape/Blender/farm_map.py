# The level map's pictures: each crop's field in three stages of growth, bare soil, and the animals that move into finished
# fields: farm_map.py -- <out folder> <animals | soil | crop names, comma separated>
# Blocks Escape > Build Farm Art packs them, with a few props, into the map's one texture (MapArtSetup).
import bpy, sys, os, math, random
import numpy as np
from mathutils import Vector
HERE = os.path.dirname(os.path.abspath(__file__)); F = os.path.join(HERE, "farm_blocks.py")
S, part = sys.argv[-2].rstrip("/\\")+"/", sys.argv[-1]; g = {"__name__": "fb", "__file__": F}
if part == "animals":
    import tempfile; exec(open(F, encoding="utf8").read(), g); g["OUT"] = tempfile.mkdtemp()+"/"; tex = g["setup"](); tex.image = g["save_atlas"]()
else: bpy.ops.object.select_all(action="SELECT"); bpy.ops.object.delete()
col=bpy.context.scene.collection; sc=bpy.context.scene
def lin(h): return tuple((x/12.92 if x<=.04045 else ((x+.055)/1.055)**2.4) for x in [int(h[i:i+2],16)/255 for i in (1,3,5)])+(1,)
MT={}
def mat(h,r=.6):
    if h not in MT:
        m=bpy.data.materials.new(h); m.use_nodes=True; b=next(q for q in m.node_tree.nodes if q.type=="BSDF_PRINCIPLED"); b.inputs["Base Color"].default_value=lin(h); b.inputs["Roughness"].default_value=r; MT[h]=m
    return MT[h]
MESH={}
def ball(h,loc,sc_,rot=(0,0,0)):
    if h not in MESH:
        bpy.ops.mesh.primitive_uv_sphere_add(segments=16,ring_count=10,radius=1); o=bpy.context.object; me=o.data; me.materials.append(mat(h)); [setattr(f,"use_smooth",True) for f in me.polygons]; bpy.data.objects.remove(o); MESH[h]=me
    o=bpy.data.objects.new("b",MESH[h]); o.location=loc; o.scale=sc_; o.rotation_euler=rot; col.objects.link(o); return o
def leaf(h,x,y,z,a,L,w=.09,t=.9): ball(h,(x+math.cos(a)*L*.5*math.sin(t),y+math.sin(a)*L*.5*math.sin(t),z+L*.5*math.cos(t)),(w,.03,L*.55),(0,t,a))
R=random.Random(4)
def sprout(x,y,k=1):
    for a in (.4,3.5): leaf("#7CC243",x,y,.12,a+R.uniform(-.4,.4),.32*k,.075,.8)
def crop(c,x,y,st):
    if st==1: return sprout(x,y)
    k=.72 if st==2 else 1
    if c=="wheat":
        for i in range(13):
            dx,dy=R.uniform(-.27,.27),R.uniform(-.2,.2); H=.62*k; col_="#B9CC55" if st==2 else "#F0BE3C"; ball("#A8BE4A" if st==2 else "#D9A530",(x+dx,y+dy,.1+H*.45),(.022,.022,H*.5)); ball(col_,(x+dx,y+dy,.1+H),(.07,.07,.17*k),(R.uniform(-.25,.25),R.uniform(-.25,.25),0))
    if c=="corn":
        ball("#5FA838",(x,y,.4*k),(.05,.05,.42*k))
        for i in range(5): leaf("#6DB83F",x,y,.2+.1*i*k,i*2.4,.5*k,.085,1.0)
        if st==3: ball("#FFD24A",(x+.08,y-.12,.62),(.1,.1,.21),(.5,.2,0)); ball("#FFD24A",(x-.1,y+.03,.72),(.09,.09,.18),(.1,-.4,0))
    if c=="pumpkin":
        for i in range(4): leaf("#5BA23A",x,y,.08,i*1.6+.5,.42*k,.13,1.25)
        s=.13 if st==2 else .27; h="#A9BF45" if st==2 else "#F58A24"
        for i in range(6): a=i*math.pi/3; ball(h,(x+math.cos(a)*s*.45,y+math.sin(a)*s*.45,.1+s*.7),(s*.68,s*.68,s*.78))
        ball("#6B8F2E",(x,y,.12+s*1.5),(.04,.04,.09))
    if c=="carrot":
        for i in range(6): leaf("#55AD3C",x,y,.16,i*1.05,.42*k,.06,.55)
        if st==3: ball("#FF8A2B",(x,y-.02,.13),(.13,.13,.14))
    if c=="cabbage":
        for i in range(7): t=i*.898; ball("#5FAE46",(x+math.cos(t)*.21*k,y+math.sin(t)*.2*k,.12),(.17*k,.17*k,.07),(math.sin(t)*.5,-math.cos(t)*.5,0))
        for i in range(5): t=i*1.257+.4; ball("#8FD062",(x+math.cos(t)*.12*k,y+math.sin(t)*.12*k,.2*k),(.15*k,.15*k,.13*k))
        ball("#CDEE9C",(x,y,.29*k),(.15*k,.15*k,.12*k))
    if c=="sunflower":
        ball("#5FA838",(x,y,.35*k),(.035,.035,.38*k)); leaf("#6DB83F",x,y,.25,.3,.4*k,.1); leaf("#6DB83F",x,y,.3,3.3,.4*k,.1)
        if st==3:
            for i in range(10): a=i*.628; ball("#FFC928",(x+math.cos(a)*.17,y-.05+math.sin(a)*.16,.80+math.sin(a)*.05),(.09,.045,.03),(.3,0,a))
            ball("#7A4A22",(x,y-.05,.83),(.12,.12,.05),(.3,0,0))
        else: ball("#8CC64A",(x,y,.62),(.1,.1,.09))
def bed():
    bpy.ops.mesh.primitive_cube_add(size=1); o=bpy.context.object; o.scale=(4.1,3.0,.16); o.location=(0,0,.02); bpy.ops.object.transform_apply(scale=True,location=False); b=o.modifiers.new("b","BEVEL"); b.width=.075; b.segments=3; o.data.materials.append(mat("#7A4C2C",.9))
    for j in range(4):
        y=-1.08+j*.72; ball("#94613A",(0,y,.08),(1.9,.24,.13))
    for sx in(-1,1):
        for j in range(5): ball("#6DB83F",(sx*2.03,-1.3+j*.65+R.uniform(-.1,.1),.03),(.12,.1,.1))
def clear():
    for o in list(bpy.data.objects):
        if o.type=="MESH": bpy.data.objects.remove(o)
cam=bpy.data.objects.new("Cam",bpy.data.cameras.new("Cam")); col.objects.link(cam); sc.camera=cam; cam.data.type="ORTHO"
L=bpy.data.lights.new("Sun","SUN"); L.energy=3.0; L.angle=.3; L.color=(1,.95,.85); lo=bpy.data.objects.new("Sun",L); col.objects.link(lo); lo.rotation_euler=(math.radians(38),math.radians(-28),0)
w=sc.world or bpy.data.worlds.new("W"); sc.world=w; w.use_nodes=True; n=next(n for n in w.node_tree.nodes if n.type=="BACKGROUND"); n.inputs[0].default_value=(.75,.85,1,1); n.inputs[1].default_value=.75
sc.view_settings.view_transform="Standard"; sc.render.film_transparent=True; sc.render.image_settings.file_format="PNG"; sc.render.image_settings.color_mode="RGBA"
try: sc.render.engine="BLENDER_EEVEE"
except TypeError: sc.render.engine="BLENDER_EEVEE_NEXT"
def shot(name, size, rx, ry, look, box=None):
    """Renders at twice the size, scales down, crops to box (or to what shows) and puts a soft shadow under it."""
    p = math.radians(58); sc.render.resolution_x, sc.render.resolution_y = rx*2, ry*2; cam.data.ortho_scale = size
    cam.location = Vector(look)+Vector((0, -math.cos(p)*20, math.sin(p)*20)); cam.rotation_euler = (math.pi/2-p, 0, 0)
    path = S+name+".png"; sc.render.filepath = path; bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(path); a = np.empty(rx*ry*16, np.float32); im.pixels.foreach_get(a); bpy.data.images.remove(im)
    a = a.reshape(ry, 2, rx, 2, 4); al = a[..., 3:]; w = al.sum((1, 3)); rgb = (a[..., :3]*al).sum((1, 3))/np.maximum(w, 1e-5); al = w/4
    if box is None:
        ys, xs = np.where(al[..., 0] > .02); box = (xs.min()-3, ys.min()-16, xs.max()+14, ys.max()+4)
    pad = 24; al = np.pad(al[..., 0], pad); rgb = np.pad(rgb, ((pad, pad), (pad, pad), (0, 0)), mode="edge"); sh = np.roll(al, (-9, 7), (0, 1))
    for ax in (0, 1):
        for _ in range(3): sh = sum(np.roll(sh, d, ax) for d in range(-3, 4))/7
    sh *= .42; out = al+sh*(1-al); c = (rgb*al[..., None]+np.array((.09, .19, .06))*(sh*(1-al))[..., None])/np.maximum(out, 1e-5)[..., None]
    x0, y0, x1, y1 = [int(v)+pad for v in box]; res = np.dstack((c, out))[max(y0, 0):y1, max(x0, 0):x1].astype(np.float32)
    o = bpy.data.images.new("o", res.shape[1], res.shape[0], alpha=True); o.pixels.foreach_set(res.ravel()); o.filepath_raw = path; o.file_format = "PNG"; o.save()
if part=="animals":
    for a in g["ANIMALS"]: 
        clear(); g["build_block"](a,"1x1",col); shot("animal_"+a.lower(),1.5,220,220,(0,0,.5))
else:
    for c in part.split(","):
        for st in (1,2,3) if c!="soil" else (0,):
            clear(); R.seed(4); bed()
            if st:
                for j in range(4):
                    for i in range(7 if c in("wheat","carrot","corn") else 5):
                        m=7 if c in("wheat","carrot","corn") else 5; crop(c,-1.7+3.4*i/(m-1)+R.uniform(-.05,.05),1.08-j*.72,st)
            shot("field_%s%d"%(c,st),4.6,440,380,(0,0,.2),(4,34,440,344))
