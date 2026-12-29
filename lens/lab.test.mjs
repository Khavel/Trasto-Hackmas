// Run only our own built artefact against a tiny in-memory view. No browser APIs.
import { readFileSync } from 'node:fs';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';
import { runInNewContext } from 'node:vm';
import { labels } from './language.mjs';

const sum=body=>createHash('sha256').update(body).digest('base64');
const read=file=>readFileSync(new URL('../artifacts/showcase/'+file,import.meta.url),'utf8');

async function inputSimulation(js,markup,lang){
  const elements=new Map(),sample=[],offers=[],periods=[],translations=[];
  const topics={};
  let timer,flush,observer;
  const observe=(k,f)=>{topics[k]=f;};
  class Changes{
    constructor(fn){observer=fn;}
    observe(){}
    disconnect(){}
  }
  const make=()=>({
    children:[],attributes:{},dataset:{},textContent:'',checked:false,value:'',
    focus(){this.focused=true;},
    append(node){this.children.push(node);},
    replaceChildren(){this.children=[];},
    showModal(){this.open=true;},close(){this.open=false;},
    setAttribute(k,v){this.attributes[k]=String(v);}
  });
  const pet=make(),machine=make();
  for(const [tag] of markup.matchAll(/<[^<>]+>/g)){
    const take=key=>new RegExp(' '+key+'="([^"]*)"').exec(tag)?.[1];
    const node=make(),id=take('id');
    if(id)elements.set(id,node);
    if(take('value'))node.value=take('value');
    if(take('data-offer')){
      node.dataset.offer=take('data-offer');
      offers.push(node);
    }
    if(take('data-example')){
      node.dataset.example=take('data-example');
      sample.push(node);
    }
    if(take('data-period')){
      node.dataset.period=take('data-period');
      periods.push(node);
    }
    if(take('data-i')){
      node.dataset.i=take('data-i');
      translations.push(node);
    }
  }
  const get=id=>{assert(elements.has(id),id);return elements.get(id);};
  const listing=get('listing');
  listing.querySelector=()=>null;
  const part=value=>({closest:()=>false,querySelector:()=>null,checkVisibility:()=>true,contains:()=>false,
    innerText:value,childElementCount:0});
  listing.querySelectorAll=()=>{
    const lines=[part(get('offerValue').textContent+' '+get('offerDuration').textContent)];
    if(!get('offerRenewal').hidden)lines.push(part(get('offerRenewal').textContent));
    return lines;
  };
  const document={visibilityState:'visible',addEventListener:observe,
    documentElement:{lang},getElementById:get,
    querySelector:key=>({'.mascot':pet,'.machine':machine})[key],
    querySelectorAll:key=>({'[data-i]':translations,'[data-example]':sample,'[data-period]':periods,'[data-offer]':offers})[key],
    createElementNS:make
  };
  runInNewContext(js,{document,URL,MutationObserver:Changes,addEventListener:observe,
    clearTimeout:id=>{if(id===1)timer=null;else if(id===2)flush=null;},
    setTimeout:(f,n)=>{if(n===300){timer=f;return 1;}flush=f;return 2;}},
    {timeout:3000,contextCodeGeneration:{strings:false,wasm:false}});
  const write=(id,value)=>{const box=get(id);box.value=value;box.oninput();};
  const total=()=>get('total').textContent.replaceAll('\u00a0',' ');
  const price=lang==='es'?'225 €':'€225';
  assert(!get('automatic').hidden);
  assert(get('written').hidden&&get('manual').hidden);
  assert.equal(total(),'');
  await flush();
  assert.equal(total(),price);
  assert(get('quotation').hidden);
  get('proofLine').onclick();
  assert(get('quote').textContent.includes('20'));
  assert(!get('quotation').hidden);
  const changed=()=>observer([{type:'characterData',target:{nodeType:1,closest:()=>true}}]);
  for(const [key,state] of Object.entries({flat:'quiet',mismatch:'unknown',missing:'unknown',limited:'alert',coffee:'alert'})){
    offers.find(b=>b.dataset.offer===key).onclick();
    assert.equal(total(),'');
    changed();
    await flush();
    assert.equal(machine.dataset.state,state,key);
    assert.equal(total()==='',state==='unknown');
    assert(get('quotation').hidden);
    if(key==='limited')assert(total().includes('159')&&total().includes('180'));
  }
  document.visibilityState='hidden';
  topics.visibilitychange();
  assert.equal(total(),'');
  document.visibilityState='visible';
  topics.visibilitychange();
  await flush();
  assert.equal(total(),price);
  get('fallback').onclick();
  assert(get('automatic').hidden);
  assert(!get('written').hidden);
  sample.find(b=>b.dataset.example==='coffee').onclick();
  assert.equal(total(),price);
  assert.equal(get('chart').children.length,12);
  assert.equal(get('chart').children[0].attributes.class,'promo');
  assert.equal(get('chart').children[1].attributes.class,'usual');
  assert.equal(sample.length,5);
  for(const node of translations)assert(node.textContent,node.dataset.i);
  const pick=name=>sample.find(b=>b.dataset.example===name).onclick();
  for(const [name,state] of Object.entries({coffee:'alert',trial:'alert',limited:'alert',flat:'quiet',mismatch:'unknown'})){
    pick(name);
    assert.equal(machine.dataset.state,state);
    assert.equal(get('known').hidden,state==='unknown');
    assert.equal(total()==='',state==='unknown');
    if(name==='limited')assert(total().includes(' – '));
  }
  assert.equal(get('adbox').hidden,false);
  get('retry').onclick();
  assert(get('amount').focused);
  assert.equal(total(),'');
  write('amount','2,30');write('renewal','0.01');
  assert.equal(total(),lang==='es'?'2,41 €':'€2.41');
  write('duration','3');
  assert.equal(total(),lang==='es'?'6,99 €':'€6.99');
  get('upto').checked=true;get('upto').oninput();
  assert(total().includes(' – '));
  write('amount','2,300');
  assert.equal(total(),'');
  assert.equal(get('amount').attributes['aria-invalid'],'true');
  get('sentence').onclick();
  assert.equal(get('unknown').hidden,false);
  pick('coffee');
  for(const node of periods){
    node.onclick();
    const cycles=Number(node.dataset.period);
    assert(total().includes(String(5+(cycles-1)*20)));
    assert.equal(get('chart').children.length,cycles);
  }
  periods[1].onclick();
  get('together').checked=true;get('together').oninput();
  assert.equal(total(),'');
  write('ad',labels[lang].adHint);
  assert.equal(total(),price);
  get('switch').onclick();
  assert.equal(document.documentElement.lang,lang==='es'?'en':'es');
  assert.equal(get('ad').value,labels[lang].adHint);
  get('switch').onclick();
  get('numbers').onclick();
  write('renewal','37.99');
  get('sentence').onclick();
  get('numbers').onclick();
  assert.equal(get('renewal').value,'37.99');
  get('sentence').onclick();
  timer();
  assert(get('announce').textContent);
  get('clear').onclick();
  assert.equal(get('announce').textContent,'');
  assert.equal(get('total').textContent,'');
  assert(get('terms').focused);
  assert(!get('together').checked);
  write('terms','<iframe>not a price</iframe>');
  assert.equal(total(),'');
  assert(!get('reason').textContent.includes('iframe'));
  write('terms','€0 for 1 month. Then €20/month.');
  assert(total().includes('220'));
  for(const topic of ['privacy','about']){
    get(topic).onclick();assert(get('help').open);
    get('close').onclick();assert(!get('help').open);
  }
  topics.pagehide();
  for(const field of ['terms','ad','amount','renewal'])assert.equal(get(field).value,'');
  assert.equal(total(),'');
  assert.equal(timer,null);
}

for(const [file,lang] of Object.entries({'web/lens.html':'en','web/lupa.html':'es','Trasto-Lens.html':'en','Trasto-Lupa.html':'es'})){
  const page=read(file);
  const [markup,script]=page.split('<script>');
  const css=markup.split('<style>')[1].split('</style>')[0];
  const js=script.split('</script>')[0];
  for(const [key,asset] of [['script',js],['style',css]])assert(markup.includes(key+"-src 'sha256-"+sum(asset)+"'"));
  for (const limit of ['default-src','form-action','base-uri','object-src','connect-src'])assert(markup.includes(limit+" 'none'"));
  assert(page.includes('<html lang="'+lang+'">'));
  assert(!/fetch\(|innerHTML|cookie[ =]|\.storage\b|sendBeacon|XMLHttpRequest|localStorage|eval\(|setInterval|sessionStorage|indexedDB|navigation\.|window\.location/iu.test(js));
  assert(!/<form\b|<iframe\b|<script\s|[ \t]on\w+=|<a[ \t]/iu.test(markup));
  assert(!/file:\/|C:\\Users\\|\.internal\/|https?:\/\/app\.box/i.test(page));
  assert(!/https?:\/\//i.test(markup.replaceAll('http://www.w3.org/2000/svg','')));
  const ids=Array.from(markup.matchAll(/\sid="([^"]+)"/g),m=>m[1]);
  assert.equal(ids.length,new Set(ids).size);
  for(const [,key]of markup.matchAll(/\s(?:for|aria-labelledby)="([^"]+)"/g))assert(ids.includes(key));
  if(!file.startsWith('web/'))assert(!/url\("(?!data:)/.test(css));
  await inputSimulation(js,markup.split('<body>')[1],lang);
}
console.log('OK · automatic offers and manual fallback · 4 built pages, languages, input changes, CSP, clear and pagehide');
