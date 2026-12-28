import { Request, Response } from 'express';
import { execFile } from 'child_process';
import { generatorExePath, resolveOutputPath } from './config';
import { generatorEnvironment } from './secret';
import { readSeedRecord } from './racePolicy';
import { deny, isSeedId } from './security';
import { hasPendingSeed } from './generationQueues';

const active = new Set<string>();
export function completedSeedExists(id: string): boolean {
  if (!isSeedId(id) || hasPendingSeed(id)) return false;
  try { readSeedRecord(id); return true; }
  catch (_) { return false; }
}
export function runFinal(req: Request, res: Response, args: string[], maxBuffer: number,
                         onOutput: (stdout: Buffer) => void) {
  if (args.length !== 3 || !['generate_iso_seed_bytes', 'generate_iso_data', 'generate_resolved_iso_data'].includes(args[0]) ||
      !isSeedId(args[1])) return deny(res, 400, 'Invalid final request.');
  const uid = req.userId;
  if (!uid) return deny(res, 403, 'Forbidden');
  if (active.size >= 2 || active.has(uid)) {
    res.set('Retry-After', '5');
    return deny(res, 503, 'Seed generator busy; retry later.');
  }
  active.add(uid);
  try {
    const child = execFile(generatorExePath, args,
      { env: { ...generatorEnvironment(), TPRGEN_EXPECTED_OUTPUT_ROOT: resolveOutputPath() }, encoding: 'buffer', timeout: 120000, maxBuffer, shell: false, killSignal: 'SIGKILL' },
      (error, stdout, stderr) => {
    for (const line of stderr.toString().split(/\r?\n/)) {
        if (line.startsWith('[ISO-DEBUG]')) {
            console.log(line);
        }
    }
        active.delete(uid);
        if (res.destroyed || res.writableEnded) return;
        if (error) return deny(res, 500, 'Seed generation failed.');
        try { onOutput(stdout); }
        catch (_) { deny(res, 500, 'Invalid seed generator output.'); }
      });
    res.once('close', () => { if (!res.writableEnded) child.kill('SIGKILL'); });
  } catch (_) {
    active.delete(uid);
    return deny(res, 500, 'Seed generation failed.');
  }
}
