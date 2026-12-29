// Coalesce DOM changes. Look at structure, never the text of unrelated nodes.
// Forget outstanding work as soon as the promo changes or the tab disappears.
export function affectsPrice(records,selector,previous=[]){
  for(const record of records){
    const target=record.target.nodeType===1?record.target:record.target.parentElement;
    if(target?.closest?.(selector))return true;
    // A previous card might just have lost its class or been hidden by an
    // ancestor. Keep at most eight element references, never attribute values.
    if(record.type==='attributes'&&previous.some(n=>n===target||target?.contains?.(n)))return true;
    if(record.type==='childList'){
      for(const list of [record.addedNodes,record.removedNodes]){
        for(const node of list)if(node.nodeType===1&&(node.matches(selector)||node.querySelector(selector)))return true;
      }
    }
  }
  return false;
}
export function followPrice({selector,root,active,read,clear,paint,observe,wait=320,maxPerMinute=12,clock=()=>Date.now(),later=setTimeout,cancel=clearTimeout}){
  let revision=0,current=false,timer=null,assigned=false,pendingResume=false,stopped=false,settled=false;
  const times=[];
  let previous=[];
  function invalidate(recheck=false){
    revision++;
    settled=false;
    cancel(timer);
    timer=null;
    if(assigned||(!recheck&&pendingResume))clear(recheck);
    pendingResume=recheck&&(assigned||pendingResume);
    assigned=false;
  }
  async function check(){
    timer=null;
    if(!current||!active()){pause();return;}
    const snapshot=revision;
    pendingResume=false;
    assigned=settled=true;
    if(maxPerMinute)times.push(clock());
    const cards=root.querySelectorAll?.(selector);
    previous=cards?.length<=8?Array.from(cards):[];
    let result=null;
    try{result=await read();}catch{/* The permission or document may have gone away. */}
    if(current&&snapshot===revision&&active())paint(result);
  }
  function queue(){
    if(!current||!active()){pause();return;}
    invalidate(true);
    const now=clock();
    while(times.length&&(now-times[0]>=60000||now<times[0]))times.shift();
    const delay=maxPerMinute&&times.length>=maxPerMinute?Math.max(wait,60000-(now-times[0])+1):wait;
    timer=later(check,delay);
  }
  const watcher=observe(records=>{
    if(current&&affectsPrice(records,selector,previous))queue();
  });
  function pause(){
    if(!current)return;
    current=false;
    previous=[];
    watcher.disconnect();
    invalidate();
  }
  function start(){
    if(stopped||!active()){pause();return;}
    if(current)return;
    current=true;
    watcher.observe(root,{childList:true,characterData:true,subtree:true,attributes:true,
      attributeFilter:['class','style','hidden','inert','aria-hidden','href','download','open','contenteditable',
        'data-testid','data-price','data-price-card','data-pricing-card','itemprop','itemtype']});
    queue();
  }
  return {start,pause,stop(){stopped=true;pause();},get revision(){return revision;},
    ready:()=>current&&settled&&active()};
}
