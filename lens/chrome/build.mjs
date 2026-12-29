// Produce an unpacked MV3 directory from an allow-list. No install or browser changes.
import { readFileSync, mkdirSync, mkdtempSync, writeFileSync } from 'node:fs';
import { join, relative, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';
import { extensionLab } from '../build.mjs';
import { siteKeys, permission } from './settings.mjs';

const root=dirname(fileURLToPath(import.meta.url));
const read=file=>readFileSync(join(root,file),'utf8').replace(/\r\n/g,'\n').trimEnd();
const embed=(files,tail='')=>['(() => {','"use strict";',...files.map(
  f=>read(f).replace(/^import .*?;\n/gm,'').replace(/^export /gm,'')),tail,'})();',''].join('\n');

export function assemble({listedOnly=false,recoverAway=false,intentOnly=false}={}){
  const dest=join(root,'../../artifacts');
  mkdirSync(dest,{recursive:true});
  const out=mkdtempSync(join(dest,'Trasto-Lens-Chrome-'));
  const save=(file,data)=>writeFileSync(join(out,file),data,{flag:'wx'});
  // The desktop icon already contains PNGs of the required sizes. Copy those
  // entries without changing pixels or introducing an image-processing tool.
  const ico=readFileSync(join(root,'../../src/Trasto.Pet/Trasto.ico'));
  assert.equal(ico.readUInt16LE(2),1);
  const sizes=[16,24,32,48,128],icons={};
  let petIcon='';
  for(let i=0;i<ico.readUInt16LE(4);i++){
    const slot=6+16*i;
    const size=ico[slot];
    if(!sizes.includes(size))continue;
    const start=ico.readUInt32LE(slot+12);
    const png=ico.subarray(start,start+ico.readUInt32LE(slot+8));
    assert.equal(png.subarray(0,8).toString('hex'),'89504e470d0a1a0a');
    assert.equal(png.readUInt32BE(16),size);
    assert.equal(png.readUInt32BE(20),size);
    icons[size]='icon-'+size+'.png';
    save(icons[size],png);
    if(size===128)petIcon='data:image/png;base64,'+png.toString('base64');
  }
  assert.deepEqual(Object.keys(icons).map(Number),sizes);
  if(intentOnly){
    const manifest={
      manifest_version:3,minimum_chrome_version:'128',version:'0.7.0',name:'Trasto · Fine print',
      description:'Spot public pricing pages and check renewal terms locally. Optional automatic checks across sites.',
      optional_permissions:['tabs'],
      icons,action:{default_icon:icons,default_title:'Trasto · Fine print',default_popup:'panel.html'},
      permissions:['storage','nativeMessaging'],optional_host_permissions:['https://orbtile.com/*'],
      background:{service_worker:'worker.js'},incognito:'not_allowed',
      content_security_policy:{extension_pages:"default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; font-src 'self'; connect-src 'none'; object-src 'none'; base-uri 'none'"}
    };
    save('manifest.json',JSON.stringify(manifest,null,2)+'\n');
    save('panel.html',read('intent/panel.html')+'\n');
    for(const file of ['panel.js','worker.js'])save(file,embed(['intent/routes.js','intent/'+file],''));
    save('panel.css',read('panel.css')+'\n.notice{color:#c4dfd9;font-size:12px}a{color:#ffd681}#check{width:100%;margin:12px 0;cursor:pointer}#check:disabled{opacity:.55}#terms{margin-top:8px}#status{min-height:2em}\n.trace{margin:12px 0;padding:10px 12px;border-radius:12px;background:#1f514e;font-size:13px}.trace b{color:#ffd681}.trace p{margin-top:4px;line-height:1.4}.trace p:empty{display:none}#flags{color:#d1ede9}#year{font-weight:900;color:#136955;margin-top:8px}#receipt{margin-top:10px}summary{cursor:pointer;font-weight:900}blockquote{margin:8px 0;padding:8px 10px;border-left:3px solid #bc4829;background:#f6ebce;border-radius:4px;overflow-wrap:anywhere}#where,#renewalSource{font-weight:800}#certainty{margin-top:8px;font-weight:900;font-size:12px;color:#24534c;border-radius:8px;background:#dceee0;padding:5px 8px}#plan{overflow-wrap:anywhere}.caption{min-width:0}#pet[data-pose=warning]{animation:peek .6s ease-out 1}@keyframes peek{0%{transform:translateY(4px) rotate(5deg)}55%{transform:translateY(-5px) rotate(-5deg)}}@media(prefers-reduced-motion:reduce){#pet{animation:none!important}}\n');
    for(const file of ['art/trasto-pocket.png','fonts/bricolage-grotesque/latin.woff2','fonts/bricolage-grotesque/OFL.txt','fonts/nunito-sans/latin.woff2','fonts/nunito-sans/OFL.txt']){
      mkdirSync(dirname(join(out,file)),{recursive:true});
      save(file,readFileSync(join(root,'../../showcase',file)));
    }
    console.log('Intent only:',relative(join(root,'../..'),out));
    return out;
  }
  const manifest={
    manifest_version:3,minimum_chrome_version:'128',version:'0.3.4',
    name:'Trasto · Fine print',
    description:'Spot monthly price jumps on pricing pages you enable. Trasto checks on your device. No account or model calls.',
    icons,action:{default_icon:icons,default_title:'Trasto · Fine print',default_popup:'panel.html'},
    permissions:['scripting',...listedOnly?[]:['activeTab'],'storage',...recoverAway?['nativeMessaging']:[]],
    optional_host_permissions:listedOnly?siteKeys.flatMap(key=>permission(key).origins):['https://*/*'],
    background:{service_worker:'worker.js'},incognito:'not_allowed',
    content_security_policy:{extension_pages:"default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'none'; connect-src 'none'"}
  };
  save('manifest.json',JSON.stringify(manifest,null,2)+'\n');
  extensionLab(out);
  save('panel.html',read('panel.html')+'\n');
  save('panel.css',read('panel.css')+'\n');
  const facts=['../routes.mjs','../public.mjs','../calendar.mjs','../prices.mjs'];
  save('wake.js',embed([...facts,'../match.mjs','../follow.mjs','clause.mjs','nudge.mjs'],
    'const petIcon='+JSON.stringify(petIcon)+';\n'+read('wake.js')));
  save('inspect.js',embed([...facts,'../shops.mjs','../match.mjs','../offer.mjs','inspect.mjs'],
    'return self===top ? inspectPrice(location.href,document,new Date(),globalThis.__trastoLens) : uncertain("outside");'));
  save('worker.js',embed([...facts,'settings.mjs','bridge.mjs'],
    recoverAway?"bridge(chrome).listen({recoverAway:true,desktop:data=>chrome.runtime.sendNativeMessage('io.trasto.lens',data)});":'bridge(chrome).listen();'));
  save('panel.js',embed([...facts,'settings.mjs','panel.mjs'],'return panel(document,chrome);'));
  console.log('Unpacked:',relative(join(root,'../..'),out));
  return out;
}

if(import.meta.main)assemble({intentOnly:!process.argv.includes('--legacy')&&!process.argv.includes('--listed-only'),listedOnly:process.argv.includes('--listed-only')});
