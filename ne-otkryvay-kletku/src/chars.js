'use strict';
const SK='#e9b48f',SKs='#c98a68';
const SPEC={
 sci:{skin:'#edbd98',skS:'#cf9270',hair:'#7a3f22',hairS:'#4f2614',hairH:'#a35c33',iris:'#3f7f6d',trous:'#39424f',trS:'#262d38',shoe:'#7a4a2b',coat:'#eef1f6',coatS:'#b9c3d6',shirt:'#2f7f86',shS:'#1f5a63',glasses:1},
 boss:{skin:'#d9a988',skS:'#ad7758',hair:'#23262e',hairS:'#121419',hairH:'#8d95a3',iris:'#7b8794',trous:'#20232c',trS:'#14161d',shoe:'#0f1014',coat:'#2b303d',coatS:'#191c26',shirt:'#e6e8ee',shS:'#b4bccb',old:1}
};
function hand(c,x,y,a,kind,s,flip,skin,skS){ // a = direction of fingers
  c.save();c.translate(x,y);c.rotate(a-Math.PI/2);c.scale(s*(flip?-1:1),s); // fingers along +y
  const D=(pts,w,col,ow)=>{c.lineCap='round';c.lineJoin='round';c.beginPath();c.moveTo(pts[0],pts[1]);for(let i=2;i<pts.length;i+=2)c.lineTo(pts[i],pts[i+1]);c.lineWidth=w+(ow||0);c.strokeStyle=ow?OL:col;c.stroke()};
  let f,th;
  if(kind==='flat'){f=[[-20,22,-30,68],[-7,26,-10,80],[7,26,10,78],[20,22,28,66]];th=[-24,6,-50,24]}
  else if(kind==='point'){f=[[-14,24,-14,82],[0,24,2,38,-2,24],[11,22,13,34,9,22],[21,18,22,28,18,16]];th=[-20,6,-30,30]}
  else if(kind==='fist'){f=[[-17,22,-18,34],[-5,24,-5,37],[8,24,8,36],[19,20,19,31]];th=[-22,8,-8,30]}
  else{f=[[-17,22,-20,54],[-5,26,-6,62],[8,25,7,60],[19,20,19,50]];th=[-22,4,-32,34]}
  const w=[15,16,16,14];
  f.forEach((p,i)=>D(p,w[i],0,13));D(th,16,0,13);c.beginPath();c.ellipse(0,6,27,27,0,0,TAU);c.lineWidth=13;c.strokeStyle=OL;c.stroke();
  f.forEach((p,i)=>D(p,w[i],skin));
  c.fillStyle=skin;c.beginPath();c.ellipse(0,6,27,27,0,0,TAU);c.fill();D(th,16,skin);
  c.strokeStyle=skS;c.lineWidth=3.2;for(const x of[-11,2,14]){c.beginPath();c.moveTo(x,24);c.lineTo(x+(kind==='flat'?x*.35:0),kind==='fist'?36:44);c.stroke()}
  c.beginPath();c.moveTo(-14,10);c.lineTo(-24,16);c.stroke();c.restore()}

function eye(c,x,y,p,sp,side){ // side -1 left
  const o=clamp(1-(p.blink||0)),rx=22,ry=17.5*(p.wide||1)*(sp.old?.8:1);
  c.save();c.beginPath();c.ellipse(x,y,rx,ry,0,0,TAU);c.fillStyle='#f7f8fb';c.fill();c.clip();
  c.fillStyle='rgba(90,105,140,.35)';c.fillRect(x-rx,y-ry-2,2*rx,ry*.75);
  const ix=x+(p.lx||0)*10,iy=y+(p.ly||0)*7,ir=p.wide>1.15?9.5:11.5;
  el(c,ix,iy,ir,ir,sp.iris,2.5);el(c,ix,iy,p.wide>1.15?3.6:5.5,p.wide>1.15?3.6:5.5,'#0b0c10');el(c,ix-4,iy-4.5,3.4,3.4,'#fff');
  if(p.glint)el(c,ix+4,iy+4,2.4,2.4,p.glint);
  // lids
  const top=lerp(ry*2.1,sp.old?5:0,o);c.fillStyle=sp.skin;c.fillRect(x-rx-2,y-ry-3,rx*2+4,top+ (p.squint||0)*9);
  c.fillStyle=sp.skS;c.globalAlpha=.55;c.fillRect(x-rx-2,y-ry-3+top+(p.squint||0)*9-4,rx*2+4,4);c.globalAlpha=1;c.restore();
  const ty=lerp(y+ry*.75,y-ry+(sp.old?5:0)+(p.squint||0)*9,o),b=lerp(5,-7+(sp.old?5:0),o);
  c.lineCap='round';c.strokeStyle=OL;c.lineWidth=6;c.beginPath();c.moveTo(x-rx-2,lerp(y+4,y+1,o));c.quadraticCurveTo(x,ty+b,x+rx+2,lerp(y+4,y+1,o));c.stroke();
  if(o>.3){c.lineWidth=2.6;c.strokeStyle=sp.skS;c.beginPath();c.moveTo(x-rx+4,y+ry*.8);c.quadraticCurveTo(x,y+ry+5,x+rx-4,y+ry*.8);c.stroke()}}

function mouth(c,x,y,p,sp){const m=clamp(p.mouth||0),w=lerp(27,p.round?15:25,m)*(p.mw||1),sm=(p.smile||0)*10;
  if(m<.08){c.strokeStyle=OL;c.lineWidth=5.5;c.lineCap='round';c.beginPath();c.moveTo(x-w,y-sm+(p.frown||0)*7);c.quadraticCurveTo(x,y+sm*.9-(p.frown||0)*5,x+w,y-sm*(p.smirk?1.9:1)+(p.frown||0)*7);c.stroke();c.strokeStyle=sp.skS;c.lineWidth=3.5;c.beginPath();c.moveTo(x-10,y+15);c.quadraticCurveTo(x,y+19,x+10,y+15);c.stroke();return}
  if(p.round){const rw=lerp(11,19,m),rh=lerp(6,27,m),yy=y+4;c.save();c.beginPath();c.ellipse(x,yy,rw,rh,0,0,TAU);c.fillStyle='#4a1016';c.fill();c.clip();c.fillStyle='#c4545a';c.beginPath();c.ellipse(x,yy+rh*.9,rw*.8,rh*.5,0,0,TAU);c.fill();c.fillStyle='#f4f4f2';c.fillRect(x-rw,yy-rh-4,2*rw,rh*.32+4);c.restore();c.lineWidth=5.5;c.strokeStyle=OL;c.beginPath();c.ellipse(x,yy,rw,rh,0,0,TAU);c.stroke();return}
  const h=lerp(5,27,m);const P=new Path2D();P.moveTo(x-w,y-2);P.quadraticCurveTo(x,y-h*.55-3,x+w,y-2);P.quadraticCurveTo(x+w*.8,y+h,x,y+h+2);P.quadraticCurveTo(x-w*.8,y+h,x-w,y-2);P.closePath();
  c.fillStyle='#4a1016';c.fill(P);c.save();c.clip(P);c.fillStyle='#c4545a';c.beginPath();c.ellipse(x,y+h*1.05,w*.62,h*.5,0,0,TAU);c.fill();c.fillStyle='#f4f4f2';c.fillRect(x-w,y-h*.6-4,2*w,h*.36+6);c.restore();c.lineWidth=5.5;c.strokeStyle=OL;c.stroke(P)}

function headFront(c,sp,p){ // origin face center
  const lx=(p.hx??(p.lx||0)*.5)*17,ly=(p.hy||0)*10;
  if(sp===SPEC.sci){fs(c,'M-92,20 C-118,-60 -104,-150 -20,-160 C70,-172 118,-110 100,30 C96,60 60,70 0,70 C-60,70 -88,60 -92,20Z',sp.hairS)}
  for(const s of[-1,1]){const ex=s*92-lx*.55;el(c,ex,12,17,26,sp.skin,8);c.strokeStyle=sp.skS;c.lineWidth=4;c.beginPath();c.arc(ex,12,9,s>0?-1.4:1.7,s>0?1.4:4.6);c.stroke()}
  const face=sp.old?'M-90,-40 C-94,40 -84,82 -58,112 C-36,134 36,134 58,112 C84,82 94,40 90,-40 C90,-108 52,-132 0,-132 C-52,-132 -90,-108 -90,-40Z':'M-90,-34 C-92,46 -70,92 -34,116 C-14,128 14,128 34,116 C70,92 92,46 90,-34 C90,-106 52,-130 0,-130 C-52,-130 -90,-106 -90,-34Z';
  fs(c,face,sp.skin,{sh:[['M40,-140 C76,-60 74,60 18,140 L120,140 L120,-140Z',sp.skS+'88'],['M-60,-60 C-30,-84 40,-84 74,-52 L90,-140 L-90,-140Z',sp.skS+'77']]});
  if(!sp.old){c.fillStyle='rgba(230,110,90,.22)';for(const s of[-1,1]){c.beginPath();c.ellipse(s*52+lx,40+ly,18,11,0,0,TAU);c.fill()}}
  c.save();c.translate(lx,ly);
  if(sp.old){c.strokeStyle=sp.skS;c.lineWidth=4;c.lineCap='round';for(const s of[-1,1]){c.beginPath();c.moveTo(s*30,36);c.quadraticCurveTo(s*46,52,s*44,76);c.stroke();c.beginPath();c.moveTo(s*24,24);c.quadraticCurveTo(s*42,33,s*62,22);c.stroke();}
    c.beginPath();c.moveTo(-34,-74);c.quadraticCurveTo(0,-80,34,-74);c.moveTo(-26,-88);c.quadraticCurveTo(0,-93,26,-88);c.moveTo(-6,-48);c.lineTo(-8,-34);c.moveTo(6,-48);c.lineTo(8,-34);c.stroke();
    c.strokeStyle='#a5614c';c.lineWidth=5;c.beginPath();c.moveTo(50,-62);c.lineTo(60,-6);c.lineTo(58,46);c.stroke();}
  eye(c,-39,0,p,sp,-1);eye(c,39,0,p,sp,1);
  // brows
  const br=(p.brow||0)*-13,ba=(p.ang||0)*13;c.strokeStyle=sp.old?'#2a2d35':sp.hairS;c.lineWidth=sp.old?13:10.5;c.lineCap='round';
  for(const s of[-1,1]){c.beginPath();c.moveTo(s*15,-31+br+ba);c.quadraticCurveTo(s*38,-44+br+ba*.1,s*64,-31+br-ba*.7);c.stroke()}
  // nose
  c.strokeStyle=sp.skS;c.lineWidth=6;c.beginPath();c.moveTo(4+lx*.2,6);c.quadraticCurveTo(16+lx*.3,30,10+lx*.3,36);c.quadraticCurveTo(0,43,-10+lx*.2,36);c.stroke();
  // goatee
  if(sp.old){fs(c,'M-30,92 C-36,66 -28,56 0,55 C28,56 36,66 30,92 C22,128 -22,128 -30,92Z','#5a606c',{sh:[['M4,50 L50,50 L40,130 L6,130Z','#3c414c']],ol:5});el(c,0,76,25,11,sp.skin)}
  mouth(c,0,sp.old?77:70,p,sp);
  if(sp.glasses){const g=p.glass||0;for(const s of[-1,1]){c.beginPath();c.arc(s*40,1,31,0,TAU);c.fillStyle=`rgba(190,235,240,${.10+.0*g})`;c.fill();if(p.glassFn){c.save();c.clip();p.glassFn(c,s*40,1,s);c.restore()}c.lineWidth=6.5;c.strokeStyle='#15171d';c.beginPath();c.arc(s*40,1,31,0,TAU);c.stroke();c.strokeStyle='rgba(255,255,255,.55)';c.lineWidth=4;c.beginPath();c.arc(s*40,1,23,-2.6,-1.9);c.stroke()}
    ln(c,'M-10,-3 Q0,-10 10,-3','#15171d',6.5);ln(c,'M-71,-4 L-88,-8 M71,-4 L88,-8','#15171d',6)}
  c.restore();
  // hair front
  const w=(p.hairw||0);
  if(sp===SPEC.sci){fs(c,`M-96,8 C-112,-60 -108,-118 -70,-142 C-66,-168 -30,${-186+w} -8,-168 C10,${-196-w} 60,-186 62,-160 C104,-150 116,-80 96,8 C92,-24 88,-44 78,-62 C70,-54 60,-60 56,-82 C44,-52 14,-46 4,-78 C-4,-54 -34,-40 -46,-76 C-54,-50 -78,-46 -84,-40 C-92,-26 -94,-10 -96,8Z`,sp.hair,{sh:[['M30,-190 C60,-150 60,-110 54,-80 L110,20 L130,-190Z',sp.hairS+'99']]});
    ln(c,'M-60,-126 C-40,-146 -20,-148 -4,-140 M14,-142 C30,-156 44,-152 52,-140 M-78,-92 C-74,-108 -68,-114 -60,-116',sp.hairH,6)}
  else{fs(c,'M-94,4 C-104,-60 -100,-126 -56,-150 C-20,-170 30,-170 60,-148 C102,-122 104,-60 94,4 C90,-20 88,-44 80,-62 C70,-92 40,-104 14,-98 L0,-84 L-14,-98 C-40,-104 -70,-92 -80,-62 C-88,-44 -90,-20 -94,4Z',sp.hair,{sh:[['M-110,20 L-110,-90 L-84,-96 C-92,-60 -88,-30 -90,20Z','#7f8794'],['M110,20 L110,-90 L84,-96 C92,-60 88,-30 90,20Z','#666d7a']]});ln(c,'M-52,-122 C-30,-140 -10,-142 2,-138 M20,-140 C40,-138 54,-128 62,-116','#4a505d',6)}
}
function headBack(c,sp,p){for(const s of[-1,1]){el(c,s*92,12,15,25,sp.skin,8)}
  fs(c,'M-94,10 C-112,-60 -108,-118 -70,-142 C-66,-168 -30,-184 -8,-168 C10,-194 60,-186 62,-160 C104,-150 116,-80 94,10 C92,60 70,92 52,96 C40,116 20,96 6,112 C-10,98 -26,116 -44,98 C-70,92 -90,60 -94,10Z',sp.hair,{sh:[['M30,-190 C70,-120 60,20 20,130 L130,130 L130,-190Z',sp.hairS+'aa']]});
  ln(c,'M-60,-110 C-50,-60 -60,0 -48,60 M-20,-130 C-10,-70 -20,10 -10,70 M24,-130 C34,-60 26,20 30,64 M-70,-60 C-74,-20 -70,10 -66,30',sp.hairS,6);ln(c,'M-56,-124 C-40,-144 -20,-148 -4,-140',sp.hairH,6)}

// feet origin, height ~1000. p:{lx,ly,mouth,blink,brow,ang,tilt,lean,armL:{x,y,k,a,d},armR, back, walk, br}
function person(c,name,p={}){const sp=SPEC[name],b=(p.br||0)*4,lean=p.lean||0,sci=name==='sci';
  // legs
  const legs=[[-1,p.fl||[-46,0]],[1,p.fr||[46,0]]];
  for(const[s,f]of legs){const hx=s*42,hy=-400+b*.3;const k=ik(hx,hy,f[0],f[1]-34,186,182,s*(p.kd||-1)*.9);
    limb(c,hx,hy,k.ex,k.ey,k.hx,k.hy+2,86,66,sp.trous,{sh:sp.trS});const a=f[2]||0;c.save();c.translate(f[0],f[1]);c.rotate(a);fs(c,`M${-30},-34 L${26},-34 C${34+s*4},-26 ${46+(s>0?8:0)},-10 ${44+(s>0?8:0)},2 L${-44-(s<0?8:0)},2 C${-46-(s<0?8:0)},-10 ${-38},-26 -30,-34Z`,sp.shoe);c.restore();
    }
  c.save();c.translate(0,-400);c.rotate(lean);c.translate(0,400+b);
  const A=(s,a)=>{ // arm
    a=a||{};const sx=s*106,sy=-682,t=ik(sx,sy,a.x??s*150,a.y??-372,172,160,a.d??-s);const ang=a.a??Math.atan2(t.hy-t.ey,t.hx-t.ex);
    const hc=[t.hx+Math.cos(ang)*18,t.hy+Math.sin(ang)*18];if(a.under)hand(c,...hc,ang,a.k,1.02,a.f??(s<0),sp.skin,sp.skS);
    limb(c,sx,sy,t.ex,t.ey,t.hx,t.hy,88,64,sp.coat,{sh:sp.coatS,so:.9});
    if(!sci){c.save();c.translate(t.hx,t.hy);c.rotate(Math.atan2(t.hy-t.ey,t.hx-t.ex));fs(c,'M-2,-29 L12,-28 L12,28 L-2,29Z','#e8eaf0',{ol:5});c.restore()}
    if(!a.under)hand(c,...hc,ang,a.k,1.02,a.f??(s<0),sp.skin,sp.skS);if(a.item)a.item(c,...hc,ang)};
  if(p.armL&&p.armL.behind)A(-1,p.armL);if(p.armR&&p.armR.behind)A(1,p.armR);
  if(p.back){
    fs(c,'M-34,-770 L34,-770 L40,-690 L-40,-690Z',sp.skin,{sh:[['M-40,-780 L40,-780 L40,-742 L-40,-742Z',sp.skS]]});
    fs(c,'M-58,-728 C-100,-718 -130,-694 -134,-640 L-116,-330 L-138,-250 C-60,-236 60,-236 138,-250 L116,-330 L134,-640 C130,-694 100,-718 58,-728 C30,-712 -30,-712 -58,-728Z',sp.coat,{sh:[['M40,-740 C80,-560 60,-400 70,-230 L150,-230 L150,-740Z',sp.coatS]]});
    ln(c,'M0,-560 L0,-244',sp.coatS,5);fs(c,'M-70,-470 L70,-470 L70,-438 L-70,-438Z',sp.coat,{ol:5});ln(c,'M-58,-728 C-30,-706 30,-706 58,-728',OL,7);
    A(-1,p.armL);A(1,p.armR);c.save();c.translate(p.hdx||0,-852);c.rotate(p.tilt||0);headBack(c,sp,p);c.restore()}
  else{
    // neck
    fs(c,'M-34,-780 L34,-780 L42,-690 L-42,-690Z',sp.skin,{sh:[['M-40,-790 L40,-790 L44,-722 C20,-700 -10,-712 -34,-742Z',sp.skS]]});
    if(sci){
      fs(c,'M-60,-726 L-30,-732 C-16,-704 16,-704 30,-732 L60,-726 L92,-420 L88,-360 L-88,-360 L-92,-420Z',sp.shirt,{sh:[['M20,-740 L110,-740 L110,-350 L34,-350Z',sp.shS]]});
      ln(c,'M-30,-732 C-16,-700 16,-700 30,-732',sp.shS,9);c.fillStyle='#22262f';c.fillRect(-88,-384,176,30);rr(c,-20,-386,40,32,5,'#c0a24c',4);
      fs(c,'M-88,-360 L88,-360 L80,-330 L-80,-330Z',sp.trous,{ol:0});
      const cl='M-58,-730 C-100,-718 -130,-694 -134,-640 L-116,-330 L-138,-250 C-100,-240 -60,-238 -34,-240 L-40,-430 L-46,-560 Z',cr='M58,-730 C100,-718 130,-694 134,-640 L116,-330 L138,-250 C100,-240 60,-238 34,-240 L40,-430 L46,-560 Z';
      fs(c,cl,sp.coat,{sh:[['M-60,-560 L-40,-430 L-30,-230 L-60,-230 L-66,-430Z',sp.coatS]]});fs(c,cr,sp.coat,{sh:[['M96,-730 L150,-700 L150,-230 L92,-230 L88,-450Z',sp.coatS],['M34,-240 L40,-430 L46,-560 L60,-540 L54,-240Z','#d3daea']]});
      fs(c,'M-58,-730 L-104,-648 L-78,-616 L-92,-600 L-44,-480 L-46,-560 L-34,-690Z','#fafbfe',{ol:7});fs(c,'M58,-730 L104,-648 L78,-616 L92,-600 L44,-480 L46,-560 L34,-690Z','#dfe5f0',{ol:7});
      ln(c,'M-112,-350 L-72,-340 M112,-350 L72,-340',OL,7);ln(c,'M66,-566 L110,-566 L108,-510 L68,-510Z',OL,5);ln(c,'M80,-590 L80,-548','#d04a3a',7);ln(c,'M94,-586 L94,-548','#3a6fd0',7);
      rr(c,-108,-566,50,68,6,'#fff',5);c.fillStyle='#e0a21b';c.fillRect(-105,-563,44,14);el(c,-83,-530,9,10,sp.skin);c.fillStyle='#2f7f86';c.fillRect(-95,-519,24,10);c.fillStyle='#8a93a3';c.fillRect(-98,-506,30,4);
    }else{
      fs(c,'M-46,-730 L46,-730 L30,-520 L-30,-520Z',sp.shirt,{sh:[['M10,-740 L60,-740 L40,-510 L14,-510Z',sp.shS]]});
      fs(c,'M-14,-716 L14,-716 L18,-690 L30,-540 L0,-500 L-30,-540 L-18,-690Z','#8f1d26',{sh:[['M4,-720 L40,-720 L40,-500 L2,-500Z','#5f1019']],ol:6});ln(c,'M-18,-690 L18,-690',OL,5);
      fs(c,'M-46,-730 L-16,-700 L-34,-676Z','#fff',{ol:5});fs(c,'M46,-730 L16,-700 L34,-676Z','#dfe3ea',{ol:5});
      fs(c,'M-52,-732 C-104,-716 -136,-694 -138,-636 L-116,-470 L-126,-330 C-70,-318 -30,-318 10,-322 L2,-500 Z',sp.coat,{sh:[['M-60,-600 L2,-500 L10,-320 L-30,-320 L-34,-480Z',sp.coatS]]});
      fs(c,'M52,-732 C104,-716 136,-694 138,-636 L116,-470 L126,-330 C80,-318 30,-318 -6,-322 L0,-500 Z',sp.coat,{sh:[['M92,-730 L160,-700 L150,-310 L84,-310 L84,-480Z',sp.coatS]]});
      fs(c,'M-52,-732 L-100,-650 L-74,-622 L-88,-604 L2,-496 L-28,-600Z','#3a4152',{ol:7});fs(c,'M52,-732 L100,-650 L74,-622 L88,-604 L-2,-496 L28,-600Z','#323848',{ol:7});
      el(c,2,-458,8,8,'#0f1014',4);el(c,4,-400,8,8,'#0f1014',4);ln(c,'M-104,-420 L-62,-414 M104,-420 L64,-414',OL,7);
      // pin 006
      el(c,-70,-664,11,11,'#c8a64a',4);fs(c,'M66,-586 L108,-592 L110,-576 L68,-570Z','#b9bfca',{ol:4})}
    const hd=()=>{c.save();c.translate((p.hdx||0),-852+(p.hdy||0));c.rotate(p.tilt||0);headFront(c,sp,p);c.restore()};
    if(p.armTop){hd();}
    if(!(p.armL&&p.armL.behind))A(-1,p.armL);if(!(p.armR&&p.armR.behind))A(1,p.armR);
    if(!p.armTop)hd()}
  c.restore()}
function walk(ph,st=62,lift=46){const f=o=>{const a=(ph+o)%1;return a<.5?[lerp(st,-st,a*2),0,0]:[lerp(-st,st,(a-.5)*2),-Math.sin((a-.5)*TAU)*lift,-.22*Math.sin((a-.5)*TAU)]};const a=f(0),b=f(.5);return{fl:[a[0]-14,a[1],a[2]],fr:[b[0]+14,b[1],b[2]],kd:1,br:-Math.abs(Math.sin(ph*TAU))*2.6,armL:{x:-150-Math.sin(ph*TAU)*60,y:-385},armR:{x:150-Math.sin(ph*TAU)*60,y:-385},lean:.025}}

/* ===== OBJECT 006 =====  p:{t,stand 0..1,eye,pup,lx,ly,sad,ang,grin,open,tilt,hx,hy,armL,armR,dark} */
function horn(c,s,g){c.save();c.scale(s,1);
  const seg=[[46,-100,78,-200,150,-250,32,17],[150,-250,205,-292,196,-392,18,4],[84,-190,66,-262,92,-350,19,4],[122,-234,132,-290,120,-330,14,4],[178,-276,232,-292,262,-346,13,3]];
  for(const q of seg)limb(c,q[0],q[1],q[2],q[3],q[4],q[5],q[6],q[7],'#3a3542',{ol:7,sh:'#1d1a24',so:.6,k:.2,round:0});
  ln(c,'M50,-128 L62,-124 M56,-150 L68,-148 M60,-176 L70,-178','#17141d',4);c.restore()}
function claw(c,x,y,a,s,spread,fl){c.save();c.translate(x,y);c.rotate(a-Math.PI/2);c.scale(s*(fl?-1:1),s);
  const f=[[-20,14,-44*spread-6,60,-52*spread-6,118],[-7,20,-14*spread,80,-18*spread,146],[8,20,12*spread,78,18*spread,142],[20,14,36*spread+4,56,50*spread+4,108]];
  limb(c,-18,2,-62*spread,14,-78*spread,58,20,6,'#191a24',{ol:7,round:0,k:.4});
  for(const q of f)limb(c,...q,21,4,'#1b1c27',{ol:7,round:0,k:.4,sh:'#0e0f16'});
  el(c,0,8,30,26,'#1b1c27',0);c.restore()}
function creHead(c,p){const t=p.t||0;c.save();
  horn(c,-1);horn(c,1);
  // mane tufts
  for(let i=0;i<13;i++){const a=lerp(-.15,Math.PI+.15,i/12),r=112,l=52+22*h1(i*3.3)+Math.sin(t*1.8+i*1.7)*9,x=Math.cos(a)*r*.92,y=Math.sin(a)*r+10,nx=Math.cos(a),ny=Math.sin(a);const w=Math.sin(t*1.3+i)*10;fs(c,`M${x-ny*24},${y+nx*24} Q${x+nx*l*.5+w*.4},${y+ny*l*.5} ${x+nx*l+w},${y+ny*l+14} Q${x+nx*l*.4},${y+ny*l*.4+6} ${x+ny*24},${y-nx*24}Z`,'#11121a',{ol:6})}
  const face='M0,-138 C66,-138 108,-92 104,-24 C101,44 66,112 30,142 C12,156 -12,156 -30,142 C-66,112 -101,44 -104,-24 C-108,-92 -66,-138 0,-138Z';
  fs(c,face,lg(c,0,-140,0,150,'#3b3d50','#252734','#14151d'),{sh:[['M30,-150 C84,-60 70,70 10,160 L130,160 L130,-150Z','rgba(6,6,12,.45)'],['M-18,-140 C-26,-90 -10,-60 0,-44 C10,-60 26,-90 18,-140Z','rgba(12,12,20,.55)']]});
  ln(c,'M-70,-104 L-50,-78 L-58,-60 M64,-112 L52,-92 M-88,24 L-66,34 L-60,52 M86,30 L70,44','#0c0d14',4);
  const lx=(p.hx||0)*14,ly=(p.hy||0)*10;c.translate(lx,ly);
  // sockets
  for(const s of[-1,1]){el(c,s*46,-14,43,45,'#07070c',0,s*.12)}
  ln(c,'M-9,46 L-4,56 M9,46 L4,56','#05060a',6);
  // grin
  const g=p.grin||0;if(g>.02){const o=p.open||0,w=lerp(26,82,g),up=lerp(0,34,g),y=84,h=lerp(5,16,g)+o*44;const P=new Path2D();P.moveTo(-w,y-up);P.quadraticCurveTo(0,y+up*.5,w,y-up);P.quadraticCurveTo(w*.45,y+h+up*.62,0,y+h+up*.62);P.quadraticCurveTo(-w*.45,y+h+up*.62,-w,y-up);P.closePath();
    c.fillStyle='#2a0308';c.fill(P);c.save();c.clip(P);const n=11;c.fillStyle='#efe6cf';c.strokeStyle='#5c4b3a';c.lineWidth=2.2;for(let i=0;i<n;i++){const u=(i+.5)/n*2-1,x=u*w,yt=y-up*(u*u)*1.0+(1-u*u)*up*.25,yb=y+(h+up*.62)*(1-u*u)-up*u*u,tw=w/n*1.12,L=(yb-yt)*(o>.25?.42:.56)+3;c.beginPath();c.moveTo(x-tw,yt-6);c.lineTo(x+tw,yt-6);c.lineTo(x+(h1(i)-.5)*5,yt+L);c.closePath();c.fill();c.stroke();const x2=x+w/n;c.beginPath();c.moveTo(x2-tw,yb+7);c.lineTo(x2+tw,yb+7);c.lineTo(x2+(h1(i+9)-.5)*5,yb-L*.92);c.closePath();c.fill();c.stroke()}c.restore();c.lineWidth=6;c.strokeStyle='#05060a';c.stroke(P);
    ln(c,`M${-w-4},${y-up+6} Q${-w-12},${y-up-6} ${-w-4},${y-up-16} M${w+4},${y-up+6} Q${w+12},${y-up-6} ${w+4},${y-up-16}`,'#05060a',5)}
  else{ln(c,`M-24,${88} Q0,${90-(p.sad||0)*8} 24,${88}`,'#05060a',6);if(p.open>.08){const o=p.open,rw=22+8*o,rh=5+17*o;c.save();c.beginPath();c.ellipse(0,91,rw,rh,0,0,TAU);c.fillStyle='#16030a';c.fill();c.clip();c.fillStyle='#d9cfb8';for(let i=-2;i<=2;i++){c.beginPath();c.moveTo(i*12-6,91-rh-2);c.lineTo(i*12+6,91-rh-2);c.lineTo(i*12,91-rh*.25);c.fill()}c.restore();c.lineWidth=5;c.strokeStyle='#05060a';c.beginPath();c.ellipse(0,91,rw,rh,0,0,TAU);c.stroke()}}
  // eyes
  const o=clamp(p.eye??1);if(o>.02){for(const s of[-1,1]){const x=s*46,y=-14,rx=31,ry=33*o;c.save();c.beginPath();c.ellipse(x,y,rx,ry,0,0,TAU);c.clip();c.fillStyle=rg(c,x+(p.lx||0)*6,y+(p.ly||0)*6,2,40,'#fffef0',p.ec||'#f6e9a0',p.ec2||'#c99a2a');c.fillRect(x-40,y-40,80,80);
      const pr=(p.pup??1);el(c,x+(p.lx||0)*13,y+(p.ly||0)*11,11*pr,14*pr,'#08070a');if(pr>.6)el(c,x+(p.lx||0)*13-5,y+(p.ly||0)*11-7,4.2,4.2,'#fff');
      // expressive lids
      c.fillStyle='#0b0b12';const sd=(p.sad||0),an=(p.ang||0);c.beginPath();c.moveTo(x-44,y-60);c.lineTo(x+44,y-60);const yi=y-33+sd*-4+an*30,yo=y-33+sd*24-an*2;c.lineTo(x+44,s>0?yo:yi);c.lineTo(x-44,s>0?yi:yo);c.closePath();c.fill();
      c.restore()}}
  c.restore()}
function creEyesGlow(c,p,a=1){ // additive after
  const o=clamp(p.eye??1)*a,lx=(p.hx||0)*14,ly=(p.hy||0)*10;for(const s of[-1,1]){glow(c,s*46+lx,-14+ly,150,p.gc||'rgba(255,214,110,.34)',o);glow(c,s*46+lx,-14+ly,60,'rgba(255,240,190,.30)',o)}}
function creature(c,p={}){const t=p.t||0,H=p.h||1180,cr=p.crouch||0; // head height above base
  const hx=p.x||0,hy=-H+Math.sin(t*1.4)*5,shY=hy+230,wb=lerp(165,190,cr);
  // back tendrils
  for(let i=0;i<9;i++){const s=i%2?1:-1,k=Math.floor(i/2),y0=shY+40+k*90,l=170+60*h1(i*5.1);const w=Math.sin(t*1.1+i*2.1)*40;limb(c,s*70,y0,s*(150+k*16)+w*.4,y0-30+w*.3,s*(110+l)+w,y0-60+Math.cos(t*.9+i)*46+k*26,46,3,'#0e0f16',{ol:6,round:0,k:.15})}
  // torso with ragged hem
  const P=new Path2D();P.moveTo(-40,hy+110);P.bezierCurveTo(-60,shY-60,-wb,shY-40,-wb,shY+30);P.bezierCurveTo(-wb+10,shY+240,-120-60*cr,shY+300,-lerp(130,230,cr),-70);const n=11,bw=lerp(170,270,cr);for(let i=0;i<=n;i++){const u=i/n*2-1;P.lineTo(u*bw,(i%2?-46:14)+Math.sin(t*2+i*1.9)*12);}P.lineTo(lerp(130,230,cr),-70);P.bezierCurveTo(120+60*cr,shY+300,wb-10,shY+240,wb,shY+30);P.bezierCurveTo(wb,shY-40,60,shY-60,40,hy+110);P.closePath();
  fs(c,P,lg(c,0,shY-60,0,0,'#23242f','#171821','#0b0c12'),{sh:[[`M30,${shY-120} C120,${shY+100} 60,${shY+400} 90,20 L400,20 L400,${shY-120}Z`,'rgba(4,4,9,.5)']]});
  const cy=shY+60;for(let i=0;i<4;i++){const y=cy+i*42,w=92-i*13;ln(c,`M${-w},${y-10} Q${-w*.4},${y+22} -10,${y+8} M${w},${y-10} Q${w*.4},${y+22} 10,${y+8}`,'#0a0a11',6);ln(c,`M${-w+4},${y-2} Q${-w*.4},${y+30} -12,${y+16}`,'#343648',3.5)}
  const A=(s,a)=>{if(!a)return;const sx=s*(wb-22),sy=shY+34,L=a.L||350,k=ik(sx,sy,a.x,a.y,L,L*.96,a.d??-s);const an=a.a??Math.atan2(k.hy-k.ey,k.hx-k.ex);limb(c,sx,sy,k.ex,k.ey,k.hx,k.hy,70,36,'#1b1c27',{ol:8,sh:'#0d0e15',so:.8,k:.75});claw(c,k.hx,k.hy,an,a.s||1.15,a.sp??1,s>0)};
  if(p.armBehind){A(-1,p.armL);A(1,p.armR)}
  // neck
  limb(c,0,shY-10,-6,hy+150,0,hy+90,104,70,'#1c1d28',{ol:8,sh:'#0e0f16'});
  c.save();c.translate(hx,hy);c.rotate(p.tilt||0);creHead(c,p);c.restore();
  if(!p.armBehind){A(-1,p.armL);A(1,p.armR)}
  p._head=[hx,hy]}
function creGlowAll(c,p,a){const H=p.h||1180;c.save();c.translate(p.x||0,-H+Math.sin((p.t||0)*1.4)*5);c.rotate(p.tilt||0);creEyesGlow(c,p,a);c.restore()}
