import numpy as np,json,sys
sys.path.insert(0,'/tmp/claude-0/s/483747945040/scratchpad/scripts'); from horseplot import load,S
from PIL import Image,ImageDraw
PICK={
'walk':('93b53ddc',{ 'FL':((-6.7,10.3),(-5.2,8.3),(-6.3,4.5),(-3.3,2.6),(-2.3,1.2)),'BL':((4.8,12.5),(2.0,9.8),(2.8,4.9),(0.9,1.4),(-0.6,.25)),
 'FR':((-7.0,10.3),(-5.0,8.3),(-5.3,4.9),(-5.8,1.6),(-7.3,.3)),'BR':((5.6,12.5),(4.2,9.3),(8.8,5.1),(9.1,1.4),(7.5,.25)) }),
'run':('8451f03c',{ 'FL':((-7.6,10.3),(-5.9,8.8),(-8.2,5.6),(-10.1,3.0),(-11.4,1.9)),'BL':((6.0,12.5),(4.6,9.5),(9.3,6.5),(7.1,3.7),(8.1,2.0)),
 'FR':((-7.3,10.3),(-5.6,8.6),(-5.2,5.0),(-4.7,1.9),(-6.2,.4)),'BR':((6.5,12.3),(6.8,8.8),(11.3,9.3),(11.9,5.8),(13.9,5.0)) })}
TRUNK={'walk':{'withers':(-3.5,14.9),'croup':(3.5,15.2),'back':(0,14.6),'belly':(-2,8.4),'poll':(-11.3,18.4),'nose':(-14.3,13.6),'tail':(7,14.4),'neck':(-7.5,14.5)},
 'run':{'withers':(-3.5,14.8),'croup':(4.5,15.1),'back':(0,14.6),'belly':(-2,8.4),'poll':(-12.3,17.0),'nose':(-17.5,14),'tail':(7.4,14.3),'neck':(-8.5,14.3)}}
R=(1.3,.75,.75,.6,.42)
def group(f,at,side,r):
    d=np.hypot(f[:,1]-at[0],f[:,2]-at[1]); m=(d<r)&((f[:,0]*side>.15) if side else True); return np.where(m)[0]
G={}
def track(name,p,pick,trunk):
    out={}
    for leg,js in pick.items():
        s=1 if leg[1]=='L' else -1
        for k,at in enumerate(js):
            i=group(p[0],at,s,R[k]); out[f'{leg}{k}']=p[:,i].mean(1); G[(name,f'{leg}{k}')]=i
    for n,at in trunk.items(): i=group(p[0],at,0,.8); out[n]=p[:,i].mean(1); G[(name,n)]=i
    return out
res={}
for name in ('walk','run'):
    p,_=load(PICK[name][0]); res[name]=track(name,p,PICK[name][1],TRUNK[name])
p,_=load('7e24b8c4'); res['trot']=track('trot',p,{'FL':((-6.6,10.8),(-4.8,8.8),(-5.4,5.3),(-3.1,2.6),(-1.9,2.2)),'BL':((5.0,13),(2.6,10.4),(3.2,5.3),(.7,2.3),(0,1.3)),
 'FR':((-7.4,10.5),(-6.6,8.8),(-8.3,5.4),(-10.2,2.2),(-11.6,1.1)),'BR':((6,12.8),(4.9,9.6),(10.2,6.2),(11.0,2.7),(12.3,2.0))},
 {'withers':(-3.5,15.4),'croup':(3.5,15.6),'back':(0,15.1),'belly':(-2,8.8),'poll':(-10.4,19.9),'nose':(-13.6,15.6),'tail':(7,14.9),'neck':(-7.0,15.5)})
fps=24; J={}
im=Image.new('RGB',(1800,3*230),(255,255,255)); d=ImageDraw.Draw(im)
for r,name in enumerate(('walk','trot','run')):
    t=res[name]; n=len(t['FL0'])
    close=np.abs(t['FL4'][0]-t['FL4'][-1]).max()
    N=n-1 if close<1.4 else n
    ground=min(t[l+'4'][:,2].min() for l in ('FL','FR','BL','BR'))
    print(name,'кадров',n,'период',N,'смыкание',round(close,2),'земля',round(ground,3))
    for l in ('FL','FR','BL','BR'):
        L=[np.linalg.norm(t[f'{l}{k}'][:,1:]-t[f'{l}{k+1}'][:,1:],axis=1) for k in range(4)]
        h=t[l+'4'][:N]; v=np.diff(np.r_[h[:,1],h[:1,1]]); st=h[:,2]<ground+.35
        print('  ',l,'сегменты',[f'{x.mean():.2f}±{x.std():.2f}' for x in L],'на земле',''.join('#' if s else '.' for s in st),'скорость опоры',round(np.median(v[st[:len(v)]]),3) if st.any() else None)
    J[name]={'fps':fps,'frames':N,'ground':float(ground),'points':{k:np.round(v[:N,:],4).tolist() for k,v in t.items()}}
    for c in range(8):
        f=c*N//8; ox=c*225+100; oy=r*230+215; g=lambda a:(ox+a[1]*5.6,oy-(a[2]-ground)*9)
        d.line([(ox-95,oy),(ox+110,oy)],fill=(170,170,170))
        for l,col in (('FL',(220,40,40)),('BL',(220,40,40)),('FR',(40,60,220)),('BR',(40,60,220))): d.line([g(t[f'{l}{k}'][f]) for k in range(5)],fill=col,width=3)
        d.line([g(t[k][f]) for k in ('nose','poll','neck','withers','back','croup','tail')],fill=(0,0,0),width=2)
im.save(S+'look/a.png')
json.dump({'source':'creatureanimator (Sketchfab), CC BY 4.0: Horse Walk, Horse Trot, Horse Run Cycle On Place','axes':'forward -Y, up Z','gaits':J},open('/home/user/world_z/KingdomOfTheDead/Tools/assets/motion/horse_gaits.json','w'),separators=(',',':'))
