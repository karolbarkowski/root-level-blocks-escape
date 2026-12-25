# python build.py <new levels> <new levels, all shapes> : writes index.html with a sample of each set and of the current game levels.
import json,glob,sys,os
root=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','..')
def pack(f):
    l=json.load(open(f,encoding='utf8'));b=l['board'];ids={p['id']:i for i,p in enumerate(l['blocks'])}
    return dict(w=b['width'],h=b['height'],x=[[c['x'],c['y']] for c in b['walls']],g=[{k:g[k] for k in('side','start','length','type','line')} for g in b['gates']],
        b=[dict(s=[[c['x'],c['y']] for c in p['shape']],p=[p['position']['x'],p['position']['y']],t=p['types'],a=p['axis'],f=p['frozenFor']) for p in l['blocks']],
        o=[[ids[m['block']],m['to']['x'],m['to']['y']] for m in l['solution']])
def pick(folder,n,best):
    fs=sorted(glob.glob(folder+'/*.json'));step=len(fs)/n;out=[]
    for i in range(n):
        part=fs[int(i*step):int((i+1)*step)]
        # the recipes take turns; within a slice take the best-scoring level of the recipe whose turn it is
        if best:
            names=sorted({os.path.basename(f)[5:-5] for f in fs});part=[f for f in part if names[i%len(names)] in f]
            part.sort(key=lambda f:-json.load(open(f,encoding='utf8'))['analysis']['score'])
        out.append(pack(part[0 if best else len(part)//2]))
    return out
data=[dict(name='New',levels=pick(sys.argv[1],18,True)),dict(name='New, bigger pieces',levels=pick(sys.argv[2],12,True)),dict(name='Current game',levels=pick(os.path.join(root,'Game/BlocksEscape/Assets/Levels'),12,False))]
col={t['id']:t['color'] for t in json.load(open(os.path.join(root,'Shared/BlockTypes/block-types.json'),encoding='utf8'))['types']}
here=os.path.dirname(os.path.abspath(__file__));t=open(here+'/template.html',encoding='utf8').read()
open(here+'/index.html','w',encoding='utf8').write(t.replace('/*DATA*/',json.dumps(data,separators=(',',':'))).replace('/*COL*/',json.dumps(col)))
