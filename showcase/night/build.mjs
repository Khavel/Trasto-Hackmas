// Build the overnight replay from static, fictional inputs and the recorded Box decisions.
// The film is separate so the interactive page can run without fetching video.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { copyFileSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const path = name => fileURLToPath(new URL(name, import.meta.url));
const read = name => readFileSync(path(name), 'utf8').replace(/\r\n/g, '\n');
const digest = value => createHash('sha256').update(value).digest('base64');
const literal = data => JSON.stringify(data).replaceAll('<', '\\u003c');
export const filmFiles = ['night-shift.mp4', 'night-shift.vtt','run-proof.mp4'];

export function buildNight(output) {
  const trace = JSON.parse(read('../../evidence/overnight-018/trace.json'));
  assert.deepEqual(trace.decisions.map(d => d.delivery), ['show', 'withdraw']);
  assert(trace.duplicateLocal && trace.verifiedCleanup);
  const [priorRegression, priorRepair] = trace.decisions;
  assert.equal(priorRegression.regressions,1);
  assert.equal(priorRepair.after,3);
  assert.equal(trace.source,'box');
  assert.equal(trace.input,'fictional');
  assert.equal(trace.verifiedFiles,3);
  assert.equal(trace.verifiedReads,5);
  const record=read('../../evidence/overnight-0191/trace.txt');
  const checks=Array.from(record.matchAll(/submit #(\d+) (\d+)\/(\d+) journal=True/g), m=>m.slice(1).map(Number));
  assert.deepEqual(checks,[[1,2,3],[2,2,3],[3,3,3]]);
  const regression={before:checks[0][1],after:checks[1][1]};
  const repair={before:checks[1][1],after:checks[2][1]};
  const stamp=signal=>record.split('\n').find(line=>line.includes(signal)).slice(0,19);
  assert(record.includes('cleanup verified=True complete=True sends=3'));
  assert(record.includes('Duplicate')&&record.includes('journal=True'));
  const decision=stamp('receipt new-failure show'), recovery=stamp('receipt recovered withdraw');
  assert(decision<recovery && decision.startsWith('2026-12-30'));
  const sample = JSON.parse(read('sample.json'));
  const poses = JSON.parse(read('poses.json'));
  const checkout=JSON.parse(read('checkout.json'));
  assert.equal(checkout.grid.length,64);
  for(let i=0;i<8;i++){
    assert.equal(checkout.grid[9*i],'local');
    if(i>0)assert.equal(checkout.grid[8*i],'withdraw');
  }
  assert.equal(checkout.grid[4*8+1],'show');
  assert(checkout.history.includes('All tests passed')&&checkout.history.includes('New failures (1)   1'));
  const images = {};
  for (const id of new Set(Object.values(poses))) {
    assert.match(id, /^[a-z0-9]+$/i);
    const bytes = readFileSync(path('poses/' + id + '.webp'));
    assert.equal(bytes.toString('ascii', 8, 12), 'WEBP');
    images[id] = 'data:image/webp;base64,' + bytes.toString('base64');
  }
  for (const key of ['start', 'hello', 'request', 'reward', 'tidy', 'wake']) {
    for (let i = 0; i <= 26; i++) assert(images[poses[key + i]], key + i);
  }
  assert(poses.changed && poses.clear);
  assert(!Object.keys(poses).some(name=>name.startsWith('knit')));
  const fields = {
    css: read('winter.css')+'\n'+read('journal.css'), story: read('journal.js')+'\n'+read('night.js'), wall: read('wall.js'),
    data: literal({ ...sample, regression, repair, decision, recovery, checkout }),
    poses: literal(poses), pictures: literal(images)
  };
  const page = read('stage.html').replace(/@@([a-z]+)@@/g, (_, key) => {
    assert(Object.hasOwn(fields, key));
    return fields[key];
  });
  const script = page.split('<script>')[1].split('</script>')[0];
  const html = page.replace('@@scriptHash@@', digest(script))
    .replace('@@styleHash@@', digest(fields.css));
  assert.equal(html.split('<script>').length, 2);
  assert(html.includes('href="try.html#catch"')&&html.includes('id="movie"'));
  const project=read('../../src/Trasto.Pet/Trasto.Pet.csproj');
  const version=project.match(/<Version>([\d.]+)<\/Version>/)[1];
  assert(html.includes(`/releases/download/v${version}/Trasto-${version}-win-x64.zip`));
  assert(poses.looking && !html.includes('style="'));
  assert(!html.includes('@@') && !html.includes('unsafe-inline'));
  assert(html.includes("connect-src 'none'") && html.includes("object-src 'none'"));
  assert.equal(read('night-shift.vtt').match(/-->/g)?.length, 16);
  for (const name of filmFiles) {
    assert(html.includes((name==='run-proof.mp4'?'href':'src')+'="' + name + '"'));
    copyFileSync(path(name), join(output, name));
  }
  writeFileSync(join(output, 'index.html'), html);
}
