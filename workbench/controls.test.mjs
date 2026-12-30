// Exercise our built controller and compiled exports against a tiny in-memory
// model of the declared controls. No access to an existing browser or user data.
import assert from 'node:assert/strict';
import { runInNewContext } from 'node:vm';
import { languagePack } from './locale.mjs';

export async function verifyControls(api,page,lang,web,hash=''){
  const [html,rest]=page.split('<script type="module">');
  const js=rest.split('</script>')[0];
  const entry=js.indexOf('const runtimeVersion=');
  assert(entry>0);
  const program=js.slice(entry,js.lastIndexOf('}'));
  const elements=new Map(),groups={},events={},timers=new Map();
  let next=0,comparisons=0;
  const make=()=>({
    children:[],attributes:{},dataset:{},textContent:'',value:'',files:[],disabled:false,
    append(...nodes){this.children.push(...nodes);},
    focus(){document.activeElement=this;},
    replaceChildren(){this.children=[];},
    showModal(){this.open=true;},close(){this.open=false;},
    setAttribute(k,v){this.attributes[k]=String(v);},
    removeAttribute(k){delete this.attributes[k];},
    getClientRects(){return [{}];}
  });
  const special={'.thought':make(),'.response':make(),'#run span':make(),'#night-inputs p':make()};
  for(const [tag] of html.matchAll(/<[^<>]+>/g)){
    const take=key=>new RegExp(' '+key+'="([^"]*)"').exec(tag)?.[1];
    const node=make(),id=take('id');
    if(id)elements.set(id,node);
    if(take('value'))node.value=take('value');
    for(const key of ['i','topic','login','cart']){
      const value=take('data-'+key);
      if(!value)continue;
      node.dataset[key]=value;
      (groups['[data-'+key+']']??=[]).push(node);
    }
  }
  const get=id=>{assert(elements.has(id),id);return elements.get(id);};
  for(const id of ['condition','report'])get(id).value='normal';
  const document={
    documentElement:{lang},getElementById:get,activeElement:null,
    body:{...make(),hasAttribute:k=>web&&k==='data-site'},
    querySelector:key=>special[key],querySelectorAll:key=>groups[key]||[],
    createElement:()=>make(),addEventListener:(key,handler)=>{events[key]=handler;}
  };
  document.activeElement=document.body;
  const invoke=async input=>JSON.parse(await api.Try(JSON.stringify(input)));
  invoke.sample=mode=>JSON.parse(api.SamplePair(mode));
  invoke.shift=failed=>JSON.parse(api.TryShift(failed));
  invoke.compare=(a,b)=>{comparisons++;return JSON.parse(api.Compare(a,b));};
  await invoke({event:'reset'});
  await runInNewContext('(async()=>{'+program+'})()',{
    Uint8Array,document,location:{hash},window:{addEventListener:(key,handler)=>{events[key]=handler;}},
    startWorkbench:async()=>invoke,matchMedia:()=>({matches:true,addEventListener(){}}),
    setTimeout:fn=>{timers.set(++next,fn);return next;},clearTimeout:id=>timers.delete(id)
  },{timeout:5000,contextCodeGeneration:{strings:false,wasm:false}});
  const tab=kind=>groups['[data-topic]'].find(t=>t.dataset.topic===kind).onclick();
  const tap=key=>get(key).onclick();
  function pick(...files){
    const input=get('pair-reports');
    input.files=files;
    input.value='PRIVATE_FILES';
    const result=input.onchange();
    assert.equal(input.value,'');
    input.files=[];
    return result;
  }
  function report(age,fail){
    const at=new Date(Date.now()-age*60000).toISOString();
    const tests=Array.from({length:7},(_,i)=>'<UnitTestResult testName="PRIVATE_TEST" testId="'+
      '12345678-1000-4000-abcd-00000000000'+i+'" outcome="'+(i<fail?'Failed':'Passed')+'"/>');
    const text=['<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">',
      '<Times start="'+at+'" finish="'+at+'"/>','<Results>',...tests,'</Results>',
      '<ResultSummary outcome="'+(fail?'Failed':'Passed')+'">',
      '<Counters total="7" executed="7" passed="'+(7-fail)+'" failed="'+fail+'"/>',
      '</ResultSummary></TestRun>'].join('');
    return new File([text],'PRIVATE_FILE_'+age+'.trx');
  }
  const words=languagePack[lang],verdict=key=>assert.equal(get('headline').textContent,words[key]);
  const figures=()=>['recovered','persistent','regressions'].map(id=>get(id).textContent);
  const absent=()=>{
    assert.deepEqual(figures(),['–','–','–']);
    for(const id of ['before-count','after-count']){
      const e=get(id);
      assert.equal(e.textContent,'–');
      assert(!('aria-label' in e.attributes));
      assert(!('many' in e.dataset));
    }
  };
  if(hash==='#catch'||hash==='#offer'){
    assert.equal(get('calls').textContent,'0');
    assert.equal(get('nudges').textContent,'0');
    assert(get('ledger').disabled);
    if(hash==='#catch'){
      verdict('pairPrompt');
      assert(!get('pair-inputs').hidden);
      assert.equal(get('slips').dataset.sample,'true');
      assert.deepEqual(get('after-dots').children.map(n=>n.textContent),['?','?','?']);
      tap('reveal');verdict('pairFresh');
      assert.equal(get('before-dots').children[2].dataset.mark,'fail');
      assert(get('before-dots').children[2].textContent.includes('240'));
      assert.equal(get('after-dots').children[0].dataset.mark,'fail');
      assert(get('after-dots').children[0].textContent.includes('6'));
      assert(get('after-dots').children[2].textContent.includes('225'));
      const flip=i=>get('after-dots').children[i].onclick();
      flip(1);assert.deepEqual(figures(),['1','0','2']);
      flip(2);assert.deepEqual(figures(),['0','1','2']);
      flip(0);assert.deepEqual(figures(),['0','1','1']);
      assert(get('subtitle').textContent.includes(words.shopRenewal));
      flip(1);verdict('pairContinues');
      flip(2);verdict('pairGood');
      flip(0);verdict('pairBroken');
      tap('solve');verdict('pairGood');
    }else{
      verdict('startPrice');
      assert(!get('price-inputs').hidden);
    }
    await tab('guard');
    assert.equal(get('calls').textContent,'2');
    assert.equal(get('nudges').textContent,'1');
    await tab('price');
    await tab('guard');
    assert.equal(get('calls').textContent,'2');
    await invoke({event:'reset'});
    return;
  }
  assert.equal(get('calls').textContent,'2');
  assert.equal(get('nudges').textContent,'1');
  tab('pair');verdict('pairPrompt');
  tap('reveal');verdict('pairFresh');assert.deepEqual(figures(),['1','0','1']);
  tap('reveal');verdict('pairContinues');assert.deepEqual(figures(),['0','1','0']);
  tap('solve');verdict('pairGood');assert.deepEqual(figures(),['1','0','0']);
  tap('reveal');verdict('pairPrompt');
  const early=report(7,5),recent=report(2,4),fixed=report(1,0);
  await pick(recent,early);
  assert(get('shop-labels').hidden);assert.equal(get('slips').dataset.sample,'false');
  assert.equal(comparisons,1);
  assert.equal(get('decision').textContent,words.pairLocal);
  assert.equal(get('before-count').textContent,'2 / 7');
  assert.equal(get('after-count').textContent,'3 / 7');
  assert.deepEqual(figures(),['1','4','0']);
  assert(get('before-dots').hidden&&get('after-dots').hidden&&get('solve').hidden);
  assert(!JSON.stringify([...elements.values()]).includes('PRIVATE_'));
  tap('language');
  assert.deepEqual(figures(),['1','4','0']);
  tap('language');
  await pick(early,fixed);
  verdict('pairFixed');
  assert.deepEqual(figures(),['5','0','0']);
  await pick(early);verdict('pairInvalid');
  assert.equal(comparisons,2);
  assert.deepEqual(figures(),['–','–','–']);
  await pick(early,early);verdict('pairInvalid');
  await pick(report(1480,4),fixed);verdict('pairStale');
  await pick(early,recent);
  assert.equal(comparisons,5);
  tab('guard');absent();
  tap('ledger');
  assert.equal(get('items').children.length,1);
  assert.equal(get('count').textContent,words.onlyOne);
  assert(words.onlyOne&&!/\d/.test(words.onlyOne));
  assert(!/PRIVATE_|2 \/ 7|3 \/ 7/.test(get('dump').textContent));
  tap('close');
  tab('pair');
  let done,secondRead=false;
  const delayed={size:1,name:'PRIVATE_WAIT.trx',arrayBuffer:()=>new Promise(resolve=>{done=resolve;})};
  const second={...delayed,arrayBuffer:()=>{secondRead=true;return new ArrayBuffer(1);}};
  const inFlight=pick(delayed,second);
  verdict('pairReading');
  tab('price');
  done(new ArrayBuffer(1));
  await inFlight;
  assert.equal(comparisons,5);
  assert(!secondRead);
  absent();
  tab('pair');
  await pick(early,recent);
  events.pagehide();
  verdict('pairPrompt');
  assert.deepEqual(figures(),['–','–','–']);
  await pick(early,recent);
  await tap('restart');
  absent();
  assert.equal(get('calls').textContent,'0');
  assert.equal(get('nudges').textContent,'0');
  await invoke({event:'reset'});
}
