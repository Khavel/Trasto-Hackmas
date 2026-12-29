import { sites } from '../routes.mjs';
import { publicPage } from '../public.mjs';
import { madridDay } from '../calendar.mjs';
import { estimate } from '../prices.mjs';
import { siteKeys, accessFor, maxChoices } from './settings.mjs';

const choices=Array.from({length:maxChoices},(_,i)=>'trasto-choice-'+i);
const owned=[...siteKeys.map(key=>'trasto-'+key),...choices];
const registration=(page,id)=>({
  id,matches:[page.address],js:['wake.js'],runAt:'document_idle',allFrames:false,
  world:'ISOLATED',persistAcrossSessions:true
});
const unknown=reason=>({state:'unknown',reason});
const reasons=['missing','changed','conflict','eligibility','expired','format','period','outside','unverified','multiple','waiting'];
function reduced(found,key,day){
  if(found?.state==='unknown')return unknown(reasons.includes(found.reason)?found.reason:'changed');
  if(!found||!(key==='custom'?found.plan==='monthly'&&['link','page'].includes(found.source):
    key==='away'?found.plan==='away':['solo','duo'].includes(found.plan))||
      typeof found.upTo!=='boolean')return unknown('changed');
  const {first,renewal,duration,upTo,plan,ends}=found;
  if(ends!==null&&(!/^\d{4}-\d\d-\d\d$/u.test(ends)||typeof ends!=='string'||ends<=day))return unknown('expired');
  const model=estimate({first,renewal,duration,upTo});
  if(model.state==='unknown'||model.state!==found.state)return unknown('changed');
  return {...model,plan,ends,source:key==='custom'?found.source:'page'};
}
const liveTab=tab=>Number.isInteger(tab?.id)&&tab.id>=0&&!tab.incognito&&tab.active&&
  (!tab.pendingUrl||tab.pendingUrl===tab.url);
function describes(item,page){
  return page&&item.matches?.length===1&&item.matches[0]===page.address&&
    (page.key==='custom'?choices.includes(item.id):item.id==='trasto-'+page.key)&&
    item.js?.length===1&&item.js[0]==='wake.js'&&!item.allFrames&&(item.world??'ISOLATED')==='ISOLATED'&&
    (item.runAt??'document_idle')==='document_idle'&&item.persistAcrossSessions!==false;
}

export function bridge(api,now=()=>new Date()){
  const allowed=page=>api.permissions.contains(accessFor(page));
  const scripts=()=>api.scripting.getRegisteredContentScripts({ids:owned});
  const currentTab=async()=>(await api.tabs.query({active:true,currentWindow:true}))[0];
  const customAllowed=()=>api.runtime.getManifest().optional_host_permissions.includes('https://*/*');
  const acceptable=page=>!!page&&(page.key!=='custom'||customAllowed());
  async function armed(page){
    return acceptable(page)&&(await allowed(page))&&(await scripts()).some(s=>describes(s,page));
  }
  const scans=new Map();
  // Bounded diagnostics. One entry per built-in adapter and one for all
  // custom sites together. No URLs, document IDs, text, amounts or visit log.
  const recent=new Map(), offers=new Map();
  let paired=false,sendOffer;
  async function record(page,stage,desktop=''){
    const key='last_'+page.key;
    const value={stage,desktop,at:now().getTime()};
    recent.set(key,value);
    try{await api.storage?.session.set({[key]:value});}catch{/* worker memory only */}
  }
  async function diagnostic(){
    const tab=await currentTab(), page=liveTab(tab)&&publicPage(tab.url);
    if(!acceptable(page))return {paired};
    const key='last_'+page.key;
    let last=recent.get(key);
    try{last??=(await api.storage?.session.get(key))?.[key];}catch{}
    return {paired,grant:await allowed(page),registered:(await scripts()).some(s=>describes(s,page)),last};
  }
  async function deliver(page,tab,documentId){
    const offer=offers.get(tab.id);
    if(!offer||offer.doc!==documentId||offer.address!==page.address||
        now().getTime()-offer.at>5000)return false;
    offers.delete(tab.id);
    const fresh=await api.tabs.get(tab.id);
    if(!liveTab(fresh)||fresh.url!==page.address||!(await armed(page)))return false;
    let status='';
    if(paired){
      status='unavailable';
      try{
        const reply=await sendOffer(offer.packet);
        if(['shown','quiet','offline','rejected'].includes(reply?.status))status=reply.status;
      }catch{/* The page card stays visible without a desktop host. */}
    }
    await record(page,'card',status);
    return true;
  }
  // A Chrome grant prompt can outlive the action popup. Remember a single
  // explicit switch click in memory, never a browsing log or a host wildcard.
  let intent=null;
  async function clear(tabId){
    scans.delete(tabId);
    offers.delete(tabId);
    await api.action.setBadgeText({tabId,text:''});
  }
  async function disarm(item,page){
    await api.scripting.unregisterContentScripts({ids:[item.id]});
    if(!page)return;
    const tabs=await api.tabs.query({url:page.address}).catch(()=>[]);
    for(const tab of tabs){
      if(tab.url!==page.address||tab.incognito||!Number.isInteger(tab.id))continue;
      await clear(tab.id).catch(()=>{});
      await api.tabs.sendMessage(tab.id,{type:'disarm',address:page.address},{frameId:0}).catch(()=>{});
    }
  }
  async function sync(){
    // Never auto-enable a page because a host permission happens to exist.
    const result={music:false,away:false,custom:[]};
    for(const item of await scripts()){
      const page=publicPage(item.matches?.[0]);
      if(!acceptable(page)||!describes(item,page)||!(await allowed(page))){
        await disarm(item,page);
        continue;
      }
      if(page.key==='custom')result.custom.push(page.address);
      else result[page.key]=true;
    }
    return result;
  }
  async function update(address,enable){
    const page=publicPage(address);
    if(!acceptable(page)||!(await allowed(page)))return false;
    const list=await scripts();
    const item=list.find(s=>describes(s,page));
    if(!enable){
      if(item)await disarm(item,page);
      return true;
    }
    const tab=await currentTab();
    const here=liveTab(tab)&&tab.url===address;
    if(page.key==='custom'&&!here)return false;
    if(!item){
      const id=page.key==='custom'?choices.find(k=>!list.some(s=>s.id===k)):'trasto-'+page.key;
      if(!id||list.some(s=>publicPage(s.matches?.[0])?.origin===page.origin))return false;
      await api.scripting.registerContentScripts([registration(page,id)]);
    }
    if(!await armed(page))return false;
    if(here){
      // The current page is already loaded. Don't make the user reload.
      const fresh=await api.tabs.get(tab.id).catch(()=>null);
      if(liveTab(fresh)&&fresh.url===address)await api.scripting.executeScript({
        target:{tabId:tab.id,frameIds:[0]},world:'ISOLATED',files:['wake.js']
      }).catch(()=>{});
    }
    return true;
  }
  let pending=Promise.resolve();
  function serialize(operation){
    const next=pending.then(operation,operation);
    pending=next.then(()=>{},()=>{});
    return next;
  }
  const reconcile=()=>serialize(sync);
  async function inspect(tab,documentId){
    if(!liveTab(tab))return unknown('outside');
    const page=publicPage(tab.url),tabId=tab.id;
    if(!acceptable(page)){await clear(tabId);return unknown('outside');}
    const prior=scans.get(tabId);
    if(!documentId&&prior?.address===page.address&&prior.request)return prior.request;
    const batch={address:page.address};
    let assigned=false;
    scans.set(tabId,batch);
    const current=()=>scans.get(tabId)===batch;
    async function stillHere(){
      const fresh=await api.tabs.get(tabId);
      return liveTab(fresh)&&fresh.url===page.address&&(await armed(page))&&current();
    }
    async function run(){
      try{
        if(!(await stillHere()))return unknown('outside');
        const target=documentId?{tabId,documentIds:[documentId]}:{tabId,frameIds:[0]};
        const frames=await api.scripting.executeScript({target,world:'ISOLATED',files:['inspect.js']});
        if(frames.length!==1||frames[0].frameId!==0||
           (documentId&&frames[0].documentId!==documentId)||!(await stillHere()))return unknown('outside');
        const data=reduced(frames[0].result,page.key,madridDay(now()));
        if(data.reason==='waiting'){assigned=true;return data;}
        const text=data.state==='alert'?'↑':['unverified','conflict','expired'].includes(data.reason)?'?':'';
        await api.action.setBadgeText({tabId,text});
        assigned=true;
        if(!current())return unknown('outside');
        return data;
      }finally{
        if(current()){
          scans.delete(tabId);
          if(!assigned)await api.action.setBadgeText({tabId,text:''}).catch(()=>{});
        }
      }
    }
    batch.request=run();
    return batch.request;
  }
  async function answer(msg,sender){
    if(sender?.id!==api.runtime.id)return null;
    if(!sender.tab&&sender.url===api.runtime.getURL('panel.html')){
      if(msg?.type==='diagnostic')return diagnostic();
      if(msg?.type==='read')return inspect(await currentTab());
      if(msg?.type==='sync'){
        const data=await reconcile();
        if(customAllowed()){
          const tab=await currentTab();
          const page=liveTab(tab)&&publicPage(tab.url);
          if(page?.key==='custom'&&data.custom.length<maxChoices&&
             !data.custom.some(a=>publicPage(a).origin===page.origin))data.here=page.address;
        }
        return data;
      }
      if(msg?.type==='prepare'){
        const page=publicPage(msg.address);
        if(!acceptable(page))return false;
        intent={page,at:now().getTime()};
        return true;
      }
      if(['cancel','quiet','enable'].includes(msg?.type)){
        if(intent?.page.address===msg.address)intent=null;
        if(msg.type==='cancel')return true;
        return serialize(()=>update(msg.address,msg.type==='enable'));
      }
      return null;
    }
    const tab=sender.tab;
    if(!tab||tab.incognito||sender.frameId!==0||
      typeof sender.documentId!=='string'||!sender.documentId||!Number.isInteger(tab.id)||tab.id<0)return null;
    if(msg?.type==='leave'){
      await clear(tab.id);
      return null;
    }
    if(!['wake','shown'].includes(msg?.type)||!publicPage(sender.url)||
      (tab.url!==undefined&&sender.url!==tab.url)||tab.active===false||
      (sender.documentLifecycle&&sender.documentLifecycle!=='active'))return null;
    const page=publicPage(sender.url);
    const fresh=await api.tabs.get(tab.id);
    if(!liveTab(fresh)||fresh.url!==sender.url||!acceptable(page))return null;
    if(msg.type==='shown')return deliver(page,fresh,sender.documentId);
    offers.delete(tab.id);
    // The response is addressed to our isolated top-frame script only.
    try{
      const data=await inspect(fresh,sender.documentId);
      if(data.state==='alert'){
        const {first,renewal,duration,upTo,plan}=data;
        if(offers.size>=16)offers.delete(offers.keys().next().value);
        offers.set(tab.id,{doc:sender.documentId,address:page.address,at:now().getTime(),
          packet:{v:1,currency:'EUR',first,renewal,duration,upTo,plan}});
      }
      await record(page,data.reason??data.state);
      return data;
    }catch{await record(page,'interrupted');return unknown('interrupted');}
  }
  function listen({recoverAway=false,desktop}={}){
    paired=typeof desktop==='function';
    sendOffer=desktop;
    // Dynamic registrations may miss an already loaded document. Repeat
    // only the idempotent bootstrap, never a read, on the exact approved route.
    async function resume(tab){
      if(!liveTab(tab)||!tab.url)return;
      const page=publicPage(tab.url);
      if(!acceptable(page)||!(await armed(page)))return;
      const fresh=await api.tabs.get(tab.id);
      if(!liveTab(fresh)||fresh.url!==page.address)return;
      try{
        await api.scripting.executeScript({target:{tabId:tab.id,frameIds:[0]},world:'ISOLATED',files:['wake.js']});
      }catch{await record(page,'injection');}
    }
    api.tabs.onUpdated?.addListener((id,change,tab)=>{
      if(change.status==='complete'||change.url)void resume(tab).catch(()=>{});
    });
    api.tabs.onActivated?.addListener(({tabId})=>void api.tabs.get(tabId).then(resume).catch(()=>{}));
    api.runtime.onMessage.addListener((message,sender,respond)=>{
      answer(message,sender).then(respond,()=>respond(unknown('interrupted')));
      return true;
    });
    const restore=()=>void reconcile().catch(()=>{});
    api.runtime.onInstalled.addListener(details=>{
      // Only a locally opted-in repair build can restore this specific
      // approved page on migration. Never infer consent from a broad grant.
      const migration=details?.reason==='update'&&['0.3.2','0.3.3'].includes(details.previousVersion);
      // Chrome for Testing loads a command-line extension as a fresh install.
      // Its isolated fixture predeclares this origin. Our user builds do not.
      const isolated=details?.reason==='install'&&
        api.runtime.getManifest().host_permissions?.includes(accessFor(publicPage(sites.away.address)).origins[0]);
      if(!recoverAway||!(migration||isolated)){
        restore();return;
      }
      void serialize(async()=>{
        await sync();
        const page=publicPage(sites.away.address);
        const exact=accessFor(page).origins[0];
        if((await api.permissions.getAll()).origins?.includes(exact))await update(page.address,true);
      }).catch(()=>{});
    });
    api.runtime.onStartup.addListener(restore);
    api.permissions.onRemoved.addListener(()=>{intent=null;restore();});
    api.permissions.onAdded.addListener(granted=>{
      const choice=intent;
      const age=choice?now().getTime()-choice.at:Infinity;
      if(age<0||age>60000)intent=null;
      if(!intent||!granted?.origins?.includes(accessFor(choice.page).origins[0])){
        restore();return;
      }
      intent=null;
      void serialize(()=>update(choice.page.address,true)).catch(()=>{});
    });
  }
  return {answer,reconcile,listen};
}
