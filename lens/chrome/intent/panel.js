const el=id=>document.getElementById(id);
const grant=pilotGrant;
const findings={
  cancel:'A cancellation fee is mentioned. Check when it applies.',
  commit:'I found a one-year commitment. Monthly payments can still mean a full year.',
  extra:'There may be an extra fee or tax. Check what’s included.',
  checkout:'The vendor says the renewal amount appears at checkout.',
  seat:'This page mentions per-person pricing. Check how many users are included.',
  annual:'An annual billing option appears here. A monthly equivalent may be charged upfront.',
  multiple:'I found several rates. Check which plan and discount apply to you.',
  restricted:'This public promotion has conditions. Check the linked sources before subscribing.',
  ambiguous:'I couldn’t match a single renewal schedule to this offer.',
  flat:'No increase in this clause. Other charges may apply.',
  advertised:'Advertised rate only. I couldn’t confirm the renewal in the terms.',
  verified:'The public terms support this rate. Check eligibility.',
  unknown:'I couldn’t verify the billing terms.'
};
const money=cents=>'€'+(cents/100).toFixed(2);
const states={
  limit:'Eight public checks this hour. I’ll pause here.',review:'Public page checked. No desktop alert.',
  off:'Choose a research mode to start.',looking:'Reading the public pricing page and terms…',
  shown:'Desktop accepted the alert.',quiet:'Desktop suppressed the alert. It may be muted, busy or a repeat.',
  offline:'Start desktop Trasto and try again.',unverified:'The public sources could not be verified.',
  missing:'The native connector is missing.',origin:'Chrome could not authorize this extension ID.',
  disconnected:'The native connection closed early.',cancelled:'The tab changed before delivery.',
  timeout:'The check timed out.',flat:'No renewal increase.',rejected:'Check the connector version.'
};
const labels={
  cached:'Reused a recent check',advisory:'Billing detail found',load:'Page load',activate:'Tab selected',focus:'Window focused',startup:'Chrome started',
  install:'Extension loaded',permission:'Site enabled',matched:'Matched',settling:'Loading',refocus:'Waiting for the same window',resumed:'Tab checked again',
  looking:'Checking',requested:'Connector called',verified:'Terms verified',brief:'Public trial matched',sent:'Sent to desktop',
  cooldown:'Recent check · skipping repeat',shown:'Desktop accepted',quiet:'Desktop quiet',
  minimized:'Window minimized or unfocused',changed:'Page changed or still loading',error:'Check interrupted',
  different:'The last focused window pointed elsewhere. Used the event tab.',
  partial:'Chrome sent incomplete tab details. Fetched the tab again.',
  badge:'Badge failed. Delivery continued.',storage:'Session storage unavailable.'
};
let revision=0;
async function refresh(){
  const token=++revision;
  const broad=await chrome.permissions.contains(broadGrant);
  const pilot=await chrome.permissions.contains(grant);
  const enabled=broad||pilot;
  const [tab]=await chrome.tabs.query({active:true,currentWindow:true});
  const site=pricingIntent(tab?.url);
  const {last:saved,automatic,logState}=await chrome.storage.session.get(['last','automatic','logState']);
  const last=site&&(!site.route||saved?.revision===7&&Date.now()>=saved.at&&Date.now()-saved.at<1200000)&&sameOffer(site,saved?.site)&&(broad||!site.route)?saved:null;
  if(token!==revision)return;
  const status=enabled?(last?.status==='off'?undefined:last?.status):'off';
  const offer=enabled&&['shown','quiet','offline','flat','review'].includes(status)&&last?.offer;
  const time=at=>new Date(at).toLocaleTimeString();
  el('trace').textContent=!enabled?'Research is off.':!automatic?'No matching visit in this session.':
    time(automatic.start)+' · '+labels[automatic.trigger]+' · '+
    automatic.steps.map(s=>labels[s]??states[s]??s).join(' → ');
  const logWarning={unavailable:'Local log unreachable.',disabled:'Local logging disabled.',
    rejected:'Update the local connector to enable logging.'};
  el('flags').textContent=[enabled&&automatic?automatic.flags.map(s=>labels[s]).join(' '):'',
    logWarning[logState]].filter(Boolean).join(' ');
  el('everywhere').checked=broad;
  el('everywhere').disabled=false;
  el('pilot').hidden=broad;
  el('enable').checked=pilot;
  el('plan').textContent=site?(site.route?site.domain:'Orbtile Away'):'Public pricing';
  el('enable').disabled=false;
  el('check').disabled=!enabled||!site||status==='looking'&&Date.now()-last.at<15000;
  el('proof').hidden=!offer;
  el('year').hidden=true;
  el('year').textContent='';
  el('certainty').hidden=!offer?.Public;
  el('renewalEvidence').hidden=el('renewalSource').hidden=!offer?.Public?.RenewalEvidence;
  el('renewalEvidence').textContent=offer?.Public?.RenewalEvidence??'';
  const source=offer?.Public;
  el('receipt').hidden=!source?.Evidence;
  el('evidence').textContent=source?.Evidence??'';
  el('where').textContent=source?.FromTerms?'Subscription terms':'Public pricing page';
  el('summary').textContent=offer?(offer.Renewal>offer.First?'The price goes up.':'No increase.'):
    enabled?'I’m on the lookout.':'Research is off.';
  el('pet').dataset.pose=offer?'warning':enabled?'inspect':'asleep';
  el('why').textContent=offer?'Public offer only. Your checkout price can differ.':
    broad?'Keep a public pricing or plans page in front.':'Visit the Orbtile pricing page with this tab in front.';
  el('links').hidden=!site;
  const termsPath=site?.route?offer?.Public?.Terms:'/terms#orbtile-away';
  el('legal').hidden=!termsPath;
  if(site){
    el('source').href='https://'+site.domain+'/'+(site.route||'pricing');
    if(termsPath)el('legal').href='https://'+site.domain+termsPath;
  }
  if(offer?.Public){
    const meta=offer.Public;
    const flags=meta.Flags??[];
    const priced=!flags.length&&['verified','trial'].includes(meta.Reason)&&meta.Months>0&&
      meta.Terms&&meta.Evidence&&meta.RenewalEvidence&&offer.First<offer.Renewal;
    el('certainty').textContent=flags.length?'Billing clue · check your plan':
      priced?(meta.Reason==='trial'?'Public trial · price from the offer':'Price matched across two sources'):
      'No confirmed price';
    el('summary').textContent=priced?'The price goes up.':meta.Reason==='flat'?'No increase here.':'I can’t pin down your price.';
    el('why').textContent=findings[meta.Reason]??findings.unknown;
    el('proof').hidden=!priced;
    el('pet').dataset.pose=priced?'warning':'inspect';
    el('price').textContent=priced?money(offer.First)+' → '+money(offer.Renewal)+'/mo':'';
    el('first').textContent=priced?'First '+meta.Months+' month'+(meta.Months===1?'':'s')+' at the introductory rate.':'';
    el('terms').textContent=priced?'Public offer only. Your plan and checkout price can differ.':'';
    if(priced&&meta.Reason==='trial'){
      el('summary').textContent=meta.Plan==='solo'?'Premium Individual':meta.Plan==='duo'?'Premium Duo':'A trial with a tail';
      el('first').textContent='First '+meta.Months+' month'+(meta.Months===1?'':'s')+' free. '+
        (meta.NewOnly?'For first-time users only.':'Check your eligibility.');
      el('terms').textContent='The terms describe automatic billing after a trial. Check the cancellation deadline.';
      el('why').textContent='One public offer. Your plan and checkout price may differ.';
    }
    if(flags.length){
      el('summary').textContent=({annual:'A year in one go?',seat:'Count the seats!',extra:'Psst… an extra charge?',commit:'A whole year?',cancel:'Leaving may cost you',checkout:'What happens next?'})[flags[0]];
      el('why').textContent=flags.map(f=>findings[f]).join(' ');
      el('pet').dataset.pose=flags.some(f=>['cancel','extra','commit'].includes(f))?'warning':'inspect';
    }else if(priced){
      el('year').hidden=false;
      el('year').textContent='About '+money(meta.Months*offer.First+(12-meta.Months)*offer.Renewal)+' in year one at these rates.';
    }
  }else if(offer){
    const {First,Renewal,Licensed,TrialEnds,NoRefund,PayNow}=offer;
    el('price').textContent=money(First)+' → '+money(Renewal)+'/mo';
    el('first').textContent='First paid month without a licence. '+money(First+11*Renewal)+
      ' for 12 payments. Eligible licence holders pay '+money(Licensed)+'/mo.';
    el('terms').textContent=[TrialEnds&&'The free trial ends automatically.',PayNow&&'Subscribe early and you pay immediately.',
      NoRefund&&'No refund once a paid month starts.'].filter(Boolean).join(' ');
  }
  el('status').textContent=last?.cached?'From my pocket · '+time(last.at)+' · Check again for a fresh price.':(enabled&&last&&status?(last.trigger==='manual'?'Manual':'Result')+' · '+time(last.at)+' · ':'')+
    (states[status]??'Waiting for a pricing visit.');
}
el('everywhere').onchange=async()=>{
  try{
    if(el('everywhere').checked)await chrome.permissions.request(broadGrant);
    else await chrome.permissions.remove(broadGrant);
    await refresh();
  }catch{el('status').textContent='Check tab access in Chrome.';}
};
el('enable').onchange=async()=>{
  try{
    if(el('enable').checked)await chrome.permissions.request(grant);
    else await chrome.permissions.remove(grant);
    await refresh();
  }catch{el('status').textContent='Check site access in Chrome.';}
};
el('check').onclick=async()=>{
  el('check').disabled=true;
  const state=await chrome.runtime.sendMessage({type:'check'}).catch(()=>'error');
  await refresh();
  if(state==='outside')el('status').textContent='Open a supported pricing page to check again.';
  if(state==='error')el('status').textContent='Could not start the check.';
};
chrome.storage.onChanged.addListener((changes,area)=>{if(area==='session'&&(changes.last||changes.automatic||changes.logState))void refresh();});
void refresh();
