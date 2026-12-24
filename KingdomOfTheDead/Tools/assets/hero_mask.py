# Какие места текстуры героя к какой кости относятся: печатает карту масок по частям тела.
import bpy,sys,numpy as np
from collections import defaultdict
fbx,out,N=sys.argv[-3],sys.argv[-2],int(sys.argv[-1])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=fbx)
o=bpy.data.objects['Hero_Body']; me=o.data
names=[g.name for g in o.vertex_groups]; print(names); print([x.name for x in bpy.data.objects], len(me.polygons))
part={}
def kind(n):
    n=n.lower()
    if 'head' in n or 'neck' in n or 'jaw' in n or 'eye' in n: return 1
    if any(k in n for k in('hand','thumb','index','middle','ring','little','finger')): return 2
    if 'foot' in n or 'toe' in n: return 3
    if 'leg' in n: return 4
    if 'arm' in n or 'shoulder' in n: return 5
    return 6
kinds=[kind(n) for n in names]
vk=[]
for v in me.vertices:
    w=defaultdict(float)
    for g in v.groups: w[kinds[g.group]]+=g.weight
    vk.append(max(w,key=w.get) if w else 6)
uv=me.uv_layers.active.data
img=np.zeros((N,N),np.uint8)
me.calc_loop_triangles()
for t in me.loop_triangles:
    p=np.array([[uv[l].uv[0]*N,(1-uv[l].uv[1])*N] for l in t.loops])
    ks=[vk[v] for v in t.vertices]; k=max(set(ks),key=ks.count)
    lo=np.floor(p.min(0)-1).astype(int); hi=np.ceil(p.max(0)+1).astype(int)
    lo=np.clip(lo,0,N-1); hi=np.clip(hi,0,N)
    if (hi<=lo).any(): continue
    ys,xs=np.mgrid[lo[1]:hi[1],lo[0]:hi[0]]; q=np.stack([xs+.5,ys+.5],-1)
    a,b,c=p; d=(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
    if abs(d)<1e-6: continue
    u=((q[...,0]-a[0])*(c[1]-a[1])-(q[...,1]-a[1])*(c[0]-a[0]))/d
    v=((b[0]-a[0])*(q[...,1]-a[1])-(b[1]-a[1])*(q[...,0]-a[0]))/d
    m=(u>-.08)&(v>-.08)&(u+v<1.08)
    img[ys[m],xs[m]]=k
np.save(out,img); print({k:int((img==k).sum()) for k in range(7)})
