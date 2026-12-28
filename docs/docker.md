# Docker deployment (Swarm)

The original deployment commands are restored:

```powershell
yarn down
yarn build
yarn deploy
```

The production service remains `demo_tpr-generator` by default, with
one replica constrained to the local Swarm manager and the existing
`demo_tpr-generator-data` volume. The backend listens on container port
3500 and is published using Swarm host mode on host port 3000 by default.
Keep the existing Windows nginx reverse proxy to 127.0.0.1:3000. No extra
proxy container, no second production Dockerfile and no exposed port 40444.

`yarn build` uses the root Dockerfile, the four reviewed base digests
in docker-compose.build.yml, locked NuGet and immutable Yarn. It builds
WASM inside Docker; no prebuilt local framework or integrity baseline is
needed just to build. For release review, use the single-file baseline
workflow in [development tooling](Development-Tools.md), then scan the
actual image with Docker Scout. Update the pinned references deliberately, reviewing
lockfile compatibility and scan findings. Use a new stable numeric IMAGE_VERSION for a
new release so previous local images are available for rollback. The
existing seed page compares saved versions against major.minor.0. A
version such as 1.4.0-test is older than 1.4.0 and rejects its own seeds.
Use an unused stable numeric patch version for isolated tests too.

## Important prerequisites and boundaries

- Single-node Linux-container Swarm manager; the scripts do not
  initialize or leave Swarm automatically.
- Swarm secret files are never put into the build context or passed as
  secret-value environment variables. The old files
  secrets/jwtSecret.txt, secrets/seedHashSecret.txt, secrets/apiSecret.txt
  are still supported by default. If TPR_SECRET_DIR is supplied, the
  directory must instead contain jwt_secret, seedhash_secret, api_secret.
  Test stacks require a separate staging-only directory. Content-versioned
  secret names preserve the original key bytes; no rotation is automatic.
- The production volume must already exist, be backed up and have
  UID/GID 10001 and mode 0700 at its root. A fresh empty test volume
  is initialized from the image. Existing ownership is not silently
  changed; stop and plan a backup/permissions migration if preflight fails.
  Never run a second service on the same data volume.
- The stack initially has zero replicas. deploy.js applies the Swarm
  service controls (read-only, dropped capabilities, init, bounded
  processes and tmpfs) before starting one replica. The task is checked
  against the expected image and effective runtime controls. Failure
  removes the attempted service without deleting the volume or secrets.
  Do not invoke docker stack deploy directly; use the Yarn command.
- A successful isolated deployment is not public release approval. Review
  dependency audits, image scan, provenance and actual gameplay before
  production use. Do not run the old release orchestration in parallel.

### Keep the backend port private

Swarm host-mode publication bypasses the routing mesh, but is NOT a
loopback-only bind. nginx connecting to localhost does not stop other
clients from opening the published port. Before using either a test
port or production port, review the Windows host firewall (including
all relevant profiles, IPv4/IPv6 and Docker Desktop forwarding) and
router forwarding. Restrict inbound network access to the backend port;
allow local nginx access. Do not publish or port-forward 3000/3008 to
the Internet. Test from another machine on the LAN and, where applicable,
from outside the network; the backend port must be unreachable to those
clients. A localhost HTTP test alone does not establish isolation.

The script requires TPR_BACKEND_FIREWALL_REVIEWED=1 after this review.
This is an operator acknowledgement, not an automated firewall test.
It does not modify Windows firewall rules. Test again after the
service starts, before public promotion. If remote access succeeds,
run yarn down immediately and correct the host policy.

### No-new-privileges

Swarm's service CLI does not expose the per-container security-opt
no-new-privileges parameter used by the Compose test harness. To preserve
it, the new deployment requires Docker Engine's existing daemon-wide
default and checks NoNewPrivs in the actual server process.

Check the engine setting without changing it:

```powershell
docker info --format '{{json .SecurityOptions}}'
```

If the result does not include name=no-new-privileges, the deployment
will stop. If you elect to enable the daemon default, review the effect
on ALL other Docker workloads first. In Docker Desktop Settings >
Docker Engine, merge the following property into the existing JSON
configuration (do not replace the other settings):

```json
"no-new-privileges": true
```

Applying that setting can restart Docker and interrupt services. Make
the change only during a suitable maintenance window, then recheck
docker info and Swarm status. The scripts never edit engine settings.
If you prefer not to enable the daemon default, stop here and use a
separately reviewed alternative; do not bypass the runtime check.

## Isolated regression deployment

Use a separate PowerShell session to keep temporary settings out of
production. Keep the original production service, volume, nginx and
secret files unchanged.

```powershell
Set-Location "$env:USERPROFILE\Documents\GitHub\Randomizer-Web-Generator-1"
$repo = (Get-Location).Path

$suffix = [guid]::NewGuid().ToString("N").Substring(0,12)
# Choose an unused stable numeric patch version; do not reuse a live image tag.
$env:IMAGE_VERSION = "1.4.2"
$env:TPR_STACK_NAME = "tpr-test-$suffix"
$env:HOST_PORT = "3008"
$env:TPRGEN_PUBLIC_ORIGIN = "http://localhost:3008"
$env:TPRGEN_TRUST_PROXY = ""
$env:TPR_DATA_VOLUME = "tprgen-test-$suffix"
$env:TPR_SECRET_DIR = Join-Path $env:LOCALAPPDATA "TPRandomizer\test-secrets-$suffix"

New-Item -ItemType Directory -Path $env:TPR_SECRET_DIR | Out-Null
$sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
icacls.exe "$env:TPR_SECRET_DIR" /grant:r "*${sid}:(OI)(CI)F" /inheritance:r
if ($LASTEXITCODE -ne 0) { throw "Secret directory ACL failed" }
py -3 "$repo\tools\container\new-test-secrets.py" "$env:TPR_SECRET_DIR"
if ($LASTEXITCODE -ne 0) { throw "Staging key creation failed" }
docker volume create $env:TPR_DATA_VOLUME
if ($LASTEXITCODE -ne 0) { throw "Volume creation failed" }
```

Complete the engine and firewall preflight above. Only after reviewing
the firewall for TCP 3008:

```powershell
$env:TPR_BACKEND_FIREWALL_REVIEWED = "1"

yarn down
if ($LASTEXITCODE -ne 0) { throw "Down failed" }
yarn build
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

$tag = "tpr-generator:$env:IMAGE_VERSION"
docker scout cves "local://$tag"
docker scout cves --only-severity critical,high --exit-code "local://$tag"
if ($LASTEXITCODE -ne 0) { throw "Review the image scan" }

yarn deploy
if ($LASTEXITCODE -ne 0) { throw "Deploy failed" }

$service = "$($env:TPR_STACK_NAME)_tpr-generator"
docker service ps --no-trunc $service
py -3 "$repo\tools\container\check.py" http "$env:TPRGEN_PUBLIC_ORIGIN"
if ($LASTEXITCODE -ne 0) { throw "HTTP policy check failed" }
```

Verify the backend port is unreachable from other machines and
http://localhost:3008 works on this machine. Test ordinary/race ISO
downloads, race spoiler redaction, OPFS cleanup and gameplay. Runtime
controls are verified by deploy.js; check.py is now HTTP-only. Save your
log outside the repository. Then:

```powershell
yarn down
```

This removes only the test service and waits for its task to stop.
The test volume, stack network, keys, and image are retained. Close the
test PowerShell session to clear its environment overrides. Repeat
deploy/down if desired to validate persistence; use the same secret
files and volume, not a production volume.

## Production configuration

An isolated regression passed, including seed persistence, ordinary/race
ISO generation, OPFS cleanup and in-game testing. This is not a claim
that the actual public server was deployed or assessed. Before going
live, review the actual production configuration, image advisories,
vendor/Gecko evidence and the game-side ABI/race policy.

Use a fresh shell on the production Swarm host. Keep existing non-secret
configuration in .env, or set these values in the shell (shell values
override .env). For example:

    IMAGE_VERSION=1.4.1
    HOST_PORT=3000
    TPRGEN_PUBLIC_ORIGIN=https://generator.tprandomizer.com

Choose the real unused release version and origin, not necessarily the
example. Leave TPR_STACK_NAME unset for demo and TPR_DATA_VOLUME unset
for demo_tpr-generator-data. Leave TPR_SECRET_DIR unset to use the
original named key files; if you migrated keys to an external directory,
set its real production path, never a test path. Changing seedhash
secrets affects race behavior; do not rotate keys as part of routine deploy.

Verify the existing production volume on the real server. Do not
silently create an empty replacement for missing live data:

    docker volume inspect demo_tpr-generator-data
    docker info --format '{{json .SecurityOptions}}'

Back up and validate restoration of the existing seed data and secret
files; retain the previous image and its deployment configuration.
If the volume does not exist, determine whether this is truly a new
installation or a migration before proceeding. Do not delete volumes
or change their ownership to force deployment.

### nginx

Keep TLS, certificates and the existing public server block on Windows
nginx. Its backend remains http://127.0.0.1:3000. The generator sends its
own CSP/security headers. Do not add duplicate CSP at nginx. Forward the
original Host and replace client-supplied X-Forwarded-For and
X-Forwarded-Proto with the actual client address and scheme. This assumes
nginx is the public edge; if there is another proxy, review its trust
boundary before accepting its forwarded values.

Set TPRGEN_TRUST_PROXY to the exact actual trusted nginx peer address(es)
as seen by the backend, not a broad subnet or guessed localhost address.
It may be a Docker Desktop gateway address on Windows. An empty value
disables proxy trust; rate limits then see the shared proxy IP.
The HTTPS HTTP verification expects HSTS and a proxy request body limit
that rejects a 33,000-byte POST. Maintain the reviewed proxy limit
(for example client_max_body_size 32k for generator requests).
Validate nginx configuration before reload and verify the backend port
is not publicly or LAN accessible. Do not set up a router forward for 3000.

### Release and deploy

Create or verify a baseline using [development tooling](Development-Tools.md).
Use the same baseline before and after the build. Build and scan before
stopping a live service if you want to reduce downtime. Check the full
image scan and the critical/high gate; triage outstanding medium findings.
Retain the reviewed image ID and baseline for the release.

After verifying the host firewall, acknowledge it by setting
TPR_BACKEND_FIREWALL_REVIEWED=1 in the deployment environment. Only
retain the acknowledgement while the firewall configuration remains
valid. The usual commands are:

    yarn down
    yarn build
    yarn deploy

Check the exit code of each step before continuing. If the image was
already built and scanned, stop the old service and deploy that same
reviewed image rather than rebuilding it without another scan.

After deployment:

    docker service ps --no-trunc demo_tpr-generator
    py -3 tools/container/check.py http https://generator.tprandomizer.com

Verify the public HTTPS site, backend port isolation from another
machine, ordinary/race ISO generation, OPFS cleanup, gameplay, existing
seed pages, and persistence. If deployment fails, retain the volume and
secrets, investigate logs and restore the reviewed prior compatible
configuration/image when appropriate. Do not blindly roll back across
incompatible seed formats or data migrations.

### External references

- [Swarm service port publishing](https://docs.docker.com/engine/swarm/services/#publish-ports)
- [Docker daemon options](https://docs.docker.com/reference/cli/dockerd/)
- [nginx proxy module](https://nginx.org/en/docs/http/ngx_http_proxy_module.html)
