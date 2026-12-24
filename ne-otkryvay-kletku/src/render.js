const{chromium}=require('playwright'),{spawn}=require('child_process');
const[,,out,a,b,fps_,i,n]=process.argv;const fps=+fps_,F0=Math.round(+a*fps),F1=Math.round(+b*fps),k=+i,m=+n,s=F0+Math.floor((F1-F0)*k/m),e=F0+Math.floor((F1-F0)*(k+1)/m);
(async()=>{const br=await chromium.launch();const p=await br.newPage({viewport:{width:1080,height:1920}});p.on('pageerror',x=>console.log('ERR',x.message));await p.goto('file://'+__dirname+'/index.html');await p.evaluate(()=>init());
const ff=spawn('ffmpeg',['-v','error','-y','-f','image2pipe','-c:v','mjpeg','-r',String(fps),'-i','-','-c:v','libx264','-preset','medium','-threads','2','-crf',process.env.CRF||'16','-pix_fmt','yuv420p','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-vf','eq=gamma=1.24:contrast=1.03:saturation=1.10,scale=out_color_matrix=bt709:out_range=tv,format=yuv420p',`${out}_${k}.mp4`],{stdio:['pipe','inherit','inherit']});
for(let f=s;f<e;f++){const d=await p.evaluate(t=>still(t),(f+.001)/fps);if(!ff.stdin.write(Buffer.from(d.split(',')[1],'base64')))await new Promise(r=>ff.stdin.once('drain',r))}
ff.stdin.end();await new Promise(r=>ff.on('close',r));await br.close();console.log('part',k,s,e)})()
