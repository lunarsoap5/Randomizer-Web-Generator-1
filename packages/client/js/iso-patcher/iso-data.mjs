// TPRISO01 frame parser shared with the Phase 11A wire contract. Refuses preview by default.
export const MAX_FRAME_BYTES = 32 + 76 * 1024 * 1024;
export const MAX_SEED = 64 * 1024 * 1024;
const MAX_JSON = 4 * 1024 * 1024;
const decoder = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true });
function decodeArray(bytes) {
    const str = decoder.decode(bytes);
    let depth = 0, quoted = false, escaped = false;
    for (const ch of str) {
        if (quoted) {
            if (escaped) escaped = false;
            else if (ch === '\\') escaped = true;
            else if (ch === '"') quoted = false;
        } else if (ch === '"') quoted = true;
        else if (ch === '[' || ch === '{') {
            if (++depth > 64) throw new Error('JSON nesting limit');
        } else if (ch === ']' || ch === '}') depth--;
    }
    const data = JSON.parse(str);
    if (!Array.isArray(data) || data.some(x => !x || typeof x !== 'object' || Array.isArray(x)))
        throw new Error('Expected patch object array');
    return data;
}
export function parseIsoDataFrame(bytes, { allowPreview = false } = {}) {
    if (!(bytes instanceof Uint8Array) || bytes.length < 32 || bytes.length > MAX_FRAME_BYTES ||
        decoder.decode(bytes.subarray(0,8)) !== 'TPRISO01') throw new Error('Invalid ISO data header');
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    if (view.getUint32(8) !== 1) throw new Error('Unsupported schema');
    const mode = view.getUint32(12);
    if (mode !== 0 && mode !== 1) throw new Error('Invalid patch mode');
    const lengths = [16,20,24,28].map(i => view.getUint32(i));
    if (!lengths[0] || lengths[0] > MAX_SEED ||
        lengths.slice(1).some(n => n < 2 || n > MAX_JSON) ||
        lengths.reduce((a,b) => a+b,32) !== bytes.length) throw new Error('Invalid ISO data lengths');
    let offset = 32;
    const parts = lengths.map(n => { const part = bytes.subarray(offset, offset+n); offset += n; return part; });
    if (mode === 0 && parts.slice(1).some(p => p.length !== 2 || p[0] !== 91 || p[1] !== 93))
        throw new Error('Preview requires canonical empty arrays');
    if (mode === 0 && !allowPreview) throw new Error('Complete patch data required');
    return { schemaVersion: 1, patchesResolved: mode === 1, seedBytes: parts[0],
        cosmetics: decodeArray(parts[1]), dzx: decodeArray(parts[2]), bmg: decodeArray(parts[3]) };
}
export async function sha256(bytes) {
    return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),
        b => b.toString(16).padStart(2,'0')).join('').toUpperCase();
}
export async function readIsoDataResponse(response, options) {
    if (!response.ok || response.redirected ||
        response.headers.get('content-type')?.split(';')[0].trim() !== 'application/octet-stream')
        throw new Error('Invalid ISO data response');
    const rawLength = response.headers.get('content-length');
    const length = Number(rawLength);
    const hash = response.headers.get('x-iso-data-sha256');
    const seedHash = response.headers.get('x-seed-sha256');
    if (!rawLength || !/^\d+$/.test(rawLength) || !Number.isSafeInteger(length) ||
        length < 39 || length > MAX_FRAME_BYTES || !/^[0-9A-F]{64}$/.test(hash || '') ||
        !/^[0-9A-F]{64}$/.test(seedHash || '') || !response.body)
        throw new Error('Invalid response metadata');
    const bytes = new Uint8Array(length);
    const reader = response.body.getReader();
    let offset = 0;
    try {
        while (true) {
            const {value,done} = await reader.read();
            if (done) break;
            if (value.length > length-offset) throw new Error('Excess response data');
            bytes.set(value,offset); offset += value.length;
        }
        if (offset !== length) throw new Error('Truncated response');
    } catch (e) {
        await reader.cancel().catch(() => {});
        throw e;
    } finally { reader.releaseLock(); }
    if (await sha256(bytes) !== hash) throw new Error('ISO data digest mismatch');
    const result = parseIsoDataFrame(bytes, options);
    if (await sha256(result.seedBytes) !== seedHash) throw new Error('Seed digest mismatch');
    return { ...result, frame: bytes, frameSha256: hash, seedSha256: seedHash };
}

// Opaque, already-generated seed payload. Never interpret settings or expose secrets here.
export const SEED_NAME='seed.bin';

function checked(bytes){if(!(bytes instanceof Uint8Array)||!bytes.length||bytes.length>MAX_SEED)throw Error('Missing, empty or oversized seed.bin');return bytes;}
// Snapshot only the actual view, not the entire backing buffer. No file or network input.

export function withSeed(load,seed){checked(seed);return async(name,limit)=>{if(name!==SEED_NAME)return load(name,limit);if(seed.length>limit)throw Error('Seed exceeds asset budget');return seed;};}
// Independent bounded FST lookup. No full ISO buffer. Reject ambiguous paths and malformed entries.
export async function verifySeed(file,expected){
 checked(expected);const read=async(o,n)=>{if(!Number.isSafeInteger(o)||!Number.isSafeInteger(n)||o<0||n<0||o+n>file.size)throw Error('Invalid ISO extent');const b=await file.slice(o,o+n).arrayBuffer();if(b.byteLength!==n)throw Error('Short ISO read');return new DataView(b);};
 const h=await read(0,0x440);const offset=h.getUint32(0x424),len=h.getUint32(0x428),cap=h.getUint32(0x42c);
 if(offset<0x440||len<12||len>16*1024*1024||cap<len||offset+cap>file.size)throw Error('Invalid FST extent');
 const fst=await read(offset,len),count=fst.getUint32(8);if(fst.getUint32(0)!==0x01000000||count<1||count>Math.floor(len/12))throw Error('Invalid FST root');
 const stack=[{path:'',end:count,index:0}],paths=new Set();let match=null;
 for(let i=1;i<count;i++){while(stack.length&&i>=stack.at(-1).end)stack.pop();const parent=stack.at(-1);if(!parent)throw Error('Invalid FST nesting');const word=fst.getUint32(i*12),type=word>>>24,a=fst.getUint32(i*12+4),b=fst.getUint32(i*12+8);let p=count*12+(word&0xffffff),name='';while(p<len&&fst.getUint8(p)!==0)name+=String.fromCharCode(fst.getUint8(p++));if(p>=len||!name||name==='.'||name==='..'||/[\\/]/.test(name)||type>1)throw Error('Invalid FST entry');const path=parent.path?parent.path+'/'+name:name;if(paths.has(path))throw Error('Duplicate FST path');paths.add(path);
  if(type){if(a!==parent.index||b<=i||b>parent.end)throw Error('Invalid FST directory');stack.push({path,end:b,index:i});}else{if(a+b>file.size)throw Error('Invalid FST file extent');if(path==='mod/seed.bin')match={offset:a,length:b};}}
 if(!match||match.length!==expected.length)throw Error('Final mod/seed.bin missing or wrong length');const actual=new Uint8Array((await read(match.offset,match.length)).buffer);for(let i=0;i<actual.length;i++)if(actual[i]!==expected[i])throw Error('Final mod/seed.bin byte mismatch');return {bytes:actual.length,sha256:await sha256(actual)};
}

// No allowPreview option. Copy before any await, preserving the seed and JSON
// exactly as the generator supplied them (including number spellings).
export function resolvedInput(frame){
 if(!(frame instanceof Uint8Array)||frame.length>MAX_FRAME_BYTES)throw Error('Invalid ISO data frame');
 const bytes=new Uint8Array(frame), parsed=parseIsoDataFrame(bytes);
 const v=new DataView(bytes.buffer), decoder=new TextDecoder('utf-8',{fatal:true,ignoreBOM:true});
 let offset=32+parsed.seedBytes.length;
 const sections=[20,24,28].map(i=>{const n=v.getUint32(i);const s=decoder.decode(bytes.subarray(offset,offset+n));offset+=n;return s;});
 return {seed:parsed.seedBytes,cosmetics:sections[0],dzx:sections[1],bmg:sections[2]};
}

const safe=/^[A-Za-z0-9_-]+$/,hash=/^[A-F0-9]{64}$/;
export async function requestResolvedData(fetcher,seedId,fileCreationSettings){
 if(typeof seedId!=='string'||seedId.length>128||!safe.test(seedId)||
    typeof fileCreationSettings!=='string'||fileCreationSettings.length>8192||!safe.test(fileCreationSettings))
   throw Error('Invalid seed id or file creation settings');
 const response=await fetcher('/api/final/resolved-iso-data',{
  method:'POST',headers:{Accept:'application/octet-stream','Content-Type':'application/json'},
  body:JSON.stringify({seedId,fileCreationSettings}),cache:'no-store',redirect:'error',
  credentials:'same-origin',mode:'same-origin',signal:AbortSignal.timeout(130000)
 });
 if(!response.ok){
  if(response.status===500)throw Error('ISO patch data generation failed (HTTP 500). No ISO was imported.');
  throw Error('Resolved ISO data request failed (HTTP '+response.status+'). No ISO was imported.');
 }
 const data=await readIsoDataResponse(response); // never allow preview
 return {frame:data.frame,frameSha256:data.frameSha256,seedSha256:data.seedSha256};
}
// Validate again in the worker before any ISO import or Gecko execution.
// Bind the exact original bytes, not JSON reserialization or a caller's
// standalone seed array. Both digests are checked against the received frame.
export async function verifiedWorkerInput(data){
 if(!(data.file instanceof Blob)||!(data.frame instanceof Uint8Array)||
    data.frame.length>MAX_FRAME_BYTES||typeof data.frameSha256!=='string'||typeof data.seedSha256!=='string'||!hash.test(data.frameSha256)||!hash.test(data.seedSha256))
   throw Error('Invalid resolved generation request');
 const frame=new Uint8Array(data.frame);
 const input=resolvedInput(frame);
 const frameSha256=await sha256(frame),seedSha256=await sha256(input.seed);
 if(frameSha256!==data.frameSha256||seedSha256!==data.seedSha256)throw Error('Resolved request digest mismatch');
 return {file:data.file,frame,frameSha256,seedSha256};
}
