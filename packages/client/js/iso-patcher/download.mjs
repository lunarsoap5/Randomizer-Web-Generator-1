// Register ONLY the download subdirectory. No root-level Service Worker,
// cache, remote assets, or interception of the seed/API/WASM routes.
const delay=ms=>new Promise(r=>setTimeout(r,ms));
export async function downloadWorker(serviceWorkers=navigator.serviceWorker,base=new URL('./',import.meta.url),timeout=15000){
 if(!serviceWorkers?.register)throw Error('Automatic download is unavailable in this browser.');
 const script=new URL('download-sw.js',base),scope=new URL('download/',base);
 const registration=await serviceWorkers.register(script.href,{scope:scope.href,updateViaCache:'none'});
 if(registration.scope!==scope.href)throw Error('Unexpected download worker scope');
 const until=Date.now()+timeout;
 while(Date.now()<until){
  const active=registration.active;
  if(active?.state==='activated'&&active.scriptURL===script.href&&!registration.installing&&!registration.waiting)return {active,scope};
  await delay(100);
 }
 throw Error('Download worker did not activate; retry or use manual download.');
}
export function token(){return Array.from(crypto.getRandomValues(new Uint8Array(16)),b=>b.toString(16).padStart(2,'0')).join('');}
export async function registerDownload({active,scope},port,filename,bytes,{timeout=15000}={}){
 const nonce=token(),ack=new MessageChannel();let timer;
 try{
  const ready=new Promise((resolve,reject)=>{
   timer=setTimeout(()=>{ack.port1.close();reject(Error('Download worker did not acknowledge'));},timeout);
   ack.port1.onmessage=({data})=>{clearTimeout(timer);ack.port1.close();if(data?.ok===true&&data.token===nonce)resolve();else reject(Error('Download worker rejected request'));};
   ack.port1.onmessageerror=()=>{clearTimeout(timer);ack.port1.close();reject(Error('Invalid download acknowledgment'));};
  });
  try{active.postMessage({type:'register',token:nonce,filename,bytes},[port,ack.port2]);}
  catch(e){ack.port1.close();ack.port2.close();port.close();/* settle ready */ready.catch(()=>{});throw e;}
  await ready;
  return new URL(nonce,scope);
 }finally{clearTimeout(timer);ack.port1.close();}
}

// Source-side transport: a single bounded synchronous OPFS read per request.
// No File snapshot or Blob URL is needed by the streaming download.
export const CHUNK=1024*1024;
export const IDLE_MS=120000;
export async function openDownloadSource(storage,root,job,bytes){
 const dir=await (await (await storage.getDirectory()).getDirectoryHandle(root)).getDirectoryHandle(job);
 const access=await (await dir.getFileHandle('out.iso')).createSyncAccessHandle();
 try{if(access.getSize()!==bytes)throw Error('Published ISO size mismatch');return access;}
 catch(e){access.close();throw e;}
}
export function serveDownload({port,access,bytes,onProgress=()=>{},onDone=()=>{},onFailure=()=>{},idleMs=IDLE_MS}){
 let offset=0,closed=false,timer;
 function stop(ok,reason){
  if(closed)return;closed=true;clearTimeout(timer);
  let error=reason;
  try{access.close();}catch(e){ok=false;error=e?.message||String(e);}
  // Never allow further reads after closure. All queued bytes are independent.
  try{port.postMessage({type:ok?'closed':'aborted',reason:String(error||'')});}catch{}
  port.close();
  if(ok)onDone();else onFailure(String(error||'Download stopped'));
 }
 function arm(){clearTimeout(timer);timer=setTimeout(()=>stop(false,'Download timed out; the ISO is retained for retry.'),idleMs);}
 port.onmessage=({data:m})=>{
  if(closed)return;
  try{
   if(m?.type==='cancel'){stop(false,'Download canceled; the ISO is retained.');return;}
   if(m?.type==='finish'){
    if(offset!==bytes)throw Error('Premature download completion');
    stop(true);return;
   }
   if(m?.type!=='read'||m.offset!==offset||!Number.isSafeInteger(m.length)||m.length!==Math.min(CHUNK,bytes-offset)||m.length<=0)
    throw Error('Invalid download read request');
   const chunk=new Uint8Array(m.length);
   let at=0;while(at<chunk.length){
    const n=access.read(chunk.subarray(at),{at:offset+at});
    if(!Number.isInteger(n)||n<=0||n>chunk.length-at)throw Error('Short download read');
    at+=n;
   }
   const start=offset;offset+=chunk.length;
   port.postMessage({type:'chunk',offset:start,chunk},[chunk.buffer]);
   onProgress(offset,bytes);arm();
  }catch(e){stop(false,e?.message||String(e));}
 };
 port.onmessageerror=()=>stop(false,'Download message could not be read');
 port.start?.();arm();
 return reason=>stop(false,reason||'Download canceled; the ISO is retained.');
}
