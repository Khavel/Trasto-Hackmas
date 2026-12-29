// Standalone store. Use the same DOM reader and matcher, with a bundled
// document replacing the optional network request. No URL can be supplied.
let automatic=true,offerId='coffee',receipt=null;
const storeAddress='https://coffeecup.example/pricing';
function openQuotation(open){
  const w=lang(),available=automatic&&!!w.listings[offerId][2];
  const visible=open&&available;
  el('quotation').hidden=!visible;
  show('quote',visible?w.listings[offerId][2]:'');
  for(const id of ['termsLink','proofLine'])el(id).setAttribute('aria-expanded',visible);
  show('proofLine',visible?w.hideLine:w.proofLine);
}
function pickDeal(key){
  offerId=key;
  const [amount,interval,clause,inline]=lang().listings[key];
  openQuotation(false);
  receipt=null;
  show('offerValue',amount);
  show('offerDuration',interval);
  show('offerRenewal',inline??'');
  el('offerRenewal').hidden=!inline;
  el('termsLink').hidden=!clause;
  el('noLink').hidden=!!(clause||inline);
  each('[data-offer]',b=>b.setAttribute('aria-pressed',b.dataset.offer===key));
  render();
  watchShop.start();
}
function readDeal(){
  const link=el('termsLink');
  const refs=link.hidden?[]:[{label:link.textContent,raw:'/renewal-terms'}];
  const plan=readCard(el('listing'),storeAddress,refs);
  if(plan.state!=='lookup')return plan;
  // Only after a recognized introduction with no renewal on the card.
  return matchClause(plan,lang().listings[offerId][2],'text/plain');
}
function manualEntry(){
  automatic=false;
  watchShop.pause();
  openQuotation(false);
  render();
}
function installStore(){
  const watcher=followPrice({
    maxPerMinute:0,selector:'#listing',root:el('listing'),
    active:()=>automatic&&document.visibilityState==='visible'&&!document.prerendering,
    read:readDeal,
    clear:()=>{receipt=null;if(automatic)render();},
    paint:model=>{receipt=model||uncertain('unverified');render();},
    observe:callback=>new MutationObserver(callback)
  });
  el('termsLink').onclick=el('proofLine').onclick=()=>openQuotation(el('quotation').hidden);
  each('[data-offer]',b=>b.onclick=()=>pickDeal(b.dataset.offer));
  el('fallback').onclick=()=>{
    if(automatic){manualEntry();return;}
    automatic=true;
    numericMode=false;
    pickDeal(offerId);
  };
  document.addEventListener('visibilitychange',watcher.start);
  document.addEventListener('prerenderingchange',watcher.start);
  addEventListener('pageshow',watcher.start);
  return watcher;
}
