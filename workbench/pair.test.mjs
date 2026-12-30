import assert from 'node:assert/strict';
import { shopAmounts,shopAmount,pairCard,inspectSelection,sampleMarks,pairLimit } from './pair.mjs';

export async function verifyPair(api) {
  function compare(a,b){
    const raw=api.Compare(a,b);
    assert(!/PRIVATE|HOST|\.trx|\b[\da-f]{8}-|stack|trace|time/i.test(raw));
    return JSON.parse(raw);
  }
  function report(age,mask,reverse=false){
    const at=new Date(Date.now()-age*60000).toISOString();
    const tests=[1,2,3],bad=i=>!!((1<<(i-1))&mask);
    const failed=tests.filter(bad).length;
    if(reverse)tests.reverse();
    const rows=tests.map(i=>'<UnitTestResult testName="PRIVATE_'+i+'" computerName="HOST" testId="'+
      'a1234567-0000-4040-aaa4-abc00000000'+i+'" outcome="'+(bad(i)?'Failed':'Passed')+'"/>');
    const text=['<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">',
      '<Times start="'+at+'" finish="'+at+'"/>','<Results>',...rows,'</Results>',
      '<ResultSummary outcome="'+(failed?'Failed':'Passed')+'">',
      '<Counters total="3" executed="3" passed="'+(3-failed)+'" failed="'+failed+'"/>',
      '</ResultSummary></TestRun>'].join('');
    return new File([text],'PRIVATE_'+age+'.TrX');
  }
  function views(view){
    for(const locale of ['en','es']){
      const card=pairCard(locale,view);
      assert(card.heading&&card.body&&card.stamp&&card.pose);
      assert(!/PRIVATE|undefined|null|\{\w+\}/.test(JSON.stringify(card)));
    }
    if(view.mine){
      assert.deepEqual(shopAmounts(view,true),[]);
      assert.deepEqual(shopAmounts(view,false),[]);
      assert(!/€|coffee shop|tienda de café/.test(pairCard('en',view).body+pairCard('es',view).body));
      assert.deepEqual(sampleMarks(view,true),[]);
      assert.deepEqual(sampleMarks(view,false),[]);
    }
  }
  const sample=variant=>JSON.parse(api.SamplePair(variant));
  for(const mask of [-1,8])assert.equal(JSON.parse(api.TryShift(mask)).state,'invalid');
  for(let mask=0;mask<8;mask++){
    const edited=JSON.parse(api.TryShift(mask));
    const fromReports=await inspectSelection([report(1,mask),report(5,4)],compare);
    assert.deepEqual(edited,fromReports);
    assert.deepEqual(sampleMarks({mine:false,report:edited,mask},false),
      [1,2,4].map(bit=>mask&bit?'fail':'pass'));
  }
  assert.equal(sample(-1).state,'invalid');
  views({report:null,mine:false});
  assert.deepEqual(sampleMarks({mine:false,report:null},false),['covered','covered','covered']);
  for(const [variant,mask] of [[0,0],[1,1],[3,4]]){
    const result=await inspectSelection([report(1,mask),report(5,4)],compare);
    assert.deepEqual(result,sample(variant));
    const example={mine:false,report:result};
    views(example);
    assert.deepEqual(shopAmounts(example,true),[500,2000,24000]);
    const expected=variant===1?[600,2000,22500]:variant===3?[500,2000,24000]:[500,2000,22500];
    assert.deepEqual(shopAmounts(example,false),expected);
    assert.equal(shopAmount(600,'en'),'€6');
    assert.equal(shopAmount(600,'es'),'6 €');
    assert.deepEqual(sampleMarks(example,true),['pass','pass','fail']);
    assert.deepEqual(sampleMarks(example,false),[1,2,3].map(i=>i===variant?'fail':'pass'));
  }
  function bits(n){return n.toString(2).split('1').length-1;}
  for(let a=0;a<8;a++)for(let b=0;b<8;b++){
    const expected={state:'compared',total:3,firstPassed:3-bits(a),latestPassed:3-bits(b),
      changes:{recovered:bits(a&~b),persistent:bits(a&b),regressions:bits(b&~a)}};
    const first=report(21,a),last=report(2,b,true);
    const proof=await inspectSelection([first,last],compare);
    assert.deepEqual(proof,expected);
    assert.deepEqual(await inspectSelection([last,first],compare),expected);
    views({mine:true,report:proof});
  }
  const identical=report(1,3),raw=report(2,7);
  const old=await inspectSelection([report(1442,4),raw],compare);
  assert.equal(old.state,'stale');
  const same=await inspectSelection([identical,identical],compare);
  assert.equal(same.state,'invalid');
  const bad=new File(['PRIVATE_ERROR'],'wrong.trx');
  assert.equal((await inspectSelection([raw,bad],compare)).state,'invalid');
  const badBytes=new File([Uint8Array.of(255,244)],'other.trx');
  assert.equal((await inspectSelection([raw,badBytes],compare)).state,'invalid');
  let reads=0;
  const doNotRead={name:'wrong.trx',size:1,arrayBuffer:async()=>{reads++;throw Error('PRIVATE_INPUT');}};
  for(const files of [[raw],[raw,raw,raw],[doNotRead,{...doNotRead,size:pairLimit+1}],
    [doNotRead,{...doNotRead,name:'wrong.txt'}],[{...doNotRead,size:0},raw]]){
    assert.equal((await inspectSelection(files,compare)).state,'size');
  }
  assert.equal(reads,0);
  const first=new Uint8Array([5,2,3,7]);
  const copied={name:'PRIVATE.trx',size:first.length,arrayBuffer:()=>Promise.resolve(first.buffer)};
  assert.deepEqual(await inspectSelection([copied,doNotRead],compare),{state:'invalid'});
  assert.equal(reads,1);
  assert(first.every(x=>x===0));
  for(const state of ['size','invalid','stale','reading'])views({mine:true,report:{state}});
  console.log('TRX · 64 outcome pairs in both orders, 3 examples and file limits verified in WebAssembly.');
}
