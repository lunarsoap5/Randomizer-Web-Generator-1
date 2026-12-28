import {describeError} from './errors.mjs';

import {fetchStaticPatch, probeHandoff} from './assets.mjs';

// Upstream 0.1.3 gui/web uses wasm-bindgen ES modules and an async run_patch.
// No external requests at runtime: install-upstream.py stages the pair locally.
async function loadGecko(){
 const base=new URL('./upstream/',import.meta.url);
 const response=await fetch(new URL('bundle.json',base),{cache:'no-store'});
 if(!response.ok)throw Error('Upstream bundle missing. Run install-upstream.py first.');
 const manifest=await response.json();
 if(manifest.schema!==1)throw Error('Unsupported upstream bundle manifest');
 const hex=b=>Array.from(new Uint8Array(b),x=>x.toString(16).padStart(2,'0')).join('');
 for(const name of ['worker.js','worker_bg.wasm']){
  const r=await fetch(new URL(name,base),{cache:'no-store'});
  if(!r.ok)throw Error('Upstream bundle file missing: '+name);
  const bytes=await r.arrayBuffer();
  if(hex(await crypto.subtle.digest('SHA-256',bytes))!==manifest.sha256[name])throw Error('Upstream bundle hash mismatch: '+name);
 }
 const bindings=await import(new URL('worker.js',base).href);
 if(typeof bindings.default!=='function')throw Error('Expected upstream ES-module default initializer');
 const exports=await bindings.default({module_or_path:new URL('worker_bg.wasm',base)});
 const initPool=bindings.initThreadPool??exports?.initThreadPool;
 if(initPool)throw Error('Threaded build not supported by this probe; install a single-threaded upstream build');
 const run=bindings.run_patch??exports?.run_patch;
 if(typeof run!=='function')throw Error('Missing upstream run_patch export');
 return (patch,input,output)=>run(patch,input,output);
}

const post=(type,payload)=>self.postMessage({protocol:'tp-gecko-9b-v1',type,...payload});
// One job per worker; coordinator terminates it before managed handles are opened.
self.onmessage=async({data:{dir,release}})=>{
 self.onmessage=null;
 let stage='Loading updated GeckoPatcher';
 try {
   post('progress',{progress:'Loading updated GeckoPatcher'});
   const run=await loadGecko();
   stage='Fetching designated base.patch';
   post('progress',{progress:stage});
   const patch=await fetchStaticPatch(release);
   stage='Preparing patch handles / validating source DOL';
   const report=await probeHandoff(dir,patch,run,{release,progress:progress=>{stage=progress;post('progress',{progress});}});
   post('report',{report});
 } catch(e){post('error',{error:stage+': '+describeError(e)});}
};
