// Isolated world only. This file watches the price card's structure. The
// active-tab / permission gate in the worker runs before every actual read.
function mountLens(){
  if(self!==top)return;
  const address=location.href;
  const page=publicPage(address);
  if(!page)return;
  const old=globalThis.__trastoLens;
  if(old?.address===address){old.start();return;}
  old?.stop();
  const active=()=>location.href===address&&document.visibilityState==='visible'&&!document.prerendering;
  const notify=priceNudge(document,petIcon);
  const clause=oneClause((url,options)=>fetch(url,options));
  async function signal(type){
    try{return await chrome.runtime.sendMessage({type});}catch{return null;}
  }
  const life=new AbortController();
  const monitor=followPrice({
    selector:page.key==='custom'?cardSelector:sites[page.key].scope,
    root:document.documentElement,active,
    read:async()=>{
      const rev=monitor.revision;
      let model=await signal('wake');
      if((!model||['outside','waiting','interrupted'].includes(model.reason))&&rev===monitor.revision&&monitor.ready()){
        await new Promise(done=>setTimeout(done,450));
        if(active()&&rev===monitor.revision)model=await signal('wake');
      }
      return model;
    },
    clear:recheck=>{
      clause.cancel();
      if(recheck)notify.suspend();
      else notify.hide();
      void signal('leave');
    },
    paint:model=>{
      if(model?.reason==='outside'||!model){stop();return;}
      if(notify.show(model)&&model.state==='alert')void signal('shown');
    },
    observe:callback=>new MutationObserver(callback)
  });
  const control=(msg,sender)=>{
    if(sender?.id===chrome.runtime.id&&msg?.type==='disarm'&&msg.address===address)stop();
  };
  function stop(){
    monitor.stop();
    clause.cancel();
    notify.hide();
    life.abort();
    try{chrome.runtime.onMessage.removeListener(control);}catch{/* Unloaded. */}
    if(globalThis.__trastoLens===watch)delete globalThis.__trastoLens;
  }
  const watch={address,clause,stop,start:monitor.start,
    get revision(){return monitor.revision;},
    ready:url=>url===address&&monitor.ready()};
  globalThis.__trastoLens=watch;
  chrome.runtime.onMessage.addListener(control);
  const listen=(target,type,fn)=>target?.addEventListener(type,fn,{signal:life.signal});
  listen(self,'pagehide',monitor.pause);
  for(const name of ['pageshow','popstate','hashchange'])listen(self,name,monitor.start);
  listen(self.navigation,'currententrychange',monitor.start);
  listen(document,'visibilitychange',monitor.start);
  listen(document,'prerenderingchange',monitor.start);
  monitor.start();
}
mountLens();
