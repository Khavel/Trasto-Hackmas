// Local merchant simulation. The act of granting access is deliberately not
// simulated here. All offers and the one approved document are fictional.
const sampleAddress='https://coffeecup.example/pricing';
const renewalUrl='https://coffeecup.example/renewal-terms';
const get=id=>document.getElementById(id);
const card=document.querySelector('.price-card');
const choices=document.querySelectorAll('[data-taste]');
const notice=priceNudge(document,petIcon);
const termsContent='€5 for the first month. Then €20/month.';
const requests=oneClause(async(url,options)=>{
  if(url!==renewalUrl)throw Error('wrong sample');
  const data=await sampleDocument(options,termsContent);
  return {status:data.status,redirected:data.redirected,type:'basic',body:data.body,headers:data.headers,url};
});
let lastOffer=null;
function reset(recheck=false){
  if(recheck)notice.suspend();
  else notice.hide();
  requests.cancel();
  lastOffer=null;
  get('result').textContent='Trasto is checking the offer…';
  get('again').hidden=true;
}
function visibleOffer(){
  const link=get('link');
  const refs=link.hidden?[]:[{label:link.innerText,raw:'/renewal-terms'}];
  return readCard(card,sampleAddress,refs);
}
async function inspectStore(){
  const plan=visibleOffer();
  if(plan.state!=='lookup')return plan;
  const revision=monitor.revision;
  const valid=()=>monitor.ready()&&monitor.revision===revision;
  return requests.check(sampleAddress,plan,valid);
}
function report(model){
  if(!model){reset();return;}
  lastOffer=model;
  notice.show(model);
  get('again').hidden=!nudgeCopy(model);
  get('result').textContent=model.state==='alert'?'One linked clause checked. Renewal is '+money(model.renewal,'en')+'/month.':
    model.state==='quiet'?'Price unchanged. Trasto stayed quiet.':
    model.reason==='conflict'?'Starting prices disagree. No total.':'Missing renewal price. No total.';
}
const monitor=followPrice({
  maxPerMinute:0,selector:'.price-card',root:card,
  active:()=>document.visibilityState==='visible'&&!document.prerendering,
  read:inspectStore,clear:reset,paint:report,observe:f=>new MutationObserver(f)
});
function source(open){
  const show=open&&!get('link').hidden;
  get('legal').hidden=!show;
  get('link').setAttribute('aria-expanded',show);
  get('clause').textContent=show?termsContent:'';
}
get('link').onclick=()=>source(get('legal').hidden);
get('again').onclick=()=>{if(lastOffer)notice.replay(lastOffer);};
get('info').onclick=()=>get('about').showModal();
get('close').onclick=()=>get('about').close();
for(const button of choices)button.onclick=()=>{
  const variant=button.dataset.taste;
  if(button.getAttribute('aria-pressed')==='true')return;
  for(const other of choices)other.setAttribute('aria-pressed',other===button);
  source(false);
  get('link').hidden=variant!=='intro';
  get('none').hidden=variant!=='missing';
  get('detail').hidden=!['plain','mismatch'].includes(variant);
  get('detail').textContent=variant==='plain'?'Then €5/month.':
    variant==='mismatch'?'€9 for the first month. Then €20/month.':'';
};
document.addEventListener('visibilitychange',monitor.start);
document.addEventListener('prerenderingchange',monitor.start);
addEventListener('pagehide',monitor.pause);
addEventListener('pageshow',monitor.start);
monitor.start();
