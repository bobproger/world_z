'use strict';
const SET={},BS=1.4;
function bake(w,h,fn,s=BS){const k=mk(Math.round(w*s),Math.round(h*s)),c=k.getContext('2d');c.scale(s,s);fn(c);k._w=w;k._h=h;return k}
const put=(c,k,x=0,y=0)=>{c.save();c.translate(x,y);c.scale(1,-1);c.drawImage(k,0,0,k._w,k._h);c.restore();c.save();c.translate(x,y+2*k._h);c.scale(1,-1);c.drawImage(k,0,0,k._w,k._h);c.restore();c.drawImage(k,x,y,k._w,k._h)};
function blurred(k,b){const o=mk(Math.round(k.width/2),Math.round(k.height/2)),c=o.getContext('2d');c.filter=`blur(${b}px)`;c.drawImage(k,0,0,o.width,o.height);o._w=k._w;o._h=k._h;return o}
function panels(c,x,y,w,h,pw,ph,base,hi,lo,seed=1){const r=rng(seed);for(let j=0;j*ph<h;j++)for(let i=0;i*pw<w;i++){const X=x+i*pw,Y=y+j*ph,v=r();c.fillStyle=lg(c,X,Y,X,Y+ph,hi,base,lo);c.fillRect(X,Y,pw,ph);c.fillStyle=`rgba(${v>.5?'255,255,255':'0,0,0'},${Math.abs(v-.5)*.11})`;c.fillRect(X,Y,pw,ph);c.strokeStyle='rgba(8,10,16,.85)';c.lineWidth=6;c.strokeRect(X,Y,pw,ph);c.strokeStyle='rgba(255,255,255,.10)';c.lineWidth=3;c.beginPath();c.moveTo(X+6,Y+ph-6);c.lineTo(X+6,Y+6);c.lineTo(X+pw-6,Y+6);c.stroke();for(const[a,b]of[[22,22],[pw-22,22],[22,ph-22],[pw-22,ph-22]]){el(c,X+a,Y+b,6.5,6.5,lo,3);el(c,X+a-1.5,Y+b-1.5,2,2,'rgba(255,255,255,.35)')}}}
function floor(c,x,y,w,h,a,b){c.fillStyle=lg(c,0,y,0,y+h,a,b);c.fillRect(x,y,w,h);c.strokeStyle='rgba(6,8,14,.6)';c.lineWidth=5;for(let i=0;i<7;i++){const Y=y+h*Math.pow(i/7,1.6);c.beginPath();c.moveTo(x,Y);c.lineTo(x+w,Y);c.stroke()}const cx=x+w/2;for(let i=-14;i<=14;i++){c.beginPath();c.moveTo(cx+i*w/22,y);c.lineTo(cx+i*w/11,y+h);c.stroke()}c.fillStyle=lg(c,0,y,0,y+70,'rgba(0,0,0,.55)','rgba(0,0,0,0)');c.fillRect(x,y,w,70)}
function pipes(c,x,y,w,n=3){for(let i=0;i<n;i++){const Y=y+i*46,h=34;c.fillStyle=lg(c,0,Y,0,Y+h,'#7d8898','#4a5362','#272d38');c.fillRect(x,Y,w,h);c.strokeStyle=OL;c.lineWidth=6;c.strokeRect(x-10,Y,w+20,h);for(let X=x+160+i*70;X<x+w;X+=430)rr(c,X,Y-6,40,h+12,6,'#5a6474',6)}}
function sign(c,x,y,w,h,s,o={}){rr(c,x-w/2,y-h/2,w,h,o.r??10,o.bg||'#e8eaee',7);if(o.in)rr(c,x-w/2+9,y-h/2+9,w-18,h-18,6,null,4,o.in);const L=tr(s).split('\n');L.forEach((q,i)=>{let z=Array.isArray(o.fz)?o.fz[i]:o.fs;const fw=c.font=`400 ${z}px "Russo One"`,m=c.measureText(q).width;if(LANG!=='ru'&&m>w-36)z*=(w-36)/m;txt(c,q,x,y+(i-(L.length-1)/2)*(o.lh||o.fs*1.15)+3,z,o.font||F.sign,o.col||'#15171d','center',o.ls||1)})}
function lampFix(c,x,y,w=230){rr(c,x-w/2,y,w,34,8,'#3b434f',7);rr(c,x-w/2+16,y+20,w-32,22,10,'#f7f3dc',5)}
function cone(c,x,y,w0,w1,h,col,a=1){c.save();c.globalCompositeOperation='screen';c.globalAlpha*=a;c.fillStyle=lg(c,0,y,0,y+h,col,'rgba(0,0,0,0)');c.beginPath();c.moveTo(x-w0,y);c.lineTo(x+w0,y);c.lineTo(x+w1,y+h);c.lineTo(x-w1,y+h);c.fill();c.restore()}
function heavyDoor(c,x,y,w,h,num,o={}){rr(c,x-34,y-34,w+68,h+34,14,'#2b313c',8);hazard(c,x-26,y-26,w+52,30,34);hazard(c,x-26,y-26,28,h+26,34);hazard(c,x+w-2,y-26,28,h+26,34);c.strokeStyle=OL;c.lineWidth=6;c.strokeRect(x-26,y-26,w+52,h+26);
  c.fillStyle=lg(c,x,0,x+w,0,'#4e5869','#66738a','#4a5363','#39414e');c.fillRect(x,y,w,h);c.lineWidth=8;c.strokeRect(x,y,w,h);
  rr(c,x+34,y+40,w-68,h*.30,14,'rgba(0,0,0,.16)',6);rr(c,x+34,y+h*.70,w-68,h*.24,14,'rgba(0,0,0,.16)',6);
  for(let i=0;i<5;i++){el(c,x+18,y+60+i*(h-120)/4,8,8,'#8d99ab',4);el(c,x+w-18,y+60+i*(h-120)/4,8,8,'#8d99ab',4)}
  sign(c,x+w/2,y+40+h*.15,w-120,h*.17,num,{fs:h*.12,bg:'#d9dde4'});
  if(!o.noWheel)wheel(c,x+w/2,y+h*.53,h*.115,o.rot||.3)}
function wheel(c,x,y,r,rot){c.save();c.translate(x,y);el(c,0,0,r*1.32,r*1.32,'#2f3642',8);c.rotate(rot);for(let i=0;i<3;i++){c.save();c.rotate(i*TAU/6);rr(c,-r,-r*.1,2*r,r*.2,4,'#b03a2a',6);c.restore()}c.beginPath();c.arc(0,0,r,0,TAU);c.lineWidth=r*.34;c.strokeStyle=OL;c.stroke();c.lineWidth=r*.20;c.strokeStyle='#c9452f';c.stroke();c.lineWidth=r*.05;c.strokeStyle='rgba(255,190,150,.7)';c.beginPath();c.arc(0,0,r*1.04,-2.4,-1);c.stroke();el(c,0,0,r*.26,r*.26,'#8f2c1f',6);c.restore()}
function vent(c,x,y,w,h){rr(c,x,y,w,h,8,'#3a424f',7);for(let i=0;i<5;i++)rr(c,x+18,y+20+i*(h-34)/5,w-36,(h-60)/7,4,'#14171d',0)}
function scratches(c,x,y,s,a=1){c.save();c.translate(x,y);c.scale(s,s);c.globalAlpha=a;for(let i=0;i<4;i++){ln(c,`M${i*34},${i*8} Q${i*34-30},120 ${i*34-70},${230-i*14}`,'#05070b',11-i);ln(c,`M${i*34+5},${i*8+4} Q${i*34-25},122 ${i*34-64},${226-i*14}`,'rgba(190,210,225,.35)',3)}c.restore()}

const WIN={x:600,y:470,w:900,h:930};
function buildSets(){
  bakeNoise();
  // chamber exterior (hole for window)
  SET.cham=bake(2500,2200,c=>{panels(c,0,0,2500,1560,416,390,'#5b6678','#6d798d','#454e5d',3);grunge(c,0,0,2500,1560,.75);
    pipes(c,0,40,2500,3);hazard(c,0,1500,2500,36,44);c.strokeStyle=OL;c.lineWidth=6;c.strokeRect(-10,1500,2520,36);c.fillStyle='#262c36';c.fillRect(0,1536,2500,26);
    floor(c,0,1560,2500,640,'#454e5c','#1c212a');grunge(c,0,1560,2500,640,.6);
    // window frame
    const w=WIN;rr(c,w.x-78,w.y-78,w.w+156,w.h+156,40,'#333b48',10);hazard(c,w.x-58,w.y-58,w.w+116,w.h+116,46);rr(c,w.x-58,w.y-58,w.w+116,w.h+116,24,null,7);rr(c,w.x-26,w.y-26,w.w+52,w.h+52,22,'#4b5565',9);
    for(let i=0;i<6;i++){for(const X of[w.x-13,w.x+w.w+13])el(c,X,w.y+30+i*(w.h-60)/5,8,8,'#98a4b5',4);}
    sign(c,w.x+w.w/2,w.y-160,520,120,'ОБЪЕКТ №006',{fs:62,bg:'#e9ebef',in:'#b3261e'});
    sign(c,280,900,360,250,'ВНИМАНИЕ!\nКЛЕТКУ\nНЕ ОТКРЫВАТЬ',{fz:[34,54,40],fs:52,bg:'#e8b021',in:'#15171d',lh:66});vent(c,180,560,220,170);
    heavyDoor(c,1690,560,470,1000,'006');rr(c,2230,900,150,210,12,'#2b323d',8);rr(c,2250,922,110,60,6,'#0c1a14',5);for(let i=0;i<9;i++)rr(c,2252+(i%3)*37,998+Math.floor(i/3)*34,30,26,5,'#6d7889',3);
    lampFix(c,380,190);lampFix(c,1050,190,320);lampFix(c,1925,190);
    c.globalCompositeOperation='destination-out';c.fillStyle='#000';c.beginPath();c.roundRect(w.x,w.y,w.w,w.h,14);c.fill();c.globalCompositeOperation='source-over';rr(c,w.x,w.y,w.w,w.h,14,null,9);
  });
  // chamber interior
  const inner=(c,W0,H0)=>{panels(c,0,0,W0,H0*.8,W0/4,H0*.27,'#28414a','#325059','#1a2c34',9);grunge(c,0,0,W0,H0*.8,.9);floor(c,0,H0*.8,W0,H0*.2,'#1f333b','#0c161b');grunge(c,0,H0*.8,W0,H0*.2,.8);
    scratches(c,W0*.16,H0*.22,1.1,.85);scratches(c,W0*.88,H0*.36,1.25,.8);scratches(c,W0*.80,H0*.12,.7,.5);
    c.fillStyle=rg(c,W0/2,H0*.45,60,W0*.72,'rgba(0,0,0,0)','rgba(2,6,10,.82)');c.fillRect(0,0,W0,H0);cone(c,W0/2,0,60,W0*.42,H0*.98,'rgba(130,215,210,.42)');};
  SET.inner=bake(WIN.w,WIN.h,c=>inner(c,WIN.w,WIN.h));
  SET.innerBig=bake(1500,2300,c=>inner(c,1500,2300),1);
  // empty cell for monitor with open door
  SET.empty=bake(1500,1200,c=>{inner(c,1500,1200);
    const x=930,y=250,w=330,h=730;c.fillStyle='#0a0d12';c.fillRect(x-30,y-30,w+60,h+30);c.fillStyle=lg(c,x,0,x+w,0,'#d8efe6','#8fb7b0');c.fillRect(x,y,w,h);c.lineWidth=9;c.strokeStyle=OL;c.strokeRect(x-30,y-30,w+60,h+30);
    fs(c,`M${x+w},${y} L${x+w+170},${y-46} L${x+w+170},${y+h+70} L${x+w},${y+h}Z`,'#47525f',{sh:[[`M${x+w+90},${y-60} L${x+w+180},${y-60} L${x+w+180},${y+h+90} L${x+w+90},${y+h+90}Z`,'#333c47']],ol:9});
    c.save();c.globalCompositeOperation='screen';c.fillStyle=lg(c,0,y+h,0,1200,'rgba(190,240,225,.55)','rgba(0,0,0,0)');c.beginPath();c.moveTo(x,y+h);c.lineTo(x+w,y+h);c.lineTo(x+w-160,1200);c.lineTo(x-420,1200);c.fill();c.restore();
    // broken chain ring on floor
    for(let i=0;i<7;i++)el(c,430+i*36,1040+Math.sin(i*1.3)*14,22,12,null,8,i%2?.5:-.3,'#0b0d12');for(let i=0;i<7;i++)el(c,430+i*36,1039+Math.sin(i*1.3)*14,22,12,null,3.5,i%2?.5:-.3,'#8fa3a8')});
  // corridor with doors 001..005
  SET.cor=bake(4300,2200,c=>{panels(c,0,0,4300,1560,430,390,'#56616f','#6a7686','#414a58',21);grunge(c,0,0,4300,1560,.75);pipes(c,0,40,4300,3);
    hazard(c,0,1500,4300,36,44);c.strokeStyle=OL;c.lineWidth=6;c.strokeRect(-10,1500,4320,36);c.fillStyle='#262c36';c.fillRect(0,1536,4300,26);floor(c,0,1560,4300,640,'#48515f','#1c212a');grunge(c,0,1560,4300,640,.6);
    ['001','002','003','004','005'].forEach((n,i)=>{const x=240+i*820;heavyDoor(c,x,640,400,920,n,{rot:i});lampFix(c,x+200,250,280);sign(c,x+610,760,250,84,['СЕКТОР Б','АРХИВ','НЕ ШУМЕТЬ','СЕКТОР Б','ВЫХОДА НЕТ'][i],{fs:[40,48,36,40,31][i],bg:['#1d5c86','#e9ebef','#e8b021','#1d5c86','#b3261e'][i],col:['#fff','#15171d','#15171d','#fff','#fff'][i]});vent(c,x+510,930,200,150)})},1.15);
  // control room – toward the monitors
  SET.ctl=bake(1600,2300,c=>{panels(c,0,0,1600,1500,400,375,'#2a3342','#35404f','#1c232e',5);grunge(c,0,0,1600,1500,.8);pipes(c,0,30,1600,2);
    rr(c,110,330,1380,980,34,'#161b24',10);rr(c,130,350,1340,940,24,'#222a36',6);
    c.fillStyle=lg(c,0,1380,0,1480,'#4b5768','#2f3846');c.beginPath();c.moveTo(60,1480);c.lineTo(150,1380);c.lineTo(1450,1380);c.lineTo(1540,1480);c.closePath();c.fill();c.lineWidth=9;c.strokeStyle=OL;c.stroke();c.fillStyle=lg(c,0,1480,0,2300,'#2b3340','#10141b');c.fillRect(30,1480,1540,820);c.strokeRect(30,1480,1540,820);grunge(c,30,1480,1540,820,.6);
    const col=['#a8493a','#3e8f63','#3a7ea8','#b0812f'],r=rng(4);for(let j=0;j<4;j++)for(let i=0;i<10;i++){const X=110+i*143,Y=1560+j*110;rr(c,X,Y,96,62,10,'#171c25',6);const q=col[Math.floor(r()*4)];rr(c,X+12,Y+10,72,42,7,q,3);el(c,X+48,Y+31,8,8,'rgba(255,255,255,.55)')}});
  // reverse of control room
  SET.rev=bake(1600,2300,c=>{panels(c,0,0,1600,1640,400,410,'#4a5669','#5a687d','#343e4d',15);grunge(c,0,0,1600,1640,.8);pipes(c,0,40,1600,3);floor(c,0,1640,1600,660,'#3c4758','#161c25');
    rr(c,470,420,660,1230,16,'#0c0f15',12);hazard(c,440,390,720,40,40);c.lineWidth=7;c.strokeStyle=OL;c.strokeRect(440,390,720,40);c.save();c.beginPath();c.rect(480,436,640,1204);c.clip();c.fillStyle=lg(c,0,436,0,1640,'#10161f','#1d2734','#0e131b');c.fillRect(480,436,640,1204);c.fillStyle='#0a0e14';c.fillRect(690,720,220,560);c.fillStyle=lg(c,0,1280,0,1640,'#1a2330','#2b3748');c.beginPath();c.moveTo(690,1280);c.lineTo(910,1280);c.lineTo(1120,1640);c.lineTo(480,1640);c.fill();c.strokeStyle='#080b10';c.lineWidth=7;for(const q of[[480,436,690,720],[1120,436,910,720],[480,1640,690,1280],[1120,1640,910,1280]]){c.beginPath();c.moveTo(q[0],q[1]);c.lineTo(q[2],q[3]);c.stroke()}c.strokeRect(690,720,220,560);rr(c,750,640,100,20,4,'#9fd8d8',4);glow(c,800,660,330,'rgba(90,190,200,.45)');c.restore();
    sign(c,800,320,300,80,'БЛОК 006',{fs:46,bg:'#d9dde4'});rr(c,120,820,210,330,12,'#2a313c',8);sign(c,225,890,160,60,'ЩИТ',{fs:34,bg:'#e8b021'});vent(c,1260,820,220,180)});
  SET.revB=blurred(SET.rev,5);SET.corB=blurred(SET.cor,3.5);SET.chamB=blurred(SET.cham,5);
  SET.wood=bake(1080,1920,c=>{c.fillStyle=lg(c,0,0,0,1920,'#23190f','#3a2917','#1c130b');c.fillRect(0,0,1080,1920);for(let i=0;i<9;i++){c.fillStyle=`rgba(0,0,0,${.05+h1(i)*.1})`;c.fillRect(0,i*214,1080,214);c.fillStyle='rgba(0,0,0,.5)';c.fillRect(0,i*214,1080,5)}grunge(c,0,0,1080,1920,.8);c.fillStyle=rg(c,540,820,200,1150,'rgba(255,190,100,.14)','rgba(0,0,0,.8)');c.fillRect(0,0,1080,1920)},1);
}
// window: interior + creature + bars + glass
function windowView(c,fn,o={}){const w=WIN;c.save();c.beginPath();c.roundRect(w.x,w.y,w.w,w.h,14);c.clip();put(c,SET.inner,w.x,w.y);if(o.dim){c.fillStyle=`rgba(2,5,9,${o.dim})`;c.fillRect(w.x,w.y,w.w,w.h)}
  if(fn)fn(c);
  for(let i=0;i<4;i++){const X=w.x+w.w*(i+.5)/4-13;c.fillStyle=lg(c,X,0,X+26,0,'#1b222b','#5d6b78','#161b22');c.fillRect(X,w.y,26,w.h);c.strokeStyle='#07090d';c.lineWidth=5;c.strokeRect(X,w.y-10,26,w.h+20)}
  glass(c,w.x,w.y,w.w,w.h,o.ga??.55);c.restore()}
function glass(c,x,y,w,h,a=1){c.save();c.globalCompositeOperation='screen';c.globalAlpha=a;c.fillStyle='rgba(120,180,190,.07)';c.fillRect(x,y,w,h);for(const[p,q,l]of[[.08,.16,.15],[.30,.05,.10],[.66,.10,.12]]){c.fillStyle=`rgba(200,235,240,${l})`;c.beginPath();c.moveTo(x+w*(p+.22),y);c.lineTo(x+w*(p+.22+q),y);c.lineTo(x+w*(p-.12+q),y+h);c.lineTo(x+w*(p-.12),y+h);c.fill()}c.restore()}
