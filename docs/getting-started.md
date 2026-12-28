# Getting started

## Repository structure

| Path | Purpose |
| --- | --- |
| Generator | Native C# randomization and resolved seed/patch payloads |
| IsoPatcher | C# ISO rebuild and resource codecs |
| IsoPatcher.Wasm | Browser WASM entry point and host bridge |
| packages/build-scripts | Yarn build and deployment entry points |
| packages/client | Website frontend and installed generated runtime |
| packages/server | TypeScript API, authentication and generator queue |
| patches | Static patch catalog and binary delta inputs |
| tools | Integrity, container build and ISO verification tools |

The game C++ code and static delta creation live in decompimizer, not
in a second required C# build repository.

## Local development

Use Node 26 (tested v26.15.1), the checked-in Yarn 3.2.1 launcher,
a compatible .NET SDK for net10.0, Python 3 and Git. Docker Desktop in
Linux container mode and Docker Scout are needed for the container
release workflow, not a native development run.

```powershell
Set-Location <repo directory>
$repo = (Get-Location).Path
node "$repo\.yarn\releases\yarn-3.2.1.cjs" install --immutable
if ($LASTEXITCODE -ne 0) { throw "Yarn install failed" }
dotnet restore "$repo\Generator\TPRandomizer.csproj" --locked-mode -p:Configuration=Release -p:NuGetAudit=true -p:NuGetAuditMode=all
if ($LASTEXITCODE -ne 0) { throw "Restore failed" }
dotnet build -c Release --no-restore "$repo\Generator\TPRandomizer.csproj"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
yarn build:wasm
if ($LASTEXITCODE -ne 0) { throw "WASM build failed" }
$env:TPRGEN_GENERATOR_EXE = "Generator/bin/Release/net10.0/TPRandomizer"
npm.cmd run start --workspace server
```

Open http://localhost:3500 in a normal browser window. Use the existing
local development configuration; never put live keys into test
configuration or commit local secrets. Stop with Ctrl+C and remove the
process variable afterward.

### Rebuild the browser patcher

Stop the local server and run `yarn build:wasm` from the repository root
after changing the WASM/ISO patcher, runtime JavaScript, static patches or
public asset definitions. This uses locked release publication followed by
the existing validated staging process. The editable JavaScript stays in
`packages/client/js/iso-patcher`; only generated artifacts are replaced.
The release manifest is regenerated and verified. Do not edit generated
artifacts or run two staging builds concurrently.

Windows uses the Python launcher (`py -3`); Linux uses `python3`.
If Yarn is not on PATH, run
`node .yarn/releases/yarn-3.2.1.cjs build:wasm`.
No separate PowerShell WASM launcher or installer is required. The root Docker build and Swarm deployment use
yarn down, yarn build, and yarn deploy. See [Docker deployment](docker.md)
for configuration and [development tooling](Development-Tools.md) for the
optional source baseline, dependency audit and local runtime check.
The site generates an ISO locally from the user's supported base image;
GCI packaging is retired.

## Source integrity and deployment

Use the reviewed stable numeric image version for production and isolated
tests. The existing compatibility rule rejects a prerelease version such
as 1.4.0-test when the minimum supported version is 1.4.0.

The production Dockerfile builds WASM itself, so a separate local
yarn build:wasm is unnecessary before yarn build. For release review,
record a source baseline, verify it before and after build, scan the
actual image and test the isolated Swarm deployment. See the guides below.

## Next steps

- Seed layout, C# entrypoints, cosmetic/DZX/BMG examples:
  [framework handbook](ISO-Patching-Framework.md).
- Locked WASM build, dependency evidence and Docker build:
  [Docker deployment](docker.md).
- Historic tests are archived outside the checkout:
  [development tooling](Development-Tools.md).

For debugger configurations, use net10.0 native output and the existing
server debug workspace scripts, not old net5.0/net8.0 paths. The new
seed ABI and in-game behavior must be tested separately.
