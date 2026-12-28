const path = require('node:path');
const { spawnSync } = require('node:child_process');
const envFromYaml = require('./util/envFromYaml');

const repo = path.resolve(__dirname, '../..');
require('dotenv').config({ path: path.join(repo, '.env') });

const stack = process.env.TPR_STACK_NAME || 'demo';
const service = `${stack}_tpr-generator`;
function sleep(ms) {
    return new Promise(resolve => { setTimeout(resolve, ms); });
}

function docker(args, capture = false) {
    const result = spawnSync('docker', args, {
        cwd: repo,
        encoding: 'utf8',
        stdio: capture ? ['ignore', 'pipe', 'inherit'] : 'inherit',
        timeout: 120000,
    });
    if (result.error) {
        throw result.error;
    }
    if (result.status !== 0) {
        throw new Error(`docker ${args[0]} ${args[1] || ''} failed (exit ${result.status})`);
    }
    return capture ? result.stdout.trim() : '';
}

function inspect(kind, name) {
    return JSON.parse(docker([kind, 'inspect', name], true))[0];
}

function exists(kind, name) {
    const names = docker([kind, 'ls', '--format', '{{.Name}}'], true).split(/\r?\n/);
    return names.includes(name);
}

function requireManager() {
    const state = JSON.parse(docker(['info', '--format', '{{json .Swarm}}'], true));
    if (state.LocalNodeState !== 'active' || !state.ControlAvailable || state.Nodes !== 1) {
        throw new Error('This deployment requires a single-node Swarm manager');
    }
    return state.NodeID;
}

async function waitForStop() {
    for (let i = 0; i < 60; i++) {
        const tasks = docker(['ps', '-q', '--filter', `label=com.docker.swarm.service.name=${service}`], true);
        if (!tasks) {
            return;
        }
        await sleep(1000);
    }
    throw new Error('Service task has not stopped; do not reuse its data volume yet');
}

async function down() {
    // Stop only the named app, never the entire Docker daemon or a volume.
    if (exists('service', service)) {
        docker(['service', 'rm', service]);
    }
    await waitForStop();
    // Keep data and keys for subsequent deployment.
    console.log(`Stopped ${service}; data volume and secrets retained.`);
}

async function healthyTask(imageId) {
    for (let i = 0; i < 90; i++) {
        const ids = docker(['ps', '-q', '--filter', `label=com.docker.swarm.service.name=${service}`], true)
            .split(/\r?\n/).filter(Boolean);
        if (ids.length === 1) {
            const c = inspect('container', ids[0]);
            if (c.State.Health?.Status === 'healthy') {
                if (c.Image !== imageId) {
                    throw new Error('Swarm task is not running the expected local image');
                }
                return ids[0];
            }
        }
        await sleep(1000);
    }
    docker(['service', 'ps', '--no-trunc', service]);
    throw new Error('Swarm task did not become healthy');
}

function verifyTask(cid, volume, port) {
    const spec = inspect('service', service).Spec;
    const ports = spec.EndpointSpec?.Ports;
    if (!ports || ports.length !== 1 || ports[0].TargetPort !== 3500 ||
        ports[0].PublishedPort !== port || ports[0].Protocol !== 'tcp' ||
        ports[0].PublishMode !== 'host' || spec.Mode.Replicated?.Replicas !== 1) {
        throw new Error('Unexpected Swarm port or replica count');
    }
    const c = inspect('container', cid);
    const h = c.HostConfig;
    const mounts = c.Mounts;
    if (!h.ReadonlyRootfs || h.Privileged || h.Init !== true ||
        !h.CapDrop?.includes('ALL') || h.CapAdd?.length ||
        !(h.Memory > 0 && h.Memory <= 3 * 1024 ** 3) ||
        !((h.NanoCpus > 0 && h.NanoCpus <= 2 * 10 ** 9) ||
            (h.CpuQuota > 0 && h.CpuPeriod > 0 && h.CpuQuota / h.CpuPeriod <= 2)) ||
        !(h.PidsLimit > 0 && h.PidsLimit <= 256) ||
        h.NetworkMode === 'host' || h.PidMode === 'host' || h.IpcMode === 'host' ||
        h.LogConfig.Type !== 'local' ||
        c.Config.User !== '10001:10001' ||
        !mounts.some(m => m.Type === 'volume' && m.Name === volume && m.Destination === '/data' && m.RW)) {
        throw new Error('Unexpected effective Swarm task controls');
    }
    docker(['exec', cid, '/usr/local/bin/node', '/usr/share/tprgen/runtime-probe.cjs']);
    // The daemon-wide no-new-privileges setting may not appear in inspect;
    // verify the actual server process and tmpfs rather than trusting YAML.
    const probe = `
const fs = require('node:fs');
const a = require('node:assert/strict');
const ids = fs.readdirSync('/proc').filter(n => /^\\d+$/.test(n)).filter(n => {
    try {
        const argv = fs.readFileSync('/proc/' + n + '/cmdline', 'utf8').split('\\0');
        return argv[0] === '/usr/local/bin/node' && argv[1] === '/usr/app/server/bootstrap.cjs';
    } catch (e) {
        if (['ENOENT','EACCES','ESRCH','EPERM'].includes(e.code)) { return false; }
        throw e;
    }
});
a.equal(ids.length, 1);
const s = fs.readFileSync('/proc/' + ids[0] + '/status', 'utf8');
a.match(s, /^NoNewPrivs:\\s+1$/m);
a.match(s, /^CapEff:\\s+0+$/m);
a.match(s, /^Umask:\\s+0077$/m);
const m = fs.readFileSync('/proc/self/mountinfo', 'utf8').split('\\n').map(l => l.split(' ')).find(l => l[4] === '/tmp');
a.ok(m && m.includes('tmpfs'));
for (const f of ['nosuid','nodev','noexec']) { a.ok(m[5].split(',').includes(f), 'tmpfs: ' + f); }
for (const dir of ['/data','/tmp']) {
    const file = dir + '/.deployment-' + require('node:crypto').randomUUID();
    try { fs.writeFileSync(file, 'test', {flag:'wx', mode:0o600}); }
    finally { if (fs.existsSync(file)) { fs.unlinkSync(file); } }
}
const keys = ['jwt_secret','api_secret','seedhash_secret'].map(n => fs.readFileSync('/run/secrets/' + n, 'utf8').trim());
a.ok(keys.every(k => Buffer.byteLength(k) >= 32));
a.equal(new Set(keys).size, 3);
console.log('PASS: actual Swarm process, tmpfs and mounted keys');
`;
    docker(['exec', cid, '/usr/local/bin/node', '-e', probe]);
}

async function deploy() {
    const nodeId = requireManager();
    if (exists('service', service)) {
        throw new Error('Run yarn down and wait for the old task to stop before deploying');
    }
    await waitForStop();
    const security = JSON.parse(docker(['info', '--format', '{{json .SecurityOptions}}'], true));
    if (!security?.some(s => s.includes('no-new-privileges'))) {
        throw new Error('Enable the Docker Engine no-new-privileges default first (see docs/docker.md)');
    }

    const version = process.env.IMAGE_VERSION;
    if (!/^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$/.test(version || '')) {
        throw new Error('Set a valid IMAGE_VERSION');
    }
    if (stack !== 'demo' && !process.env.TPR_SECRET_DIR) {
        throw new Error('Test stack requires an explicit staging-only TPR_SECRET_DIR');
    }
    const tag = `tpr-generator:${version}`;
    const imageId = inspect('image', tag).Id;
    const volume = process.env.TPR_DATA_VOLUME || `${stack}_tpr-generator-data`;
    if (!/^[a-zA-Z0-9][a-zA-Z0-9_.-]*$/.test(volume) ||
        (stack === 'demo' && volume !== 'demo_tpr-generator-data') ||
        (stack !== 'demo' && (!process.env.TPR_DATA_VOLUME || volume === 'demo_tpr-generator-data'))) {
        throw new Error('Select the existing production volume or an explicit isolated test volume');
    }
    inspect('volume', volume);
    if (docker(['ps', '-q', '--filter', `volume=${volume}`], true)) {
        throw new Error('Data volume is already used by a running container');
    }
    const port = Number(process.env.HOST_PORT || 3000);
    if (!Number.isInteger(port) || port < 1024 || port > 65535) {
        throw new Error('HOST_PORT must be an unprivileged TCP port');
    }
    // Docker Swarm does not bind published ports to a single host IP.
    // Do not claim that nginx or a localhost URL secures the host port.
    if (process.env.TPR_BACKEND_FIREWALL_REVIEWED !== '1') {
        throw new Error('Verify the host firewall blocks remote TCP ' + port +
            ' while localhost remains accessible; set TPR_BACKEND_FIREWALL_REVIEWED=1 (see docs/docker.md)');
    }
    const origin = process.env.TPRGEN_PUBLIC_ORIGIN;
    if (!origin) {
        throw new Error('Set TPRGEN_PUBLIC_ORIGIN');
    }
    const u = new URL(origin);
    if (u.origin !== origin || (u.protocol !== 'https:' &&
        !(stack !== 'demo' && u.protocol === 'http:' && ['localhost','127.0.0.1'].includes(u.hostname)))) {
        throw new Error('Set the exact HTTPS public origin (local HTTP allowed only for test stacks)');
    }

    const proxy = process.env.TPRGEN_TRUST_PROXY || '';
    if (proxy && !proxy.split(',').every(ip => require('node:net').isIP(ip.trim()))) {
        throw new Error('TPRGEN_TRUST_PROXY must contain exact proxy IP addresses, not CIDRs');
    }

    // Probe the existing volume without changing permissions or ownership.
    docker(['run', '--rm', '--network', 'none', '--read-only', '--cap-drop', 'ALL',
        '--security-opt', 'no-new-privileges:true', '--user', '10001:10001',
        '--mount', `type=volume,source=${volume},target=/data`,
        '--entrypoint', '/usr/local/bin/node', imageId, '/usr/share/tprgen/runtime-probe.cjs']);

    envFromYaml(path.join(repo, 'stack.yml'));
    Object.assign(process.env, {
        TPR_STACK_NAME: stack,
        TPR_SWARM_NODE_ID: nodeId,
        TPR_DATA_VOLUME: volume,
        HOST_PORT: String(port),
    });

    let attempted = false;
    try {
        attempted = true;
        docker(['stack', 'deploy', '--resolve-image', 'never', '-c', 'stack.yml', stack]);
        docker(['service', 'update', '--detach=true', '--read-only', '--init',
            '--cap-drop', 'ALL', '--limit-pids', '256',
            '--mount-add', 'type=tmpfs,target=/tmp,tmpfs-size=134217728,tmpfs-mode=1777',
            '--replicas', '1', service]);
        const cid = await healthyTask(imageId);
        verifyTask(cid, volume, port);
        console.log(`Deployed ${service} on host port ${port}; nginx can proxy to 127.0.0.1:${port}.`);
    } catch (error) {
        if (attempted) {
            console.error('Deployment failed; removing the attempted app, retaining data and keys.');
            try {
                await down();
            } catch (cleanupError) {
                console.error(`Cleanup requires attention: ${cleanupError.message}`);
            }
        }
        throw error;
    }
}

async function main() {
    if (!/^[a-z][a-z0-9-]{0,39}$/.test(stack)) {
        throw new Error('Invalid TPR_STACK_NAME');
    }
    const args = process.argv.slice(2);
    if (args.length === 1 && args[0] === '--down') {
        requireManager();
        await down();
    } else if (args.length === 0) {
        await deploy();
    } else {
        throw new Error('Usage: yarn deploy or yarn down');
    }
}

main().catch(error => {
    console.error(error.message);
    process.exitCode = 1;
});
