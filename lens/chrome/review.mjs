// Optional visual QA. Real content readers and panel markup, three local targets,
// no actual extensions or Chrome services. Excluded from the web output.
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { labAssets } from '../build.mjs';

const read=file=>readFileSync(new URL(file,import.meta.url),'utf8').replace(/\r\n/g,'\n').trimEnd();
const markup=read('panel.html').split('<body>')[1].split('<script')[0];
const css=read('panel.css');
const fixtures=[
  {id:'off',content:'',key:'disabled'},
  {id:'card',key:'away',content:'<main><article class="away-card"><span class="kicker">Orbtile Away</span><div class="amount"><b>€7.99</b><span>/ month</span><s>€11.99</s></div><p class="away-price-note">With an Orbtile licence: 50% off, forever.<br>Without a licence: €7.99 for your first month, then €11.99/month.</p></article></main>'},
  {id:'two',key:'music',content:'<section data-testid="intro-section"><p>Prueba hasta 2 meses de Premium Duo sin coste adicional</p><p>Después, 14,99 €/mes</p><div><p>Solo con Premium Duo. 8,99 € al mes durante 2 meses. Luego, 14,99 € al mes. Para parejas que convivan. <a>Consulta las condiciones.</a><br>La oferta termina el 30 de enero de 2027.</p></div></section>'}
];
const logic=['../prices.mjs','../routes.mjs','../calendar.mjs','../shops.mjs','settings.mjs','panel.mjs']
  .map(f=>read(f).replace(/^import .*?;\n/gm,'').replace(/^export /gm,'')).join('\n');
function frame(item){
  const init=[
    '"use strict";',logic,
    'const key='+JSON.stringify(item.key)+';',
    'const sample=inspectSite(sites[key]?.address,document,new Date("2026-12-27T18:05:00Z"));',
    'panel(document,{runtime:{sendMessage:async msg=>msg.type==="sync"?{music:key==="music",away:key==="away"}:sample}}).then(()=>{',
    'for(const key of siteKeys)document.getElementById(key).disabled=true;',
    'document.querySelector("a.try").removeAttribute("href");',
    '});'
  ].join('\n');
  const hash=text=>createHash('sha256').update(text).digest('base64');
  const content='<!doctype html><html lang="en"><meta charset="utf-8">'+
    '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'sha256-'+hash(init)+
    '\'; style-src \'sha256-'+hash(css)+'\'; img-src \'self\'; font-src \'self\'; connect-src \'none\'; form-action \'none\'">'+
    '<base href="/"><style>'+css+'</style><body>'+markup+'<hr>'+item.content+'<script>'+init+'</script></body></html>';
  return '<iframe title="'+item.id+'" srcdoc="'+content.replaceAll('&','&amp;').replaceAll('"','&quot;')+'"></iframe>';
}
const root=new URL('../../artifacts/showcase/',import.meta.url);
mkdirSync(root,{recursive:true});
labAssets(fileURLToPath(new URL('web/',root)));
writeFileSync(new URL('lens-review.html',root),'<!doctype html><html lang="en"><meta charset="utf-8"><title>Trasto · Panel review</title>'+
  '<style>body{margin:0 auto;width:1180px;background:#d6e7db;color:#092b30;font:16px/1.1 system-ui}iframe{width:384px;height:860px;border:0;margin:4px}</style>'+
  '<p>Fictional prices for visual review. Site permissions are simulated and disabled.</p>'+
  fixtures.map(frame).join('')+'</html>');
