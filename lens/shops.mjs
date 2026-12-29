import { asCents, compact, estimate, readClause, uncertain } from './prices.mjs';

import { siteFor,sites } from './routes.mjs';
import { madridDay } from './calendar.mjs';

function dateOnCard(value) {
  const months=['enero','febrero','marzo','abril','mayo','junio','julio','agosto','septiembre','octubre','noviembre','diciembre'];
  const date=/^([1-9]|[12][0-9]|3[01]) de ([a-z]+) de (20[0-9]{2})$/u.exec(value);
  if(!date)return null;
  const month=months.indexOf(date[2]);
  if(month<0)return null;
  const time=new Date(Date.UTC(+date[3],month,+date[1]));
  return time.getUTCMonth()===month?time.toISOString().slice(0,10):null;
}

// The public headline and the small print are part of the same page. This only
// corroborates their arithmetic. It does not establish a person's eligibility.
export function musicPlan(lines,day) {
  if(!Array.isArray(lines)||lines.length<2||lines.length>6)return uncertain('changed');
  const text=lines.map(line=>compact(line,290));
  if(text.some(t=>!t))return uncertain('changed');
  const fine=text.filter(s=>/^Solo con Premium /u.test(s));
  if(fine.length!==1)return uncertain('conflict');
  const match=/^Solo con Premium (Individual|Duo)\. (.{1,118}\.) ([^.]{1,75}\.) Consulta las condiciones\.(?: La oferta termina el (.{1,32})\.)?$/u.exec(fine[0]);
  if(!match)return uncertain('changed');
  const [,plan,statement,condition,expires]=match;
  const ends=expires?dateOnCard(expires):null;
  if(expires&&(!ends||typeof day!=='string'||!/^\d{4}-\d\d-\d\d$/u.test(day)||ends<=day))return uncertain('expired');
  const clauses=readClause(statement);
  if(clauses.state==='unknown')return clauses;
  if((plan==='Duo'&&condition!=='Para parejas que convivan.')||
     (plan==='Individual'&&condition!=='Oferta disponible solo si no has probado Premium.'))
    return uncertain('eligibility');
  // Never infer that "sin coste adicional" means an introductory price of zero.
  // Read only what the eligible card explicitly says. The page can vary by visitor.
  const rest=text.filter(s=>s!==fine[0]);
  let title=false,price=false,upTo=clauses.upTo;
  for (const line of rest) {
    const offer=/^Prueba (hasta )?([1-9]|1[0-2]) mes(es)? de Premium (Individual|Duo) (sin coste adicional|por (?:0|[1-9]\d{0,5})(?:,\d{2})? ?€)(?:\. (?:Luego|Después), ((?:0|[1-9]\d{0,5})(?:,\d{2})?) ?€\/mes(?:\. Cancela cuando quieras)?)?\.?$/u.exec(line);
    if(offer){
      if(title||+offer[2]!==clauses.duration||(+offer[2]===1)===!!offer[3]||offer[4]!==plan)
        return uncertain('conflict');
      if(offer[5]==='sin coste adicional'){
        if(plan!=='Duo')return uncertain('changed');
        upTo=true;
      }else if(asCents(offer[5].slice(4).replace(/ ?€$/u,''))!==clauses.first)return uncertain('conflict');
      upTo=upTo||!!offer[1];
      if(offer[6]){
        if(asCents(offer[6])!==clauses.renewal)return uncertain('conflict');
        price=true;
      }
      title=true;
      continue;
    }
    const subsequent=/^(?:Después|Luego), ((?:0|[1-9]\d{0,5})(?:,\d{2})?) ?€\/mes\.?$/u.exec(line);
    if(!subsequent||asCents(subsequent[1])!==clauses.renewal)return uncertain('conflict');
    price=true;
  }
  if(!title||!price)return uncertain('missing');
  return {...estimate({...clauses,upTo}),plan:plan==='Duo'?'duo':'solo',ends};
}

export function awayPlan({name,amount,unit,note}) {
  if(compact(name)!=='Orbtile Away'||!/^\/ ?month$/u.test(compact(unit)))
    return uncertain('changed');
  const price=/^€((?:0|[1-9]\d{0,5})(?:\.\d{2})?)$/u.exec(compact(amount));
  const terms=/^With an Orbtile licence: 50% off, forever\. Without a licence: (.{1,110})$/u.exec(compact(note));
  if(!price||!terms)return uncertain('eligibility');
  const result=readClause(terms[1],'€'+price[1]+' for the first month');
  return result.state==='unknown'?result:{...result,plan:'away',ends:null};
}

const privateScope='form,input,select,textarea,iframe,canvas,script,[contenteditable],[role="textbox"],[role="dialog"],[inert],[hidden],[aria-hidden="true"]';
const sensitive=privateScope+',button';
export function safe(node,buttonLabel=false) {
  return !node.closest(buttonLabel===true?privateScope:sensitive) && !node.isContentEditable && node.checkVisibility({
    opacityProperty:true,visibilityProperty:true,contentVisibilityAuto:true
  });
}
// innerText can contain transparent digits and omit generated fees.
// CSS may paint a strike from a wrapper outside the price element.
export function struckAbove(node){
  let depth=0;
  for(let n=node;n;n=n.parentElement){
    if(++depth>48)return true;
    const css=n.ownerDocument?.defaultView?.getComputedStyle(n);
    if(css?.textDecorationLine?.includes('line-through'))return true;
  }
  return false;
}
export function uncertainStyle(node){
  const view=node.ownerDocument?.defaultView;
  if(!view)return false;
  const css=view.getComputedStyle(node);
  if(css.textDecorationLine?.includes('line-through')||css.display==='contents'||
      css.opacity==='0'||css.visibility==='hidden'||css.fontSize==='0px'||css.color==='rgba(0, 0, 0, 0)')return true;
  for(const name of ['::before','::after']){
    const label=view.getComputedStyle(node,name)?.content;
    if(label&&!['none','normal','""',"''"].includes(label))return true;
  }
  return false;
}
export function fragment(node){
  if(!node||!safe(node)||node.querySelector(sensitive+',s,del,strike')||node.childElementCount>7)return '';
  if(struckAbove(node)||uncertainStyle(node))return '';
  const nested=node.querySelectorAll?.('*')??[];
  if(nested.length>18)return '';
  for(const child of nested)if(!safe(child)||uncertainStyle(child))return '';
  return compact(node.innerText,290);
}

export function inspectSite(address,doc,at) {
  const key=siteFor(address);
  if(!key||doc.visibilityState!=='visible'||doc.prerendering)return uncertain('outside');
  const container=doc.querySelectorAll(sites[key].scope);
  if(container.length!==1||!safe(container[0]))return uncertain('missing');
  const parent=container[0];
  if(key==='music'){
    const paragraphs=parent.querySelectorAll('p');
    if(paragraphs.length>6)return uncertain('changed');
    return musicPlan(Array.from(paragraphs,fragment),madridDay(at));
  }
  const one=selector=>{
    const nodes=parent.querySelectorAll(selector);
    return nodes.length===1?fragment(nodes[0]):'';
  };
  return awayPlan({name:one('span.kicker'),amount:one('div.amount > b'),
    unit:one('div.amount > span'),note:one('p.away-price-note')});
}
