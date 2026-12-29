import { publicPage } from '../public.mjs';
import { inspectSite } from '../shops.mjs';
import { seeOffer } from '../offer.mjs';
import { uncertain } from '../prices.mjs';

// Executed only in an authorised, active top document after worker checks.
export function inspectPrice(address,doc,at,watch){
  const page=publicPage(address);
  if(!page)return uncertain('outside');
  if(watch&&!watch.ready(address))return uncertain('waiting');
  if(page.key!=='custom')return inspectSite(address,doc,at);
  const plan=seeOffer(address,doc);
  if(plan.state!=='lookup')return plan;
  // No follow on a stale popup check, a tab without its observer or a
  // document that's changing. The observer owns this document's sole GET.
  if(!watch?.ready(address))return uncertain('unverified');
  const revision=watch.revision;
  const valid=()=>watch.revision===revision&&watch.ready(address);
  return watch.clause.check(address,plan,valid).then(result=>{
    if(!valid())return uncertain('outside');
    const fresh=seeOffer(address,doc);
    if(fresh.state!=='lookup'||fresh.target!==plan.target||fresh.first!==plan.first||
       fresh.duration!==plan.duration||fresh.upTo!==plan.upTo)return uncertain('changed');
    return result;
  });
}
