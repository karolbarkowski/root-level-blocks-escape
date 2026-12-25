# The meadow's ground alone, as the full-screen picture behind the game: farm_backdrop.py -- <out.png> [percent] [samples]
import os; HERE = os.path.dirname(os.path.abspath(__file__))
exec(open(os.path.join(HERE, "farm_common.py"), encoding="utf8").read())
for u, v, r in ((-.02, .88, 1.6), (1.02, .9, 1.6), (.07, .77, 1.4), (.94, .79, 1.4), (.05, .06, 2.2), (.97, .07, 2.4)): P(u, v, r)
# ---------------------------------------------------------------- scattered grass and flowers
def free(x, y, r): return all(math.hypot(x-a, y-b) > r + c for a, b, c in blocked)
placed = []; tries = 0
while len(placed) < 150 and tries < 9000:
    tries += 1; u, v = R.uniform(-.03, 1.03), R.uniform(-.02, 1.03); x, y = at(u, v)
    if not free(x, y, .15) or any(math.hypot(x-a, y-b) < .62 for a, b in placed): continue
    placed.append((x, y)); q = R.random(); s = R.uniform(.62, 1.0)
    if q < (.84 if .25 < v < .78 else .62): tuft(x, y, s)
    else:
        c = R.choice(("white", "white", "lemon", "pink", "blue", "orange")); before = set(bpy.data.objects); flower(x, y, R.uniform(.20, .30), c)
        if c == "lemon" and .22 < u < .42 and v < .12:  # would show from under a fence post; removed afterwards so the rest stays the same
            print("SKIPPED", round(u, 3), round(v, 3)); [bpy.data.objects.remove(o) for o in set(bpy.data.objects) - before]
        if R.random() < .6: tuft(x+R.uniform(-.3, .3), y+.12, .6, 5)
for i in range(260):  # flat little leaves: brush strokes in the lawn
    x, y = at(R.uniform(-.03, 1.03), R.uniform(-.02, 1.03))
    if free(x, y, 0): k = R.uniform(.10, .19); put(R.choice(BL), T(x, y, -.02) @ Rot("Z", R.uniform(0, 360)) @ Rot("X", -62) @ S3(k*3.0, k*3.0, k*3.0))
sc.render.resolution_percentage = int(args[1]) if len(args) > 1 else 100; sc.cycles.samples = int(args[2]) if len(args) > 2 else 96
sc.render.filepath = OUT; bpy.ops.render.render(write_still=True)
