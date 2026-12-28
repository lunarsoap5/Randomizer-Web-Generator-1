import {openDownloadSource, serveDownload} from './download.mjs';
import {ROOT, registerOpfsImports, exclusive, preflight, quotaMessage, storageAccessMessage, requireLocalSupport} from './storage.mjs';
import {verifiedWorkerInput} from './iso-data.mjs';
import {runResolvedPipeline} from './pipeline.mjs';
import {describeError} from './errors.mjs';
import {fetchText, fetchBytes, flatName, assetImports, loadCatalog, selectRelease} from './assets.mjs';

let delivery=null;
let busy=false,activeId=0,assets=new Map(),published=null,finishHold=null,releaseBusy=false,lastStage='Initialization';
const send=(message,id=activeId)=>self.postMessage({id,...message});
const progress=(phase,target,done,total)=>{lastStage=phase;send({progress:{phase,target,done,total}});};
const publicUrl=path=>new URL('./public/'+path,import.meta.url);
async function initialize(){
 if(!isSecureContext||!(globalThis instanceof DedicatedWorkerGlobalScope))throw Error('Secure dedicated worker required');
 progress('Initialize .NET','Loading managed WASM after Gecko termination',0,0);
 const {dotnet}=await import('./_framework/dotnet.js');
 const runtime=await dotnet.create();registerOpfsImports(runtime);
 runtime.setModuleImports('tp-generation',{...assetImports(()=>assets),progress});
 const exports=await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
 const host=exports.TPRandomizer.BrowserProduction.BrowserHost;
 send({status:'Runtime ready: '+host.RuntimeInfo()});return host;
}
async function definitions(){
 progress('Definitions','Loading public patch definitions',0,3);
 const dzx=await fetchText(publicUrl('dzx_patches.jsonc'));progress('Definitions','DZX',1,3);
 const bmg=await fetchText(publicUrl('bmg_patches.jsonc'));progress('Definitions','BMG',2,3);
 const manifest=await fetchText(publicUrl('manifest.jsonc'));progress('Definitions','Manifest',3,3);
 return {dzx,bmg,manifest,load:(name,limit)=>fetchBytes(publicUrl('assets/'+encodeURIComponent(flatName(name))),limit)};
}
function reportError(e,id=activeId){
 const detail=describeError(e);send({error:quotaMessage(detail)??storageAccessMessage(e)??(lastStage+': '+(e?.message||String(e))),diagnostic:detail},id);
}
async function releaseOutput(id){
 if(!published||!finishHold||releaseBusy||delivery){send({error:'Output cannot be released during delivery or without a published ISO'},id);return;}
 releaseBusy=true;lastStage='Release';
 try{await published.session.dispose();published=null;finishHold(id);}
 catch(e){reportError(e,id);}finally{releaseBusy=false;}
}
self.addEventListener('message',async({data})=>{
 if(data?.command==='release'){await releaseOutput(data.id);return;}
 if(data?.command==='cancel-delivery'){
  if(delivery&&delivery.id===data.id){
   delivery.canceled=true;delivery.stop?.('Delivery canceled; ISO retained for retry.');
  }
  return;
 }
 if(data?.command==='deliver'){
  if(!published||!finishHold||releaseBusy||delivery||!data.port){data.port?.close();send({deliveryError:'No published output available for streaming'},data.id);return;}
  const state={id:data.id,canceled:false,stop:null};delivery=state;
  let access;
  try{
   access=await openDownloadSource(navigator.storage,ROOT,published.session.name,published.result.bytes);
   if(state.canceled)throw Error('Delivery canceled; ISO retained for retry.');
   state.stop=serveDownload({access,port:data.port,bytes:published.result.bytes,
    onProgress:(done,total)=>send({deliveryProgress:{done,total}},data.id),
    onFailure:reason=>{delivery=null;send({deliveryError:reason},data.id);},
    onDone:()=>{delivery=null;send({deliveryComplete:true},data.id);void releaseOutput(data.id);}
   });
  }catch(e){
   try{access?.close();}catch{}
   data.port.close();delivery=null;send({deliveryError:e?.message||String(e)},data.id);
  }
  return;
 }
 if(data?.command!=='generate'||busy){send({error:'Worker busy or unsupported command'},data?.id);return;}
 busy=true;activeId=data.id;
 try{
  await requireLocalSupport();
  const releaseId=await exclusive(navigator.locks,async()=>{
   const start=performance.now();
   progress('Validate','Checking game revision and original DOL',0,0);
   const input=await verifiedWorkerInput(data);
   const release=await selectRelease(input.file,await loadCatalog());
   if(release.id!==data.releaseId||release.sha256!==data.releaseSha256)throw Error('Published patch catalog changed; reload the page and retry.');
   progress('Storage','Checking local storage availability',0,0);
   await preflight(navigator.storage,input.file.size);
   {const job=await runResolvedPipeline({file:input.file,frame:input.frame,release,progress,
    setAssets:m=>{assets=m;},
    initializeManaged:async()=>({host:await initialize(),def:await definitions()}),
    verifyOutput:async job=>{
     if(job.result.seed.sha256!==input.seedSha256)throw Error('Output seed digest mismatch');
    }});
   // Retain only the session and report; no extra full-image File in the
   // worker. The main thread opens the published file under the held lock.
   published={session:job.session,result:job.result};}
   // Lock remains held until streaming reads complete and cleanup succeeds, or explicit fallback release.
   // Dedicated-worker termination releases the lock; the next tab can then inspect abandoned jobs.
   return new Promise(resolve=>{
    finishHold=resolve;
    send({result:{...published.result,inputFrameSha256:input.frameSha256,inputSeedSha256:input.seedSha256,totalMs:performance.now()-start},jobName:published.session.name});
   });
  });
  // Acknowledge release only AFTER the Web Lock request has resolved.
  finishHold=null;send({released:true},releaseId);
 }catch(e){reportError(e);}finally{busy=false;assets.clear();}
});
