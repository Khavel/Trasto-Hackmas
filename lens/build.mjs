// Standalone files, static web pages and a version for the optional extension.
// No packages, remote resources, dynamic evaluation or external script needed.
import assert from 'node:assert/strict';
import { readFileSync, mkdirSync, writeFileSync, copyFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { labels } from './language.mjs';

const root=dirname(fileURLToPath(import.meta.url));
const dir=join(root,'../artifacts/showcase');
const site=join(dir,'web');
const read=f=>readFileSync(join(root,f),'utf8').replace(/\r\n/g,'\n');
const fonts=['bricolage-grotesque','nunito-sans'];
const licenses=fonts.map(name=>'fonts/'+name+'/OFL.txt');
const credits=licenses.map(name=>read('../showcase/'+name)).join('\n\n');
const assets=['art/trasto-pocket.png',...fonts.map(name=>'fonts/'+name+'/latin.woff2'),...licenses];
const source=read('lab.html');
const style=read('lab.css');
const program=['"use strict";','{','const credits='+JSON.stringify(credits).replaceAll('<','\\u003c')+';',
  ...['prices.mjs','routes.mjs','public.mjs','calendar.mjs','shops.mjs','match.mjs','offer.mjs','follow.mjs',
    'language.mjs','shop.js','lab.js'].map(read),'}'].join('\n').replace(/^import .*?;\n/gm,'').replace(/^export /gm,'');
assert(!/<\/script/i.test(program));
const hash=content=>createHash('sha256').update(content).digest('base64');
const portable=assets.reduce((css,name)=>{
  if(name.endsWith('.txt'))return css;
  const bytes=readFileSync(join(root,'../showcase',name));
  const mime=name.endsWith('.png')?'image/png':'font/woff2';
  const base64='data:'+mime+';base64,'+bytes.toString('base64');
  return css.replaceAll('url("'+name+'")',()=>'url("'+base64+'")');
},style);
assert(!/url\("(?!data:)/.test(portable));

export function labAssets(dest) {
  for(const name of assets){
    mkdirSync(dirname(join(dest,name)),{recursive:true});
    copyFileSync(join(root,'../showcase',name),join(dest,name));
  }
}
function page(out,code,css,ext=false){
  const csp="default-src 'none'; script-src 'sha256-"+hash(program)+"'; style-src 'sha256-"+hash(css)+
    "'; img-src 'self' data:; font-src 'self' data:; connect-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'";
  const html=source.replace('%%LANG%%',code).replace('%%TITLE%%',labels[code].title)
    .replace('%%CSP%%',ext?'':'<meta http-equiv="Content-Security-Policy" content="'+csp+'">')
    .replace('%%STYLE%%',()=>ext?'<link rel="stylesheet" href="lab.css">':'<style>'+css+'</style>')
    .replace('%%PROGRAM%%',()=>ext?'<script src="lab.js"></script>':'<script>'+program+'</script>');
  assert(!html.includes('%%'));
  writeFileSync(out,html);
  console.log(relative(dir,out),Buffer.byteLength(html),'bytes');
}
export function extensionLab(dest){
  labAssets(dest);
  writeFileSync(join(dest,'lab.css'),style);
  writeFileSync(join(dest,'lab.js'),program);
  page(join(dest,'lab.html'),'en',style,true);
  page(join(dest,'lab-es.html'),'es',style,true);
}
export function buildLens(){
  labAssets(site);
  page(join(site,'lens.html'),'en',style);
  page(join(site,'lupa.html'),'es',style);
  page(join(dir,'Trasto-Lupa.html'),'es',portable);
  page(join(dir,'Trasto-Lens.html'),'en',portable);
}
if(import.meta.main)buildLens();
