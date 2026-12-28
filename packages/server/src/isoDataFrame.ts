import { TextDecoder } from 'util';

export const HEADER_BYTES = 32;
export const MAX_SEED_BYTES = 64 * 1024 * 1024;
export const MAX_JSON_BYTES = 4 * 1024 * 1024;
export const MAX_FRAME_BYTES = HEADER_BYTES + MAX_SEED_BYTES + 3 * MAX_JSON_BYTES;
const MAGIC = Buffer.from('TPRISO01', 'ascii');

export interface IsoGenerationData {
  schemaVersion: 1;
  patchesResolved: boolean;
  seedBytes: Buffer;
  cosmetics: object[];
  dzx: object[];
  bmg: object[];
}

// Structural contract only. No patch operation is executed here.
function decodeArray(bytes: Buffer): object[] {
  const str = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true }).decode(bytes);
  // Match System.Text.Json's depth bound, ignoring delimiters in strings.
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
  const value = JSON.parse(str);
  if (!Array.isArray(value) || value.some(x => !x || typeof x !== 'object' || Array.isArray(x)))
    throw new Error('Expected patch object array');
  return value;
}

export function parseIsoDataFrame(frame: Buffer): IsoGenerationData {
  if (frame.length < HEADER_BYTES || frame.length > MAX_FRAME_BYTES ||
      !frame.subarray(0, 8).equals(MAGIC) || frame.readUInt32BE(8) !== 1)
    throw new Error('Invalid ISO data header');
  const mode = frame.readUInt32BE(12);
  if (mode !== 0 && mode !== 1) throw new Error('Invalid patch mode');
  const lengths = [16, 20, 24, 28].map(offset => frame.readUInt32BE(offset));
  if (lengths[0] < 1 || lengths[0] > MAX_SEED_BYTES ||
      lengths.slice(1).some(n => n < 2 || n > MAX_JSON_BYTES) ||
      lengths.reduce((a, b) => a + b, HEADER_BYTES) !== frame.length)
    throw new Error('Invalid ISO data lengths');
  let offset = HEADER_BYTES;
  const parts = lengths.map(n => { const result = frame.subarray(offset, offset + n); offset += n; return result; });
  if (mode === 0 && parts.slice(1).some(p => !p.equals(Buffer.from('[]'))))
    throw new Error('Preview requires canonical empty arrays');
  return { schemaVersion: 1, patchesResolved: mode === 1, seedBytes: parts[0],
    cosmetics: decodeArray(parts[1]), dzx: decodeArray(parts[2]), bmg: decodeArray(parts[3]) };
}
