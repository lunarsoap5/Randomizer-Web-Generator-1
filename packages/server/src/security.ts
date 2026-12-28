import express, { Request, Response, NextFunction } from 'express';
import jwt from 'jsonwebtoken';
import { createHash, timingSafeEqual } from 'crypto';
import { getApiSecret, getJwtSecret } from './secret';
import { tokenOptions } from './util/jwt';

export function safeString(value: unknown, max: number, min = 1): value is string {
  return typeof value === 'string' && value.length >= min &&
    value.length <= max && !/[^A-Za-z0-9_-]/.test(value);
}
export function isSeedId(value: unknown): value is string {
  return safeString(value, 128) && value !== 'prototype' && !/^(con|prn|aux|nul|com[1-9]|lpt[1-9])$/i.test(value) &&
    !Object.prototype.hasOwnProperty.call(Object.prototype, value);
}
export function exactBody(body: unknown, required: string[], optional: string[] = []): boolean {
  if (!body || typeof body !== 'object' || Array.isArray(body)) return false;
  const keys = Object.keys(body);
  return required.every(k => keys.includes(k)) && keys.every(k => required.includes(k) || optional.includes(k));
}
export function deny(res: Response, status: number, message: string) {
  // Same envelope works with existing UI's generation error handler.
  return res.status(status).json({ error: { message } });
}
function invalidAuth(res: Response) {
  res.set('X-TPR-Auth-Invalid', '1');
  return deny(res, 403, 'Session invalid or expired. Refresh the page.');
}
export function auth(req: Request, res: Response, next: NextFunction) {
  const header = req.get('authorization');
  if (!header || header.length > 4096 || !header.startsWith('Bearer ')) return invalidAuth(res);
  const token = header.slice(7);
  if (!token || /\s/.test(token)) return invalidAuth(res);
  const hash = (s: string) => createHash('sha256').update(s).digest();
  if (timingSafeEqual(hash(token), hash(getApiSecret()))) {
    req.isService = true;
    req.userId = 'service';
    return next();
  }
  try {
    const data = jwt.verify(token, getJwtSecret(), {
      algorithms: ['HS256'], issuer: tokenOptions.issuer, audience: tokenOptions.audience
    });
    if (typeof data === 'string' || !safeString(data.uid, 22, 22) ||
        !Number.isSafeInteger(data.exp) || !Number.isSafeInteger(data.iat)) {
      return invalidAuth(res);
    }
    req.userId = data.uid;
    return next();
  } catch (_) { return invalidAuth(res); }
}

// Fixed window, bounded entries, no eviction of active entries to evade limits.
export class WindowLimit {
  private entries = new Map<string, { count: number; until: number }>();
  private sweepAt = 0;
  constructor(private limit: number, private windowMs = 60000, private capacity = 10000) {}
  take(key: string, now = Date.now()): number {
    if (now >= this.sweepAt) {
      this.entries.forEach((v, k) => { if (v.until <= now) this.entries.delete(k); });
      this.sweepAt = now + this.windowMs;
    }
    let entry = this.entries.get(key);
    if (!entry || entry.until <= now) {
      if (!entry && this.entries.size >= this.capacity) return Math.ceil(this.windowMs / 1000);
      entry = { count: 0, until: now + this.windowMs };
      this.entries.set(key, entry);
    }
    if (entry.count >= this.limit) return Math.max(1, Math.ceil((entry.until - now) / 1000));
    entry.count++;
    return 0;
  }
}
export function limitRequests(limit: WindowLimit, key: (req: Request) => string) {
  return (req: Request, res: Response, next: NextFunction) => {
    const retry = limit.take(key(req));
    if (retry) {
      res.set('Retry-After', String(retry));
      return deny(res, 429, 'Too many requests. Retry later.');
    }
    next();
  };
}
const ip = (req: Request) => req.ip || 'unknown';
const uid = (req: Request) => req.userId || 'unknown';
export const pageLimit = limitRequests(new WindowLimit(60), ip);
export const generateLimits = [
  limitRequests(new WindowLimit(20), ip), limitRequests(new WindowLimit(6), uid)
];
export const finalLimits = [
  limitRequests(new WindowLimit(30), ip), limitRequests(new WindowLimit(10), uid)
];
export function installApiSecurity(app: express.Express) {
  app.disable('x-powered-by');
  const proxy = process.env.TPRGEN_TRUST_PROXY;
  if (proxy) {
    const { isIP } = require('net');
    // Only explicit address/CIDR lists, not trust-all, hop counts or named aliases.
    const entries = proxy.split(',').map(s => s.trim());
    for (const entry of entries) {
      const parts = entry.split('/');
      const family = isIP(parts[0]);
      if (!family || parts.length > 2 || (parts.length === 2 &&
          (!/^\d+$/.test(parts[1]) || Number(parts[1]) > (family === 4 ? 32 : 128) ||
          Number(parts[1]) === 0))) throw new Error('Invalid TPRGEN_TRUST_PROXY address/CIDR.');
    }
    app.set('trust proxy', entries);
  }
  const configuredOrigin = process.env.TPRGEN_PUBLIC_ORIGIN;
  if (configuredOrigin && (new URL(configuredOrigin).origin !== configuredOrigin ||
      !/^https?:\/\//.test(configuredOrigin))) throw new Error('Invalid TPRGEN_PUBLIC_ORIGIN.');
  app.use('/api', (req: Request, res: Response, next: NextFunction) => {
    res.set('Cache-Control', 'private, no-store');
    res.set('X-Content-Type-Options', 'nosniff');
    next();
  }, limitRequests(new WindowLimit(240), ip), (req: Request, res: Response, next: NextFunction) => {
    const origin = req.get('origin');
    if (origin && origin !== (configuredOrigin || req.protocol + '://' + req.get('host')))
      return deny(res, 403, 'Forbidden');
    next();
  }, auth, limitRequests(new WindowLimit(120), uid), (req: Request, res: Response, next: NextFunction) => {
    if (req.method === 'POST' && !req.is('application/json')) return deny(res, 415, 'JSON required.');
    next();
  }, express.json({ limit: '32kb', strict: true, inflate: false }));
}
export function apiError(err: any, req: Request, res: Response, next: NextFunction) {
  if (res.headersSent) return next(err);
  if (err.status === 413) return deny(res, 413, 'Request too large.');
  if (err.status === 415) return deny(res, 415, 'Unsupported request encoding.');
  if (err.status === 400 || err instanceof URIError) return deny(res, 400, 'Malformed request.');
  return deny(res, 500, 'Internal server error.');
}
