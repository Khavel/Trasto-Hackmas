import { coffeeShop,priceTargets } from '../fixtures/coffee/shop.mjs';
import { languagePack, phrase } from './locale.mjs';

export const pairLimit=2*1024*1024;

// This separate path never appends a receipt to the fictional history.
// Reject wrong selections before reading even one byte. File names never
// cross the .NET boundary, and errors are reduced to a short code.
export async function inspectSelection(files,compare,isActive=()=>true){
  if(files.length!==2||files.some(file=>!file||!Number.isSafeInteger(file.size)||
    file.size<=0||file.size>pairLimit||!/[.]trx$/iu.test(file.name)))
    return {state:'size'};
  const buffers=[];
  try{
    for(const file of files){
      if(!isActive())return {state:'cancelled'};
      const bytes=new Uint8Array(await file.arrayBuffer());
      buffers.push(bytes);
      if(bytes.byteLength!==file.size)return {state:'invalid'};
    }
    if(!isActive())return {state:'cancelled'};
    return compare(buffers[0],buffers[1]);
  }catch{return {state:'invalid'};}
  finally{for(const bytes of buffers)bytes.fill(0);}
}

export function pairCard(locale,view){
  const w=languagePack[locale],r=view.report,custom=view.mine;
  const stamp=custom?w.pairLocal:w.pairSample;
  const card=(heading,body,pose='inspect',tone='ready')=>({heading,body,pose,stamp,tone});
  if(!r)return card(w.pairPrompt,w.pairHint);
  if(r.state==='reading')return card(w.pairReading,w.pairWorking);
  if(r.state==='stale')return card(w.pairStale,w.pairExpired,'inspect','unknown');
  if(r.state!=='compared')return card(w.pairInvalid,r.state==='size'?w.pairNeed:w.pairCannot,'inspect','unknown');
  const {recovered,persistent,regressions}=r.changes;
  if(!custom){
    if(view.mask!==undefined&&regressions){
      const cases=[w.shopFirst,w.shopRenewal].filter((_,i)=>view.mask&(1<<i));
      return card(regressions===1?w.pairBroken:phrase(w.pairBrokenMany,{n:regressions}),
        cases.join(' + ')+'. '+(persistent?w.yearStill:w.yearFixed),'warning','show');
    }
    if(regressions>0)return card(w.pairFresh,w.pairFreshBody,'warning','show');
    if(persistent>0)return card(w.pairContinues,w.pairStill,'found','repeat');
    return card(w.pairGood,w.pairGift,'gift','withdraw');
  }
  if(r.latestPassed===r.total)return card(recovered?w.pairFixed:w.pairGreen,
    phrase(w.pairFixedBody,{n:r.latestPassed,total:r.total}),'gift','withdraw');
  const header=regressions>0?
    (regressions===1?w.pairBroken:phrase(w.pairBrokenMany,{n:regressions})):
    (persistent===1?w.pairOldOne:phrase(w.pairOldMany,{n:persistent}));
  return card(header,phrase(w.pairCounts,{r:recovered,p:persistent}),
      regressions?'warning':'found',regressions?'show':'repeat');
}

// Amounts only identify the three invented cases in TrxExample.
// Never draw a guessed per-test breakdown for a selected report.
export function sampleMarks(view,first){
  if(view.mine)return [];
  if(!first&&!view.report)return ['covered','covered','covered'];
  if(view.report&&view.report.state!=='compared')return [];
  return shopAmounts(view,first).map((value,i)=>value===priceTargets[i]?'pass':'fail');
}

// The TRX reader only returns counts. No visitor file can supply a currency amount.
export function shopAmounts(view,first){
  if(view.mine||!first&&!view.report||view.report&&view.report.state!=='compared')return [];
  if(!first&&view.mask!==undefined)
    return priceTargets.map((correct,i)=>view.mask&(1<<i)?[600,2100,24000][i]:correct);
  const round=first||view.report.changes.persistent?2:view.report.changes.regressions?3:4;
  const {first:intro,renewal,annual}=coffeeShop(round);
  return [intro,renewal,annual];
}
export function shopAmount(cents,lang){
  return lang==='es'?cents/100+' €':'€'+cents/100;
}
