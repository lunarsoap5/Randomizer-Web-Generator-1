import fs from 'fs-extra';
import { randomBytes } from 'crypto';

let jwtSecret: string = '';
let apiSecret: string = '';
let seedHashSecret: string = '';

export function validateSecrets(jwt: string, api: string, race: string) {
  const values = [jwt, api, race];
  if (values.some(value => Buffer.byteLength(value, 'utf8') < 32 || value !== value.trim() || /[\x00-\x1f\x7f]/.test(value)) || new Set(values).size !== 3)
    throw new Error('JWT, API and race secrets must be distinct and at least 32 bytes.');
}

function initSecrets(): void {
  if (process.env.NODE_ENV === 'production') {
    jwtSecret = fs.readFileSync('/run/secrets/jwt_secret', 'utf8').trim();
    apiSecret = fs.readFileSync('/run/secrets/api_secret', 'utf8').trim();
    seedHashSecret = fs.readFileSync('/run/secrets/seedhash_secret', 'utf8').trim();
  } else {
    jwtSecret = process.env.TPRGEN_DEV_JWT_SECRET ?? randomBytes(32).toString('hex');
    apiSecret = process.env.TPRGEN_DEV_API_SECRET ?? randomBytes(32).toString('hex');
    seedHashSecret = process.env.TPRGEN_DEV_SEEDHASH_SECRET ?? randomBytes(32).toString('hex');
  }
  validateSecrets(jwtSecret, apiSecret, seedHashSecret);
}

function getJwtSecret(): string {
  if (!jwtSecret) {
    throw new Error('Invalid configuration');
  }
  return jwtSecret;
}

function getApiSecret(): string {
  if (!apiSecret) {
    throw new Error('Invalid configuration');
  }
  return apiSecret;
}

// Child processes do not need HTTP credentials. Production race keys stay in
// the mounted secret; only the development race-generation/contract check gets a value.
export function generatorEnvironment(needsRaceSecret = false): NodeJS.ProcessEnv {
  if (!seedHashSecret) throw new Error('Invalid configuration');
  const env: NodeJS.ProcessEnv = {};
  const excluded = new Set(['TPRGEN_DEV_JWT_SECRET', 'TPRGEN_DEV_API_SECRET',
    'TPRGEN_DEV_SEEDHASH_SECRET', 'TPRGEN_ENV', 'TPRGEN_EXPECTED_OUTPUT_ROOT']);
  for (const [key, value] of Object.entries(process.env)) {
    if (!excluded.has(key.toUpperCase())) env[key] = value;
  }
  env.TPRGEN_ENV = process.env.NODE_ENV === 'production' ? 'production' : 'development';
  if (needsRaceSecret && env.TPRGEN_ENV !== 'production')
    env.TPRGEN_DEV_SEEDHASH_SECRET = seedHashSecret;
  return env;
}

export { initSecrets, getJwtSecret, getApiSecret };
