import numpy as np
from scipy import signal
from scipy.io import wavfile
from pathlib import Path
import subprocess, json, math, tempfile
from collections import OrderedDict
OUT=Path(__file__).resolve().parent
SR=24000
rng=np.random.default_rng(671393)
def timeline(d):return np.arange(round(SR*d))/SR
def filt(x,lo=0,hi=0):
 if lo and hi: b=signal.butter(2,[lo,hi],btype='bandpass',fs=SR,output='sos')
 elif hi:b=signal.butter(2,hi,btype='lowpass',fs=SR,output='sos')
 elif lo:b=signal.butter(2,lo,btype='highpass',fs=SR,output='sos')
 else:return x
 return signal.sosfilt(b,x)
def noise(d,lo=0,hi=0):return filt(rng.normal(size=len(timeline(d))),lo,hi)
def decay(t,attack,tail):return (1-np.exp(-t/max(.001,attack)))*np.exp(-t/max(.007,tail))
def unit(x):return x/max(1e-8,np.max(np.abs(x)))
def rnoise(d,lo,hi):return unit(noise(d,lo,hi))
def envelope(t,attack=.02,release=.08):
 return np.minimum(1,t/attack)*np.minimum(1,(t[-1]-t)/release)
def sine_sweep(t,f1,f2):
 ff=np.linspace(f1,f2,len(t));return np.sin(2*np.pi*np.cumsum(ff)/SR)
def tone(t,f,damp,p=0):return np.sin(2*np.pi*f*t+p)*np.exp(-t*damp)
def add(a,b,at):
 i=int(at*SR)
 if i<0:return
 n=min(len(b),len(a)-i)
 if n>0:a[i:i+n]+=b[:n]
def trans(d,f=70,tail=.10):
 t=timeline(d)
 return (.65*sine_sweep(t,f*1.7,f*.65)+.35*rnoise(d,30,230))*decay(t,.001,tail)
def foot(variant):
 d=.39;t=timeline(d);a=np.zeros_like(t)
 add(a,trans(.22,85+variant*8,.07)*.86,0)
 for i in range(8):
  # small gravel/soil leaf crackles rather than homogeneous white noise
  x=timeline(.045+rng.random()*.04);v=rnoise(len(x)/SR,550+rng.integers(0,1300),rng.integers(3600,6500))[:len(x)]*decay(x,.002,.010+rng.random()*.014)
  add(a,v*rng.uniform(.06,.18),rng.uniform(.008,.19))
 a+=rnoise(d,250,1400)*decay(t,.008,.09)*.14
 add(a,rnoise(.13,1100,3500)*decay(timeline(.13),.018,.045)*.12,.13)
 return a
def hoof(variant):
 d=.48;t=timeline(d);a=np.zeros_like(t);f=122+variant*13
 add(a,trans(.17,f,.04),0)
 for i,dt in enumerate([0,.036,.076]):
  x=timeline(.17);b=(tone(x,580+variant*27+i*43,34)*.6+tone(x,1010+i*133,45)*.24+rnoise(.17,750,3800)*.5)*decay(x,.001,.026)
  add(a,b*(1-i*.23),dt)
 a+=rnoise(d,250,3000)*decay(t,.004,.07)*.1
 return a
def swing(v=0):
 t=timeline(.36);e=np.sin(np.pi*np.minimum(1,t/.30))**2
 f=200+1200*np.exp(-((t-.12)/.08)**2)
 x=rnoise(.36,200,3800)*e
 x+=sine_sweep(t,650+v*180,140+v*40)*e*.25
 x+=rnoise(.36,1900,6600)*e**2*.24
 return x
def blade_hit(v=0):
 t=timeline(.43);a=rnoise(.43,500,7500)*decay(t,.0006,.022)*.53
 for f,p in [(880,.38),(1470,.18),(2300,.19),(3910,.08),(5100,.04)]:
  a+=tone(t,f+v*70,12+f/150,.2)*decay(t,.0005,.25)*p
 a+=trans(.43,110,.055)*.32
 return a
def wood_hit(v=0):
 t=timeline(.47);a=trans(.47,104+v*15,.08)*.75
 a+=rnoise(.47,350,1450)*decay(t,.001,.065)*.36
 for i in range(5):
  x=timeline(.075);add(a,rnoise(.075,1500,5800)*decay(x,.001,.018)*rng.uniform(.06,.19),rng.uniform(.005,.18))
 for f,p in [(185,.12),(330,.12),(510,.08)]:a+=tone(t,f+v*22,18)*p
 return a
def stone_hit(v=0):
 t=timeline(.36);a=trans(.36,150+v*20,.045)*.7+rnoise(.36,1000,8000)*decay(t,.0008,.025)*.55
 for f,p in [(580,.18),(1160,.10),(2020,.09),(2700,.05)]:
  a+=tone(t,f+v*40,29+f/230)*p
 for j in range(3):
  x=timeline(.07);add(a,rnoise(.07,2200,6000)*decay(x,.001,.014)*.13,.035+j*.052)
 return a
def build(v=0):
 a=np.zeros_like(timeline(.86));add(a,wood_hit(v)*.75,0);add(a,stone_hit(v)*.48,.24);add(a,wood_hit(1-v)*.82,.49);return a
def landing(v=0):
 a=np.zeros_like(timeline(.53));add(a,trans(.39,68+v*9,.10),0);add(a,foot(v)*.66,.02);add(a,foot(1-v)*.39,.10);return a
def jump():
 t=timeline(.37);a=np.zeros_like(t);add(a,foot(2)*.8,0)
 a+=rnoise(.37,180,2000)*np.sin(np.pi*np.minimum(1,t/.29))**2*.11
 return a
def creak(v=0):
 d=.91;t=timeline(d);a=np.zeros_like(t);f=65+45*np.sin(2*np.pi*t*1.2)+15*np.sin(2*np.pi*t*5)
 phase=2*np.pi*np.cumsum(f)/SR
 a+=(np.sin(phase)*.43+np.sin(phase*2)*.12+np.sin(phase*4.2)*.07)*np.sin(np.pi*np.minimum(1,t/.66))**2
 a+=rnoise(d,250,1300)*np.sin(np.pi*np.minimum(1,t/.71))**2*.13
 add(a,trans(.17,90,.04)*.4,.02);add(a,wood_hit(v)*.75,.66)
 return a
def vocal(d,deep):
 t=timeline(d)
 f0=(65 if deep else 145)+(18 if deep else 35)*np.sin(t*(6 if deep else 12))
 f0*=1-.3*t/d;f0+=rng.normal(0,1.9 if deep else 1.4,len(t))
 phase=np.cumsum(f0)/SR
 # breathy, rough glottal pulse with formants. No words or voice samples.
 glottal=signal.sawtooth(2*np.pi*phase,width=.28)
 src=.62*glottal+.3*rnoise(d,200,4300)+.08*signal.sawtooth(2*np.pi*phase/2,.32)
 x=np.zeros_like(t)
 for fq,bw,g in ([(250,115,.65),(660,180,.50),(1300,270,.16),(2400,450,.06)] if deep else [(550,155,.6),(1100,200,.42),(2100,400,.22),(3100,600,.10)]):
  x+=filt(src,max(60,fq-bw/2),fq+bw/2)*g
 x+=rnoise(d,140,2000)*.18
 e=envelope(t,.045 if deep else .015,.17 if deep else .10)
 if deep:e*=.58+.42*np.sin(np.pi*t/d)**2; e*=1+.1*np.sin(t*32)
 else:e*=np.exp(-t*3.2)
 return x*e
def periodic(d,lo,hi):
 # FFT shaped noise with periodic boundary so loops do not jump.
 n=int(SR*d);f=np.fft.rfftfreq(n,1/SR);s=np.fft.rfft(rng.normal(size=n))
 w=np.ones_like(f);w*=np.minimum(1,(f/max(lo,1))**2);w*=np.minimum(1,(hi/np.maximum(f,1))**3);w[0]=0
 return unit(np.fft.irfft(s*w,n=n))
def loopadd(a,b,i):
 i=int(i*SR)%len(a)
 n=min(len(b),len(a)-i);a[i:i+n]+=b[:n]
 if n<len(b):a[:len(b)-n]+=b[n:]
def stream():
 d=18;t=timeline(d);x=periodic(d,180,4800)*.43+periodic(d,40,390)*.30+periodic(d,650,8500)*.18
 x*=.86+.09*np.sin(2*np.pi*t*2/d)+.07*np.sin(2*np.pi*t*7/d)
 for i in range(155):
  dur=rng.uniform(.05,.16);tt=timeline(dur);v=(rnoise(dur,700,4500)*.65+sine_sweep(tt,rng.uniform(1300,2800),rng.uniform(200,550))*.24)*decay(tt,.006,.028)
  loopadd(x,v*rng.uniform(.018,.07),rng.uniform(0,d))
 return x
def forest():
 d=24;t=timeline(d);x=periodic(d,65,650)*.3+periodic(d,260,3000)*.13+periodic(d,20,90)*.08
 x*=.63+.19*np.sin(2*np.pi*t*2/d)+.12*np.sin(2*np.pi*t*5/d)
 # restrained distant insects and scattered branch sounds; no repetitive music
 for a in [1.5,6.6,11.5,19.7]:
  for j in range(3):
   tt=timeline(.15);b=sine_sweep(tt,2900+j*120,2400)*np.sin(np.pi*tt/tt[-1])**3
   loopadd(x,b*.025,a+j*.21)
 for a in [4.4,15.7]:
  tt=timeline(.52);b=(sine_sweep(tt,520,440)*.7+sine_sweep(tt,1010,875)*.2)*np.sin(np.pi*tt/tt[-1])**2
  loopadd(x,b*.024,a)
 return x
sounds=OrderedDict()
def reg(name,data,desc,loop=False):sounds[name]=(data,desc,loop)
for i in range(1,4):reg(f'Footstep_Ground_{i:02}',foot(i),f'ground footstep variation {i}')
for i in range(1,4):reg(f'Hoof_Ground_{i:02}',hoof(i),f'horse hoof impact variation {i}')
reg('Hero_Hurt_01',vocal(.4,False),'human pain breath / short grunt')
reg('Hero_Hurt_02',vocal(.54,False),'human strained breath')
reg('Zombie_Grunt_01',vocal(.95,True),'hoarse undead growl')
reg('Zombie_Grunt_02',vocal(1.15,True),'deeper undead growl variation')
reg('Sword_Swing_01',swing(0),'short blade swish')
reg('Sword_Swing_02',swing(1),'heavy blade swish')
reg('Sword_Hit_01',blade_hit(0),'metal contact')
reg('Sword_Hit_02',blade_hit(1),'metal contact variation')
reg('Wood_Impact_01',wood_hit(0),'wood chop / heavy wood strike')
reg('Wood_Impact_02',wood_hit(1),'wood strike variant')
reg('Stone_Impact_01',stone_hit(0),'stone mining')
reg('Stone_Impact_02',stone_hit(1),'stone mining variation')
reg('Build_Impact_01',build(0),'construction hammer rhythm')
reg('Jump_01',jump(),'push-off grounded step')
reg('Land_01',landing(0),'body landing on ground')
reg('Door_Open_01',creak(0),'wooden door hinge and latch')
reg('Door_Close_01',creak(1),'wooden door hinge and heavier latch')
reg('Stream_Loop',stream(),'seamless freshwater stream ambience',True)
reg('DarkForest_Loop',forest(),'seamless dark forest wind / distant nature',True)
manifest=[];preview=[]
with tempfile.TemporaryDirectory(dir=OUT) as td:
 td=Path(td)
 for name,(data,desc,loop) in sounds.items():
  data=np.nan_to_num(data)
  if not loop:
   n=min(120,len(data)//2);data[:n]*=np.linspace(0,1,n);data[-n:]*=np.linspace(1,0,n)
  else:
   # 8 ms microfade at the codec boundary prevents an audible click after Vorbis decoding.
   n=192;fade=.5-.5*np.cos(np.linspace(0,np.pi,n));data[:n]*=fade;data[-n:]*=fade[::-1]
  # Normalise effects to -3 dBFS; ambience quieter at -10 dBFS.
  peak=10**(( -10 if loop else -3)/20);data=np.clip(unit(data)*peak,-1,1)
  wav=td/(name+'.wav');wavfile.write(wav,SR,np.int16(data*32767))
  ogg=OUT/(name+'.ogg')
  subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y','-i',str(wav),'-c:a','libvorbis','-q:a','3',str(ogg)],check=True)
  duration=len(data)/SR;manifest.append(dict(file=ogg.name,description=desc,loop=loop,duration_s=round(duration,3),bytes=ogg.stat().st_size,sample_rate=SR,channels=1,source='Original deterministic Foley synthesis, no third-party recordings',license='CC0-1.0'))
  if loop:
   seg=data[:SR*4].copy();seg[:1200]*=np.linspace(0,1,1200);seg[-1200:]*=np.linspace(1,0,1200);preview.append(seg)
  else:preview.append(data)
  preview.append(np.zeros(int(.22*SR)))
 wav=td/'preview.wav';wavfile.write(wav,SR,np.int16(np.concatenate(preview)*32767))
 subprocess.run(['ffmpeg','-hide_banner','-loglevel','error','-y','-i',str(wav),'-c:a','libmp3lame','-b:a','64k',str(OUT/'SFX_Preview.mp3')],check=True)
(OUT/'SFX_Manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2))
print('Generated',len(manifest),'files',sum(m['bytes'] for m in manifest),'bytes',sum(m['duration_s'] for m in manifest),'seconds')
