import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { puzzleFacts, facts, scenes, startStory, step, dwellMs } from './story.mjs';
import { copy } from './words.mjs';
import { createHash } from 'node:crypto';

const record=JSON.parse(readFileSync(new URL('../evidence/sprite-run.json',import.meta.url)));
const demo=facts(record);
assert.equal(demo.extra,16500);
assert.equal(demo.end.total,66);
assert.equal(demo.start.before-demo.start.after,2);
assert.equal(demo.start.byName.cart.current.runNumber,45);
assert.equal(demo.end.byName.cart.current.runNumber,46);
assert.equal(demo.decisions[0].reads.length,0);
for (const change of [
  r=>r.content='live',
  r=>r.removed=false,
  r=>r.gatewayReads++,
  r=>r.receipts[0].observation.reads.push({slot:'terms'}),
  r=>r.receipts[1].observation.ticket='stale',
  r=>r.receipts[5].observation.price.yearCents=9999,
  r=>r.receipts[7].observation.delivery='show'
]) {
  const altered=structuredClone(record);
  change(altered);
  assert.throws(()=>facts(altered));
}

for(const locale of ['en','es']) {
  for (const [page, scene] of Object.entries(scenes)) {
    assert(copy[locale][page].action);
    assert(copy[locale][page].headline);
    assert(copy[locale].pet[scene.pose]);
    assert(copy[locale].captions[scene.frame]);
    assert(scenes[scene.next]);
  }
  assert.equal(copy[locale].captions.length, record.receipts.length);
}
assert.equal(dwellMs.flat,0);
assert.equal(Object.keys(dwellMs).length,Object.keys(scenes).length);
const second=JSON.parse(readFileSync(new URL('../evidence/box-trx-015.json',import.meta.url)));
const puzzle=puzzleFacts(second);
assert.deepEqual([puzzle.before,puzzle.after,puzzle.fixed],['2/3','2/3','3/3']);
for (const edit of [r=>r.connected=false,r=>r.removed=false,r=>r.receipts[0].observation.night.changes.regressions=0,
  r=>r.receipts[1].observation.ticket='stale',r=>r.receipts[2].observation.night.lanes[0].latest.passed=2,
  r=>r.receipts[0].observation.reads[1].calls++]) {
  const damaged=structuredClone(second);
  edit(damaged);
  assert.throws(()=>puzzleFacts(damaged));
}
for(const locale of ['en','es']){
  const opening=copy[locale].bet;
  assert.match(opening.stamp,/2:13/);
  assert.notEqual(opening.alt,opening.action);
  assert.notEqual(copy[locale].swap.sleep,copy[locale].swap.wake);
}
for(const vote of ['wake','sleep']){
  const result=step(startStory(),vote);
  assert.equal(result.page,'swap');
  assert.equal(result.vote,vote);
  assert.equal(step(result,'next').page,'settled');
  assert.deepEqual(step(result,'restart'),startStory());
}
let current=startStory();
for(const name of ['bet','swap','settled','entry','pending','read','clear','plan','raise','flat']) {
  assert.equal(current.page,name);
  current=step(current,'next');
}
assert.deepEqual(current,startStory());
for(let i=0;i<4;i++)current=step(current,'next');
assert.equal(step(current,'fixed').page,'clear');
current=step(step(current,'price'),'next');
assert.equal(current.page,'raise');
assert.equal(step(current,'guard').page,'pending');
assert.equal(step(current,'again').page,'plan');
assert.equal(step(step(current,'guard'),'again').page,'entry');

for(const file of ['web/index.html','web/es.html','Trasto.html','Trasto-EN.html','Trasto-ES.html']){
  const page=readFileSync(new URL('../artifacts/showcase/'+file,import.meta.url),'utf8');
  const spanish=['web/es.html','Trasto-ES.html'].includes(file);
  assert(page.includes('<html lang="'+(spanish?'es':'en')+'">'),file);
  const code=page.split('<script>')[1].split('</script>')[0];
  const sum=createHash('sha256').update(code).digest('base64');
  assert(page.includes("script-src 'sha256-"+sum+"'"));
  const css=page.split('<style>')[1].split('</style>')[0];
  assert(page.includes("style-src 'sha256-"+createHash('sha256').update(css).digest('base64')+"'"));
  assert(page.includes("connect-src 'none'"));
  assert(!/\b(?:fetch|eval|localStorage|indexedDB|sendBeacon|XMLHttpRequest|document\.cookie)\b/.test(code));
  assert(!/file:\/|C:\\Users\\|\.internal\/|https?:\/\/app\.box/i.test(page));
  assert(!/https?:\/\//i.test(page.replaceAll('http://www.w3.org/2000/svg','').split('<script>')[0]));
  assert(!code.includes('innerHTML'));
  const markup=page.split('<script>')[0];
  assert(!/--[\w-]+\s*:\s*url\("data:/.test(markup),'Oversize inline custom property');
  assert(markup.includes('.room::before{z-index:-2;background:url("'));
  const identifiers=Array.from(markup.matchAll(/\sid="([^"]+)"/g),m=>m[1]);
  assert.equal(identifiers.length,new Set(identifiers).size,'Duplicate element ID');
  for(const [,name] of markup.matchAll(/href="#([^"]+)"/g)) assert(identifiers.includes(name));
  if (!file.includes('/')) assert.equal(page.match(/data:image\/png;base64/g).length,3);
}
console.log('Story paths, evidence, localization and five builds OK.');
