# Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
# Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
"""Refreshes data/raw from public pages (rivalstracker.com, marvelrivals.com, counterwatch.gg and a few small ones), then rebuilds
data/data.json. About one request per second."""
import urllib.request, urllib.error, os, re, json, time, sys, shutil
from email.utils import parsedate_to_datetime

HERE = os.path.dirname(os.path.abspath(__file__))
RAW = os.path.join(HERE, 'data', 'raw')
TMP = os.path.join(HERE, 'data', 'raw_new_%d' % os.getpid())  # one folder per run, so two runs never delete each other's files
try:  # tidy folders left behind by a run that was killed (older than an hour)
    for _d in os.listdir(os.path.join(HERE, 'data')):
        _p = os.path.join(HERE, 'data', _d)
        if _d.startswith('raw_new') and _p != TMP and os.path.isdir(_p) and time.time() - os.path.getmtime(_p) > 3600:
            shutil.rmtree(_p, ignore_errors=True)
except Exception:
    pass
CFG = json.load(open(os.path.join(HERE, 'config.json'), encoding='utf-8-sig'))
UA = {'User-Agent': 'RivalsCompanion/1.0 (personal offline cache)'}


def get_retry(url, tries=4, head=None):
    """head: a dict that gets the answer's headers."""
    for t in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
                if head is not None: head.update({k.lower(): v for k, v in r.headers.items()})
                return r.read().decode('utf-8')
        except urllib.error.HTTPError as e:
            # 403/429 = the site asks us to slow down or stop: never hammer it, give up for this run (QC 2026-12-12)
            # 404 = no such page: retrying won't help
            if e.code in (403, 404, 429) or t == tries - 1:
                raise
            time.sleep(3 * (t + 1))
        except Exception:
            if t == tries - 1:
                raise
            time.sleep(3 * (t + 1))


class Progress:
    """Prints '@progress done total' lines the app turns into a percentage and time left.
    Work is weighted by how long it usually takes: a web page = 1, a picture = 0.25, building = 3."""
    def __init__(self):
        self.done = 0.0
        self.total = 1.0

    def emit(self):
        print('@progress %.2f %.2f' % (min(self.done, self.total), self.total), flush=True)

    def left(self, remaining):  # re-plan: this much work is still to come
        self.total = self.done + max(remaining, 0.01)
        self.emit()

    def step(self, w=1.0):
        self.done += w
        if self.done > self.total:
            self.total = self.done
        self.emit()


P = Progress()
ASSET_W, BUILD_W = 0.25, 3.0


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
        P.step()
        time.sleep(1)
    # 1.6.0 (roadmap 6): team-up win rates, current season, Competitive, all ranks (the public /heroes/team-ups page, one request)
    try:
        body = get_retry('https://rivalstracker.com/heroes/team-ups')
        if 'team-up-row' not in body:
            raise RuntimeError('no team-up table')
        open(os.path.join(TMP, 'teamups_rt.html'), 'w', encoding='utf-8').write(body)
        log('ok team-up win rates')
    except Exception as e:
        log('skip team-up win rates: %s' % e)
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
            try:
                o = json.load(open(os.path.join(RAW, f), encoding='utf-8'))
                for v in o.get('variants', [])[:1]:
                    if v.get('portrait'): urls.add(v['portrait'])
                for s in o.get('skills', []):
                    if s.get('icon'): urls.add(s['icon'])
                for t in o.get('teamups', []):
                    if t.get('avatar'): urls.add(t['avatar'])
            except Exception as e:
                log(f'skipped unreadable hero sheet {f}: {e}')
    got = 0
    def dest(u):
        rel = re.sub(r'^.*?/img/', '', u) if '/img/' in u else u
        rel = re.sub(r'^https?://www\.marvelrivals\.com/pc/gw/[^/]+/', '', rel)
        return os.path.join(ASSETS, *rel.split('/'))
    missing = [u for u in urls if not os.path.exists(dest(u))]
    P.left(len(missing) * ASSET_W + BUILD_W)
    if missing:
        log(f'pictures: {len(missing)} to download')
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
                log(f'pictures: {got} of {len(missing)}')
            P.step(ASSET_W)
            time.sleep(0.2)
        except Exception as e:
            P.step(ASSET_W)
            log(f'asset skipped {rel}: {e}')
    log(f'assets: {got} new, {len(urls)} total')


STAMP = ['20261012144108']


# Proficiency missions and hero averages from the open-source MR Proficiency Calculator
# (github.com/mr-calculator/mr-calculator.github.io, credited in the app). Read from its public GitHub files,
# at most once a week; only replaced when every file downloaded.
MRC_REPO = 'mr-calculator/mr-calculator.github.io'
MRC_RAW = f'https://raw.githubusercontent.com/{MRC_REPO}/main/app/assets/data/'


def fetch_mrcalc(log, quick):
    """Proficiency missions. One tiny request asks GitHub for the newest commit; everything is only downloaded again when it changed
    (so a new hero or a changed mission shows up within the hour, and an unchanged copy costs well under a second)."""
    out = os.path.join(RAW, 'mrcalc')
    stamp = os.path.join(out, 'heroes.json')
    shaf = os.path.join(out, 'sha.txt')
    latest = None
    try:
        latest = json.loads(get_retry(f'https://api.github.com/repos/{MRC_REPO}/commits?per_page=1'))[0]['sha']
    except Exception:
        pass
    have = open(shaf).read().strip() if os.path.exists(shaf) else ''
    if os.path.exists(stamp):
        if latest is None or latest == have:
            return
        if latest is not None and not have and time.time() - os.path.getmtime(stamp) < 3600:
            open(shaf, 'w').write(latest); return       # first run of this check: today's copy is recent enough
    try:
        lst = json.loads(get_retry(f'https://api.github.com/repos/{MRC_REPO}/contents/app/assets/data/heroes'))
        names = [x['name'] for x in lst if x.get('type') == 'file' and x['name'].endswith('.ts')]
        files = {n: get_retry(MRC_RAW + 'heroes/' + n) for n in names}
        files['average-hero-stats.json'] = get_retry(MRC_RAW + 'average-hero-stats.json')
        files['common.ts'] = get_retry(MRC_RAW + 'common.ts')
        os.makedirs(out, exist_ok=True)
        for n, body in files.items():
            open(os.path.join(out, n), 'w', encoding='utf-8').write(body)
        json.dump(names, open(stamp, 'w', encoding='utf-8'))
        if latest: open(shaf, 'w').write(latest)
        log(f'proficiency missions ok ({len(names)} heroes)')
    except Exception as e:
        log(f'proficiency missions skipped: {e}')


# counterwatch.gg: hero win rates on each ranked map (robots.txt allows all, AI agents included; public pages, server-rendered).
# Only the public page: it always carries all modes and all ranks. Its Competitive / rank filters load from a private feed we
# never call. The site updates once a day, so a page newer than 20 hours is kept as it is.
def cw_slug(name):
    return re.sub(r'[^a-z0-9]+', '-', name.lower().replace("'", '').replace('\u2019', '')).strip('-')


def fetch_cw_maps(log, after=0.0):
    if str(CFG.get('counterwatch', '')).lower() == 'off':
        return
    try:   # our own list of ranked maps
        names = sorted({m['n'] for m in json.load(open(os.path.join(HERE, 'ranked-maps.json'), encoding='utf-8'))['maps']})
    except Exception as e:
        log(f'map stats skipped: {e}'); return
    d = os.path.join(RAW, 'cw'); os.makedirs(d, exist_ok=True)
    got = 0
    due = [n for n in names if not (os.path.exists(os.path.join(d, cw_slug(n) + '.html')) and time.time() - os.path.getmtime(os.path.join(d, cw_slug(n) + '.html')) < 20 * 3600)]
    if due: P.left(len(due) + after)
    for n in due:
        f = os.path.join(d, cw_slug(n) + '.html')
        P.step()
        try:
            body = get_retry('https://www.counterwatch.gg/stats/marvel-rivals/maps/' + cw_slug(n), tries=2)
            if 'Map composition rating' not in body:
                raise RuntimeError('no map data in page')
            open(f + '.part', 'w', encoding='utf-8').write(body); os.replace(f + '.part', f)
            got += 1
            time.sleep(1)
        except Exception as e:
            log(f'map stats {n}: {e}')
            if '403' in str(e) or '429' in str(e):
                break   # the site asks us to stop: no more this run
    log(f'map stats: {got} of {len(names)} maps refreshed (counterwatch.gg)')


# counterwatch.gg hero pages: each hero's "counter rating" against every other hero, from one-on-one duels and teamfight
# outcomes in community matches (not win rate; the site strips each hero's general strength). Public, server-rendered pages,
# robots.txt allows all. Only the ratings are kept (raw\cwh\<hero>.json), not the 0.5 MB page. Refreshed when older than
# 48 hours; config "counterwatch": "off" turns it off with the map stats.
def _cw_ratings(body):
    i = body.find('"counterScoreData":{')
    if i < 0:
        return None
    j = i + len('"counterScoreData":'); dep = 0
    for k in range(j, len(body)):
        if body[k] == '{': dep += 1
        elif body[k] == '}':
            dep -= 1
            if dep == 0:
                d = json.loads(body[j:k + 1])
                return [{'n': r.get('heroRawName'), 's': r.get('counterScore'), 'u': r.get('distinctUsers'), 't': r.get('counterType')}
                        for r in d.get('threats') or [] if r.get('heroRawName') and isinstance(r.get('counterScore'), (int, float))]
    return None


# 3.0.3: two single pages, once a day each. Role line-ups per rank (rivalstracker.com/team-comps) and how often every two heroes win together
# (counterwatch.gg/stats/marvel-rivals/best-duos). Any one hero page there also holds every hero's wins against every other hero. Kept whole in raw; build.py reads them.
LINEUP_PAGES = [('comps_rt.html', 'https://rivalstracker.com/team-comps', '__NUXT_DATA__', ''), ('matchups_rt.html', 'https://rivalstracker.com/heroes/hela', 'hero-matchups-matrix', ''), ('duos_cw.html', 'https://www.counterwatch.gg/stats/marvel-rivals/best-duos', 'ally_hero_id', 'counterwatch')]


RATES_AGE = 11.5 * 3600   # public rates are read again every 12 hours (the app's full refresh)
HOTLIST = 'https://www.marvelrivals.com/heroes_data/index.html'


# NetEase puts a new set out about every two weeks. Around that time the page is looked at with every hourly refresh, otherwise with the other rates.
HOT_DUE = (13 * 86400, 21 * 86400)
def hot_saved():
    """(script address, when the saved set came out (0 = not known), its first day) from the top of raw/hotlist.js."""
    try:
        with open(os.path.join(RAW, 'hotlist.js'), encoding='utf-8') as f: a, b = f.readline().strip(), f.readline().strip()
    except (OSError, ValueError): return '', 0, ''
    m = re.match(r'// released (\d+) (\d{4}-\d\d-\d\d)$', b)
    return a[3:] if a.startswith('// ') else '', int(m.group(1)) if m else 0, m.group(2) if m else ''


def hot_age(released, now):
    return 50 * 60 if not released or HOT_DUE[0] < now - released < HOT_DUE[1] else RATES_AGE


def hot_first_day(js):
    """The first day of the newest set in the script. Languages are updated one by one, so older sets can stand next to it."""
    return max(re.findall(r'period:\{start:"(\d{4}-\d\d-\d\d)', js) or [''])


def fetch_hotlist(log):
    """NetEase's Hero Hot List: win, pick and ban rates by platform and rank. The page holds no numbers; they are in its one script file,
    whose name changes with its content, so an unchanged list costs one small request. Saved whole as raw/hotlist.js: address on line 1, on line 2
    when this set came out (the script's own date, kept when only something else on the page changes)."""
    p = os.path.join(RAW, 'hotlist.js'); url, released, day = hot_saved()
    if os.path.exists(p) and time.time() - os.path.getmtime(p) < hot_age(released, time.time()): return
    try:
        m = re.search(r'https://www\.marvelrivals\.com/[\w/]+/js/index_[0-9a-f]+\.js', get_retry(HOTLIST, tries=2))
        if not m: raise RuntimeError('no script on the page')
        if released and url == m.group(0): os.utime(p); log('ok official hero rates (unchanged)'); return
        time.sleep(1); head = {}; body = get_retry(m.group(0), tries=2, head=head)
        new = hot_first_day(body)
        if 'heroStats:[{datasetId:' not in body or not new: raise RuntimeError('no rates in the script')
        if not released or new != day:
            try: released = int(min(time.time(), parsedate_to_datetime(head['last-modified']).timestamp()))
            except (KeyError, TypeError, ValueError): released = int(time.time())
        open(p + '.part', 'w', encoding='utf-8').write('// %s\n// released %d %s\n%s' % (m.group(0), released, new, body)); os.replace(p + '.part', p)
        log('ok official hero rates' + (' (a new set)' if day and new != day else ''))
    except Exception as e:
        log(f'skip official hero rates: {e}')


assert hot_age(0, 5e9) < 3600 and hot_age(4e9, 4e9 + 86400) == RATES_AGE and hot_age(4e9, 4e9 + 14 * 86400) < 3600 and hot_age(4e9, 4e9 + 30 * 86400) == RATES_AGE
assert hot_first_day('period:{start:"2026-12-11T00:00:00Z",end:"x"},period:{start:"2026-11-13T00:00:00Z"') == '2026-12-11' and hot_first_day('') == ''


def fetch_lineups(log):
    for f, url, has, key in LINEUP_PAGES:
        p = os.path.join(RAW, f)
        if key and str(CFG.get(key, '')).lower() == 'off' or os.path.exists(p) and time.time() - os.path.getmtime(p) < RATES_AGE: continue
        try:
            body = get_retry(url, tries=2)
            if has not in body: raise RuntimeError('no numbers in page')
            open(p + '.part', 'w', encoding='utf-8').write(body); os.replace(p + '.part', p); log('ok ' + f); time.sleep(1)
        except Exception as e:
            log(f'skip {f}: {e}')


def fetch_cw_heroes(log, after=0.0):
    if str(CFG.get('counterwatch', '')).lower() == 'off':
        return
    d = os.path.join(RAW, 'cwh'); os.makedirs(d, exist_ok=True)
    fresh = lambda f: os.path.exists(f) and time.time() - os.path.getmtime(f) < 48 * 3600
    try:
        if all(fresh(os.path.join(d, f)) for f in os.listdir(d)) and len(os.listdir(d)) >= 40:
            return
        idx = get_retry('https://www.counterwatch.gg/stats/marvel-rivals/heroes', tries=2)
        slugs = sorted(set(re.findall(r'/stats/marvel-rivals/heroes/([a-z0-9-]+)"', idx)) - {'opengraph-image'})
        slugs = [x for x in slugs if not x.startswith('opengraph')]
    except Exception as e:
        log(f'counter ratings skipped: {e}'); return
    due = [x for x in slugs if not fresh(os.path.join(d, x + '.json'))]
    if due: P.left(len(due) + after)
    got = 0
    for slug in due:
        P.step()
        f = os.path.join(d, slug + '.json')
        try:
            body = get_retry('https://www.counterwatch.gg/stats/marvel-rivals/heroes/' + slug, tries=2).replace('\\"', '"')
            th = _cw_ratings(body)
            m = re.search(r'<title>(.*?) Counters', body)
            if not th or not m:
                raise RuntimeError('no counter ratings in page')
            json.dump({'hero': m.group(1).replace('&amp;', '&'), 'threats': th}, open(f + '.part', 'w', encoding='utf-8'), ensure_ascii=False)
            os.replace(f + '.part', f)
            got += 1
            time.sleep(1)
        except Exception as e:
            log(f'counter ratings {slug}: {e}')
            if '403' in str(e) or '429' in str(e):
                break
    log(f'counter ratings: {got} of {len(slugs)} heroes refreshed (counterwatch.gg)')


# marvelrivals.gg (DotGG) top-down map layouts, fetched by each PC for its own MAPS page: never shipped in the download
# (release.py fails if data\maps2d reaches the public folder). static.dotgg.gg's robots.txt restricts nothing; these are the
# same public picture files the marvelrivals.gg map pages show. Missing pictures are fetched on every update, and on a full
# update any older than 30 days are fetched again. Config "map_pictures": "off" turns this off.
MAP_PICS = ['arakko-convoy', 'midtown-convoy', 'spider-islands-convoy', 'thebes-convoy', 'yggdrasill-path-convoy',
            'central-park-convergence', 'hall-of-djalia-convergence', 'heart-of-heaven-convergence', 'shin-shibuya-convergence',
            'symbiotic-surface-convergence', 'bifrost-garden-domination', 'birnin-t-challa-domination', 'carousel-domination',
            'celestial-codex-domination', 'celestial-hand-domination', 'celestial-husk-domination', 'celestial-vault-domination',
            'confessional-eternity-domination', 'cradle-domination', 'frozen-airfield-domination', 'god-quarry-domination',
            'halls-of-all-knowing-domination', 'hell-s-heaven-domination', 'house-of-ideas-domination',
            'imperial-institute-of-science-domination', 'krakoa-domination', 'odin-s-archive-domination', 'royal-palace-domination',
            'stellar-spaceport-domination', 'super-soldier-factory-domination', 'the-grove-domination', 'throne-room-domination',
            'warrior-falls-domination', 'eldritch-monument-clone-rumble', 'jungle-of-wakanda-avengers-infinity-war',
            'ninomaru-conquest', 'sanctum-sanctorum-doom-match', 'shenloong-arena-bounty-annihilation-18-vs-18',
            'throne-of-knull-resource-rumble']


def map_pics_status(d, **kw):
    # 1.4.2: data\maps2d\status.json tells the MAPS page why pictures are missing (setting off, download refused or failed)
    try:
        kw['at'] = time.strftime('%Y-%m-%d %H:%M')
        json.dump(kw, open(os.path.join(d, 'status.json'), 'w', encoding='utf-8'))
    except Exception:
        pass


def fetch_map_pics(log, full, after=0.0):
    d = os.path.join(HERE, 'data', 'maps2d'); os.makedirs(d, exist_ok=True)
    if str(CFG.get('map_pictures', '')).lower() == 'off':
        map_pics_status(d, state='off')
        return
    def due(slug):
        f = os.path.join(d, slug + '.webp')
        return not os.path.exists(f) or (full and time.time() - os.path.getmtime(f) > 30 * 86400)
    todo = [x for x in MAP_PICS if due(x)]
    if not todo:
        map_pics_status(d, state='ok', got=0, todo=0, have=len(MAP_PICS))
        return
    P.left(len(todo) + after)
    got, err, stopped = 0, '', False
    for slug in todo:
        P.step()
        f = os.path.join(d, slug + '.webp')
        try:
            req = urllib.request.Request('https://static.dotgg.gg/rivals/maps/' + slug + '-layout.webp', headers=UA)
            with urllib.request.urlopen(req, timeout=30) as r:
                data = r.read(6 * 1024 * 1024 + 1)
            if len(data) > 6 * 1024 * 1024 or len(data) < 1000 or data[:4] != b'RIFF' or data[8:12] != b'WEBP':
                raise RuntimeError('not a map picture')
            open(f + '.part', 'wb').write(data); os.replace(f + '.part', f)
            got += 1
            time.sleep(0.5)
        except urllib.error.HTTPError as e:
            log(f'map picture {slug}: {e}')
            err = str(e)
            if e.code in (403, 429):
                stopped = True
                break   # the site asks us to stop: no more this run
        except Exception as e:
            log(f'map picture {slug}: {e}')
            err = str(e)
    log(f'map pictures: {got} of {len(todo)} downloaded (marvelrivals.gg)')
    have = sum(1 for x in MAP_PICS if os.path.exists(os.path.join(d, x + '.webp')))
    map_pics_status(d, state='stopped' if stopped else ('ok' if not err else 'failed'), got=got, todo=len(todo), have=have, error=err[:200])


def build(log):
    import importlib.util
    spec = importlib.util.spec_from_file_location('build', os.path.join(HERE, 'build.py'))
    spec.loader.exec_module(importlib.util.module_from_spec(spec))


def fetch_rt_profile(pid, log):
    """rivalstracker.com/profile/<uid>: your ranked games, wins, rank and peak for every season since Season 0 (server-rendered,
    robots.txt allows all). Kept as raw/rtp_profile.html; if the page has
    no season data (profile never updated on rivalstracker) the last good copy stays."""
    try:
        body = get_retry(f'https://rivalstracker.com/profile/{pid}')
        if 'rank_game_season' not in body:
            raise RuntimeError('no season data on the page (press Update on your rivalstracker profile once)')
        open(os.path.join(TMP, 'rtp_profile.html'), 'w', encoding='utf-8').write(body)
        log('ok rivalstracker seasons')
    except Exception as e:
        log(f'skip rivalstracker seasons: {e}')
    time.sleep(1)


def fetch_patchnotes(log):
    """Marvel Rivals' own weekly patch notes: their "New In Store", event, rank reward and Twitch drop costumes with dates become the
    upcoming / in-store skins on HOME and each hero page. Two sources, both NetEase's own posts:
      1. marvelrivals.com/gameupdate/: one request for the list, then only posts not already saved (raw/pn_<date>_<id>.html).
         The newest 8 are read and 10 kept (1.4.21: was 4 / 6), so month-long store bundles from older posts aren't missed.
      2. 1.4.21: Steam's public news feed for Marvel Rivals (app 2767030, no key, JSON; raw/steam_news.json). NetEase posts the same
         patch notes there. build.py reads both and merges by bundle name, so the list stays right when one of them is down."""
    try:
        idx = get_retry('https://www.marvelrivals.com/gameupdate/')
        urls = sorted(set(re.findall(r'https://www\.marvelrivals\.com/gameupdate/(\d{8})/(\d+_\d+)\.html', idx)), reverse=True)[:8]
        for d, i in urls:
            name = f'pn_{d}_{i}.html'
            if os.path.exists(os.path.join(RAW, name)):
                continue
            body = get_retry(f'https://www.marvelrivals.com/gameupdate/{d}/{i}.html')
            open(os.path.join(TMP, name), 'w', encoding='utf-8').write(body)
            log(f'ok patch notes {d}')
            time.sleep(1)
        old = sorted(f for f in os.listdir(RAW) if f.startswith('pn_'))[:-10]
        for f in old:
            os.remove(os.path.join(RAW, f))
    except Exception as e:
        log(f'skip patch notes (marvelrivals.com): {e}')
    try:
        body = get_retry('https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid=2767030'
                         '&feeds=steam_community_announcements&count=25&maxlength=0')
        items = (json.loads(body).get('appnews') or {}).get('newsitems')
        if not items:
            raise RuntimeError('no posts in the feed')
        open(os.path.join(TMP, 'steam_news.json'), 'w', encoding='utf-8').write(body)
        log(f'ok patch notes (Steam, {len(items)} posts)')
    except Exception as e:
        log(f'skip patch notes (Steam): {e}')


BALANCE_KEEP = 9


def fetch_balance(log):
    """NetEase's balance posts (marvelrivals.com/balancepost/): the list page, then only posts not already saved (raw/bp_<date>_<id>.html)."""
    try:
        idx = get_retry('https://www.marvelrivals.com/balancepost/', tries=2)
        urls = sorted(set(re.findall(r'https://www\.marvelrivals\.com/balancepost/(\d{8})/(\d+_\d+)\.html', idx)), reverse=True)[:BALANCE_KEEP]
        if not urls: raise RuntimeError('no posts on the page')
        for d, i in urls:
            p = os.path.join(RAW, f'bp_{d}_{i}.html')
            if os.path.exists(p): continue
            time.sleep(1); body = get_retry(f'https://www.marvelrivals.com/balancepost/{d}/{i}.html', tries=2)
            if 'artText' not in body: raise RuntimeError('no text in the post')
            open(p + '.part', 'w', encoding='utf-8').write(body); os.replace(p + '.part', p); log(f'ok balance post {d}')
        for f in sorted(f for f in os.listdir(RAW) if f.startswith('bp_') and f.endswith('.html'))[:-BALANCE_KEEP]: os.remove(os.path.join(RAW, f))
    except Exception as e:
        log(f'skip balance posts: {e}')


HISTORY = 'https://api.rivalstracker.com/api/hero-stats-history/%s?days=180&platform=pc'
HISTORY_AGE = 7 * 86400   # one small read per hero, once a week


def fetch_history(log):
    """Each hero's public daily rates over 180 days (rivalstracker.com, Celestial and above, PC). Hero numbers only, never a player's.
    The site saying no (403, 429) ends it for this run; nothing is tried another way."""
    d = os.path.join(RAW, 'hist'); os.makedirs(d, exist_ok=True); got = 0
    try: ids = sorted(set(re.findall(r'img_selecthero_(\d+?)001\.png', open(os.path.join(RAW, 'rt_all.html'), encoding='utf-8').read())))
    except OSError: return
    for i in ids:
        p = os.path.join(d, i + '.json')
        if os.path.exists(p) and time.time() - os.path.getmtime(p) < HISTORY_AGE: continue
        try:
            rows = [[r.get(k) for k in ('date', 'matches', 'win_rate', 'pick_rate', 'ban_rate')] for r in json.loads(get_retry(HISTORY % i, tries=2)).get('data') or []]
            json.dump(rows, open(p + '.part', 'w', encoding='utf-8')); os.replace(p + '.part', p); got += 1; time.sleep(1)
        except Exception as e:
            log(f'hero history {i}: {e}')
            if getattr(e, 'code', 0) in (403, 429): break
    if got: log(f'ok hero history: {got} heroes')


def fetch_past_seasons(log):
    """Hero rates of each finished season, all ranks: one page per season, read once and kept (raw/rs_<number>.html, the table only)."""
    try: head = open(os.path.join(RAW, 'rt_all.html'), encoding='utf-8').read()
    except OSError: return
    opts = re.findall(r'<option([^>]*)>\s*(Season [\d.]+)\s*<', head); now = next((n for a, n in opts if 'selected' in a), None)
    if not now: log('skip past seasons: no season list'); return
    for a, name in opts:
        v = re.search(r'value="?(\d+)', a); p = os.path.join(RAW, 'rs_%s.html' % name.split()[1])
        if name == now or not v or os.path.exists(p): continue
        try:
            body = get_retry('https://rivalstracker.com/heroes?season=' + v.group(1), tries=2)
            sel = re.search(r'<option[^>]*selected[^>]*>\s*(Season [\d.]+)\s*<', body); rows = re.findall(r'(?s)<tr>.*?</tr>', body)
            if not sel or sel.group(1) != name or len(rows) < 10: raise RuntimeError('not that season')
            open(p + '.part', 'w', encoding='utf-8').write('\n'.join(rows)); os.replace(p + '.part', p); log('ok ' + name); time.sleep(1)
        except Exception as e:
            log(f'skip {name}: {e}')
            if getattr(e, 'code', 0) in (403, 429): break


def fetch_yt_feed(log):
    """Marvel Rivals' official YouTube channel feed (public RSS, the last 15 videos). Its "<Hero>'s New Costume Reveal" videos give each
    upcoming skin its picture (the video's thumbnail, shown by the app and cached under data\\art) and a link to watch it."""
    try:
        body = get_retry('https://www.youtube.com/feeds/videos.xml?channel_id=UCWzmOSSiSPbVnVu3ZAyDx2w')
        if '<yt:videoId>' not in body:
            raise RuntimeError('no videos in the feed')
        open(os.path.join(TMP, 'yt_feed.xml'), 'w', encoding='utf-8').write(body)
        log('ok official videos')
    except Exception as e:
        log(f'skip official videos: {e}')
    try:   # the channel's Shorts list: costume reveals are Shorts, and the main list fills up with other videos
        body = get_retry('https://www.youtube.com/feeds/videos.xml?playlist_id=UUSHWzmOSSiSPbVnVu3ZAyDx2w')
        if '<yt:videoId>' in body:
            open(os.path.join(TMP, 'yt_shorts.xml'), 'w', encoding='utf-8').write(body)
            log('ok official shorts')
    except Exception as e:
        log(f'skip official shorts: {e}')


def run_player(log=print):
    """While Marvel Rivals is running: only your own profile, for your rank and points (rivalstracker.com)."""
    pid = str(CFG.get('player_id') or '').strip()
    if pid and not pid.isdigit():  # it goes into a web address: digits only (QC 2026-12-12)
        print('player_id in config.json is not a number, skipping your profile'); pid = ''
    if not pid:
        log('no player id set'); return 1
    os.makedirs(TMP, exist_ok=True)
    P.left(1 + BUILD_W)
    fetch_rt_profile(pid, log)
    for f in os.listdir(TMP):
        shutil.move(os.path.join(TMP, f), os.path.join(RAW, f))
    shutil.rmtree(TMP, ignore_errors=True)
    log('building')
    build(log)
    P.step(BUILD_W)
    log('done')
    return 0


def run(log=print, quick=False):
    """quick: hero rates for the ranks you look at, team-ups and your profile (a few seconds).
    full: every rank, every hero's official page and any new art (about 2 minutes)."""
    # a PC that has never had a full update (fresh install) has no hero pages saved: a quick update could only build an empty
    # data set, so it does the full one instead (1.4.1, found in the clean public-copy test)
    if quick and not (os.path.isdir(RAW) and any(f.startswith('o_') and f.endswith('.json') for f in os.listdir(RAW))):
        log('no hero pages saved yet: doing a full update instead of a quick one'); quick = False
    os.makedirs(TMP, exist_ok=True)
    os.makedirs(RAW, exist_ok=True)
    pid = str(CFG.get('player_id') or '').strip()
    if pid and not pid.isdigit():  # it goes into a web address: digits only (QC 2026-12-12)
        print('player_id in config.json is not a number, skipping your profile'); pid = ''
    bad = 0
    mine = CFG.get('rank_stats_quick', ['', 'platinum', 'diamond', 'diamond-plus'])
    n_ranks = len(mine) if quick else len(RT_RANKS)
    n_assets = len([1 for _, _, fs in os.walk(ASSETS) for _ in fs]) if os.path.isdir(ASSETS) else 0
    pics_est = (800 if n_assets < 100 else 10) * ASSET_W  # first run downloads every picture
    P.left(n_ranks + BUILD_W if quick else n_ranks + 60 + 1 + pics_est + BUILD_W)
    fetch_ranks(log, only=mine if quick else None)
    fetch_mrcalc(log, quick)
    if pid:
        fetch_rt_profile(pid, log)   # 1.5.1: REFRESH syncs everything from your profile
    fetch_yt_feed(log)
    fetch_patchnotes(log)   # one small list page; posts are only downloaded when new
    if not quick:
        P.left(60 + 1 + pics_est + BUILD_W)   # the official pages (about one per hero), pictures, build
        # official site: one page per hero, linked in a ring through "next"
        try:
            cur, seen = '366w78k4i4gap', set()
            while cur and cur not in seen and len(seen) < 120:
                seen.add(cur)
                body = get_retry(f'https://www.marvelrivals.com/heroes/{cur}/index.html')
                m = re.search(r'window\.__HERO_DATA__ = (\{.*?\});?\s*\n', body)
                if not m:
                    bad += 1; log(f'official {cur}: no data'); break
                d = json.loads(m.group(1))
                open(os.path.join(TMP, f'o_{cur}.json'), 'w', encoding='utf-8').write(json.dumps(d, ensure_ascii=False))
                log(f"official ok {d['nickname']}")
                P.step()
                cur = (d.get('next') or {}).get('id')
                time.sleep(1)
        except Exception as e:
            bad += 1; log(f'official site skipped: {e}')
    # only replace files that downloaded; keep old copies of the rest
    for f in os.listdir(TMP):
        shutil.move(os.path.join(TMP, f), os.path.join(RAW, f))
    shutil.rmtree(TMP, ignore_errors=True)
    fetch_cw_maps(log, BUILD_W if quick else 1 + pics_est + BUILD_W)
    fetch_cw_heroes(log, BUILD_W if quick else 1 + pics_est + BUILD_W)
    fetch_lineups(log)
    fetch_hotlist(log)
    fetch_balance(log)
    if not quick: fetch_past_seasons(log); fetch_history(log)
    fetch_map_pics(log, not quick, BUILD_W if quick else 1 + pics_est + BUILD_W)
    if not quick:
        P.left(1 + pics_est + BUILD_W)
        fetch_assets(log)
        open(os.path.join(HERE, 'data', 'last_full.txt'), 'w').write(str(time.time()))
    P.left(BUILD_W)
    log('building')
    build(log)
    P.step(BUILD_W)
    log(f'done, {bad} pages failed' if bad else 'done')
    return bad


if __name__ == '__main__':
    sys.stdout.reconfigure(encoding='utf-8')
    if '--player' in sys.argv:
        sys.exit(run_player())
    if '--build' in sys.argv:   # rebuild from what is already saved, no downloads
        P.left(BUILD_W); build(print); P.step(BUILD_W); print('done'); sys.exit(0)
    run(quick='--quick' in sys.argv)
