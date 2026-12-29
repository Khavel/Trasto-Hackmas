// Connect the packaged content code to the actual worker policy in memory.
// The Chrome runtime, foreground tab, merchant DOM and HTTP response are fake.
import assert from 'node:assert/strict';
import { runInNewContext } from 'node:vm';
import { bridge } from './bridge.mjs';
import { cardSelector,publicPage } from '../public.mjs';
import { priceParts } from '../offer.mjs';
import { followPrice } from '../follow.mjs';

export async function exerciseFlow(raw,manifest){
  const origin='https://coffeecup.example';
  const address=origin+'/pricing',grant=origin+'/*';
  const tab={id:47,active:true,incognito:false,url:address};
  const source={id:'fixture',url:'chrome-extension://fixture/panel.html'};
  const registration=new Map(),badges=[],events={},observers=[],alarms=new Map();
  let permitted=false,listener=null,fetches=0,checked=0,clock=0,count=0;
  let delay=null;
  const set=(f,n)=>{alarms.set(++count,{f,at:clock+n});return count;};
  const cancel=k=>alarms.delete(k);
  async function advance(milliseconds){
    const future=clock+milliseconds;
    for(;;){
      const next=[...alarms].filter(([,v])=>v.at<=future).sort((a,b)=>a[1].at-b[1].at)[0];
      if(!next)break;
      alarms.delete(next[0]);clock=next[1].at;await next[1].f();
    }
    clock=future;
  }
  const overlays=[];
  function make(tag){
    return {tag,style:{},textContent:'',childNodes:[],setAttribute(){},addEventListener(k,f){this[k]=f;},
      append(n){this.childNodes.push(n);},remove(){this.gone=true;},
      attachShadow(opts){assert.equal(opts.mode,'closed');return this;}};
  }
  const visible=()=>overlays.filter(x=>!x.gone);
  const element=(node,tag)=>node.tag===tag?node:node.childNodes.map(n=>element(n,tag)).find(Boolean);
  const words=node=>node.textContent+' '+node.childNodes.map(words).join(' ');
  const simple={nodeType:1,closest:()=>false,checkVisibility:()=>true,querySelector:()=>null,
    childElementCount:0,contains:()=>false};
  const headline={...simple,innerText:'€5 for the first month'};
  const foot={...simple,innerText:'',checkVisibility:()=>!!foot.innerText};
  const renewal={...simple,innerText:'Renewal terms',href:origin+'/renewal-terms',hasAttribute:()=>false,
    getAttribute:name=>name==='href'?'/renewal-terms':''};
  const merchant={...simple,querySelectorAll:s=>s===priceParts?[headline,foot]:s==='a[href]'?[renewal]:[]};
  const on=(k,f)=>{events[k]=f;};
  const scan=s=>{assert.equal(s,cardSelector);return [merchant];};
  const doc={documentElement:{querySelectorAll:scan},addEventListener:on,visibilityState:'visible',querySelectorAll:scan,
    createElement:make,body:{append(node){node.gone=false;if(!overlays.includes(node))overlays.push(node);}}};
  class Observer{
    constructor(f){this.call=f;observers.push(this);}
    disconnect(){this.disconnects=(this.disconnects||0)+1;}
    observe(root){assert.equal(root,doc.documentElement);}
  }
  const modify=()=>observers.at(-1).call([{type:'characterData',target:{nodeType:3,parentElement:{closest:()=>merchant}}}]);
  async function readDocument(url,options){
    fetches++;
    assert.equal(url,renewal.href);assert.equal(options.credentials,'omit');assert.equal(options.redirect,'error');
    if(delay)await delay;
    const value=new Response('€5 for the first month. Then €20/month.');
    return {status:200,url,type:'basic',redirected:false,headers:value.headers,body:value.body};
  }
  const win={addEventListener:on,navigation:{addEventListener:on}};
  const location={href:address};
  const runtime={
    id:'fixture',getURL:s=>'chrome-extension://fixture/'+s,getManifest:()=>manifest,
    sendMessage:m=>agent.answer(m,{id:'fixture',frameId:0,tab:{...tab},documentId:'demo-1',url:location.href,documentLifecycle:'active'}),
    onMessage:{addListener:f=>{listener=f;},removeListener:()=>{listener=null;}}
  };
  const page={document:doc,self:win,top:win,location,URL,AbortController,TextDecoder,MutationObserver:Observer,
    setTimeout:set,clearTimeout:cancel,chrome:{runtime},fetch:readDocument};
  const api={
    runtime,permissions:{contains:async({origins})=>permitted&&origins.length===1&&origins[0]===grant},
    action:{setBadgeText:async({text})=>{badges.push(text);}},
    tabs:{get:async()=>({...tab}),query:async()=>[{...tab}],sendMessage:async(id,msg)=>listener?.(msg,{id:'fixture'})},
    scripting:{
      getRegisteredContentScripts:async()=>[...registration.values()],
      unregisterContentScripts:async({ids})=>ids.forEach(k=>registration.delete(k)),
      registerContentScripts:async list=>list.forEach(item=>registration.set(item.id,item)),
      executeScript:async({files,world,target})=>{
        assert.equal(world,'ISOLATED');assert(permitted);assert.equal(tab.id,target.tabId);
        if(files[0]==='inspect.js')checked++;
        const result=await runInNewContext(raw(files[0]),page,{timeout:2000,contextCodeGeneration:{strings:false,wasm:false}});
        return [{frameId:0,documentId:'demo-1',result}];
      }
    }
  };
  const agent=bridge(api),message=(type)=>agent.answer({type,address},source);
  assert.equal((await message('sync')).here,address);
  assert.equal(await message('enable'),false);
  assert.equal(checked,0);assert.equal(observers.length,0);
  permitted=true;
  assert.equal((await message('read')).reason,'outside');
  assert.equal(await message('enable'),true);
  assert.equal(registration.size,1);
  assert.equal(observers.length,1);
  assert.equal((await message('read')).reason,'waiting');
  assert.equal(fetches,0);
  await advance(319);assert.equal(fetches,0);
  await advance(1);assert.equal(fetches,1);
  assert.equal(badges.at(-1),'↑');
  assert.equal(visible().length,1);
  assert.match(words(visible()[0]),/€5 → €20\/mo.*€225.*Linked renewal terms/u);
  assert.match(words(visible()[0]),/1 × €5 \+ 11 × €20 = €225.*€165 more/u);
  const firstWarning=visible()[0];
  // An unrelated re-render of the same price card must not eat the warning.
  // Remove it first, then restore it only after confirming the same price.
  await advance(1000);
  modify();
  assert.equal(visible().length,0);
  await advance(320);
  assert.equal(visible().length,1,'unchanged offer lost a visible warning');
  assert.equal(visible()[0],firstWarning,'resume the existing timer and expanded details');
  for(let i=0;i<30;i++)assert.equal((await message('read')).low,22500);
  assert.equal(fetches,1);
  assert.equal(visible().length,1);
  await advance(18679);
  assert.equal(visible().length,1);
  await advance(1);
  assert.equal(visible().length,0,'re-render must not extend notice duration');
  const before=checked;
  for(let i=0;i<500;i++)modify();
  await advance(320);
  assert.equal(checked,before+1);
  assert.equal(fetches,1);
  assert.equal(visible().length,0,'same offer did not nag');
  foot.innerText='Then €5/month.';
  modify();await advance(320);
  assert.equal(badges.at(-1),'');assert.equal(visible().length,0);
  foot.innerText='Then €17.50/month.';
  modify();await advance(320);
  assert.equal(visible().length,1);
  assert.match(words(visible()[0]),/€17\.50.*€197\.50.*On this page/u);
  assert.equal(fetches,1);
  const opened=element(visible()[0],'details');
  opened.open=true;
  opened.toggle();
  modify();await advance(320);
  assert.equal(visible().length,1);
  assert.equal(element(visible()[0],'details'),opened);
  await advance(23000);
  assert.equal(visible().length,1,'an open calculation stays visible');
  opened.open=false;
  opened.toggle();
  doc.visibilityState='hidden';events.visibilitychange();
  assert.equal(visible().length,0);
  const after=checked;
  modify();await advance(500);
  assert.equal(checked,after);
  doc.visibilityState='visible';events.visibilitychange();
  await advance(320);
  assert.equal(visible().length,0);
  foot.innerText='Then €18/month.';
  modify();await advance(320);
  assert.equal(visible().length,1);
  element(visible()[0],'button').click();
  assert.equal(visible().length,0);
  modify();await advance(320);
  assert.equal(visible().length,0,'explicit dismissal must survive another draw');
  tab.url=location.href=address+'?discount=1';
  events.currententrychange();
  await advance(320);
  assert.equal(badges.at(-1),'');
  assert.equal((await message('read')).reason,'outside');
  tab.url=location.href=address;
  events.currententrychange();
  await advance(320);
  assert.equal(await message('quiet'),true);
  assert.equal(registration.size,0);
  assert.equal(visible().length,0);
  assert.equal(listener,null);
  assert.equal(alarms.size,0);
  // Withdrawal during a pending document request must suppress delivery.
  foot.innerText='';
  let send;
  delay=new Promise(r=>{send=r;});
  let began;
  const started=new Promise(resolve=>{began=resolve;});
  page.fetch=async(...args)=>{began();return readDocument(...args);};
  assert.equal(await message('enable'),true);
  const pending=advance(320);
  await started;
  assert.equal(await message('quiet'),true);
  permitted=false;
  send();await pending;
  assert.equal(visible().length,0);
  assert.equal(badges.at(-1),'');
  assert.equal(registration.size,0);
  assert.equal(alarms.size,0);

  // The maximum number of automatic scans must survive an animated card.
  let seen=0,onMutation;
  const busy=followPrice({
    selector:cardSelector,root:doc.documentElement,clock:()=>clock,later:set,cancel,active:()=>true,
    observe:f=>{onMutation=f;return {observe(){},disconnect(){}};},clear(){},paint(){},read(){seen++;}
  });
  const unrelated={nodeType:1,closest:()=>false};
  const moved={type:'attributes',target:merchant};
  busy.start();await advance(320);
  for(let i=0;i<5000;i++)onMutation([{type:'attributes',target:unrelated}]);
  await advance(1000);assert.equal(seen,1);
  for(let i=0;i<50;i++){onMutation([moved]);await advance(350);}
  assert.equal(seen,12);
  await advance(60000);
  assert.equal(seen,13);
  busy.stop();
  assert.equal(alarms.size,0);
  assert.equal(publicPage(address).key,'custom');
  console.log('OK · popup to isolated document and back · one request per document, no duplicate, revoked mid-request, 12 scans/min');
}
