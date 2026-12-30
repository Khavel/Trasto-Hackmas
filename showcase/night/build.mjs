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
export const filmFiles = ['night-shift.mp4', 'night-shift.vtt'];

export function buildNight(output) {
  const trace = JSON.parse(read('../../evidence/overnight-018/trace.json'));
  assert.deepEqual(trace.decisions.map(d => d.delivery), ['show', 'withdraw']);
  assert(trace.duplicateLocal && trace.verifiedCleanup);
  const [regression, repair] = trace.decisions;
  const sample = JSON.parse(read('sample.json'));
  const poses = JSON.parse(read('poses.json'));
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
  const fields = {
    css: read('winter.css'), story: read('night.js'), wall: read('wall.js'),
    data: literal({ ...sample, regression, repair }),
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
  assert(!html.includes('@@') && !html.includes('unsafe-inline'));
  assert(html.includes("connect-src 'none'") && html.includes("object-src 'none'"));
  assert.equal(read('night-shift.vtt').match(/-->/g)?.length, 16);
  for (const name of filmFiles) {
    assert(html.includes('src="' + name + '"'));
    copyFileSync(path(name), join(output, name));
  }
  writeFileSync(join(output, 'index.html'), html);
}
