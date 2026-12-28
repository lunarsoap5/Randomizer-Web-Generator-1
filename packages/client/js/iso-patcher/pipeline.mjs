import {checkImage, dolDigest, MAX_ISO, loadAssets} from './assets.mjs';
import {MAX_FRAME_BYTES, resolvedInput, withSeed, verifySeed, sha256} from './iso-data.mjs';
import {createSession, ROOT} from './storage.mjs';

export async function removeJob(root,name){
 if(!/^job-[0-9a-f-]{36}$/i.test(name))throw Error('Invalid job name');
 const storage=await navigator.storage.getDirectory();
 try{const parent=await storage.getDirectoryHandle(root);await parent.removeEntry(name,{recursive:true});}catch(e){if(e.name!=='NotFoundError')throw e;}
}
export async function runGecko(dir,progress,release,makeWorker=()=>new Worker(new URL('./gecko-worker.mjs',import.meta.url),{type:'module'})){
 const worker=makeWorker();
 try{return await new Promise((resolve,reject)=>{
  let upstreamNotices=0;
  worker.onmessage=({data})=>{
   // Rust may post its own notifications on the worker's global channel.
   // Only the wrapper's explicit protocol can settle the job.
   if(data?.protocol!=='tp-gecko-9b-v1'){
    if(upstreamNotices++<3){
     const kind=typeof data==='string'?'string':data===null?'null':Array.isArray(data)?'array':typeof data==='object'?Object.keys(data).slice(0,8).join(', ').slice(0,160):typeof data;
     progress('GeckoPatcher','Upstream notification (non-terminal): '+kind,0,0);
    }
    return;
   }
   if(data.type==='progress'&&typeof data.progress==='string')progress('GeckoPatcher',data.progress,0,0);
   else if(data.type==='error'&&typeof data.error==='string')reject(Error('GeckoPatcher worker: '+data.error));
   else if(data.type==='report'&&data.report&&typeof data.report==='object')resolve(data.report);
   else reject(Error('Malformed Phase 9B GeckoPatcher control message'));
  };
  worker.onerror=e=>reject(Error(e.message||'GeckoPatcher worker failed'));
  worker.onmessageerror=()=>reject(Error('GeckoPatcher message failed'));
  worker.postMessage({dir,release});
 });}finally{worker.terminate();}
}
export async function prepareBase(file,{progress=()=>{},root,release,invoke=runGecko}={}){
 await checkImage({getFile:async()=>file});
 const storage=await navigator.storage.getDirectory(),parent=await storage.getDirectoryHandle(root,{create:true});
 const name='job-'+crypto.randomUUID();
 const dir=await parent.getDirectoryHandle(name,{create:true});
 const start=performance.now();
 try{
  const input=await dir.getFileHandle('vanilla.iso',{create:true});
  let copied=0;
  await file.stream().pipeThrough(new TransformStream({transform(chunk,controller){copied+=chunk.byteLength;controller.enqueue(chunk);if(copied===file.size||Math.floor(copied/(16*1024*1024))!==Math.floor((copied-chunk.byteLength)/(16*1024*1024)))progress('Import','Vanilla ISO',copied,file.size);}})).pipeTo(await input.createWritable());
  if(copied!==file.size||(await input.getFile()).size!==file.size)throw Error('Vanilla import size mismatch');
  const importedMs=performance.now()-start;
  const report=await invoke(dir,progress,release);
  const base=await dir.getFileHandle('base.iso');
  const access=await base.createSyncAccessHandle();access.close();
  const result=await checkImage(base);
  if(result.size!==report.bytes||await dolDigest(result)!==report.outputDol||report.sourceDol!==release.sourceDol||report.outputDol!==release.outputDol)throw Error('Invalid GeckoPatcher handoff report');
  await dir.removeEntry('vanilla.iso');
  return {name,report:{...report,importedMs,totalMs:performance.now()-start}};
 }catch(e){try{await removeJob(root,name);}catch(cleanup){throw new AggregateError([e,cleanup],'Base preparation cleanup failed: '+name);}throw e;}
}

// The caller owns the exclusive lock, verified Gecko base, and eventual
// output disposal. Test runtime supplies a separate small-capacity export.
// No network or storage session is opened until resolved mode is validated.
export async function runResolvedJob({host,frame,def,openSession,setAssets,expectedDol,
 capacity=MAX_ISO,invoke=(...args)=>host.RunResolved(...args),progress=()=>{}}){
 const input=resolvedInput(frame);
 if(!/^[A-F0-9]{64}$/.test(expectedDol))throw Error('Missing verified base DOL digest');
 let session,assets;
 try{
  const names=JSON.parse(host.RequiredAssets(def.manifest));
  if(!Array.isArray(names)||!names.includes('seed.bin'))throw Error('Missing seed.bin manifest entry');
  assets=await loadAssets(names,withSeed(def.load,input.seed),(name,i,n)=>progress('Assets',name,i,n));
  setAssets(assets);
  session=await openSession();
  progress('Generate','Applying resolved resource edits',0,0);
  const result=JSON.parse(invoke(session.sourceId,session.scratchId,session.outputId,
    def.dzx,def.bmg,def.manifest,input.cosmetics,input.dzx,input.bmg,capacity));
  if(result.bytes!==capacity||result.encodeCalls!==0||result.gameId!=='GZ2E99'||result.audited!==true||
     !Number.isSafeInteger(result.operations)||result.operations<1||
     !Array.isArray(result.stageNames)||new Set(result.stageNames).size!==result.stages||
     result.stages<5||result.stages>8)throw Error('Unexpected resolved generation report');
  progress('Publish','Verifying DOL and embedded seed',0,0);
  const file=await session.finish(result.bytes);
  await checkImage({getFile:async()=>file},'GZ2E99');
  if(await dolDigest(file)!==expectedDol)throw Error('Final DOL differs from verified base');
  const seed=await verifySeed(file,input.seed);
  if(seed.sha256!==await sha256(input.seed))throw Error('Seed digest mismatch');
  return {session,file,result:{...result,seed}};
 }catch(e){
  if(session)try{await session.dispose();}catch(cleanup){throw new AggregateError([e,cleanup],'Generation and cleanup failed');}
  throw e;
 }finally{assets?.clear();setAssets(new Map());}
}

// Caller holds ROOT's exclusive lock and has selected a catalog release.
// Keep the production pipeline's ownership and handoff semantics.
export async function runResolvedPipeline({host,file,frame,def,release,setAssets,progress=()=>{},
 verifyBase=async()=>{},verifyOutput=async()=>{},initializeManaged=null,
 prepare=prepareBase,remove=removeJob,open=createSession,run=runResolvedJob}){
 if(!(frame instanceof Uint8Array)||frame.length>MAX_FRAME_BYTES)throw Error('Invalid ISO data frame');
 const snapshot=new Uint8Array(frame);
 resolvedInput(snapshot); // Reject incomplete or malformed data before Gecko/import.
 let base,job;
 try{
  base=await prepare(file,{progress,root:ROOT,release});
  // Hash/validate the base before loading managed WASM.
  await verifyBase(base);
  if(initializeManaged){({host,def}=await initializeManaged());}
  progress('Handoff','Opening verified Gecko base directly',0,0);
  job=await run({host,frame:snapshot,def,setAssets,expectedDol:release.outputDol,
    openSession:()=>open(null,{adoptedJob:base.name}),progress});
  await verifyOutput(job);
  return {session:job.session,file:job.file,result:{...job.result,gecko:base.report,
    releaseId:release.id,intermediateCopiedBytes:0}};
 }catch(e){
  // runResolvedJob disposes incomplete sessions; also own the Gecko job when
  // a failure occurs BEFORE it opens a session or AFTER verification returns.
  const failures=[e];
  if(job)try{await job.session.dispose();}catch(cleanup){failures.push(cleanup);}
  if(base)try{await remove(ROOT,base.name);}catch(cleanup){failures.push(cleanup);}
  if(failures.length>1)throw new AggregateError(failures,'Resolved pipeline cleanup failed');
  throw e;
 }
}
