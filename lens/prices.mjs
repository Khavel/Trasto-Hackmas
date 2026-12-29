// Intentionally small grammar. No NLP, fuzzy matching, URLs, network or page reads.
// Values are EUR cents per monthly instalment. Keep bundles and annual plans out.
const digits = '(?:0|[1-9][0-9]{0,5})';
const esMoney = '('+digits+'(?:,[0-9]{2})?) ?€';
const enMoney = '€ ?('+digits+'(?:\\.[0-9]{2})?)';
const monthCount = '([1-9]|1[0-2])';
const esUnit = '(?: ?/ ?mes| al mes| mensuales)';
const enUnit = '(?: ?/ ?(?:month|mo)| per month| a month| monthly)';
const esRate = new RegExp('^'+esMoney+esUnit+'$','iu');
const enRate = new RegExp('^'+enMoney+enUnit+'$','iu');
const esIntro = new RegExp('^'+esMoney+'(?:'+esUnit+')? (?:el |durante el |por el )?primer mes$','iu');
const enIntro = new RegExp('^'+enMoney+'(?:'+enUnit+')? (?:for )?(?:the |your )?first month$','iu');
const esHeadline = new RegExp('^(?:el |tu )?primer mes:? '+esMoney+'$','iu');
const enHeadline = new RegExp('^(?:the |your )?first month:? '+enMoney+'$','iu');
const esLong = new RegExp('^'+esMoney+'('+esUnit+')? (?:por|durante) (hasta )?(?:los )?'+monthCount+' (?:primeros )?(mes|meses)$','iu');
const enLong = new RegExp('^'+enMoney+'('+enUnit+')? for (up to )?(?:the )?(?:first )?'+monthCount+' (month|months)$','iu');
const freeEs = new RegExp('^(hasta )?'+monthCount+' (mes|meses) (?:gratis|por 0(?:,00)? ?€)$','iu');
const freeEn = new RegExp('^(up to )?'+monthCount+' (?:free (month|months)|(month|months) (?:free|for € ?0(?:\\.00)?))$','iu');
const esRest = new RegExp('^(.{1,110}?)(?: *[,.;·] *| )(?:(?:después|luego|a continuación|desde el segundo mes|a partir del segundo mes|se renueva por|renovación por),? )'+esMoney+esUnit+'\\.?$','iu');
const enRest = new RegExp('^(.{1,110}?)(?: *[,.;·] *| )(?:then|after that|starting in month 2|renews at|renews for|then renews at),? '+enMoney+enUnit+'\\.?$','iu');
const esSplit = /(?:desde el|a partir del) segundo mes/iu;
const enSplit = /starting in month 2/iu;

export function compact(value, limit = 260) {
  // Keep the entire statement. Never make an offer match by silently clipping it.
  if (typeof value !== 'string' || value.length > limit ||
      /[\u0000-\u0008\u000b\u000c\u000e-\u001f\u007f-\u009f\u200b-\u200f\u202a-\u202e\u2060-\u206f\ufeff]/u.test(value))
    return '';
  return value.replace(/[ \n\r\t\u00a0\u202f]+/gu,' ').trim();
}

function cents(value) {
  const [whole, fraction='0']=value.split(/[,.]/u);
  return Number(whole)*100+Number(fraction);
}

export function asCents(input) {
  if(typeof input!=='string' || input.length>9 || !/^(?:0|[1-9][0-9]{0,5})(?:[,.][0-9]{1,2})?$/u.test(input))
    return null;
  const [euros,cent='']=input.split(/[,.]/u);
  return Number(euros)*100+Number(cent.padEnd(2,'0'));
}

export function money(value, lang) {
  if (!Number.isSafeInteger(value)||Math.abs(value)>2400000000||!['es','en'].includes(lang)) throw Error('amount');
  const abs=Math.abs(value);
  let result=String(Math.floor(abs/100));
  if(abs%100)result+=(lang==='es'?',':'.')+String(abs%100).padStart(2,'0');
  return (value<0?'−':'')+(lang==='es'?result+'\u00a0€':'€'+result);
}

export const uncertain = reason=>({state:'unknown',reason});
function grammatical(n,word) {
  return n===1?/^(mes|month)$/iu.test(word):/^(meses|months)$/iu.test(word);
}

// A monthly label by itself never proves the length of a promotion. Only
// use it to cross-check the amount in a complete, explicitly linked clause.
export function advertisedRate(input){
  const text=compact(input,80);
  const match=esRate.exec(text)||enRate.exec(text);
  return match?cents(match[1]):null;
}

export function introOnly(input, lang) {
  const text=compact(input,128).replace(/\.$/u,'');
  if (!text || !['es','en'].includes(lang))return null;
  const es=lang==='es';
  const single=(es?esIntro:enIntro).exec(text)||(es?esHeadline:enHeadline).exec(text);
  if(single)return {first:cents(single[1]),duration:1,upTo:false};
  const trial=(es?freeEs:freeEn).exec(text);
  if(trial&&grammatical(+trial[2],trial[3]||trial[4]))
    return {first:0,duration:+trial[2],upTo:!!trial[1]};
  const multi=(es?esLong:enLong).exec(text);
  if(!multi||!grammatical(+multi[4],multi[5]))return null;
  const duration=+multi[4],first=cents(multi[1]);
  // "€9 for 3 months" is ambiguous. A positive amount needs a monthly unit.
  if(first>0&&duration>1&&!multi[2])return null;
  return {first,duration,upTo:!!multi[3]};
}

export function estimate({first,renewal,duration,upTo=false}={},months=12) {
  if(![first,renewal].every(n=>Number.isSafeInteger(n)&&n>=0&&n<=99999999) ||
    !Number.isInteger(duration)||duration<1||duration>12||
    !Number.isInteger(months)||months<1||months>24||typeof upTo!=='boolean')return uncertain('invalid');
  const n=Math.min(months,duration);
  const extended=first*n+renewal*(months-n);
  const standard=months*renewal;
  const low=upTo?Math.min(extended,standard):extended;
  const high=upTo?Math.max(extended,standard):extended;
  return {state:renewal>first?'alert':'quiet',first,renewal,duration,upTo,months,
    low,high,extended,delta:renewal-first};
}

export function readClause(terms, advertised='',months=12) {
  const text=compact(terms);
  if(!text)return uncertain('missing');
  const es=esRest.exec(text);
  const match=es||enRest.exec(text);
  if(!match)return uncertain('format');
  const lang=es?'es':'en';
  const base=introOnly(match[1],lang);
  if(!base || ((es?esSplit:enSplit).test(text)&&(base.duration!==1||base.upTo)))
    return uncertain('period');
  if(advertised!==''){
    const ad=introOnly(advertised,lang);
    if(!ad||ad.first!==base.first||ad.duration!==base.duration||ad.upTo!==base.upTo)
      return uncertain('conflict');
  }
  return estimate({...base,renewal:cents(match[2])},months);
}
