# Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
# Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
"""Refreshes data/raw from rivalsvision.com public pages (not its /api/, which robots.txt disallows),
then rebuilds data/data.json. About one request per second, roughly a minute in total."""
import urllib.request, os, re, json, time, sys, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, 'data', 'raw')
TMP = os.path.join(HERE, 'data', 'raw_new')
CFG = json.load(open(os.path.join(HERE, 'config.json'), encoding='utf-8'))
BASE = 'https://rivalsvision.com'
UA = {'User-Agent': 'RivalsCompanion/1.0 (personal offline cache)'}


def get_retry(url, tries=4):
    for t in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                return r.read().decode('utf-8')
        except Exception:
            if t == tries - 1:
                raise
            time.sleep(3 * (t + 1))


def fetch(path, name, log):
    body = get_retry(BASE + path)
    if 'vision-boot' not in body:
        raise RuntimeError(f'{path}: no data block in page')
    open(os.path.join(TMP, name), 'w', encoding='utf-8').write(body)
    log(f'ok {path}')
    time.sleep(1)
    return body


# rivalstracker.com: hero win / pick / ban rates per rank (robots.txt allows all; pages are server-rendered)
RT_RANKS = ['', 'bronze', 'silver', 'gold', 'platinum', 'diamond', 'diamond-plus', 'grandmaster', 'grandmaster-plus',
            'celestial', 'celestial-plus', 'eternity', 'eternity-plus', 'one-above-all']


def fetch_ranks(log, only=None):
    for r in RT_RANKS:
        if only is not None and r not in only:
            continue
        try:
            body = get_retry('https://rivalstracker.com/heroes' + ('?rank=' + r if r else ''))
            if 'img_selecthero_' not in body:
                raise RuntimeError('no hero table')
            open(os.path.join(TMP, 'rt_%s.html' % (r or 'all')), 'w', encoding='utf-8').write(body)
            log('ok rank stats ' + (r or 'all ranks'))
        except Exception as e:
            log('skip rank stats %s: %s' % (r or 'all', e))
        time.sleep(1)


ASSETS = os.path.join(HERE, 'data', 'assets')
OFFICIAL = 'https://www.marvelrivals.com/pc/gw/'


def fetch_assets(log=print):
    """Hero art and icons published on marvelrivals.com, cached for personal offline use. Only missing files are fetched."""
    os.makedirs(ASSETS, exist_ok=True)
    urls = set()
    try:
        idx = get_retry('https://www.marvelrivals.com/heroes/index.html')
        stamp = max(re.findall(r'/pc/gw/(\d{14})/img/heroes/', idx) or ['20261012144108'])
        for m in set(re.findall(r'(?<![\d/])(img/heroes/[0-9a-z]{13}/(?:avatar|card-image)_[0-9a-f]+\.png)', idx)):
            urls.add('https://www.marvelrivals.com/pc/gw/' + stamp + '/' + m)
        for m in re.findall(r'https://www\.marvelrivals\.com/pc/gw/\d{14}/img/heroes/[0-9a-z]{13}/(?:avatar|card-image)_[0-9a-f]+\.png', idx):
            urls.add(m)
    except Exception as e:
        log(f'hero index skipped: {e}')
    for f in os.listdir(RAW):
        if f.startswith('o_') and f.endswith('.json'):
            o = json.load(open(os.path.join(RAW, f), encoding='utf-8'))
            for v in o.get('variants', [])[:1]:
                if v.get('portrait'): urls.add(v['portrait'])
            for s in o.get('skills', []):
                if s.get('icon'): urls.add(s['icon'])
            for t in o.get('teamups', []):
                if t.get('avatar'): urls.add(t['avatar'])
    got = 0
    for u in sorted(urls):
        rel = re.sub(r'^.*?/img/', '', u) if '/img/' in u else u
        rel = re.sub(r'^https?://www\.marvelrivals\.com/pc/gw/[^/]+/', '', rel)
        dst = os.path.join(ASSETS, *rel.split('/'))
        if os.path.exists(dst):
            continue
        full = u
        try:
            req = urllib.request.Request(full, headers=UA)
            with urllib.request.urlopen(req, timeout=30) as r:
                data = r.read()
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            open(dst, 'wb').write(data)
            got += 1
            if got % 25 == 0:
                log(f'assets: {got} downloaded')
            time.sleep(0.2)
        except Exception as e:
            log(f'asset skipped {rel}: {e}')
    log(f'assets: {got} new, {len(urls)} total')


STAMP = ['20261012144108']


def build(log):
    import importlib.util
    spec = importlib.util.spec_from_file_location('build', os.path.join(HERE, 'build.py'))
    spec.loader.exec_module(importlib.util.module_from_spec(spec))


def run(log=print, quick=False):
    """quick: only the ranked meta, tier list and your profile (3 pages, a few seconds).
    full: also every hero page on both sites and any new art (about 2-3 minutes)."""
    os.makedirs(TMP, exist_ok=True)
    os.makedirs(RAW, exist_ok=True)
    pid = str(CFG.get('player_id') or '')
    pages = [('/meta', 'meta.html'), ('/tier-list', 'tier-list.html')] + ([(f"/player/{pid}?season=all", 'player_all.html')] if pid else [])
    if not pid and os.path.exists(os.path.join(RAW, 'player_all.html')):
        os.remove(os.path.join(RAW, 'player_all.html'))
    bad = 0
    mine = CFG.get('rank_stats_quick', ['', 'platinum', 'diamond', 'diamond-plus'])
    fetch_ranks(log, only=mine if quick else None)
    if quick:
        for p, n in pages:
            try:
                fetch(p, n, log)
            except Exception as e:
                bad += 1
                log(f'skip {p}: {e}')
    else:
        heroes = fetch('/heroes', 'heroes.html', log)
        learn = json.loads(re.search(r'id="vision-boot" type="application/json">(.*?)</script>', heroes, re.S).group(1))['reads']['/api/learn']
        for p, n in pages + [('/insights', 'insights.html')]:
            try:
                fetch(p, n, log)
            except Exception as e:
                log(f'skip {p}: {e}')
        for i, h in enumerate(learn['heroes'], 1):
            try:
                fetch(f"/heroes/{h['slug']}", f"h_{h['slug']}.html", lambda m: log(f'[{i}/{len(learn["heroes"])}] {m}'))
            except Exception as e:
                bad += 1
                log(f"skip {h['slug']}: {e}")
        # official site: one page per hero, linked in a ring through "next"
        try:
            cur, seen = '366w78k4i4gap', set()
            while cur and cur not in seen and len(seen) < 120:
                seen.add(cur)
                body = get_retry(f'https://www.marvelrivals.com/heroes/{cur}/index.html')
                m = re.search(r'window\.__HERO_DATA__ = (\{.*?\});?\s*\n', body)
                if not m:
                    log(f'official {cur}: no data'); break
                d = json.loads(m.group(1))
                open(os.path.join(TMP, f'o_{cur}.json'), 'w', encoding='utf-8').write(json.dumps(d, ensure_ascii=False))
                log(f"official ok {d['nickname']}")
                cur = (d.get('next') or {}).get('id')
                time.sleep(1)
        except Exception as e:
            log(f'official site skipped: {e}')
    # only replace files that downloaded; keep old copies of the rest
    for f in os.listdir(TMP):
        shutil.move(os.path.join(TMP, f), os.path.join(RAW, f))
    shutil.rmtree(TMP, ignore_errors=True)
    if not quick:
        fetch_assets(log)
        open(os.path.join(HERE, 'data', 'last_full.txt'), 'w').write(str(time.time()))
    build(log)
    log(f'done, {bad} pages failed' if bad else 'done')
    return bad


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    run(quick='--quick' in sys.argv)
