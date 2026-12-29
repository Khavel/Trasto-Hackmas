// Run the actual unpacked code with fake Chrome APIs. This is not a browser install.
import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { runInNewContext, Script } from 'node:vm';
import assert from 'node:assert/strict';
import { exerciseFlow } from './flow.test.mjs';
import { assemble } from './build.mjs';
import { sites } from '../routes.mjs';
import { siteKeys, permission } from './settings.mjs';

const dir=assemble();
const raw=name=>readFileSync(join(dir,name),'utf8');
const attached=readdirSync(dir,{recursive:true,withFileTypes:true}).filter(x=>x.isFile());
const manifest=JSON.parse(raw('manifest.json'));
assert.equal(manifest.manifest_version,3);
assert.equal(manifest.name,'Trasto · Fine print');
assert(raw('panel.html').includes('<html lang="en">'));
assert(raw('lab.html').includes('<html lang="en">'));
assert(raw('lab-es.html').includes('<html lang="es">'));
assert.equal(manifest.incognito,'not_allowed');
assert.deepEqual(manifest.permissions,['scripting','activeTab','storage']);
assert.deepEqual(manifest.optional_host_permissions,['https://*/*']);
const listed=JSON.parse(readFileSync(join(assemble({listedOnly:true}),'manifest.json'),'utf8'));
assert.deepEqual(listed.permissions,['scripting','storage']);
assert.deepEqual(listed.optional_host_permissions,['https://www.spotify.com/*','https://orbtile.com/*']);
for(const key of ['content_scripts','host_permissions','optional_permissions','externally_connectable','web_accessible_resources','update_url'])
  assert(!Object.hasOwn(manifest,key),key);
assert(manifest.content_security_policy.extension_pages.includes("connect-src 'none'"));
for(const name of Object.values(manifest.icons))assert(attached.some(item=>item.name===name));
for(const file of attached){
  if(!/\.(js|html|css)$/u.test(file.name))continue;
  const text=raw(file.name);
  assert(!/sendNativeMessage|\.storage\??\.(?:local|sync|managed)/u.test(text),file.name);
  assert(!/\b(?:eval|XMLHttpRequest|sendBeacon|localStorage|indexedDB|sessionStorage|WebSocket|setInterval|innerHTML|nativeMessaging)\b|\.cookie\b|<all_urls>|history\.|\.storage\.|FileReader|clipboard|\.captureVisibleTab\b/iu.test(text),file.name);
  if(file.name!=='wake.js')assert(!/\bfetch\b/u.test(text),file.name);
  else{
    assert.equal(text.match(/\bfetch\(/gu).length,1);
    for(const rule of ["credentials:'omit'","referrerPolicy:'no-referrer'","redirect:'error'","mode:'same-origin'"])assert(text.includes(rule));
  }
  if(file.name.endsWith('.js'))new Script(text,{filename:file.name});
  if(file.name.endsWith('.html'))assert(!/<script>|<script src="https?:|<form|on(?:input|click|load)=/ui.test(text));
}
for(const name of ['worker.js','panel.js']){
  const text=raw(name);
  assert(!/innerText|querySelector(All)?\(|document\.body|\.textContent\b(?!\s*=)/u.test(text),name);
}
assert(!/\.scripting|getElement|innerText|\.permissions|\.tabs\./u.test(raw('wake.js')));
assert(!/chrome\.|\.runtime|\.textContent|innerHTML|\.value\b|\.href\s*=/u.test(raw('inspect.js')));
assert(!/\.scripting|\.tabs\./u.test(raw('panel.js')));

function run(file,scope){
  return runInNewContext(raw(file),scope,{filename:file,timeout:3000,contextCodeGeneration:{strings:false,wasm:false}});
}
const fakeTime=new Date('2026-12-27T13:00:00Z');
class Clock extends Date{
  constructor(...args){if(args.length)super(...args);else super(fakeTime);}
}
const chosen='away',url=sites[chosen].address;
const wakeSignals=[];
const events={};
const on=(key,fn)=>{events[key]=fn;};
const global={navigation:{addEventListener:on},addEventListener:on};
const document={visibilityState:'hidden',addEventListener:on,documentElement:{}};
const location={href:url};
let change,queued=null,disconnects=0,stopListener;
class Watch{
  constructor(fn){change=fn;}
  observe(root,how){assert.equal(root,document.documentElement);assert(how.characterData&&how.childList);}
  disconnect(){disconnects++;}
}
const wake={self:global,top:global,document,location,URL,AbortController,MutationObserver:Watch,
  setTimeout:fn=>{queued=fn;return 1;},clearTimeout:()=>{queued=null;},
  chrome:{runtime:{id:'local',onMessage:{addListener:fn=>{stopListener=fn;},removeListener:()=>{}},
    sendMessage:async msg=>{wakeSignals.push(msg.type);return {state:'quiet'};}}}};
const drain=async()=>{const fn=queued;queued=null;if(fn)await fn();};
run('wake.js',wake);
assert.deepEqual(wakeSignals,[]);
document.visibilityState='visible';
events.visibilitychange();
for(let i=0;i<2000;i++){events.pageshow();events.currententrychange();}
await drain();
assert.deepEqual(wakeSignals,['wake']);
const mutated=inside=>[{type:'characterData',target:{nodeType:3,parentElement:{closest:()=>inside}}}];
change(mutated(false));
assert(!queued);
for(let i=0;i<500;i++)change(mutated(true));
assert.deepEqual(wakeSignals,['wake','leave']);
await drain();
assert.deepEqual(wakeSignals,['wake','leave','wake']);
location.href+='?q=1';
events.currententrychange();
events.popstate();
assert.deepEqual(wakeSignals,['wake','leave','wake','leave']);
location.href=url;
events.currententrychange();
await drain();
events.pagehide();
assert.deepEqual(wakeSignals,['wake','leave','wake','leave','wake','leave']);
assert.equal(disconnects,2);
events.pageshow();
stopListener({type:'disarm',address:url},{id:'local'});
await drain();
assert(!wake.__trastoLens);
const forbidden={get visibilityState(){throw Error('wrong location');},addEventListener:on};
run('wake.js',{...wake,document:forbidden,location:{href:url+'#wrong'}});
run('wake.js',{...wake,document:forbidden,top:{}});
assert.equal(wakeSignals.length,6);


const tab={id:7,active:true,incognito:false,url};
const source=()=>({id:'local',tab:{...tab},frameId:0,documentId:'this-document',documentLifecycle:'active',url:tab.url});
const options={id:'local',url:'chrome-extension://local/panel.html'};
const triggers={},listen=k=>({addListener:f=>{triggers[k]=f;}});
const grants=new Set(),records=new Map(),badges=new Map();
const configured=siteKeys.map(k=>permission(k).origins[0]);
const custom='https://shop.example/pricing',disarmed=[];
configured.push('https://shop.example/*');
const calls=[];
let response={state:'alert',first:499,duration:1,renewal:999,upTo:false,plan:'away',ends:null,raw:'never send me',low:1};
let inject=async({target})=>[{frameId:0,documentId:target.documentIds?.[0]??'doc',result:response}];
let grant=true;
const api={
  permissions:{
    onAdded:listen('changed'),onRemoved:listen('removed'),
    contains:async x=>x.origins.length===1&&grants.has(x.origins[0]),
    getAll:async()=>({origins:[...grants]}),
    request:async x=>{assert.equal(x.origins.length,1);assert(configured.includes(x.origins[0]));
      if(grant){grants.add(x.origins[0]);triggers.changed(x);}return grant;},
    remove:async x=>{const ok=grants.delete(x.origins[0]);triggers.removed();return ok;}
  },
  runtime:{
    id:'local',getManifest:()=>manifest,getURL:path=>'chrome-extension://local/'+path,
    onMessage:listen('msg'),onInstalled:listen('installed'),onStartup:listen('startup'),
    sendMessage:m=>message(m,options)
  },
  action:{setBadgeText:async({tabId,text})=>badges.set(tabId,text)},
  scripting:{
    getRegisteredContentScripts:async({ids})=>Array.from(records.values()).filter(r=>ids.includes(r.id)),
    registerContentScripts:async list=>{
      assert.equal(list.length,1);
      const item=list[0];
      assert(!records.has(item.id));
      assert.equal(item.world,'ISOLATED');
      assert.equal(item.allFrames,false);
      assert.equal(item.persistAcrossSessions,true);
      assert.equal(item.runAt,'document_idle');
      assert.deepEqual([...item.js],['wake.js']);
      assert.deepEqual([...item.matches],[item.id.startsWith('trasto-choice-')?custom:sites[item.id.slice(7)].address]);
      records.set(item.id,item);
    },
    unregisterContentScripts:async({ids})=>{assert.equal(ids.length,1);assert(records.delete(ids[0]));},
    executeScript:async option=>{
      if(option.files[0]==='wake.js')return [];
      calls.push(option.target);
      assert.equal(option.world,'ISOLATED');
      assert.equal(option.target.tabId,tab.id);
      if(option.target.frameIds)assert.deepEqual([...option.target.frameIds],[0]);
      else assert.deepEqual([...option.target.documentIds],['this-document']);
      assert.deepEqual([...option.files],['inspect.js']);
      return inject(option);
    }
  },
  tabs:{
    sendMessage:async(id,m)=>{assert.equal(id,tab.id);assert.equal(m.type,'disarm');disarmed.push(m.address);},
    get:async id=>{assert.equal(id,tab.id);return {...tab};},
    query:async query=>{
      assert((query.active&&query.currentWindow)||query.url===custom||siteKeys.some(k=>sites[k].address===query.url));
      return query.url&&query.url!==tab.url?[]:[{...tab}];
    }
  }
};
function message(m,s){
  return new Promise(resolve=>assert.equal(triggers.msg(m,s,resolve),true));
}
const read=()=>message({type:'read'},options);
const sync=()=>message({type:'sync'},options);
const signal=()=>message({type:'wake'},source());

run('worker.js',{chrome:api,URL,Date:Clock});
assert.deepEqual(Object.keys(triggers).sort(),['changed','installed','msg','removed','startup']);
triggers.installed();triggers.startup();
assert.equal((await sync()).away,false);
assert.equal(records.size,0);
assert.equal((await read()).reason,'outside');
assert.equal((await signal()).reason,'outside');
assert.equal(calls.length,0);
assert(await api.permissions.request(permission(chosen)));
await Promise.all(Array.from({length:16},sync));
assert.equal(records.size,0);
assert.equal(await message({type:'enable',address:url},options),true);
assert.equal(records.size,1);
assert.deepEqual([...records.get('trasto-away').matches],[url]);
assert.equal((await signal()).low,11488);
assert.equal(calls.length,1);
assert.equal(badges.get(7),'↑');
const fact=await read();
assert(!JSON.stringify(fact).includes('never send'));
assert.equal(fact.low,11488);
assert.equal(calls.length,2);
assert.equal(await message({type:'read'},source()),null);
assert.equal(await message({type:'sync'},source()),null);
for(const patch of [{id:'foreign'},{documentLifecycle:'cached'},{documentId:''},{frameId:1},{tab:null},
    {tab:{...tab,incognito:true}},{tab:{...tab,active:false}},{url:url+'?x=1'},{url:sites.music.address}])
  assert.equal(await message({type:'wake'},{...source(),...patch}),null);
for(const change of [{active:false},{incognito:true},{pendingUrl:url+'/account'},{url:url+'/'},{url:undefined}]){
  const before={...tab};
  Object.assign(tab,change);
  assert.equal((await read()).reason,'outside');
  Object.assign(tab,before);
  delete tab.pendingUrl;
}
assert.equal(calls.length,2);
const earlier=response;
for(const bad of [{plan:'duo'},{duration:0},{renewal:'999'},{state:'quiet'},{upTo:null},{ends:'1999-12-01'}]){
  response={...earlier,...bad};
  assert.equal((await read()).state,'unknown');
  assert.equal(badges.get(7),bad.ends?'?':'');
}
response=earlier;
const regular=inject;
inject=async()=>[{frameId:1,result:response}];
assert.equal((await read()).state,'unknown');
inject=async()=>{throw Error('permission removed');};
assert.equal((await read()).reason,'interrupted');
assert.equal(badges.get(7),'');
let release,began;
const started=new Promise(resolve=>{began=resolve;});
inject=async option=>{began();await new Promise(r=>{release=r;});return regular(option);};
const oldScan=read();
await started;
tab.url=sites.music.address;
release();
assert.equal((await oldScan).reason,'outside');
assert.equal(badges.get(7),'');
tab.url=url;
inject=regular;
assert.equal((await read()).low,11488);
assert.equal(await message({type:'leave'},source()),null);
assert.equal(badges.get(7),'');

const simple={closest:()=>false,checkVisibility:()=>true,querySelector:()=>null,childElementCount:0};
const fields={'span.kicker':'Orbtile Away','div.amount > b':'€4.99','div.amount > span':'/ month',
  'p.away-price-note':'With an Orbtile licence: 50% off, forever. Without a licence: €4.99 for your first month, then €9.99/month.'};
const mainDoc={visibilityState:'visible',querySelectorAll:s=>s===sites.away.scope?[{
  ...simple,querySelectorAll:key=>[{...simple,innerText:fields[key]}]
}]:[]};
const targetPage={URL,self:global,top:global,document:mainDoc,location,Date:Clock};
const actual=run('inspect.js',targetPage);
assert.equal(actual.high,11488);
assert.equal(run('inspect.js',{...targetPage,top:{}}).reason,'outside');
assert.equal(run('inspect.js',{...targetPage,location:{href:url+'/'}}).reason,'outside');
response=actual;
const mockNode=()=>({dataset:{},children:[],textContent:'',append(...parts){this.children.push(...parts);},
  replaceChildren(){this.children=[];},setAttribute(k,v){this[k]=v;}});
const dom=new Map(Array.from(raw('panel.html').matchAll(/ id="([^"]+)"/gu),match=>[match[1],mockNode()]));
const get=id=>dom.get(id);
get('manual').parentElement={href:'lab.html',hasAttribute:key=>key==='href'};
const panel={document:{createElement:mockNode,getElementById:get,documentElement:{}},chrome:api,URL};
await run('panel.js',panel);
assert.equal(get('choices').open,false);
assert.equal(get('music').checked,false);
assert.equal(get('away').checked,true);
assert.equal(get('proof').hidden,false);
assert.equal(get('price').textContent,'€114.88 for 12 payments');
assert.equal(get('summary').textContent,'The price goes up.');
assert.equal(get('tally').textContent,'1 of 2');
assert.equal(get('manual').parentElement.href,'lab.html');
const checksBefore=calls.length;
get('language').onclick();
assert.equal(get('manual').parentElement.href,'lab-es.html');
assert.equal(get('tally').textContent,'1 de 2');
assert.equal(panel.document.documentElement.lang,'es');
assert(get('price').textContent.includes('114,88'));
assert(!get('why').textContent.includes('licence'));
get('language').onclick();
assert.equal(calls.length,checksBefore);
assert.equal(get('price').textContent,'€114.88 for 12 payments');
assert.equal(get('choices').open,false);
get('away').checked=false;
await get('away').onchange();
assert(get('proof').hidden);
assert.equal(get('price').textContent,'');
assert.equal(records.size,0);
assert.equal(badges.get(7),'');
const count=calls.length;
await signal();
assert.equal(calls.length,count);
grant=false;
get('music').checked=true;
await get('music').onchange();
assert(!get('music').checked);
assert.equal(records.size,0);
grant=true;
get('music').checked=true;
await get('music').onchange();
assert.equal(records.size,1);
assert.deepEqual([...records.get('trasto-music').matches],[sites.music.address]);
tab.url=sites.music.address;
response={state:'alert',first:1199,duration:3,renewal:1699,upTo:true,plan:'duo',ends:'2026-12-31'};
await run('panel.js',panel);
assert(!get('proof').hidden);
assert.equal(get('price').textContent,'€188.88 – €203.88 for 12 payments');
assert(get('first').textContent.startsWith('Up to 3 months'));
assert(get('why').textContent.includes('2026-12-31'));
get('language').onclick();
assert(get('price').textContent.includes('188,88'));
assert(get('price').textContent.includes('203,88'));
assert(get('why').textContent.includes('31/12/2026'));
fakeTime.setTime(Date.parse('2026-12-30T23:00Z'));
await run('panel.js',panel);
assert(get('proof').hidden);
assert(get('choices').open);
assert.equal(get('price').textContent,'');
get('language').onclick();
assert.equal(get('price').textContent,'');
assert(get('proof').hidden);
assert.equal(badges.get(tab.id),'?');
await api.permissions.remove(permission('music'));
await sync();
assert.equal(records.size,0);
// Generic page approval requires the foreground page and its exact Chrome
// host grant. A relaunch recovers the registration, not a browsing log.
tab.url=custom;
response={state:'alert',first:500,renewal:2000,duration:1,upTo:false,plan:'monthly',ends:null,source:'link',body:'do not export'};
await run('panel.js',panel);
assert.equal(get('custom').children.length,1);
const toggle=()=>get('custom').children[0].children[1];
assert(!toggle().checked);
assert.equal((await signal()).reason,'outside');
assert.equal(await message({type:'enable',address:custom},options),false);
assert.equal(await message({type:'enable',address:custom},source()),null);
toggle().checked=true;
await toggle().onchange();
assert(toggle().checked);
assert.equal(get('price').textContent,'€225 for 12 payments');
assert(get('why').textContent.includes('Linked renewal terms'));
assert.equal(records.size,1);
assert.deepEqual([...records.values()][0].matches[0],custom);
assert.equal((await signal()).low,22500);
assert(!JSON.stringify(await read()).includes('do not export'));
tab.url=custom.replace('/pricing','/offers');
assert.equal((await signal()).reason,'outside');
assert.equal(await message({type:'enable',address:tab.url},options),false);
assert(!(await sync()).here);
tab.url=custom+'?ref=1';
assert.equal(await signal(),null);
assert.equal((await read()).reason,'outside');
tab.url=custom;
triggers.startup();
assert.equal((await sync()).custom.length,1);
toggle().checked=false;
await toggle().onchange();
assert.equal(records.size,0);
assert(!grants.has('https://shop.example/*'));
assert(disarmed.includes(custom));
assert.equal(get('price').textContent,'');
assert.equal((await signal()).reason,'outside');
for(const address of ['https://shop.example/login','http://shop.example/pricing','https://shop.example/pricing#pay',
    'https://localhost/pricing','https://192.0.2.1/plans']){
  tab.url=address;
  assert(!(await sync()).here);
  assert.equal(await message({type:'enable',address},options),false);
}
assert.equal(badges.get(tab.id),'');
// Popup closed after a switch click and before Chrome resolved request().
tab.url=url;
const prepare=()=>message({type:'prepare',address:url},options);
const addAway=()=>triggers.changed(permission('away'));
assert.equal(await message({type:'prepare',address:url},source()),null);
grants.add(permission('away').origins[0]);
addAway();
assert.equal((await sync()).away,false);
await prepare();
await message({type:'cancel',address:url},options);
addAway();
assert.equal((await sync()).away,false);
await prepare();
fakeTime.setTime(fakeTime.getTime()+61000);
addAway();
assert.equal((await sync()).away,false);
await prepare();
triggers.changed({origins:['https://*/*']});
assert.equal((await sync()).away,false);
addAway();
assert.equal((await sync()).away,true);
await message({type:'quiet',address:url},options);
const upgrade={reason:'update',previousVersion:'0.3.2'};
triggers.installed(upgrade);
assert.equal((await sync()).away,false,'general builds never infer a choice');
const repair=assemble({recoverAway:true});
const cache={},packets=[];
api.storage={session:{set:async values=>Object.assign(cache,values),get:async k=>({[k]:cache[k]})}};
api.tabs.onUpdated=listen('updated');
api.tabs.onActivated=listen('activated');
api.runtime.sendNativeMessage=async (name,packet)=>{
  assert.equal(name,'io.trasto.lens');
  packets.push(JSON.parse(JSON.stringify(packet)));
  return {status:'shown'};
};
runInNewContext(readFileSync(join(repair,'worker.js'),'utf8'),{chrome:api,URL,Date:Clock});
triggers.installed({reason:'install'});
assert.equal((await sync()).away,false);
grants.clear();
grants.add('https://*/*');
triggers.installed(upgrade);
assert.equal((await sync()).away,false);
grants.clear();
grants.add(permission('away').origins[0]);
triggers.installed(upgrade);
assert.equal((await sync()).away,true);
await message({type:'quiet',address:url},options);
triggers.installed({reason:'update',previousVersion:'0.3.3'});
assert.equal((await sync()).away,true);
const waitEvents=()=>new Promise(done=>setImmediate(done));
const oldExecute=api.scripting.executeScript;
let boot=0;
api.scripting.executeScript=async opt=>{
  if(opt.files[0]==='wake.js')boot++;
  return oldExecute(opt);
};
const visit=t=>triggers.updated(tab.id,{status:'complete'},t);
for(const patch of [{active:false},{incognito:true},{url:undefined},{url:url+'?bad'}, {url:custom}])visit({...tab,...patch});
await waitEvents();
assert.equal(boot,0);
visit({...tab});
await waitEvents();
assert.equal(boot,1);
const registration=records.get('trasto-away');
delete registration.world;
delete registration.runAt;
triggers.activated({tabId:tab.id});
await waitEvents();
assert.equal(boot,2);
response=earlier;
const diagnostic=()=>message({type:'diagnostic'},options);
const shown=()=>message({type:'shown'},source());
assert.equal((await message({type:'wake'},{...source(),tab:{...tab,url:undefined}})).low,11488);
assert.equal((await diagnostic()).last.stage,'alert');
assert.equal(await message({type:'shown'},{...source(),documentId:'other'}),false);
assert.equal(await shown(),true);
assert.equal(await shown(),false);
assert.deepEqual(packets,[{v:1,currency:'EUR',first:499,renewal:999,duration:1,upTo:false,plan:'away'}]);
response={state:'unknown',reason:'missing'};
await read();
assert.equal((await diagnostic()).last.desktop,'shown');
assert.equal((await diagnostic()).last.stage,'card');
assert(!/https|999|never send|this-document/.test(JSON.stringify(cache).replaceAll(/"at":\d+/g,'')));
runInNewContext(readFileSync(join(repair,'worker.js'),'utf8'),{chrome:api,URL,Date:Clock});
assert.equal((await diagnostic()).last.stage,'card');
response=earlier;
await signal();
api.runtime.sendNativeMessage=async()=>{throw Error('offline');};
assert.equal(await shown(),true);
assert.equal((await diagnostic()).last.desktop,'unavailable');
await signal();
await message({type:'quiet',address:url},options);
assert.equal(await shown(),false);
visit({...tab});
await waitEvents();
assert.equal(boot,2);
console.log('OK · foreground recovery, worker restart, desktop acknowledgement, offline fallback, no duplicate or revoked delivery');
triggers.installed({reason:'update',previousVersion:'0.3.4'});
assert.equal((await sync()).away,false);
console.log('OK · interrupted popup, cancelled consent, expired intent, exact grant and one-time migration');
await exerciseFlow(raw,manifest);
console.log('OK · unpacked MV3 · '+attached.length+' files · isolated simulations of host grants, worker, badge, cancellation, expiry and panel');
