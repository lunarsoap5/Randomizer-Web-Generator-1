"""Build/verify immutable public release receipts. No ISO or seed files permitted."""
import hashlib,json,re
from pathlib import Path
MANIFEST='release-manifest.json'
def digest(path):
    h=hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda:f.read(1024*1024),b''):h.update(block)
    return h.hexdigest().upper()
def safe_tree(root):
    if not root.is_dir() or root.is_symlink():raise ValueError(f'Invalid release directory: {root}')
    for p in root.rglob('*'):
        name=p.name.lower()
        if p.is_symlink() or name in ('seed.bin','input.json','.env') or name.startswith('.env.') or p.suffix.lower() in ('.iso','.gcm','.rvz','.gci'):
            raise ValueError(f'Private or symlinked path: {p}')
        if p.is_file():yield p
def snapshot(root):
    return {p.relative_to(root).as_posix():{'bytes':p.stat().st_size,'sha256':digest(p)} for p in sorted(safe_tree(root)) if p.relative_to(root).as_posix()!=MANIFEST}
def write_receipt(root):
    (root/MANIFEST).write_text(json.dumps({'schema':1,'files':snapshot(root)},indent=2)+'\n',encoding='utf-8')
def verify_receipt(root):
    p=root/MANIFEST
    if p.is_symlink() or not p.is_file():raise ValueError('Missing release receipt')
    m=json.loads(p.read_text(encoding='utf-8'))
    if m.get('schema')!=1 or m.get('files')!=snapshot(root):raise ValueError('Release receipt mismatch; rebuild instead of copying modified files')
