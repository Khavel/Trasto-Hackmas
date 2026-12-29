// Static site + offline exhibits, without a package manager, telemetry or network access.
import { readFileSync, mkdirSync, writeFileSync, copyFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join, relative } from 'node:path';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';
import { facts, puzzleFacts } from './story.mjs';
import { copy } from './words.mjs';

const root=dirname(fileURLToPath(import.meta.url));
const dir=join(root,'../artifacts/showcase');
const site=join(dir,'web');
const read=file=>readFileSync(join(root,file),'utf8').replace(/\r\n/g,'\n');
const recording=JSON.parse(read('../evidence/sprite-run.json'));
facts(recording);
const overnight=JSON.parse(read('../evidence/box-trx-015.json'));
puzzleFacts(overnight);
const nightTrace=JSON.parse(read('../evidence/overnight-018/trace.json'));
assert.equal(nightTrace.version,'0.18.0');
assert.equal(nightTrace.mode,'recorded');
assert.equal(nightTrace.source,'box');
assert.equal(nightTrace.input,'fictional');
assert(nightTrace.verifiedCleanup && nightTrace.removed && nightTrace.duplicateLocal);
assert.deepEqual(nightTrace.decisions.map(e=>[e.delivery,e.before,e.after,e.recovered,e.regressions]),
  [['show',2,2,1,1],['withdraw',2,3,1,0]]);
assert.equal(nightTrace.verifiedFiles,3);
assert.equal(nightTrace.verifiedReads,5);

const assets={
  'art/trasto-shift.png':'image/png',
  'art/trasto-pocket.png':'image/png',
  'art/workshop.png':'image/png',
  'fonts/bricolage-grotesque/latin.woff2':'font/woff2',
  'fonts/nunito-sans/latin.woff2':'font/woff2'
};
const licenses=['fonts/bricolage-grotesque/OFL.txt','fonts/nunito-sans/OFL.txt'];
const credits=licenses.map(file=>read(file)).join('\n\n');
const jsonLiteral=value=>JSON.stringify(value).replaceAll('<','\\u003c');
const js=['"use strict";','{','const record = '+jsonLiteral(recording)+';',
  'const overnight = '+jsonLiteral(overnight)+';',
  'const nightTrace = '+jsonLiteral(nightTrace)+';',
  'const credits = '+jsonLiteral(credits)+';',read('story.mjs'),read('words.mjs'),read('player.js'),'}']
  .join('\n').replace(/^export /gm,'');
assert(!/<\/script/i.test(js));
const digest=createHash('sha256').update(js).digest('base64');
const css=read('wardrobe.css');
const source=read('stage.html');
let standalone=css;
for (const name of [...Object.keys(assets),...licenses]){
  const target=join(site,name);
  mkdirSync(dirname(target),{recursive:true});
  copyFileSync(join(root,name),target);
  if (name in assets) {
    const data=readFileSync(join(root,name));
    const uri='data:'+assets[name]+';base64,'+data.toString('base64');
    assert(css.includes('url("'+name+'")'),name);
    standalone=standalone.replaceAll('url("'+name+'")',()=>'url("'+uri+'")');
  }
}
function build(target, language, style) {
  const page=source.replace('%%LANG%%',language).replace('%%CHECK%%',digest)
    .replace('%%STYLEHASH%%',createHash('sha256').update(style).digest('base64'))
    .replace('<title>Trasto</title>','<title>'+copy[language].title+'</title>')
    .replace('%%CSS%%',()=>style).replace('%%PROGRAM%%',()=>js);
  assert(!page.includes('%%'));
  assert(!/<script[^>]+src=/i.test(page));
  assert(page.includes('connect-src \'none\''));
  if (style===standalone) assert(!/url\("(?!data:)/.test(style));
  writeFileSync(target,page);
  console.log(relative(dir,target), Buffer.byteLength(page), 'bytes');
}
build(join(site,'index.html'),'en',css);
build(join(site,'es.html'),'es',css);
build(join(dir,'Trasto.html'),'en',standalone);
build(join(dir,'Trasto-ES.html'),'es',standalone);
// Keep the existing English link working for earlier review copies.
build(join(dir,'Trasto-EN.html'),'en',standalone);
