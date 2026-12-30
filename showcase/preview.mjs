// Local review only. No directory listing, writes, telemetry or arbitrary path handling.
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';

const outside = new URL('../artifacts/showcase/',import.meta.url);
const choices = new Map([
  ['/', 'web/index.html'],
  ['/index.html','web/index.html'],
  ['/stories.html','web/stories.html'],
  ['/night-shift.mp4','web/night-shift.mp4'],
  ['/run-proof.mp4','web/run-proof.mp4'],
  ['/night-shift.vtt','web/night-shift.vtt'],
  ['/es.html','web/es.html'],
  ['/lupa.html','web/lupa.html'],
  ['/lens.html','web/lens.html'],
  ['/coffee.html','web/coffee.html'],
  ['/Trasto-Coffee.html','Trasto-Coffee.html'],
  ['/Trasto-Lupa.html','Trasto-Lupa.html'],
  ['/Trasto-Lens.html','Trasto-Lens.html'],
  ['/lens-review.html','lens-review.html'],
  ['/prueba.html','web/prueba.html'],
  ['/try.html','web/try.html'],
  ['/Trasto-Taller.html','Trasto-Taller.html'],
  ['/Trasto-Lab.html','Trasto-Lab.html'],
  ['/Trasto.html','Trasto.html'],
  ['/Trasto-ES.html','Trasto-ES.html'],
  ['/Trasto-EN.html','Trasto-EN.html'],
  ...['art/trasto-pocket.png','art/trasto-shift.png','art/workshop.png','art/midnight.png',
    'fonts/bricolage-grotesque/latin.woff2','fonts/nunito-sans/latin.woff2']
    .map(name=>['/'+name,'web/'+name])
]);
const linked=process.argv.includes('--site');
const server=createServer(async (req,res)=>{
  const requested=choices.get(req.url.split('?')[0]);
  const path=linked?(requested?.startsWith('web/')?requested.replace(/^web\//,'site/'):null):requested;
  if(!path || !['HEAD','GET'].includes(req.method) ||
     req.headers.host !== '127.0.0.1:'+server.address().port) {
    res.writeHead(404).end();
    return;
  }
  try {
    const data=await readFile(new URL(path,outside));
    const type=path.endsWith('.html')?'text/html; charset=utf-8':path.endsWith('.png')?'image/png':
      path.endsWith('.mp4')?'video/mp4':path.endsWith('.vtt')?'text/vtt; charset=utf-8':'font/woff2';
    res.writeHead(200,{'Content-Type':type,'Content-Length':data.length,'Cache-Control':'no-store',
      'X-Content-Type-Options':'nosniff','Cross-Origin-Resource-Policy':'same-origin'});
    res.end(req.method==='HEAD'?undefined:data);
  } catch {
    res.writeHead(404).end();
  }
});
server.listen(0,'127.0.0.1',()=>console.log('Trasto preview http://127.0.0.1:'+server.address().port+'/'));
setTimeout(()=>server.close(), 30*60*1000).unref();
