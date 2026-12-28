import express from 'express';
import { addToFastQueue } from 'src/generationQueues';
import { normalizeStringToMax128Bytes } from 'src/util/string';

import { deny, exactBody, safeString } from '../../security';

function apiSeedGenerate(req: express.Request, res: express.Response) {
  const { userId } = req;
  if (!userId) return deny(res, 403, 'Forbidden');
  if (!exactBody(req.body, ['settingsString', 'isRaceSeed'], ['seed', 'requesterHash']))
    return deny(res, 400, 'Malformed request.');
  const { settingsString, seed, isRaceSeed, requesterHash } = req.body;
  if (!safeString(settingsString, 8192) || typeof isRaceSeed !== 'boolean' ||
      (seed !== undefined && (typeof seed !== 'string' || Buffer.byteLength(seed) > 1024 || /[\x00-\x1f\x7f]/.test(seed))) ||
      (requesterHash != null && !safeString(requesterHash, 11, 11)))
    return deny(res, 400, 'Malformed request.');

  const seedStr = seed ? normalizeStringToMax128Bytes(seed) : '';

  const {
    success,
    seedId,
    requesterHash: newRequesterHash,
    canCancel,
    busy,
  } = addToFastQueue(
    userId,
    {
      settingsString,
      seed: seedStr,
      isRaceSeed,
    },
    req.body.requesterHash
  );

  if (busy) {
    res.set('Retry-After', '10');
    return deny(res, 503, 'Generation queue full; retry later.');
  }
  if (success) {
    res.send({
      data: {
        seedId,
        requesterHash: newRequesterHash,
      },
    });
  } else {
    res.send({
      error: {
        seedId,
        canCancel,
      },
    });
  }
}

export default apiSeedGenerate;
