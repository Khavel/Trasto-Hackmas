// Content-side, same-origin and bounded. The extension service worker has
// connect-src 'none'. No arbitrary proxy, page bridge or background polling.
import { publicPage, publicTermsPaths } from '../public.mjs';
import { matchClause } from '../match.mjs';
import { uncertain } from '../prices.mjs';

export const clauseCap=16384;
export function oneClause(request,clock=()=>Date.now()){
  let entry=null;
  function cancel(){
    entry?.controller?.abort();
  }
  async function check(address,plan,valid){
    const page=publicPage(address);
    const fail=()=>uncertain('unverified');
    if(!page||page.key!=='custom'||plan?.state!=='lookup'||!valid()||
      !publicTermsPaths.some(path=>page.origin+path===plan.target))return fail();
    const key=[plan.target,plan.first,plan.duration,plan.upTo].join('|');
    if(entry){
      if(entry.key!==key||clock()-entry.start>300000||clock()<entry.start)return fail();
      const last=await entry.task;
      return valid()?last:fail();
    }
    const controller=new AbortController();
    entry={key,start:clock(),controller,task:null};
    const timer=setTimeout(()=>controller.abort(),2500);
    const live=()=>!controller.signal.aborted&&valid();
    async function read(){
      let response,reader;
      try{
        if(!live())return fail();
        response=await request(plan.target,{
          method:'GET',mode:'same-origin',credentials:'omit',cache:'no-store',
          redirect:'error',referrerPolicy:'no-referrer',signal:controller.signal
        });
        if(!live()||response.status!==200||response.redirected||response.url!==plan.target||
          response.type!=='basic'||!response.body)return fail();
        const length=response.headers.get('content-length');
        if(length!==null&&(!/^\d{1,5}$/u.test(length)||+length>clauseCap))return fail();
        const mime=/^\s*(text\/(?:plain|html))(?:\s*;\s*charset\s*=\s*"?utf-8"?)?\s*$/iu.exec(response.headers.get('content-type')||'');
        if(!mime||response.headers.get('content-disposition'))return fail();
        reader=response.body.getReader();
        const decode=new TextDecoder('utf-8',{fatal:true});
        let body='',n=0;
        for(let i=0;i<256&&live();i++){
          const {value,done}=await reader.read();
          if(!live())return fail();
          if(done)return matchClause(plan,body+decode.decode(),mime[1].toLowerCase());
          n+=value.byteLength;
          if(n>clauseCap)return fail();
          body+=decode.decode(value,{stream:true});
        }
        return fail();
      }catch{
        return fail();
      }finally{
        clearTimeout(timer);
        entry.controller=null;
        if(reader)void reader.cancel().catch(()=>{});
        else if(response?.body)void response.body.cancel().catch(()=>{});
        controller.abort();
      }
    }
    entry.task=read();
    const result=await entry.task;
    return valid()?result:fail();
  }
  return {check,cancel};
}
