// Fake merchant and a bounded stream. No network, profile or Chrome account.
import assert from 'node:assert/strict';
import { publicPage, publicClause, publicTermsPaths, cardSelector } from './public.mjs';
import { sniffOffer, seeOffer, priceParts } from './offer.mjs';
import { matchClause } from './match.mjs';
import { inspectPrice } from './chrome/inspect.mjs';
import { oneClause, clauseCap } from './chrome/clause.mjs';
import { money } from './prices.mjs';

const page='https://coffeecup.example/pricing',host='https://coffeecup.example';
const ad='€5 for the first month',terms=ad+'. Then €20/month.';
const raw='/renewal-terms',label='Renewal terms',target=host+raw;
const links=[{raw,label}];
const model=sniffOffer([ad],links,page);
for(const amounts of [['First month:','€5'],['Primer mes','5 €'],['€5','for the first month'],['5 €','el primer mes'],['€5/month'],['5 € al mes']]){
  const split=sniffOffer(amounts,links,page);
  assert.equal(split.state,'lookup',String(amounts));
  assert.equal(matchClause(split,'Renewal terms\n'+terms,'text/plain').low,22500);
  assert.equal(matchClause(split,'€9 for the first month, then €20/month.','text/plain').state,'unknown');
}
for(const lines of [['€5','for your first month','Then €20/mo.'],['5 €','el primer mes','Luego, 20 € al mes.'],
  ['€5','for the first month',terms],['€5/month',terms]]){
  assert.equal(sniffOffer(lines,links,page).low,22500,String(lines));
}
for(const extra of ['Billed annually','VAT excluded','Minimum term of one year','Sin impuestos','Extra fees','One-time charge','Cuota de alta obligatoria','Setup charge applies']){
  assert.equal(sniffOffer([terms,extra],links,page).state,'unknown');
}
assert.equal(sniffOffer(['€5'],links,page).state,'unknown');
assert.equal(model.state,'lookup');
assert.equal(model.target,target);
assert(!JSON.stringify(model).includes(ad));
assert.equal(publicPage(page).key,'custom');
for(const s of ['pricing','plans','es/precios','premium','es-ES/ofertas/','tarifas','subscriptions','offers','en/subscriptions/'])
  assert(publicPage(host+'/'+s),s);
for(const s of ['http://coffeecup.example/pricing','https://shop.local/pricing',
  'https://localhost/pricing','https://127.0.0.1/pricing','https://[::1]/pricing',
  'https://user@coffeecup.example/pricing','https://coffeecup.example:9000/pricing',
  'https://accounts.coffeecup.example/pricing','https://xn--hidden.example/plans',
  'https://www.spotify.com/pricing','https://orbtile.com/plans',
  ...['','/login','/orders','/pricing#','/pricing?','/my/pricing/a','/checkout',
  '/pricing?session=nothing','/plans#offer','/plans/../pricing','/%70ricing','/PRICING'].map(p=>host+p)]){
  assert.equal(publicPage(s),null,s);
  assert.equal(publicClause(s,label,raw),null);
}
for(const path of publicTermsPaths){
  for(const name of [label,'Renewal price','Ver condiciones de renovación']){
    assert.equal(publicClause(page,name,path),host+path);
    assert.equal(publicClause(page,name,host+path),host+path);
    for(const suffix of ['#','?','?promo=1','#offer','/checkout','%20','%2fother','\\file'])
      assert.equal(publicClause(page,name,path+suffix),null);
  }
}
for(const dest of ['//example.org/terms',host+'.invalid/terms','http://coffeecup.example/terms',
  'https://www.coffeecup.example/terms','/terms/../terms','/account','/signup','javascript:void(0)','/api/terms','./terms']){
  assert.equal(sniffOffer([ad],[{label,raw:dest}],page).state,'unknown');
}
for(const name of ['Click here','Full terms','Renewal terms & trial','Terms and conditions','Buy now','Renewal terms\u200b'])
  assert.equal(sniffOffer([ad],[{label:name,raw}],page).state,'unknown');
for(const list of [[terms],[ad,'Then €20/month.'],[ad,terms],['Coffee',ad,terms]]){
  const found=sniffOffer(list,links,page);
  assert.equal(found.state,'alert');
  assert.equal(found.low,22500);
  assert.equal(found.source,'page');
}
for(const list of [[ad,'€10 for the first month'],[ad,'VAT excluded'],[terms,'€50/year'],[ad,'Terms and conditions apply'],
  [terms,'€8'],['€5 for 3 months'],['€5/month per account'],['From '+ad],[terms,'Annual membership required'],[terms,'Minimum term 2 years']])
  assert.equal(sniffOffer(list,links,page).state,'unknown',list.join(' | '));
assert.equal(sniffOffer([ad],links.concat(links),page).reason,'conflict');
assert.equal(sniffOffer([ad],[],page).reason,'unverified');
assert.equal(matchClause(model,terms,'text/plain').low,22500);
assert.equal(matchClause(model,'€9 for the first month. Then €20/month.','text/plain').reason,'conflict');
assert.equal(matchClause(model,'€5/month for 3 months. Then €20/month.','text/plain').reason,'conflict');
assert.equal(matchClause(model,'<!doctype html><html lang="en"><head><title>Renewal terms</title></head><body><main><h1>Renewal terms</h1><p>'+terms+'</p></main></body></html>','text/html').low,22500);
assert.equal(matchClause(model,'<p>5 &euro; el primer mes. Luego, 5 &euro; al mes.</p>','text/html').state,'quiet');
for(const text of ['<p>'+terms+'</p><p>Plus fees</p>', '<p hidden>'+terms+'</p>', '<script>alert(1)</script><p>'+terms+'</p>',
  '<p><img src="/extra">'+terms+'</p>','<p>'+terms+' Offer ends today.</p>',terms+'<style></style>','<p>'+terms+'</p> plus taxes'])
  assert.equal(matchClause(model,text,'text/html').state,'unknown');

let variations=0;
for(const lang of ['en','es'])for(const first of [0,1,100,499,500,1099,33333])for(const next of [0,1,500,999,2000,33333])for(let n=1;n<=12;n++){
  for(const bound of [true,false]){
    const phrase=lang==='es'?money(first,lang)+' al mes durante '+(bound?'hasta ':'')+n+(n===1?' mes':' meses'):
      money(first,lang)+' per month for '+(bound?'up to ':'')+n+(n===1?' month':' months');
    const line=phrase+(lang==='es'?'. Luego, '+money(next,lang)+' al mes.':'. Then '+money(next,lang)+'/month.');
    const direct=sniffOffer([line],[],page);
    const remote=matchClause(sniffOffer([phrase],links,page),line,'text/plain');
    assert.equal(remote.source,'link',line);
    assert.deepEqual({...remote,source:'page'},direct);
    const best=first*n+next*(12-n);
    assert.equal(remote.low,bound?Math.min(best,next*12):best);
    assert.equal(remote.high,bound?Math.max(best,next*12):best);
    assert.equal(remote.state,next>first?'alert':'quiet');
    variations++;
  }
}

const node={closest:()=>false,checkVisibility:()=>true,querySelector:()=>null,childElementCount:0,contains:()=>false};
const headline={...node,innerText:ad};
const anchor={...node,innerText:label,getAttribute:k=>k==='href'?raw:null,href:target,hasAttribute:()=>false};
const card={...node,querySelectorAll:s=>s===priceParts?[headline]:s==='a[href]'?[anchor]:[]};
const doc={visibilityState:'visible',querySelectorAll:s=>{assert.equal(s,cardSelector);return [card];}};
assert.deepEqual(seeOffer(page,doc),model);
// The price and its link are frequently children of the same paragraph.
headline.contains=n=>n===anchor;
for(const [initial,action] of [[ad,'Renewal terms'],['5 € el primer mes','Condiciones de renovación']]){
  anchor.innerText=action;
  headline.innerText=initial+'. '+action;
  assert.equal(seeOffer(page,doc).state,'lookup','inline label '+action);
  assert.equal(matchClause(seeOffer(page,doc),terms,'text/plain').low,22500);
  headline.innerText=initial+' plus tax. '+action;
  assert.equal(seeOffer(page,doc).state,'unknown','do not strip a qualifier');
}
anchor.innerText=label;
headline.innerText=ad;
headline.contains=()=>false;
headline.innerText=terms;
for(const qualifier of ['New plans €45/month','Additional taxes','50 € al mes','VAT excluded']){
  anchor.innerText=qualifier;
  assert.equal(seeOffer(page,doc).state,'unknown','price-bearing link '+qualifier);
}
anchor.innerText=label;
headline.innerText=ad;
const textNode=value=>({nodeType:3,nodeValue:value,length:value.length});
card.childNodes=[textNode('Plus fees')];
assert.equal(seeOffer(page,doc).state,'unknown');
card.childNodes=[{...node,nodeType:1,childNodes:[textNode('Billed annually')]}];
assert.equal(seeOffer(page,doc).state,'unknown');
card.childNodes=[{...node,nodeType:1,childNodes:[textNode('€1000')],checkVisibility:()=>false}];
assert.deepEqual(seeOffer(page,doc),model);
card.childNodes=[{...node,nodeType:1,ownerDocument:{defaultView:{getComputedStyle:()=>({textDecorationLine:'line-through'})}}}];
assert.equal(seeOffer(page,doc).state,'unknown');
delete card.childNodes;
const cssHost=properties=>({defaultView:{getComputedStyle:(_,pseudo)=>pseudo?{content:properties.generated??'none'}:properties}});
for(const props of [{generated:'"Plus €19"'},{textDecorationLine:'line-through'},{display:'contents'},{opacity:'0'},{fontSize:'0px'},{color:'rgba(0, 0, 0, 0)'}]){
  headline.ownerDocument=cssHost(props);
  assert.equal(seeOffer(page,doc).state,'unknown','invisible or altered offer');
}
delete headline.ownerDocument;
card.parentElement={ownerDocument:cssHost({textDecorationLine:'line-through'})};
assert.equal(seeOffer(page,doc).state,'unknown');
delete card.parentElement;
const purchase={...node,nodeType:1,matches:selector=>selector.startsWith('button'),innerText:'Subscribe for €35/month'};
card.childNodes=[purchase];
assert.equal(seeOffer(page,doc).state,'unknown');
purchase.innerText='Subscribe';
assert.deepEqual(seeOffer(page,doc),model);
purchase.checkVisibility=()=>false;
Object.defineProperty(purchase,'innerText',{get(){throw Error('must not inspect an invisible button');}});
assert.deepEqual(seeOffer(page,doc),model);
delete card.childNodes;
const stop={get innerText(){throw Error('must not inspect');}};
for(const patch of [{visibilityState:'hidden'},{prerendering:true}]){
  assert.equal(seeOffer(page,{...doc,...patch,querySelectorAll(){throw Error('hidden');}}).reason,'outside');
}
for(const blocked of [{checkVisibility:()=>false},{isContentEditable:true},{closest:()=>true},{querySelector:()=>true}]){
  const fake={...card,...blocked,querySelectorAll:()=>[stop]};
  assert.equal(seeOffer(page,{...doc,querySelectorAll:()=>[fake]}).state,'unknown');
}
assert.equal(seeOffer(page,{...doc,querySelectorAll:()=>[card,card]}).state,'unknown');
anchor.href='https://other.invalid/renewal-terms';
assert.equal(seeOffer(page,doc).state,'unknown');
anchor.href=target;

const bytes=new TextEncoder().encode(terms);
function packet({parts=[bytes.slice(0,1),bytes.slice(1)],mime='text/plain; charset=UTF-8',headers={},...extra}={}){
  const all={'content-type':mime,...headers};
  return {status:200,redirected:false,url:target,type:'basic',headers:{get:k=>all[k]??null},
    body:new ReadableStream({start(c){for(const p of parts)c.enqueue(p);c.close();}}),...extra};
}
let gets=0,now=10;
const once=oneClause(async(url,options)=>{
  gets++;assert.equal(url,target);assert.equal(options.method,'GET');assert.equal(options.credentials,'omit');
  assert.equal(options.mode,'same-origin');assert.equal(options.referrerPolicy,'no-referrer');
  assert.equal(options.redirect,'error');assert.equal(options.cache,'no-store');
  assert.equal(options.body,undefined);
  return packet();
},()=>now);
const watch={revision:1,ready:x=>x===page,clause:once};
assert.equal(inspectPrice(page,doc,new Date(),null).reason,'unverified');
headline.innerText=terms;
assert.equal(inspectPrice(page,doc,new Date(),watch).source,'page');
assert.equal(gets,0);
headline.innerText=ad;
const views=await Promise.all(Array.from({length:50},()=>inspectPrice(page,doc,new Date(),watch)));
assert(views.every(v=>v.low===22500&&v.source==='link'));
assert.equal(gets,1);
now+=300001;
assert.equal((await inspectPrice(page,doc,new Date(),watch)).state,'unknown');
headline.innerText='€6 for the first month';
assert.equal((await inspectPrice(page,doc,new Date(),watch)).state,'unknown');
assert.equal(gets,1);
headline.innerText=ad;
for(const bad of [{status:401},{status:403},{redirected:true},{type:'opaque'},{url:host+'/login'},
  {headers:{'content-length':String(clauseCap+1)}},{headers:{'content-disposition':'attachment'}},{mime:'application/pdf'},
  {parts:[new Uint8Array(clauseCap+1)]},{parts:[new Uint8Array([0xff])]}, {body:null},{mime:'text/plain;charset=latin1'}]){
  const failed=await oneClause(async()=>packet(bad)).check(page,model,()=>true);
  assert.equal(failed.state,'unknown');
}
for(const trigger of ['cancel','revision','content']){
  let done;
  const delayed=oneClause(async()=>new Promise(resolve=>{done=resolve;}));
  const w={...watch,clause:delayed};
  const result=inspectPrice(page,doc,new Date(),w);
  if(trigger==='cancel')delayed.cancel();
  else if(trigger==='revision')w.revision++;
  else headline.innerText='€99 for the first month';
  done(packet());
  assert.equal((await result).state,'unknown');
  headline.innerText=ad;
}
console.log('OK · '+variations+' monthly offers · same-host renewal, one anonymous GET, changed pages, content and size limits');
