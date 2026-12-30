// Public site candidate. A strict inventory keeps standalone exports, private
// build files, local test pages and extension permissions out of the web root.
import { readFileSync, writeFileSync, readdirSync, mkdirSync, copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { join,dirname,relative } from 'node:path';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';
import './build.mjs';
import { buildNight, filmFiles } from './night/build.mjs';
import { buildCoffee } from '../lens/chrome/coffee.mjs';
import { buildLens } from '../lens/build.mjs';
import '../workbench/build.mjs';

buildLens();
buildCoffee();
buildCoffee(false,true);
const dir=fileURLToPath(new URL('../artifacts/showcase/',import.meta.url));
const web=join(dir,'web');
const out=join(dir,'site');
const stories=['index.html','es.html'];
const labs=['try.html','prueba.html'];
const lenses=['lens.html','lupa.html'];
const pages=[...stories,...labs,...lenses,'coffee.html'];
const media=['art/trasto-pocket.png','art/trasto-shift.png','art/workshop.png','art/midnight.png',
  ...['bricolage-grotesque','nunito-sans'].flatMap(face=>['latin.woff2','OFL.txt'].map(file=>'fonts/'+face+'/'+file))];
const names=[...pages,...media,'stories.html',...filmFiles].sort();
const hash=text=>createHash('sha256').update(text).digest('base64');

function checkPage(name,markup){
  const [before,script]=markup.split(/<script(?: type="module")?>/u);
  const css=before.split('<style>')[1].split('</style>')[0];
  const js=script.split('</script>')[0];
  for(const [key,data] of [['script',js],['style',css]])assert(before.includes(key+"-src 'sha256-"+hash(data)+"'"),name);
  assert(!before.includes("'unsafe-inline'")&&!before.includes("'unsafe-eval'"));
  for(const key of ['default','connect','object'])assert(before.includes(key+"-src 'none'"));
  assert(before.includes("base-uri 'none'")&&before.includes("form-action 'none'"));
  assert(!/https?:\/\//i.test(before.replaceAll('http://www.w3.org/2000/svg','')));
  for(const [,url] of css.matchAll(/url\("([^"]+)"\)/g))assert(media.includes(url),url);
  for(const [,url] of before.matchAll(/\shref="([^"]+)"/g)){
    assert(url.startsWith('#')||url.startsWith('data:image/svg+xml,')||pages.includes(url)||
      (name==='coffee.html'&&/^data:image\/png;base64,[A-Za-z0-9+/]+=*$/u.test(url)),url.slice(0,82));
  }
  assert(markup.includes('<body data-site>'));
  const checkLink=(id,targets)=>{
    assert(before.includes('id="'+id+'"'),id);
    for(const page of targets)assert(js.includes("'"+page+"'"),page);
  };
  if(stories.includes(name)){
    checkLink('try',labs);checkLink('own',lenses);
    assert(js.includes("+'#catch'"));
  }else if(labs.includes(name)){
    checkLink('story',stories);checkLink('lens',lenses);
    assert(js.includes("location.hash==='#catch'"));
  }else if(name==='coffee.html'){
    assert(before.includes('id="lab" href="lens.html"'));
    assert(before.includes('src="art/midnight.png"'));
    assert(!/\bfetch\(|chrome\.runtime|chrome\.permissions/iu.test(js));
  }else{
    checkLink('home',stories);
    assert(before.includes('href="coffee.html"'));
  }
}
function visit(folder){
  let items=[];
  for(const entry of readdirSync(folder,{withFileTypes:true})){
    const absolute=join(folder,entry.name);
    assert(!entry.isSymbolicLink(),'Unexpected linked entry');
    if(entry.isDirectory())items.push(...visit(absolute));
    else items.push(relative(out,absolute).replaceAll('\\','/'));
  }
  return items;
}

mkdirSync(out,{recursive:true});
for(const item of visit(out))assert(names.includes(item),'Choose a clean folder. Unexpected file: '+item);
for(const file of media){
  mkdirSync(dirname(join(out,file)),{recursive:true});
  copyFileSync(join(web,file),join(out,file));
}
for(const file of pages){
  let markup=readFileSync(join(web,file),'utf8').replace('<body>','<body data-site>');
  if(lenses.includes(file)){
    const href=file==='lens.html'?'index.html':'es.html';
    markup=markup.replace(/<div class="brand">(.+?)<\/div>/,(_,art)=>
      '<a class="brand" id="home" href="'+href+'">'+art+'</a>');
    const start=file==='lens.html'?'See Trasto in the shop':'Ver la tienda (EN)';
    markup=markup.replace('<button id="fallback"', '<a id="openStore" href="coffee.html">'+start+'</a> <button id="fallback"');
  }
  checkPage(file,markup);
  writeFileSync(join(out,file==='index.html'?'stories.html':file),markup);
}
buildNight(out);
assert.deepEqual(visit(out).sort(),names);
console.log('Verified',pages.length+1,'linked pages and',media.length+filmFiles.length,'local assets. Site:',relative(process.cwd(),out));
