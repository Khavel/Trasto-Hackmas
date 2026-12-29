import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { asCents, compact, estimate, introOnly, money, readClause } from './prices.mjs';

const cases=[
  ['€5 for the first month. Renews at €20/mo.',500,1,2000,22500],
  ['€5/mo for the first 3 months, then renews at €20 per month.',500,3,2000,19500],
  ['5 € el primer mes. A partir del segundo mes, 20 €/mes.',500,1,2000,22500],
  ['5 € el primer mes, se renueva por 20 € al mes.',500,1,2000,22500],
  ['5 € el primer mes. Desde el segundo mes, 20 € al mes.',500,1,2000,22500],
  ['0,99 € el primer mes. Luego, 9,49 €/mes.',99,1,949,10538],
  ['0 € durante 3 meses. Después, 11,99 €/mes.',0,3,1199,10791],
  ['€4.99 for your first month, then €9.99/month.',499,1,999,11488],
  ['5 € por 1 mes, luego 5 € al mes',500,1,500,6000],
  ['10 € el primer mes, después 9,99 € mensuales.',1000,1,999,11989],
  ['0 € por 1 mes. Luego, 6,49 € al mes.',0,1,649,7139],
  ['3 meses gratis, después 7,99 € al mes.',0,3,799,7191],
  ['3 free months, then €9.99 per month.',0,3,999,8991],
  ['3 months for €0. After that, €9.99/month.',0,3,999,8991],
  ['€5 for the first month. Starting in month 2, €20 a month.',500,1,2000,22500],
  ['€5/moNTH for the first 3 months, then €10 per month.',500,3,1000,10500],
  ['0 € por 3 meses. Luego, 11,99 € al mes.',0,3,1199,10791],
  ['11,99 € al mes durante 3 meses. Luego, 16,99 € al mes.',1199,3,1699,18888],
  ['0 € al mes durante 12 meses. Luego, 0,01 € al mes.',0,12,1,0],
  ['First month: €5. Then €20/month.',500,1,2000,22500],
  ['Your first month €5, then €20/month.',500,1,2000,22500],
  ['Primer mes: 5 €. Luego, 20 €/mes.',500,1,2000,22500],
  ['El primer mes 5 €, después 20 € al mes.',500,1,2000,22500],
  ['€999999.99 for the first month, then €999999.99/month.',99999999,1,99999999,1199999988]
];
for(const [clause,first,duration,renewal,expected] of cases){
  const value=readClause(clause);
  assert.deepEqual(value,estimate({first,duration,renewal}),clause);
  assert.equal(value.low,expected,clause);
  assert.equal(value.low,value.high);
  assert.equal(value.state,renewal>first?'alert':'quiet');
  assert.deepEqual(readClause(clause.replaceAll(' ','\u00a0')),value);
  assert.deepEqual(readClause(' \n'+clause.replaceAll(' ',' \t ')),value);
  for (const extra of [' 5 €',' IVA no incluido',' *','\u200b','\u2067',' con permanencia','\u001b']){
    assert.equal(readClause(clause+extra).state,'unknown');
    assert.equal(readClause(extra+clause).state,'unknown');
  }
  assert.equal(readClause(clause+' '+clause).state,'unknown');
}
const maybe=readClause('11,99 € al mes durante hasta 3 meses. Luego, 16,99 € al mes.');
assert.deepEqual([maybe.low,maybe.high,maybe.upTo],[18888,20388,true]);
const free=readClause('Up to 2 months free, then €19.99/month.');
assert.deepEqual([free.low,free.high,free.upTo],[19990,23988,true]);
assert.equal(readClause(cases[4][0],'5 € el primer mes').state,'alert');
assert.equal(readClause(cases[4][0],'5 € el primer mes.',1).low,500);
assert.equal(readClause(cases[4][0],'5 € el primer mes.',24).low,46500);
for(const ad of ['0 € el primer mes','5 €','5 € al mes durante 2 meses',' ','5 $ el primer mes','€5 for 1 month',null,[]])
  assert.equal(readClause(cases[4][0],ad).reason,'conflict');
for(const c of [
  '5 € al mes por 2 meses. A partir del segundo mes, 20 €/mes.',
  '€5 for the first month. Renews at €20/mo billed annually.',
  '€5 for the first month. Renews at €20/mo per person.',
  'First month: from €5. Then €20/month.', 'First month: €5 per user. Then €20/month.',
  'First month: €5. Then €20/month plus VAT.', 'Primer mes: desde 5 €. Luego, 20 €/mes.',
  'Primer mes: 5 € por día. Después, 20 €/mes.', 'Your first month €5, then €20/year.',
  '€5 for 3 months, then €20/month.','5 € por 3 meses, después 20 € al mes.',
  '€5/month for 3 months. Starting in month 2, €20/month.',
  '3 meses gratis. Desde el segundo mes, 9,99 € al mes.',
  '€5 for 0 months, then €9.99/month.','1 meses gratis. Luego, 5 € al mes.',
  '0 € por 13 meses. Luego, 9 € al mes.','1 mes gratis. Luego, 9 € al año.',
  '10 € al mes durante 1 meses. Luego, 5 € al mes.',
  '5 € el primer mes. Luego, 20 €','5 € el primer mes. Luego, 20 $ al mes.',
  '5.00 € el primer mes. Luego, 20 € al mes.', '5 € el primer mes. Luego, €20/month.',
  'Introductory 5 € el primer mes, luego 20 € al mes.',
  '€0.999 first month then €200/month', '0 € por 3 meses. Luego, 8,999 € al mes.',
  '5 € el primer mes, después -9 €/mes.', '5 € el primer mes, después 09,90 €/mes.',
  '€4.99 for your first month, then €9.99/month, billed annually.',
  '5 € al mes durante hasta 1 mes. Desde el segundo mes, 9,99 € al mes.',
  '<b>0 €</b> por 3 meses. Luego, 5 € al mes.',
  'Otro plan','a'.repeat(1200000),null,true,undefined,1234,{},['0 € el primer mes. Luego 20 € al mes.']
])assert.equal(readClause(c).state,'unknown',String(c).slice(0,100));
assert.equal(compact('a'.repeat(260)).length,260);
assert.equal(compact('a'.repeat(261)),'');
assert.equal(introOnly(' €0 for 1 month ','xx'),null);
for(const arg of ['',' 5','00','1.000','1,0.0','e',-1,null,'1e2','€0','0,000','1000000'])assert.equal(asCents(arg),null);
for(const [s,n] of [['0,9',90],['0.01',1],['999999.99',99999999],['5',500],['5,10',510]])assert.equal(asCents(s),n);
assert.equal(money(-199,'es'),'−1,99\u00a0€');
assert.equal(money(1599,'en'),'€15.99');
assert.equal(money(0,'en'),'€0');
assert.throws(()=>money(0.5,'es'));
assert.throws(()=>money(100,'xx'));
for(const key of ['first','renewal','duration','upTo']){
  for(const n of [null,-1,100000000,1.1,'1',NaN,Infinity])
    assert.equal(estimate({first:5,renewal:20,duration:1,[key]:n}).state,'unknown');
}
for(const m of [null,-1,0,25,1.1,'1',NaN])assert.equal(readClause(cases[4][0],'',m).state,'unknown');
let schedules=0;
for(const first of [0,1,99,500,4999,99999999])
  for(const renewal of [0,1,100,499,500,99999999])
    for(let duration=1;duration<=12;duration++)
      for(let months=1;months<=24;months++)
        for(const upTo of [false,true]){
          const value=estimate({first,renewal,duration,upTo},months);
          const totals=[];
          for(let d=upTo?0:duration;d<=duration;d++){
            let cost=0;
            for(let i=1;i<=months;i++)cost+=i<=d?first:renewal;
            totals.push(cost);
          }
          assert.equal(value.low,Math.min(...totals));
          assert.equal(value.high,Math.max(...totals));
          assert.equal(value.extended,totals.at(-1));
          schedules++;
        }
const proof=JSON.parse(readFileSync(new URL('../evidence/sprite-run.json',import.meta.url)));
const prices=proof.receipts.filter(r=>r.observation.price);
assert.equal(prices.length,2);
for(const {observation:row} of prices) {
  const quote=row.price.clause.replace(/^Plan Café · /,'').replace(/ España · IVA incluido · Nuevas altas\.$/,'');
  const value=readClause(quote);
  assert.equal(value.low,row.price.yearCents);
  assert.equal(value.first,row.price.firstCents);
  assert.equal(value.renewal,row.price.renewalCents);
  assert.equal(value.state,row.state);
}
console.log('OK · EUR monthly instalments · '+schedules+' schedules + strict clauses and Sprite proof');
