const get=name=>document.getElementById(name);
const all=(query,callback)=>document.querySelectorAll(query).forEach(callback);
const label=(id,value)=>{ get(id).textContent=value; };
const text=(selector,value)=>{document.querySelector(selector).textContent=value;};
const reduce=matchMedia('(prefers-reduced-motion: reduce)');
let locale=document.documentElement.lang;
let topic='guard',login=0,cart=1,runChoice=null,working=true;
let phases={guard:'boot',price:'untried'};
let outputs={guard:null,price:null};
let data=[],totals={documents:0,alerts:0,steps:0};
let animation=0,announcement=0,pairEpoch=0;
let pairView={mine:false,report:null};
const words=()=>languagePack[locale];
const place=(key,args)=>phrase(words()[key],args);
const numbers=()=>({first:asCents(get('first').value),renewal:asCents(get('renewal').value)});
const dirty=()=>phases[topic]=topic==='price'&&Object.values(numbers()).includes(null)?'invalid':'edited';

function pose(value){
  clearTimeout(animation);
  get('trasto').dataset.pose=value;
  get('trasto').setAttribute('aria-label',value==='dive'&&reduce.matches?words().returnPet:words().trasto);
}
function dive(end){
  if(reduce.matches){pose(end);return;}
  pose('peek');
  animation=setTimeout(()=>{
    pose('dive');
    animation=setTimeout(()=>pose(end),790);
  },170);
}
function announce(value) {
  clearTimeout(announcement);
  label('announce','');
  announcement=setTimeout(()=>label('announce',value),120);
}
function translate(){
  const w=words();
  document.documentElement.lang=locale;
  document.title=w.title;
  all('[data-i]',n=>{n.textContent=w[n.dataset.i];});
  for(const [id,key] of Object.entries({language:'locale',story:'story',switcher:'switcher',trasto:'trasto',close:'close',restart:'restart'}))
    get(id).setAttribute('aria-label',w[key]);
  label('language',w.switch);
  label('engine',place('version',{version:runtimeVersion}));
  label('task',w.mode);
  get('story').hidden=!siteLinks;
  if(siteLinks){
    get('story').setAttribute('href',locale==='es'?'es.html':'index.html');
    get('lens').setAttribute('href',locale==='es'?'lupa.html':'lens.html');
  }
}

function unresolved(){
  const r=outputs[topic]?.result;
  return phases[topic]==='result'&&r?.receipt&&r[topic]!=='none'&&
    (r.receipt.state==='alert'||r.receipt.event==='ack');
}
function pending(){
  return unresolved()&&outputs[topic].result[topic]==='pending';
}
function clearPair(){
  pairEpoch++;
  pairView={mine:false,report:null};
  get('pair-reports').value='';
  for(const id of ['before-count','after-count','recovered','persistent','regressions'])label(id,'–');
  for(const id of ['before-dots','after-dots'])get(id).replaceChildren();
  for(const id of ['before-count','after-count']){
    get(id).removeAttribute('aria-label');
    delete get(id).dataset.many;
  }
  for(const id of ['recovered','persistent','regressions'])delete get(id).dataset.many;
}
function compareDemo(variant){
  if(topic!=='pair'||!runChoice||working)return;
  clearPair();
  try{pairView.report=runChoice.sample(variant);}
  catch{pairView.report={state:'invalid'};}
  paint('pair');
}
function flipTest(index){
  if(topic!=='pair'||!runChoice||working||pairView.mine||pairView.report?.state!=='compared')return;
  const mask=sampleMarks(pairView,false).reduce((bits,state,i)=>
    state==='fail'?bits|(1<<i):bits,0)^(1<<index);
  try{pairView={mine:false,mask,report:runChoice.shift(mask)};}
  catch{pairView={mine:false,report:{state:'invalid'}};}
  paint('pair');
  get('after-dots').children[index]?.focus({preventScroll:true});
}
async function ownReports(){
  const pick=get('pair-reports');
  const selected=Array.from(pick.files||[]);
  pick.value='';
  if(topic!=='pair'||!runChoice||working||!selected.length)return;
  const epoch=++pairEpoch;
  pairView={mine:true,report:{state:'reading'}};
  paint('pair');
  const item=await inspectSelection(selected,runChoice.compare,()=>epoch===pairEpoch&&topic==='pair');
  // A tab switch, reset or navigation can occur before a disk read finishes.
  if(epoch!==pairEpoch||topic!=='pair')return;
  pairView.report=item;
  paint('pair');
  if(document.activeElement===document.body)pick.focus({preventScroll:true});
}
function paintComparison(card){
  const w=words(),report=pairView.report,mine=pairView.mine;
  const compared=report?.state==='compared',busy=report?.state==='reading';
  const fictional=!mine&&(!report||compared);
  get('shop-labels').hidden=!fictional;
  get('slips').dataset.sample=fictional?'true':'false';
  label('pair-line',mine?(compared?w.pairUploaded:busy?w.pairWorking:w.pairClear):compared?w.pairExplain:w.pairIntro);
  for(const first of [true,false]){
    const id=first?'before':'after',score=get(id+'-count');
    const total=compared?report.total:3;
    const passed=compared?(first?report.firstPassed:report.latestPassed):2;
    const empty=report&&!compared;
    score.textContent=empty?'–':passed+' / '+total;
    score.setAttribute('aria-label',empty?w.unknown:place('passedLabel',{n:passed,total}));
    score.dataset.many=total>=10000;
    const dots=get(id+'-dots');
    const marks=sampleMarks(pairView,first),values=shopAmounts(pairView,first);
    dots.replaceChildren();
    dots.hidden=marks.length===0;
    for(const [i,state] of marks.entries()){
      const kind=[w.shopFirst,w.shopRenewal,w.shopTotal][i];
      const amount=state==='covered'?'':shopAmount(values[i],locale);
      const editable=!first&&fictional&&compared;
      const mark=content(editable?'button':'span',amount+(state==='covered'?'':' ')+({pass:'✓',fail:'×',covered:'?'})[state]);
      mark.dataset.mark=state;
      if(editable){
        mark.type='button';
        mark.onclick=()=>flipTest(i);
        mark.title=w.editTest;
      }else mark.setAttribute('role','img');
      mark.setAttribute('aria-label',[editable?w.editTest:'',kind,amount,w[state]].filter(Boolean).join(', '));
      dots.append(mark);
    }
  }
  for(const name of ['recovered','persistent','regressions']){
    const count=compared?String(report.changes[name]):'–';
    label(name,count);
    get(name).dataset.many=count.length>4;
  }
  label('reveal',!report?w.reveal:mine||!compared||report.latestPassed===report.total?w.trySample:
    report.changes.persistent?w.swap:w.contrast);
  get('solve').hidden=mine||!compared||report.latestPassed===report.total;
  get('reveal').disabled=!!busy;
  get('pair-reports').disabled=!!busy;
  get('pair-inputs').setAttribute('aria-busy',!!busy);
  document.querySelector('.thought').dataset.tone=card.tone;
}
function paint(source){
  const night=topic==='guard',pair=topic==='pair',w=words(),phase=pair?'pair':phases[topic];
  const ready=!!runChoice&&!working;
  const green=night&&get('report').value==='green';
  const card=pair?pairCard(locale,pairView):describe(locale,topic,phase,outputs[topic]);
  const history=data.length>0;
  document.body.dataset.state=phase;
  get('night-inputs').hidden=!night;
  get('price-inputs').hidden=topic!=='price';
  get('pair-inputs').hidden=!pair;
  get('actions').hidden=pair;
  get('session-stats').hidden=pair;
  get('breakdown').hidden=!pair;
  get('lens').hidden=topic!=='price'||!siteLinks;
  get('controls').disabled=!ready;
  get('restart').disabled=!ready;
  get('trasto').disabled=!ready;
  get('ledger').disabled=!history||working;
  get('switcher').setAttribute('aria-busy',working);
  all('[data-topic]',button=>{
    button.setAttribute('aria-pressed',button.dataset.topic===topic);
    button.disabled=!ready;
  });
  for(const [lane,value] of [['login',login],['cart',cart]]){
    all('[data-'+lane+']',button=>{
      const n=Number(button.dataset[lane]);
      button.setAttribute('aria-label',n===0?w.fixed:n===1?w.failOne:place('failCount',{n}));
      button.setAttribute('aria-pressed',n===(green?0:value));
      button.disabled=green;
    });
  }
  for(const field of ['first','renewal'])get(field).setAttribute('aria-invalid',numbers()[field]===null);
  const active=get('report').value==='normal';
  get('alternate').hidden=night&&!active;
  get('run').disabled=phase==='invalid';
  text('#run span',night?w.check:w.compare);
  label('alternate',night?w.rerun:w.browse);
  get('repair').hidden=!unresolved();
  get('read').hidden=!pending();
  text('#night-inputs p',green?w.allGreen:w.intro);
  label('repair',night?w.fix:w.equal);
  document.querySelector('.response').hidden=!unresolved();
  get('read').disabled=working;
  get('repair').disabled=working;
  label('mode',runChoice?(pair?w.pairMode:w.local):phase==='failed'?w.crash:w.boot);
  label('decision',card.stamp);
  label('headline',card.heading);
  label('subtitle',card.body);
  get('headline').dataset.long=card.heading.length>32?'yes':'no';
  const response=outputs[topic]?.result?.receipt;
  document.querySelector('.thought').dataset.tone=phase==='result'?
    response?.state==='unknown'?'unknown':response?.delivery||'none':phase;
  if(pair)paintComparison(card);
  label('calls',String(totals.documents));
  label('nudges',String(totals.alerts));
  label('documents',totals.documents===1?w.docOne:w.docMany);
  label('alerts',totals.alerts===1?w.alertOne:w.alertMany);
  if(source==='pet'&&reduce.matches)pose(get('trasto').dataset.pose==='dive'?card.pose:'dive');
  else if(source==='pet'||(source==='run'&&response?.delivery==='withdraw')||
      (source==='pair'&&card.tone==='withdraw'))dive(card.pose);
  else pose(card.pose);
  if(pair&&['pair','tab'].includes(source)) announce([card.stamp,card.heading,card.body].join(' '));
  else if(['run','tab','reset'].includes(source))
    announce([card.stamp,card.heading,card.body,totals.documents,get('documents').textContent+'.',
      totals.alerts,get('alerts').textContent+'.'].join(' '));
  else if(phase==='edited'||phase==='invalid'){
    clearTimeout(announcement);label('announce','');
  }
}
function content(tag,s){
  const el=document.createElement(tag);
  el.textContent=s;
  return el;
}
function openDialog(kind){
  const ledger=kind==='timeline',w=words();
  get('timeline').hidden=!ledger;
  get('limits').hidden=ledger;
  label('dialog-heading',ledger?w.history:w.guide);
  if(ledger){
    label('count',totals.steps===1?w.onlyOne:place('totals',{shown:data.length,steps:totals.steps}));
    const list=get('items');
    list.replaceChildren();
    for(const entry of data){
      const r=entry.result.receipt;
      if(!r)continue;
      const view=describe(locale,entry.topic,'result',entry);
      const li=document.createElement('li');
      const heading=content('b','#'+entry.result.steps+' · '+w.events[r.event]+' · '+view.stamp);
      const explanation=content('span',view.heading+' '+view.body);
      const sources=r.reads.map(s=>w.files[s.slot]+(s.result==='read'?'':' ('+w.failedFile+')'));
      li.append(heading,explanation,content('small',sources.join(' → ')||w.zeroFiles));
      if(r.price){
        const clause=content('q',r.price.clause);
        clause.lang='es';
        li.append(clause);
        if(locale==='en')li.append(content('small',w.translation));
      }
      list.append(li);
    }
    label('dump',JSON.stringify(data[0].result,null,2));
  }
  all('#details details',n=>{n.open=false;});
  get('details').showModal();
  get('details').scrollTop=0;
}
function blank(){
  clearPair();
  data=[];totals={documents:0,alerts:0,steps:0};
  outputs={guard:null,price:null};
  phases={guard:'reset',price:'untried'};
  topic='guard';login=0;cart=1;
  get('first').value='5';get('renewal').value='20';
  get('report').value='normal';get('condition').value='normal';
  get('items').replaceChildren();label('dump','');label('count','');
}
async function submit(kind){
  if(working||!runChoice||topic==='pair'&&kind!=='reset')return;
  const night=topic==='guard';
  let input;
  if(kind==='read'){
    if(!pending())return;
    input={event:night?'read-guard':'read-price'};
  }else if(kind==='reset'){
    input={event:'reset'};
  }else if(night){
    input={event:'guard',login,cart,mode:get('report').value,newRun:kind==='alternate'};
  }else if(kind==='alternate'){
    input={event:'browse'};
  }else{
    input={event:'checkout',...numbers(),mode:get('condition').value};
    if(input.first===null||input.renewal===null){dirty();paint();return;}
  }
  working=true;
  const start=document.activeElement;
  get('controls').disabled=true;
  get('read').disabled=get('repair').disabled=true;
  try{
    const result=await runChoice(input);
    if(kind==='reset'&&!result.error)blank();
    else{
      totals=result;
      const entry={topic,input,result};
      outputs[topic]=entry;
      if(result.receipt)data=[entry,...data].slice(0,8);
      phases[topic]='result';
    }
  }catch{
    phases[topic]='failed';
    runChoice=null;
  }finally{
    working=false;
    paint(kind==='reset'?'reset':'run');
    if(start&&start!==document.body&&document.activeElement===document.body){
      const returnTo=start.getClientRects().length&&!start.disabled?start:get('run');
      returnTo.focus({preventScroll:true});
    }
  }
}

all('[data-topic]',button=>button.onclick=()=>{
  if(working)return;
  if(topic==='pair'&&button.dataset.topic!=='pair')clearPair();
  topic=button.dataset.topic;
  // A direct link to the puzzle must not manufacture night shift activity.
  if(topic==='guard'&&phases.guard==='boot')return submit('run');
  paint('tab');
});
for(const key of ['login','cart']){
  all('[data-'+key+']',b=>b.onclick=()=>{
    if(key==='login')login=+b.dataset.login;
    else cart=+b.dataset.cart;
    dirty();paint();
  });
}
for(const id of ['condition','report'])get(id).onchange=()=>{dirty();paint();};
for(const id of ['first','renewal'])get(id).oninput=()=>{dirty();paint();};
get('language').onclick=()=>{locale=locale==='en'?'es':'en';translate();paint('tab');};
get('run').onclick=()=>submit('run');
get('alternate').onclick=()=>submit('alternate');
get('restart').onclick=()=>submit('reset');
get('read').onclick=()=>submit('read');
get('repair').onclick=()=>{
  if(!unresolved()||working)return;
  if(topic==='guard'){login=cart=0;get('report').value='normal';}
  else {get('renewal').value=get('first').value;get('condition').value='normal';}
  return submit('run');
};
get('reveal').onclick=()=>{
  const report=pairView.report;
  if(pairView.mine||report&&(report.state!=='compared'||report.latestPassed===report.total)){
    clearPair();paint('pair');return;
  }
  compareDemo(!report||report.changes.persistent?1:3);
};
get('solve').onclick=()=>{
  compareDemo(0);
  get('reveal').focus({preventScroll:true});
};
get('pair-reports').onchange=ownReports;
window.addEventListener('pagehide',()=>{
  clearPair();
  clearTimeout(announcement);
  label('announce','');
  if(topic==='pair')paint();
});
get('trasto').onclick=()=>paint('pet');
get('ledger').onclick=()=>openDialog('timeline');
get('inside').onclick=()=>openDialog('limits');
get('close').onclick=()=>get('details').close();
document.addEventListener('visibilitychange',()=>{if(document.hidden)paint();});
reduce.addEventListener('change',()=>paint());
label('licences',notices);
translate();
paint();
try{
  runChoice=await startWorkbench();
  working=false;
  // Only these literal entry points have meaning. Never pass a fragment,
  // query, path, file or other external data to the engine.
  if(location.hash==='#catch'||location.hash==='#offer'){
    topic=location.hash==='#catch'?'pair':'price';
    paint('tab');
  }else await submit('run');
}catch{
  working=false;runChoice=null;
  phases.guard='failed';paint();
}
