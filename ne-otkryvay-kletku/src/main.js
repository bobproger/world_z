'use strict';
const WHO={nar:['', '#ffffff','#ffd23e'],sci:['УЧЁНЫЙ','#a9d8ff','#e4f4ff'],boss:['РУКОВОДИТЕЛЬ','#ffb9a3','#ff7a5c'],cre:['ОБЪЕКТ №006','#c9f7d8','#7dffb0']};
function captions(c,T){for(const l of LINES)for(const[s,a,b]of l.caps){if(T<a||T>=b)continue;const w=WHO[l.who],t=T-a,k=lerp(.82,1,back(t/.14));
  const words=s.split(' ');let hi=false;const tk=words.map(x=>{const st=x.startsWith('*'),en=x.endsWith('*');if(st)hi=true;const r=[x.replace(/\*/g,''),hi];if(en)hi=false;return r});
  const cre_=l.who==='cre';const size=88;c.save();id(c);c.font=`900 ${size}px Montserrat`;const sp=size*.27,ws=tk.map(x=>c.measureText(x[0]).width);const lines=[[]];let x=0;tk.forEach((q,i)=>{if(x+ws[i]>880&&lines.at(-1).length){lines.push([]);x=0}lines.at(-1).push(i);x+=ws[i]+sp});
  const cy=1475;c.translate(540,cy);let fit=Math.max(...lines.map(L_=>L_.reduce((m,i)=>m+ws[i]+sp,-sp)));const z=k*Math.min(1,930/fit);c.scale(z,z);if(cre_)c.translate(vn(T*17)*2.2,vn(T*15+4)*2.2);
  lines.forEach((L_,j)=>{const tw=L_.reduce((m,i)=>m+ws[i]+sp,-sp);let px=-tw/2;const y=j*size*1.06;for(const i of L_){c.font=`900 ${size}px Montserrat`;c.textAlign='left';c.textBaseline='middle';c.lineJoin='round';c.strokeStyle='#07080c';c.lineWidth=24;c.shadowColor='rgba(0,0,0,.65)';c.shadowBlur=16;c.shadowOffsetY=7;c.strokeText(tk[i][0],px,y);c.shadowColor='transparent';c.fillStyle=tk[i][1]?w[2]:w[1];c.fillText(tk[i][0],px,y);px+=ws[i]+sp}});
  if(w[0]){c.font='400 32px "Russo One"';const q=c.measureText(tr(w[0])).width+34;rr(c,-q/2,-104,q,48,9,'rgba(8,10,14,.88)',3,w[1]);txt(c,w[0],0,-78,32,F.sign,w[1])}
  c.restore()}}
let C;
async function init(){await Promise.all(['900 40px Montserrat','400 40px "Russo One"','700 40px "JetBrains Mono"','800 40px "JetBrains Mono"','400 40px "Rubik Distressed"'].flatMap(f=>[document.fonts.load(f,'АБВ№'),document.fonts.load(f,'0123:')]));buildSets();C=document.getElementById('c').getContext('2d')}
function frame(T){const c=C;c.setTransform(1,0,0,1,0,0);c.globalAlpha=1;c.globalCompositeOperation='source-over';c.filter='none';c.fillStyle='#000';c.fillRect(0,0,W,H);
  const s=SHOTS.find(q=>T>=q[0]&&T<q[1]);const t=T-s[0];c.save();s[2](c,t,clamp(t/(s[1]-s[0])),T);c.restore();id(c);
  // grain
  c.save();c.globalCompositeOperation='overlay';c.globalAlpha=T>67.85?.03:.10;const f=Math.floor(T*30);c.translate(-h1(f)*500,-h1(f+99)*500);c.scale(1.6,1.6);c.fillStyle=c.createPattern(TEX.grain,'repeat');c.fillRect(0,0,1100,1700);c.restore();
  captions(c,T)}
window.still=T=>{frame(T);return document.getElementById('c').toDataURL('image/jpeg',.95)};
