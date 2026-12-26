import json,os,numpy as np,soundfile as sf,sys
VL=os.environ.get('VLANG','ru')
R='voice/' if VL=='ru' else f'voice/{VL}/'
AD='audio/' if VL=='ru' else f'audio/{VL}/'
os.makedirs(AD,exist_ok=True)
TK=json.load(open('takes.json' if VL=='ru' else f'takes_{VL}.json'))
def W(f): return json.load(open(R+f+'.json'))
# id, who, take key, first word, last word, start time, captions: (text, firstword, lastword) ; *x* = highlight
LN=[
('hook','nar','nar',0,6,.55,[('ЕМУ *ЗАПРЕТИЛИ*',0,1),('ТОЛЬКО *ОДНО:*',2,4),('ОТКРЫВАТЬ',5,5),('ЭТУ *КЛЕТКУ.*',6,7)]),
('n1','nar','nar',8,14,5.75,[('МОЛОДОЙ *УЧЁНЫЙ*',8,9),('ПОЛУЧИЛ РАБОТУ',10,11),('В *СЕКРЕТНОЙ*',12,13),('*ЛАБОРАТОРИИ.*',14,14)]),
('n2','nar','nar',15,23,9.45,[('В ПЕРВЫЙ ЖЕ ДЕНЬ',15,18),('ЕМУ ПОКАЗАЛИ',19,20),('КАМЕРУ',21,21),('*№006.*',22,24)]),
('boss','boss','boss',0,11,14.0,[('МОЖЕШЬ ИЗУЧАТЬ',0,1),('*ЛЮБЫЕ* ОБЪЕКТЫ.',2,3),('НО ЕСТЬ',4,5),('*ОДНО* ПРАВИЛО:',6,7),('*НИКОГДА*',8,8),('*НЕ ОТКРЫВАЙ*',9,10),('ЭТУ *КЛЕТКУ.*',11,12)]),
('n3','nar','nar',25,30,21.7,[('НО ВСЕЙ *ПРАВДЫ*',25,27),('РУКОВОДИТЕЛЬ',28,28),('*НЕ СКАЗАЛ.*',29,30)]),
('n4','nar','nar',31,34,27.0,[('*НОЧЬЮ* УЧЁНЫЙ',31,32),('ОСТАЛСЯ *ОДИН.*',33,34)]),
('c1','cre','cre12',0,0,30.0,[('ЭЙ...',0,0)]),
('c2','cre','cre',0,2,31.6,[('ТЫ МЕНЯ',0,1),('*СЛЫШИШЬ?*',2,2)]),
('s1','sci','sci',0,2,35.8,[('ТЫ УМЕЕШЬ',0,1),('*РАЗГОВАРИВАТЬ?*',2,2)]),
('c3','cre','cre',3,9,38.2,[('ТОЛЬКО С ТЕМИ,',3,5),('КТО *НЕ БОИТСЯ* МЕНЯ.',6,9)]),
('c4','cre','cre',10,12,40.95,[('*ВЫКЛЮЧИ*',10,10),('КАМЕРЫ НАБЛЮДЕНИЯ...',11,12)]),
('c5','cre','cre',13,13,43.0,[('*ПОЖАЛУЙСТА...*',13,13)]),
('c6','cre','cre',14,18,44.3,[('ОНИ СЛЕДЯТ',14,15),('*НЕ ЗА МНОЙ.*',16,18)]),
('c7','cre','cre',19,22,46.2,[('ОНИ СЛЕДЯТ',19,20),('*ЗА ТОБОЙ.*',21,22)]),
('n5','nar','nar',35,36,49.4,[('ОН *ПОВЕРИЛ.*',35,36)]),
('n6','nar','nar',37,39,50.8,[('И *ВЫКЛЮЧИЛ* КАМЕРЫ.',37,39)]),
('n7','nar','nar',40,43,54.4,[('УЧЁНЫЙ ВЗГЛЯНУЛ',40,41),('НА *МОНИТОР.*',42,43)]),
('n8','nar','nar',44,49,57.0,[('КАМЕРА №006',44,47),('БЫЛА *ПУСТА.*',48,49)]),
('n9','nar','nar',50,53,60.6,[('НО КОГДА ОН',50,52),('*ОБЕРНУЛСЯ...*',53,53)]),
('c8','cre2','cre',23,24,64.0,[('*НАКОНЕЦ-ТО...*',23,24)]),
('c9','cre2','cre',25,27,65.85,[('ТЫ ОТКРЫЛ',25,26),('*ДВЕРЬ.*',27,27)]),
]
FIX={}
if VL!='ru': _m=__import__(f'lines_{VL}');LN=_m.LN;FIX=_m.FIX
END=73.0
if __name__=='__main__':
    out=[];SR=48000;import librosa
    st={k:np.zeros(int(END*SR)) for k in('nar','boss','sci','cre','cre2')}
    ov=TK.get('_',{})
    for id,who,key,a,b,t0,caps in LN:
        tk=TK[key];w=W(tk);b=max(b,caps[-1][2]);a=caps[0][1]
        x,sr=sf.read(R+tk+'.wav')
        hh=int(.02*sr);en=np.array([np.sqrt((x[q:q+hh]**2).mean()) for q in range(0,len(x),hh)]);w=[list(q) for q in w]
        for q in w: # snap word start past leading silence
            z0=int(q[1]/.02);z1=int(q[2]/.02);sil=[z for z in range(z0,min(z1,len(en)-1)) if en[z]<.018]
            run=[z for z in sil if z-z0<=(sil.index(z)+3)]
            if len(run)>=4: q[1]=round((run[-1]+1)*.02,2)
        
        for (k_,n_),(f0_,f1_) in FIX.items():
            if k_==tk: w[n_][1]=f0_;w[n_][2]=f1_
        s=w[a][1];e=w[b][2]
        lim=[w[a-1][2] if a else 0, w[b+1][1] if b+1<len(w) else len(x)/sr]
        s0=max(lim[0]+ (0.0 if a==0 else .02),s-.10);e0=min(lim[1]-.02 if b+1<len(w) else lim[1],e+.30)
        y=x[int(s0*sr):int(e0*sr)].astype(float);n=int(.012*sr);y[:n]*=np.linspace(0,1,n);m=min(len(y)//4,int(.06*sr));y[-m:]*=np.linspace(1,0,m);g=np.abs(y)>.02;y*=.12/np.sqrt((y[g]**2).mean())
        lead=s-s0;hop=sr//30;p=np.pad(y,(0,hop*2));env=[float(np.sqrt((p[i*hop:i*hop+hop]**2).mean())) for i in range(len(y)//hop+1)]
        mx=np.percentile(env,95);env=[round(min(1,v/mx),2) for v in env]
        cs=[]
        for t,i,j in caps: cs.append([t,round(t0+w[i][1]-s,3),round(t0+w[j][2]-s,3)])
        for i in range(len(cs)-1): cs[i][2]=cs[i+1][1]if cs[i+1][1]-cs[i][2]<.45 else cs[i][2]+.3
        cs[-1][2]+=.35
        if id=='hook': cs[-1][2]=min(cs[-1][2],4.19)
        out.append(dict(id=id,who='cre' if who=='cre2' else who,t0=t0,t1=round(t0+e-s,3),e0=round(t0-lead,3),env=env,caps=cs))
        z=librosa.resample(y,orig_sr=sr,target_sr=SR);i0=int((t0-lead)*SR);st[who][i0:i0+len(z)]+=z
        print(id,t0,'->',round(t0+e-s,2),[w[k][0] for k in range(a,b+1)])
    for i in range(len(out)-1):
        if out[i]['t1']>out[i+1]['t0']-.1: print('!! overlap',out[i]['id'],out[i+1]['id'])
    open('data.js' if VL=='ru' else f'data_{VL}.js','w').write('const LINES='+json.dumps(out,ensure_ascii=False)+',END='+str(END)+';const L=Object.fromEntries(LINES.map(l=>[l.id,l]));\n')
    for k,v in st.items(): sf.write(AD+f'v_{k}.wav',v,SR)
