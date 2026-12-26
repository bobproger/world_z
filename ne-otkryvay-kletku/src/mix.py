import os,numpy as np,soundfile as sf,json,librosa,sys
from scipy.signal import butter,sosfilt,fftconvolve
SR=48000
import timeline as TLN
AD=TLN.AD;END=TLN.END;N=int(END*SR);rng=np.random.default_rng(6)
T=np.arange(N)/SR
def flt(x,kind,f,o=2):return sosfilt(butter(o,f,kind,fs=SR,output='sos'),x)
def lp(x,f,o=2):return flt(x,'low',f,o)
def hp(x,f,o=2):return flt(x,'high',f,o)
def bp(x,a,b,o=2):return flt(x,'band',[a,b],o)
nz=lambda d:rng.standard_normal(int(d*SR))
tt=lambda d:np.arange(int(d*SR))/SR
def env(d,a,r,p=1):
    t=tt(d);return np.minimum(1,t/max(a,1e-4))*np.exp(-np.maximum(0,t-a)/r)**p
def ir(sec,dk,lo=200,hi=6000,seed=1):
    r=np.random.default_rng(seed);n=int(sec*SR);t=np.arange(n)/SR
    y=np.stack([bp(r.standard_normal(n),lo,hi)*np.exp(-t/dk) for _ in(0,1)],1);return y/np.sqrt((y**2).sum(0))
HALL=ir(2.6,.55,150,5200);ROOM=ir(.7,.13,250,7000,2)
def rev(x,I,wet,dry=1):
    if x.ndim==1:x=np.stack([x,x],1)
    w=np.stack([fftconvolve(x[:,i],I[:,i])for i in(0,1)],1);o=np.zeros_like(w);o[:len(x)]=x*dry;return o+w*wet
mus=np.zeros((N+SR*4,2));fx=np.zeros((N+SR*4,2))
def put(bus,x,t,g=1,pan=0):
    if x.ndim==1:x=np.stack([x*np.sqrt((1-pan)/2)*1.414,x*np.sqrt((1+pan)/2)*1.414],1)
    i=int(t*SR);n=min(len(x),len(bus)-i);bus[i:i+n]+=x[:n]*g
def auto(pts):return np.interp(T,[p[0]for p in pts],[p[1]for p in pts])
# ---- instruments
def boom(d=2.2,f0=95,f1=34):
    t=tt(d);f=f1+(f0-f1)*np.exp(-t/.07);x=np.sin(2*np.pi*np.cumsum(f)/SR)*np.exp(-t/(d*.26));return .68*np.tanh(2.2*x)+lp(nz(d),900)*np.exp(-t/.05)*.6
def thud(f=110,d=.35,n=.5):t=tt(d);return np.sin(2*np.pi*np.cumsum(50+f*np.exp(-t/.03))/SR)*np.exp(-t/.08)+lp(nz(d),2200)*np.exp(-t/.018)*n
def metal(d=1.6,b=180,seed=3,dk=.5):
    r=np.random.default_rng(seed);t=tt(d);x=sum(np.sin(2*np.pi*b*m*t+r.uniform(0,6))*np.exp(-t/(dk/(1+m*.16)))*a for m,a in zip([1,1.51,2.27,2.93,4.13,5.41,6.87,9.2],[1,.8,.7,.6,.5,.35,.25,.2]));return x*.35+bp(nz(d),800,6000)*np.exp(-t/.02)*.8
def whoosh(d=.45,a=300,b=3500):
    t=tt(d);x=nz(d);e=np.sin(np.pi*np.clip(t/d,0,1))**2;return bp(x,a,b)*e
def step(s=0):return thud(70+20*rng.random(),.2,.55)*.8+hp(nz(.2),2500)*np.exp(-tt(.2)/.012)*.22
def click():return hp(nz(.05),1500)*np.exp(-tt(.05)/.004)
def static(d):x=hp(nz(d),700);return x*(.6+.4*np.sign(np.sin(2*np.pi*60*tt(d))))*(.6+.4*np.interp(tt(d),np.linspace(0,d,int(d*25)+2),rng.random(int(d*25)+2)))
def beat():x=np.zeros(int(.6*SR));a=thud(48,.3,.12);x[:len(a)]+=a;k=int(.2*SR);b=thud(40,.3,.1)*.7;x[k:k+len(b)]+=b;return lp(x,220)
def servo(d,f=210):
    t=tt(d);v=np.minimum(1,np.minimum(t/.08,(d-t)/.1));p=2*np.pi*np.cumsum(f*(.7+.3*v)+6*np.sin(2*np.pi*11*t))/SR;return (np.sign(np.sin(p))*.4+np.sin(p*3)*.35+bp(nz(d),1500,4000)*.3)*np.clip(v,0,1)
def swell(d,f=55):t=tt(d);return (np.sin(2*np.pi*f*t)+.6*np.sin(2*np.pi*f*1.06*t)+.4*np.sin(2*np.pi*f*2.12*t)+lp(nz(d),500)*.8)*(t/d)**2.4
def riser(d):t=tt(d);p=2*np.pi*np.cumsum(90*2**(t/d*2.6))/SR;x=np.sin(p)+.7*np.sin(p*1.06)+.6*np.sin(p*1.5);return (x*.35+bp(nz(d),500,7000)*(t/d)*.8)*(t/d)**1.8
def cluster(d,fs=(233,247,262,277,466,494,523,740),a=.01,r=1.0):
    t=tt(d);x=sum(((2*((f*(1+.004*np.sin(2*np.pi*(5+i*.3)*t+i))*t+i*.13)%1)-1)) for i,f in enumerate(fs));return lp(x/len(fs),4200)*np.minimum(1,t/a)*np.exp(-t/r)
def bell(f,d=3.2):t=tt(d);return (np.sin(2*np.pi*f*t)+.5*np.sin(2*np.pi*f*2.01*t)*np.exp(-t/.5)+.25*np.sin(2*np.pi*f*3.02*t)*np.exp(-t/.25))*np.exp(-t/.9)
def creak(d,f=70,seed=1):
    r=np.random.default_rng(seed);t=tt(d);rate=np.interp(t,np.linspace(0,d,9),f*(.6+r.random(9)*.9));ph=np.cumsum(rate)/SR;im=np.diff(np.floor(ph),prepend=0);k=metal(.12,310,seed,.05);return bp(fftconvolve(im,k)[:len(t)],250,3500)*np.sin(np.pi*t/d)**.6
# ---- drone bed
def saw(f,ph=0):return 2*((f*T+ph)%1)-1
dr=np.stack([lp(saw(55)+saw(55.23,.3)+.7*saw(82.6,.1)+.5*saw(110.4,.6),190,4),lp(saw(54.9,.2)+saw(55.31,.7)+.7*saw(82.2,.4)+.5*saw(109.7,.1),190,4)],1)
dr*=(.8+.2*np.sin(2*np.pi*.11*T))[:,None]
da=auto([(0,.25),(1.5,.8),(4.1,1),(4.2,.1),(4.6,.7),(5.6,.35),(17.8,.35),(18.2,.85),(21.4,.8),(21.7,.4),(26.7,.55),(27.3,.38),(33,.45),(44,.6),(48.9,.85),(51.6,.95),(51.7,.12),(53.5,.3),(56.6,.5),(60.2,.25),(63.4,.9),(63.6,1.15),(67.84,1.3),(67.86,0),(END,0)])
mus[:N]+=dr*da[:,None]*.17
air=np.stack([bp(rng.standard_normal(N),120,900),bp(rng.standard_normal(N),120,900)],1);mus[:N]+=air*auto([(0,.03),(5.5,.02),(26.7,.02),(27,.045),(51.7,.05),(60.2,.06),(67.84,.05),(67.86,.006),(END,.004)])[:,None]
hum=np.sin(2*np.pi*50*T)*.5+np.sin(2*np.pi*100*T)*.4+np.sin(2*np.pi*150*T)*.12;mus[:N]+=(hum*auto([(0,.02),(5.5,.015),(26.7,.015),(27,.04),(51.68,.04),(51.75,0),(END,0)]))[:,None]
# ---- tense pulse for the day part
bpm=104;b=60/bpm/2;t=5.55;i=0;seq=[55,55,65.4,55,55,51.9,55,65.4]
while t<26.5:
    if not(17.9<t<21.5):
        f=seq[(i//8)%len(seq)]if i%8<6 else 58.3;q=tt(.26);x=np.tanh(1.6*(np.sin(2*np.pi*f*2*q)+.5*np.sin(2*np.pi*f*4*q)))*np.exp(-q/.075);put(mus,x,t,.10 if i%2 else .15)
        if i%4==2:put(mus,hp(nz(.05),6000)*np.exp(-tt(.05)/.01),t,.05,.3)
    t+=b;i+=1
for tb,f,g in[(9.5,440,.05),(12.6,415.3,.05),(16.1,440,.05),(23.3,392,.05),(25.0,370,.06),(27.2,440,.06),(28.6,415.3,.05),(32.8,466.2,.05),(34.6,440,.05),(37.8,415.3,.05),(40.5,466.2,.05),(42.9,622.3,.05),(45.6,587.3,.05),(54.4,415.3,.06),(56.0,392,.05)]:put(mus,rev(bell(f*2),HALL,.8,.6),tb,g*1.3,np.sin(tb)*.5)
# ---- sfx
P=lambda x,t,g=1,pan=0,h=0:put(fx,rev(x,HALL,h)if h else x,t,g,pan)
P(swell(1.9),.1,.22);P(swell(.35,70),1.95,.2);P(thud(130,.5,.9),3.32,.95,0,.5);P(metal(1.2,420,5,.18),3.33,.30,.2,.4);P(cluster(.8,r=.3),3.34,.22,0,.5)
P(boom(),4.2,.85,0,.3);P(static(.3),4.2,.14);P(cluster(1.6,(110,116.5,123,220,233),r=.7),4.2,.4,0,.4)
for k in range(6):P(step(),5.62+k*.4,.30,-.2+.1*(k%2),.18);P(step(),5.76+k*.4,.22,.3,.18)
P(whoosh(.35),7.55,.30);P(thud(120,.35,1),8.42,.85);P(click(),8.42,.5)
for k in range(3):P(step(),9.34+k*.385,.26,-.2,.18);P(step(),9.5+k*.385,.2,.3,.18)
P(whoosh(.5,200,1800),11.2,.20);P(swell(.5,65),12.75,.16);P(whoosh(.3),16.1,.15)
P(boom(1.8,80,38),17.95,.55,0,.25);P(metal(2.2,120,8,.6),19.95,.38,0,.6);P(creak(1.3,46,4),20.2,.4,.1,.4)
P(whoosh(.4),22.95,.30)
for k in range(5):P(thud(110+8*k,.3,1),23.56+k*.24,.62,(-1)**k*.15);P(click(),23.56+k*.24,.3)
P(boom(1.8,75,33),25.05,.45,0,.3)
for k in range(3):P(np.sin(2*np.pi*1900*tt(.03))*np.exp(-tt(.03)/.008),27+k*1.0,.05,.3,.2)
P(cluster(1.0,(880,932,988,1865),.02,.25),30.12,.16,0,.7);P(swell(.7,48),31.0,.28);P(boom(1.4,60,36),31.55,.32,0,.3)
for k in range(4):P(step(),33.08+k*.476,.34,-.15+.1*(k%2),.5)
P(thud(150,.25,.5),35.05,.34,.15,.3);P(metal(.6,900,3,.06),35.05,.05,.15,.4)
P(servo(1.5),41.05,.075,-.1,.2);P(click(),42.5,.25);P(servo(.28,330),46.05,.15,0,.2);P(thud(120,.2,1),46.3,.5)
P(static(.32),46.85,.30);P(boom(1.6,85,36),46.87,.7,0,.3);P(cluster(1.6,(311,329,349,622,659),.02,.6),46.87,.22,0,.6)
t=48.2
for k in range(6):P(beat(),t,.75);t+=.74-.05*k
P(whoosh(.5,200,1400),50.45,.14)
P(click(),51.6,.9);P(thud(170,.4,1),51.67,.95,0,.25)
q=tt(1.3);P(np.sin(2*np.pi*np.cumsum(420*np.exp(-q/.35)+28)/SR)*np.exp(-q/.5),51.72,.30,0,.3)
P(metal(1.8,95,11,.5),51.99,.62,.2,.7);P(thud(90,.4,.7),52.0,.7,.2,.5);P(np.sign(np.sin(2*np.pi*196*tt(.22)))*.5,52.1,.09,.2,.3)
for k,o in enumerate((.15,.38,.61)):P(hp(nz(.12),2000)*np.exp(-tt(.12)/.03),52.45+o,.30,(-.5,.5,-.5)[k]);P(thud(200,.15,.6),52.45+o,.30)
P(static(.95),53.2,.07,.35)
P(static(.2),56.65,.22);P(static(.12),57.75,.2)
for k in(0,.5,1.0,1.5):P(np.sin(2*np.pi*880*tt(.13))*np.minimum(1,(.13-tt(.13))/.02),57.9+k,.10,0,.25)
P(swell(.9,44),60.0,.38);P(creak(2.0,30,7),60.75,.30,.25,.5);P(lp(np.sign(np.sin(2*np.pi*np.cumsum(38+6*np.sin(2*np.pi*3*tt(2.3))+nz(2.3)*3)/SR)),420)*(tt(2.3)/2.3)**1.6*np.minimum(1,(2.3-tt(2.3))/.1),61.1,.34,.1,.4)
P(riser(2.6),60.95,.30);P(whoosh(.35,250,2000),62.27,.4)
P(boom(2.6,110,32),63.55,1.0,0,.35);P(cluster(2.6,(233,247,262,277,466,494,523,740,988,1047),.01,1.0),63.55,.62,0,.5)
for k in range(4):P(beat(),64.15+k*.62,.9)
P(cluster(.9,(415,440,466,880,932),.02,.4),65.75,.28,0,.5);P(riser(1.25),66.6,.5)
q=tt(.42);ro=np.tanh(4*(bp(nz(.42),180,2600)*1.2+np.sin(2*np.pi*np.cumsum(150+90*q/.42+40*np.sin(2*np.pi*33*q))/SR)+.7*np.sin(2*np.pi*np.cumsum(620+500*q)/SR)*np.sin(2*np.pi*47*q)))*np.minimum(1,q/.06);P(ro,67.43,.60)
k0=int(67.85*SR);fx[k0:k0+int(.05*SR)]*=0;fx[k0:]*=.0;mus[k0:]*=.35
P(boom(2.6,60,30),67.95,.5,0,.5)
for k in range(22):
    if k not in(11,):P(click(),68.85+k*1.3/22,.20,0,.15)
P(beat(),70.1,.55);P(creak(1.3,34,9),70.75,.42,-.2,.7);P(boom(1.6,60,34),70.98,.4,0,.4);P(beat(),71.7,.5)
# ---- voices
def load(k):
    x=sf.read(AD+f'v_{k}.wav')[0][:N];return np.pad(x,(0,max(0,N-len(x))))
def lev(x,db=-19):
    m=np.abs(x)>.02;r=np.sqrt((x[m]**2).mean())if m.any()else 1;return x*(10**(db/20)/r)
def comp(x,th=.14,ra=3.0):
    e=np.sqrt(np.maximum(lp(x**2,18),0)+1e-9);e=np.maximum(e,1e-5);g=np.where(e>th,(e/th)**(1/ra-1),1);return x*g
nar=comp(lev(hp(load('nar'),85)));nar=nar+.18*hp(nar,3500);vn_=rev(nar,ROOM,.05)[:N]
boss=comp(lev(hp(load('boss'),70)));boss=boss+.25*bp(boss,90,180);vb=rev(rev(boss,ROOM,.16),HALL,.07)[:N]
sci=comp(lev(hp(load('sci'),100),-19.5));vs=rev(rev(sci,ROOM,.15),HALL,.12)[:N]
cr=comp(lev(hp(load('cre'),60),-19))+comp(lev(hp(load('cre2'),60),-18));
d1=librosa.effects.pitch_shift(cr,sr=SR,n_steps=-2.0);d2=librosa.effects.pitch_shift(cr,sr=SR,n_steps=-7)
wh=hp(cr,2500);mono=.95*d1+.42*lp(d2,1800)+.25*wh
st=np.stack([mono,mono],1);dl=int(.017*SR);st[dl:,1]+=.22*d2[:-dl];st[int(.023*SR):,0]+=.22*wh[:-int(.023*SR)]
vc=rev(st,HALL,.26)[:N]
fin=T>63.5;vc[fin]=vc[fin]*1.12
V=(vn_*1.05+vb*1.02+vs*1.0+vc*1.0);k0=int(67.85*SR);V[k0:]*=np.exp(-np.arange(N-k0)/SR/.12)[:,None]
e=np.sqrt(np.maximum(lp((V**2).mean(1),6),0)+1e-9);duck=1/(1+np.clip(e/.05,0,1.1)*.75);duck2=1/(1+np.clip(e/.05,0,1.1)*.30)
M=V*1.75+mus[:N]*duck[:,None]*1.0+fx[:N]*duck2[:,None]*.62
M=np.tanh(M*1.05)/1.02;M[-int(.4*SR):]*=np.linspace(1,0,int(.4*SR))[:,None]
sf.write(AD+'mix.wav',M,SR,subtype='PCM_24');sf.write(AD+'voice_only.wav',V,SR)
r=lambda x:20*np.log10(np.sqrt((x**2).mean())+1e-9);mk=e>.03;print('speech vs bed dB',r(V[mk])+20*np.log10(1.75)-r((mus[:N]*duck[:,None]+fx[:N]*.62*duck2[:,None])[mk]));print('voice',r(V),'mus',r(mus[:N]*duck[:,None]),'fx',r(fx[:N]*.62*duck2[:,None]),'peak',abs(M).max())
