// Keep the generated runtime intact. In a one-file demo the SDK's ES module is
// the inline entry point, so import.meta.url refers to a real document URL.
// Its documented resource loader serves files from trusted bytes in this build.
import { readFileSync, readdirSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';
import { createHash } from 'node:crypto';
import assert from 'node:assert/strict';

export const here=dirname(fileURLToPath(import.meta.url));
export const root=resolve(here,'..');
export const read=file=>readFileSync(file,'utf8').replace(/\r\n/g,'\n');
export const hash=content=>createHash('sha256').update(content).digest('base64');
export const literal=value=>JSON.stringify(value).replaceAll('<','\\u003c');

export function netNotices(){
  const state=JSON.parse(read(join(root,'src/Trasto.Browser/obj/project.assets.json')));
  const id='microsoft.netcore.app.runtime.mono.browser-wasm';
  const dependencies=state.project.frameworks['net10.0'].downloadDependencies;
  const version=dependencies.find(d=>d.name.toLowerCase()===id).version.match(/\d+\.\d+\.\d+/u)?.[0];
  assert(/^10\.0\.\d+$/u.test(version),'Expected the .NET 10 browser pack');
  for(const packages of Object.keys(state.packageFolders)){
    try{
      const names=['LICENSE.TXT','THIRD-PARTY-NOTICES.TXT'];
      const notices=names.map(file=>read(join(packages,id,version,file))).join('\n\n');
      assert(notices.includes('MIT License'));
      const native=readFileSync(join(packages,id,version,'runtimes/browser-wasm/native/dotnet.native.wasm'));
      return {version, notices, native};
    }catch(e){if(e.code!=='ENOENT')throw e;}
  }
  throw Error('A matching runtime licence is required');
}

export function modulePack(folder) {
  const files=join(folder,'wwwroot','_framework');
  const source=read(join(files,'dotnet.js'));
  const exports=/export\s*\{([^}]+)\};?\s*$/u.exec(source);
  const binding=/(?:^|,)\s*([a-zA-Z_$][\w$]*)\s+as\s+dotnet\s*(?:,|$)/u.exec(exports?.[1]??'');
  assert(binding,'Check the SDK entry module exports');
  const data={};
  const names=readdirSync(files).filter(name=>name!=='dotnet.js'&&/\.(?:js|wasm)$/u.test(name)).sort();
  for(const name of names){
    assert(/^(?:dotnet\.(?:native|runtime)|System(?:\.\w+)+|Trasto\.(?:Browser|Decisions|Engine|Workbench))\.[a-z0-9]{10}\.(?:wasm|js)$/u.test(name),name);
    assert(source.includes(name),'Unexpected or stale output. Publish into a clean folder.');
    const bytes=readFileSync(join(files,name));
    assert(!bytes.includes(Buffer.from('C:\\Users\\'))&&!bytes.includes(Buffer.from('C:/Users/')),'Unexpected build path');
    if(name.startsWith('Trasto.')){
      const metadata=bytes.toString('latin1');
      assert(!/\b\d+\.\d+\.\d+\+[0-9a-f]{40}\b/i.test(metadata),'Remove source revision metadata');
      assert(!/github\.com\//i.test(metadata),'Review project assembly metadata');
    }
    data[name]=gzipSync(bytes,{level:9}).toString('base64');
  }
  assert.equal(names.filter(n=>n.endsWith('.js')).length,2);
  assert.equal(names.filter(n=>n.startsWith('Trasto.')).length,4);
  const {version,notices,native}=netNotices();
  const runtime=names.find(n=>n.startsWith('dotnet.native.')&&n.endsWith('.wasm'));
  assert(native.equals(readFileSync(join(files,runtime))),'Runtime notice and runtime must match');
  function combine(js) {
    // All third-party JS is copied, never remotely resolved. The export name is
    // resolved at build time instead of depending on a particular minifier.
    const code=[source,';{','const trastoEngine='+binding[1]+';',
      'const pack='+literal(data)+';',read(join(here,'boot.js')),js,'}'].join('\n');
    assert(!/<\/script/i.test(code));
    return code;
  }
  return {combine,version,notices,names};
}

export function policy(code,css) {
  return "default-src 'none'; script-src 'sha256-"+hash(code)+"' 'wasm-unsafe-eval' blob:; "+
    "style-src 'sha256-"+hash(css)+"'; connect-src 'none'; img-src 'self' data:; font-src 'self' data:; "+
    "object-src 'none'; base-uri 'none'; form-action 'none'";
}
