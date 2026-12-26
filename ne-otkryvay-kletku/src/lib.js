'use strict';
const W=1080,H=1920,TAU=Math.PI*2;
const clamp=(v,a=0,b=1)=>v<a?a:v>b?b:v, lerp=(a,b,t)=>a+(b-a)*t;
const ss=(a,b,x)=>{x=clamp((x-a)/(b-a));return x*x*(3-2*x)};
const eio=t=>{t=clamp(t);return t<.5?4*t*t*t:1-Math.pow(-2*t+2,3)/2};
const eo=t=>1-Math.pow(1-clamp(t),3);
const back=t=>{t=clamp(t);const c=1.9;return 1+(c+1)*Math.pow(t-1,3)+c*Math.pow(t-1,2)};
function rng(s){return()=>{s|=0;s=s+0x6D2B79F5|0;let t=Math.imul(s^s>>>15,1|s);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296}}
const h1=n=>{const s=Math.sin(n*127.1+311.7)*43758.5453;return s-Math.floor(s)};
const vn=x=>{const i=Math.floor(x),f=x-i,u=f*f*(3-2*f);return lerp(h1(i),h1(i+1),u)*2-1}; // smooth noise -1..1
const mk=(w,h)=>{const c=document.createElement('canvas');c.width=w;c.height=h;return c};
const OL='#0a0b10';
const path=s=>new Path2D(s);
function fs(c,p,fill,o={}){ // fill, inner shade, stroke
  if(typeof p==='string')p=path(p);
  c.fillStyle=fill;c.fill(p);
  if(o.sh){c.save();c.clip(p);for(const [q,col] of o.sh){c.fillStyle=col;c.fill(typeof q==='string'?path(q):q)}c.restore()}
  if(o.ol!==0){c.lineWidth=o.ol||8;c.strokeStyle=o.oc||OL;c.lineJoin='round';c.lineCap='round';c.stroke(p)}
}
function ln(c,s,col=OL,w=5){c.strokeStyle=col;c.lineWidth=w;c.lineCap='round';c.lineJoin='round';c.stroke(typeof s==='string'?path(s):s)}
function rr(c,x,y,w,h,r,fill,ol=0,oc=OL){c.beginPath();c.roundRect(x,y,w,h,r);if(fill){c.fillStyle=fill;c.fill()}if(ol){c.lineWidth=ol;c.strokeStyle=oc;c.stroke()}}
function el(c,x,y,rx,ry,fill,ol=0,rot=0,oc=OL){c.beginPath();c.ellipse(x,y,Math.max(.1,rx),Math.max(.1,ry),rot,0,TAU);if(fill){c.fillStyle=fill;c.fill()}if(ol){c.lineWidth=ol;c.strokeStyle=oc;c.stroke()}}
function lg(c,x0,y0,x1,y1,...st){const g=c.createLinearGradient(x0,y0,x1,y1);st.forEach((s,i)=>Array.isArray(s)?g.addColorStop(s[0],s[1]):g.addColorStop(i/(st.length-1),s));return g}
function rg(c,x,y,r0,r1,...st){const g=c.createRadialGradient(x,y,r0,x,y,r1);st.forEach((s,i)=>Array.isArray(s)?g.addColorStop(s[0],s[1]):g.addColorStop(i/(st.length-1),s));return g}
function glow(c,x,y,r,col,a=1){c.save();c.globalCompositeOperation='lighter';c.globalAlpha*=a;c.fillStyle=rg(c,x,y,0,r,col,'rgba(0,0,0,0)');c.fillRect(x-r,y-r,2*r,2*r);c.restore()}
function txt(c,s,x,y,size,font,col,al='center',ls=0){s=tr(s);c.font=`${font.w||400} ${size}px "${font.f}"`;c.textAlign=al;c.textBaseline='middle';c.letterSpacing=ls+'px';c.fillStyle=col;c.fillText(s,x,y);c.letterSpacing='0px'}
const F={cap:{f:'Montserrat',w:900},sign:{f:'Russo One'},mono:{f:'JetBrains Mono',w:700},mono8:{f:'JetBrains Mono',w:800},ttl:{f:'Rubik Distressed'},gl:{f:'Rubik Glitch'},r8:{f:'Rubik',w:800}};
function hazard(c,x,y,w,h,st=60,a='#e0a21b',b='#17181c'){c.save();c.beginPath();c.rect(x,y,w,h);c.clip();c.fillStyle=a;c.fillRect(x,y,w,h);c.fillStyle=b;for(let i=x-h-st*2;i<x+w+st;i+=st*2){c.beginPath();c.moveTo(i,y+h);c.lineTo(i+st,y+h);c.lineTo(i+st+h,y);c.lineTo(i+h,y);c.fill()}c.restore()}
// baked textures
const TEX={};
function bakeNoise(){const g=mk(512,512),c=g.getContext('2d'),d=c.createImageData(512,512),r=rng(7);for(let i=0;i<d.data.length;i+=4){const v=r()*255;d.data[i]=d.data[i+1]=d.data[i+2]=v;d.data[i+3]=255}c.putImageData(d,0,0);TEX.grain=g;
  const s=mk(1024,1024),k=s.getContext('2d');k.fillStyle='#808080';k.fillRect(0,0,1024,1024);const q=rng(11);for(let i=0;i<420;i++){const x=q()*1024,y=q()*1024,R=30+q()*170,l=q()>.5;const col=l?'255,255,255':'0,0,0';const G=k.createRadialGradient(x,y,0,x,y,R);G.addColorStop(0,`rgba(${col},${.05+q()*.09})`);G.addColorStop(1,`rgba(${col},0)`);k.fillStyle=G;for(const ox of[-1024,0,1024])for(const oy of[-1024,0,1024]){k.setTransform(1,0,0,1,ox,oy);k.fillRect(x-R,y-R,2*R,2*R)}k.setTransform(1,0,0,1,0,0)}
  for(let i=0;i<60;i++){k.strokeStyle=`rgba(${q()>.5?'255,255,255':'0,0,0'},${.08+q()*.12})`;k.lineWidth=1+q()*2;k.beginPath();const x=q()*1024,y=q()*1024,a=q()*TAU,l=20+q()*90;k.moveTo(x,y);k.lineTo(x+Math.cos(a)*l,y+Math.sin(a)*l);k.stroke()}
  TEX.grunge=s}
function grunge(c,x,y,w,h,a=.5,sc=1.4){c.save();c.beginPath();c.rect(x,y,w,h);c.clip();c.globalCompositeOperation='overlay';c.globalAlpha=a;c.translate(x,y);c.scale(sc,sc);c.fillStyle=c.createPattern(TEX.grunge,'repeat');c.fillRect(0,0,w/sc,h/sc);c.restore()}
const _L=[];let _d=0;
function layer(ctx,fn,fx={}){ // offscreen with tint and rim light
  if(!_L[_d])_L[_d]=[mk(W,H),mk(W,H)];const [A,B]=_L[_d];_d++;
  const w=ctx.canvas.width,h=ctx.canvas.height;if(A.width!==w||A.height!==h){A.width=B.width=w;A.height=B.height=h}
  const a=A.getContext('2d'),b=B.getContext('2d');a.setTransform(1,0,0,1,0,0);a.globalCompositeOperation='source-over';a.globalAlpha=1;a.clearRect(0,0,w,h);a.setTransform(ctx.getTransform());
  a.save();fn(a);a.restore();a.setTransform(1,0,0,1,0,0);
  if(fx.tint){a.save();a.globalCompositeOperation='multiply';const t=mk2(w,h),tc=t.getContext('2d');tc.globalCompositeOperation='source-over';tc.clearRect(0,0,w,h);tc.drawImage(A,0,0);tc.globalCompositeOperation='source-in';tc.fillStyle=typeof fx.tint==='function'?fx.tint(tc):fx.tint;tc.fillRect(0,0,w,h);a.drawImage(t,0,0);a.restore()}
  for(const r of fx.rim||[]){b.globalCompositeOperation='source-over';b.clearRect(0,0,w,h);if(r.bl)b.filter='none';b.drawImage(A,0,0);b.globalCompositeOperation='destination-out';b.filter=r.bl?`blur(${r.bl}px)`:'none';b.drawImage(A,-r.dx,-r.dy);b.filter='none';b.globalCompositeOperation='source-in';b.fillStyle=r.col;b.fillRect(0,0,w,h);a.save();a.globalCompositeOperation='screen';a.globalAlpha=r.a??1;a.drawImage(B,0,0);a.restore()}
  ctx.save();ctx.setTransform(1,0,0,1,0,0);if(fx.blur)ctx.filter=`blur(${fx.blur}px)`;ctx.globalAlpha=fx.a??1;ctx.drawImage(A,0,0);ctx.restore();_d--}
let _t;function mk2(w,h){if(!_t||_t.width!==w||_t.height!==h)_t=mk(w,h);return _t}
function ik(ax,ay,tx,ty,l1,l2,dir){let dx=tx-ax,dy=ty-ay,d=Math.hypot(dx,dy)||1;const m=(l1+l2)*.999;if(d>m){dx*=m/d;dy*=m/d;d=m}const a=Math.atan2(dy,dx),q=Math.acos(clamp((l1*l1+d*d-l2*l2)/(2*l1*d),-1,1))*dir;return{ex:ax+Math.cos(a+q)*l1,ey:ay+Math.sin(a+q)*l1,hx:ax+dx,hy:ay+dy}}
function limb(c,ax,ay,ex,ey,hx,hy,w0,w1,fill,o={}){ // tapered bent limb = union of discs
  const len=Math.hypot(ex-ax,ey-ay)+Math.hypot(hx-ex,hy-ey),N=Math.max(14,Math.min(130,Math.ceil(len/Math.max(2.2,Math.min(w0,w1)*.06)))),k=o.k??.62,pts=[];
  for(let i=0;i<=N;i++){const t=i/N,u=1-t,bx=u*u*ax+2*u*t*ex+t*t*hx,by=u*u*ay+2*u*t*ey+t*t*hy,px=t<.5?lerp(ax,ex,t*2):lerp(ex,hx,t*2-1),py=t<.5?lerp(ay,ey,t*2):lerp(ey,hy,t*2-1);pts.push([lerp(bx,px,k),lerp(by,py,k),lerp(w0,w1,t)/2])}
  const disc=(g,col,off)=>{c.fillStyle=col;c.beginPath();for(const p of pts){const r=Math.max(.5,g(p[2]));c.moveTo(p[0]+off*p[2]+r,p[1]+Math.abs(off)*p[2]*.3);c.arc(p[0]+off*p[2],p[1]+Math.abs(off)*p[2]*.3,r,0,TAU)}c.fill('nonzero')};
  const w=o.ol??8;if(w)disc(r=>r+w/2,o.oc||OL,0);disc(r=>r-w/2,fill,0);if(o.sh)disc(r=>(r-w/2)*.52,o.sh,(o.so??1)*.36)}
