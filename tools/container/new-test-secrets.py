"""Create independent staging-only keys; never overwrite or print keys."""
import os
from pathlib import Path
import secrets
import sys
if len(sys.argv)!=2:
    raise SystemExit("Usage: new-test-secrets.py PRIVATE_EXISTING_DIRECTORY")
root=Path(sys.argv[1])
if not root.is_dir() or root.is_symlink() or getattr(root.lstat(),"st_file_attributes",0)&0x400:
    raise SystemExit("Need existing private, non-linked directory")
names=("jwt_secret","api_secret","seedhash_secret")
if any((root/n).exists() or (root/n).is_symlink() for n in names):
    raise SystemExit("Refusing to overwrite an existing key")
for name in names:
    fd=os.open(root/name,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
    with os.fdopen(fd,"w",encoding="ascii") as f:f.write(secrets.token_hex(32))
print("PASS: created three staging-only keys; no values printed")
