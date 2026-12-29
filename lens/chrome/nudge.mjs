import { money } from '../prices.mjs';

// A small non-modal aside. Everything shown here is a fixed label or an
// independently recomputed number. Merchant text never becomes markup.
export function nudgeCopy(model){
  if(model?.state==='unknown'&&['conflict','unverified','expired'].includes(model.reason)){
    return ['Check the renewal',model.reason==='conflict'?'The offer and terms don’t match.':
      model.reason==='expired'?'The offer date needs a second look.':'I couldn’t confirm the next price.',
      'Check the terms before paying.'];
  }
  if(model?.state!=='alert')return null;
  const eur=n=>money(n,'en');
  const {first,renewal,duration,upTo,low,high}=model;
  const qualifier={
    away:'Without a licence, after the trial',duo:'Duo · couples living together',
    solo:'Individual · new listeners only',
    monthly:model.source==='link'?'Linked renewal terms':'On this page'
  }[model.plan];
  const intro=(upTo?'Up to ':'')+duration+(duration===1?' month':' months')+' at '+eur(first)+(duration>1?'/mo':'');
  return [eur(first)+' → '+eur(renewal)+'/mo',
    intro+'. '+(low===high?eur(low):eur(low)+'–'+eur(high))+' for 12 payments.',
    qualifier+(upTo?' · discount may vary':'')];
}

export function priceBreakdown(model){
  if(model?.state!=='alert')return '';
  const eur=n=>money(n,'en');
  const {first,renewal,duration,upTo}=model;
  const regular=12-duration;
  const total=duration*first+regular*renewal;
  const line=duration+' × '+eur(first)+(regular?' + '+regular+' × '+eur(renewal):'')+' = '+eur(total)+'.';
  if(upTo)return 'Full promotion, '+line+' Without a discount, 12 × '+eur(renewal)+' = '+eur(12*renewal)+'.';
  if(!regular)return line+' Renewal begins after these payments.';
  return line+' That’s '+eur(total-12*first)+' more than 12 months at '+eur(first)+'.';
}

export function priceNudge(doc,icon){
  let host=null,last='',timer=0,suspended=false;
  // Hide old numbers while the merchant is updating the card. Only an
  // identical, newly verified quote can resume the same view and deadline.
  function suspend(){
    if(!host||suspended)return;
    host.remove();
    suspended=true;
  }
  function hide(){
    clearTimeout(timer);
    host?.remove();
    host=null;
    suspended=false;
  }
  function show(model){
    const labels=nudgeCopy(model);
    if(!labels){
      hide();
      if(model?.state==='quiet')last='';
      return;
    }
    const identity=labels.join('|');
    if(identity===last){
      if(suspended&&host&&doc.body&&doc.visibilityState==='visible'){
        doc.body.append(host);
        suspended=false;
      }
      return;
    }
    hide();
    if(!doc.body||doc.visibilityState!=='visible')return;
    host=doc.createElement('div');
    host.style.cssText='all:initial;position:fixed;inset:auto 12px 16px auto;width:min(352px,calc(100vw - 24px));display:block;z-index:2147483645;pointer-events:none;color-scheme:light;direction:ltr';
    const root=host.attachShadow({mode:'closed'});
    const child=(into,tag,style,text='')=>{
      const item=doc.createElement(tag);
      item.style.cssText=style;
      item.textContent=text;
      into.append(item);
      return item;
    };
    const aside=child(root,'aside','pointer-events:auto;box-sizing:border-box;display:grid;grid-template-columns:58px 1fr 30px;gap:8px;align-items:center;padding:11px 9px;border-radius:20px;background:#fff7de;color:#143f3c;border:2px solid #18514b;box-shadow:0 6px 26px #0e312f42;font:600 14px/1.35 system-ui,sans-serif;overflow-wrap:anywhere;letter-spacing:normal;max-height:calc(100vh - 40px);overflow:auto');
    aside.lang='en';
    const picture=child(aside,'img','width:58px;height:76px;object-fit:contain');
    picture.alt='';
    picture.src=icon;
    picture.addEventListener('error',()=>{picture.hidden=true;aside.style.gridTemplateColumns='1fr 30px';});
    const message=child(aside,'div','min-width:0');
    message.setAttribute('role','status');
    message.setAttribute('aria-atomic','true');
    child(message,'div','font-size:11px;letter-spacing:1px;text-transform:uppercase;font-weight:840','Trasto  ·  Fine print');
    const headline=child(message,'b','display:block;color:#a52c1e;font-size:20px;letter-spacing:-.4px;margin:2px 0');
    const body=child(message,'div','font-variant-numeric:tabular-nums');
    const via=child(message,'div','font-size:12px;color:#425c53;margin-top:4px');
    if(model.state==='alert'){
      const math=child(message,'details','margin-top:5px;font-weight:600;font-size:13px');
      child(math,'summary','font-weight:770;cursor:pointer;text-decoration:underline;text-underline-offset:2px','Show the math');
      child(math,'div','padding-top:6px;line-height:1.5',priceBreakdown(model));
      math.addEventListener('toggle',()=>{
        clearTimeout(timer);
        if(!math.open)timer=setTimeout(hide,20000);
      });
    }
    const close=child(aside,'button','appearance:none;align-self:start;pointer-events:auto;font:700 21px/1 system-ui;cursor:pointer;background:#e8ebd4;color:#123e3d;border:0;border-radius:50%;width:30px;height:30px;padding:0','×');
    close.type='button';
    close.setAttribute('aria-label','Dismiss Trasto’s price check');
    close.addEventListener('click',hide);
    doc.body.append(host);
    headline.textContent=labels[0];
    body.textContent=labels[1];
    via.textContent=labels[2];
    last=identity;
    timer=setTimeout(hide,20000);
    return host.isConnected!==false;
  }
  return {show,hide,suspend,replay(model){last='';show(model);}};
}
