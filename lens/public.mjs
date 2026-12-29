// Public marketing pages only. Hard-coded adapters take precedence over a
// generic reader, including redirects to another path on their own host.
import { sites, siteFor } from './routes.mjs';

const listingPath=/^\/(?:(?:en|es)(?:-[a-zA-Z]{2})?\/)?(?:pricing|plans|premium|precios|tarifas|offers|subscriptions|suscripciones|ofertas)\/?$/u;
const excludedLabel=/^(?:localhost|local|intranet|internal|corp|home|lan|my|portal|admin|accounts?|checkout|login|billing|mail|bank|banking|secure|private|pay|auth|dashboard|app|xn--.*)$/iu;
const knownHosts=Object.values(sites).map(v=>new URL(v.address).hostname);
export function publicPage(address){
  if(typeof address!=='string'||address.length>240)return null;
  let u;
  try{u=new URL(address);}catch{return null;}
  if(u.href!==address||u.protocol!=='https:'||u.port||u.username||u.password||
    address!==u.origin+u.pathname||!listingPath.test(u.pathname))return null;
  const labels=u.hostname.split('.');
  if(labels.length<2||labels.length>7||!/^[a-z]{2,24}$/u.test(labels.at(-1))||
     labels.some(t=>excludedLabel.test(t)||!/^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$/u.test(t)))return null;
  const key=siteFor(address);
  if(!key&&knownHosts.includes(u.hostname))return null;
  return {address,key:key??'custom',origin:u.origin,caption:u.hostname+u.pathname};
}

// An exact label plus a short root-relative or absolute path on this same
// approved origin. Never resolve a merchant-supplied URL against a <base> tag.
const publicLabel=/^(?:(?:monthly )?renewal (?:terms|price|conditions)|(?:see |view )?(?:subscription )?renewal terms|condiciones de renovación|precio de renovación|ver condiciones de renovación)$/iu;
export const renewalLabel=label=>typeof label==='string'&&publicLabel.test(label);
export const publicTermsPaths=Object.freeze([
  '/renewal-terms','/renewal-terms/','/renewal-terms.txt','/renewal-terms.html',
  '/terms/renewal','/terms/renewal/','/subscription-terms','/subscription-terms/',
  '/condiciones-de-renovacion','/condiciones-de-renovacion/','/condiciones/renovacion',
  '/terms','/terms/','/condiciones','/condiciones/'
]);
export function publicClause(address,label,raw){
  const page=publicPage(address);
  if(!page||page.key!=='custom'||!renewalLabel(label)||typeof raw!=='string')return null;
  const path=publicTermsPaths.find(item=>raw===item||raw===page.origin+item);
  return path?page.origin+path:null;
}

export const cardSelector=[
  '[itemtype="https://schema.org/Offer"]','[data-pricing-card]','[data-price-card]',
  '.pricing-card','.price-card','.plan-card','article.plan','section.pricing','article.pricing'
].join(',');
