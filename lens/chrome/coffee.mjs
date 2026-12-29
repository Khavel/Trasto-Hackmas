// Make a completely offline merchant preview. A separate loopback fixture
// allows a real anonymous GET in QA without any Chrome extension install.
import { readFileSync, writeFileSync, mkdirSync, copyFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

const data=name=>readFileSync(new URL(name,import.meta.url));
const read=name=>data(name).toString('utf8').replace(/\r\n/g,'\n').trimEnd();
const asset=(name,type)=>'data:'+type+';base64,'+data(name).toString('base64');
const hash=value=>createHash('sha256').update(value).digest('base64');
const font=name=>'../../showcase/fonts/'+name+'/';
const ico=data('../../src/Trasto.Pet/Trasto.ico');
let icon;
for(let i=0;i<ico.readUInt16LE(4);i++){
  const slot=6+16*i;
  if(ico[slot]!==128)continue;
  const start=ico.readUInt32LE(slot+12);
  icon='data:image/png;base64,'+ico.subarray(start,start+ico.readUInt32LE(slot+8)).toString('base64');
}
assert(icon);
const modules=['../prices.mjs','../routes.mjs','../calendar.mjs','../public.mjs','../shops.mjs',
  '../match.mjs','../offer.mjs','../follow.mjs','clause.mjs','nudge.mjs','coffee.js'];
const code=modules.map(read).join('\n').replace(/^import .*?;\n/gm,'').replace(/^export /gm,'');
const css=read('coffee.css')
  .replace('%%DISPLAY%%',asset(font('bricolage-grotesque')+'latin.woff2','font/woff2'))
  .replace('%%BODY%%',asset(font('nunito-sans')+'latin.woff2','font/woff2'));
const credits=('Fictional product photograph and Trasto artwork generated with OpenAI image tools.\n\n'+
  ['bricolage-grotesque','nunito-sans'].map(name=>read(font(name)+'OFL.txt')).join('\n\n'))
  .replaceAll('\r\n','\n');
const base=new URL('../../artifacts/showcase/',import.meta.url);

export function buildCoffee(local=false,site=false){
  if(local&&site)throw Error('Local network tests stay out of the web root.');
  const adapter=local?
    'async function sampleDocument(options){\n'+
    '  if(location.hostname!=="127.0.0.1")throw Error("loopback only");\n'+
    '  const doc=await fetch("/review/renewal-terms",options);\n'+
    '  if(doc.url!==location.origin+"/review/renewal-terms"||doc.type!=="basic")throw Error("destination");\n'+
    '  return doc;\n}':
    'function sampleDocument(options,text){return new Response(text,{headers:{"content-type":"text/plain; charset=utf-8"}});}';
  const js=['(()=>{','"use strict";','const petIcon='+JSON.stringify(icon)+';',adapter,code,'get("credits").textContent='+JSON.stringify(credits).replaceAll('<','\\u003c')+';','})();'].join('\n');
  const skin=site?read('coffee.css')
    .replace('%%DISPLAY%%','fonts/bricolage-grotesque/latin.woff2')
    .replace('%%BODY%%','fonts/nunito-sans/latin.woff2'):css;
  const csp="default-src 'none'; script-src 'sha256-"+hash(js)+"'; style-src 'sha256-"+hash(skin)+
    "'; connect-src '"+(local?'self':'none')+"'; base-uri 'none'; img-src 'self' data:; font-src 'self' data:; form-action 'none'; object-src 'none'";
  const replacements={JS:js,ICON:icon,CSS:skin,CSP:csp,PHOTO:site?'art/midnight.png':asset('midnight.png','image/png'),
    MODE:local?'Local test · One sample document':'Offline preview · No installation',
    HOW:local?'The test reads a document served on this computer.':'The sample renewal document is built into this page.'};
  let page=read('coffee.html').replace(/%%([A-Z]+)%%/gu,(_,key)=>{
    assert(Object.hasOwn(replacements,key),key);
    return replacements[key];
  })+'\n';
  assert(!page.includes('%%'));
  assert(!/<\/script/iu.test(js));
  assert(!/innerHTML|\beval\(|\.cookie\b|localStorage|sendBeacon|XMLHttpRequest|<iframe|<form\b/iu.test(page));
  if(!local)assert(!/\bfetch\(|\bhttps?:\/\/127\./iu.test(js));
  if(site){
    mkdirSync(new URL('web/art/',base),{recursive:true});
    copyFileSync(new URL('midnight.png',import.meta.url),new URL('web/art/midnight.png',base));
    page=page.replace('<span><b>Trasto</b> <span> /  Sample shop</span></span>',
      '<a id="lab" href="lens.html">← Trasto  /  Price breakdown</a>');
  }
  const filename=site?'web/coffee.html':local?'store-review.html':'Trasto-Coffee.html';
  mkdirSync(base,{recursive:true});
  writeFileSync(new URL(filename,base),page);
  console.log(filename,Buffer.byteLength(page),'bytes');
}
if(import.meta.main)buildCoffee(process.argv.includes('--loopback'));
