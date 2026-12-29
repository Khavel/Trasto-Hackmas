// No content scripts, browser page contents, persistent history or web requests.
const broad=()=>chrome.permissions.contains(broadGrant);
const approved=async tab=>tab&&tab.url!==pilotRoute?broad():
  await chrome.permissions.contains(pilotGrant)||await broad();
const active=async windowId=>(await chrome.tabs.query(Number.isInteger(windowId)?
  {active:true,windowId}:{active:true,lastFocusedWindow:true}))[0];
const exact=t=>!!t&&!t.incognito&&Number.isInteger(t.id)&&t.id>=0&&!!pricingIntent(t.url);
const ready=t=>exact(t)&&t.active===true&&t.status==='complete'&&(!t.pendingUrl||t.pendingUrl===t.url);
const getTab=id=>chrome.tabs.get(id).catch(()=>null);
const pause=ms=>new Promise(resolve=>setTimeout(resolve,ms));
let busy=null,epoch=0,localLast,storageFault=false,pocket=[];
const freshEntry=r=>r?.revision===7&&r.site?.route&&r.offer&&['review','shown','quiet'].includes(r.status)&&
  Date.now()>=r.at&&Date.now()-r.at<20*60000;
async function restorePocket(){
  try{
    const before=epoch;
    const saved=(await chrome.storage.session.get('pocket')).pocket;
    if(epoch===before&&Array.isArray(saved))pocket=saved.filter(freshEntry).slice(0,6);
  }catch{storageFault=true;}
}
const restored=restorePocket();
async function store(data){
  try{await chrome.storage.session.set(data);}catch{storageFault=true;}
}
async function lastResult(){
  if(localLast)return localLast;
  try{const {last}=await chrome.storage.session.get('last');return last?.revision===7?last:undefined;}catch{storageFault=true;}
}
async function usable(tab){
  if(!ready(tab))return false;
  const win=await chrome.windows.get(tab.windowId);
  return !!win&&['normal','maximized','fullscreen'].includes(win.state)&&
    (tab.url===pilotRoute||win.focused===true);
}
// Only report fixed decisions for an approved match or extension lifecycle.
// Coalesce bursts. Diagnostic failures never control research or the pet.
const recent=new Map();
async function report(trigger,reason,flags='-'){
  const key=trigger+':'+reason;
  const now=Date.now();
  if(now-(recent.get(key)??0)<5000)return false;
  recent.set(key,now);
  try{
    const reply=await chrome.runtime.sendNativeMessage('io.trasto.lens',{diagnostic:'trace:'+key+':'+flags});
    const saved=reply?.status==='logged';
    await store({logState:saved?'ready':reply?.status==='skipped'?'disabled':'rejected'});
    return saved;
  }catch{
    await store({logState:'unavailable'});
    return false;
  }
}
// Probe once per Chrome session, independent of which website is open.
// The probe never requests a page or a desktop alert.
async function workerReady(){
  try{
    const {probed}=await chrome.storage.session.get('probed');
    if(probed)return;
    await store({probed:true});
    const enabled=await approved();
    await report('worker',enabled?'enabled':'disabled');
  }catch{await store({logState:'unavailable'});}
}
async function reportRecovery(){
  try{
    const {missed}=await chrome.storage.session.get('missed');
    if(missed?.status!=='origin'&&missed?.status!=='missing')return;
    if(await report(missed.trigger,'previous-'+missed.status))await store({missed:null});
  }catch{/* Logging is optional. */}
}
// One bounded trace for the last eligible automatic check. A manual lookup
// never erases it. No URL, page text, tab/window identifiers or raw errors.
function trace(trigger){
  const steps=[];
  const flags=new Set();
  let cause;
  const codes=()=>[...flags].join(',')||'-';
  const start=Date.now();
  function note(step){
    if(storageFault)flags.add('storage');
    if(['cooldown','changed','minimized','inactive','error','cancelled','timeout','disconnected'].includes(step))
      void report(trigger,step==='cancelled'&&cause?'cancel-'+cause:step,codes());
    if(step==='missing'||step==='origin')void store({missed:{trigger,status:step}});
    if(trigger==='manual')return;
    if(step&&step!==steps.at(-1))steps.push(step);
    void store({automatic:{trigger,start,steps:steps.slice(-8),flags:[...flags]}});
  }
  return {note,codes,stop(reason){cause=reason;},flag(code){flags.add(code);note();}};
}
function badge(run,text){
  // The badge is optional. Its failure must never block the native request.
  try{
    void chrome.action.setBadgeText({tabId:run.tab.id,text}).catch(()=>{
      if(busy===run)run.log.flag('badge');
    });
  }catch{run.log.flag('badge');}
}
function verified(data,intent){
  if(!data||![data.First,data.Renewal,data.Licensed].every(v=>Number.isSafeInteger(v)&&v>=0&&v<10000000)||
      ![data.TrialEnds,data.PayNow,data.NoRefund].every(v=>typeof v==='boolean'))return;
  const {First,Renewal,Licensed,TrialEnds,PayNow,NoRefund}=data;
  if(intent.route){
    const meta=data.Public;
    if(!meta||!['verified','ambiguous','unknown','annual','seat','multiple','checkout','advertised','restricted','flat','trial'].includes(meta.Reason)||
      !Number.isInteger(meta.Months)||meta.Months<0||meta.Months>12)return;
    const Terms=typeof meta.Terms==='string'&&/^\/[a-z][a-z0-9./-]{0,89}$/.test(meta.Terms)&&!meta.Terms.includes('..')?meta.Terms:null;
    const Flags=Array.isArray(meta.Flags)?meta.Flags.filter(f=>['commit','annual','cancel','extra','seat','checkout'].includes(f)).slice(0,6):[];
    const excerpt=value=>typeof value==='string'&&value.trim().length>0&&value.length<=170&&
      !/[\u0000-\u001f\u202a-\u202e\u2066-\u2069]/.test(value)?value:null;
    const Evidence=excerpt(meta.Evidence),RenewalEvidence=excerpt(meta.RenewalEvidence);
    const support={Flags,Evidence,RenewalEvidence,FromTerms:meta.FromTerms===true};
    if(!['trial','verified'].includes(meta.Reason)){
      // Never retain an arbitrary candidate price on a review, even with an old connector.
      return {First:0,Renewal:0,Public:{Reason:meta.Reason,Months:0,Terms,Flags,
        Evidence:Flags.length?Evidence:null,FromTerms:support.FromTerms}};
    }
    if(!Terms||!Evidence||!RenewalEvidence||Flags.length||meta.Months<1||Renewal<=First)return;
    if(meta.Reason==='trial'){
      if(!['solo','duo','monthly'].includes(meta.Plan)||typeof meta.NewOnly!=='boolean'||First!==0||!Terms||
        meta.Months<1||Renewal<=First)return;
      return {First,Renewal,Public:{Reason:'trial',Months:meta.Months,Terms,...support,Plan:meta.Plan,NewOnly:meta.NewOnly}};
    }
    return {First,Renewal,Public:{Reason:meta.Reason,Months:meta.Months,Terms,...support}};
  }
  if(data.Public)return;
  return {First,Renewal,Licensed,TrialEnds,PayNow,NoRefund};
}
function remember(run,status,offer){
  localLast={revision:7,status,at:Date.now(),trigger:run.trigger,site:run.tab.url===pilotRoute?'pilot':pricingIntent(run.tab.url)};
  if(offer)localLast.offer=offer;
  run.log.note(status);
  if(localLast.site?.route){
    pocket=pocket.filter(r=>freshEntry(r)&&!sameOffer(localLast.site,r.site));
    if(freshEntry(localLast))pocket=[localLast,...pocket].slice(0,6);
    void store({last:localLast,pocket});
  }else void store({last:localLast});
  const info=offer?.Public?.Reason;
  const reviewBadge=info==='flat'?'':info==='unknown'?'?':info==='checkout'?'!':'i';
  badge(run,status==='shown'?'↑':status==='looking'?'…':status==='review'?reviewBadge:['flat','off','cancelled'].includes(status)?'':'?');
}
function research(tab,trigger,log,generation){
  return new Promise(done=>{
    let port,offer,confirmed=false,reviewing=false;
    const run={tab,trigger,log,cancel(reason){
      if(!current()||confirmed&&reason!=='permission')return;
      log.stop(reason);
      finish('cancelled');
    }};
    const intent=pricingIntent(tab.url);
    busy=run;
    const current=()=>busy===run&&epoch===generation;
    const timer=setTimeout(()=>finish('timeout'),14000);
    function finish(status){
      if(busy!==run)return;
      busy=null;
      clearTimeout(timer);
      try{port?.disconnect();}catch{}
      if(generation===epoch)remember(run,status,status==='cancelled'?undefined:offer);
      done(status);
    }
    // A window can briefly have no focus during a transition. Never reuse
    // an old permission or URL, and never approve an unfocused generic tab.
    async function stillHere(final=false){
      const retries=final&&intent.route?[0,80,160,320,520,800]:[0];
      let reason='focus';
      for(const wait of retries){
        if(wait)await pause(wait);
        if(!current())return false;
        const fresh=await getTab(tab.id);
        if(!current())return false;
        if(!fresh||fresh.windowId!==tab.windowId){reason='missing';break;}
        if(fresh.incognito||fresh.url!==tab.url||fresh.pendingUrl&&fresh.pendingUrl!==tab.url){reason='navigation';break;}
        if(!fresh.active){reason='tab';break;}
        if(!await approved(fresh)){reason='permission';break;}
        if(!current())return false;
        if(!ready(fresh)){reason='loading';continue;}
        const win=await chrome.windows.get(fresh.windowId).catch(()=>null);
        if(!current())return false;
        if(!win||!['normal','maximized','fullscreen'].includes(win.state)){reason='window';break;}
        if(!intent.route||win.focused===true){
          if(wait)log.note('resumed');
          return true;
        }
        reason='focus';
        if(!wait&&final)log.note('refocus');
      }
      log.stop(reason);
      return false;
    }
    async function receive(msg){
      if(!current())return;
      if(!offer&&['verified','brief','note','review'].includes(msg?.status)){
        offer=verified(msg.result,intent);
        const brief=msg.status==='brief';
        const note=msg.status==='note';
        if(!offer||(intent.route&&note!==!!offer.Public.Flags.length)||(note&&(!offer.Public?.Flags?.length||!offer.Public.Evidence))||
          !note&&brief!==(offer.Public?.Reason==='trial')){offer=null;finish('rejected');return;}
        if(msg.status==='review'){
          if(!intent.route||offer.Public.Reason==='verified'){finish('rejected');return;}
          reviewing=true;
          finish(await stillHere(true)&&current()?'review':'cancelled');return;
        }
        if(intent.route&&!brief&&!note&&(offer.Public.Reason!=='verified'||!offer.Public.Terms||
          offer.Public.Months<1||offer.First>=offer.Renewal)){offer=null;finish('rejected');return;}
        log.note(note?'advisory':brief?'brief':'verified');
        if(!await stillHere(true)||!current()){finish('cancelled');return;}
        confirmed=true;
        // A fixed acknowledgement label distinguishes a real automatic delivery
        // from the toolbar button. It carries no browsing data or prices.
        port.postMessage(trigger==='manual'?'manual':'automatic:'+trigger+':'+log.codes());
        void reportRecovery();
        log.note('sent');
        return;
      }
      const ok=[...(confirmed&&offer?.Public?.Flags?.length?['review']:[]),'rejected','unverified','offline','cancelled',...(confirmed?['shown','quiet','flat']:[])];
      finish(ok.includes(msg?.status)?msg.status:'rejected');
    }
    async function start(){
      if(intent.route){
        if(trigger!=='manual')await pause(1300);
        if(!await stillHere()){finish('cancelled');return;}
        // Session-only request times, without site identifiers. No paid calls.
        const {checks=[]}=await chrome.storage.session.get('checks');
        const now=Date.now();
        const recentChecks=checks.filter(t=>now-t<3600000);
        if(recentChecks.length>=8){finish('limit');return;}
        await chrome.storage.session.set({checks:[...recentChecks,now]});
      }
      if(!await stillHere()){finish('cancelled');return;}
      remember(run,'looking');
      port=chrome.runtime.connectNative('io.trasto.lens');
      port.onDisconnect.addListener(()=>{
        const error=chrome.runtime.lastError?.message??'';
        if(reviewing)return; // A review is complete. Chrome can close while the tab is rechecked.
        finish(/not found/i.test(error)?'missing':/forbidden/i.test(error)?'origin':'disconnected');
      });
      port.onMessage.addListener(msg=>void receive(msg).catch(()=>finish('disconnected')));
      port.postMessage(intent.route?{...intent,brief:true,detail:true}:intent);
      log.note('requested');
    }
    void start().catch(()=>finish('disconnected'));
  });
}
async function check(trigger,id,windowId,partial=false){
  const generation=epoch;
  const manual=trigger==='manual';
  // Prefer the tab that actually raised the event, even when Chrome's
  // lastFocusedWindow still points to a different window.
  let tab=Number.isInteger(id)?await getTab(id):await active(windowId);
  if(!exact(tab)||!await approved(tab)||generation!==epoch)return 'outside';
  const address=tab.url;
  if(!tab.active){void report(trigger,'inactive');return 'outside';}
  if(busy?.tab.id===tab.id)return 'looking';
  const log=trace(trigger);
  log.note('matched');
  if(partial)log.flag('partial');
  try{
    for(const delay of [180,520,1100]){
      if(ready(tab))break;
      if(!exact(tab)||tab.url!==address||!tab.active||tab.pendingUrl&&tab.pendingUrl!==address)break;
      log.note('settling');
      await pause(delay);
      if(generation!==epoch||busy)return 'outside';
      tab=await getTab(tab.id);
    }
    if(!ready(tab)||tab.url!==address){log.note('changed');return 'outside';}
    if(!await usable(tab)){log.note('minimized');return 'outside';}
    if(!manual){
      const other=await active().catch(()=>null);
      if(other?.id!==tab.id)log.flag('different');
    }
    await restored;
    const last=await lastResult();
    if(generation!==epoch)return 'outside';
    if(busy)return 'looking';
    const elapsed=Date.now()-last?.at;
    const cooldown=['shown','flat','review'].includes(last?.status)?120000:12000;
    if(!manual&&sameOffer(pricingIntent(tab.url),last?.site)&&elapsed>=0&&!['off','cancelled','looking'].includes(last?.status)&&elapsed<cooldown){
      log.note('cooldown');
      if(last.status==='shown')badge({tab,log},'↑');
      return last.status;
    }
    if(!manual&&address!==pilotRoute){
      const cached=pocket.find(r=>freshEntry(r)&&sameOffer(pricingIntent(address),r.site));
      if(cached){
        localLast={...cached,cached:true};
        log.note('cached');
        void store({last:localLast});
        badge({tab,log},'i');
        return cached.status;
      }
    }
    return research(tab,trigger,log,generation);
  }catch{log.note('error');return 'error';}
}
function auto(...args){void check(...args).catch(()=>{});}
chrome.tabs.onUpdated.addListener((id,change,tab)=>{
  if(id===busy?.tab.id&&(change.status==='loading'||(change.url&&change.url!==busy.tab.url)))
    busy.cancel('navigation');
  if(tab.incognito||change.status!=='complete'&&!change.url)return;
  if(tab.active===false&&!exact(tab))return;
  if((change.url||tab.url)&&!pricingIntent(change.url||tab.url))return;
  auto('load',id,tab.windowId,!ready(tab));
});
chrome.tabs.onActivated.addListener(({tabId,windowId})=>{
  if(busy&&busy.tab.windowId===windowId&&busy.tab.id!==tabId)busy.cancel('tab');
  auto('activate',tabId,windowId);
});
chrome.windows.onFocusChanged.addListener(windowId=>{
  // A negative ID means Chrome has no focused window right now. The final
  // check waits a bounded time. A different focused Chrome window cancels.
  if(windowId>=0&&busy&&busy.tab.url!==pilotRoute&&busy.tab.windowId!==windowId)busy.cancel('window');
  if(windowId>=0)auto('focus',undefined,windowId);
});
function lifecycle(trigger){
  void approved().then(on=>report(trigger,on?'enabled':'disabled')).catch(()=>{});
  auto(trigger);
}
chrome.runtime.onInstalled.addListener(()=>lifecycle('install'));
chrome.runtime.onStartup.addListener(()=>lifecycle('startup'));
chrome.permissions.onAdded.addListener(()=>lifecycle('permission'));
chrome.permissions.onRemoved.addListener(()=>{
  busy?.cancel('permission');
  epoch++;
  localLast={status:'off',at:Date.now()};
  void report('permission','disabled');
  pocket=[];
  void store({last:localLast,automatic:null,missed:null,pocket});
});
chrome.runtime.onMessage.addListener((msg,sender,reply)=>{
  if(sender.id!==chrome.runtime.id||sender.url!==chrome.runtime.getURL('panel.html'))return;
  if(msg?.type==='check'){check('manual').then(reply,()=>reply('error'));return true;}
});
void workerReady();
