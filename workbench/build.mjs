// Static site and standalone versions use the exact same published C# binaries.
import { readFileSync, mkdirSync, writeFileSync, copyFileSync } from 'node:fs';
import { join, relative, resolve, dirname } from 'node:path';
import assert from 'node:assert/strict';
import { here,root,read,literal,modulePack,policy } from './bundle.mjs';
import { languagePack } from './locale.mjs';

const assets=join(root,'showcase');
const dir=join(root,'artifacts/showcase');
const site=join(dir,'web');
const source=read(join(here,'bench.html'));
const markup=read(join(assets,'stage.html'));
const css=read(join(here,'bench.css'));
const framework=modulePack(resolve(process.argv[2]||join(root,'artifacts/wasm16')));
const resources={
  'art/trasto-shift.png':'image/png',
  'art/trasto-pocket.png':'image/png',
  'art/workshop.png':'image/png',
  'fonts/bricolage-grotesque/latin.woff2':'font/woff2',
  'fonts/nunito-sans/latin.woff2':'font/woff2'
};
const credits=['fonts/bricolage-grotesque/OFL.txt','fonts/nunito-sans/OFL.txt'];
const notices=[framework.notices,...credits.map(name=>read(join(assets,name)))].join('\n\n');

let embedded=css;
for(const name of [...Object.keys(resources),...credits]){
  const original=join(assets,name),target=join(site,name);
  mkdirSync(dirname(target),{recursive:true});
  copyFileSync(original,target);
  if(name in resources){
    const token='url("'+name+'")';
    assert(css.includes(token),name);
    const uri='data:'+resources[name]+';base64,'+readFileSync(original).toString('base64');
    embedded=embedded.replaceAll(token,()=>'url("'+uri+'")');
  }
}
assert(!/url\("(?!data:)/.test(embedded));

const parts=['../fixtures/coffee/shop.mjs','../lens/prices.mjs','locale.mjs','verdict.mjs','pair.mjs','controller.js'];
const contents=parts.map(file=>read(join(here,file))).join('\n')
  .replace(/^import .*?;\n/gm,'').replace(/^export /gm,'');
for(const web of [false,true]){
  const program=framework.combine([
    'const runtimeVersion='+literal(framework.version)+';',
    'const notices='+literal(notices)+';',
    "const siteLinks="+web+" && document.body.hasAttribute('data-site');",
    contents
  ].join('\n'));
  const style=web?css:embedded;
  const csp=policy(program,style);
  for(const locale of ['es','en']){
    const w=languagePack[locale];
    const fields={
      LANG:locale,CSP:csp,TITLE:w.title,ICON:markup.match(/<link rel="icon"[^>]+>/u)[0],
      CSS:style,SVG:markup.match(/<svg class="defs"[^]*?<\/svg>/u)[0],
      EMBLEM:markup.match(/<svg class="brand-icon"[^]*?<\/svg>/u)[0],
      START:w.loading,BOOT:w.boot,CODE:program
    };
    const html=source.replace(/%%([A-Z]+)%%/gu,(_,key)=>{
      assert(fields[key],key);
      return fields[key];
    });
    assert(!/%%[A-Z]+%%/u.test(html)&&!/<script[^>]+src=/i.test(html));
    assert(!html.includes('C:\\Users\\')&&!html.includes('C:/Users/'));
    const bytes=Buffer.byteLength(html);
    assert(bytes<25*1024*1024,'Static hosting page limit');
    const target=web?join(site,locale==='es'?'prueba.html':'try.html'):join(dir,locale==='es'?'Trasto-Taller.html':'Trasto-Lab.html');
    writeFileSync(target,html);
    console.log(relative(dir,target),bytes,'bytes');
  }
}
console.log('.NET',framework.version,framework.names.length,'embedded resources');
