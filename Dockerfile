# All four FROM arguments must be operator-reviewed digest references.
# BuildKit required. Use the root .dockerignore; never build with private files.
ARG NODE_IMAGE
ARG SDK_IMAGE
ARG RUNTIME_IMAGE
ARG PYTHON_IMAGE

# Python is a build-only dependency for the existing release staging tools.
FROM ${PYTHON_IMAGE} AS source
WORKDIR /src
COPY . .
RUN python -B -c "from pathlib import Path; import sys; paths=list(Path('/src').rglob('*')); forbidden={'.git','node_modules','bin','obj','volume','secrets','seed.bin','input.json','jwt_secret','api_secret','seedhash_secret','env_config'}; suffixes={'.iso','.gcm','.rvz','.gci','.wbfs','.gcz','.pem','.key','.pfx','.p12','.log','.sqlite','.db','.zip','.7z'}; bad=[p for p in paths if p.is_symlink() or any(x.lower() in forbidden or x.lower().startswith('.env') for x in p.relative_to('/src').parts) or p.suffix.lower() in suffixes]; sys.exit('Private or linked input in Docker context') if bad else print('PASS: source context exclusion and link checks:',len(paths),'entries')"

# The repository's Yarn configuration must not introduce credentials or plugins.
RUN python -B -c "from pathlib import Path; lines={s.strip() for s in Path('.yarnrc.yml').read_text().splitlines() if s.strip() and not s.lstrip().startswith('#')}; assert lines=={'nodeLinker: node-modules','yarnPath: .yarn/releases/yarn-3.2.1.cjs'},'Unexpected Yarn configuration; review before build'"

FROM ${NODE_IMAGE} AS node-build
WORKDIR /src
COPY --from=source /src/package.json /src/yarn.lock /src/.yarnrc.yml ./
COPY --from=source /src/.yarn/releases/ ./.yarn/releases/
COPY --from=source /src/packages/ ./packages/
ENV YARN_CHECKSUM_BEHAVIOR=throw
RUN sha256sum yarn.lock > /tmp/yarn.sha && \
    node .yarn/releases/yarn-3.2.1.cjs install --immutable && \
    node .yarn/releases/yarn-3.2.1.cjs workspace server run build && \
    sha256sum -c /tmp/yarn.sha

# Stage only the native shared library absent in the previous .NET image.
# Record its originating package and hashes; copied files are not necessarily
# visible as installed packages in an image scanner.
RUN set -eu; \
    lib="$(ldd /usr/local/bin/node | awk '$1 == "libatomic.so.1" {print $3}')"; \
    test -f "$lib"; mkdir -p /node-runtime; \
    cp -L "$lib" /node-runtime/libatomic.so.1; \
    dpkg-query -W libatomic1 > /node-runtime/origin.txt; \
    sha256sum /usr/local/bin/node /node-runtime/libatomic.so.1 >> /node-runtime/origin.txt; \
    case "$(dpkg --print-architecture)" in \
      amd64) multiarch=x86_64-linux-gnu ;; \
      arm64) multiarch=aarch64-linux-gnu ;; \
      *) echo "Unsupported native architecture" >&2; exit 1 ;; \
    esac; \
    install -d -m 0755 "/node-runtime/system-libs/$multiarch"; \
    install -m 0444 /node-runtime/libatomic.so.1 "/node-runtime/system-libs/$multiarch/libatomic.so.1"

# Prepare all new directory trees with searchable directory modes in a shell-capable stage.
# Applying a file-only 0444 COPY mode to a new destination can prevent traversal
# through automatically created parents. Stage directory and file modes separately.
COPY --from=source /src/tools/container/support/bootstrap.cjs /src/tools/container/support/runtime-probe.cjs /layout/support/
RUN set -eu; \
    install -d -m 0755 /layout/app/server /layout/app/client/build /layout/diagnostics /layout/bin /layout/markers; \
    install -d -m 0700 /layout/data; \
    install -m 0600 /dev/null /layout/data/.volume-marker; \
    install -m 0444 /dev/null /layout/markers/empty; \
    install -m 0444 /dev/null /layout/app/.env; \
    install -m 0444 /layout/support/bootstrap.cjs /layout/app/server/bootstrap.cjs; \
    install -m 0444 /layout/support/runtime-probe.cjs /layout/diagnostics/runtime-probe.cjs; \
    install -m 0444 /node-runtime/origin.txt /layout/diagnostics/node-runtime-origin.txt; \
    install -m 0555 /usr/local/bin/node /layout/bin/node; \
    chmod 0755 /layout/app /layout/app/client /layout/app/client/build /layout/app/server /layout/diagnostics /layout/bin

FROM ${SDK_IMAGE} AS generator-build
WORKDIR /src
COPY --from=source /src/ ./

# Restore all three locked projects. No workstation bin/obj or prebuilt WASM
# is included. Fail if NuGet cannot complete its sources/vulnerability audit.
RUN set -eu; \
    sha256sum Generator/packages.lock.json IsoPatcher/packages.lock.json IsoPatcher.Wasm/packages.lock.json > /tmp/nuget.sha; \
    for project in Generator/TPRandomizer.csproj IsoPatcher/Generator.csproj IsoPatcher.Wasm/IsoPatcher.Wasm.csproj; do \
      dotnet restore "$project" --locked-mode -p:Configuration=Release -p:NuGetAudit=true -p:NuGetAuditMode=all > /tmp/restore.log 2>&1 || { cat /tmp/restore.log; exit 1; }; \
      cat /tmp/restore.log; \
      if grep -Ei 'NU(1801|190[0-5]|1301)' /tmp/restore.log; then exit 1; fi; \
      sha256sum -c /tmp/nuget.sha; \
    done; \
    for project in Generator/TPRandomizer.csproj IsoPatcher.Wasm/IsoPatcher.Wasm.csproj; do \
      case "$project" in Generator/*) output=/publish ;; *) output=/wasm-publish ;; esac; \
      dotnet publish "$project" -c Release --no-restore -o "$output" > /tmp/publish.log 2>&1 || { cat /tmp/publish.log; exit 1; }; \
      cat /tmp/publish.log; \
      if grep -Ei 'NU(1801|190[0-5]|1301)' /tmp/publish.log; then exit 1; fi; \
      sha256sum -c /tmp/nuget.sha; \
    done; \
    chmod -R a+rX,go-w /publish; \
    test -x /publish/TPRandomizer; \
    grep -q '"tfm": "net10.0"' /publish/TPRandomizer.runtimeconfig.json

# Preserve the native generator runtime data layout, without copying C# source.
WORKDIR /src/Generator
RUN set -eu; \
    mkdir -p /game-data; \
    find Assets World Translations -type f \( -name '*.jsonc' -o -name '*.json' -o -name '*.toml' -o -path 'Assets/banner_seed.raw' \) \
      -exec cp --parents -t /game-data/ '{}' +; \
    chmod -R a+rX,go-w /game-data

# Existing managed runtime smoke probe; not retained in final image.
WORKDIR /probe-src
COPY --from=source /src/tools/container/support/Probe.csproj /src/tools/container/support/Probe.cs /src/tools/container/support/packages.lock.json ./
RUN dotnet restore Probe.csproj --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all && \
    dotnet publish Probe.csproj -c Release --no-restore -o /probe-out

FROM source AS web-build
COPY --from=generator-build /wasm-publish/ /wasm-publish/
# The stage tool expects the editable modules at their normal repository path.
# Locate the framework in the fresh SDK output, not in the workstation tree.
RUN set -eu; \
    framework="$(find /wasm-publish -type f -path '*/_framework/dotnet.js')"; \
    test -n "$framework" && test -f "$framework"; \
    python -B tools/wasm/stage.py \
      --framework "$(dirname "$framework")" \
      --assets /src/mod_assets \
      --definitions /src/IsoPatcher/patch_files \
      --patch-root /src/patches \
      --upstream /src/tools/wasm/upstream \
      --site /src/packages/client/js/iso-patcher; \
    mkdir /public; \
    cd /src/packages/client; \
    cp -R index.html getseed.html getseed.js script.js favicon.png css img js /public/; \
    chmod -R a+rX,go-w /public

FROM ${RUNTIME_IMAGE} AS production
ARG IMAGE_VERSION
ARG GIT_COMMIT
ENV NODE_ENV=production TPRGEN_ENV=production \
    IMAGE_VERSION=${IMAGE_VERSION} GIT_COMMIT=${GIT_COMMIT} \
    TPRGEN_VOLUME_ROOT=/data TPRGEN_GENERATOR_ROOT=/app/generator \
    TPRGEN_GENERATOR_EXE=/app/generator/TPRandomizer SERVER_PORT=3500 \
    HOME=/tmp DOTNET_CLI_HOME=/tmp DOTNET_EnableDiagnostics=0 \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
# No shell, package installation, ldconfig, or root RUN in final stage.
COPY --from=node-build --chown=10001:10001 --chmod=0700 /layout/data/ /data/
COPY --from=node-build --chown=0:0 /layout/app/ /usr/app/
COPY --from=node-build --chown=0:0 /layout/markers/empty /env_config
COPY --from=node-build --chown=0:0 /layout/bin/ /usr/local/bin/
# Use the standard glibc multiarch library directory; the staged tree contains
# only libatomic.so.1 and its containing directory, no other Debian libraries.
COPY --from=node-build --chown=0:0 /node-runtime/system-libs/ /usr/lib/
COPY --from=node-build --chown=0:0 /layout/diagnostics/ /usr/share/tprgen/
COPY --from=node-build /src/packages/server/dist/bundle.js /usr/app/server/bundle.js
COPY --from=generator-build /publish/ /app/generator/
COPY --from=generator-build /game-data/ /app/generator/
COPY --from=web-build /public/ /usr/app/client/build/
WORKDIR /usr/app/server
USER 10001:10001
# Explicit path/permission diagnostics before module resolution.
RUN ["/usr/local/bin/node","-e","const fs=require('node:fs'),a=require('node:assert/strict'); for(const p of ['/usr/app','/usr/app/server','/usr/app/client/build','/usr/share/tprgen','/app/generator']){const s=fs.statSync(p);a.equal(s.uid,0,p);a.equal(s.mode&0o022,0,p);fs.accessSync(p,fs.constants.R_OK|fs.constants.X_OK);console.log(p,(s.mode&0o777).toString(8));} for(const p of ['/usr/app/.env','/env_config','/usr/app/server/bootstrap.cjs','/usr/share/tprgen/runtime-probe.cjs','/usr/share/tprgen/node-runtime-origin.txt']){const s=fs.statSync(p);a.equal(s.uid,0,p);a.equal(s.mode&0o777,0o444,p);fs.accessSync(p,fs.constants.R_OK);console.log(p,(s.mode&0o777).toString(8));}"]
# BuildKit mounts the managed probe artifacts for this RUN only.
RUN --mount=type=bind,from=generator-build,source=/probe-out,target=/opt/tprgen/probe ["/usr/local/bin/node","/usr/share/tprgen/runtime-probe.cjs","--build"]
EXPOSE 3500
HEALTHCHECK --interval=30s --timeout=5s --start-period=45s --retries=3 CMD ["/usr/local/bin/node","-e","fetch('http://127.0.0.1:3500/js/iso-patcher/release-manifest.json').then(r=>{if(!r.ok)process.exit(1);return r.json()}).then(j=>{if(j.schema!==1)process.exit(1)}).catch(()=>process.exit(1))"]
ENTRYPOINT ["/usr/local/bin/node","/usr/app/server/bootstrap.cjs"]
CMD []
