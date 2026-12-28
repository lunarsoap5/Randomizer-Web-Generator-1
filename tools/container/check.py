"""Check the HTTP security policy of a running generator.

Swarm runtime controls are verified by packages/build-scripts/deploy.js.
"""
import argparse
import json
import sys
from urllib.request import Request,build_opener,HTTPRedirectHandler
from urllib.error import HTTPError
from urllib.parse import urlsplit

def require(ok,msg):
    if not ok: raise ValueError(msg)
class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs): return None

def http(origin):
    origin=origin.rstrip("/")
    u=urlsplit(origin)
    require(u.scheme in ("http","https") and u.netloc and not u.path and not u.query and not u.fragment,"Specify origin only")
    require(u.scheme=="https" or u.hostname in ("localhost","127.0.0.1","::1"),"Plain HTTP only allowed for local smoke")
    opener=build_opener(NoRedirect())
    def get(path,method="GET",data=None,headers=None):
        req=Request(origin+path,data=data,headers=headers or {},method=method)
        try: return opener.open(req,timeout=15)
        except HTTPError as e: return e
    for path,worker in (("/",False),("/js/iso-patcher/worker.mjs",True),("/js/iso-patcher/gecko-worker.mjs",True)):
        with get(path,headers={"User-Agent": "TPRandomizer deployment check"}) as r:
            require(r.status==200,f"Unexpected status for {path}: {r.status}")
            policies=r.headers.get_all("Content-Security-Policy",[])
            require(len(policies)==1 and "default-src 'none'" in policies[0] and ("'unsafe-eval'" in policies[0])==worker,"Missing/duplicate/wrong CSP")
            require(r.headers.get("X-Content-Type-Options")=="nosniff","Missing nosniff")
            if u.scheme=="https":require("max-age=" in r.headers.get("Strict-Transport-Security",""),"Missing HSTS")
    with get("/js/iso-patcher/release-manifest.json") as r:
        require(r.status==200 and json.load(r)["schema"]==1,"Runtime manifest unavailable")
    with get("/api/final/resolved-iso-data","POST",b"{}",{"Content-Type":"application/json"}) as r:
        require(r.status in (401,403),"Unauthenticated final API not denied")
    with get("/api/final/resolved-iso-data","POST",b"{}",{"Content-Type":"application/json","Origin":"https://invalid.example"}) as r:
        require(r.status==403,"Cross-origin API not denied")
    for path in ("/.env","/env_config","/run/secrets/jwt_secret","/data/input.json","/js/patcher/worker.js","/js/iso-patcher/seed.bin"):
        with get(path) as r: require(r.status in (403,404),f"Unexpected private/retired path: {path} ({r.status})")
    if u.scheme=="https":
        with get("/api/final/resolved-iso-data","POST",b"x"*33000,{"Content-Type":"application/json"}) as r:
            require(r.status==413,"Proxy body-size limit not enforced")
    print("PASS: HTTP document/worker CSP, runtime manifest, auth/origin and private path negatives")
def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="action", required=True)
    http_parser = sub.add_parser("http")
    http_parser.add_argument("origin")
    args = parser.parse_args()
    try:
        http(args.origin)
    except (OSError, ValueError, KeyError) as exc:
        print("FAIL:", exc, file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
