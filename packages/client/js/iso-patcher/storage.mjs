// All production generation and cleanup operations use this origin-scoped Web Lock.
export const ROOT='tp-randomizer-production-v1';
export const LOCK='tp-randomizer-production-v1-exclusive';
export const MIB=1024*1024;
export const JOB=/^job-[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export const KNOWN_FILES=new Set(['vanilla.iso','gecko.patch','base.iso','scratch.bin','out.iso','in.iso']);
export const OPFS_UNAVAILABLE='Browser-local storage is unavailable. If you are using private browsing, please open the generator in a regular browser window and try again.';
export function storageAccessMessage(error){
 const name=error?.name;
 const text=String(error?.message??error);
 return ['SecurityError','NotAllowedError','UnknownError'].includes(name)
   || /SecurityError|NotAllowedError|Security error when calling GetDirectory|Browser-local storage is unavailable/i.test(text)
   ? OPFS_UNAVAILABLE : null;
}
// Actual access probe, not just feature detection. No folders/files are created.
export async function requireStorage(storage){
 if(typeof storage?.getDirectory!=='function')throw Error(OPFS_UNAVAILABLE);
 try{return await storage.getDirectory();}
 catch(e){const message=storageAccessMessage(e);if(message)throw Error(message,{cause:e});throw e;}
}
export async function requireLocalSupport(context=globalThis){
 if(!context.isSecureContext)throw Error('Local ISO generation requires HTTPS or localhost.');
 if(typeof context.navigator?.locks?.request!=='function')throw Error('This browser must support Web Locks for safe local ISO generation.');
 if(typeof context.crypto?.subtle?.digest!=='function')throw Error('This browser must support Web Crypto for ISO verification.');
 return requireStorage(context.navigator.storage);
}
export async function exclusive(locks,fn){
 if(!locks?.request)throw Error('This browser must support Web Locks for safe local ISO generation.');
 return locks.request(LOCK,{mode:'exclusive',ifAvailable:true},async lock=>{
   if(!lock)throw Error('Another tab is generating an ISO or retaining a download. Release it there, or close that tab before retrying.');
   return fn();
 });
}
async function parent(storage){
 const root=await requireStorage(storage);
 try{return await root.getDirectoryHandle(ROOT);}catch(e){if(e.name==='NotFoundError')return null;throw e;}
}
// Called only while holding LOCK. Unknown paths are never deleted.
export async function listJobs(storage){
 const dir=await parent(storage);if(!dir)return [];
 const jobs=[];
 for await(const [name,h] of dir.entries()){
   if(h.kind!=='directory'||!JOB.test(name))continue;
   let bytes=0,files=[],unknown=false;
   for await(const [fileName,item] of h.entries()){
     if(item.kind!=='file'||!KNOWN_FILES.has(fileName)){unknown=true;continue;}
     const size=(await item.getFile()).size;bytes+=size;files.push(fileName);
   }
   jobs.push({name,bytes,files,unknown});
 }
 return jobs;
}
export async function removeKnownJobs(storage,selected){
 const dir=await parent(storage);if(!dir)return;
 const current=await listJobs(storage);
 for(const name of selected){
   const job=current.find(j=>j.name===name);
   if(!JOB.test(name)||!job||job.unknown)throw Error('Refusing to delete an unknown or changed storage entry');
 }
 for(const name of selected)await dir.removeEntry(name,{recursive:true});
}
export function storageBudget(size,estimate={}){
 const required=2*size+256*MIB;
 const {quota,usage}=estimate;
 const available=Number.isFinite(quota)&&Number.isFinite(usage)&&quota>=0&&usage>=0?Math.max(0,quota-usage):null;
 return {required,available,ok:available===null||available>=required};
}
export async function preflight(storage,size){
 const jobs=await listJobs(storage);
 if(jobs.length)throw Error('Previous local ISO jobs remain. Use Manage local storage before generating.');
 let estimate={};try{estimate=await storage.estimate();}catch{}
 const budget=storageBudget(size,estimate);
 if(!budget.ok)throw Error('Insufficient estimated browser storage: '+Math.floor(budget.available/MIB)+' MiB available; approximately '+Math.ceil(budget.required/MIB)+' MiB required. Release old output or free disk space.');
 return budget;
}
export function quotaMessage(error){
 const text=String(error);
 return /QuotaExceededError|quota exceeded|NS_ERROR_DOM_QUOTA_REACHED|disk full|not enough space/i.test(text)
   ? 'Browser storage write failed. Release previous ISO output, check free disk space and retry. Browser quota estimates do not guarantee successful writes.'
   : null;
}

// Synchronous OPFS sessions run only in the dedicated worker. No network or whole-ISO buffers.
export const TRANSFER_SIZE = 1024 * 1024;

const records = new Map();
let nextId = 1;
let buffer;
function transferBuffer() {
  if (!buffer) {
    buffer = new Uint8Array(TRANSFER_SIZE);
  }
  return buffer;
}
const integer = (n, label) => {
  if (!Number.isSafeInteger(n) || n < 0) throw new RangeError(label);
  return n;
};
function record(id) {
  const r = records.get(id);
  if (!r) throw new Error('Invalid or closed OPFS handle: ' + id);
  return r;
}
function claimed(id) {
  const r = record(id);
  if (!r.claimed) throw new Error('OPFS handle not claimed');
  return r;
}
function writable(id) {
  const r = claimed(id);
  if (!r.writable) throw new Error('Read-only source');
  return r;
}
function bounds(offset, length) {
  integer(offset, 'offset'); integer(length, 'length'); integer(offset + length, 'end');
  if (length > TRANSFER_SIZE) throw new RangeError('Transfer exceeds 1 MiB');
}
function close(id) {
  const r = record(id);
  // If closing throws, keep the record for session cleanup to retry.
  r.access.close(); records.delete(id);
}
// .NET MemoryView exposes length, set and copyTo; typed-array support is for JS tests.
function copyOut(view, bytes) { view.set(bytes, 0); }
function copyIn(view, bytes) {
  if (view instanceof Uint8Array) bytes.set(view);
  else view.copyTo(bytes, 0);
}
export const imports = Object.freeze({
  claim(id) {
    const r = record(id);
    if (r.claimed) throw new Error('OPFS handle already claimed');
    r.claimed = true; return r.writable;
  },
  size(id) { return integer(claimed(id).access.getSize(), 'size'); },
  read(id, offset, view) {
    const r = claimed(id); bounds(offset, view.length);
    const bytes = transferBuffer().subarray(0, view.length);
    const n = r.access.read(bytes, { at: offset });
    if (!Number.isInteger(n) || n < 0 || n > bytes.length) throw new Error('Invalid read count');
    copyOut(view, bytes.subarray(0, n)); return n;
  },
  write(id, offset, view) {
    const r = writable(id); bounds(offset, view.length);
    const bytes = transferBuffer().subarray(0, view.length); copyIn(view, bytes);
    return r.access.write(bytes, { at: offset });
  },
  truncate(id, length) { writable(id).access.truncate(integer(length, 'length')); },
  flush(id) { writable(id).access.flush(); },
  close(id) { claimed(id); close(id); }
});
export function registerOpfsImports(runtime) { runtime.setModuleImports('tp-opfs', imports); }
function checkWorker() {
  if (typeof DedicatedWorkerGlobalScope === 'undefined' || !(globalThis instanceof DedicatedWorkerGlobalScope))
    throw new Error('OPFS storage requires a dedicated worker');
  if (!globalThis.isSecureContext || !navigator.storage?.getDirectory) throw new Error('OPFS requires a secure supported origin');
}

// Session state is private. Jobs have separate directory names, so tabs cannot overwrite one another.
// The selected File is never modified. Its contents are copied to an exclusive local handle in chunks.
export async function createSession(source, { onProgress = () => {}, signal, adoptedJob = null } = {}) {
  checkWorker();
  if (!adoptedJob && !(source instanceof Blob)) throw new TypeError('Expected a File or Blob');
  if (!adoptedJob) integer(source.size, 'source size');
  const root = await navigator.storage.getDirectory();
  const parent = await root.getDirectoryHandle(ROOT, { create: true });
  const name = adoptedJob ?? ('job-' + crypto.randomUUID());
  if (!/^job-[0-9a-f-]{36}$/i.test(name)) throw new Error('Invalid job name');
  const dir = await parent.getDirectoryHandle(name, { create: !adoptedJob });
  const inputName = adoptedJob ? 'base.iso' : 'in.iso';
  const ids = [];
  let outputHandle, finished = false, deleted = false, finishing = false;
  const ensure = () => { if (deleted || finished || finishing) throw new Error('Session no longer active'); };
  async function open(fileName, canWrite, existing = false) {
    if (!existing && adoptedJob) {
      try { await dir.getFileHandle(fileName); throw new Error("Stale file: " + fileName); } catch(e) { if(e.name !== "NotFoundError") throw e; }
    }
    const h = await dir.getFileHandle(fileName, { create: !existing });
    if (typeof h.createSyncAccessHandle !== 'function') throw new Error('Synchronous OPFS handles unavailable');
    const access = await h.createSyncAccessHandle();
    const id = nextId++;
    records.set(id, { access, writable: canWrite, claimed: false }); ids.push(id);
    if (!existing) access.truncate(0);
    return { id, handle: h, access };
  }
  function closeAll() {
    const errors = [];
    for (const id of ids) if (records.has(id)) {
      try { close(id); } catch (e) { errors.push(e); }
    }
    if (errors.length) throw new AggregateError(errors, 'Failed to close OPFS handles');
  }
  async function dispose() {
    if (deleted) return;
    if (finishing) throw new Error('Session is finishing');
    closeAll();
    await parent.removeEntry(name, { recursive: true }); deleted = true;
  }
  try {
    signal?.throwIfAborted();
    const input = await open(inputName, false, !!adoptedJob);
    if (!adoptedJob) {
    for (let offset = 0; offset < source.size;) {
      signal?.throwIfAborted();
      const chunk = new Uint8Array(await source.slice(offset, offset + TRANSFER_SIZE).arrayBuffer());
      signal?.throwIfAborted();
      let written = 0;
      while (written < chunk.length) {
        const n = input.access.write(chunk.subarray(written), { at: offset + written });
        if (!Number.isInteger(n) || n <= 0 || n > chunk.length - written) throw new Error('Stalled input copy');
        written += n;
      }
      offset += written; onProgress(offset, source.size);
    }
    input.access.flush();
    if (input.access.getSize() !== source.size) throw new Error('Input copy size mismatch');
    } else if (input.access.getSize() < 0x440) throw new Error('Invalid adopted base size');
    const scratch = await open('scratch.bin', true);
    const output = await open('out.iso', true); outputHandle = output.handle;
    signal?.throwIfAborted();
    return Object.freeze({
      name, sourceId: input.id, scratchId: scratch.id, outputId: output.id,
      // Host calls only after successful managed rebuild and audit. Managed code owns claimed handles.
      async finish(expectedSize) {
        ensure(); integer(expectedSize, 'expected output size');
        if (expectedSize === 0) throw new Error('Empty output cannot be published');
        finishing = true;
        try {
          if (ids.some(id => records.has(id))) throw new Error('Close all managed streams before publication');
          const file = await outputHandle.getFile();
          if (file.size !== expectedSize) throw new Error('Output size mismatch');
          await dir.removeEntry(inputName); await dir.removeEntry('scratch.bin');
          finished = true; return file;
        } finally { finishing = false; }
      },
      // Keep the output until download/consumer has finished; then remove the job directory.
      dispose
    });
  } catch (e) {
    try { await dispose(); } catch (cleanup) { throw new AggregateError([e, cleanup], 'OPFS setup and cleanup failed'); }
    throw e;
  }
}
