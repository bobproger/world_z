import { Miniflare } from "miniflare";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
const file = new URL("../worker.js",import.meta.url).pathname;
const code = await readFile(file,"utf8");
// The same pure limiter exported by the Worker can be exercised without a server runtime.
const pure = await import("data:text/javascript;base64,"+Buffer.from(code.slice(code.indexOf("const PROTOCOL"),code.indexOf("const json"))).toString("base64"));
const test = (host, bytes, prev=null, t=1)=>pure.permitMessage(host,bytes,prev,t);
assert.equal(test(false,new Uint8Array([7,1,2])).code,0);
assert.equal(test(true,new Uint8Array([0,5,1,2])).code,0);
assert.equal(test(false,new Uint8Array([4,1])).code,4002);
assert.equal(test(true,new Uint8Array([8,5,1])).code,4002);
assert.equal(test(false,new Uint8Array([7,...new Uint8Array(256)])).code,4008);
assert.equal(test(true,new Uint8Array([0,10,...new Uint8Array(4096)])).code,4008);
let budget=null; for(let i=0;i<120;i++){const r=test(false,new Uint8Array([10,1,2]),budget);assert.equal(r.code,0);budget=r.budget;}
assert.equal(test(false,new Uint8Array([10,1,2]),budget,1001).code,0);
console.log("Pure relay limits: PASS");
const mf = new Miniflare({modules:true,script:code,compatibilityDate:"2026-05-01",durableObjects:{ROOM:{className:"Room",useSQLite:true}},logLevel:0});
try {
 const root=await (await mf.dispatchFetch("http://local/")).json();
 assert.equal(root.relay,"live-v3");
 const err=await mf.dispatchFetch("http://local/rooms/new?role=guest&v=1",{headers:{Upgrade:"websocket"}});
 assert.equal(err.status,400);
 const r=await mf.dispatchFetch("http://local/selftest");
 const j=await r.json();assert.equal(j.ok,true,JSON.stringify(j));console.log("Actual Durable Object selftest:",JSON.stringify(j));
 // Check live room admission/unknown packet close; collect hello before send.
 const hostRes=await mf.dispatchFetch("http://local/rooms/new?role=host&v=1",{headers:{Upgrade:"websocket"}});
 const host=hostRes.webSocket;host.accept();
 const next=(ws,type)=>new Promise((resolve,reject)=>{let timer=setTimeout(()=>reject(Error("wait "+type)),3000);ws.addEventListener(type,e=>{clearTimeout(timer);resolve(e)},{once:true})});
 const hello=JSON.parse((await next(host,"message")).data);
 const guestRes=await mf.dispatchFetch("http://local/rooms/"+hello.id+"?role=guest&v=1",{headers:{Upgrade:"websocket"}});
 const guest=guestRes.webSocket;guest.accept(); await next(guest,"message");
 const closed=next(guest,"close");guest.send(new Uint8Array([4,0,1]));assert.equal((await closed).code,4002);
 console.log("Invalid direction packet rejected: PASS");
 // Возвращения с одного телефона не занимают новых мест, а наплыв после заминки не рвёт связь.
 let last;
 for(let i=0;i<6;i++) {
  last=(await mf.dispatchFetch("http://local/rooms/"+hello.id+"?role=guest&v=1&dev=phone-1",{headers:{Upgrade:"websocket"}})).webSocket;last.accept();
  const e=await next(last,"message");assert.equal(JSON.parse(e.data).n,1,"прежнее место");
 }
 let got=0,shut=0;host.addEventListener("message",e=>{if(typeof e.data!=="string")got++});last.addEventListener("close",()=>shut++);
 for(let i=0;i<400;i++) last.send(new Uint8Array([7,i&127]));
 await new Promise(r=>setTimeout(r,700));assert.equal(got,400);assert.equal(shut,0);
 console.log("Six returns keep one seat, burst of 400 delivered: PASS");
 host.close(1000);
} finally {await mf.dispose();}
