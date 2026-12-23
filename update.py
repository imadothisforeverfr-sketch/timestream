# Timestream - Copyright (c) 2026 imadothisforeverfr-sketch. All rights reserved.
# Not open source: see LICENSE.txt. Copying, modifying or redistributing requires written permission.
"""Refreshes data/raw from rivalsvision.com public pages (not its /api/, which robots.txt disallows),
then rebuilds data/data.json. About one request per second, roughly a minute in total."""
import urllib.request, urllib.error, os, re, json, time, sys, shutil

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
BASE = 'https://rivalsvision.com'
UA = {'User-Agent': 'RivalsCompanion/1.0 (personal offline cache)'}


def get_retry(url, tries=4):
    for t in range(tries):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=30) as r:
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


def fetch(path, name, log):
    # config.json "rivalsvision": "off" = never ask RivalsVision for anything (the plan if they say no; see HANDOFF).
    # The rest still updates (rivalstracker win rates, official hero pages, pictures); RivalsVision data stays as last saved.
    if str(CFG.get('rivalsvision', '')).lower() == 'off':
        raise RuntimeError('RivalsVision is switched off in config.json')
    body = get_retry(BASE + path)
    if 'vision-boot' not in body:
        raise RuntimeError(f'{path}: no data block in page')
    if path.startswith('/heroes/') and '"/api/learn/heroes/' not in body:   # an empty shell (Hela and White Fox, 2026-12-22): keep the saved page
        raise RuntimeError(f'{path}: page came without the hero')
    open(os.path.join(TMP, name), 'w', encoding='utf-8').write(body)
    log(f'ok {path}')
    time.sleep(1)
    P.step()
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
    # rank crests (one per tier, ~6 KB each) from RivalsVision's public static files, never its /api/
    for tier in ('bronze', 'silver', 'gold', 'platinum', 'diamond', 'grandmaster', 'celestial', 'eternity', 'one-above-all'):
        dst = os.path.join(ASSETS, 'rank', tier + '-88.webp')
        if os.path.exists(dst):
            continue
        try:
            req = urllib.request.Request(BASE + '/static/game/rank/' + tier + '-88.webp', headers=UA)
            with urllib.request.urlopen(req, timeout=30) as r:
                data = r.read()
            if len(data) < 500:
                continue
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            open(dst, 'wb').write(data)
            got += 1
            time.sleep(0.5)
        except Exception as e:
            log(f'rank crest skipped {tier}: {e}')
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
    try:
        x = open(os.path.join(RAW, 'meta.html'), encoding='utf-8').read().replace('\\"', '"')
        names = sorted(set(re.findall(r'"name":"([^"]+)","image":"[^"]*","mode":"[^"]+","competitive":true', x)))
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
    robots.txt allows all). RivalsVision's public pages only go back to Season 9.5. Kept as raw/rtp_profile.html; if the page has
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


MSTATS = os.path.join(HERE, 'data', 'match-stats.json')
MATCH_PAGES = False   # 2.0.6 (user 2026-12-22): no RivalsVision match pages; your matches come from your own collector


def fetch_my_match_stats(pid, log, limit=6):
    """1.6.0 ImpactEngine: final hits, damage, damage taken, healing and accuracy for YOUR OWN recent matches, from their public
    RivalsVision match pages (/match/<id>, the page the MATCH tab's scoreboard already reads; never /api/). Only matches that are
    in your own public match list and not read yet, newest first, at most `limit` per run, 1.5 s apart; stops on 403/429.
    Saved in data/match-stats.json: your own line, plus per-role averages of the other 11 players (numbers only: no names, no
    uids) so a game can be compared with the lobby it was played in."""
    if not MATCH_PAGES or str(CFG.get('rivalsvision', '')).lower() == 'off' or not pid:
        return
    try:
        boot = json.loads(re.search(r'id="vision-boot" type="application/json">(.*?)</script>',
                                    open(os.path.join(RAW, 'player_all.html'), encoding='utf-8').read(), re.S).group(1))
        items = next((v.get('items') or [] for k, v in boot['reads'].items() if '/matches' in k and isinstance(v, dict)), [])
    except Exception as e:
        log(f'skip match stats: {e}'); return
    try:
        have = json.load(open(MSTATS, encoding='utf-8'))
        if not isinstance(have, dict): have = {}
    except Exception:
        have = {}
    # a page that loaded but couldn't be read (half-loaded, briefly changed, your line missing) is tried again on later runs;
    # only a 404 or 3 such misses mark a match as gone for good (QC 1.6.0)
    retry = lambda u: u not in have or (isinstance(have[u], dict) and 'miss' in have[u] and have[u]['miss'] < 3)
    # 1.6.8: games where you switched hero and the saved line has no hero list yet are read once more (your own match page only)
    swap_todo = lambda it: (((it.get('player') or {}).get('performance') or {}).get('switched') is True and isinstance(have.get(it.get('match_uid')), dict)
                            and isinstance(have[it['match_uid']].get('me'), dict) and 'heroes' not in have[it['match_uid']]['me'])
    try:
        todo = [it['match_uid'] for it in sorted([i for i in items if isinstance(i, dict)],
                                                  key=lambda i: -(i.get('played_at') if isinstance(i.get('played_at'), (int, float)) else 0))
                if re.fullmatch(r'[0-9_]{8,80}', str(it.get('match_uid') or '')) and (retry(it['match_uid']) or swap_todo(it))
                and isinstance(it.get('duration_seconds'), (int, float)) and it['duration_seconds'] >= 60][:limit]
    except Exception as e:
        log(f'skip match stats: {e}'); return
    if not todo:
        return
    num = lambda o, k: float(o.get(k) or 0) if isinstance(o.get(k), (int, float)) else 0.0
    got = 0
    for uid_ in todo:
        try:
            body = get_retry(f'{BASE}/match/{uid_}', tries=2)
        except urllib.error.HTTPError as e:
            if e.code in (403, 429):
                log('match stats: RivalsVision asked us to slow down, stopping'); break
            if e.code == 404: have[uid_] = {'gone': int(time.time())}
            time.sleep(1.5); continue
        except Exception as e:
            log(f'match stats {uid_}: {e}'); time.sleep(1.5); continue
        time.sleep(1.5)
        try:
            b = json.loads(re.search(r'id="vision-boot" type="application/json">(.*?)</script>', body, re.S).group(1))
            m = next((v for k, v in b['reads'].items() if k.startswith('/api/matches/') and isinstance(v, dict)), None)
        except Exception:
            m = None
        miss = lambda: {'miss': ((have.get(uid_) or {}).get('miss') or 0) + 1, 't': int(time.time())}
        if not m or not m.get('players'):
            have[uid_] = miss(); continue
        dur = float(m.get('duration_seconds') or 0)
        line = lambda p: {'k': num(p['stats'], 'kills'), 'd': num(p['stats'], 'deaths'), 'a': num(p['stats'], 'assists'),
                          'fh': num(p['stats'], 'final_hits'), 'dmg': num(p['stats'], 'damage'), 'tk': num(p['stats'], 'damage_taken'),
                          'heal': num(p['stats'], 'healing'), 'acc': num(p['stats'], 'accuracy')}
        me, lobby = None, {}
        for p in m['players']:
            if not isinstance(p, dict) or not isinstance(p.get('stats'), dict): continue
            if str(p.get('uid')) == pid:
                me = dict(line(p), hero=str(p.get('hero') or ''), role=(p.get('hero_entity') or {}).get('role') or '',
                          perf=(p.get('performance') or {}).get('score'), camp=p.get('camp'),
                          # 1.6.8: the heroes YOU played in this game (ids only, your own line), for hero swaps
                          heroes=[str(x.get('id'))[:4] for x in (p.get('heroes') or []) if isinstance(x, dict) and re.fullmatch(r'\d{4}', str(x.get('id'))[:4])][:3])
                continue
            role = (p.get('hero_entity') or {}).get('role') or ''
            if not role or dur < 60: continue
            L = lobby.setdefault(role, {'n': 0})
            L['n'] += 1
            for k_, v_ in line(p).items():
                L[k_] = L.get(k_, 0.0) + v_
        if me is None:
            have[uid_] = miss(); continue
        for L in lobby.values():   # per-role averages, per 10 minutes (accuracy stays a plain average)
            n_ = L['n']
            for k_ in ('k', 'd', 'a', 'fh', 'dmg', 'tk', 'heal'): L[k_] = round(L[k_] / n_ / (dur / 600.0), 2)
            L['acc'] = round(L['acc'] / n_, 3)
        have[uid_] = {'t': m.get('played_at') or 0, 'dur': dur, 'me': me, 'lobby': lobby}
        got += 1
    try:
        tmp = MSTATS + '.tmp'
        json.dump(have, open(tmp, 'w', encoding='utf-8'))
        os.replace(tmp, MSTATS)
        log(f'ok match stats ({got} new)')
    except Exception as e:
        log(f'match stats not saved: {e}')


def run_player(log=print):
    """While Marvel Rivals is running: only your profile page (1 request), so every match gets saved before it drops
    out of the 25 recent matches the page lists."""
    pid = str(CFG.get('player_id') or '').strip()
    if pid and not pid.isdigit():  # it goes into a web address: digits only (QC 2026-12-12)
        print('player_id in config.json is not a number, skipping your profile'); pid = ''
    if not pid:
        log('no player id set'); return 1
    os.makedirs(TMP, exist_ok=True)
    P.left(1 + BUILD_W)
    try:
        fetch(f"/player/{pid}?season=all", 'player_all.html', log)
    except Exception as e:
        shutil.rmtree(TMP, ignore_errors=True)
        log(f'skip profile: {e}'); return 1
    fetch_rt_profile(pid, log)
    for f in os.listdir(TMP):
        shutil.move(os.path.join(TMP, f), os.path.join(RAW, f))
    shutil.rmtree(TMP, ignore_errors=True)
    fetch_my_match_stats(pid, log, 2)
    log('building')
    build(log)
    P.step(BUILD_W)
    log('done')
    return 0


def run(log=print, quick=False):
    """quick: only the ranked meta, tier list and your profile (3 pages, a few seconds).
    full: also every hero page on both sites and any new art (about 2-3 minutes)."""
    # a PC that has never had a full update (fresh install) has no hero pages saved: a quick update could only build an empty
    # data set, so it does the full one instead (1.4.1, found in the clean public-copy test)
    if quick and not (os.path.isdir(RAW) and any(f.startswith('h_') and f.endswith('.html') for f in os.listdir(RAW))):
        log('no hero pages saved yet: doing a full update instead of a quick one'); quick = False
    os.makedirs(TMP, exist_ok=True)
    os.makedirs(RAW, exist_ok=True)
    pid = str(CFG.get('player_id') or '').strip()
    if pid and not pid.isdigit():  # it goes into a web address: digits only (QC 2026-12-12)
        print('player_id in config.json is not a number, skipping your profile'); pid = ''
    pages = [('/meta', 'meta.html'), ('/tier-list', 'tier-list.html')] + ([(f"/player/{pid}?season=all", 'player_all.html')] if pid else [])
    if not pid and os.path.exists(os.path.join(RAW, 'player_all.html')):
        os.remove(os.path.join(RAW, 'player_all.html'))
    bad = 0
    mine = CFG.get('rank_stats_quick', ['', 'platinum', 'diamond', 'diamond-plus'])
    n_ranks = len(mine) if quick else len(RT_RANKS)
    n_assets = len([1 for _, _, fs in os.walk(ASSETS) for _ in fs]) if os.path.isdir(ASSETS) else 0
    pics_est = (800 if n_assets < 100 else 10) * ASSET_W  # first run downloads every picture
    P.left(n_ranks + len(pages) + BUILD_W if quick else n_ranks + 1 + len(pages) + 1 + 2 * 60 + 1 + pics_est + BUILD_W)
    fetch_ranks(log, only=mine if quick else None)
    fetch_mrcalc(log, quick)
    if quick:
        if pid:
            fetch_rt_profile(pid, log)   # 1.5.1: REFRESH syncs everything from your profile, not only RivalsVision's page
        fetch_yt_feed(log)
        fetch_patchnotes(log)   # one small list page; posts are only downloaded when new
        for p, n in pages:
            try:
                fetch(p, n, log)
            except Exception as e:
                bad += 1
                P.step()
                log(f'skip {p}: {e}')
    else:
        try:
            heroes = fetch('/heroes', 'heroes.html', log)
            learn = json.loads(re.search(r'id="vision-boot" type="application/json">(.*?)</script>', heroes, re.S).group(1))['reads']['/api/learn']
        except Exception as e:
            log(f'skip /heroes: {e}')
            learn = {'heroes': []}
        nh = len(learn['heroes'])
        P.left(len(pages) + 1 + 2 * nh + 1 + pics_est + BUILD_W)  # their pages, the official pages (about one per hero), pictures, build
        for p, n in pages + [('/insights', 'insights.html')]:
            try:
                fetch(p, n, log)
            except Exception as e:
                P.step()
                log(f'skip {p}: {e}')
        if pid:
            fetch_rt_profile(pid, log)
        fetch_patchnotes(log)
        fetch_yt_feed(log)
        for i, h in enumerate(learn['heroes'], 1):
            try:
                fetch(f"/heroes/{h['slug']}", f"h_{h['slug']}.html", lambda m: log(f'[{i}/{len(learn["heroes"])}] {m}'))
            except Exception as e:
                bad += 1
                P.step()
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
                P.step()
                cur = (d.get('next') or {}).get('id')
                time.sleep(1)
        except Exception as e:
            log(f'official site skipped: {e}')
    # only replace files that downloaded; keep old copies of the rest
    for f in os.listdir(TMP):
        shutil.move(os.path.join(TMP, f), os.path.join(RAW, f))
    shutil.rmtree(TMP, ignore_errors=True)
    if pid:
        fetch_my_match_stats(pid, log, 6 if quick else 12)
    fetch_cw_maps(log, BUILD_W if quick else 1 + pics_est + BUILD_W)
    fetch_cw_heroes(log, BUILD_W if quick else 1 + pics_est + BUILD_W)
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
    if '--build' in sys.argv:   # 1.5.2: the browser helper saved new player data in data/raw; rebuild only, no downloads
        P.left(BUILD_W); build(print); P.step(BUILD_W); print('done'); sys.exit(0)
    run(quick='--quick' in sys.argv)
