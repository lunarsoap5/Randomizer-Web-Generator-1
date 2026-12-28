export const MAX_ASSET=64*1024*1024;
export const MAX_TOTAL=128*1024*1024;
const CHUNK=1024*1024;
export function flatName(name){
  if(typeof name!=='string'||!name.trim()||name==='.'||name==='..'||/[\\/:\u0000-\u001f\u007f]/u.test(name))throw new Error('Invalid flat asset name: '+name);
  return name;
}
// Limit bytes even if Content-Length is absent or inaccurate. Fetch only same-origin staged public files.
export async function fetchBytes(url, limit=MAX_ASSET, fetcher=fetch){
  const response=await fetcher(url,{credentials:'same-origin',redirect:'error',cache:'no-store'});
  if(!response.ok)throw new Error(`Public asset unavailable (${response.status}): ${url}`);
  const len=response.headers.get('content-length');
  if(len!==null&&Number(len)>limit)throw new Error('Public file exceeds limit: '+url);
  if(!response.body)throw new Error('No public file response body');
  const reader=response.body.getReader(); const chunks=[];let total=0;
  try {for(;;){const {done,value}=await reader.read();if(done)break;total+=value.byteLength;if(total>limit)throw new Error('Public file exceeds limit: '+url);chunks.push(value);}}
  catch(e){try{await reader.cancel();}catch{}throw e;}finally{reader.releaseLock();}
  const data=new Uint8Array(total);let pos=0;for(const c of chunks){data.set(c,pos);pos+=c.length;}return data;
}
export async function fetchText(url, fetcher=fetch){return new TextDecoder('utf-8',{fatal:true}).decode(await fetchBytes(url,4*1024*1024,fetcher));}
export async function loadAssets(names,load,onProgress=()=>{}){
  if(!Array.isArray(names)||names.length>1024)throw new Error('Invalid asset list');
  const map=new Map();let total=0;
  for(const name of names){flatName(name);if(map.has(name))throw new Error('Duplicate asset: '+name);const data=await load(name,Math.min(MAX_ASSET,MAX_TOTAL-total));
    if(!(data instanceof Uint8Array)||data.byteLength>MAX_ASSET||total+data.byteLength>MAX_TOTAL)throw new Error('Asset budget exceeded: '+name);
    map.set(name,data);total+=data.byteLength;onProgress(name,map.size,names.length);}
  return map;
}
export function assetImports(getMap){return {
  assetSize(name){return getMap().get(name)?.byteLength??-1;},
  readAsset(name,offset,view){const data=getMap().get(name);if(!data||!Number.isSafeInteger(offset)||offset<0||!Number.isInteger(view.length)||view.length<0||view.length>CHUNK||offset+view.length>data.length)throw new Error('Invalid asset read: '+name);view.set(data.subarray(offset,offset+view.length),0);return view.length;}
};}

// Phase 9A contract probe. Caller must own an isolated OPFS job and own all handles.
export const MAX_ISO=1459978240, MAX_PATCH=64*1024*1024;
export async function checkImage(handle, expectedId='GZ2E01') {
  const file=await handle.getFile();
  if(file.size<0x440||file.size>MAX_ISO)throw Error('Invalid GameCube image length');
  const bytes=new Uint8Array(await file.slice(0,0x440).arrayBuffer());
  if(new TextDecoder().decode(bytes.subarray(0,6))!==expectedId||new DataView(bytes.buffer).getUint32(0x1c)!==0xc2339f3d)throw Error('Unexpected GameCube header; expected '+expectedId);
  return file;
}
// Hash the actual DOL header and file-backed sections, not its physical ISO offset.
export async function dolDigest(file){
 const header=new DataView(await file.slice(0,0x440).arrayBuffer());
 const offset=header.getUint32(0x420);
 if(offset<0x440||offset+0x100>file.size)throw Error('Invalid DOL offset');
 const h=new DataView(await file.slice(offset,offset+0x100).arrayBuffer());
 let length=0x100,sections=0;
 for(let i=0;i<18;i++){
  const start=h.getUint32(i*4),size=h.getUint32(0x90+i*4);
  if(!size)continue;
  if(start<0x100||offset+start+size>file.size)throw Error('Invalid DOL section');
  length=Math.max(length,start+size);sections++;
 }
 if(!sections||length>64*1024*1024)throw Error('Invalid DOL extent');
 const hash=await crypto.subtle.digest('SHA-256',await file.slice(offset,offset+length).arrayBuffer());
 return Array.from(new Uint8Array(hash),b=>b.toString(16).padStart(2,'0')).join('').toUpperCase();
}
export async function checkPatch(patch){
  if(!(patch instanceof Blob)||patch.size<22||patch.size>MAX_PATCH)throw Error('Invalid patch length');
  const b=new Uint8Array(await patch.slice(0,4).arrayBuffer());
  if(b[0]!==0x50||b[1]!==0x4b||b[2]!==3||b[3]!==4)throw Error('Expected ZIP-based .patch');
}
// The ZIP signature is only a sanity check, not an authorization or content validator.
// Only accept trusted, revision-matched patches inspected using inspect-patch.py.
export async function probeHandoff(dir,patch,runPatch,{progress=()=>{},release}={}){
  await checkPatch(patch);
  const input=await dir.getFileHandle('vanilla.iso');
  const before=await checkImage(input);
  const sourceDol=await dolDigest(before);
  if(!release||sourceDol!==release.sourceDol)throw Error("Vanilla DOL does not match published release");
  // Refuse to reuse old output; caller serializes access and owns job lifecycle.
  for(const name of ['gecko.patch','base.iso']){
    try{await dir.getFileHandle(name);throw Error('Stale handoff file: '+name);}catch(e){if(e.name!=='NotFoundError')throw e;}
  }
  const created=[];
  try{
    const p=await dir.getFileHandle('gecko.patch',{create:true});created.push('gecko.patch');
    await patch.stream().pipeTo(await p.createWritable());
    const output=await dir.getFileHandle('base.iso',{create:true});created.push('base.iso');
    progress('GeckoPatcher running');
    const start=performance.now();
    const filename=await runPatch(p,input,output);
    // Acquiring exclusive sync access verifies the worker released both files.
    for(const h of [p,input,output]){const access=await h.createSyncAccessHandle();access.close();}
    const final=await checkImage(output);
    const after=await checkImage(input);
    if(after.size!==before.size||await dolDigest(after)!==sourceDol)throw Error('Vanilla ISO length or DOL changed');
    const outputDol=await dolDigest(final);
    if(outputDol===sourceDol||outputDol!==release.outputDol)throw Error('Static patch output DOL does not match published release; refusing output');
    await dir.removeEntry('gecko.patch');
    return {filename:String(filename??''),bytes:final.size,sourceDol,outputDol,elapsedMs:performance.now()-start};
  }catch(e){
    const errors=[e];for(const name of created){try{await dir.removeEntry(name);}catch(err){if(err.name!=='NotFoundError')errors.push(err);}}
    if(errors.length>1)throw new AggregateError(errors,'Patch failed and cleanup failed');throw e;
  }
}

// Fetch only the designated same-origin static patch. No ISO is sent.
export async function fetchStaticPatch(release,fetcher=fetch){
 if(!release||typeof release.file!=='string'||!(/^[A-Za-z0-9_-]+\.patch$/.test(release.file))||!(/^[A-F0-9]{64}$/.test(release.sha256)))throw Error('Invalid static patch release');
 const url=new URL('./patches/'+release.file,import.meta.url);
 const response=await fetcher(url,{method:'GET',redirect:'error',cache:'no-store',credentials:'same-origin',mode:'same-origin'});
 if(!response.ok)throw Error(`Static patch unavailable: HTTP ${response.status}`);
 const declared=Number(response.headers.get('content-length'));
 if(declared>MAX_PATCH)throw Error('Static patch exceeds limit');
 if(!response.body)throw Error('Missing patch response body');
 const reader=response.body.getReader();let size=0;const parts=[];
 try{for(;;){const {done,value}=await reader.read();if(done)break;size+=value.byteLength;if(size>MAX_PATCH)throw Error('Static patch exceeds limit');parts.push(value);}}catch(e){await reader.cancel().catch(()=>{});throw e;}finally{reader.releaseLock();}
 const patch=new Blob(parts);await checkPatch(patch);
 const digest=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',await patch.arrayBuffer())),b=>b.toString(16).padStart(2,'0')).join('').toUpperCase();
 if(digest!==release.sha256)throw Error('Static patch SHA-256 mismatch');return patch;
}

const hash=/^[A-F0-9]{64}$/;
export function parseCatalog(raw){
 if(raw?.schema!==1||!Array.isArray(raw.releases)||!raw.releases.length||raw.releases.length>16)throw Error('Invalid static patch catalog');
 const keys=new Set(),files=new Set(),ids=new Set();
 return raw.releases.map(r=>{
   if(!r||typeof r.id!=='string'||!(/^[A-Za-z0-9_-]{1,40}$/.test(r.id))||
      r.gameId!=='GZ2E01'||r.region!=='USA'||r.bytes!==MAX_ISO||r.disc!==0||
      !Number.isInteger(r.revision)||r.revision<0||r.revision>255||
      typeof r.file!=='string'||!(/^[A-Za-z0-9_-]+\.patch$/.test(r.file))||
      ![r.sha256,r.sourceDol,r.outputDol].every(x=>typeof x==='string'&&hash.test(x))||r.sourceDol===r.outputDol)
     throw Error('Invalid or unsupported patch catalog release');
   const key=r.gameId+':'+r.disc+':'+r.revision;
   if(keys.has(key)||files.has(r.file)||ids.has(r.id))throw Error('Duplicate static patch catalog entry');
   keys.add(key);files.add(r.file);ids.add(r.id);return Object.freeze({...r});
 });
}
export async function loadCatalog(fetcher=fetch){return parseCatalog(JSON.parse(await fetchText(new URL('./patch-catalog.json',import.meta.url),fetcher)));}
export async function selectRelease(file,releases,{digest=dolDigest}={}){
 if(!(file instanceof Blob)||file.size!==MAX_ISO)throw Error('Select a full vanilla GameCube ISO');
 const h=new Uint8Array(await file.slice(0,0x20).arrayBuffer());
 const id=new TextDecoder().decode(h.subarray(0,6));
 if(new DataView(h.buffer).getUint32(0x1c)!==0xc2339f3d)throw Error('Invalid GameCube header');
 const release=releases.find(r=>r.gameId===id&&r.disc===h[6]&&r.revision===h[7]&&r.bytes===file.size);
 if(!release)throw Error('This game region or revision is not supported by the published patch catalog.');
 if(await digest(file)!==release.sourceDol)throw Error('Vanilla DOL does not match the selected static patch. Use the matching unmodified ISO.');
 return release;
}
