# Generator development tooling

## Everyday commands

| Command | Purpose |
| --- | --- |
| yarn build:wasm | Locked browser WASM publish and local staging |
| yarn build | Build native generator, server and fresh WASM in the pinned production Docker image |
| yarn deploy | Start and verify the Swarm service |
| yarn down | Stop the service, retaining data volume and keys |
| yarn audit:deps [report.json] | Immutable restores and dependency audit (optional report outside the repo) |
| yarn integrity:baseline FILE | Record build inputs and dependency/vendor evidence in one external baseline |
| yarn integrity:verify FILE | Compare current inputs against that baseline |
| yarn integrity:runtime | Check local installed WASM bytes against their manifest |

No separate candidate context, A/B build, PowerShell release wrapper,
or installed workstation WASM is required for Docker builds.

## Baseline workflow

Run after finishing your source and dependency changes, not on every
development build. Use the checked-in Yarn launcher and the existing
Python and .NET SDK toolchains. Example from the repository root:

    $work = Join-Path $env:LOCALAPPDATA ("TPRandomizer\release-" + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $work | Out-Null
    $baseline = Join-Path $work "integrity.json"

    yarn integrity:baseline "$baseline"
    if ($LASTEXITCODE -ne 0) { throw "Baseline failed" }
    yarn integrity:verify "$baseline"
    if ($LASTEXITCODE -ne 0) { throw "Source changed" }
    yarn build
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
    yarn integrity:verify "$baseline"
    if ($LASTEXITCODE -ne 0) { throw "Source changed during build" }

Use a new filename for each baseline. No prior receipt is required.
The baseline embeds the locked-input hashes, tool versions, package
audit and vendor evidence. Ordinary Yarn/.NET graph findings or failed
scans prevent creation. The optional Gecko Rust audit is marked incomplete
unless matching source is supplied. Without independent vendor evidence,
vendor files are recorded but explicitly unassessed. Neither condition
is portrayed as a clean audit or automatic deployment approval.

The inventory covers the root Docker source allowlist, actual C#/TS/JS
build sources, static inputs, dependency manifests, and host deployment
tools, including the diagnostic managed probe and its lockfile. It uses
the restricted wildcard syntax in the current .dockerignore, not a
generic Dockerignore implementation; Docker itself still controls the
actual context. Private configuration, local generated runtime,
build outputs and backups are not hashed. The file inventory is a source
integrity record, not a signed provenance claim or proof that a
particular Docker image was produced from those bytes.

Optional flags:

- --include-runtime: also record the installed local runtime after
  checking its manifest. Run yarn build:wasm first. By default Docker
  builds fresh WASM and the local copy is irrelevant.
- --archives DIRECTORY: compare the locally distributed jQuery
  against its original registry tarball (jquery-3.6.0.tgz).
  The registry metadata lookup requires network access.
- --external-pins FILE: independently reviewed vendor pins
  using the existing tools/integrity/external-pins.example.json format.
  The historical logical Gecko vendor paths are interpreted against
  tools/wasm/upstream, not a stale installed runtime.
- --gecko-root DIRECTORY: audit the matching external Rust source
  using cargo-audit and record its Cargo.toml/Cargo.lock. Pass the same
  directory when verifying. This does not prove source-to-binary linkage.

To run only dependency audits:

    yarn audit:deps
    # Optional evidence file:
    yarn audit:deps "$work\audit.json"

Exit codes: 0 clean for selected graphs, 1 findings, 2 incomplete or
failure (including missing matching Gecko source). Review each result.
The baseline command retains the explicit unresolved vendor/Gecko
conditions as CANDIDATE_ONLY; it fails on non-clean Yarn/.NET or known
Gecko findings. The verify commands compare bytes, not current advisory
databases. Older schema 3 candidate receipts remain historical evidence;
generate a new schema 4 baseline rather than modifying old JSON.

## Active tooling

| Path | Purpose |
| --- | --- |
| tools/wasm | Browser release staging and reviewed upstream bundle |
| tools/integrity | Source baseline, locked local publication, vendor evidence |
| tools/container/support | Runtime bootstrap and build/runtime probes used by the root Dockerfile |
| tools/container/check.py | HTTP policy checks; deploy.js performs the Swarm runtime checks |
| tools/container/new-test-secrets.py | Isolated staging key creation |

| docs/examples | Typed authoring snippets |

See [Docker deployment](docker.md) for image scans, Swarm, nginx and
rollback, and [getting started](getting-started.md) for local generation.

## Retired tooling

The earlier staged A/B and Compose orchestration, tools/container/Dockerfile,
deploy.py, build-release.ps1, compose.yml, and tools/wasm/build.ps1 are
retired. The separate tools/wasm/install-web.py installer is also obsolete:
stage.py now updates the generated runtime in the active client directory.
The old Compose container-mode check has been removed. Do not remove the
support directory, check.py or new-test-secrets.py.

Archive old files outside the checkout rather than deleting them.
The old README-new.md, docs/ISO-Patching.md and tools/verify-iso.py are
historical: the latter expects a frozen DOL digest, disc ID, output size
and explicit seed bytes and is not a universal verifier for the current
game patch. Preserve the historical material and archived test suites
for reference. The developer handbook and examples remain active.

Do not delete .yarn/releases, yarn.lock, packages.lock.json files, source
patches, source upstream WASM or game data. The generated runtime can be
rebuilt from source using yarn build:wasm; the production build never
depends on that local output. Keep old image tags and seed volumes until
rollback and backup requirements are satisfied.

## Regression checks

After changes to the build tooling, create a fresh external baseline,
verify it before and after the production image build, scan that image,
and deploy with an isolated volume and secret files. Verify:

- Local runtime receipt (if using local WASM).
- HTTP security with tools/container/check.py http ORIGIN and the
  effective Swarm task controls reported by yarn deploy.
- Ordinary and race seed creation, automatic ISO download, race spoiler
  redaction, invalid input handling, OPFS cleanup, and in-game resource
  changes. Use current seed bytes and patch metadata, not frozen test hashes.
- Seed persistence after yarn down and yarn deploy, without modifying keys.
- Production reverse proxy and external backend-port isolation on the real host.

The isolated Phase 13E regression was reported successful, including
seed persistence, ordinary/race generation, OPFS cleanup and gameplay.
This confirms the tested workflow, not every item mapping or public
host configuration. The cleanup changes check.py, which is a tracked
source baseline input. Record a new schema 4 baseline after this change
rather than rewriting or reusing the previous receipt.

## Release boundary

The new source baseline does not replace image vulnerability scanning,
actual Swarm policy verification, backend firewall isolation, nginx
checks, real seed/race disclosure review, and in-game/browser testing.
Do not publish secret material, ROM/ISO files, evidence, or backups.
