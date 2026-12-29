import assert from 'node:assert/strict';
import { awayPlan, inspectSite, musicPlan } from './shops.mjs';
import { sites, siteFor } from './routes.mjs';
import { madridDay } from './calendar.mjs';

const day='2026-12-27';
const screen=[
  'Prueba hasta 3 meses de Premium Duo sin coste adicional',
  'Después, 16,99 €/mes',
  'Solo con Premium Duo. 11,99 € al mes durante 3 meses. Luego, 16,99 € al mes. Para parejas que convivan. Consulta las condiciones.\nLa oferta termina el 31 de diciembre de 2026.'
];
const solo=[
  'Prueba 4 meses de Premium Individual por 0 €. Luego, 8,30 €/mes. Cancela cuando quieras.',
  'Solo con Premium Individual. 0 € por 4 meses. Luego, 8,30 € al mes. Oferta disponible solo si no has probado Premium. Consulta las condiciones.'
];
const away={name:'Orbtile Away',amount:'€4.99',unit:'/ month',
  note:'With an\u00a0Orbtile licence: 50% off, forever.\nWithout a licence: €4.99 for your first month, then €9.99/month.'};

assert.equal(madridDay(new Date('2026-12-30T23:00:00Z')),'2026-12-31');
assert.equal(madridDay(new Date('2026-12-30T22:59:59Z')),'2026-12-30');
assert.equal(madridDay(new Date('2026-06-30T22:00:00Z')),'2026-07-01');
assert.equal(siteFor(sites.music.address),'music');
assert.equal(siteFor(sites.away.address),'away');
assert.deepEqual(musicPlan(screen,day),{state:'alert',first:1199,duration:3,renewal:1699,upTo:true,
  months:12,low:18888,high:20388,extended:18888,delta:500,plan:'duo',ends:'2026-12-31'});
const individual=musicPlan(solo,day);
assert.equal(individual.low,6640);
assert.equal(individual.high,6640);
assert.equal(individual.plan,'solo');
assert.equal(musicPlan(solo.map(s=>s.replace('Prueba 4','Prueba hasta 4')),day).high,9960);
for(const date of ['2026-12-31','2027-01-01',null,'','invalid'])
  assert.equal(musicPlan(screen,date).reason,'expired');
for(const [line,from,to] of [
  [0,'Duo','Individual'],[0,'hasta 3','hasta 1'],[0,'3 meses','3 mes'],
  [0,'sin coste adicional','por 0 €'],[0,'3 meses','4 meses'],[1,'16,99','18,99'],
  [2,'16,99','18,99'],[2,'convivan','se inscriban'],[2,'31 de diciembre','31 de noviembre'],
  [2,'31 de diciembre','29 de febrero'],[2,'diciembre','diciembree'],[2,'mes. Para','mes. Total 36 €. Para'],
  [2,'11,99 € al mes','11,99 €'],[2,'Premium Duo','Premium Estudiantes'],[2,'31','35'],
  [2,'condiciones.','condiciones. Permanencia de un año.'],[2,'durante 3','durante 1'],
]){
  const trial=screen.slice();
  trial[line]=trial[line].replace(from,to);
  assert.notDeepEqual(screen,trial);
  assert.equal(musicPlan(trial,day).state,'unknown',to);
}
for (const extra of [screen[0],screen[2],solo[1],'','19 €','texto',undefined])
  assert.equal(musicPlan([...screen,extra],day).state,'unknown');
for (const missing of [screen.slice(1),[screen[0],screen[2]],screen.slice(0,2)])
  assert.equal(musicPlan(missing,day).state,'unknown');
assert.deepEqual(awayPlan(away),{state:'alert',first:499,duration:1,renewal:999,upTo:false,
  months:12,low:11488,high:11488,extended:11488,delta:500,plan:'away',ends:null});
for (const change of [{name:''},{name:'Orbtile'},{unit:'per year'},{amount:'€9.99'},{amount:'$4.99'},
  {note:away.note.replace('forever.','for a year.')},
  {note:away.note.replace('Without','With')},{note:away.note+' Plus tax.'},{note:away.note.repeat(2)}])
  assert.equal(awayPlan({...away,...change}).state,'unknown');

// No document inspection outside the two exact addresses.
const blocked=new Proxy({},{get(){throw Error('access');}});
for(const address of [
  ...Object.values(sites).flatMap(({address:s})=>[s+'#',s+'?',s+'?x=1',s+'test',s+'#here',s+'/profile',
    s.replace('https','http'),s.replace('://','://foo@'),s.replace('://','://account.'),s.replace('.com','.com:8081')]),
  'https://www.spotify.com/es/account/', 'https://orbtile.com/', 'chrome://extensions', undefined
])assert.equal(inspectSite(address,blocked).reason,'outside');
assert.equal(inspectSite(sites.music.address,{visibilityState:'hidden'}).reason,'outside');
assert.equal(inspectSite(sites.music.address,{visibilityState:'visible',prerendering:true}).reason,'outside');

const clean={closest:()=>false,checkVisibility:()=>true,querySelector:()=>null,childElementCount:0};
const paragraph=text=>({...clean,innerText:text});
function ui(nodes,scope=sites.music.scope){
  const area={...clean,querySelectorAll:query=>nodes[query]||[]};
  return {visibilityState:'visible',querySelectorAll:s=>s===scope?[area]:[]};
}
const time=new Date('2026-12-27T18:00Z');
const dom=paragraphs=>inspectSite(sites.music.address,ui({p:paragraphs}),time);
assert.deepEqual(dom(screen.map(paragraph)),musicPlan(screen,day));
const awayPage=ui({'span.kicker':[paragraph(away.name)],'div.amount > b':[paragraph(away.amount)],
  'div.amount > span':[paragraph(away.unit)],'p.away-price-note':[paragraph(away.note)]},sites.away.scope);
assert.deepEqual(inspectSite(sites.away.address,awayPage,time),awayPlan(away));
for(const bad of [{closest:()=>true},{checkVisibility:()=>false},{isContentEditable:true},
  {querySelector:()=>true},{childElementCount:8}]){
  const nodes=screen.map(paragraph);
  nodes[2]={...clean,...bad,get innerText(){throw Error('forbidden');}};
  assert.equal(dom(nodes).state,'unknown');
}
assert.equal(dom([...screen,...screen,...screen].map(paragraph)).state,'unknown');
assert.equal(JSON.stringify(dom(screen.map(paragraph))).includes('Duo'),false);
console.log('OK · public cards · expiry, contradictions, routes and excluded elements');
