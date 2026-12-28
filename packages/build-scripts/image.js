const fs = require('node:fs');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const repo = path.resolve(__dirname, '../..');
require('dotenv').config({ path: path.join(repo, '.env') });

function run(program, args, capture = false) {
    const result = spawnSync(program, args, {
        cwd: repo,
        encoding: 'utf8',
        stdio: capture ? ['ignore', 'pipe', 'inherit'] : 'inherit',
    });

    if (result.error) {
        throw result.error;
    }

    if (result.status !== 0) {
        throw new Error(`${program} ${args[0]} failed (exit ${result.status})`);
    }

    return capture ? result.stdout.trim() : '';
}

try {
    const version = process.env.IMAGE_VERSION;
    if (!/^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$/.test(version || '')) {
        throw new Error('Set a valid IMAGE_VERSION in .env or the shell');
    }

    if (fs.existsSync(path.join(repo, 'Dockerfile.dockerignore'))) {
        throw new Error('Review overriding Dockerfile.dockerignore before building');
    }

    process.env.GIT_COMMIT = run('git', ['rev-parse', '--short=12', 'HEAD'], true);
    const dirty = run('git', ['status', '--porcelain'], true);
    if (dirty) {
        console.warn('Building a dirty checkout; GIT_COMMIT identifies the base commit only.');
    }

    const platform = process.env.TPR_PLATFORM || 'linux/amd64';
    if (!['linux/amd64', 'linux/arm64'].includes(platform)) {
        throw new Error('Unsupported TPR_PLATFORM');
    }

    run('docker', ['compose', '-f', 'docker-compose.build.yml', 'build', '--pull']);
    const tag = `tpr-generator:${version}`;
    const id = run('docker', ['image', 'inspect', '--format', '{{.Id}}', tag], true);
    run('docker', [
        'run', '--rm', '--entrypoint', '/usr/local/bin/node', id,
        '/usr/share/tprgen/runtime-probe.cjs',
    ]);
    console.log(`Built and probed ${tag} (${id})`);
} catch (error) {
    console.error(error.message);
    process.exitCode = 1;
}
