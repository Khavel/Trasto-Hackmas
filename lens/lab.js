// Static page. All user input stays in the active document.
const el=id=>document.getElementById(id);
const each=(selector,fn)=>document.querySelectorAll(selector).forEach(fn);
const show=(id,text)=>{el(id).textContent=text;};
let locale=document.documentElement.lang;
let period=12, numericMode=false, selected='coffee', reuseNumbers=false, timer;
const lang=()=>labels[locale];
const euros=n=>money(n,locale);
const durationText=n=>n+' '+lang()[n===1?'one':'plural'];
const time=()=>Number(el('duration').value);
const inserted=(id,v)=>interpolate(lang()[id],v);

function paintBars(model){
  const graph=el('chart');
  graph.replaceChildren();
  const max=Math.max(model.first,model.renewal,1);
  const width=360/model.months,space=model.months===24?3:5;
  for(let i=0;i<model.months;i++){
    const isIntro=i<model.duration;
    const value=isIntro?model.first:model.renewal;
    const height=4+50*value/max;
    const rect=document.createElementNS('http://www.w3.org/2000/svg','rect');
    for(const [key,val] of Object.entries({x:i*width+space/2,y:55-height,width:width-space,height,rx:Math.min(height/2,4),
      class:isIntro?'promo':'usual'}))rect.setAttribute(key,val);
    graph.append(rect);
  }
}
function say(text){
  clearTimeout(timer);
  show('announce','');
  timer=setTimeout(()=>show('announce',text),300);
}
function getModel(){
  if(automatic)return !receipt?uncertain('checking'):
    receipt.state==='unknown'?receipt:{...receipt,...estimate(receipt,period)};
  if(numericMode)return estimate({first:asCents(el('amount').value),renewal:asCents(el('renewal').value),
    duration:time(),upTo:el('upto').checked},period);
  const active=el('together').checked;
  const ad=active?el('ad').value:'';
  if(active&&!compact(ad,128))return uncertain('conflict');
  return readClause(el('terms').value,ad,period);
}

function render(){
  const m=getModel(),w=lang();
  const unknown=m.state==='unknown',checking=unknown&&m.reason==='checking';
  el('automatic').hidden=!automatic;
  el('mode').hidden=el('examples').hidden=automatic;
  show('lead',automatic?w.lead:w.manualLead);
  show('fallback',automatic?w.fallback:w.returnAuto);
  el('proofLine').hidden=!automatic||checking||!w.listings[offerId][2];
  el('checking').hidden=!checking;
  const pose=unknown||m.upTo?'inspect':m.state==='alert'?'warning':'asleep';
  const mascot=document.querySelector('.mascot');
  mascot.dataset.pose=pose;
  mascot.setAttribute('aria-label',w.poses[pose]);
  document.querySelector('.machine').dataset.state=m.state;
  show('murmur',checking?w.checkingShort:unknown?w.ask:m.upTo?w.range:w[m.state]);
  el('written').hidden=automatic||numericMode;
  el('manual').hidden=automatic||!numericMode;
  el('adbox').hidden=!el('together').checked;
  el('sentence').setAttribute('aria-pressed',!numericMode);
  el('numbers').setAttribute('aria-pressed',numericMode);
  each('[data-period]',b=>b.setAttribute('aria-pressed',+b.dataset.period===period));
  each('[data-example]',b=>b.setAttribute('aria-pressed',!numericMode&&selected===b.dataset.example));
  show('count',durationText(time()));
  el('duration').setAttribute('aria-valuetext',durationText(time()));
  el('unknown').hidden=!unknown||checking;
  el('retry').hidden=automatic||numericMode;
  el('known').hidden=unknown;
  el('amount').setAttribute('aria-invalid',numericMode&&asCents(el('amount').value)===null);
  el('renewal').setAttribute('aria-invalid',numericMode&&asCents(el('renewal').value)===null);
  if(unknown){
    for(const id of ['total','intro-label','intro-price','regular-label','regular-price','note','after','chart'])show(id,'');
    if(checking){
      clearTimeout(timer);
      for(const id of ['assumption','announce','reason'])show(id,'');
      return;
    }
    const why=w[m.reason==='period'?'periodError':m.reason]||w.format;
    show('reason',why);
    show('assumption',w.unknownNote);
    say(w.unknown+'. '+why);
    return;
  }
  show('reason','');
  const total=m.low===m.high?euros(m.low):euros(m.low)+' – '+euros(m.high);
  el('total').dataset.length=total.length>23?'wide':total.length>12?'long':'short';
  show('total',total);
  const length=durationText(m.duration);
  const after=inserted(m.upTo?'bound':'exact',{time:length,renewal:euros(m.renewal)});
  const n=Math.min(m.duration,period);
  const note=m.upTo?inserted('possible',{time:length}):m.delta===0?w.same:inserted(
    m.delta>0?'rise':'drop',{delta:euros(Math.abs(m.delta))});
  show('note',note);
  show('intro-label',inserted('mul',{count:n,rate:euros(m.first)}));
  show('intro-price',euros(n*m.first));
  show('regular-label',inserted('mul',{count:period-n,rate:euros(m.renewal)}));
  show('regular-price',euros((period-n)*m.renewal));
  show('after',after);
  show('assumption',automatic?(m.source==='link'?w.linked:w.visibleRate):numericMode?w.manual:el('together').checked?w.compared:selected?w.sample:w.clause);
  paintBars(m);
  say(durationText(period)+'. '+total+'. '+after+' '+note);
}

function switchMode(useNumbers){
  if(useNumbers&&!numericMode&&!reuseNumbers){
    const sample=getModel();
    if(sample.state!=='unknown'){
      const input=n=>(n/100).toFixed(2).replace(/\.00$/u,'').replace('.',locale==='es'?',':'.');
      el('amount').value=input(sample.first);
      el('renewal').value=input(sample.renewal);
      el('duration').value=String(sample.duration);
      el('upto').checked=sample.upTo;
    }else{
      el('amount').value='';
      el('renewal').value='';
      el('duration').value='1';
      el('upto').checked=false;
    }
  }
  if(useNumbers)reuseNumbers=true;
  numericMode=useNumbers;
  render();
}
function choose(key){
  selected=key;
  reuseNumbers=false;
  const [sentence='',ad='']=key?lang().examples[key]:[];
  el('terms').value=sentence;
  el('ad').value=ad;
  el('together').checked=!!ad;
  numericMode=false;
  render();
}
function translate(){
  const w=lang();
  document.documentElement.lang=locale;
  document.title=w.title;
  if(document.body?.hasAttribute('data-site')){
    const home=el('home');
    show('openStore',locale==='es'?'Ver la tienda (EN)':'See Trasto in the shop');
    home.href=locale==='es'?'es.html':'index.html';
    home.setAttribute('aria-label',locale==='es'?'Volver a la historia de Trasto':'Back to Trasto’s story');
  }
  each('[data-i]',node=>{node.textContent=w[node.dataset.i];});
  each('[data-period]',node=>{node.textContent=durationText(+node.dataset.period);});
  for(const [id,key] of Object.entries({'switch':'lang',close:'close',period:'period',mode:'mode',examples:'exampleGroup'}))
    el(id).setAttribute('aria-label',w[key]);
  show('switch',w.switchTo);
  el('terms').placeholder=w.placeholder;
  el('ad').placeholder=w.adHint;
  if(automatic){pickDeal(offerId);return;}
  if(selected&&!numericMode){const reuse=reuseNumbers;choose(selected);reuseNumbers=reuse;}
  else render();
}
const watchShop=installStore();
el('sentence').onclick=()=>switchMode(false);
el('numbers').onclick=()=>switchMode(true);
el('retry').onclick=()=>{switchMode(true);el('amount').focus();};
el('switch').onclick=()=>{locale=locale==='es'?'en':'es';translate();};
el('clear').onclick=()=>{choose(null);el('terms').focus();};
for(const id of ['terms','ad','together'])el(id).oninput=()=>{selected=null;reuseNumbers=false;render();};
for(const id of ['duration','upto','amount','renewal'])el(id).oninput=render;
each('[data-example]',b=>b.onclick=()=>choose(b.dataset.example));
each('[data-period]',b=>b.onclick=()=>{period=+b.dataset.period;render();});
for(const id of ['privacy','about'])el(id).onclick=()=>el('help').showModal();
el('close').onclick=()=>el('help').close();
show('credits',credits);
addEventListener('pagehide',()=>{
  watchShop.pause();
  openQuotation(false);
  clearTimeout(timer);
  for(const id of ['terms','ad','amount','renewal'])el(id).value='';
  el('together').checked=el('upto').checked=false;
  el('duration').value='1';
  selected=null;
  reuseNumbers=false;
  numericMode=false;
  render();
  clearTimeout(timer);
  show('announce','');
});
translate();
