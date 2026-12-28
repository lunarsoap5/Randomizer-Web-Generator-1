"""Stage only the production runtime, reviewed public definitions and pinned static patches."""
import argparse,json,re,shutil,subprocess,sys,tempfile,zipfile
from pathlib import Path
from release_tools import digest,safe_tree,write_receipt,verify_receipt
HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]

JS_SOURCE = REPO / "packages/client/js/iso-patcher"

GENERATED = (
    "_framework",
    "patches",
    "upstream",
    "public",
    "patch-catalog.json",
    "release-manifest.json",
)
MAX=64*1024*1024
HASH=re.compile(r'[A-F0-9]{64}')
MODULES='app assets download errors gecko-worker iso-data pipeline storage worker'.split()
def catalog(path):
    data=json.loads(path.read_text(encoding='utf-8'));r=data.get('releases')
    if data.get('schema')!=1 or not isinstance(r,list) or not 1<=len(r)<=16:raise ValueError('Invalid catalog')
    ids=set();keys=set();files=set()
    for x in r:
        if not re.fullmatch(r'[A-Za-z0-9_-]{1,40}',x['id']) or not re.fullmatch(r'[A-Za-z0-9_-]+\.patch',x['file']):raise ValueError('Invalid release file/id')
        if x['gameId']!='GZ2E01' or x['region']!='USA' or x['bytes']!=1459978240 or x['disc']!=0 or type(x['revision'])!=int or not 0<=x['revision']<=255:raise ValueError('Unsupported release')
        if not all(HASH.fullmatch(x[k]) for k in ('sha256','sourceDol','outputDol')) or x['sourceDol']==x['outputDol']:raise ValueError('Invalid release digest')
        key=(x['gameId'],x['disc'],x['revision'])
        if x['id'] in ids or key in keys or x['file'] in files:raise ValueError('Duplicate release')
        ids.add(x['id']);keys.add(key);files.add(x['file'])
    return data
def verify_patch(path,release):
    if not path.is_file() or path.is_symlink() or not 22<=path.stat().st_size<=MAX or digest(path)!=release['sha256']:raise ValueError(f'Static patch hash/size mismatch: {path}')
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        if len(names)!=len(set(names)) or not {'start_dol.bs.gz2','RomHack.toml'}.issubset(names) or any(not re.fullmatch(r'(?:start_dol\.bs\.gz2|change[0-9]+\.bs\.gz2|RomHack\.toml)',n) for n in names):raise ValueError('Unexpected static delta ZIP members')
        if sum(i.file_size for i in z.infolist())>256*1024*1024 or z.testzip() is not None:raise ValueError('Invalid static delta ZIP')

def install_generated(staged, destination):
    source_files = {
        f"{module}.mjs" for module in MODULES
    }

    source_files.add("download-sw.js")

    allowed = source_files | set(GENERATED)

    # Do not accept unexpected files or linked paths.
    list(safe_tree(destination))

    for path in destination.iterdir():
        if path.name not in allowed:
            raise ValueError(
                f"Unexpected runtime entry: {path}"
            )

    # Ensure the editable source has not changed during staging.
    for name in source_files:
        if digest(staged / name) != digest(destination / name):
            raise ValueError(
                f"JavaScript changed during build: {name}"
            )

    verify_receipt(staged)

    backup = Path(
        tempfile.mkdtemp(
            prefix="tp-runtime-backup-",
            dir=REPO
        )
    )

    moved = []
    installed = []

    try:
        # Temporarily move the previous generated artifacts.
        for name in GENERATED:
            current = destination / name

            if current.exists():
                saved = backup / name
                current.rename(saved)
                moved.append((current, saved))

        # Install the newly generated artifacts.
        for name in GENERATED:
            source = staged / name
            target = destination / name

            source.rename(target)
            installed.append((source, target))

        # Verify the complete installed runtime.
        verify_receipt(destination)

    except BaseException:
        # Restore the previous generated release.
        for source, target in reversed(installed):
            target.rename(source)

        for original, saved in reversed(moved):
            saved.rename(original)

        shutil.rmtree(backup)
        raise

    shutil.rmtree(backup)

    print(f"Installed generated WASM runtime: {destination}")

def build(framework,assets,definitions,patch_root,upstream,site):
    if site.resolve() != JS_SOURCE.resolve():
        raise ValueError("Unexpected browser runtime destination")

    if not site.is_dir() or site.is_symlink():
        raise ValueError("Missing or linked client source directory")
    if not (framework/'dotnet.js').is_file():raise ValueError('Missing published framework')
    list(safe_tree(framework))
    data = catalog(REPO / 'patches' / 'patch-catalog.json')
    for r in data['releases']:verify_patch(patch_root/r['file'],r)
    bundle=json.loads((upstream/'bundle.json').read_text(encoding='utf-8'))
    if bundle.get('schema')!=1:raise ValueError('Invalid upstream bundle')
    for name in ('worker.js','worker_bg.wasm'):
        path=upstream/name
        if not path.is_file() or path.is_symlink() or digest(path).lower()!=bundle['sha256'][name]:raise ValueError(f'Upstream bundle hash mismatch: {name}')
    if (upstream/'bundle.json').is_symlink():raise ValueError('Symlinked bundle')
    site.parent.mkdir(parents=True,exist_ok=True)
    temp = Path(
        tempfile.mkdtemp(
            prefix="tp-prod-stage-",
            dir=REPO
        )
    )
    try:
        shutil.copytree(framework,temp/'_framework')
        for module in MODULES:
            shutil.copyfile(
                JS_SOURCE / f'{module}.mjs',
                temp / f'{module}.mjs'
            )

            shutil.copyfile(
                JS_SOURCE / 'download-sw.js',
                temp / 'download-sw.js'
            )
        for folder in ('patches','upstream'):(temp/folder).mkdir()
        for r in data['releases']:shutil.copyfile(patch_root/r['file'],temp/'patches'/r['file'])
        (temp/'patch-catalog.json').write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
        for name in ('bundle.json','worker.js','worker_bg.wasm'):shutil.copyfile(upstream/name,temp/'upstream'/name)
        subprocess.run([sys.executable,str(HERE/'stage-public.py'),str(definitions),str(assets),str(temp)],check=True)
        write_receipt(temp)
        verify_receipt(temp)

        install_generated(temp, site)
    finally:
        shutil.rmtree(temp, ignore_errors=True)
    print(f'Production release: {site}')
def main():
    p=argparse.ArgumentParser()
    for name in ('framework','assets','definitions','patch-root','upstream','site'):p.add_argument('--'+name,type=Path,required=True)
    a=p.parse_args();build(a.framework,a.assets,a.definitions,a.patch_root,a.upstream,a.site)
if __name__=='__main__':main()
