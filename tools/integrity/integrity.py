"""Single-repository source baseline, dependency audit and optional vendor evidence."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

import vendors

NATIVE_PROJECT = "Generator/TPRandomizer.csproj"
PATCHER_PROJECT = "IsoPatcher/Generator.csproj"
WASM_PROJECT = "IsoPatcher.Wasm/IsoPatcher.Wasm.csproj"

PROJECTS = (
    NATIVE_PROJECT,
    PATCHER_PROJECT,
    WASM_PROJECT,
    "tools/container/support/Probe.csproj",
)
CLIENT = "packages/client"
REQUIRED_VENDOR = (
    "js/lib/jquery-3.6.0.js",
    "js/lib/lodash.toarray.js",
    "js/lib/color-scheme.min.js",
    "js/lib/material-color-utilities-2.7.0.min.js",
)
PRIVATE_SUFFIX = {".iso", ".gcm", ".rvz", ".gci", ".wbfs", ".nkit"}
UNRESOLVED = {
    "js/lib/lodash.toarray.js",
    "js/lib/color-scheme.min.js",
    "js/lib/material-color-utilities-2.7.0.min.js",
    "js/iso-patcher/upstream/worker.js",
    "js/iso-patcher/upstream/worker_bg.wasm",
}
REGISTRY_MEMBERS = {
    dst
    for _, members in vendors.PACKAGES.values()
    for dst in members.values()
}


def now():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def unsafe(p):
    return p.is_symlink() or getattr(p, "is_junction", lambda: False)()

def record(p):
    if unsafe(p) or not p.is_file():
        raise ValueError(f"Missing or linked file: {p}")
    h = hashlib.sha256()
    with p.open("rb") as f:
        for b in iter(lambda: f.read(1024 * 1024), b""):
            h.update(b)
    return {"bytes": p.stat().st_size, "sha256": h.hexdigest().upper()}

def tree(root):
    if unsafe(root) or not root.is_dir():
        raise ValueError(f"Missing or linked directory: {root}")
    for p in sorted(root.iterdir()):
        if unsafe(p) or p.name.lower() in {"seed.bin", "input.json", ".env"} or p.name.lower().startswith(".env.") or p.suffix.lower() in PRIVATE_SUFFIX:
            raise ValueError(f"Unexpected private or linked entry: {p}")
        if p.is_dir():
            yield from tree(p)
        elif p.is_file():
            yield p
        else:
            raise ValueError(f"Unexpected filesystem entry: {p}")

def verify_release(root):
    files = {p.relative_to(root).as_posix(): record(p) for p in tree(root)}
    # Read only the manifest itself; all other files are streamed into a hash.
    receipt = read(root / "release-manifest.json")
    if receipt.get("schema") != 1 or receipt.get("files") != {k:v for k,v in files.items() if k != "release-manifest.json"}:
        raise ValueError("Installed WASM release receipt mismatch")
    required = {"_framework/dotnet.js", "upstream/worker.js", "upstream/worker_bg.wasm", "upstream/bundle.json"}
    if not required <= files.keys():
        raise ValueError("Incomplete installed WASM release")
    bundle = read(root / "upstream/bundle.json")
    if bundle.get("schema") != 1 or any(bundle.get("sha256", {}).get(n) != files["upstream/"+n]["sha256"].lower() for n in ("worker.js", "worker_bg.wasm")):
        raise ValueError("Gecko bundle receipt mismatch")
    return files

def save_new(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("x", encoding="utf-8") as f:
        json.dump(data, f, indent=2, sort_keys=True)
        f.write("\n")

def run(args, cwd):
    executable = shutil.which(args[0]+(".cmd" if os.name == "nt" and args[0] == "npm" else "")) or shutil.which(args[0])
    if not executable:
        raise ValueError(f"Tool unavailable: {args[0]}")
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", NO_COLOR="1")
    result = subprocess.run([executable, *args[1:]], cwd=cwd, env=env, capture_output=True, encoding="utf-8", errors="replace", timeout=300)
    return result.returncode, result.stdout, result.stderr

def json_result(out):
    # No extracting arbitrary JSON from noisy/error output; an unknown format is not a clean scan.
    doc = json.loads(out.lstrip("\ufeff"))
    if not isinstance(doc, dict):
        raise ValueError("Expected JSON object")
    return doc

def yarn_result(code, out):
    # Yarn 3.2.1 uses the npm Quick Audit v1 response and may exit zero
    # with vulnerabilities when --json is passed. Validate the actual counts.
    reports = [json_result(line) for line in out.splitlines() if line.strip()]
    candidates = [d for d in reports if "advisories" in d and "metadata" in d]
    if code not in (0,1) or len(candidates) != 1 or any(d.get("type") == "error" or "error" in d for d in reports):
        raise ValueError("Yarn audit failed or returned unsupported format")
    d = candidates[0]
    counts = d["metadata"]["vulnerabilities"]
    levels = ("info","low","moderate","high","critical")
    if any(type(counts.get(k)) is not int or counts[k]<0 for k in levels) or not isinstance(d["advisories"],dict):
        raise ValueError("Invalid Yarn advisory counts")
    total = sum(counts[k] for k in levels)
    if bool(total) != bool(d["advisories"]) or (not total and code):
        raise ValueError("Yarn advisory count/report disagreement")
    findings = [{k:a[k] for k in ("module_name","severity","title","url","vulnerable_versions","patched_versions") if k in a} for a in d["advisories"].values()]
    return {"status":"FINDINGS" if total else "CLEAN","counts":counts,"findings":findings}

def nuget_result(code, doc, stderr, expected_project, restore_output=""):
    # SDK 10/11 can omit frameworks entirely when the vulnerability filter
    # produces no rows. Require positive report identity and audit scope,
    # not merely a successful exit with empty JSON.
    if code != 0 or doc.get("version") != 1 or not isinstance(doc.get("projects"), list) or len(doc["projects"]) != 1:
        raise ValueError("NuGet scan failed or returned unknown/empty report")
    parameters = doc.get("parameters")
    sources = doc.get("sources")
    if not isinstance(parameters, str) or not {"--vulnerable","--include-transitive"} <= set(parameters.split()):
        raise ValueError("NuGet report does not confirm requested audit scope")
    if not isinstance(sources, list) or not sources or not all(isinstance(x,str) and x.strip() for x in sources):
        raise ValueError("NuGet report has no advisory sources")
    if re.search(r"NU(?:1801|1900|1905|1301)|\berror\b", stderr, re.I) or doc.get("problems") or doc.get("errors") or doc.get("warnings"):
        raise ValueError("NuGet advisory source or report problem")
    project = doc["projects"][0]
    if not isinstance(project, dict) or not isinstance(project.get("path"),str) or not project["path"]:
        raise ValueError("NuGet report missing project identity")
    if Path(project["path"]).resolve() != Path(expected_project).resolve():
        raise ValueError("NuGet report is for a different project")
    if project.get("problems") or project.get("errors") or project.get("warnings"):
        raise ValueError("Incomplete NuGet project report")
    if set(project) - {"path","frameworks","problems","errors","warnings"}:
        raise ValueError("Unexpected NuGet project fields")
    frameworks = project.get("frameworks", [])
    if not isinstance(frameworks, list):
        raise ValueError("Invalid NuGet framework report")
    findings = []
    for framework in frameworks:
        if not isinstance(framework,dict) or not isinstance(framework.get("framework"),str) or not framework["framework"] or framework.get("problems") or framework.get("errors") or framework.get("warnings"):
            raise ValueError("Incomplete NuGet framework report")
        for kind in ("topLevelPackages", "transitivePackages"):
            packages = framework.get(kind, [])
            if not isinstance(packages,list):
                raise ValueError("Invalid NuGet packages array")
            for pkg in packages:
                vulnerabilities = pkg.get("vulnerabilities")
                if not isinstance(vulnerabilities, list) or not vulnerabilities:
                    raise ValueError("Unexpected NuGet vulnerability entry")
                for advisory in vulnerabilities:
                    if not isinstance(advisory,dict) or not advisory.get("severity") or not advisory.get("advisoryurl"):
                        raise ValueError("Incomplete NuGet advisory entry")
                    findings.append({"name":pkg["id"],"version":pkg["resolvedVersion"],"framework":framework["framework"],"kind":kind,**advisory})
    # A positive restore warning must not be ignored because a filtered
    # report later appears empty or because the requested graph is incomplete.
    if re.search(r"NU(?:1801|1900|1905|1301)", restore_output, re.I):
        raise ValueError("Restore or advisory source failed")
    if not findings and re.search(r"NU190[1-4]", restore_output+"\n"+stderr, re.I):
        raise ValueError("Restore reported vulnerabilities but the audit report did not")
    return {"status": "FINDINGS" if findings else "CLEAN", "findings": findings,
            "reportShape": "frameworks" if frameworks else "no-vulnerability-rows"}

def cargo_result(code, doc):
    if doc.get("errors") or not isinstance(doc.get("vulnerabilities"), dict):
        raise ValueError("Cargo audit failed or returned unknown report")
    v = doc["vulnerabilities"]
    if type(v.get("count")) is not int or not isinstance(v.get("list"), list) or v["count"] != len(v["list"]) or v.get("found") != bool(v["count"]):
        raise ValueError("Invalid Cargo vulnerability report")
    warnings = doc.get("warnings", {})
    if code not in (0,1) or (code and not (v["count"] or warnings)):
        raise ValueError("Cargo audit unsuccessful")
    return {"status": "FINDINGS" if v["count"] or warnings else "CLEAN", "findings": v["list"], "warnings":warnings}

def audit(roots):
    results = {}
    def check(name, func):
        print(f"Auditing {name}...", flush=True)
        try:
            results[name] = func()
        except (ValueError, OSError, KeyError, TypeError, AttributeError, subprocess.TimeoutExpired) as e:
            # Don't print raw subprocess output; may contain private paths/config.
            results[name] = {"status":"INCOMPLETE", "reason": str(e) if isinstance(e, ValueError) and not isinstance(e, json.JSONDecodeError) else type(e).__name__}
        print(f"  {results[name]['status']}", flush=True)
    def yarn_scan():
        if not (roots["repo"]/"yarn.lock").is_file():
            raise ValueError("No Yarn lockfile")
        runner = roots["repo"]/".yarn/releases/yarn-3.2.1.cjs"
        if not runner.is_file():
            raise ValueError("Original pinned Yarn 3.2.1 runner absent; audit active manager manually")
        code,out,err = run(["node",str(runner),"npm","audit","--all","--recursive","--json"],roots["repo"])
        return yarn_result(code,out)
    check("yarn", yarn_scan)
    for rel in PROJECTS:
        def nuget_scan(rel=rel):
            path = roots["repo"]/rel
            if not path.is_file():
                raise ValueError("Project missing: "+rel)
            # Restore explicitly so stale assets aren't treated as current. No lockfile creation.
            cmd = ["dotnet","restore",str(path),"-p:Configuration=Release","-p:NuGetAudit=true","-p:NuGetAuditMode=all"]
            if not path.with_name("packages.lock.json").is_file():
                raise ValueError("Missing NuGet lock: "+rel)
            cmd += ["--locked-mode"]
            code,out,err = run(cmd, path.parent)
            if code or re.search(r"NU(?:1801|1900|1905|1301)",out+err,re.I):
                raise ValueError("Restore or advisory source failed; run dotnet restore manually to diagnose")
            restore_output = out+"\n"+err
            code,out,err = run(["dotnet","package","list","--project",str(path),"--no-restore","--include-transitive","--vulnerable","--format","json","--output-version","1"], path.parent)
            result = nuget_result(code,json_result(out),err,path,restore_output)
            result["lockPresent"] = path.with_name("packages.lock.json").is_file()
            return result
        check(f"repo/{rel}",nuget_scan)
    def cargo_scan():
        if "gecko" not in roots or not (roots["gecko"]/"Cargo.lock").is_file():
            raise ValueError("Supply matching Gecko source and Cargo.lock with --gecko-root")
        code,out,err = run(["cargo","audit","--json"], roots["gecko"])
        return cargo_result(code,json_result(out))
    check("gecko-rust",cargo_scan)
    return {"schema":1,"createdUtc":now(),"checks":results,"scopeNote":"Audit of declared/resolved package graphs only; vendored JavaScript, WASM provenance, SDK/runtime, and actual deployment still require independent review."}

def status(report):
    states = {r["status"] for r in report["checks"].values()}
    return 2 if "INCOMPLETE" in states else 1 if "FINDINGS" in states else 0


def expected_paths(repo):
    # Historical logical vendor keys are kept for existing external pin files.
    # Gecko is checked at its actual build input, not a stale installed copy.
    return {
        rel: record(repo / ("tools/wasm/upstream/" + Path(rel).name)
                    if rel.startswith("js/iso-patcher/upstream/") else repo / CLIENT / rel)
        for rel in sorted(UNRESOLVED | REGISTRY_MEMBERS)
    }

def manual_pins(pins, actual):
    """Only attest an exact expected digest supplied from separately reviewed evidence."""
    if pins is None:return {}
    doc=read(pins)
    if doc.get("schema")!=1 or not isinstance(doc.get("files"),dict):
        raise ValueError("Invalid external provenance pins")
    results={}
    for rel, item in doc["files"].items():
        if rel not in UNRESOLVED or not isinstance(item,dict):
            raise ValueError("Unexpected external pin: "+rel)
        sha=item.get("sha256")
        if not isinstance(sha,str) or not re.fullmatch(r"[0-9a-fA-F]{64}",sha):
            raise ValueError("Invalid external digest: "+rel)
        if not isinstance(item.get("evidence"),str) or not item["evidence"].strip():
            raise ValueError("Describe independently reviewed source/attestation: "+rel)
        if actual[rel]["sha256"] != sha.upper():
            raise ValueError("External provenance digest mismatch: "+rel)
        results[rel]={"status":"OPERATOR_PIN_MATCH","sha256":sha.upper(),"evidence":item["evidence"]}
    return results

def vendor_report(repo, archives, pins=None, executor=run):
    from locked import require_same

    client=repo/CLIENT
    actual=expected_paths(repo)
    checks={}
    for package,(archive,members) in vendors.PACKAGES.items():
        if archives is None:
            for rel in members.values():
                checks[rel]={"status":"UNASSESSED","reason":"Registry archive not supplied"}
            continue
        try:
            code,out,err=executor(["npm","view",package,"dist.integrity","--json","--registry=https://registry.npmjs.org/"],archives)
            if code: raise ValueError("Registry metadata request failed")
            sri=json.loads(out)
            verified=vendors.verify_archive(archives/archive,sri,members,client)
            if {x["file"] for x in verified} != set(members.values()):
                raise ValueError("Incomplete vendor comparison")
            for item in verified:
                rel=item["file"]
                if item["sha256"]!=actual[rel]["sha256"]:raise ValueError("Vendor changed during verification")
                checks[rel]={"status":"REGISTRY_MATCH","package":package,"tarballIntegrity":sri,**item}
            print("PASS:",package)
        except (ValueError,OSError,subprocess.TimeoutExpired,vendors.tarfile.TarError) as e:
            print("REVIEW:",package,str(e))
            for rel in members.values(): checks[rel]={"status":"REVIEW_REQUIRED","reason":type(e).__name__}
    manual=manual_pins(pins,actual)
    for rel in sorted(UNRESOLVED):
        checks[rel]=manual.get(rel,{"status":"UNASSESSED","reason":"Independent upstream evidence not supplied"})
    require_same(actual,expected_paths(repo),"Vendor assets")
    return {"schema":1,"createdUtc":now(),"files":actual,"checks":checks,
            "scopeNote":"Registry evidence checks distribution bytes, not independent publisher authenticity. Operator pins attest reviewed evidence; not cryptographic signature verification."}

# Inventory the restricted pattern subset used by this repository's .dockerignore.
# This is not a general Dockerignore implementation. Fail closed on unsupported
# patterns; Docker itself still controls the actual build context.
def context_rules(repo):
    if (repo / "Dockerfile.dockerignore").exists() or unsafe(repo / "Dockerfile.dockerignore"):
        raise ValueError("Overriding Dockerfile.dockerignore is not supported")
    path = repo / ".dockerignore"
    record(path)
    lines = [line.strip() for line in path.read_text(encoding="utf-8-sig").splitlines()
             if line.strip() and not line.lstrip().startswith("#")]
    if not lines or lines[0] != "**":
        raise ValueError("Expected deny-by-default Docker context")
    rules = []
    for line in lines:
        include = line.startswith("!")
        pattern = line[1:] if include else line
        if not re.fullmatch(r"[A-Za-z0-9_./*\-]+", pattern) or any(
            part in ("", ".", "..") for part in pattern.split("/")
        ):
            raise ValueError("Unsupported Dockerignore rule: " + line)
        # Current context uses ** only as a complete path component.
        if any("**" in part and part != "**" for part in pattern.split("/")):
            raise ValueError("Unsupported recursive wildcard: " + line)
        regex = ""
        for i, part in enumerate(pattern.split("/")):
            if part == "**":
                if i == len(pattern.split("/")) - 1:
                    regex += ".*"
                else:
                    regex += "(?:[^/]+/)*"
            else:
                regex += re.escape(part).replace(r"\*", "[^/]*")
                if i < len(pattern.split("/")) - 1:
                    regex += "/"
        rules.append((include, pattern, re.compile(regex + r"\Z")))
    return rules


def included(rel, rules):
    result = False
    for include, _, regex in rules:
        if regex.fullmatch(rel):
            result = include
    return result


def safe_record(repo, rel):
    path = repo / rel
    # Refuse linked ancestors too, not only the leaf.
    for parent in path.parents:
        if parent == repo:
            break
        if unsafe(parent):
            raise ValueError("Linked input directory: " + str(parent))
    private = {".git", "node_modules", "bin", "obj", "volume", "secrets",
               "seed.bin", "input.json", "jwt_secret", "api_secret",
               "seedhash_secret", "env_config"}
    suffixes = PRIVATE_SUFFIX | {".gcz", ".pem", ".key", ".pfx", ".p12",
                                  ".log", ".sqlite", ".db", ".zip", ".7z"}
    if path.suffix.lower() in suffixes or any(
        part.lower() in private or part.lower().startswith(".env")
        for part in Path(rel).parts
    ):
        raise ValueError("Private input refused: " + rel)
    return record(path)


def tracked(roots, include_runtime=False):
    from locked import relative_inputs
    repo = roots["repo"]
    files = relative_inputs(roots)
    rules = context_rules(repo)
    # Enumerate positive patterns only. Final exclusions still win.
    for include, pattern, _ in rules:
        if not include:
            continue
        for path in repo.glob(pattern):
            rel = path.relative_to(repo).as_posix()
            if not included(rel, rules):
                continue
            if unsafe(path):
                raise ValueError("Linked Docker context entry: " + rel)
            if path.is_file():
                files["repo/" + rel] = safe_record(repo, rel)
            else:
                raise ValueError("Expected a file in Docker context allowlist: " + rel)

    # Host-only deployment and verification inputs (never .env or keys).
    for rel in (
        ".dockerignore", "Dockerfile", "stack.yml", "docker-compose.build.yml",
        "packages/build-scripts/image.js", "packages/build-scripts/deploy.js",
        "packages/build-scripts/wasm.js", "packages/build-scripts/integrity.js",
        "packages/build-scripts/util/envFromYaml.js",
        "tools/integrity/integrity.py", "tools/integrity/locked.py",
        "tools/integrity/vendors.py", "tools/integrity/external-pins.example.json",
        "tools/container/check.py", "tools/container/new-test-secrets.py",
    ):
        files["repo/" + rel] = safe_record(repo, rel)

    # Required source inputs must actually be included by the context policy.
    required = (
        "package.json", "yarn.lock", ".yarnrc.yml", "Dockerfile",
        "packages/server/src/server.ts", "packages/server/src/browserSecurity.ts",
        "packages/client/index.html", "packages/client/getseed.html",
        "packages/client/js/iso-patcher/app.mjs",
        "packages/client/js/iso-patcher/iso-data.mjs",
        "patches/patch-catalog.json", "mod_assets/manifest.jsonc",
        "IsoPatcher/patch_files/dzx_patches.jsonc",
        "IsoPatcher/patch_files/bmg_patches.jsonc",
        "tools/wasm/stage.py", "tools/wasm/stage-public.py",
        "tools/wasm/release_tools.py", "tools/wasm/upstream/bundle.json",
        "tools/wasm/upstream/worker.js", "tools/wasm/upstream/worker_bg.wasm",
        "tools/container/support/bootstrap.cjs",
        "tools/container/support/runtime-probe.cjs",
        "tools/container/support/Probe.cs", *PROJECTS,
        *(str(Path(p).with_name("packages.lock.json")).replace("\\", "/") for p in PROJECTS),
        *(CLIENT + "/" + rel for rel in REQUIRED_VENDOR),
    )
    for rel in required:
        if not included(rel, rules) or "repo/" + rel not in files:
            raise ValueError("Required Docker input absent: " + rel)
    bundle = read(repo / "tools/wasm/upstream/bundle.json")
    for name in ("worker.js", "worker_bg.wasm"):
        if bundle.get("schema") != 1 or bundle.get("sha256", {}).get(name) != files[
            "repo/tools/wasm/upstream/" + name]["sha256"].lower():
            raise ValueError("Gecko source bundle receipt mismatch")

    if include_runtime:
        prefix = "repo/" + CLIENT + "/js/iso-patcher/"
        for rel, info in verify_release(repo / CLIENT / "js/iso-patcher").items():
            files[prefix + rel] = info
    if "gecko" in roots:
        for name in ("Cargo.toml", "Cargo.lock"):
            files["gecko/" + name] = record(roots["gecko"] / name)
    return files


def print_audit(report):
    for name, item in report["checks"].items():
        for finding in item.get("findings", []):
            print(name + ":", json.dumps(finding, ensure_ascii=True))
        if item["status"] == "INCOMPLETE":
            print("OPEN:", name, item.get("reason", "Review required"))


def audit_locked(roots):
    from locked import relative_inputs, require_same
    before = relative_inputs(roots)
    gecko = {n: record(roots["gecko"] / n) for n in ("Cargo.toml", "Cargo.lock")} if "gecko" in roots else None
    report = audit(roots)
    require_same(before, relative_inputs(roots), "Dependency inputs")
    if gecko is not None:
        require_same(gecko, {n: record(roots["gecko"] / n) for n in gecko}, "Gecko source manifest/lock")
    report["lockedInputFiles"] = before
    print_audit(report)
    return report


def baseline(roots, archives=None, pins=None, include_runtime=False):
    from locked import check, require_same
    before = tracked(roots, include_runtime)
    versions = check(roots)
    scan = audit_locked(roots)
    checks = scan["checks"]
    if any(checks.get(k, {}).get("status") != "CLEAN"
           for k in ("yarn", *(f"repo/{p}" for p in PROJECTS))):
        raise ValueError("Node/.NET audit not clean; resolve findings or incomplete scans first")
    if checks["gecko-rust"]["status"] not in ("CLEAN", "INCOMPLETE"):
        raise ValueError("Gecko audit has findings; review before creating baseline")
    vendor = vendor_report(roots["repo"], archives, pins)
    require_same(before, tracked(roots, include_runtime), "Source baseline")
    unresolved = [rel for rel, item in vendor["checks"].items()
                  if item["status"] not in ("REGISTRY_MATCH", "OPERATOR_PIN_MATCH")]
    if checks["gecko-rust"]["status"] != "CLEAN":
        unresolved.append("Matching Gecko Rust audit")
    unresolved += [
        "CDN assets are outside local byte verification",
        "Independent upstream authenticity and source-to-binary linkage",
        "Actual image/OS/runtime scan and deployment review",
    ]
    return {
        "schema": 4, "approval": "CANDIDATE_ONLY", "createdUtc": now(),
        "scope": {"localRuntime": include_runtime, "geckoManifests": "gecko" in roots},
        "files": before, "versions": versions, "audit": scan,
        "vendors": vendor, "unresolved": unresolved,
    }


def verify_baseline(roots, path):
    from locked import require_same
    data = read(path)
    if data.get("schema") != 4 or data.get("approval") != "CANDIDATE_ONLY":
        raise ValueError("Expected schema 4 baseline; older release receipts are historical")
    scope = data["scope"]
    if type(scope["localRuntime"]) is not bool or scope["geckoManifests"] != ("gecko" in roots):
        raise ValueError("Baseline scope mismatch; supply matching --gecko-root if used")
    actual = tracked(roots, scope["localRuntime"])
    require_same(data["files"], actual, "Source baseline")
    return len(actual)


def external_output(repo, path):
    if path is None:
        return
    if path.exists() or unsafe(path):
        raise ValueError("Choose a new evidence filename")
    try:
        path.resolve().relative_to(repo)
    except ValueError:
        return
    raise ValueError("Store evidence outside the repository")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-root", type=Path, required=True)
    parser.add_argument("--gecko-root", type=Path)
    sub = parser.add_subparsers(dest="action", required=True)
    audit_parser = sub.add_parser("audit")
    audit_parser.add_argument("report", type=Path, nargs="?")
    b = sub.add_parser("baseline")
    b.add_argument("baseline", type=Path)
    b.add_argument("--archives", type=Path)
    b.add_argument("--external-pins", type=Path)
    b.add_argument("--include-runtime", action="store_true")
    v = sub.add_parser("verify")
    v.add_argument("baseline", type=Path)
    for command in (audit_parser, b, v):
        command.add_argument("--gecko-root", type=Path, default=argparse.SUPPRESS)
    sub.add_parser("verify-runtime")
    args = parser.parse_args()
    roots = {"repo": args.repo_root.resolve()}
    if args.gecko_root:
        roots["gecko"] = args.gecko_root.resolve()
    try:
        if args.action == "audit":
            external_output(roots["repo"], args.report)
            from locked import check
            check(roots)
            report = audit_locked(roots)
            if args.report:
                save_new(args.report, report)
            result = status(report)
            print("Dependency audit:", {0:"CLEAN", 1:"FINDINGS", 2:"INCOMPLETE"}[result])
            return result
        if args.action == "baseline":
            external_output(roots["repo"], args.baseline)
            data = baseline(roots, args.archives.resolve() if args.archives else None, args.external_pins, args.include_runtime)
            save_new(args.baseline, data)
            print(f"Recorded {len(data['files'])} files; CANDIDATE_ONLY")
            for item in data["unresolved"]:
                print("OPEN:", item)
        elif args.action == "verify":
            print(f"PASS: {verify_baseline(roots, args.baseline)} source files match (integrity only)")
        else:
            files = verify_release(roots["repo"] / CLIENT / "js/iso-patcher")
            print(f"PASS: {len(files)} installed runtime files match receipt (integrity only)")
    except (ValueError, OSError, KeyError, TypeError, AttributeError, subprocess.TimeoutExpired) as exc:
        print("FAIL:", exc, file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
