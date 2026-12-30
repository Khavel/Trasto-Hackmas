// Decompression happens in memory. All runtime bytes are embedded by the
// builder. No account, external module URL or fallback network request is involved.
async function startWorkbench(){
  const modules=new Map(),assets=new Map();
  try{
    if(!('DecompressionStream' in globalThis))throw Error('compression');
    for(const [name,encoded] of Object.entries(pack)){
      const raw=atob(encoded),compressed=new Uint8Array(raw.length);
      for(let index=0;index<raw.length;index++)compressed[index]=raw.charCodeAt(index);
      const decoded=new Blob([compressed]).stream().pipeThrough(new DecompressionStream('gzip'));
      const bytes=await new Response(decoded).arrayBuffer();
      if(name.endsWith('.js')){
        modules.set(name,URL.createObjectURL(new Blob([bytes],{type:'text/javascript'})));
      }else assets.set(name,bytes);
    }
    // The Emscripten module must be able to resolve its logical native name
    // even though the .NET loader has already received the exact hashed bytes.
    const native=Array.from(assets.keys()).find(n=>/^dotnet\.native\..*\.wasm$/u.test(n));
    if(!native)throw Error('native');
    modules.set('dotnet.native.wasm',URL.createObjectURL(new Blob([assets.get(native)],{type:'application/wasm'})));
    const host=await trastoEngine.withModuleConfig({
      locateFile:name=>{
        if(!modules.has(name))throw Error('unbundled file');
        return modules.get(name);
      }
    }).withResourceLoader((type,name)=>{
      if(type==='dotnetjs'&&modules.has(name))return modules.get(name);
      if(!assets.has(name))throw Error('unbundled resource');
      const headers={'Content-Type':'application/wasm'};
      return Promise.resolve(new Response(assets.get(name),{status:200,headers}));
    }).create();
    const api=await host.getAssemblyExports(host.getConfig().mainAssemblyName);
    const lab=api.TrastoLab;
    if(['Try','SamplePair','TryShift','Compare'].some(method=>typeof lab?.[method]!=='function'))throw Error('entry');
    const invoke=async choice=>JSON.parse(await lab.Try(JSON.stringify(choice)));
    invoke.sample=variant=>JSON.parse(lab.SamplePair(variant));
    invoke.shift=failed=>JSON.parse(lab.TryShift(failed));
    invoke.compare=(a,b)=>JSON.parse(lab.Compare(a,b));
    return invoke;
  }finally{
    for(const href of modules.values())URL.revokeObjectURL(href);
    modules.clear();
    assets.clear();
  }
}
