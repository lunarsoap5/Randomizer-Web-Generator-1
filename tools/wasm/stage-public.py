"""Stage only explicitly named public generator inputs; never copy an entire asset directory."""
import argparse,json,re,shutil
from pathlib import Path
MAX=64*1024*1024
TOTAL=128*1024*1024

def jsonc(s):
    # Preserve string literals including escaped quotes; discard comments; strip trailing commas outside strings.
    token=re.compile(r'"(?:\\.|[^"\\])*"|//[^\r\n]*|/\*[\s\S]*?\*/|[^"/]+|/',re.M)
    s=''.join(' ' if t.startswith(('//','/*')) else t for t in token.findall(s))
    return json.loads(re.sub(r'"(?:\\.|[^"\\])*"|,\s*(?=[}\]])',lambda m:m[0] if m[0].startswith('"') else '',s))

def flat(name):
    if not isinstance(name,str) or not name.strip() or name in ('.','..') or any(c in '/\\:' or ord(c)<32 or ord(c)==127 for c in name):raise ValueError(f'Invalid flat asset name: {name!r}')
    return name

def copy(src,dst,limit):
    if src.is_symlink() or not src.is_file() or src.stat().st_size>limit:raise ValueError(f'Missing, symlinked or oversized public input: {src}')
    shutil.copyfile(src,dst)
    return src.stat().st_size

def main():
    p=argparse.ArgumentParser();p.add_argument('patches',type=Path);p.add_argument('assets',type=Path);p.add_argument('site',type=Path);a=p.parse_args()
    public=a.site/'public'; staging=a.site/'public-production-staging'
    if public.exists() or staging.exists():raise ValueError('Public staging path already exists. Remove only the generated public directory before rebuilding.')
    staging.mkdir();(staging/'assets').mkdir()
    try:
        for name in ('dzx_patches.jsonc','bmg_patches.jsonc'):copy(a.patches/name,staging/name,4*1024*1024)
        copy(a.assets/'manifest.jsonc',staging/'manifest.jsonc',4*1024*1024)
        manifest=jsonc((staging/'manifest.jsonc').read_text(encoding='utf-8-sig'))
        names=list(dict.fromkeys([flat(f['FileName']) for group in manifest for f in group['Files']]+['TwilightPrincess.bti','al_SWA.bti','game_banner.bmp']))
        if any(n.casefold() in ('mod.rel','boot.rel') for n in names):
            raise ValueError('Retired mod.rel/boot.rel assets are not permitted in production')
        seed_entries=[(g,f) for g in manifest for f in g['Files'] if f['FileName'].casefold()=='seed.bin']
        if (len(seed_entries)!=1 or seed_entries[0][0]['Directory']!='mod'
            or seed_entries[0][1]['FileName']!='seed.bin' or seed_entries[0][1].get('Subdirectory') not in (None,'')):
            raise ValueError('Expected exactly one mod/seed.bin manifest entry')
        names.remove('seed.bin') # Runtime-only, never stage from disk.
        if len(names)>1024:raise ValueError('Too many assets')
        total=0
        for name in names:total+=copy(a.assets/name,staging/'assets'/name,min(MAX,TOTAL-total))
        staging.rename(public);print(f'Staged {len(names)} public assets, {total} bytes. Review all content before public deployment.')
    except BaseException:shutil.rmtree(staging);raise
if __name__=='__main__':main()
