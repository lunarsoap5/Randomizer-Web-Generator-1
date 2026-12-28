import { Request, Response } from 'express';
import { createHash } from 'crypto';
import { deny, exactBody, isSeedId, safeString } from '../security';
import { completedSeedExists, runFinal } from '../finalProcess';
import { readSeedRecord, raceFlag } from '../racePolicy';
import { MAX_FRAME_BYTES, parseIsoDataFrame } from '../isoDataFrame';

// Explicit framework publication. Race delivery allows only the fixed
// reference seed and a cosmetics-only plan; public spoiler policy is unchanged.
const referenceSeed = Buffer.from('0001020304050607', 'hex');
export function apiResolvedIsoData(req: Request, res: Response) {
  const body = req.body;
  if (!exactBody(body, ['seedId', 'fileCreationSettings']) ||
      !isSeedId(body.seedId) || !safeString(body.fileCreationSettings, 8192))
    return deny(res, 400, 'Invalid seed request.');
  if (!completedSeedExists(body.seedId)) return deny(res, 404, 'Seed not available.');
  let race: boolean;
  try {
    race = raceFlag(readSeedRecord(body.seedId));
  } catch (_) { return deny(res, 404, 'Seed not available.'); }
  return runFinal(req, res, ['generate_resolved_iso_data', body.seedId, body.fileCreationSettings],
    MAX_FRAME_BYTES, stdout => {
      const data = parseIsoDataFrame(stdout);
      if (!data.patchesResolved) throw new Error('Resolved patch data required');
      if (race && (!data.seedBytes.equals(referenceSeed) || data.dzx.length !== 0 || data.bmg.length !== 0))
        throw new Error('Race reference frame contains non-reference data');
      res.set('Content-Type', 'application/octet-stream');
      res.set('X-Iso-Data-SHA256', createHash('sha256').update(stdout).digest('hex').toUpperCase());
      res.set('X-Seed-SHA256', createHash('sha256').update(data.seedBytes).digest('hex').toUpperCase());
      res.send(stdout);
    });
}
