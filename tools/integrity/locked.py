"""Explicit lock creation and immutable local release builds. No dependency upgrades."""
import argparse
import os
from pathlib import Path
import re
import subprocess
import sys
from integrity import (
    PROJECTS, NATIVE_PROJECT, PATCHER_PROJECT, WASM_PROJECT,
    now, read, record, run, save_new, unsafe,
)

YARN_RUNNER = ".yarn/releases/yarn-3.2.1.cjs"
AUDIT_WARNINGS = re.compile(r"\bNU(?:1801|190[0-5]|1301)\b", re.I)

def guarded_file(p):
    if not p.is_file() or unsafe(p):
        raise ValueError(f"Missing or linked file: {p}")
    return p

def project_paths(roots, target=None):
    repo = roots["repo"]
    if target is None:
        projects = PROJECTS
    elif target == "wasm":
        projects = (PATCHER_PROJECT, WASM_PROJECT)
    elif target == "native":
        projects = (PATCHER_PROJECT, NATIVE_PROJECT)
    else:
        raise ValueError(f"Unknown build target: {target}")
    return [guarded_file(repo / project) for project in projects]

def lock_path(p):
    return p.with_name("packages.lock.json")

def validate_lock(p):
    doc = read(guarded_file(p))
    if type(doc.get("version")) is not int or doc["version"] < 1 or not isinstance(doc.get("dependencies"),dict):
        raise ValueError(f"Invalid NuGet lock: {p}")
    for target, packages in doc["dependencies"].items():
        if not isinstance(packages,dict): raise ValueError("Invalid NuGet lock target")
        for name, pkg in packages.items():
            if not isinstance(pkg,dict) or not isinstance(pkg.get("type"),str):
                raise ValueError(f"Invalid dependency entry: {name}")
            if pkg["type"].lower() != "project" and (not pkg.get("resolved") or not pkg.get("contentHash")):
                raise ValueError(f"Unresolved or unhashed NuGet package: {name}")
    return record(p)

def yarn_inputs(root):
    names = ["package.json","yarn.lock", ".yarnrc.yml", YARN_RUNNER]
    # Reject a second manager's lock, rather than silently ship a different graph.
    if any((root/n).exists() for n in ("package-lock.json","npm-shrinkwrap.json")):
        raise ValueError("Unexpected npm lockfile; resolve which graph controls deployment")
    for p in sorted((root/"packages").glob("*/package.json")):
        names.append(p.relative_to(root).as_posix())
    return {str(root/name): record(guarded_file(root/name)) for name in names}

def locks(projects, require=True):
    out = {}
    for project in projects:
        path = lock_path(project)
        if path.exists() or unsafe(path):
            out[str(path)] = validate_lock(path)
        elif require:
            raise ValueError(f"Missing lockfile: {path}; run init first")
    return out

def manifest_inputs(roots, projects):
    found={}
    # Hash build and dependency inputs at project and intermediate directories,
    # not user environment files or generator data.
    names=("global.json","Directory.Packages.props","Directory.Build.props","Directory.Build.targets","NuGet.Config","nuget.config")
    for project in projects:
        found[str(project)]=record(project)
        root=roots["repo"]
        folder=project.parent
        while True:
            for name in names:
                path=folder/name
                if path.exists() or unsafe(path):
                    found[str(path)]=record(guarded_file(path))
            if folder==root:break
            folder=folder.parent
    return found

def relative_inputs(roots):
    repo = roots["repo"]
    projects = project_paths(roots)
    absolute = {
        **locks(projects),
        **manifest_inputs(roots, projects),
        **yarn_inputs(repo),
    }
    return {
        "repo/" + Path(path).relative_to(repo).as_posix(): info
        for path, info in absolute.items()
    }

def require_same(before, after, label):
    if before != after:
        changed = sorted(k for k in before.keys() | after.keys() if before.get(k)!=after.get(k))
        raise ValueError(f"{label} changed during locked operation: "+", ".join(changed[:8]))

def invoke(args, cwd, *, audit=False):
    print("Running:", " ".join(str(a) for a in args), flush=True)
    code,out,err = run([str(a) for a in args],cwd)
    if out: print(out.rstrip(),flush=True)
    if err: print(err.rstrip(),file=sys.stderr,flush=True)
    if code:
        raise ValueError(f"Command failed with exit {code}; inspect local output")
    if audit and AUDIT_WARNINGS.search(out+"\n"+err):
        raise ValueError("NuGet restore has vulnerability or source warnings; do not publish")
    return out.strip()

def restore(project, locked, executor=invoke):
    # Same configuration / RID as the csproj's Release publish (Production
    # declares browser-wasm itself). Do not introduce RID-specific overrides.
    args = ["dotnet","restore", str(project),"--locked-mode" if locked else "--use-lock-file",
            "-p:Configuration=Release","-p:NuGetAudit=true","-p:NuGetAuditMode=all"]
    executor(args,project.parent,audit=True)

def init(roots, executor=invoke):
    ps=project_paths(roots)
    if not ps: raise ValueError("No project roots supplied")
    original=locks(ps,False)
    for p in ps:
        current=locks(ps,False)
        # Existing locks never get intentionally regenerated by this command.
        restore(p,str(lock_path(p)) in current,executor)
        after=locks(ps,False)
        require_same(current,{k:after[k] for k in current if k in after},"Existing NuGet lock")
        if str(lock_path(p)) not in after:
            raise ValueError(f"Restore did not create {lock_path(p)}")
    final=locks(ps)
    require_same(original,{k:final[k] for k in original if k in final},"Existing NuGet lock")
    print(f"PASS: {len(final)} NuGet locks present. Review and commit the new files.")

def immutable_yarn(root, executor=invoke):
    original=yarn_inputs(root)
    # Use the project's checked-in launcher, not a global yarn or npm install.
    # Yarn validates lockfile checksums using the supported default behavior.
    if os.environ.get("YARN_CHECKSUM_BEHAVIOR","throw").lower() != "throw":
        raise ValueError("Refusing non-strict Yarn checksum behavior")
    old=os.environ.get("YARN_CHECKSUM_BEHAVIOR")
    os.environ["YARN_CHECKSUM_BEHAVIOR"]="throw"
    try:
        executor(["node",str(root/YARN_RUNNER),"install","--immutable"],root)
    finally:
        if old is None: os.environ.pop("YARN_CHECKSUM_BEHAVIOR",None)
        else: os.environ["YARN_CHECKSUM_BEHAVIOR"]=old
    require_same(original,yarn_inputs(root),"Yarn input")
    return original

def check(roots, executor=invoke, report=None):
    repo = roots["repo"]
    projects = project_paths(roots)
    before = relative_inputs(roots)

    for project in projects:
        restore(project, True, executor)
        require_same(before, relative_inputs(roots), "Dependency input")

    immutable_yarn(repo, executor)
    require_same(before, relative_inputs(roots), "Dependency input")

    versions = {
        "node": executor(["node", "--version"], repo),
        "yarn": executor(["node", str(repo / YARN_RUNNER), "--version"], repo),
        "dotnetSdk": executor(["dotnet", "--version"], repo),
    }

    require_same(before, relative_inputs(roots), "Dependency input")
    if report is not None:
        save_new(report, {
            "schema": 1,
            "createdUtc": now(),
            "status": "LOCKED_CHECK_PASSED",
            "files": before,
            "versions": versions,
        })

    print(f"PASS: {len(projects)} locked NuGet restores and immutable Yarn install; input hashes unchanged")
    return versions

def publish(roots, target, output, executor=invoke):
    repo = roots["repo"]
    projects = project_paths(roots, target)
    before = locks(projects)
    manifest_before = manifest_inputs(roots, projects)

    if output.exists() or unsafe(output):
        raise ValueError("Publish output already exists; choose a new directory")

    if target == "native":
        before_yarn = immutable_yarn(repo, executor)
        executor(["node", str(repo / YARN_RUNNER), "workspace", "server", "run", "build"], repo)
        require_same(before_yarn, yarn_inputs(repo), "Yarn input")

    # Restore dependencies first and the entry project last.
    for project in projects:
        restore(project, True, executor)
        require_same(before, locks(projects), "NuGet lock")
        require_same(manifest_before, manifest_inputs(roots, projects), "Project manifest")

    entry = projects[-1]
    executor(
        ["dotnet", "publish", str(entry), "-c", "Release", "--no-restore", "-o", str(output)],
        entry.parent,
        audit=True,
    )

    require_same(before, locks(projects), "NuGet lock")
    if not output.is_dir() or unsafe(output):
        raise ValueError("Publish did not produce a regular output directory")
    if target == "native":
        require_same(before_yarn, yarn_inputs(repo), "Yarn input")
    require_same(manifest_before, manifest_inputs(roots, projects), "Project manifest")
    print(f"PASS: locked {target} release publish: {output}")

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-root", type=Path, required=True)
    sub = parser.add_subparsers(dest="action", required=True)
    sub.add_parser("init")
    check_parser = sub.add_parser("check")
    check_parser.add_argument("--report", type=Path, required=True)

    for action in ("wasm-publish", "native-build"):
        build_parser = sub.add_parser(action)
        build_parser.add_argument("--output", type=Path, required=True)

    args = parser.parse_args()
    roots = {"repo": args.repo_root.resolve()}
    try:
        if args.action == "init":
            init(roots)
        elif args.action == "check":
            if args.report.exists() or unsafe(args.report):
                raise ValueError("Choose a new report filename")
            check(roots, report=args.report)
        else:
            target = "wasm" if args.action == "wasm-publish" else "native"
            publish(roots, target, args.output.absolute())
    except (ValueError, OSError, KeyError, TypeError, subprocess.TimeoutExpired) as exc:
        print("FAIL:", exc, file=sys.stderr)
        return 2
    return 0
if __name__=="__main__":
    sys.exit(main())
