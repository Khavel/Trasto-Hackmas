import { compact, readClause, uncertain } from './prices.mjs';

export const annotate=(result,source)=>result.state==='unknown'?result:{...result,plan:'monthly',ends:null,source};

// Only a short, standalone, static public price clause is evidence. Never
// parse fetched markup as a DOM, run scripts or load nested subresources.
export function clauseText(body,mime){
  if(typeof body!=='string'||body.length>16384||!['text/plain','text/html'].includes(mime))return '';
  let text=body.trim();
  if(mime==='text/html'){
    const wrapper=/^(?:<!doctype html>\s*)?(?:<html(?: lang="(?:en|es)")?>\s*)?(?:<head>\s*(?:<meta charset="utf-8"\s*\/?>\s*)?<title>(?:renewal terms|condiciones de renovación)<\/title>\s*<\/head>\s*)?(?:<body>\s*)?(?:<main>\s*)?(?:<h1>(?:renewal terms|condiciones de renovación)<\/h1>\s*)?<p>([^<>]{1,320})<\/p>\s*(?:<\/main>\s*)?(?:<\/body>\s*)?(?:<\/html>)?$/iu.exec(text);
    if(!wrapper)return '';
    text=wrapper[1].replace(/&(?:euro|#8364|#x20ac);/giu,'€').replace(/&(?:nbsp|#160);/giu,' ');
  }
  if(mime==='text/plain')text=text.replace(/^(?:renewal terms|condiciones de renovación)[: ]*\r?\n+/iu,'');
  return compact(text);
}

export function matchClause(plan,body,mime){
  if(plan?.state!=='lookup')return uncertain('unverified');
  const line=clauseText(body,mime);
  if(!line)return uncertain('unverified');
  const parsed=readClause(line);
  if(parsed.state==='unknown')return uncertain('unverified');
  if(parsed.first!==plan.first||
    (plan.duration!==null&&(parsed.duration!==plan.duration||parsed.upTo!==plan.upTo)))
    return uncertain('conflict');
  return annotate(parsed,'link');
}
