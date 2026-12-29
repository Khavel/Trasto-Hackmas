// Read one unambiguous EUR offer inside a visible price card. No page-wide
// text, fields, profile names or link destinations leave this reader.
import { advertisedRate, compact, introOnly, readClause, uncertain } from './prices.mjs';
import { publicPage, publicClause, renewalLabel, cardSelector } from './public.mjs';
import { annotate } from './match.mjs';
import { safe, fragment, struckAbove, uncertainStyle } from './shops.mjs';

export const priceParts='p,small,li,h2,h3,strong,.price,.pricing,.amount,.terms,.period,.billing,.duration,.renewal,[data-price],[itemprop="price"]';
const forbiddenCard='form,input,textarea,select,iframe,canvas,script,[role="combobox"],[contenteditable],[role="dialog"],[role="textbox"],s,del,strike';
const caution=/(?:€|[$£¥]|(?:^|\s)(?:EUR|USD|GBP|free|gratis|payments?|months?|monthly|mo|mes(?:es)?|mensuales|renews?|then|después|luego|year(?:ly)?|annual(?:ly)?|anual(?:es)?|año|semanal|weekly|billed|VAT|IVA|fees?|tax(?:es)?|per user|por usuario|minimum|mínimo|commitment|permanencia|except|expires?|termina|valid until|conditions apply|subject to|siempre que|eligible|excl\.?|for new|solo para|taxes excluded|excludes|extra|additional|plus|limited to|sin impuestos|impuestos|gastos|tarifas|charges?|one[ -]time|activation|surcharge|deposit|setup|cuota|recargo|alta|matrícula|depósito|cargos?|instalación|cancelación|excepto|sujeto a|finaliza)(?:\s|[.,:]|$))/iu;
function signature(text){
  for(const locale of ['en','es']){
    const intro=introOnly(text,locale);
    if(intro)return {...intro,locale};
  }
  const first=advertisedRate(text);
  return first===null?null:{first,duration:null,upTo:null};
}

export function sniffOffer(lines,links,address){
  if(publicPage(address)?.key!=='custom')return uncertain('outside');
  if(!Array.isArray(lines)||lines.length>16||!Array.isArray(links)||links.length>6)return uncertain('changed');
  const relevant=[];
  for(const line of lines){
    const text=compact(line,290);
    if(!text)return uncertain('changed');
    if(caution.test(text)&&!renewalLabel(text))relevant.push(text);
  }
  if(relevant.length===0)return uncertain('missing');
  if(relevant.length>5)return uncertain('multiple');
  const sentence=relevant.join(' ');
  const whole=readClause(sentence);
  if(whole.state!=='unknown')return annotate(whole,'page');
  // A headline might be split over several lines and repeated in full
  // underneath. Check both versions before treating it as one offer.
  for(let i=1;i<relevant.length;i++){
    const ad=relevant.slice(0,i).join(' ');
    const terms=relevant.slice(i).join(' ');
    const parsed=readClause(terms);
    if(parsed.state==='unknown')continue;
    const headline=signature(ad);
    if(!headline||parsed.first!==headline.first||
      (headline.duration!==null&&(parsed.duration!==headline.duration||parsed.upTo!==headline.upTo)))
      return uncertain('conflict');
    return annotate(parsed,'page');
  }
  const promo=signature(sentence);
  if(!promo)return uncertain(relevant.length>1?'conflict':'format');
  const renewal=links.filter(link=>link&&renewalLabel(link.label));
  if(renewal.length!==1)return uncertain(renewal.length?'conflict':'unverified');
  const target=publicClause(address,renewal[0].label,renewal[0].raw);
  if(!target)return uncertain('unverified');
  // No raw page text in the request plan.
  return {state:'lookup',target,...promo};
}

export function seeOffer(address,doc){
  const page=publicPage(address);
  if(!page||page.key!=='custom'||doc.visibilityState!=='visible'||doc.prerendering)return uncertain('outside');
  const found=doc.querySelectorAll(cardSelector);
  if(found.length>8)return uncertain('multiple');
  const visible=Array.from(found).filter(safe);
  if(visible.length!==1)return uncertain(visible.length?'multiple':'missing');
  return readCard(visible[0],address);
}

// An unstructured charge outside the selected price paragraphs is a veto,
// never an extra source of pricing. Walk only the bounded visible card.
// Never read control values. A public button label can veto a misleading total.
function cleanStructure(card,blocks){
  if(struckAbove(card))return false;
  const stack=[card];
  let budget=96;
  while(stack.length){
    const current=stack.pop();
    if(--budget<0)return false;
    if(current.matches?.('svg,img,style,noscript,template'))continue;
    if(current.matches?.('button,[role="button"]')){
      if(!safe(current,true))continue;
      if(current.form||current.childElementCount>7||uncertainStyle(current))return false;
      const caption=current.innerText;
      const label=compact(caption,130);
      if(caution.test(label)||(!label&&caption))return false;
      continue;
    }
    if(current!==card&&!safe(current)){
      // display:contents discards the box but still renders its children.
      if(current.ownerDocument?.defaultView?.getComputedStyle(current)?.display==='contents')return false;
      continue;
    }
    if(uncertainStyle(current))return false;
    if(current.matches?.('a[href]')||blocks.includes(current))continue;
    const children=current.childNodes??[];
    if(children.length>32)return false;
    for(const node of children){
      if(node.nodeType===1)stack.push(node);
      if(node.nodeType!==3)continue;
      if(node.length>290||caution.test(node.nodeValue))return false;
    }
  }
  return true;
}

export function readCard(card,address,sampleLinks=null){
  if(card.querySelector(forbiddenCard))return uncertain('changed');
  // Prefer the surrounding paragraph over a bold or small fragment nested
  // inside it. A heading on the card can identify the plan but is never kept.
  const parts=card.querySelectorAll(priceParts);
  if(parts.length>32)return uncertain('changed');
  const candidates=Array.from(parts);
  const blocks=candidates.filter(n=>!candidates.some(p=>p!==n&&p.contains(n)));
  if(!cleanStructure(card,blocks))return uncertain('changed');
  const visible=blocks.filter(safe);
  const lines=visible.map(fragment);
  if(sampleLinks!==null)return sniffOffer(lines,sampleLinks,address);
  const links=[];
  const anchors=card.querySelectorAll('a[href]');
  if(anchors.length>6)return uncertain('changed');
  for(const node of anchors){
    if(!safe(node))continue;
    const label=fragment(node);
    if(renewalLabel(label)){
      // A <base> must not silently point the label somewhere else.
      const raw=node.getAttribute('href');
      const target=publicClause(address,label,raw);
      if(!target||node.href!==target||node.hasAttribute('download'))return uncertain('unverified');
      // A verified terminal link can share a paragraph with the headline.
      // Keep every other word. An annual fee or qualifier still vetoes it.
      const owner=visible.findIndex(parent=>parent.contains(node));
      if(owner>=0&&lines[owner].endsWith(' '+label))
        lines[owner]=lines[owner].slice(0,-label.length).trimEnd();
      links.push({label,raw});
    }else if(caution.test(label))return uncertain('conflict');
  }
  return sniffOffer(lines,links,address);
}
