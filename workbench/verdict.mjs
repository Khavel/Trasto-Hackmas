import { languagePack, phrase } from './locale.mjs';
import { money } from '../lens/prices.mjs';

// The engine decides what to do. This file only maps its answer to words and
// poses. In particular a previously read failure remains a failure.
export function describe(locale,topic,phase,entry){
  const w=languagePack[locale];
  const unit=n=>money(n,locale);
  const title=(a,b,c='peek',d=w.preparing)=>({heading:a,body:b,pose:c,stamp:d});
  switch(phase){
    case 'boot':return title(w.loading,'');
    case 'failed':return title(w.crash,w.crashLine,'inspect',w.unknown);
    case 'reset':return title(w.resetTitle,w.resetLine,'gift',w.cleared);
    case 'untried':return title(w.startPrice,w.startLine,'asleep');
    case 'edited':return title(w.before,w.beforeLine,'inspect');
    case 'invalid':return title(w.valueError,w.valueLine,'inspect',w.unknown);
  }
  const {result,input}=entry;
  if(result.error||!result.receipt)return title(w.problem,result.error==='reset-needed'?w.resetNeeded:w.problemLine,'inspect',w.unknown);
  const {event,state,delivery,reason,night,price}=result.receipt;
  const stamp=w.marks[delivery];
  if(state==='unknown'){
    const byMode=topic==='guard'?
      {missing:w.missingGuard,other:w.otherGuard,old:w.oldGuard,incomplete:w.incompleteGuard}:
      {missing:w.missingPrice,other:w.otherPriceTitle,old:w.oldPrice,'different-plan':w.differentPlan};
    const headline=byMode[input.mode]||w.problem;
    return title(headline,result[topic]==='none'?w.unconfirmed:w.kept,'inspect',w.unknown);
  }
  if(event==='browse')return title(w.silent,w.silentBody,'asleep',stamp);
  if(event==='ack')return title(w.readTitle,w.readLine,'asleep',stamp);
  const repeat=delivery==='repeat'||delivery==='read';
  const repeated=delivery==='repeat'?w.repeatTitle:w.seenTitle;
  if(price){
    const costs={first:unit(price.firstCents),next:unit(price.renewalCents),year:unit(price.yearCents)};
    if(repeat)return title(repeated,phrase(w.morePrice,costs),'asleep',stamp);
    if(delivery==='withdraw')return title(w.matchPrice,phrase(w.withdrawPrice,costs),'gift',stamp);
    if(state==='quiet')return title(w.quietTitle,phrase(w.quietLine,costs),'asleep',stamp);
    return title(phrase(w.riseTitle,costs),phrase(w.riseLine,costs),'warning',stamp);
  }
  if(night){
    if(delivery==='withdraw')return title(w.gone,w.gift,'gift',stamp);
    if(reason==='all-passed')return title(w.clean,w.cleanBody,'asleep',stamp);
    if(state==='quiet')return title(w.gone,w.zeroBody,'asleep',stamp);
    const current=night.lanes.map(c=>c.latest||c.first);
    const suite=key=>current.find(c=>c.lane===key);
    const login=suite('login'),cart=suite('cart');
    const headline=login.passed===login.total?w.cartOnly:cart.passed===cart.total?w.loginOnly:w.both;
    const line=phrase(w.summary,{login:login.passed,cart:cart.passed});
    if(repeat)return title(repeated,headline+' '+phrase(w.totalTests,{n:current.reduce((sum,c)=>sum+c.passed,0)}),'asleep',stamp);
    return title(headline,line,'found',stamp);
  }
  return title(w.problem,w.problemLine,'inspect',w.unknown);
}
