// Exercise a real .NET test runner using only the disposable example generated below.
// Deliberate red runs are expected. Every expected failure also has a required TRX report.
import assert from 'node:assert/strict';
import { createInterface } from 'node:readline';
import { once } from 'node:events';
import { spawn, spawnSync } from 'node:child_process';
import { copyFileSync, mkdirSync, mkdtempSync, writeFileSync, readFileSync, existsSync } from 'node:fs';
import { resolve, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';
import { coffeeShop,priceTargets } from '../fixtures/coffee/shop.mjs';

assert(process.argv.length===2 || (process.argv.length===3&&['--watch','--overnight'].includes(process.argv[2])),'Use --watch, --overnight or no options.');
const overnight = process.argv[2]==='--overnight';
const follow = overnight || process.argv[2]==='--watch';
const root = fileURLToPath(new URL('../', import.meta.url));
const agent = join(root, 'src/Trasto.Agent/bin/Release/net10.0/Trasto.Agent.dll');
assert(existsSync(agent),'Build src/Trasto.Agent in Release first.');
mkdirSync(join(root, 'artifacts'), {recursive:true});
const home = mkdtempSync(join(root, 'artifacts/runner-'));
const project = join(home, 'Cart.Tests.csproj');
const switches = ['-m:1', '--disable-build-servers', '-p:DebugType=none'];
function cli(args, status=0, input=undefined) {
  const r = spawnSync('dotnet', args, {
    cwd:home, encoding:'utf8', windowsHide:true, shell:false, timeout:90000, input,
    env:{...process.env,DOTNET_CLI_TELEMETRY_OPTOUT:'1',DOTNET_NOLOGO:'1'}
  });
  if (r.error) throw r.error;
  assert.equal(r.status, status, (r.stderr + r.stdout).slice(-2000));
  return r.stdout;
}

writeFileSync(project,`<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <IsTestProject>true</IsTestProject>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="3.1.4" PrivateAssets="all" />
  </ItemGroup>
</Project>\n`,{flag:'wx'});
// Use the very same packages as the repo tests. The empty feed makes this rehearsal offline.
mkdirSync(join(home,'empty-feed'));
cli(['restore', project, '--source', 'empty-feed', '--disable-parallel', '-p:NuGetAudit=false', '-m:1']);

const shopRuns=[];
function example(round) {
  const {first,renewal,includesIntro,annual}=coffeeShop(round);
  const values=[first,renewal,annual];
  assert(values.every(value=>Number.isSafeInteger(value)&&value>=0&&value<=100000));
  assert.deepEqual(priceTargets,[500,2000,22500]);
  const passed=values.map((amount,i)=>amount===priceTargets[i]);
  shopRuns.push({round,values,passed});
  writeFileSync(join(home,'Cart.cs'),`using Xunit;

public sealed class Cart
{
    static int Renewal => ${renewal};
    static int FirstYear => ${includesIntro ? '500 + 11 * Renewal' : '12 * Renewal'};

    [Fact] public void Private_name_never_leaves_first_month() => Assert.Equal(500, ${first});
    [Fact] public void Private_name_never_leaves_renewal() => Assert.Equal(2000, Renewal);
    [Fact] public void Private_name_never_leaves_year() => Assert.Equal(22500, FirstYear);
}\n`);
  const result = 'run-'+round+'.trx';
  cli(['test',project,'--no-restore','-c','Release','--logger','trx;LogFileName='+(follow?'live.trx':result),
    '--results-directory',join(home,'private'),...switches],round<4?1:0);
  if(follow) copyFileSync(join(home,'private','live.trx'),join(home,'private',result));
  assert(existsSync(join(home,'private',result)),'No report for the expected test outcome');
  // Match just the three known sample methods, including which one failed.
  // Never send a TRX file, identifier or message to the browser or a service.
  const xml=readFileSync(join(home,'private',result),'utf8');
  const generated=[...xml.matchAll(/<UnitTestResult\s+([^>]+)>/g)].map(m=>m[1]);
  assert.equal(generated.length,3);
  for(const [i,name] of ['first_month','renewal','year'].entries()){
    const item=generated.filter(row=>row.includes('Private_name_never_leaves_'+name+'"'));
    assert.equal(item.length,1);
    assert(item[0].includes('outcome="'+(passed[i]?'Passed':'Failed')+'"'));
  }
  return join('private',result);
}
// No Box client or Fly credentials are used by the runner. It simply
// replaces one output file on a timer, independently of any observer.
if(overnight) {
  for(const [seconds,round] of [[0,2],[90,3],[35,3],[35,4]]) {
    if(seconds)await new Promise(resolve=>setTimeout(resolve,seconds*1000));
    example(round);
    const {passed}=shopRuns.at(-1);
    console.log(JSON.stringify({step:shopRuns.length,passed:passed.filter(Boolean).length,
      pattern:passed.map(Number).join(''),at:new Date().toISOString(),
      file:relative(root,join(home,'private','live.trx')).replaceAll('\\','/')}));
  }
  process.exitCode=0;
} else {
const watch=[];
const names=[];
if(follow) {
  const lab=join(root,'tools/Trasto.FollowLab');
  cli(['restore',lab,'--source',join(home,'empty-feed'),'--disable-parallel','-p:NuGetAudit=false','-m:1']);
  // Do not replace the binaries of an independent long-running measurement.
  const followBin=join(home,'follow-bin');
  cli(['build',lab,'--no-restore','-c','Release','-o',followBin,...switches]);
  names.push(example(1));
  const observer=spawn('dotnet',[join(followBin,'Trasto.FollowLab.dll')], {
    cwd:home, windowsHide:true, shell:false, stdio:['ignore','pipe','inherit'],timeout:252000
  });
  const closed=once(observer,'close');
  const rl=createInterface({input:observer.stdout,crlfDelay:Infinity});
  try {
    for await(const line of rl) {
      const row=JSON.parse(line);
      watch.push(row);
      assert.deepEqual(row,{
        step:watch.length,passed:[1,2,2,3][watch.length-1],
        decision:['baseline','quiet','notify','withdraw'][watch.length-1],
        pending:watch.length===3?1:0,hintChecked:watch.length===3
      });
      if(watch.length<4) names.push(example(watch.length+1));
    }
    const [exit]=await closed;
    assert.equal(exit,0);
    assert.equal(watch.length,4);
  } finally {
    rl.close();
    if(observer.exitCode===null && observer.signalCode===null) observer.kill();
  }
} else names.push(...[1,2,3,4].map(example));
function pack(out,last,first=1) {
  cli([agent,'pair',out,'1',String(first),names[first-1],String(last),names[last-1]]);
  for (const name of ['night.json','again.json','shelf.json']) {
    const data = readFileSync(join(home,out,name),'utf8');
    assert(!/private_name|\bCart\b|testId|machine|stack|trace|\.trx/i.test(data));
    assert(!data.includes(home));
  }
}
pack('pending',2);
pack('changed',3);
pack('side-by-side',3,2);
pack('fixed',4);
const side = JSON.parse(cli([agent, 'replay', 'side-by-side/shelf.json', 'guard']));
assert.equal(side.reason,'new-failure');
assert.equal(side.night.lanes[0].first.passed,2);
assert.equal(side.night.lanes[0].latest.passed,2);
assert.deepEqual(side.night.changes,{recovered:1,persistent:0,regressions:1});
const observe = (...args) => JSON.parse(cli([agent, 'replay', 'pending/shelf.json', ...args]));
function desk(observation, expectedStatus=0) {
  cli([agent,'deliver','Recibos'],expectedStatus,JSON.stringify(observation));
  const raw = readFileSync(join(home,'Recibos','replay-guard.local.json'),'utf8');
  assert(!/private_name|\bCart\b|testId|machine|stack|trace|\.trx/i.test(raw));
  return JSON.parse(raw);
}
const nudge = observe('guard');
assert.equal(nudge.delivery,'show');
assert.equal(desk(nudge).announced,false);
const lane = nudge.night.lanes[0];
assert.deepEqual([lane.first.total,lane.first.passed,lane.latest.passed],[3,1,2]);
assert.deepEqual(nudge.night.changes,{recovered:1,persistent:1,regressions:0});
const repeat = observe('guard');
assert.equal(repeat.delivery,'repeat');
assert.equal(desk(repeat).announced,false);
assert.equal(observe('ack',nudge.ticket).delivery,'read');
const seen = observe('guard');
assert.equal(seen.delivery,'read');
assert.equal(desk(seen).guard.read,true);
// The same number of failed tests can hide a regression. The newly broken
// item must get a fresh notice even after the preceding one has been read.
writeFileSync(join(home,'pending/changed.json'),readFileSync(join(home,'changed/again.json')),{flag:'wx'});
writeFileSync(join(home,'pending/new.json'),
  JSON.stringify({night:'night.json',again:'changed.json'}),{flag:'wx'});
const changed = JSON.parse(cli([agent,'replay','pending/new.json','guard']));
assert.equal(changed.delivery,'show');
assert.notEqual(changed.ticket,nudge.ticket);
assert.equal(changed.reason,'new-failure');
assert.deepEqual(changed.night.changes,{recovered:2,persistent:0,regressions:1});
assert.equal(desk(changed).announced,false);
assert.equal(desk(changed).guard.read,false);
const repaired = readFileSync(join(home,'fixed/again.json'));
writeFileSync(join(home,'pending/repaired.json'),repaired,{flag:'wx'});
writeFileSync(join(home,'pending/fixed.json'),
  JSON.stringify({night:'night.json',again:'repaired.json'}),{flag:'wx'});
const clear = JSON.parse(cli([agent,'replay','pending/fixed.json','guard']));
assert.equal(clear.delivery,'withdraw');
assert.equal(desk(clear).guard.ticket,null);
assert.equal(clear.night.lanes[0].latest.passed,3);
const stale = JSON.parse(cli([agent,'replay','pending/shelf.json','guard'],1));
assert.equal(stale.reason,'conflicting-night');
assert.equal(desk(stale,1).guard.ticket,null);
// An opt-in pair of existing full TRX reports. Verify this path without
// uploading anything. It must reach the same decision as local reduction.
const directDirectory=join(home,'private');
for(const [file,last] of [['pair',3],['repair',4]]) {
  writeFileSync(join(directDirectory,file+'.json'),
    JSON.stringify({format:'trx',night:'run-2.trx',again:'run-'+last+'.trx'}),{flag:'wx'});
}
function direct(file, ...args) {
  const observation=cli([agent,'replay','private/'+file+'.json',...args]);
  const memory=readFileSync(join(directDirectory,'.trasto-replay.json'),'utf8');
  assert(!/private_name|\bCart\b|testId|machine|stack|trace|\.trx/i.test(observation+memory));
  return JSON.parse(observation);
}
const raw=direct('pair','guard');
assert.equal(raw.reason,side.reason);
assert.equal(raw.delivery,'show');
assert.deepEqual(raw.night.changes,side.night.changes);
assert.equal(raw.night.lanes[0].first.lane,'trx');
assert.equal(direct('pair','ack',raw.ticket).delivery,'read');
assert.equal(direct('pair','guard').delivery,'read');
const solved=direct('repair','guard');
assert.equal(solved.delivery,'withdraw');
assert.equal(solved.night.lanes[0].latest.passed,3);
for (const item of [raw,solved])
  cli([agent,'deliver','ReportReceipts'],0,JSON.stringify(item));
const finalDesk=JSON.parse(readFileSync(join(home,'ReportReceipts','replay-guard.local.json'),'utf8'));
assert.equal(finalDesk.guard.ticket,null);
const result = {
  source:'local-xunit', sample:true, actualTestRuns:4,
  shop:{unit:'EUR cents',targets:priceTargets,runs:shopRuns},
  passed:[lane.first.passed,lane.latest.passed,changed.night.lanes[0].latest.passed,clear.night.lanes[0].latest.passed], total:3,
  betweenSecondAndThird:side.night.changes,
  decisions:['show','repeat','read','read','new-failure','withdraw','conflicting-night'],
  directTrx:[raw.reason,raw.delivery,'read',solved.delivery],
  connectorReads:0, localDesk:'cleared', ...(follow?{watch}:{})
};
writeFileSync(join(home,'summary.json'),JSON.stringify(result,null,2)+'\n',{flag:'wx'});
console.log(JSON.stringify(result));
console.log('Local only:',relative(root,home));

}
