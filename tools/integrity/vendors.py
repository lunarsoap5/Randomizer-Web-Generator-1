"""Verify locally hosted browser vendor files against registry archives.

Called by integrity.py vendors; CDN assets are outside this byte comparison.
"""
import base64
import hashlib
import hmac
import tarfile
from pathlib import Path

PACKAGES = {
    "jquery@3.6.0": (
        "jquery-3.6.0.tgz",
        {"dist/jquery.js": "js/lib/jquery-3.6.0.js"},
    ),
}


def verify_archive(path, integrity, members, client):
    if not path.is_file() or path.stat().st_size > 16*1024*1024:
        raise ValueError("Missing or oversized tarball")
    if not isinstance(integrity,str) or not integrity.startswith("sha512-"):
        raise ValueError("Expected SHA-512 registry integrity")
    actual = "sha512-"+base64.b64encode(hashlib.sha512(path.read_bytes()).digest()).decode("ascii")
    if not hmac.compare_digest(actual,integrity):
        raise ValueError("Registry tarball integrity mismatch")
    verified = []
    with tarfile.open(path,"r:gz") as t:
        entries = t.getmembers()
        for src,dst in members.items():
            matches = [m for m in entries if m.name == "package/"+src]
            if len(matches)!=1 or not matches[0].isfile() or not 0<matches[0].size<=4*1024*1024:
                raise ValueError("Unexpected tar member: "+src)
            expected = t.extractfile(matches[0]).read()
            local = (client/dst).read_bytes()
            # Permit only checkout CRLF normalization for JS/CSS, never binary fonts.
            exact = local == expected
            if not exact and not (Path(dst).suffix in (".js",".css") and local.replace(b"\r\n",b"\n")==expected.replace(b"\r\n",b"\n")):
                raise ValueError("Installed vendor differs from registry package: "+dst)
            verified.append({"file":dst,"sha256":hashlib.sha256(local).hexdigest().upper(),"lineEndingsOnly":not exact})
    return verified
