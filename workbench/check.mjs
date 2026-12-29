// Run the actual managed entry point. Assertions on facts are independent of
// the copy and art, so a good-looking but wrong translation cannot mask a bug.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join,resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { gunzipSync } from 'node:zlib';
import { root,here,read,modulePack,policy } from './bundle.mjs';
import { languagePack } from './locale.mjs';
import { describe } from './verdict.mjs';
import { verifyControls } from './controls.test.mjs';
import { verifyPair } from './pair.test.mjs';
import { money } from '../lens/prices.mjs';

const publish=resolve(process.argv[2]||join(root,'artifacts/wasm16'));
const dir=join(publish,'wwwroot/_framework');
const compiled=modulePack(publish);
const files=['web/prueba.html','web/try.html','Trasto-Taller.html','Trasto-Lab.html'];
const source=read(join(here,'bench.html'));
for(const locale of ['es','en']){
  const w=languagePack[locale];
  for(const [,key] of source.matchAll(/data-i="(\w+)"/g))assert(w[key],key);
  for(const phase of ['boot','failed','reset','untried','edited','invalid']){
    const card=describe(locale,'guard',phase);
    assert(card.heading&&card.pose&&card.stamp);
  }
}
for(const file of files){
  const web=file.startsWith('web/');
  const page=read(join(root,'artifacts/showcase',file));
  const html=page.split('<script type="module">')[0];
  const js=page.split('<script type="module">')[1].split('</script>')[0];
  const css=html.split('<style>')[1].split('</style>')[0];
  assert(page.includes('content="'+policy(js,css)+'"'));
  assert(js.includes("const siteLinks="+web+" && document.body.hasAttribute('data-site')"));
  assert(!page.includes('%%CODE%%'));
  assert(!/<script[^>]+src=|\b(?:formaction|action|src)=|file:\/|C:\\Users\\|\.internal\/|https?:\/\/app\.box/i.test(html));
  assert.equal((css.match(/data:image\/png;base64/g)||[]).length,web?0:3);
  assert.equal((css.match(/data:font\/woff2;base64/g)||[]).length,web?0:2);
  if(!web)assert(!/url\("(?!data:)/.test(css));
  const ids=Array.from(html.matchAll(/\sid="([^"]+)"/g),m=>m[1]);
  assert.equal(new Set(ids).size,ids.length);
  for(const [,name] of html.matchAll(/href="#([^"]+)"/g))assert(ids.includes(name),name);
  assert(html.includes('connect-src \'none\''));
  assert(!/unsafe-inline|'unsafe-eval'/u.test(html));
  assert(js.includes('MIT License')&&js.includes('SIL OPEN FONT LICENSE'));
  const pack=JSON.parse(js.match(/\nconst pack=({[^\n]+});\n/)[1]);
  assert.deepEqual(Object.keys(pack),compiled.names);
  for(const [name,value] of Object.entries(pack))
    assert(gunzipSync(Buffer.from(value,'base64')).equals(readFileSync(join(dir,name))),name);
}
for(const path of ['boot.js','controller.js','locale.mjs','verdict.mjs','pair.mjs','../lens/prices.mjs']){
  const code=read(join(here,path));
  assert(!/\b(?:fetch|eval|localStorage|indexedDB|sendBeacon|XMLHttpRequest|document\.cookie|innerHTML)\b/u.test(code),path);
}

const {dotnet}=await import(pathToFileURL(join(dir,'dotnet.js')).href);
const host=await dotnet.create();
const api=await host.getAssemblyExports(host.getConfig().mainAssemblyName);
await verifyPair(api.TrastoLab);
for(const name of files){
  const html=read(join(root,'artifacts/showcase',name));
  for(const hash of ['','#catch','#offer','#catch?file=unguarded.trx'])
    await verifyControls(api.TrastoLab,html,html.match(/<html lang="(es|en)"/)[1],name.startsWith('web/'),hash);
}
console.log('Controller + WASM · file selection, clearing and cancellation on four builds OK.');
let calls=0,cards=0;
const invoke=async text=>{
  const raw=await api.TrastoLab.Try(text);
  calls++;
  assert(!/"(?:g|p)-[0-9a-f]+"/iu.test(raw));
  return JSON.parse(raw);
};
const run=async (event,rest={})=>{
  const input={event,...rest};
  const result=await invoke(JSON.stringify(input));
  assert(!result.error,JSON.stringify({input,result}));
  if(event==='reset'){
    assert.equal(result.steps+result.documents+result.alerts+result.failures,0);
    assert.equal(result.guard,result.price);
    assert.equal(result.guard,'none');
    return result;
  }
  const r=result.receipt;
  assert.equal(r.ticket,null);
  assert.equal(r.source,'workbench');
  assert(r.reads.every(d=>d.calls===0));
  const topic=event==='guard'||event==='read-guard'?'guard':'price';
  for(const locale of ['es','en']){
    const card=describe(locale,topic,'result',{input,result});
    assert(card.heading&&card.body&&card.stamp&&card.pose,JSON.stringify({event,card}));
    assert(!/undefined|null|\{[a-z]+\}/iu.test(JSON.stringify(card)));
    assert.notEqual(card.heading,languagePack[locale].problem);
    if(r.delivery==='show'&&r.price){
      for(const field of ['firstCents','renewalCents'])assert(card.heading.includes(money(r.price[field],locale)));
      assert(card.body.includes(money(r.price.yearCents,locale)));
    }
    cards++;
  }
  return result;
};

const record=JSON.parse(read(join(root,'evidence/sprite-run.json')));
const facts=r=>({
  event:r.event,reason:r.reason,state:r.state,delivery:r.delivery,
  reads:r.reads.map(d=>[d.slot,d.result]),
  night:r.night?.lanes.map(l=>[l.first.lane,l.first.passed,l.first.total,l.latest?.passed,l.latest?.total]),
  plan:r.price&&[r.price.plan,r.price.firstCents,r.price.renewalCents,r.price.yearCents,r.price.clause]
});
const actions=[
  ['browse'],['guard'],['guard'],['read-guard'],['guard'],['checkout'],['guard',{cart:0}],['checkout',{renewal:500}]
];
assert.equal(record.receipts.length,actions.length);
for(const [i,args] of actions.entries()){
  const step=await run(...args);
  assert.deepEqual(facts(step.receipt),facts(record.receipts[i].observation),'Sprite decision #'+(i+1));
  assert.equal(step.steps,i+1);
  if(i===actions.length-1){
    assert.equal(step.documents,10);assert.equal(step.alerts,2);
    assert.equal(step.price,'none');assert.equal(step.guard,'none');
  }
}
console.log('Verified four bundles and all eight decision outcomes against the redacted Fly + Box recording.');

for(const raw of ['','not json','null','{}','{"event":"guard","cart":2}','{"event":"browse","url":"none"}',
  '{"event":"checkout","first":1.5}','{"event":"checkout","first":-1}','{"event":"checkout","renewal":100000000}',
  '{"event":"reset","event":"guard"}','{"event":"guard","mode":"legacy"}',' '.repeat(513)]){
  const result=await invoke(raw);
  assert.equal(result.error,'invalid-request',raw);
  assert.equal(result.steps,8);
}
await run('reset');
assert.equal((await invoke('{"event":"read-guard"}')).error,'no-ticket');

for(let login=0;login<=2;login++)for(let cart=0;cart<=1;cart++){
  await run('reset');
  const opts={login,cart},failures=login+cart;
  const step=await run('guard',opts);
  assert.equal(step.failures,failures);
  assert.equal(step.guard,failures?'pending':'none');
  assert.equal(step.alerts,failures?1:0);
  assert.equal(step.documents,2);
  if(failures)await run('read-guard');
  for(const mode of ['missing','other','old','incomplete']){
    const unknown=await run('guard',{...opts,mode});
    assert.equal(unknown.receipt.state,'unknown');
    assert.equal(unknown.failures,failures);
    assert.equal(unknown.guard,failures?'read':'none');
    assert.equal(unknown.alerts,step.alerts);
  }
  assert.equal((await run('guard',opts)).receipt.delivery,failures?'read':'none');
  const rerun=await run('guard',{...opts,newRun:true});
  assert.equal(rerun.receipt.delivery,failures?'show':'none');
  const clear=await run('guard',{mode:'green'});
  assert.equal(clear.receipt.reads.length,1);
  assert.equal(clear.guard,'none');
}
const prices=[0,1,5,50,100,499,500,1995,2000,52549,99999998,99999999];
for(const first of prices)for(const renewal of prices){
  await run('reset');
  const opts={first,renewal},rises=renewal>first;
  const start=await run('checkout',opts);
  assert.equal(start.receipt.state,rises?'alert':'quiet',JSON.stringify(opts));
  assert.equal(start.receipt.price.yearCents,first+renewal*11);
  assert.equal(start.documents,1);
  if(rises)await run('read-price');
  assert.equal((await run('browse')).documents,1);
  for(const mode of ['missing','other','old','different-plan']){
    const unknown=await run('checkout',{...opts,mode});
    assert.equal(unknown.receipt.state,'unknown');
    assert.equal(unknown.price,rises?'read':'none');
    assert.equal(unknown.alerts,rises?1:0);
  }
  assert.equal((await run('checkout',opts)).receipt.delivery,rises?'read':'none');
  assert.equal((await run('checkout',{first,renewal:first})).receipt.delivery,rises?'withdraw':'none');
}

// Bound session growth and verify reset works even after the last allowed step.
await run('reset');
let docs=0,alerts=0,seed=20261227;
const random=n=>{seed=(Math.imul(seed,1664525)+1013904223)>>>0;return seed%n;};
const modes=['normal','normal','normal','old','missing','other'];
const sequence=['browse','guard','checkout','guard','checkout'];
let previous;
for(let i=1;i<=4096;i++){
  const event=sequence[random(sequence.length)],mode=modes[random(modes.length)];
  let input=event==='browse'?{}:event==='guard'?
    {mode,login:random(3),cart:random(2)}:{mode,first:random(10000),renewal:random(10000)};
  const result=await run(event,input);
  const r=result.receipt;
  docs+=event==='browse'?0:event==='guard'?2:1;
  alerts+=r.delivery==='show'?1:0;
  assert.equal(result.steps,i);
  assert.equal(result.alerts,alerts);
  assert.equal(result.documents,docs);
  if(event!=='guard')assert.equal(result.guard,previous?.guard??'none');
  if(event!=='checkout')assert.equal(result.price,previous?.price??'none');
  if(event==='browse'||mode!=='normal'){
    assert.equal(result.failures,previous?.failures??0);
    assert.notEqual(r.delivery,'withdraw');
    assert.notEqual(r.delivery,'show');
  }
  previous=result;
}
assert.equal((await invoke('{"event":"browse"}')).error,'reset-needed');
await run('reset');
assert.equal((await run('guard')).receipt.delivery,'show');
console.log(calls,'WebAssembly calls,',cards,'bilingual views, 144 price pairs, 6 suite combinations and capped-session reset OK.');
