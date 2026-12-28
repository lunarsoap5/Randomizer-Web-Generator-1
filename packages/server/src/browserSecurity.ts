import { Request, Response, NextFunction } from 'express';

// Only these two standalone worker contexts may execute runtime-generated JS.
// The document policy never permits unsafe-eval, even on completed seed pages.
const runtimeWorkers = new Set([
    '/js/iso-patcher/worker.mjs',
    '/js/iso-patcher/gecko-worker.mjs'
]);
export function browserPolicy(path: string): string {
  const worker = runtimeWorkers.has(path);

  const homePage = path === '/';
  const seedPage = /^\/s\/[^/]+\/?$/i.test(path);

  let scriptSrc = "script-src 'self'";
  let styleSrc = "style-src 'self' 'unsafe-inline'";
  let fontSrc = "font-src 'self'";

  // WASM runtime requirements.
  if (worker) {
    scriptSrc += " 'unsafe-eval'";
  }

  // Select2 is only used on the generator homepage.
  if (homePage) {
    scriptSrc +=
      " https://cdn.jsdelivr.net/npm/select2@4.1.0-rc.0/dist/js/select2.min.js";

    styleSrc +=
      " https://cdn.jsdelivr.net/npm/select2@4.1.0-rc.0/dist/css/select2.min.css";
  }

  // Font Awesome is used on both pages.
  if (homePage || seedPage) {
    styleSrc +=
      " https://cdnjs.cloudflare.com/ajax/libs/font-awesome/4.7.0/css/font-awesome.min.css";

    fontSrc +=
      " https://cdnjs.cloudflare.com/ajax/libs/font-awesome/4.7.0/fonts/";
  }

  return [
    "default-src 'none'",
    scriptSrc,
    "script-src-attr 'none'",
    styleSrc,
    "img-src 'self' data: blob:",
    fontSrc,
    "connect-src 'self'",
    "worker-src 'self'",
    "object-src 'none'",
    "base-uri 'none'",
    "frame-src 'none'",
    "frame-ancestors 'none'",
    "form-action 'self'",
  ].join('; ');
}
export function browserSecurity(req: Request, res: Response, next: NextFunction) {
  res.set({
    'Content-Security-Policy': browserPolicy(req.path),
    'X-Content-Type-Options': 'nosniff',
    'X-Frame-Options': 'DENY',
    'Referrer-Policy': 'same-origin',
    'Cross-Origin-Resource-Policy': 'same-origin',
    'Cross-Origin-Opener-Policy': 'same-origin',
    'Permissions-Policy': 'camera=(), microphone=(), geolocation=(), payment=(), usb=()',
  });
  // No HSTS on localhost; TLS/HSTS belongs to the public reverse proxy, Phase 10E.5.
  next();
}
