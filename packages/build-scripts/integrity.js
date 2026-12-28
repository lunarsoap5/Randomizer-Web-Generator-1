const path = require('node:path');
const { spawnSync } = require('node:child_process');

const repo = path.resolve(__dirname, '../..');
const windows = process.platform === 'win32';
const args = process.argv.slice(2);
const result = spawnSync(windows ? 'py' : 'python3', [
    ...(windows ? ['-3'] : []),
    path.join(repo, 'tools/integrity/integrity.py'),
    '--repo-root', repo, ...args,
], { cwd: repo, stdio: 'inherit' });

if (result.error) {
    console.error(result.error.message);
}
process.exitCode = result.status ?? 1;
