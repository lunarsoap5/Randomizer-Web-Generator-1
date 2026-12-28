// Build and stage the browser ISO patcher without changing editable JS files.
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { spawnSync } = require('node:child_process');

const repo = path.resolve(__dirname, '../..');
const tools = path.join(repo, 'tools');
const site = path.join(repo, 'packages/client/js/iso-patcher');

function runPython(args) {
    const windows = process.platform === 'win32';
    const command = windows ? 'py' : 'python3';
    const commandArgs = windows ? ['-3', '-B', ...args] : ['-B', ...args];

    const result = spawnSync(command, commandArgs, {
        cwd: repo,
        stdio: 'inherit',
        shell: false,
    });

    if (result.error) {
        throw result.error;
    }

    if (result.status !== 0) {
        throw new Error(
            `${path.basename(args[0])} failed (${result.signal || result.status})`
        );
    }
}

function findFrameworks(directory, matches) {
    for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
        const fullPath = path.join(directory, entry.name);

        if (entry.isSymbolicLink()) {
            throw new Error(`Unexpected linked publish entry: ${fullPath}`);
        }

        if (entry.isDirectory()) {
            findFrameworks(fullPath, matches);
        } else if (
            entry.isFile() &&
            entry.name === 'dotnet.js' &&
            path.basename(directory) === '_framework'
        ) {
            matches.push(directory);
        }
    }
}

function build() {
    // locked.py requires a publish directory that does not already exist.
    const temp = fs.mkdtempSync(path.join(os.tmpdir(), 'tp-wasm-'));
    const publish = path.join(temp, 'publish');

    try {
        runPython([
            path.join(tools, 'integrity/locked.py'),
            '--repo-root',
            repo,
            'wasm-publish',
            '--output',
            publish,
        ]);

        const frameworks = [];
        findFrameworks(publish, frameworks);

        if (frameworks.length !== 1) {
            throw new Error('Expected exactly one published _framework/dotnet.js');
        }

        runPython([
            path.join(tools, 'wasm/stage.py'),
            '--framework',
            frameworks[0],
            '--assets',
            path.join(repo, 'mod_assets'),
            '--definitions',
            path.join(repo, 'IsoPatcher/patch_files'),
            '--patch-root',
            path.join(repo, 'patches'),
            '--upstream',
            path.join(tools, 'wasm/upstream'),
            '--site',
            site,
        ]);

        console.log(`WASM runtime ready at ${site}`);
    } finally {
        fs.rmSync(temp, { recursive: true, force: true });
    }
}

try {
    build();
} catch (error) {
    console.error(`WASM build failed: ${error.message}`);
    process.exitCode = 1;
}
