import jwt from 'jsonwebtoken';
import { getJwtSecret } from 'src/secret';
import { genUserId } from './genId';

export const tokenOptions = { issuer: 'tpr-generator', audience: 'tpr-browser' };

function genUserJwt(): string {
  const token = jwt.sign(
    {
      uid: genUserId(),
    },
    getJwtSecret(),
    { ...tokenOptions, algorithm: 'HS256', expiresIn: '7d' }
  );

  return token;
}

export { genUserJwt };
