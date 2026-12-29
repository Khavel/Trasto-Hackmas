// No URL, title, query, referrer or browser content crosses the native boundary.
// A small fixed vocabulary preserves the market and public listing path.
const pilotGrant={origins:['https://orbtile.com/*']};
const broadGrant={permissions:['tabs']};
const pilotRoute='https://orbtile.com/pricing';
function pricingIntent(address){
  if(address===pilotRoute)return {domain:'orbtile.com',intent:'pricing'};
  if(typeof address!=='string'||address.length>160)return null;
  const m=/^https:\/\/([a-z0-9.-]{3,100})\/((?:(?:en|es)(?:-(?:us|gb|es|mx))?\/)?(?:pricing|plans|premium|precios|tarifas|offers|subscriptions|suscripciones|ofertas)\/?)$/.exec(address);
  if(!m||m[0]!==address)return null;
  const bare=m[1].replace(/^www\./,'');
  if(!/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.(?:[a-z]{2,24}|co\.uk|com\.au|com\.es)$/.test(bare)||
     bare.includes('xn--')||/\.(local|localhost|test|invalid|example|internal|onion|home|lan|corp|arpa|alt|private|intranet|linklocal|localdomain)$/.test(bare)||
     /^(app|admin|accounts?|mail|checkout|pay|secure|billing|dashboard|private|portal|auth|login|bank|banking)\./.test(bare))return null;
  return {domain:m[1],intent:'pricing',route:m[2]};
}
function sameOffer(a,b){
  if(a?.domain==='orbtile.com'&&!a.route&&b==='pilot')return true;
  return !!a&&!!b&&a.domain===b.domain&&a.route===b.route&&a.intent===b.intent;
}
