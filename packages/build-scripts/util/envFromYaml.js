const fs = require('node:fs');
const path = require('node:path');
const crypto = require('node:crypto');
const YAML = require('yaml');

// Resolve the three explicit stack secret paths and content-versioned names.
// Never print key contents. Existing secret files are never modified.
function envFromYaml(yamlPath) {
    const root = path.dirname(yamlPath);
    const external = process.env.TPR_SECRET_DIR;
    const directory = external ? path.resolve(external) : path.join(root, 'secrets');
    const names = [
        ['jwt_secret', 'jwtSecret.txt', 'TPR_JWT_FILE', 'JWT_SECRET_HASH'],
        ['seedhash_secret', 'seedHashSecret.txt', 'TPR_SEEDHASH_FILE', 'SEEDHASH_SECRET_HASH'],
        ['api_secret', 'apiSecret.txt', 'TPR_API_FILE', 'API_SECRET_HASH'],
    ];

    const { secrets } = YAML.parse(fs.readFileSync(yamlPath, 'utf8'));
    const values = new Set();

    for (const [name, legacy, fileVar, hashVar] of names) {
        const entry = secrets[name];
        if (!entry || !entry.file.includes(fileVar) || !entry.name.includes(hashVar)) {
            throw new Error(`Unexpected stack secret definition: ${name}`);
        }

        const file = path.join(directory, external ? name : legacy);
        const stat = fs.lstatSync(file);
        if (!stat.isFile() || stat.isSymbolicLink() || stat.size > 4096) {
            throw new Error(`Invalid secret file: ${name}`);
        }

        const bytes = fs.readFileSync(file);
        const text = bytes.toString('utf8').trim();

        if (Buffer.byteLength(text) < 32 || values.has(text)) {
            throw new Error('Secrets must be distinct and at least 32 bytes');
        }

        values.add(text);
        process.env[fileVar] = file;
        process.env[hashVar] = crypto.createHash('sha256').update(bytes).digest('hex').slice(0, 16);
    }
}

module.exports = envFromYaml;
