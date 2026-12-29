import {assemble} from './build.mjs';
import {readFileSync,readdirSync} from 'node:fs';
import {join} from 'node:path';
import {runInNewContext,Script} from 'node:vm';
import assert from 'node:assert/strict';

const folder=assemble({intentOnly:true});
const load=name=>readFileSync(join(folder,name),'utf8');
const manifest=JSON.parse(load('manifest.json'));
assert.deepEqual(manifest.permissions,['storage','nativeMessaging']);
assert.deepEqual(manifest.optional_permissions,['tabs']);
assert.deepEqual(manifest.optional_host_permissions,['https://orbtile.com/*']);
assert.equal(manifest.incognito,'not_allowed');
for(const key of ['host_permissions','content_scripts','externally_connectable','web_accessible_resources'])
  assert(!Object.hasOwn(manifest,key));
assert.deepEqual(readdirSync(folder).filter(n=>n.endsWith('.js')).sort(),['panel.js','worker.js']);
new Script(load('panel.js'));
const code=load('worker.js');
assert(!/document\.|fetch\(|executeScript|\.scripting|history\.|clipboard|XMLHttpRequest|sendMessage/.test(code));
const events={},on=k=>({addListener:fn=>{events[k]=fn;}});
const url='https://orbtile.com/pricing';
let current={active:true,status:'complete',id:10,windowId:7,url,incognito:false};
let state='normal',other=false,failBadge=false,across=false,focused=true;
let allow=false,cache={},messages=[],closed=0;
const traces=[];
let failLog=false;
const chrome={
  tabs:{onUpdated:on('update'),onActivated:on('activate'),get:async id=>id===current.id?{...current}:null,
    query:async query=>[other&&query.lastFocusedWindow?{id:15,windowId:8,active:true}:{...current}]},
  windows:{get:async()=>({state,focused}),onFocusChanged:on('focus')},
  action:{setBadgeText:async()=>{if(failBadge)throw Error('Badge unavailable');}},
  permissions:{onAdded:on('grant'),onRemoved:on('revoke'),contains:async g=>{
    if(g.permissions){assert.deepEqual([...g.permissions],['tabs']);return across;}
    assert.deepEqual([...g.origins],['https://orbtile.com/*']);return allow;}},
  storage:{session:{get:async()=>cache,set:async obj=>{Object.assign(cache,structuredClone(obj));}}},
  runtime:{id:'local',getURL:p=>'chrome-extension://local/'+p,onInstalled:on('install'),onStartup:on('start'),
    async sendNativeMessage(name,packet){
      assert.equal(name,'io.trasto.lens');
      if(failLog)throw Error('offline');
      if(!packet||typeof packet!=='object'||Array.isArray(packet))throw TypeError('Expected object');
      assert.deepEqual(Object.keys(packet),['diagnostic']);
      traces.push(packet.diagnostic);
      return {status:'logged'};
    },
    onMessage:on('manual'),connectNative:name=>{
      assert.equal(name,'io.trasto.lens');
      return {onMessage:on('message'),onDisconnect:on('disconnect'),disconnect(){closed++;},
        postMessage:m=>messages.push(JSON.parse(JSON.stringify(m)))};
    }}
};
const boot=()=>runInNewContext(code,{chrome,clearTimeout,setTimeout});
const tick=()=>new Promise(resolve=>setImmediate(resolve));
const visit=()=>events.update(current.id,{status:'complete'},current);
const packet={domain:'orbtile.com',intent:'pricing'};
const result={First:501,Renewal:1001,Licensed:500,TrialEnds:true,NoRefund:true,PayNow:true};
const offer=()=>events.message({status:'verified',result:{...result,raw:'never store me'}});
boot();
events.install();visit();await tick();
assert.deepEqual(messages,[]);
assert.deepEqual(traces.slice().sort(),['trace:install:disabled:-','trace:worker:disabled:-']);
assert.equal(cache.logState,'ready');
boot();await tick();
assert.equal(traces.filter(s=>s.includes(':worker:')).length,1);
allow=true;
for(const patch of [{active:false},{incognito:true},{status:'loading'},{url:undefined},
  ...[url+'?token=omit',url+'#private',url+'/','https://orbtile.com/payment','https://www.orbtile.com/pricing',
  'https://other.invalid/pricing','http://orbtile.com/pricing'].map(url=>({url}))]){
  const old=current;current={...old,...patch};
  visit();events.activate({tabId:10});await tick();current=old;
}
assert.deepEqual(messages,[]);
events.grant();visit();events.start();await tick();
assert.deepEqual(messages,[packet]);
current={...current,url:'https://orbtile.com/account'};
offer();await tick();
assert.deepEqual(messages,[packet]);assert.equal(cache.last.status,'cancelled');
current={...current,url};
visit();await tick();offer();await tick();
assert.deepEqual(messages,[packet,packet,'automatic:load:-']);events.message({status:'shown'});
await tick();assert.equal(cache.last.status,'shown');
assert.deepEqual(JSON.parse(JSON.stringify(cache.last.offer)),result);
assert(!JSON.stringify(cache).includes('orbtile'));
boot();visit();await tick();assert.equal(messages.length,3);
events.focus(7);await tick();events.focus(7);await tick();
assert.equal(traces.filter(s=>s==='trace:focus:cooldown:-').length,1);
assert(traces.includes('trace:load:cooldown:-'));
assert.equal(cache.last.status,'shown');
allow=false;events.revoke();await tick();assert.equal(cache.last.status,'off');
allow=true;events.grant();await tick();assert.equal(messages.length,4);
allow=false;events.revoke();offer();await tick();
assert.equal(messages.length,4);assert.equal(cache.last.status,'off');
allow=true;events.grant();await tick();
chrome.runtime.lastError={message:'Specified native messaging host not found.'};
events.disconnect();await tick();assert.equal(cache.last.status,'missing');
assert.equal(closed,4);
assert.equal(cache.missed.status,'missing');
cache={missed:cache.missed};boot();state='minimized';visit();await tick();
assert(traces.includes('trace:load:minimized:-'));
assert.equal(cache.automatic.steps.at(-1),'minimized');assert.equal(messages.length,5);
state='normal';other=true;failBadge=true;
events.update(10,{status:'complete'},{...current,url:undefined});await tick();
assert.deepEqual(messages.at(-1),packet);
assert.equal(messages.length,6);
events.activate({tabId:15,windowId:8});offer();await tick();
assert.equal(messages.at(-1),'automatic:load:partial,different,badge');
assert(traces.includes('trace:permission:previous-missing:-'));
events.message({status:'shown'});await tick();
assert.equal(cache.automatic.steps.at(-1),'shown');
assert.deepEqual(cache.automatic.flags.sort(),['badge','different','partial']);
const before=structuredClone(cache.automatic);
other=false;failBadge=false;
const manual=new Promise(resolve=>events.manual({type:'check'},{id:'local',url:'chrome-extension://local/panel.html'},resolve));
await tick();offer();await tick();assert.equal(messages.at(-1),'manual');
events.message({status:'shown'});assert.equal(await manual,'shown');
assert.deepEqual(cache.automatic,before);
cache={};boot();failLog=true;events.focus(7);await tick();
assert.equal(cache.automatic.trigger,'focus');
events.activate({tabId:21,windowId:7});await tick();assert.equal(cache.last.status,'cancelled');
assert.equal(cache.logState,'unavailable');
cache={};boot();current.status='loading';events.activate({tabId:10,windowId:7});await tick();
assert.equal(cache.automatic.steps.at(-1),'settling');
current.status='complete';await new Promise(r=>setTimeout(r,240));offer();await tick();
assert.equal(messages.at(-1),'automatic:activate:-');events.message({status:'shown'});
assert.equal(cache.last.status,'shown');
assert(traces.every(t=>/^trace:[a-z]+:[a-z-]+:[a-z,-]+$/.test(t)&&!t.includes('orbtile')));
assert(traces.includes('trace:worker:enabled:-'));
console.log('PASS · fixed local codes, cooldown coalescing, host recovery, logging failure isolation');
console.log('PASS · wrong window, missing URL, badge errors, manual isolation, focus, delayed load and cancellation');
console.log('PASS · exact intent, no DOM, consent, idle restart, deduplication, navigation, revocation, host status');

const delay=ms=>new Promise(r=>setTimeout(r,ms));
cache={};messages=[];failLog=false;boot();
const main='https://www.merchant.com/es/precios/';
current.url=main;
visit();await tick();
assert.equal(cache.automatic,undefined);
across=true;
for(const address of ['http://merchant.com/plans','https://merchant.com/checkout',
  'https://merchant.com/pricing?private=yes','https://merchant.com/pricing#account',
  'https://10.0.0.1/pricing','https://account.merchant.com/plans','https://private.internal/pricing',
  'https://app.merchant.com/pricing','https://merchant.com/user/pricing','https://user:pass@merchant.com/plans']){
  current.url=address;visit();await tick();
  assert.equal(cache.automatic,undefined);
}
focused=false;current.url=main;visit();await tick();assert.equal(messages.length,0);
focused=true;visit();await tick();assert.equal(messages.length,0);
current.url='https://www.merchant.com/account';
events.update(10,{url:current.url},current);await delay(1350);assert.equal(messages.length,0);
current.url=main;visit();await delay(1390);
assert.deepEqual(messages,[{domain:'www.merchant.com',route:'es/precios/',intent:'pricing',brief:true,detail:true}]);
const reviewed={...result,Public:{Months:0,Reason:'multiple',Terms:'/terms'}};
events.message({status:'review',result:reviewed});events.disconnect();await tick();
assert.equal(messages.length,1);assert.equal(cache.last.status,'review');
assert.equal(cache.last.offer.Public.Reason,'multiple');
assert.equal(cache.last.offer.First,0);
assert.equal(cache.last.offer.Renewal,0);
visit();await tick();assert.equal(cache.automatic.steps.at(-1),'cooldown');
const another='https://newshop.net/plans';
current.url=another;visit();await delay(1390);
assert.deepEqual(messages.at(-1),{domain:'newshop.net',route:'plans',intent:'pricing',brief:true,detail:true});
const generic={...result,Public:{Months:1,Reason:'verified',Terms:'/renewal-terms',Evidence:'First month €5.01',RenewalEvidence:'Renews at €10.01/month.'}};
events.message({status:'verified',result:generic});await tick();
assert.equal(messages.at(-1),'automatic:load:-');events.message({status:'shown'});await tick();
assert.equal(cache.last.status,'shown');
assert(!JSON.stringify(cache.last).includes('merchant.com'));
assert.equal(cache.pocket.length,2);
current.url=main;visit();await tick();assert.equal(cache.automatic.steps.at(-1),'cached');
assert.equal(cache.last.cached,true);assert.equal(messages.length,3);
cache.checks=Array(8).fill(Date.now());current.url='https://thirdsite.net/pricing';visit();await delay(1390);
assert.equal(cache.last.status,'limit');assert.equal(messages.length,3);
cache.checks=[];current.url='https://thirdsite.net/plans';visit();await tick();across=false;events.revoke();await delay(1390);
assert.equal(messages.length,3);assert.equal(cache.last.status,'off');
assert(!JSON.stringify(cache).includes('newshop.net'));
console.log('PASS · broad opt-in, private routes, focus, dwell, cross-site isolation, review, confirmed offer, budget and revocation');

cache={};messages=[];across=true;boot();current.url=another;
visit();await delay(1450);
events.message({status:'verified',result:{...generic,Public:{...generic.Public,RenewalEvidence:null}}});await tick();
assert.equal(cache.last.status,'rejected');assert.equal(messages.length,1);assert.equal(cache.last.offer,undefined);
console.log('PASS · missing supporting terms prevent confirmation and price caching');
const trial={...result,First:0,Renewal:1199,Public:{Months:3,Reason:'trial',Terms:'/terms',Plan:'solo',NewOnly:true,Evidence:'Individual €0 for 3 months then €11.99/month',RenewalEvidence:'Automatic billing after the trial.'}};
across=true;cache={};messages=[];boot();current.url=another;
visit();await delay(1410);
events.message({status:'brief',result:trial});await tick();
assert.equal(messages.at(-1),'automatic:load:-');
events.message({status:'shown'});await tick();
assert.equal(cache.last.offer.Public.Plan,'solo');
assert(cache.automatic.steps.includes('brief'));
assert(!cache.automatic.steps.includes('verified'));
cache={};messages=[];boot();visit();await delay(1410);
events.message({status:'brief',result:{...trial,Public:{...trial.Public,Plan:'anything'}}});await tick();
assert.equal(messages.length,1);assert.equal(cache.last.status,'rejected');
cache={};messages=[];boot();visit();await delay(1410);
focused=false;events.focus(-1);events.message({status:'brief',result:trial});await tick();
assert.equal(messages.length,1);
assert.equal(cache.automatic.steps.at(-1),'refocus');
focused=true;events.focus(7);await delay(145);
assert.equal(messages.at(-1),'automatic:load:-');
assert(cache.automatic.steps.includes('resumed'));
events.focus(-1);events.message({status:'shown'});await tick();
assert.equal(cache.last.status,'shown');
console.log('PASS · transient Chrome focus gap, fresh confirmation and uninterrupted receipt');
async function pendingTrial(){
  focused=true;across=true;cache={};messages=[];boot();visit();await delay(1400);
  assert.equal(messages.length,1);
  focused=false;events.focus(-1);events.message({status:'brief',result:trial});await tick();
}
await pendingTrial();await delay(2030);
assert.equal(messages.length,1);assert.equal(cache.last.status,'cancelled');
assert(traces.includes('trace:load:cancel-focus:-'));
await pendingTrial();events.activate({tabId:11,windowId:7});focused=true;await delay(110);
assert.equal(messages.length,1);assert.equal(cache.last.status,'cancelled');
assert(traces.includes('trace:load:cancel-tab:-'));
await pendingTrial();events.update(10,{status:'loading'},current);focused=true;await delay(110);
assert.equal(messages.length,1);assert.equal(cache.last.status,'cancelled');
assert(traces.includes('trace:load:cancel-navigation:-'));
await pendingTrial();across=false;events.revoke();focused=true;await delay(110);
assert.equal(messages.length,1);assert.equal(cache.last.status,'off');
assert(!JSON.stringify(cache).includes('newshop.net'));
console.log('PASS · persistent focus loss, tab change, navigation and revocation during final check');
console.log('PASS · named trial, invalid plan rejection and lost focus before desktop');
across=true;cache={};messages=[];boot();current.url=main;visit();await delay(1450);
const advisory={...result,First:0,Renewal:0,Public:{Months:0,Reason:'unknown',Terms:'/terms',Flags:['cancel'],Evidence:'Early termination fee applies.',FromTerms:true}};
events.message({status:'note',result:advisory});await tick();assert.equal(messages.at(-1),'automatic:load:-');
events.message({status:'shown'});await tick();assert.equal(cache.last.offer.Public.Flags[0],'cancel');
assert(cache.automatic.steps.includes('advisory'));assert.equal(cache.pocket.length,1);
current.url=another;across=false;events.revoke();await tick();assert.equal(cache.pocket.length,0);
console.log('PASS · fee evidence, foreground confirmation, session expiry on revocation');
const elements=Object.fromEntries([...load('panel.html').matchAll(/id="([^"]+)"/g)].map(m=>[m[1],{dataset:{}}]));
const document={getElementById:id=>elements[id]};
chrome.storage.onChanged=on('change');
let requested;
chrome.permissions.request=async perm=>{requested=structuredClone(perm);across=true;return true;};
chrome.permissions.remove=async perm=>{across=false;return true;};
runInNewContext(load('panel.js'),{document,chrome});
await tick();
assert.equal(elements.everywhere.checked,false);
assert.equal(requested,undefined);
elements.everywhere.checked=true;
await elements.everywhere.onchange();
assert.deepEqual(requested,{permissions:['tabs']});
assert.equal(elements.pilot.hidden,true);
cache.last={revision:7,status:'review',at:Date.now(),site:{domain:'newshop.net',intent:'pricing',route:'plans'},
  offer:{First:0,Renewal:1199,Public:{Months:3,Reason:'multiple',Terms:'/terms'}}};
events.change({last:{}},'session');await tick();
assert.equal(elements.price.textContent,'');
assert.equal(elements.proof.hidden,true);
assert.equal(elements.year.hidden,true);
assert.equal(elements.certainty.textContent,'No confirmed price');
cache.last.offer=generic;cache.last.status='shown';events.change({last:{}},'session');await tick();
assert.equal(elements.renewalEvidence.textContent,generic.Public.RenewalEvidence);
assert.equal(elements.certainty.textContent,'Price matched across two sources');
cache.last.revision=6;events.change({last:{}},'session');await tick();
assert.equal(elements.proof.hidden,true);
cache.last.revision=7;events.change({last:{}},'session');await tick();
assert.equal(elements.legal.href,'https://newshop.net/renewal-terms');
cache.last.offer=trial;cache.last.status='shown';events.change({last:{}},'session');await tick();
assert.equal(elements.summary.textContent,'Premium Individual');
assert(elements.first.textContent.includes('first-time'));
assert(elements.certainty.textContent.includes('Public trial'));
assert.equal(elements.renewalEvidence.textContent,trial.Public.RenewalEvidence);
assert(elements.year.textContent.includes('€107.91'));
assert(elements.terms.textContent.includes('automatic billing'));
cache.last.offer=advisory;events.change({last:{}},'session');await tick();
assert(elements.summary.textContent.includes('Leaving'));assert.equal(elements.year.hidden,true);
assert.equal(elements.evidence.textContent,'Early termination fee applies.');
assert.equal(elements.renewalEvidence.hidden,true);
assert.equal(elements.price.textContent,'');
assert.equal(elements.year.textContent,'');
current.url=main;events.change({last:{}},'session');await tick();
assert.equal(elements.proof.hidden,true);
assert.equal(elements.legal.hidden,true);
elements.everywhere.checked=false;await elements.everywhere.onchange();
assert.equal(across,false);
assert.equal(elements.pilot.hidden,false);
console.log('PASS · popup opt-in, public example, scoped links, stale offer hidden, return to limited mode');
